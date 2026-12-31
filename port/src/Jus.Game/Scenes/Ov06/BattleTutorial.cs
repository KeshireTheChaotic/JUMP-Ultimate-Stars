using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// What the battle tutorial reads and changes in the rest of the battle. Players are fixed: 0 = battle +0xDC (the
/// player the tutorial teaches) and 1 = battle +0xE0 (the opponent), as in ov06 BattleTutorial.cpp.
/// </summary>
public interface IBattleTutorialHost
{
    /// <summary>The asset source (battle/tutorialN.bin, battle/tutorial_a.aar / _b.aar, font/jskfont.aft).</summary>
    IAssetSource Assets { get; }
    /// <summary>Battle work +0x158: the player count.</summary>
    int PlayerCount { get; }
    /// <summary>Battle work +0x16E: the players use the ov11 CPU controllers (the CPU calls below are made only then).</summary>
    bool CpuControllers { get; }
    /// <summary>ov11 0x0217319C(battle +0x12C + 4p, level).</summary>
    void CpuSetLevel(int player, int level);
    /// <summary>ov11 0x021731F0(battle +0x12C + 4p, mode).</summary>
    void CpuSetMode(int player, int mode);
    /// <summary>ov11 0x0217329C(battle +0x12C + 4p, mask, set): behaviour-disable bits 0..0x15.</summary>
    void CpuSetDisable(int player, uint mask, bool set);
    /// <summary>The chara work of the player (fields +0x18 state id, +0xC0 blocked attacks, +0xCA attack, and the
    /// collision object chara +0x1A8 → +0x10: +0x40, +0x44, +0x158, +0x160).</summary>
    BattleFighterCombat? Combat(int player);
    /// <summary>Chara +0xDE (bit 1 refuses a koma switch, deck code 2 of FUN_021574CC; bit 2 refuses a support koma,
    /// code 8; bit 8 no guard, FUN_0215E9A0).</summary>
    byte GetFlags0DE(int player);
    void SetFlags0DE(int player, byte value);
    /// <summary>Chara +0x1AC ≠ 0: the support (help) object of deck code 7 exists.</summary>
    bool HasSupportObject(int player);
    /// <summary>CharaData (chara +0x1A0 → +0x174 → +0) +0x8D: the current koma's character number (FUN_02074728).</summary>
    int CurrentCharacter(int player);
    /// <summary>Deck (chara +0x1B4) +0x5CD: the koma level.</summary>
    int DeckLevel(int player);
    /// <summary>Deck +0x578 = 0 (the queued touch).</summary>
    void ClearDeckQueuedTouch(int player);
    /// <summary>FUN_020783CC(deck, n) (heal, n &gt; 0) / FUN_020783B8(deck, n) (damage, passed as −n): FUN_02078488 on the
    /// current koma (deck +0x56C): HP + delta clamped to 0..max.</summary>
    void DeckAddHp(int player, int delta);
    /// <summary>FUN_020781E4(deck, delta): the koma gauge (+0x5C8, 0x6400 per level).</summary>
    void DeckGauge(int player, int delta);
    /// <summary>FUN_02157024(chara): back to the stage start position / facing.</summary>
    void ResetPosition(int player);
    /// <summary>FUN_0214E9C0 (true: the pause kind's own state, 0x02171AF0) / FUN_0214E9E4 (false: 0x0214F0D8).</summary>
    void PauseEnable(bool on);
    /// <summary>FUN_0206E468(display 0x0203B3E4 +0x88, mask, level): blend targets +0x8E8 = mask, +0x8EC = 0,
    /// +0x8F4 = level, +0x8F0 = level ≠ 0 ? 2 : 0 (brightness blend on those layers), dirty +0x902.</summary>
    void SetDisplayBlend(int mask, int level);
    /// <summary>FUN_0207342C(arc, n).</summary>
    void PlaySe(int arc, int n);
}

/// <summary>The ov06 data the tutorial reads (exported by <c>jus extract</c> in the "battleHit" ranges).</summary>
public sealed record BattleTutorialTables(string[] Files, (short X, short Y)[] BottomPointer, (short X, short Y)[] TopPointer)
{
    /// <summary>0x02171C20 (6 × char*), 0x02171020 (4 × {s16, s16}, event 4), 0x02171030 (4 × {s16, s16}, event 2).
    /// Only indices 0..3 of the position tables are used by the six scripts.</summary>
    public static BattleTutorialTables FromRanges(Func<uint, int, byte[]> read)
    {
        var files = new string[6];
        var ptrs = read(0x02171C20u, 24);
        for (int i = 0; i < 6; i++)
        {
            uint p = BinaryPrimitives.ReadUInt32LittleEndian(ptrs.AsSpan(i * 4));
            var s = new List<byte>();
            for (uint a = p; ; a++) { byte c = read(a, 1)[0]; if (c == 0) break; s.Add(c); }
            files[i] = System.Text.Encoding.ASCII.GetString([.. s]);
        }
        (short, short)[] Pos(uint a)
        {
            var raw = read(a, 16);
            return [.. Enumerable.Range(0, 4).Select(i => (BinaryPrimitives.ReadInt16LittleEndian(raw.AsSpan(i * 4)),
                BinaryPrimitives.ReadInt16LittleEndian(raw.AsSpan(i * 4 + 2))))];
        }
        return new BattleTutorialTables(files, Pos(0x02171020u), Pos(0x02171030u));
    }
}

/// <summary>
/// The second screen fade (state 0x0214BD70): FUN_02073EF0(kind, speed) → FUN_02073E90 (mask field +4 = 0x3F, the
/// callback is called once with level 0), step FUN_02073840 → FUN_0207387C (returns 1 once done; otherwise +2 += 4,
/// level = (+2 &gt;&gt; speed) &amp; 0xFFFF, above 15 → 16 and done, callback, returns 0). Callbacks 0x0209E698[kind]: 4
/// 0x02073B58 (16 − level), 5 0x02073B7C (level), 6 0x02073BA0 (level − 16), 7 0x02073BC4 (−level), each
/// FUN_0206E468(display 0x0203B3E4, mask, value). Kinds 0–3 (0x02073A6C…) are not read; the tutorial uses 6 and 7.
/// </summary>
public sealed class BattleTutorialFade(IBattleTutorialHost host)
{
    private int _kind, _speed;
    private ushort _counter;
    private bool _done = true;

    public void Start(int kind, int speed)
    {
        if (kind is < 4 or > 7) throw new NotSupportedException($"fade 0x0214BD70 kind {kind} not translated");
        _kind = kind;
        _speed = speed;
        _counter = 0;
        _done = false;
        Apply(0);
    }

    /// <summary>FUN_0207387C; true = was already done.</summary>
    public bool Step()
    {
        if (_done) return true;
        _counter += 4;
        int level = (_counter >> _speed) & 0xFFFF;
        if (level > 15) { level = 16; _done = true; }
        Apply(level);
        return false;
    }

    private void Apply(int level) => host.SetDisplayBlend(0x3F, _kind switch
    {
        4 => 16 - level,
        5 => level,
        6 => level - 16,
        _ => -level,
    });
}

/// <summary>
/// BattleTutorial.cpp (ov06): the tutorial battles. Battle_Add 0x0214CD20 creates it for rule 0xC (rule select
/// 0x02170D9C[3] = {0xC, 0}, i.e. battle setup +0x10 0x020AFEA0 = 3) with index 0x020AFEA8 (battle setup +0x18) and
/// keeps it at battle +0x13C. Both come from a J Galaxy mission's battle record (FUN_0207538C: +0x76 → 0x020AFEA0,
/// +0x70 → 0x020AFEA8). The rule's check FUN_021506EC ends the battle when <see cref="Finished"/> (+0x3C) is set and
/// its result 0x02150710 is a mission clear; rule init 0x02150684 sets the "can't be KO'd" bit on player 0.
///
/// Translated:
/// - Battle_TutorialCreate 0x02150FA0: work 0x40 (+0xC the real pad 0, +0x3A/+0x3B = 99, +0x36 index, +0x32/+0x34
///   message window position (0x80, 0xC0)), task priority 0x83000 = <see cref="Update"/> (0x02151310), the script
///   (CommonTutorial_Create(0x02171C20[index], 0)) on player 0's pad + pointer and player 1's pad, callbacks +0x10
///   event 0x02151664, +0x14 message 0x02151B1C, +0x18 end 0x02151BA8, +0x6E |= 1, the CPU set to level 3, mode 0,
///   all disable bits on (players 1..count−1, with CPU controllers); <c>battle/tutorial_a.aar</c> sprites 0x6A0000..3
///   (display 0x0203B404, DrawPrio 0x44000, hidden, asleep; sprite 2 runs 0x02151ABC), the jskfont text (DrawPrio
///   0x20000, palette 6, hidden) and <c>battle/tutorial_b.aar</c> 0x6B0000 (display 0x0203B3F4, DrawPrio 0x20000,
///   hidden, asleep, task 0x02151AEC).
/// - The message 0x02151B1C, the events 0x02151664 (0–0x18), the condition table 0x02171C38 (0x02151474 …
///   0x02151618) checked by the task 0x02151310, the CPU helper 0x02151A48, the condition setter 0x02151A1C, the
///   sprite tasks 0x02151ABC / 0x02151AEC / 0x02151BB4 and the end 0x02151BA8. Destroy 0x021512E4 = <see cref="Destroy"/>.
///
/// Not translated / stand-ins (display only, no gameplay):
/// - vfunc 0xC4 (FUN_02024918) before a message print removes the text widget's drawables above the first: while vfunc
///   0xAC (ov12 0x021AE0F8: +0x74 + 1) ≠ 1, vfunc 0xBC(1) (FUN_020157C8 → jus_TagNDGR_0209c0b4::vfunc_47). The port's
///   text widget has one canvas; what raises +0x74 on this widget is not traced.
/// - Widget vfunc 0x94(0x800) on the sprites and the text is the update group (ALObjectImp::vfunc_37 0x0202843C). Group
///   0x800 is in the hit-stop mask 0x0FFDF900 and in every display draw mask ((+0x14C &amp; +0x150) | 0x800, FUN_0214E284),
///   so it never pauses or hides them: nothing to translate (checked 2026-12-16).
/// - The text bitmap size: the factory 0x02042BB4 (registered through ov12 0x021C5F48) builds ALTextDS with +0xFC / +0x100
///   = 0 (ALTextImp ctor 0x021C6008); the font helper 0x021C5FB4 → SetFont 0x021CA100 does not size it and nothing on this
///   path calls the size slots (+0x88 / +0x8C / +0x90). The top display answers vfunc 0x74 = 1 (0x02049F38), so the class
///   is ALTextDS_021d4c54 (ctor 0x021C7A28): no bitmap, glyphs drawn directly, the size never read (only the bitmap
///   class 021d4a2c reads it). The port's canvas spans the screen right/below the text origin (0xEC × 0x36), the same
///   pixels (alignment 0; checked 2026-12-16).
/// - Sleeping a sprite (FUN_020282F4) stops its node task (FUN_020284C0: messages, controllers, motion step); the port
///   then does not tick the widget. The node tasks have the default priority 0x80000 (ctor 0x0202F378: no vfunc 0xA0
///   call on them), so they run before the tutorial task 0x83000, interleaved with the script task (0x80000) by wake
///   order (<see cref="UpdateScript"/>; checked 2026-12-16).
/// </summary>
public sealed class BattleTutorial
{
    private readonly IBattleTutorialHost _host;
    private readonly BattleTutorialTables _tables;
    private readonly BattleTutorialFade _fade;
    private readonly SpriteWidget[] _top = new SpriteWidget[4];     // +0x10 window, +0x14 clear, +0x18 pointer, +0x1C A prompt
    private readonly bool[] _topAwake = new bool[4];
    private readonly SpriteWidget _bottom;                           // +0x20
    private bool _bottomAwake;
    private readonly TextWidget _text;                               // +0x28
    private bool _realPadA;                                          // the A trigger of the real pad 0 this frame (+0xC)
    private short _timer;                                            // +0x30
    private byte _clearTimer;                                        // +0x37
    private byte _cond;                                              // +0x38
    private byte _saved39;                                           // +0x39
    private byte _seTop = 99, _seBottom = 99;                        // +0x3A / +0x3B

    /// <summary>+0x36.</summary>
    public int Index { get; }
    /// <summary>+0x2C: the script player.</summary>
    public CommonTutorial Script { get; }
    /// <summary>+0x3C: set by the end callback 0x02151BA8; the rule-0xC check FUN_021506EC.</summary>
    public bool Finished { get; private set; }
    /// <summary>+0x38: the condition the task waits for (index into 0x02171C38; 0 = none).</summary>
    public int Condition => _cond;
    /// <summary>+0x32 / +0x34: the message window position.</summary>
    public short WindowX { get; } = 0x80;
    public short WindowY { get; } = 0xC0;
    /// <summary>Widgets on display 0x0203B404 (the main engine, the battle's top screen).</summary>
    public Stage TopStage { get; } = new() { StepsLast = true };
    /// <summary>Widgets on display 0x0203B3F4 (the sub engine, the touch screen).</summary>
    public Stage BottomStage { get; } = new() { StepsLast = true };
    public SpriteWidget MessageWindow => _top[0];
    public SpriteWidget ClearStamp => _top[1];
    public SpriteWidget TopPointer => _top[2];
    public SpriteWidget APrompt => _top[3];
    public SpriteWidget BottomPointer => _bottom;
    public TextWidget Text => _text;
    /// <summary>The last message printed (Shift-JIS bytes), for tests and logs.</summary>
    public byte[]? LastMessage { get; private set; }

    /// <summary>Battle_TutorialCreate 0x02150FA0 (called after the characters exist, Battle_Add step 13).</summary>
    public BattleTutorial(IBattleTutorialHost host, BattleTutorialTables tables, int index)
    {
        _host = host;
        _tables = tables;
        _fade = new BattleTutorialFade(host);
        Index = index;
        var res = new ResourceManager(host.Assets);
        Script = new CommonTutorial(res.Read(tables.Files[index]));
        Script.AsleepChanged += asleep => Wake(ScriptTask, !asleep);       // created asleep (0x0206B994)
        Script.AttachSlot0();                                             // FUN_0206BB68(tut, chara0 +0x1C, chara0 +0x20)
        Script.AttachPad(1);                                              // FUN_0206BCF0(tut, chara1 +0x1C, 1)
        Script.Event = Event;                                             // +0x10 0x02151664
        Script.Message = ShowMessage;                                     // +0x14 0x02151B1C
        Script.End = () => Finished = true;                               // +0x18 0x02151BA8: work +0x3C = 1
        Script.Flags6E |= 1;
        CpuDefault();

        res.Mount("battle/tutorial_a.aar");                               // FUN_020101F4, display 0x0203B404
        var bankA = new DstxBank(res.Read(0x6A0000, (byte)'@'));
        var motA = new AlmtMotionSet(res.Read(0x6A0000, (byte)'A'));
        for (int i = 0; i < 4; i++)
        {
            var w = new SpriteWidget(bankA, motA, 0x6A0000 + i) { DrawPrio = 0x44000, Visible = false };   // FUN_021512BC, FUN_02023894
            _top[i] = TopStage.Add(w);                                    // asleep (FUN_020282F4)
        }
        var font = AlftFont.Load(host.Assets, "font/jskfont.aft");        // ov12 0x021CAA0C
        _text = TopStage.Add(new TextWidget(new TextCanvas(font, 0x100 - (WindowX - 0x6C), 0xC0 - (WindowY - 0x36)) { PaletteIndex = 6 })
        { DrawPrio = 0x20000, Visible = false });                         // vfunc 0xA8(6), hidden
        Wake(TextTask, true);                                             // its node task runs from the creation (never slept)

        res.Mount("battle/tutorial_b.aar");                               // display 0x0203B3F4
        _bottom = BottomStage.Add(new SpriteWidget(new DstxBank(res.Read(0x6B0000, (byte)'@')),
            new AlmtMotionSet(res.Read(0x6B0000, (byte)'A')), 0x6B0000) { DrawPrio = 0x20000, Visible = false });
    }

    /// <summary>The script's device latches, with the other pads before the task list.</summary>
    public void LatchDevices() => Script.LatchDevices();

    /// <summary>The pad words the battle controller of <paramref name="player"/> reads while the tutorial pad replaces
    /// its pad (chara +0x1C), else null (the controller keeps its own device: the real pad or the CPU's).</summary>
    public (uint Held, uint Previous)? PadOverride(int player) =>
        player is >= 0 and < 4 && Script.PadInstalled(player) ? (Script.Pads[player].Current, Script.Pads[player].Previous) : null;

    /// <summary>The pointer state player 0's controller reads while the tutorial pointer replaces it (chara +0x20).</summary>
    public (bool Press, bool Held, int X, int Y)? PointerOverride(int player)
    {
        if (player != 0 || !Script.PointerInstalled) return null;
        var p = Script.Pointer;
        return (p.Touching && !p.PreviousTouching, p.Touching, p.X, p.Y);
    }

    /// <summary>The CommonTutorial script task (priority 0x80000, before the pause task 0x82000). <paramref name="realPad"/>
    /// is the real pad 0 (work +0xC; event 1 reads its A trigger).</summary>
    public void UpdateScript(in InputState realPad, bool worldStopped = false)
    {
        _realPadA = (realPad.Trigger & PadButtons.A) != 0;
        long pass = _wakeStamp;
        foreach (var (id, stamp) in _run80000.ToArray())
        {
            if (stamp > pass || !_run80000.Contains((id, stamp))) continue;          // woken during this pass: behind the cursor
            if (id == ScriptTask) Script.Update((uint)realPad.Held);
            else if (!worldStopped) TickNode(id);
        }
    }

    /// <summary>The tasks of priority 0x80000 in run-list order: the script task (CommonTutorial_Create 0x0206B994,
    /// vfunc 0xA0(0x80000)) and the sprite / text node tasks (no vfunc 0xA0 call: the node default 0x80000 of
    /// ALCollision_02094f78's ctor 0x0202F378). A task that starts running (FUN_02028330 → FUN_02027EDC → FUN_02027E7C,
    /// FUN_0201CCA0) goes in front of the tasks of equal priority; one that stops (FUN_020282F4) leaves.</summary>
    private readonly List<(int Id, long Stamp)> _run80000 = [];
    private long _wakeStamp;
    private const int ScriptTask = -1, BottomTask = 4, TextTask = 5;

    private void Wake(int id, bool awake)
    {
        if (id is >= 0 and < 4) { if (_topAwake[id] == awake) return; _topAwake[id] = awake; }
        else if (id == BottomTask) { if (_bottomAwake == awake) return; _bottomAwake = awake; }
        int at = _run80000.FindIndex(t => t.Id == id);
        if (!awake) { if (at >= 0) _run80000.RemoveAt(at); return; }
        if (at < 0) _run80000.Insert(0, (id, ++_wakeStamp));
    }

    /// <summary>One node task (FUN_020284C0) with its callback: 0x02151ABC on the pointer (+0x18), 0x02151BB4 on the clear
    /// stamp (+0x14), 0x02151AEC on the bottom pointer (+0x20).</summary>
    private void TickNode(int id)
    {
        switch (id)
        {
            case TextTask: _text.Tick(); return;
            case BottomTask:
                SeTimer(ref _seBottom, 0x15);                                 // 0x02151AEC
                _bottom.Tick();
                return;
            case 2: SeTimer(ref _seTop, 0x19); break;                         // 0x02151ABC
            case 1:                                                           // 0x02151BB4
            {
                byte old = _clearTimer++;
                if (old > 0x8C) { _top[1].Visible = false; Wake(1, false); }
                break;
            }
        }
        _top[id].Tick();
    }

    /// <summary>The tutorial task 0x02151310 (priority 0x83000, before the characters 0x85000), then the sprite tasks.</summary>
    public void Update()
    {
        if (CheckCondition(_cond))
        {
            _host.ClearDeckQueuedTouch(0);                                // deck +0x578 = 0
            _cond = 0;
            if (_host.Combat(0) is { } c0) c0.BlockedAttacks = 0;         // chara +0xC0 = 0
            _host.SetFlags0DE(0, 0);                                      // chara +0xDE = 0
            var stamp = _top[1];
            stamp.SetPixelPosition(0x40, 0x60);                           // FUN_021519D0
            stamp.SetMotion(0x6A0001);                                    // FUN_02023894 + play
            Wake(1, true);                                          // FUN_02028330
            stamp.Visible = true;                                         // vfunc 0xD8(1)
            _clearTimer = 0;                                              // task 0x02151BB4, +0x37 = 0
            _host.PlaySe(0x7A, 1);
            Script.Resume();                                              // FUN_0206BC30
            _host.DeckAddHp(0, 0x4000);                                   // FUN_020783CC
            _host.DeckAddHp(1, 0x4000);
            CpuDefault();
        }
        _host.DeckGauge(0, 0x100);                                        // FUN_020781E4(deck0, 0x100)

    }

    /// <summary>0x02151ABC / 0x02151AEC: SE 0x78/0xB when the counter (starting at 99) passes the limit, then from 0.</summary>
    private void SeTimer(ref byte counter, int limit)
    {
        byte old = counter++;
        if (old > limit)
        {
            counter = 0;
            _host.PlaySe(0x78, 0xB);
        }
    }

    /// <summary>Destroy 0x021512E4: FUN_0206BAC8 (the saved controllers go back), the archives and the task go.</summary>
    public void Destroy() => Script.Destroy();

    /// <summary>The CPU reset of Battle_TutorialCreate and 0x02151310: level 3, mode 0, all disable bits on.</summary>
    private void CpuDefault()
    {
        if (!_host.CpuControllers) return;
        for (int i = 1; i < _host.PlayerCount; i++)
        {
            _host.CpuSetLevel(i, 3);
            _host.CpuSetMode(i, 0);
            _host.CpuSetDisable(i, 0xFFFFFFFF, true);
        }
    }

    /// <summary>0x02151A48: level 7, the mode, all disable bits off, then <paramref name="disable"/> on.</summary>
    private void CpuPractice(int mode, uint disable)
    {
        if (!_host.CpuControllers) return;
        for (int i = 1; i < _host.PlayerCount; i++)
        {
            _host.CpuSetLevel(i, 7);
            _host.CpuSetMode(i, mode);
            _host.CpuSetDisable(i, 0xFFFFFFFF, false);
            _host.CpuSetDisable(i, disable, true);
        }
    }

    /// <summary>0x02151A1C: chara0 +0xC0 = blocked attacks, +0xDE |= bits, +0x38 = condition.</summary>
    private void Wait(int cond, uint blocked, byte bits)
    {
        if (_host.Combat(0) is { } c0) c0.BlockedAttacks = blocked;
        _host.SetFlags0DE(0, (byte)(_host.GetFlags0DE(0) | bits));
        _cond = (byte)cond;
    }

    /// <summary>The message 0x02151B1C: the window (+0x10) at (+0x32, +0x34) shown and woken, the text cleared
    /// (vfunc 0x70), placed at (x − 0x6C, y − 0x36), printed (vfunc 0x68) and shown.</summary>
    private void ShowMessage(byte[] text)
    {
        _top[0].SetPixelPosition(WindowX, WindowY);
        _top[0].Visible = true;
        Wake(0, true);
        _text.Canvas.Clear();
        _text.SetPixelPosition(WindowX - 0x6C, WindowY - 0x36);
        _text.Canvas.Print(text);
        _text.Visible = true;
        LastMessage = text;
    }

    /// <summary>The event callback 0x02151664 (op 11): true = keep waiting.</summary>
    private bool Event(int code, int arg)
    {
        switch (code)
        {
            case 0:                                                       // the window off
                Wake(0, false);
                _top[0].Visible = false;
                _text.Visible = false;
                return false;
            case 1:                                                       // wait for A on the real pad
                if (!_realPadA)
                {
                    var a = _top[3];
                    a.SetPixelPosition(WindowX + 100, WindowY - 0xE);
                    Wake(3, true);
                    a.Visible = true;
                    a.DrawPrio = 0x43000;
                    return true;
                }
                Wake(3, false);
                _top[3].Visible = false;
                _host.PlaySe(0x78, 7);
                return false;
            case 2:                                                       // the top pointer at 0x02171030[arg]
            {
                var (x, y) = _tables.TopPointer[arg];
                _top[2].SetPixelPosition(x, y);
                Wake(2, true);
                _top[2].Visible = true;
                return false;
            }
            case 3: Wake(2, false); _top[2].Visible = false; return false;
            case 4:                                                       // the bottom pointer at 0x02171020[arg]
            {
                var (x, y) = _tables.BottomPointer[arg];
                _bottom.SetPixelPosition(x, y);
                Wake(4, true);
                _bottom.Visible = true;
                return false;
            }
            case 5: Wake(4, false); _bottom.Visible = false; return false;
            case 6:                                                       // pause off, fade the top display out / in
                _host.PauseEnable(false);
                _fade.Start(arg == 0 ? 7 : 6, 2);
                return false;
            case 7:                                                       // wait for the fade, then the pause back
                if (!_fade.Step()) return true;
                _host.PauseEnable(true);
                return false;
            case 8: _host.ResetPosition(0); _host.ResetPosition(1); return false;
            case 9: Script.Release(); return false;                        // FUN_0206BBEC: the player plays
            case 0xA: Wait(1, 0xFFFFFFFF, 0xA); _timer = (short)arg; return false;
            case 0xB: Wait(3, 0x1180, 0xA); return false;
            case 0xC: CpuPractice(1, 0xFFFFD3F0); Wait(4, 0xFFFFFFFF, 7); return false;
            case 0xD: _saved39 = (byte)_host.CurrentCharacter(0); Wait(5, 0xFFFFFFFF, 6); return false;
            case 0xE: Wait(6, 0xFFFFFFFF, 5); return false;
            case 0xF:
                _host.DeckAddHp(0, -0x800);                               // FUN_020783B8(deck0, 0x800)
                _saved39 = (byte)_host.DeckLevel(0);
                Wait(7, 0xFFFFFFFF, 3);
                return false;
            case 0x10: Wait(8, 0xFFFFEFFF, 0xE); return false;
            case 0x11: Wait(3, 0xFFFFF981, 0xA); return false;
            case 0x12: Wait(3, 0x1180, 0xA); return false;
            case 0x13: CpuPractice(2, 0); Wait(2, 0xFFFFFEFF, 7); return false;
            case 0x14: CpuPractice(1, 0xFFFFD3F0); Wait(9, 0xFFFFFFFF, 7); return false;
            case 0x15: Wait(10, 0xFFFFF981, 7); return false;
            case 0x16: CpuPractice(1, 0x40000); Wait(3, 0, 0); return false;
            case 0x17: Wait(0xB, 0xFFFFF6FF, 7); return false;
            case 0x18: Wait(2, 0xFFFFFF7F, 7); return false;
            default: return false;                                        // ≥ 0x19: the switch's default
        }
    }

    /// <summary>The condition table 0x02171C38.</summary>
    private bool CheckCondition(int cond)
    {
        var c0 = _host.Combat(0);
        switch (cond)
        {
            case 0: return false;                                                          // 0x02151474
            case 1: return --_timer < 0;                                                   // 0x02151478
            case 2: return c0 is not null && (c0.Col.Dealt158 & 0xF) != 0;                 // 0x02151490
            case 3: return _host.Combat(1)?.StateId == 0x18;                               // 0x021514B8
            case 4:                                                                        // 0x021514D4
                _host.DeckAddHp(0, 0x80);
                return c0 is not null && (c0.Col.Flags40 & 0x1000) != 0;
            case 5: return (sbyte)_saved39 != (sbyte)_host.CurrentCharacter(0);           // 0x02151510
            case 6: return _host.HasSupportObject(0);                                     // 0x0215153C
            case 7: return _saved39 != (sbyte)_host.DeckLevel(0);                          // 0x0215155C
            case 8: return c0 is not null && c0.Attack >= 0xD;                             // 0x02151584
            case 9:                                                                        // 0x021515A0
                _host.DeckAddHp(0, 0x80);
                return _host.Combat(1) is { } c1 && (c1.Col.Flags40 & 0x2000) != 0;
            case 10:                                                                       // 0x021515DC
                return c0 is not null && ((c0.Col.Dealt158 & 0xF) != 0 || (c0.Col.OwnerDealt160 & 0xF) != 0)
                    && (c0.Col.Flags40 & 0x200000) != 0;
            case 11:                                                                       // 0x02151618
                for (int i = 1; i < _host.PlayerCount; i++) _host.DeckAddHp(i, 0x4000);
                return c0 is not null && (c0.Col.Flags44 & 8) != 0;
            default: throw new InvalidDataException($"tutorial condition {cond} outside 0x02171C38");
        }
    }
}
