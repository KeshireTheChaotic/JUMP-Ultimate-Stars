using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov00;

/// <summary>A panel that slides over the Option menu (display 0x0203B404). Both panels animate their
/// group node with two "Position" motions built in their create functions (FUN_02023C60/C80 with 'LI'):
/// open = (256, 0) → (0, 0) over 8 frames, close = (0, 0) → (256, 0); the end of each posts message
/// 0x10 / 0x20 to the group's handler.</summary>
public abstract class OptionSubScreen
{
    protected readonly OptionScene Option;
    protected readonly JusGame Game;
    protected readonly Stage Stage = new();
    protected readonly Widget Group;
    private Tween? _slide;
    private bool _closing;
    protected bool Locked = true;            // 0x021B65D8 until the open motion has ended

    protected OptionSubScreen(OptionScene option, JusGame game)
    {
        Option = option;
        Game = game;
        Group = Stage.Add(new Widget { X = 0x100000 });
        _slide = Group.Attach(Tween.Position(Group, 0, 0, 8, Tween.FlagWrap, repeat: false));
    }

    public bool Closing => _closing;

    private readonly PadRepeat _repeat = new();
    /// <summary>This frame's message-0x80000002 keys: trigger | repeat (FUN_02029234, <see cref="PadRepeat"/>).</summary>
    protected uint PadTR { get; private set; }

    /// <summary>One frame of the panel's input (only while it is unlocked); the pad repeat is sampled every frame.</summary>
    public void Update(InputState input)
    {
        PadTR = (uint)input.Trigger | _repeat.Update((uint)input.Held);
        if (!Locked && !_closing) HandleInput(input);
    }

    /// <summary>Widgets, motions and the end-of-motion messages.</summary>
    public void Tick()
    {
        Stage.Update();
        Step();
        if (_slide is { Running: false })
        {
            _slide = null;
            if (_closing) { Group.Visible = false; Closed(); }     // message 0x20
            else Locked = false;                                    // message 0x10: 0x021B65E0
        }
    }

    /// <summary>vfunc 0x148(0x20): play the close motion; input stays locked.</summary>
    protected void Close()
    {
        _closing = true;
        Locked = true;
        _slide = Group.Attach(Tween.Position(Group, 0x100000, 0, 8, Tween.FlagWrap, repeat: false));
    }

    protected virtual void Step() { }
    protected abstract void HandleInput(InputState input);
    protected abstract void Closed();
    public virtual void Draw(IScreen screen) => Stage.Draw(screen);
}

/// <summary>
/// OptionInfoChara.cpp: OptionInfoChara_Create 0x02158E74 (work 0x4C), opened from row 3 (0x02158D60 →
/// FUN_021595A8).
///
/// Entries (+0x20, count +0x18): -1 (random), 0 (Jump), then every helper owned (save +0x8EC bits
/// 1..0x29); with no helper owned the list is just 0. A last entry closes the panel.
/// - List box (0x021AE114) at (0x48, 0x28), 0x88×0x70, rows of 0x10 (FUN_02159784): the row sprite
///   0xB20000 at (0x4C, 8) (priority 0x84), the name (jskfont, palette 6, priority 0x83); the cursor
///   0xB10006 at (0x46, 8) (0x021599C4/0x02159A40, priority 0x82); frame 0xB20001 at (0x98, 6), 0x85.
/// - Focus (FUN_02159F18) → FUN_02159DE4(character, message 0x24, 0x25 for random, 0x26 for the close
///   entry, with the entry's or the window's own character): a different character starts a 16-frame
///   countdown (+0x14) after which the helper window switches character (task 0x02159E2C).
/// - A (FUN_02159F98): SE 0x78/0; a character becomes +0x1D and the name label changes; message 0x1B;
///   close. B (FUN_0215A0AC): SE 0x78/1, message 0x1B with the window's character; close.
/// - Closed (FUN_02159E9C → FUN_02158820): undo the darkening, wait for the countdown, Option +0xA0 =
///   +0x1D.
/// The list is the ov12 list box jus_Class_021d12d8 (ctor 0x021AE114) set up in OptionInfoChara_Create:
/// size 0x88×0x70, rows 0x10, +0x13C scroll margin 1, +0x140 wrap 1, +0x141 page keys 1, +0x180 page 7.
/// - Up/Down (FUN_021AE8DC, key trigger message 0x80000002 while focused): index ∓1, wrapping to the other
///   end because +0x140 is set; each move goes through FUN_021B7714 (Option's key-sound hook, SE 0x78/3).
/// - Right/Left (+0x141, vfunc 0x1A4 = FUN_021AEDA4(±1)): a page of 7 (see <see cref="Page"/>).
/// - Set index (vfunc 0x198 = FUN_021AE228) scrolls by whole rows to keep a margin of one row
///   (see <see cref="Scroll"/>); set top (vfunc 0x1A0 = 0x021AEBD4) clamps to 0..count − page.
/// Not translated (unknown): the scroll bar (0x021AF358 / FUN_02159AA4 / FUN_02159D0C: sprites
/// 0xB10000/2/4) is not drawn. The names of the random and close entries come from the exported JUS
/// tables (ov12 0x021D4084, ov00 0x02161674).
/// </summary>
public sealed class InfoCharaScreen : OptionSubScreen
{
    private const int ListX = 0x48, ListY = 0x28, Rows = 7;     // +0x180 page = 7 (0x70 / 0x10)
    private const int RowH = 0x10, Height = 0x70, Margin = 1;    // +0x17C, +0xCE, +0x13C
    private readonly List<int> _entries = [];           // +0x20
    private readonly List<Widget> _rows = [];
    private readonly SpriteWidget _cursor;
    private int _focus, _top;
    private int _chosen, _windowChara;                  // +0x1D, +0x1E
    private int _pending, _shown, _countdown, _message; // +0x1C, +0x1F, +0x14, +0x10

    public IReadOnlyList<int> Entries => _entries;
    public int Selected => _focus;
    public int Chosen => _chosen;

    public InfoCharaScreen(OptionScene option, JusGame game) : base(option, game)
    {
        var data = game.Globals.Save.Image.Data;
        _entries.Add(-1);
        _entries.Add(0);
        for (int i = 1; i < 0x2A; i++)
            if ((BitConverter.ToUInt32(data, 0x8EC + (i >> 5) * 4) & (1u << (i & 31))) != 0) _entries.Add(i);
        if (_entries.Count == 2) _entries.RemoveAt(0);
        var frame = Group.Add(new SpriteWidget(option.InfoBank, option.InfoMotions, 0xB20001) { DrawPrio = 0x85000 });
        frame.SetPixelPosition(0x98, 6);
        for (int i = 0; i <= _entries.Count; i++)
        {
            var row = Group.Add(new Widget { DrawPrio = 0xA2000, TouchBox = (0, 0, 0x88, 0x10) });
            var spr = row.Add(new SpriteWidget(option.InfoBank, option.InfoMotions, 0xB20000) { DrawPrio = 0x84000 });
            spr.SetPixelPosition(0x4C, 8);
            var text = new TextCanvas(option.Font, 0x88, 0x10) { PaletteIndex = 6 };
            if (i < _entries.Count) text.Print(option.Info.Name(_entries[i]));
            else text.Print(CommonInfo.CloseName);                                   // ov00 0x02161674
            row.Add(new TextWidget(text) { DrawPrio = 0x83000 });
            _rows.Add(row);
        }
        _cursor = Group.Add(new SpriteWidget(option.DelBank, option.DelMotions, 0xB10006) { DrawPrio = 0x82000 });
        // FUN_021595A8
        _chosen = option.Helper;
        _windowChara = option.Info.Character;
        _pending = _shown = _chosen;
        _message = _chosen == -1 ? 0x25 : 0x24;
        int sel = _entries.IndexOf(_chosen);
        _focus = sel < 0 ? 0 : sel;
        option.Info.Show(_message);
        Scroll();                                                    // vfunc 0x198 (FUN_021AE228)
        Layout();
    }

    /// <summary>The scroll loops of FUN_021AE228 in whole rows (+0x18C = <see cref="_top"/> · row height ·
    /// 0x1000): scroll down while the margin row below the index is at or past the box's height
    /// (FUN_021ACE7C) and the list is not at its end (unsigned compare, as in the original); then scroll up
    /// while the margin row above the index is above the box and the top is not 0.</summary>
    private void Scroll()
    {
        int n = _rows.Count;
        while (RowH * (_focus + Margin) - _top * RowH >= Height)
        {
            if ((uint)(RowH * n - Height) < (uint)(RowH + _top * RowH)) break;
            _top++;
        }
        while (RowH * (_focus - Margin) - _top * RowH < 0 && _top * RowH - RowH >= 0) _top--;
    }

    /// <summary>vfunc 0x1A0 = 0x021AEBD4(top, 0): top &lt; 0 or count &lt; page → 0, above count − page → count − page.</summary>
    private void SetTop(int top)
    {
        int n = _rows.Count;
        _top = top < 0 || n < Rows ? 0 : Math.Min(top, n - Rows);
    }

    /// <summary>FUN_021AEDA4(dir): move a page (7) with wrap (+0x140); true when the index changed.</summary>
    private bool Page(int dir)
    {
        int n = _rows.Count, i1, i3;
        if (dir < 1)
        {
            i1 = _focus - Rows;
            i3 = _top - Rows;
            if (i1 < 0)
            {
                if (_focus == 0) { i1 = n - 1; i3 = n - Rows; }
                else { i1 = 0; i3 = 0; }
            }
        }
        else
        {
            i1 = _focus + Rows;
            i3 = _top + Rows;
            if (n < i1)
            {
                if (_focus == n - 1) { i1 = 0; i3 = 0; }
                else { i3 = n - Rows; i1 = n - 1; }
            }
        }
        i1 = Math.Min(i1, n - 1) < 0 ? 0 : Math.Min(i1, n - 1);
        i3 = Math.Min(i3, n - Rows) < 0 ? 0 : Math.Min(i3, n - Rows);
        if (i1 == _focus) return false;
        SetTop(i3);
        Focus(i1);
        return true;
    }

    private void Layout()
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].SetPixelPosition(ListX, ListY + (i - _top) * 0x10);
            _rows[i].Visible = i >= _top && i < _top + Rows;
        }
        _cursor.SetPixelPosition(ListX + 0x46, ListY + (_focus - _top) * 0x10 + 8);
    }

    protected override void HandleInput(InputState input)
    {
        uint trg = (uint)input.Trigger;
        if (input.TouchTrigger)
        {
            for (int i = 0; i < _rows.Count; i++)
                if (_rows[i].Visible && _rows[i].Contains(input.TouchX, input.TouchY))
                {
                    // 0x021B6FE4 with the widget defaults (+0xAA 0, +0xAB 1, +0xA5 0): the focused row is pressed,
                    // another row is only focused (FUN_021B7714(0x10000) → SE 0x78/3)
                    if (i == _focus) Press();
                    else { Game.Platform.Sound.PlayEffect(0x78, 3); Focus(i); }
                    return;
                }
        }
        if ((trg & 0x20) != 0)                                           // FUN_0215A0AC
        {
            Game.Platform.Sound.PlayEffect(0x78, 1);
            Request(_windowChara, 0x1B);
            Close();
            return;
        }
        // FUN_021AE8DC (message 0x80000002 = trigger | repeat): Down (2) before Up (1), then Right (4) / Left (8) pages
        int n = _rows.Count;
        uint tr = PadTR;
        if ((tr & 0x2) != 0) { Game.Platform.Sound.PlayEffect(0x78, 3); Focus(_focus < n - 1 ? _focus + 1 : 0); }
        if ((tr & 0x1) != 0) { Game.Platform.Sound.PlayEffect(0x78, 3); Focus(_focus < 1 ? n - 1 : _focus - 1); }
        if ((tr & 0x4) != 0 && Page(1)) Game.Platform.Sound.PlayEffect(0x78, 3);
        if ((tr & 0x8) != 0 && Page(-1)) Game.Platform.Sound.PlayEffect(0x78, 3);
        if ((tr & 0xF) != 0) return;
        if ((trg & 0x10) != 0) Press();
    }

    /// <summary>FUN_02159F18.</summary>
    private void Focus(int i)
    {
        _focus = i;
        Scroll();
        Layout();
        if (i == _entries.Count) Request(_windowChara, 0x26);
        else if (_entries[i] == -1) Request(_windowChara, 0x25);
        else Request(_entries[i], 0x24);
    }

    /// <summary>FUN_02159F98.</summary>
    private void Press()
    {
        Game.Platform.Sound.PlayEffect(0x78, 0);
        if (_focus == _entries.Count) { Request(_windowChara, 0x1B); Close(); return; }
        int c = _entries[_focus];
        if (_chosen == c) Request(_windowChara, 0x1B);
        else { _chosen = c; Request(_chosen, 0x1B); }
        Option.SetName(_chosen);
        Close();
    }

    /// <summary>FUN_02159DE4(this, character, message).</summary>
    private void Request(int chara, int message)
    {
        _message = message;
        if (_pending != chara) { _pending = chara; _countdown = 0x10; }
        if (_countdown != 0 && _shown != chara) return;
        Option.Info.Show(_message);
    }

    /// <summary>Task 0x02159E2C.</summary>
    protected override void Step()
    {
        if (_countdown == 0 || --_countdown != 0 || _pending == _shown) return;
        _shown = _pending;
        Option.Info.SetCharacter(_shown);
        Option.Info.Show(_message);
    }

    /// <summary>FUN_02158820: undo the darkening, wait for the countdown (+0x14), then take the choice.</summary>
    protected override void Closed() => Option.CloseSub(() =>
    {
        while (_countdown != 0) Step();
        Option.Helper = _chosen;                                         // +0xA0 = +0x1D
    });
}

/// <summary>
/// OptionSaveDelete.cpp: OptionSaveDelete_Create 0x0215A0E4 (work 0x2C), opened from row 4 (0x02158DCC →
/// FUN_0215A8D8).
///
/// Panel 0xB10009 at (152, 96) (priority 0x82); with progress flag 0x10 clear the cover sprites
/// 0xB1000A/B/C, with 0x20 clear 0xB1000D (0x81) mark the locked rows. Six rows (table 0x021601A4:
/// {focus handler, position, box, message handler}) at x 153, y 47/70/93/116/139/160 (static initializer
/// 0x02160794), boxes (−82, −11)–(82, 10) and (−32, −11)–(32, 10) for the last; rows 0–2 are disabled
/// without flag 0x10, row 3 without flag 0x20 (vfunc 0x148(8)). The focused row shows message
/// 0x1D + row (0x0215ACD4), the last 0x23 (0x0215ACFC). The cursor 0xB10007 (0xB10008 on the last row)
/// glows like Option's.
/// A on rows 0–4 (0x0215AD9C / AD20 / AE18 / AE94 / AF10): SE 0x78/0 and FUN_0215AABC — the confirmation
/// window (CommonWindow 0x021BA49C on main BG3, messages 0x79 then 0x7A, both must be answered yes) with
/// everything darkened (FUN_0215ABDC(0x37, −8)); yes twice sets Option +0xA4 = 2 / 1 / 3 / 4 / 5 and
/// leaves Option (FUN_021586AC). The last row (0x0215AF8C, SE 0x78/0) and B (FUN_0215B008, SE 0x78/1)
/// close the panel; closed (FUN_0215AC08 → FUN_021587B8): undo the darkening, message 0x1C.
/// Up/down follow the rows' links (FUN_02158158 / FUN_02158194 in OptionSaveDelete_Create: row 0 ↔ row 5
/// wrap) and skip disabled rows: FUN_021B74BC follows the link (FUN_021B6388) while the target has state
/// flag 8, up to 0x65 times.
/// The confirmation is <see cref="CommonWindowYesNo"/> (messages 0x79 and 0x7A are type 1: the cursor
/// starts on button 1 = no).
/// </summary>
public sealed class SaveDeleteScreen : OptionSubScreen
{
    private static readonly int[] RowY = [0x2F, 0x46, 0x5D, 0x74, 0x8B, 0xA0];
    private static readonly int[] Codes = [2, 1, 3, 4, 5];
    private readonly Widget[] _rows = new Widget[6];
    private readonly bool[] _enabled = new bool[6];
    private readonly SpriteWidget _cursor;
    private readonly PaletteAnimation _glow;
    private int _focus;
    private int _confirm;                                // 0 none, else the message being asked (0x79/0x7A)

    public int Selected => _focus;
    public int ConfirmMessage => _confirm;
    public bool IsEnabled(int row) => _enabled[row];

    public SaveDeleteScreen(OptionScene option, JusGame game) : base(option, game)
    {
        uint flags = game.Globals.Save.ProgressFlags;
        var panel = Group.Add(new SpriteWidget(option.DelBank, option.DelMotions, 0xB10009) { DrawPrio = 0x82000 });
        panel.SetPixelPosition(0x98, 0x60);
        var covers = new List<int>();
        if ((flags & 0x10) == 0) covers.AddRange([0xB1000A, 0xB1000B, 0xB1000C]);
        if ((flags & 0x20) == 0) covers.Add(0xB1000D);
        foreach (int id in covers)
        {
            var c = Group.Add(new SpriteWidget(option.DelBank, option.DelMotions, id) { DrawPrio = 0x81000 });
            c.SetPixelPosition(0x98, 0x60);
        }
        for (int i = 0; i < 6; i++)
        {
            _rows[i] = Group.Add(new Widget { DrawPrio = 0xA1000, TouchBox = i < 5 ? (-82, -11, 82, 10) : (-32, -11, 32, 10) });
            _rows[i].SetPixelPosition(0x99, RowY[i]);
            _enabled[i] = i switch { < 3 => (flags & 0x10) != 0, 3 => (flags & 0x20) != 0, _ => true };
        }
        _cursor = Group.Add(new SpriteWidget(option.DelBank, option.DelMotions, 0xB10007) { DrawPrio = 0x80000 });
        _glow = new PaletteAnimation(option.DelBank.Texture, 0x11, 0xF, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };
        _focus = Array.IndexOf(_enabled, true);                          // FUN_0215A8D8
        Focus(_focus);
    }

    private void Focus(int i)
    {
        _focus = i;
        _cursor.X = _rows[i].X;
        _cursor.Y = _rows[i].Y;
        int id = i == 5 ? 0xB10008 : 0xB10007;                           // 0x0215AA18
        if (_cursor.MotionId != id) _cursor.SetMotion(id);
        Option.Info.Show(i == 5 ? 0x23 : 0x1D + i);
    }

    private int Next(int dir)
    {
        int i = _focus;
        do i = (i + dir + 6) % 6; while (!_enabled[i]);
        return i;
    }

    protected override void HandleInput(InputState input)
    {
        uint trg = (uint)input.Trigger;
        if (_confirm != 0) return;                                       // panel locked by FUN_0215AABC (0x021B65D8)
        if (input.TouchTrigger)
        {
            for (int i = 0; i < 6; i++)
                if (_enabled[i] && _rows[i].Contains(input.TouchX, input.TouchY))
                {
                    // 0x021B6FE4, widget defaults: focused row → press, other row → focus with SE 0x78/3
                    if (i == _focus) Press();
                    else { Game.Platform.Sound.PlayEffect(0x78, 3); Focus(i); }
                    return;
                }
        }
        if ((trg & 0x20) != 0)                                           // FUN_0215B008
        {
            Game.Platform.Sound.PlayEffect(0x78, 1);
            Close();
            return;
        }
        if ((trg & 0x1) != 0) { Game.Platform.Sound.PlayEffect(0x78, 3); Focus(Next(-1)); }
        else if ((trg & 0x2) != 0) { Game.Platform.Sound.PlayEffect(0x78, 3); Focus(Next(1)); }
        else if ((trg & 0x10) != 0) Press();
    }

    private void Press()
    {
        Game.Platform.Sound.PlayEffect(0x78, 0);
        if (_focus == 5) { Close(); return; }                            // 0x0215AF8C
        _confirm = 0x79;                                                 // FUN_0215AABC: lock the panel, darken,
        Option.DimSprites = true;                                        // FUN_0215ABDC(0x37, −8)
        _window.Show(0x79);                                              // 0x021BAC28(w, 0x79, 0…)
    }

    /// <summary>The confirmation window, created by OptionSaveDelete_Create (0x021BA49C(0, 3, 1)).</summary>
    private CommonWindowYesNo? _windowField;
    private CommonWindowYesNo _window => _windowField ??= new CommonWindowYesNo(Game);
    public CommonWindowYesNo Window => _window;

    /// <summary>The glow, then FUN_0215AABC's wait loop: each frame until FUN_021BAD2C reports the end; yes
    /// (FUN_021BACFC: button 0) on 0x79 asks 0x7A; yes on both → +0xA4 = code and leave Option (FUN_021586AC);
    /// otherwise unlock and refocus the panel (0x021B65E0, 0x021B6214) and undo the darkening
    /// (FUN_0215ABDC(0x36, −8)).</summary>
    protected override void Step()
    {
        _glow.Update();
        if (_confirm == 0) return;
        _window.Update(Game.Platform.Input);
        if (!_window.Ended) return;
        if (_window.Yes && _confirm == 0x79)
        {
            _confirm = 0x7A;
            _window.Show(0x7A);
            return;
        }
        bool yes = _window.Yes;
        _confirm = 0;
        if (yes)
        {
            Option.ExitCode = Codes[_focus];                             // +0xA4
            Option.Leave();
            Locked = true;
        }
        else Option.DimSprites = false;
    }

    protected override void Closed() => Option.CloseSub();

    public override void Draw(IScreen screen)
    {
        base.Draw(screen);
        if (_confirm == 0) return;
        _window.Draw(screen);
    }
}

/// <summary>
/// The yes/no use of CommonWindow (CommonWindow.cpp, ov12; ctor 0x021BA49C, show 0x021BAC28, window task
/// FUN_021BAD90 → 0x021BB6DC → 0x021BB7F4 → 0x021BBB48 → 0x021BBCCC → 0x021BBD28). bin/commwin.bin has a
/// 0x24-byte record per message: +0 rows, +1 columns, +2 u16 type (1 = two buttons, 2 = three).
/// - Show (0x021BAC28 + FUN_021BAD90, first task frame): widget input locked (FUN_021B65BC); the cursor is 2
///   for type 2 and 1 otherwise, and that button is focused (FUN_021B6214; no sound while locked). Type 1
///   disables button 2 (FUN_021BBE54(w, 0): vfunc 0x148(8)) and places the buttons at x 0x38 + 0x50·i,
///   y = window y + (height &gt;&gt; 3)·8 − 0x20, window y = 0x60 − height/2, height = rows·16 + 16 (+0x18 for
///   types 1/2, +8 for types 3, 4, 6–9; FUN_021BAD90); a button's touch box is (0, 0)–(0x40, 0x18)
///   (FUN_021B85EC).
/// - Open slide 0x021BB7F4: 8 frames (+0x9D 1..8), then input unlocked (FUN_021B65CC).
/// - Buttons (ctor): links Right i → i+1 and Left i+1 → i (vfunc 0x160), +0xB1 = 1, handler +0xE4 =
///   FUN_021BBC5C: focus (flag 1) → SE 0x78/3 unless input is locked; press (flag 4) → +0xA6 = 1, +0xA0 = the
///   button index, FUN_021B7170, SE 0x78/0. Keys reach the focused button through FUN_021B74BC (message
///   0x80000000 = trigger, +0xA5 = 0): Left/Right follow the link past disabled buttons with the key sound
///   (FUN_021B7714: Option's hook FUN_021582C0 plays SE 0x78/3 for keys 4/8), A (default key mask 0x10,
///   ctor 0x021B4C04) presses. B is not bound to anything. Touch (0x021B6FE4, defaults +0xAA 0, +0xAB 1): the
///   focused button is pressed, another one is focused (FUN_021B7714(0x10000): SE 0x78/3 through the hook).
/// - 0x021BBB48 waits for +0xA6, then 0x021BBCCC (one frame) and the close slide 0x021BBD28 (8 frames), which
///   sets +0xA7 (FUN_021BAD2C = ended) and unlocks input. Yes = +0xA0 == 0 (FUN_021BACFC).
/// Not translated: the window's drawing (frame tiles, text, cursor sprites); the port draws a plain box
/// with the message number and the button indices.
/// </summary>
public sealed class CommonWindowYesNo(JusGame game)
{
    private enum Step { Idle, Setup, Layout, Open, Wait, CloseStart, Close, Done }

    private readonly byte[] _records = game.Platform.Assets.Read("bin/commwin.bin");
    private Step _step = Step.Idle;
    private int _n, _type, _rows;
    private bool _locked, _pressed;                     // FUN_021B65BC/CC; +0xA6
    private readonly bool[] _disabled = new bool[3];

    public int Message { get; private set; }
    /// <summary>The focused button.</summary>
    public int Cursor { get; private set; }
    /// <summary>+0xA0: the pressed button (−1 before an answer).</summary>
    public int Answer { get; private set; } = -1;
    /// <summary>FUN_021BAD2C: the window has closed after an answer.</summary>
    public bool Ended => _step == Step.Done;
    public bool Yes => Answer == 0;
    /// <summary>Open and taking input.</summary>
    public bool Waiting => _step == Step.Wait && !_locked;

    public void Show(int message)
    {
        Message = message;
        _rows = _records[message * 0x24];
        _type = BitConverter.ToUInt16(_records, message * 0x24 + 2);
        _step = Step.Setup;
        _n = 0;
        _pressed = false;
        Answer = -1;
    }

    private int Height => _rows * 16 + 16 + (_type is 1 or 2 ? 0x18 : 0) + (_type is 3 or 4 or 6 or 7 or 8 or 9 ? 8 : 0);
    private int ButtonY => 0x60 - Height / 2 + (Height >> 3) * 8 - 0x20;

    public void Update(InputState input)
    {
        if (Waiting) HandleInput(input);
        switch (_step)
        {
            case Step.Setup:                                            // FUN_021BAD90
                _locked = true;
                Cursor = _type == 2 ? 2 : 1;
                _disabled[0] = _disabled[1] = false;
                _disabled[2] = _type != 2;                              // FUN_021BBE54
                _step = Step.Layout;
                break;
            case Step.Layout:                                           // 0x021BB6DC
                _step = Step.Open;
                break;
            case Step.Open:                                             // 0x021BB7F4
                if (++_n >= 8) { _n = 0; _locked = false; _step = Step.Wait; }
                break;
            case Step.Wait:                                             // 0x021BBB48
                if (_pressed) _step = Step.CloseStart;
                break;
            case Step.CloseStart:                                       // 0x021BBCCC
                _step = Step.Close;
                break;
            case Step.Close:                                            // 0x021BBD28
                if (++_n >= 8) { _n = 0; _locked = false; _step = Step.Done; }
                break;
        }
    }

    private void HandleInput(InputState input)
    {
        var snd = game.Platform.Sound;
        if (input.TouchTrigger)
        {
            int y0 = ButtonY;
            for (int i = 0; i < 3; i++)
            {
                int x0 = 0x38 + 0x50 * i;
                if (_disabled[i] || input.TouchX < x0 || input.TouchX > x0 + 0x40 || input.TouchY < y0 || input.TouchY > y0 + 0x18) continue;
                if (i == Cursor) { Press(); return; }
                snd.PlayEffect(0x78, 3);                                // FUN_021B7714(0x10000)
                Focus(i);
                return;
            }
        }
        uint trg = (uint)input.Trigger;
        if ((trg & 0x10) != 0) { Press(); return; }
        int dir = (trg & 0x4) != 0 ? 1 : (trg & 0x8) != 0 ? -1 : 0;
        if (dir == 0) return;
        int t = Cursor + dir;
        while (t is >= 0 and < 3 && _disabled[t]) t += dir;              // FUN_021B74BC skips disabled targets
        if (t is < 0 or > 2) return;
        snd.PlayEffect(0x78, 3);                                        // FUN_021B7714 (hook, key 4/8)
        Focus(t);
    }

    private void Focus(int i)
    {
        Cursor = i;
        if (!_locked) game.Platform.Sound.PlayEffect(0x78, 3);          // FUN_021BBC5C, flag 1
    }

    private void Press()
    {
        _locked = true;                                                 // +0xB1 = 1: DAT_021D5160 = −1
        _pressed = true;                                                // +0xA6
        Answer = Cursor;                                                // +0xA0
        game.Platform.Sound.PlayEffect(0x78, 0);                        // FUN_021BBC5C, flag 4
    }

    public void Draw(IScreen screen)
    {
        if (_step is Step.Idle or Step.Done) return;
        var px = screen.Pixels;
        int top = 0x60 - Height / 2;
        for (int y = Math.Max(0, top); y < Math.Min(IScreen.Height, top + Height); y++)
            for (int x = 16; x < 240; x++) px[y * IScreen.Width + x] = 0xFF202838;
        screen.DrawText(24, top + 8, $"CommonWindow 0x{Message:X2}");
        for (int i = 0; i < 3; i++)
            if (!_disabled[i])
                screen.DrawText(0x38 + 0x50 * i + 8, ButtonY + 8, i == Cursor ? $"[{i}]" : $" {i} ");
    }
}
