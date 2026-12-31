using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>What the pause menu asks of the battle.</summary>
public interface IBattlePauseHost
{
    /// <summary>FUN_0205B944(on): sound pause.</summary>
    void SoundPause(bool on);
    /// <summary>FUN_0214E1D4 (true: the main task and the world sleep) / FUN_0214E204 (false: they wake).</summary>
    void Freeze(bool on);
    /// <summary>FUN_02152738(comic deck, visible).</summary>
    void ComicDeckVisible(bool visible);
    /// <summary>FUN_02073F24(0x12, 0, 0x2F) when <paramref name="dim"/>, FUN_02073F24(0x11, 0, 0x2F) otherwise.</summary>
    void DimStart(bool dim);
    /// <summary>FUN_02073840: one step of that; true when it has ended.</summary>
    bool DimStep();
    /// <summary>FUN_0214F07C: with ov10 controllers (+0x16E), ov10 0x021731F0(AI of players 1.., level).</summary>
    void ApplyCpuLevel(int level);
    /// <summary>FUN_0214EA00: player 0's deck object +0x5F3 = +0x5F4 = 1.</summary>
    void DeckResume();
    /// <summary>FUN_0207342C(arc, n).</summary>
    void PlaySe(int arc, int n);
}

/// <summary>Battle_PauseCreate 0x0214E388 (BattlePause.cpp, work 0xA0, "battle/pause.aar" on the bottom display
/// 0x0203B3F4) and its task states. The pause kind (+0x99) selects a row of the menu table 0x02170DCC
/// (<see cref="BattleRuleTables.PauseRow"/>) and the state pair at 0x02171AF0: kind 0 none (0x0214F0D8 both),
/// kinds 1–4 {0x0214EB1C, 0x0214EC78}, 5–6 {0x0214EB1C, 0x0214EBE8 (records first)}.
///
/// Item kinds (FUN_0214EC78's switch): 0 resume; 1 and 5 quit (+0x164 = 1); 2 CPU level +0x9B (0..3, applied
/// through the table 0x02170DC8); 3 option +0x9C (0/1 → FUN_02150E04 / FUN_02150E3C); 4 option +0x9D (0..2; a change
/// becomes a retry with 0x020AFF4A on resume); 6/7 deck select (code 2); 8 retry (code 3).
/// Rendering (the label sprites 0x52xxxx, cursor 0x52001A with CommonPaletteAnime) is the scene's; this class keeps
/// the state.</summary>
public sealed class BattlePause
{
    public enum State { Off, WaitStart, Records, Menu, Closing, Resuming, Quit }

    private readonly IBattlePauseHost _host;
    private readonly BattleRules _rules;
    private readonly GameGlobals _g;
    private readonly BattleRuleTables _t;

    /// <summary>+0x99.</summary>
    public int Kind { get; }
    public BattlePauseRow? Row { get; }
    public State Current { get; private set; } = State.Off;
    /// <summary>+0x9A.</summary>
    public int Cursor { get; private set; }
    /// <summary>+0x9B: CPU level option (label 0x520007 + n).</summary>
    public int CpuLevel { get; private set; }
    /// <summary>+0x9C: option 3 (label 0x52000C + n).</summary>
    public int Option3 { get; private set; }
    /// <summary>+0x9D: option 4 (label 0x52000F + n), starts as 0x020AFF4A.</summary>
    public int Option4 { get; private set; }
    /// <summary>+0x9E: skip the dimming. No writer was found (the work is zeroed), so it stays false.</summary>
    public bool NoDim { get; init; }
    /// <summary>Item y positions (+0x8C + 2i): row y + 16i as a signed byte.</summary>
    public int ItemY(int i) => (sbyte)(Row!.FirstY + i * 16);

    /// <summary>The main task sleeps while the menu is up (FUN_0214E1D4 … FUN_0214E204).</summary>
    public bool Paused => Current is State.Records or State.Menu or State.Closing or State.Resuming;

    /// <summary>FUN_0214DF14(code), wired by <see cref="BattleFlow"/>.</summary>
    public Action<int>? EndBattle { get; set; }

    public BattlePause(int kind, BattleRules rules, GameGlobals globals, BattleRuleTables tables, IBattlePauseHost host)
    {
        Kind = kind;
        _rules = rules;
        _g = globals;
        _t = tables;
        _host = host;
        if (kind != 0) Row = tables.PauseRow(kind);
        Option4 = (sbyte)globals.Stage.Raw[0x6E];                                     // 0x020AFF4A
    }

    /// <summary>FUN_0214E9C0: the "enable" state of the kind (wait for Start).</summary>
    public void Enable() => Current = Kind == 0 ? State.Off : State.WaitStart;

    /// <summary>FUN_0214E9E4: 0x0214F0D8 (nothing).</summary>
    public void Disable() => Current = Current is State.Records or State.Menu or State.Closing or State.Quit ? State.Quit : State.Off;

    /// <summary>FUN_0214F07C(pause): the CPUs get the mode of the shown level option, 0x02170DC8[+0x9B]. The menu calls it on a
    /// change; Battle_Add calls it for rule 8 (0x0214D904), so a training CPU starts with option 0 (does nothing).</summary>
    public void ApplyCpuLevel() => _host.ApplyCpuLevel(_t.CpuLevels[CpuLevel]);

    private readonly PadRepeat _repeat = new();

    /// <summary>One frame of the pause task. The pad counts held buttons every frame, in every state (FUN_02028F98); the menu
    /// reads its repeat bits +0x28 together with the trigger (FUN_0214F038).</summary>
    public void Update(InputState input)
    {
        var repeat = (PadButtons)_repeat.Update((uint)input.Held);
        switch (Current)
        {
            case State.WaitStart: WaitStart(input); break;
            case State.Records: Current = State.Menu; break;                         // FUN_0214EBE8 (labels/records only)
            case State.Menu: Menu(input, repeat); break;
            case State.Closing: Resume(); break;                                        // the task runs FUN_0214EA40 next frame
            case State.Resuming: if (_host.DimStep()) ResumeDone(); break;         // 0x0214EAF8
        }
    }

    /// <summary>FUN_0214EB1C.</summary>
    private void WaitStart(InputState input)
    {
        if ((input.Trigger & PadButtons.Start) == 0) return;
        _host.SoundPause(true);
        _host.Freeze(true);
        _host.ComicDeckVisible(false);
        if (!NoDim) _host.DimStart(true);
        Cursor = 0;                                                                  // FUN_0214F35C(p, 0): cursor, no SE
        Current = Kind is 5 or 6 ? State.Records : State.Menu;
        _host.PlaySe(0x78, 0);
    }

    private void MoveCursor(int c) { Cursor = c; _host.PlaySe(0x78, 3); }           // FUN_0214F35C(p, 1)

    /// <summary>FUN_0214EC78.</summary>
    private void Menu(InputState input, PadButtons repeat)
    {
        var row = Row!;
        var rep = input.Trigger | repeat;
        if ((rep & PadButtons.Up) != 0) MoveCursor(Cursor - 1 < 0 ? row.Count - 1 : Cursor - 1);
        if ((rep & PadButtons.Down) != 0) MoveCursor(Cursor + 1 > row.Count - 1 ? 0 : Cursor + 1);
        bool confirm = false;
        if (input.TouchTrigger)                                                      // touch vfunc 0x130 = 0x02049388 bit 0: +0x80 & ~+0x84 (new touch)
        {
            int x = input.TouchX & 0xFF, y = input.TouchY & 0xFF;
            if (x > 0x3F && x < 0xC1)
                for (int i = 0; i < row.Count; i++)
                {
                    int iy = ItemY(i);
                    if (iy - 8 <= y && y <= iy + 8)
                    {
                        confirm = Cursor == i;
                        if (!confirm) MoveCursor(i);
                        break;
                    }
                }
        }
        if (!confirm && (input.Trigger & PadButtons.A) == 0)
        {
            if ((input.Trigger & (PadButtons.Start | PadButtons.B)) != 0)
            {
                Current = State.Closing;
                _host.PlaySe(0x78, (input.Trigger & PadButtons.Start) != 0 ? 0 : 1);
            }
            if (!NoDim) _host.DimStep();
            return;
        }
        switch (row.Kinds[Cursor])
        {
            case 0: Current = State.Closing; break;
            case 1: case 5: Current = State.Quit; EndBattle?.Invoke(1); break;      // 0x0214F0D8: the task does nothing more, the menu stays
            case 2:
                CpuLevel = CpuLevel + 1 > 3 ? 0 : CpuLevel + 1;
                ApplyCpuLevel();
                _host.PlaySe(0x78, 0);
                break;
            case 3:
                Option3 = Option3 + 1 > 1 ? 0 : Option3 + 1;
                _rules.SetOption3(Option3 != 0);
                _host.PlaySe(0x78, 0);
                break;
            case 4:
                Option4 = Option4 + 1 > 2 ? 0 : Option4 + 1;
                _host.PlaySe(0x78, 0);
                break;
            case 6: case 7: EndBattle?.Invoke(2); break;
            case 8: EndBattle?.Invoke(3); break;
        }
        _host.PlaySe(0x78, 0);
    }

    /// <summary>FUN_0214EA40: a changed option 4 becomes 0x020AFF4A and a retry (code 3); otherwise the menu closes
    /// and, after the brightness returns (0x0214EAF8), FUN_0214EA00 resumes.</summary>
    private void Resume()
    {
        if (Option4 != (sbyte)_g.Stage.Raw[0x6E])
        {
            _g.Stage.Raw[0x6E] = (byte)Option4;
            EndBattle?.Invoke(3);
            return;
        }
        _host.SoundPause(false);
        _host.ComicDeckVisible(true);
        if (!NoDim) { _host.DimStart(false); Current = State.Resuming; return; }
        ResumeDone();
    }

    /// <summary>FUN_0214EA00.</summary>
    private void ResumeDone()
    {
        _host.DeckResume();
        _host.Freeze(false);
        Current = State.WaitStart;
    }

    /// <summary>FUN_0214F404(value, digits): 0..9999 as four digit sprites (thousands first, resource 0x52001D +
    /// digit); leading zeros are hidden, the ones digit always shows. Null = hidden.</summary>
    public static int?[] RecordDigits(int value)
    {
        value = Math.Clamp(value, 0, 9999);
        var d = new[] { value / 1000 % 10, value / 100 % 10, value / 10 % 10, value % 10 };
        var r = new int?[4];
        bool shown = false;
        for (int i = 0; i < 4; i++)
        {
            if (i == 3 || shown || d[i] != 0) { r[i] = 0x52001D + d[i]; shown = true; }
        }
        return r;
    }
}

// Battle_PauseWiFiCreate 0x0214F524 has no counterpart: it holds a Wi-Fi battle until everybody's exchange runs (barrier
// 0x0214F7AC) and whenever it stops (0x0214F6E8 / 0x0214F740). In the port that is the start and the stall of
// Jus.Game.Net.RollbackSession. FUN_0214F6AC (off) is part of IBattleFlowHost.FreezeForEnd.
