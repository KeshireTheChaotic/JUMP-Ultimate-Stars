using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Net.Comm;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// Scene 8 Input (Input.cpp, Input_Add 0x0215F41C; ov05 up to 0x02161184). The Arg is the mode, an index into the
/// mode records 0x0216D6C0 (5 × 0x18; <c>Data</c> range 0216D6A0): +0 / +4 the caret-move arrows {u16 motion, u8 x,
/// u8 y}, +8 header motion, +9 caption motion, +0xA message, +0xB background digit, +0xC text lines, +0xD glyphs per
/// line, +0xE maximum length, +0xF 4 × {u8 x, u8 y} line positions (line i: entry i % 4, y + (i / 4) · 0x18).
/// Mode 0 new deck name (clears the temporary deck 0x020AFF4C), 1 rename the save deck [0x020AFEB4], 2 the player
/// name (player record 0 +0x14), 3 a number for Wi-Fi registration, 4 a deck password.
///
/// Translated:
/// - Input_Add: archives input/input.aar, common/button.aar, input/obj.aar, input/obj_b.aar (0x021709F4); main
///   engine on the top screen (FUN_02043264(0)). Top: input/mode_bg&lt;n&gt; on BG3 (y −0x90; task FUN_021606C0: +0x12
///   per frame, once past 0 it is set to 0 and the message lines are shown), input/txt_bg&lt;n&gt; on BG2 (x −0x100;
///   task FUN_02160734: +0x20 per frame, then 0 and in mode 4 the down arrow is shown; mode 4 starts at y 8), the
///   message's first ≤ 3 lines (func_0x021BAD40 / 0x021BAD54) at (0x10, 0x50 or 0x28 in mode 4, + 0x10 · i), one
///   text widget per line (children of txt_bg), header (0x80, 0) and caption (0x80, 0x60; child of mode_bg), the
///   caret 0x80000A and the two caret-move arrows (children of txt_bg), the scroll arrows 0x80000B (0xF2, 0x52) /
///   0x80000C (0xF2, 0xB2). Bottom: input/input_bg0 (BG2), input/input_bg1 (BG3, the symbol page), input/input_font
///   (BG1; position per page 0x0216D6B4) and the map copy of 15 entries (mode 3: input_bg1 +0x162 → entry 0xA1;
///   else input_font +0xC2 → entry 0x71; FUN_02029C68).
/// - Widgets (the ALWidget engine as it is used here; see <see cref="AlWidgetState"/> for the engine pieces):
///   control group (records 0x02170BC8, 13 × 0x24: u32 bank, u32 idle motion, u32 pressed motion, u32 shortcut key,
///   s16 x, s16 y, s16 box[4] (written by the static initializer 0x0216E6CC), u32 handler 0x02160D30, s8 skin;
///   controls 0..2 are not created in mode 3, control 7 neither), linked Left (8) / Right (4) as a ring over the
///   first .. 6; it slides in (show motion 0x803001: x −0x100 → 0 over 8 frames, 'LI'). Key group: 80 keys from the
///   template 0x02170A10 (box written by 0x0216E6CC) at (0x10 + 0x18·c (+7 past column 4), 0x30 + 0x10·r), linked
///   Left / Right within a row and Up (1) / Down (2) within a column, +0xAA = 1. Key focus callback FUN_02160FD8
///   (Up from row 0 → control 0x0216D6A8[c], current group +0x58 = controls); control callback FUN_02160CEC (Down,
///   except controls 0..4 in mode 3 → key 0x0216D6A0[id] of row 0, +0x58 = keys, SE 0x78/3).
/// - Input per frame (FUN_021B74BC on the focused widget, touch FUN_021B6FE4, shortcut keys in the widget update
///   0x021B54C4), locks (FUN_021B712C), presses (FUN_021B59A4: controls have +0xB1, keys lock for 2 frames), the
///   handlers: controls 0x02160D30 at the end of their pressed motion, keys FUN_02161028 at the press (+ FUN_021B7170).
/// - Text: FUN_02161028 (overwrite before the end, append at the end, marks FUN_02160A48), 0x02160D30 (page
///   FUN_021607A4, backspace, caret left / right, submit, back), the per-frame task FUN_021600C0 (redraw the caret's
///   line, caret and arrow positions, mode-4 scroll rows and the 6 px per frame scroll).
/// - Leaving: FUN_021605B0 (window via func_0x021BAC28, groups locked), FUN_021605F8 (by message id / answer),
///   FUN_02160674 / FUN_02160698 (refocus +0x58, unlock), FUN_021603FC / FUN_02160418 (fade, commit per mode, exit
///   code DAT_020AFCB8 = +8).
/// - Mode 3: a friend code goes on the friend list (<see cref="WiFiGame.AddFriendCode"/>); message 0x34 / 0x35 / 0x36 / 0x46.
/// - Mode 4: <see cref="DeckPassword.Check"/> (FUN_02161D6C) and <see cref="DeckPassword.Store"/>.
///
/// Not translated:
/// - The focus skins (ALWidgetBase::RegistSkin 0x021B3B7C with the draw links FUN_02160B50 / 0x02160BA8 / 0x02160C00,
///   their callbacks FUN_02160C58 / FUN_02160CBC, and the per-control instances FUN_021B7744): the port draws the
///   registered skin sprite (control record +0x20: 1 = 0x801011, 2 = 0x801012 at (0, −1); keys 0x801010 at (1, 0)
///   with CommonPaletteAnime kind 5 on colour 0x41) on the focused widget of the focused group. FUN_02160C58's SE follows
///   the engine's timing (<see cref="FocusFollow{T}"/>).
/// - Whether 0x80000002 (repeat) pad messages reach the shortcut controls (vfunc_31 0x021B6470; the listener list of
///   FUN_02028F98 is not read): shortcuts fire on the trigger only (0x021B54C4).
/// - Layer composition: BG priorities from the create calls (mode_bg 0, txt_bg 3, text BG1 0; input_bg 3, font 2);
///   the OBJ priority bits are not read, sprites are drawn above the BGs by DrawPrio. No window clips the text.
/// </summary>
public sealed class InputScene : ISceneTask
{
    private enum Phase { FadeIn, Main, Window, Resume, ResumeUnlock, FadeOut }

    private sealed class Group
    {
        public bool Focus;                                   // flag 1
        public bool Locked;                                  // +0xA8 (0x021B65D8 / 0x021B65E0)
        public Widget? Child;                                // the child with flag 1
        public int X;                                        // position (control group: the slide)
    }

    private sealed class Widget
    {
        public required int Id;                              // +0x124
        public required Group G;
        public required bool Key;
        public int X, Y;
        public short X0, Y0, X1, Y1;                         // collision box (ALCollisionImp::vfunc_22, half-open)
        public readonly List<(int Mask, Widget? Target)> Links = [];   // vfunc 0x160 / 0x164
        public bool Locked;                                  // +0xA8
        public bool Focus;                                   // flag 1
        public bool Pressed;                                 // flag 4
        public bool Aa, Ab = true;                           // +0xAA, +0xAB (ctor default 1)
        public bool LockAll;                                 // +0xB1
        public int Shortcut;                                 // +0xC0 list (FUN_021B77A8)
        public SpriteActor? Sprite;
        public int Idle, PressMotion, Skin, Prio;
    }

    private readonly JusGame _game;
    private Phase _phase = Phase.FadeIn;
    private bool _halted;
    private int _frame, _lockUntil;                          // DAT_02093C24 / DAT_021D5160 (frame form)

    private readonly byte[] _rec = new byte[0x18];           // +0x0C: 0x0216D6C0 + mode · 0x18
    private readonly byte[] _ctlToKey = new byte[7], _keyToCtl = new byte[10], _fontPos = new byte[12];
    private byte[][] _keyRows = [], _marks = [], _markA = [], _markB = [];
    private byte[] _space = [];

    // work (Input_Add, 1000 bytes)
    private int _code;                                       // +0x08
    private readonly byte[] _value = new byte[0x101];        // +0x2B7
    private short _length, _caret;                           // +0x2AE, +0x2B0
    private sbyte _page, _caretLine;                         // +0x2B2, +0x2B3
    private sbyte _prevRow, _row, _scroll;                   // +0x2B4..+0x2B6
    private bool _redraw = true, _leftPulse, _rightPulse, _scrolling;   // +0x3E1, +0x3E3, +0x3E4, +0x3E5
    private Group _current = null!;                          // +0x58
    private byte[][] _lineText = [];                         // the text widgets +0x1DC
    private bool _messageVisible;

    private readonly Group _ctl = new(), _keys = new();
    private readonly Widget?[] _controls = new Widget?[13];
    private readonly Widget[] _keyW = new Widget[80];
    private int _ctlSlide;                                    // the control group's motion time (frames)
    private readonly FocusFollow<Widget> _follow = new();
    private readonly PadRepeat _pad = new();

    // art
    private TileBackground _modeBg = null!, _txtBg = null!, _bg0 = null!, _bg1 = null!, _font = null!;
    private readonly Dictionary<int, (DstxBank Bank, AlmtMotionSet Motions)> _banks = [];
    private AlftFont _alft = null!;
    private CommWinMessages _messages = null!;
    private Ov05MessageWindow _window = null!;
    private int _modeBgY = -0x90, _txtX = -0x100, _txtY;
    private SpriteActor _header = null!, _caption = null!, _caretSprite = null!, _up = null!, _down = null!;
    private readonly SpriteActor[] _arrows = new SpriteActor[2];
    private readonly (int X, int Y)[] _arrowPos = new (int, int)[2];
    private (int X, int Y) _caretPos;
    private bool _upVisible, _downVisible;
    private SpriteActor _skin1 = null!, _skin2 = null!, _skin3 = null!;
    private PaletteAnimation? _skinPulse;
    private readonly List<byte[]> _messageLines = [];

    public int Mode { get; }
    public bool Finished { get; private set; }
    /// <summary>The window message shown, if any (for tests).</summary>
    public int? Message => _window.Open ? _window.MessageId : null;
    public Ov05MessageWindow Window => _window;
    public int Page => _page;
    public int Caret => _caret;
    public int Length => _length;
    public int ScrollRows => _scroll;
    public int TextY => _txtY;
    public bool UpArrowVisible => _upVisible;
    public bool DownArrowVisible => _downVisible;
    /// <summary>The main task runs and input is not locked.</summary>
    public bool Ready => _phase == Phase.Main && !AlWidgetState.InputLockAll;
    public byte[] ValueBytes => _value.AsSpan(0, _length * 2).ToArray();
    private Widget? Leaf => _ctl.Focus ? _ctl.Child : _keys.Focus ? _keys.Child : null;
    public int FocusedKey => Leaf is { Key: true } w ? w.Id : -1;
    public int FocusedControl => Leaf is { Key: false } w ? w.Id : -1;
    /// <summary>The key's position (for touch tests).</summary>
    public (int X, int Y) KeyPosition(int id) => (_keyW[id].X + _keys.X, _keyW[id].Y);
    public (int X, int Y) ControlPosition(int id) => _controls[id] is { } w ? (w.X + _ctl.X, w.Y) : (-1, -1);
    public bool KeyLocked(int id) => Locked(_keyW[id]);

    private int Lines => _rec[0xC];
    private int Cols => _rec[0xD];
    private int Max => _rec[0xE];
    private (int X, int Y) LinePos(int i) => (_rec[0xF + (i & 3) * 2], _rec[0x10 + (i & 3) * 2] + (i >> 2) * 0x18);

    public InputScene(JusGame game, int mode)
    {
        _game = game;
        Mode = mode;
        var t = game.Tables;
        if (mode is < 0 or > 4)
        {   // Input_Add indexes 0x0216D6C0 without a bound; past mode 4 it reads J Power's data
            Halt($"Input: mode {mode} is outside the mode records 0x0216D6C0");
            return;
        }
        var ranges = t?.ReadOv05(0x0216D6A0u, 0x98);
        var ctlRecs = t?.ReadOv05(0x02170BC8u, 13 * 0x24);
        var keyRec = t?.ReadOv05(0x02170A10u, 0x24);
        var space = t?.ReadOv05(0x0217112Cu, 4);
        if (ranges is null || ctlRecs is null || keyRec is null || space is null || t!.InputKeyRows is null
            || t.InputMarks is null || t.InputMarkA is null || t.InputMarkB is null)
        {
            Halt("Input: tables 0x0216D6A0 / 0x02170BC8 / 0x02170A10 / 0x02170A84 not in the data (re-run `jus extract`)");
            return;
        }
        ranges.AsSpan(0, 7).CopyTo(_ctlToKey);
        ranges.AsSpan(8, 10).CopyTo(_keyToCtl);
        ranges.AsSpan(0x14, 12).CopyTo(_fontPos);
        ranges.AsSpan(0x20 + mode * 0x18, 0x18).CopyTo(_rec);
        _keyRows = t.InputKeyRows; _marks = t.InputMarks; _markA = t.InputMarkA; _markB = t.InputMarkB;
        _space = space;

        AlWidgetState.InputLockAll = true;                                   // func_0x021B65BC
        var assets = game.Platform.Assets;
        var r = new ResourceManager(assets);
        r.Mount("input/input.aar");                                          // FUN_020101F4
        _window = new Ov05MessageWindow(game, _messages = CommWinMessages.Load(assets), _alft = AlftFont.Load(assets, "font/jskfont.aft"));   // func_0x021BA49C(1, 0, 1); func_0x021CAA0C
        string digit = ((char)('0' + _rec[0xB])).ToString();
        _modeBg = VsSceneArt.Background(r, $"input/mode_bg{digit}");        // BG3, prio 0, 0x20 × 0x20
        _txtBg = VsSceneArt.Background(r, $"input/txt_bg{digit}");          // BG2, prio 3, 0x40 × 0x20
        if (mode == 4) _txtY = 8;                                            // FUN_02150A10… y 0x8000
        int count = Math.Min(3, _messages.LineCount(_rec[0xA]));             // func_0x021BAD40
        for (int i = 0; i < count; i++) _messageLines.Add(_messages.Line(_rec[0xA], i));   // func_0x021BAD54
        foreach (var a in new[] { "Common/button.aar", "input/obj.aar", "input/obj_b.aar" }) r.Mount(a);   // 0x021709F4 ("common/button.aar")
        _lineText = new byte[Lines][];
        for (int i = 0; i < Lines; i++) _lineText[i] = [];                   // FUN_0215E660(font, "" 0x0217109C, …)

        // top OBJs (display 0x0203B3E4)
        _header = Sprite(r, 0x800000, 0x800000 + _rec[8]);                   // (0x80, 0), prio 0x1D
        _caption = Sprite(r, 0x800000, 0x800000 + _rec[9]);                  // (0x80, 0x60), prio 0x1F, child of mode_bg
        _caretSprite = Sprite(r, 0x800000, 0x80000A);                         // prio 0x1E, child of txt_bg
        _up = Sprite(r, 0x800000, 0x80000B);                                  // (0xF2, 0x52), prio 0x1E, hidden
        _down = Sprite(r, 0x800000, 0x80000C);                                // (0xF2, 0xB2), prio 0x1E, hidden
        for (int i = 0; i < 2; i++)
        {
            _arrows[i] = Sprite(r, 0x800000, 0x800000 + BinaryPrimitives.ReadUInt16LittleEndian(_rec.AsSpan(i * 4)));   // prio 0x5F
            _arrowPos[i] = (_rec[i * 4 + 2], mode == 4 ? 0x48 : _rec[i * 4 + 3]);
        }
        // bottom BGs (layers 0x0203B424)
        _bg0 = VsSceneArt.Background(r, "input/input_bg0");                  // BG2, prio 3, visible
        _bg1 = VsSceneArt.Background(r, "input/input_bg1");                 // BG3, prio 3, hidden
        _bg1.Visible = false;
        _font = VsSceneArt.Background(r, "input/input_font");                // BG1, prio 2
        if (mode == 3) Array.Copy(_bg1.Map.Entries, 0xB1, _bg1.Map.Entries, 0xA1, 15);   // +0x162 → entry 0xA1
        else Array.Copy(_font.Map.Entries, 0x61, _font.Map.Entries, 0x71, 15);           // +0xC2 → entry 0x71

        // skins (FUN_02160AE0 + func_0x021B3B7C): 1 = 0x801011 (0, −1), 2 = 0x801012 (0, −1), 3 = 0x801010 (1, 0)
        _skin1 = Sprite(r, 0x801000, 0x801011);
        _skin2 = Sprite(r, 0x801000, 0x801012);
        _skin3 = Sprite(r, 0x801000, 0x801010);
        // CommonPaletteAnime_Create(skin 3 palette, 0x41, 1, 5, 0x80): +0x18 0x870, +0x16 0x8DF, +0x1A 0x14, +0x1C 3, +0x1B 1
        _skinPulse = new PaletteAnimation(_skin3.Bank.Texture, 0x41, 1, 5) { P16 = 0x8DF, P18 = 0x870, P1A = 0x14, Flags1C = 3, Dir1B = 1 };

        // control group (DAT_021D5154 = 1; ALWidgetBaseImp::Create(work, 0xE0, 0))
        int first = mode == 3 ? 3 : 0;
        for (int i = first; i < 13; i++)
        {
            if (mode == 3 && i == 7) continue;
            var rec = ctlRecs.AsSpan(i * 0x24, 0x24);
            int bank = BinaryPrimitives.ReadInt32LittleEndian(rec);
            int idle = BinaryPrimitives.ReadInt32LittleEndian(rec[4..]);
            var w = new Widget
            {
                Id = i, G = _ctl, Key = false,
                X = BinaryPrimitives.ReadInt16LittleEndian(rec[0x10..]), Y = BinaryPrimitives.ReadInt16LittleEndian(rec[0x12..]),
                X0 = BinaryPrimitives.ReadInt16LittleEndian(rec[0x14..]), Y0 = BinaryPrimitives.ReadInt16LittleEndian(rec[0x16..]),
                X1 = BinaryPrimitives.ReadInt16LittleEndian(rec[0x18..]), Y1 = BinaryPrimitives.ReadInt16LittleEndian(rec[0x1A..]),
                Idle = idle, PressMotion = BinaryPrimitives.ReadInt32LittleEndian(rec[8..]),
                Shortcut = BinaryPrimitives.ReadInt32LittleEndian(rec[0xC..]),
                Skin = (sbyte)rec[0x20] != 0 ? (sbyte)rec[0x20] : 1,
                Prio = i < 7 ? 0x9F : 0x7F,
                LockAll = true,                                              // +0xB1 = 1
                Sprite = Sprite(r, bank, idle),                              // FUN_0215E2D4(display 0x0203B3F4, …)
            };
            if (w.Shortcut != 0) { w.Aa = true; w.Ab = false; }               // FUN_0215E9E4
            _controls[i] = w;
        }
        for (int i = first; i < 6; i++) { Link(_controls[i + 1]!, 8, _controls[i]); Link(_controls[i]!, 4, _controls[i + 1]); }
        Link(_controls[first]!, 8, _controls[6]);
        Link(_controls[6]!, 4, _controls[first]);
        _controls[12]!.Aa = true; _controls[12]!.Ab = false;                 // puVar3[0x24] +0xAA = 1, +0xAB = 0
        SetFocus(_controls[first]!);                                         // func_0x021B6214(control, 1)
        FocusGroup(_ctl);                                                    // func_0x021B6214(group, 1); SetState(0x10): slide 0x803001

        // key group (DAT_021D5154 = 3; template 0x02170A10)
        short k0 = BinaryPrimitives.ReadInt16LittleEndian(keyRec.AsSpan(0x14)), k1 = BinaryPrimitives.ReadInt16LittleEndian(keyRec.AsSpan(0x16));
        short k2 = BinaryPrimitives.ReadInt16LittleEndian(keyRec.AsSpan(0x18)), k3 = BinaryPrimitives.ReadInt16LittleEndian(keyRec.AsSpan(0x1A));
        for (int row = 0; row < 8; row++)
            for (int c = 0; c < 10; c++)
                _keyW[row * 10 + c] = new Widget
                {
                    Id = row * 10 + c, G = _keys, Key = true, Aa = true,         // +0xAA = 1
                    X = c * 0x18 + 0x10 + (c > 4 ? 7 : 0), Y = row * 0x10 + 0x30,
                    X0 = k0, Y0 = k1, X1 = k2, Y1 = k3,
                };
        for (int row = 0; row < 8; row++)
            for (int c = 0; c < 9; c++) { Link(K(row, c + 1), 8, K(row, c)); Link(K(row, c), 4, K(row, c + 1)); }
        for (int row = 0; row < 7; row++)
            for (int c = 0; c < 10; c++) { Link(K(row + 1, c), 1, K(row, c)); Link(K(row, c), 2, K(row + 1, c)); }
        SetFocus(_keyW[0]);                                                  // func_0x021B6214(key 0, 1)
        FocusGroup(_keys);                                                   // func_0x021B6214(key group, 1)
        _current = _keys;                                                    // +0x58 = +0x94

        switch (mode)
        {
            case 0:                                                          // FUN_02078AA0(FUN_02070D14(0))
                ComicDeck.ClearRecord(DeckSaveData.TempDeck(game.Globals));
                break;
            case 1:                                                          // FUN_02071F10([0x020AFEB4]) +0x40, 0x1A bytes
                DeckSaveData.Deck(game.Globals.Save.Image.Data, game.Globals.Battle.Raw[0x24]).Slice(0x40, 0x1A).CopyTo(_value);
                _caret = _length = (short)StrLen(_value);                    // FUN_02074294
                break;
            case 2:                                                          // FUN_02070CDC(0) +0x14, 0x20 bytes
                game.Globals.PlayerRecords.Of(0).Slice(0x14, 0x20).CopyTo(_value);
                _caret = _length = (short)StrLen(_value);
                break;
            case 3:
                SelectPage(2, false);                                        // FUN_021607A4(work, 2, 0)
                break;
        }
        game.Fade.Start(FadeKind.FromBlack, 1);                              // FUN_02073EBC(2, 1)
    }

    private Widget K(int row, int col) => _keyW[row * 10 + col];

    private SpriteActor Sprite(ResourceManager r, int bank, int motion)
    {
        if (!_banks.TryGetValue(bank, out var b)) _banks[bank] = b = VsSceneArt.Bank(r, bank);
        return new SpriteActor(b.Bank, b.Motions, motion);
    }

    private void Halt(string reason)
    {
        _halted = true;
        _game.Halt(reason);
    }

    /// <summary>FUN_02074294: bytes up to the first 0, halved.</summary>
    private static int StrLen(ReadOnlySpan<byte> s)
    {
        int n = s.IndexOf((byte)0);
        return (n < 0 ? s.Length : n) >> 1;
    }

    private void Sound(int n) => _game.Platform.Sound.PlayEffect(0x78, n);   // FUN_0207342C(0x78, n)

    // ------------------------------------------------------------------ widget engine pieces

    /// <summary>0x021B62DC (vfunc 0x160): replace the link with that mask, else append.</summary>
    private static void Link(Widget w, int mask, Widget? target)
    {
        int i = w.Links.FindIndex(l => l.Mask == mask);
        if (i >= 0) w.Links[i] = (mask, target); else w.Links.Add((mask, target));
    }

    /// <summary>vfunc 0x164: remove the link with that mask.</summary>
    private static void Unlink(Widget w, int mask) => w.Links.RemoveAll(l => l.Mask == mask);

    /// <summary>FUN_021B712C: the widget, its group or the global input lock (DAT_021D5160 &gt; DAT_02093C24).</summary>
    private bool Locked(Widget w) => AlWidgetState.InputLockAll || _frame < _lockUntil || w.Locked || w.G.Locked;

    /// <summary>func_0x021B65CC: DAT_021D5160 = 0.</summary>
    private void Unlock()
    {
        AlWidgetState.InputLockAll = false;
        _lockUntil = 0;
    }

    /// <summary>SetState(1) (FUN_021B59A4) on a widget: the group's previously focused child loses flag 1; a newly
    /// set flag runs +0xE4 (keys: FUN_02161008).</summary>
    private void SetFocus(Widget w)
    {
        if (w.Focus) return;
        if (w.G.Child is { } old) old.Focus = false;
        w.Focus = true;
        w.G.Child = w;
        _follow.Request(w);
        if (w.Key && !Locked(w)) Sound(3);                                   // FUN_02161008: flag 1, FUN_021B712C, SE 0x78/3
    }

    /// <summary>SetState(1) on a group: the two groups are children of one parent, so the other one loses its focus.</summary>
    private void FocusGroup(Group g)
    {
        if (g.Focus) return;
        (g == _ctl ? _keys : _ctl).Focus = false;
        g.Focus = true;
        if (g.Child is { } c) _follow.Request(c);                            // SetState(2) on the children (0x021B7B4C)
    }

    /// <summary>vfunc 0x15C → SetState(4) (FUN_021B59A4): +0xB1 locks all input (DAT_021D5160 = −1), else for 2
    /// frames; a control binds its pressed motion; a key runs its handler FUN_02161028 at once (OnStart(4), the
    /// widget has no sprite).</summary>
    private void Press(Widget w)
    {
        if (w.Pressed) return;
        if (w.LockAll) AlWidgetState.InputLockAll = true;
        else if (!AlWidgetState.InputLockAll && _lockUntil <= _frame) _lockUntil = _frame + 2;
        w.Pressed = true;
        if (w.Key) KeyHandler(w);
        else w.Sprite!.SetMotion(w.PressMotion);
    }

    /// <summary>FUN_021B7170: end the motion and ClearState(4).</summary>
    private static void ForceEnd(Widget w)
    {
        w.Sprite?.JumpToEnd();
        w.Pressed = false;
    }

    /// <summary>FUN_02160C58 (skins 1 and 2, the controls): SE 0x78/3 unless locked. The keys' FUN_02160CBC has none.</summary>
    private void SkinFollow(Widget w, bool jump)
    {
        if (!w.Key && !Locked(w)) Sound(3);
    }

    private void Dispatch()
    {
        var input = _game.Platform.Input;
        uint trg = (uint)input.Trigger;
        uint rep = trg | _pad.Update((uint)input.Held);                     // FUN_02028F98: 0x80000002 = trigger | repeat
        if (input.TouchEdge() && Hit(input.TouchX, input.TouchY) is { } hit
            && NativeTouch.Dispatch(input, true, true, immediate: true, locked: Locked(hit)) != TouchDispatch.None)
            Touch(hit);
        if (Leaf is { } leaf && !Locked(leaf))
        {
            if ((trg & 0x10) != 0) Press(leaf);                              // 0x80000000, decide mask +0xB8 = 0x10 (+0xA5 = 0)
            else if ((rep & 0x10) == 0) Follow(leaf, rep);                   // 0x80000002, +0xA4 = 1
        }
        _follow.Update(SkinFollow);
        foreach (var w in _controls)                                         // 0x021B54C4: +0xC0 shortcut masks on the trigger
        {
            if (w is null || w.Shortcut == 0 || (trg & (uint)w.Shortcut) != (uint)w.Shortcut || Locked(w)) continue;
            if (!w.Aa && !w.Focus) { SetFocus(w); FocusGroup(w.G); continue; }
            if (w.Ab) { SetFocus(w); FocusGroup(w.G); }
            Press(w);
        }
    }

    /// <summary>The collision boxes (half-open, relative to the widget's position).</summary>
    private Widget? Hit(int x, int y)
    {
        foreach (var w in _controls.Concat(_keyW))
        {
            if (w is null) continue;
            int dx = x - (w.X + w.G.X), dy = y - w.Y;
            if (dx >= w.X0 && dx < w.X1 && dy >= w.Y0 && dy < w.Y1) return w;
        }
        return null;
    }

    /// <summary>FUN_021B6FE4 (+0xA5 = 0: the pen-down edge; +0xAC = 0). FUN_021B7714 (the key-sound hook) makes no
    /// sound in ov05.</summary>
    private void Touch(Widget w)
    {
        if (!w.G.Focus)
        {
            if (w.Focus) { FocusGroup(w.G); return; }
            FocusGroup(w.G);
        }
        if (w.Aa || w.Focus && w.G.Focus)
        {
            if (w.Ab) { SetFocus(w); FocusGroup(w.G); }
            Press(w);
            return;
        }
        SetFocus(w);
        FocusGroup(w.G);
    }

    /// <summary>FUN_021B74BC's link branch: every link whose mask is within the keys is followed (no widget here is
    /// disabled, so the skip loop never runs); the +0xEC callback may replace the target; then the target's group and
    /// the target are focused. Without a matching link the callback alone may give a target.</summary>
    private void Follow(Widget w, uint keys)
    {
        bool any = false;
        foreach (var (mask, target) in w.Links.ToArray())
        {
            if ((mask & keys) != (uint)mask) continue;
            any = true;
            var t = Callback(w, keys, target);
            if (t is not null) { FocusGroup(t.G); SetFocus(t); }
        }
        if (!any && Callback(w, keys, null) is { } to) { FocusGroup(to.G); SetFocus(to); }
    }

    /// <summary>+0xEC: controls FUN_02160CEC, keys FUN_02160FD8.</summary>
    private Widget? Callback(Widget w, uint keys, Widget? target)
    {
        if (!w.Key)
        {
            if ((Mode != 3 || w.Id > 4) && (keys & 2) != 0)
            {
                target = _keyW[(sbyte)_ctlToKey[w.Id]];
                _current = _keys;
                Sound(3);
            }
            return target;
        }
        if (w.Id is >= 0 and < 10 && (keys & 1) != 0)
        {
            target = _controls[(sbyte)_keyToCtl[w.Id]];
            _current = _ctl;
        }
        return target;
    }

    /// <summary>The widget updates: a control's motion steps, the motion of its state is re-bound when it differs
    /// (FUN_021B3E54: idle for states 0–3, pressed for 4–7), and a pressed non-looping motion that has ended clears
    /// flag 4, which runs the OnEnd(4) handler 0x02160D30.</summary>
    private void UpdateWidgets()
    {
        if (_ctlSlide < 8) _ctlSlide++;                                       // 0x803001: x = −0x100 + 0x100 · t / 8
        _ctl.X = -0x100 + 0x20 * _ctlSlide;
        foreach (var w in _controls)
        {
            if (w?.Sprite is not { } s) continue;
            s.Update();
            int want = w.Pressed ? w.PressMotion : w.Idle;
            if (s.MotionId != want) s.SetMotion(want);
            if (w.Pressed && !s.Looping && s.Ended)
            {
                w.Pressed = false;
                ControlHandler(w);
            }
        }
    }

    // ------------------------------------------------------------------ handlers

    /// <summary>FUN_021607A4(work, page, sound): page −1 = the next one (0 → 1 → 2 → 0).</summary>
    private void SelectPage(int page, bool sound)
    {
        if (page == -1) { if (++_page > 2) _page = 0; page = _page; }
        else _page = (sbyte)page;
        _bg0.Visible = page != 2;
        _bg1.Visible = page == 2;
        SetFocus(_keyW[0]);                                                  // func_0x021B6214(key 0, 1)
        for (int row = 0; row < 8; row++)
            for (int c = 5; c < 10; c++)
            {
                var k = K(row, c);
                k.X = c * 0x18 + 0x10 + ((_page == 2 ? c > 6 : c > 4) ? 7 : 0);
                k.Y = row * 0x10 + 0x30;
            }
        if (_page == 2)
        {
            Unlink(K(4, 6), 4);
            for (int c = 7; c < 10; c++) { Link(K(3, c), 2, K(5, c)); Link(K(5, c), 1, K(3, c)); K(4, c).Locked = true; }
        }
        else
        {
            Link(K(4, 6), 4, K(4, 7));
            for (int c = 7; c < 10; c++) { Link(K(3, c), 2, K(4, c)); Link(K(5, c), 1, K(4, c)); K(4, c).Locked = false; }
        }
        if (Mode == 3)
        {
            SetFocus(K(0, 7));
            for (int row = 0; row < 8; row++)
                for (int c = 0; c < 10; c++) K(row, c).Locked = !(row < 3 && c > 6);
            K(3, 7).Locked = false;
            for (int row = 0; row < 4; row++) Unlink(K(row, 7), 8);
            Unlink(K(3, 7), 4);
            Unlink(K(3, 7), 2);
            Unlink(K(2, 8), 2);
            Unlink(K(2, 9), 2);
        }
        if (sound) Sound(6);
    }

    /// <summary>0x02160D30, the control handler, by control id.</summary>
    private void ControlHandler(Widget w)
    {
        switch (w.Id)
        {
            case 0: case 1: case 2:
                Unlock();
                if (Mode != 3) SelectPage(w.Id, true);
                return;
            case 4: case 9:                                                  // caret left
                if (_caret == 0) Sound(2);
                else { _caret--; _redraw = _leftPulse = true; Sound(3); }
                Unlock();
                return;
            case 5: case 10:                                                 // caret right
                if (_caret < _length) { _caret++; _redraw = _rightPulse = true; Sound(3); }
                else Sound(2);
                Unlock();
                return;
            case 6: case 11:
                Submit();
                return;
            case 7:
                Unlock();
                if (Mode != 3) SelectPage(-1, true);
                return;
            case 12:
                _code = 1;
                ShowWindow(0x6D);
                Sound(1);
                return;
            default:                                                         // 3, 8: backspace
                bool done = false;
                if (_length != 0 && _caret != 0)
                {
                    if (_caret < _length)
                    {
                        _caret--;
                        Copy(_value.AsSpan(_caret * 2), _space, 1);          // FUN_02074268(…, 0x0217112C, 1)
                    }
                    else
                    {
                        _length--;
                        _value.AsSpan(_length * 2, 2).Clear();               // FUN_020517FC(…, 0, 2)
                    }
                    if (_length < _caret) _caret = _length;
                    _caretLine = (sbyte)(_caret / Cols);
                    done = true;
                    _redraw = true;
                }
                if (done) Unlock();
                else { _code = 1; ShowWindow(0x6D); }
                Sound(1);
                return;
        }
    }

    /// <summary>0x02160D30 cases 6 / 11.</summary>
    private void Submit()
    {
        int message;
        if (Mode == 3)
        {
            message = WiFiGame.AddFriendCode(_game, WiFiGame.ParseCode(_value)) switch   // 0x0219C43C, 0x021A28D4
            {
                WiFiFriendResult.Added => 0x36,
                WiFiFriendResult.AlreadyThere => 0x35,
                WiFiFriendResult.OwnCode => 0x46,
                _ => 0x34,
            };
            Sound(message == 0x36 ? 0 : 2);
        }
        else if (Mode == 4)
        {
            message = 0x76;
            if (DeckPassword.Check(_game, _value, out var player, out var deck)) // FUN_02161D6C(0x02172374, 0x021723C0, value)
            {
                if (_game.Halted) { _halted = true; return; }
                if (DeckPassword.Store(_game, player, deck) != -1) message = 0x75;   // FUN_02072090 / 02072050 / 02072070
            }
            else if (_game.Halted) { _halted = true; return; }
            Sound(message == 0x75 ? 0 : 2);
        }
        else
        {
            message = 0x6C;
            Sound(0);
        }
        _code = 0;
        ShowWindow(message);
    }

    /// <summary>FUN_02161028, the key handler (the key id gives row id / 10 and glyph id % 10 of row
    /// 0x02170A84[page · 10 + row]).</summary>
    private void KeyHandler(Widget w)
    {
        bool ok = Enter(w.Id);
        _redraw |= ok;
        Sound(ok ? 0xB : 2);
        ForceEnd(w);                                                         // func_0x021B7170
    }

    private bool Enter(int id)
    {
        if (Max < _caret) return false;
        var row = _keyRows[_page * 10 + id / 10];
        if (row.Length == 0) { Halt($"Input: key row {_page * 10 + id / 10} of 0x02170A84 is a null pointer"); return false; }
        var glyph = row.AsSpan(id % 10 * 2, 2);
        if (_caret < _length)
        {
            int r = Mark(glyph, _value.AsSpan(_caret * 2, 2));
            if (r == 1) return false;
            if (r == 2) { _caretLine = (sbyte)(_caret / Cols); return true; }
            if (Max <= _caret) return false;
            _caretLine = (sbyte)(_caret / Cols);
            Copy(_value.AsSpan(_caret * 2), glyph, 1);                       // FUN_02074268
            _caret++;
            return true;
        }
        int m;
        if (_length == 0)
        {   // the target is the 2 bytes before the buffer: work +0x2B5 / +0x2B6 (the scroll fields)
            Span<byte> before = [(byte)_row, (byte)_scroll];
            m = Mark(glyph, before);
            if (m == 2) { Halt("Input: a mark rewrote work +0x2B5 (FUN_02160A48 on an empty buffer)"); return false; }
        }
        else m = Mark(glyph, _value.AsSpan((_length - 1) * 2, 2));
        if (m == 1) return false;
        if (m == 2) return true;
        if (Max <= _caret) return false;
        _caretLine = (sbyte)(_caret / Cols);
        Copy(_value.AsSpan(_length * 2), glyph, 1);                          // FUN_020741F4 (the end is here)
        _value[_length * 2 + 2] = 0;
        _length++;
        _caret = _length;
        return true;
    }

    /// <summary>FUN_02160A48: 0 = not a mark; for mark 0 (0x021709EC) / mark 1 (0x021709F0) the target glyph is
    /// looked up in 0x02170AFC (51) / 0x02170A34 (20) {from, to} pairs (FUN_02074310(entry, target, 1)) and
    /// replaced (FUN_02074268(target, entry + 2, 1)) → 2, or not found → 1.</summary>
    private int Mark(ReadOnlySpan<byte> glyph, Span<byte> target)
    {
        byte[][] table;
        if (glyph.SequenceEqual(_marks[0])) table = _markA;
        else if (glyph.SequenceEqual(_marks[1])) table = _markB;
        else return 0;
        foreach (var e in table)
            if (e[0] == target[0] && e[1] == target[1])
            {
                Copy(target, e.AsSpan(2, 2), 1);
                return 2;
            }
        return 1;
    }

    /// <summary>FUN_02074268(dst, src, n): copy bytes while the source byte is not 0, at most 2n, no terminator.</summary>
    private static void Copy(Span<byte> dst, ReadOnlySpan<byte> src, int n)
    {
        for (int i = 0; i < 2 * n && i < src.Length && src[i] != 0; i++) dst[i] = src[i];
    }

    /// <summary>FUN_021605B0: unlock, lock both groups (0x021B65D8), show the message (func_0x021BAC28).</summary>
    private void ShowWindow(int message)
    {
        Unlock();
        _ctl.Locked = _keys.Locked = true;
        _window.Show(message);
        _phase = Phase.Window;
    }

    /// <summary>FUN_02160418 at the end of the fade: the commit for exit code 0, by mode.</summary>
    private void Commit()
    {
        var g = _game.Globals;
        switch (Mode)
        {
            case 0:                                                          // FUN_02078B08 + FUN_02070D28 (onto itself)
                _value.AsSpan(0, 0x1A).CopyTo(DeckSaveData.TempDeck(g).AsSpan(0x40, 0x1A));
                break;
            case 1:
            {
                _code = 1;
                var deck = DeckSaveData.Deck(g.Save.Image.Data, g.Battle.Raw[0x24]);
                if (!deck.Slice(0x40, 0x1A).SequenceEqual(_value.AsSpan(0, 0x1A)))   // FUN_02072570(deck, name, 1)
                {
                    _value.AsSpan(0, 0x1A).CopyTo(deck.Slice(0x40, 0x1A));
                    g.Save.AutoSaveRequested = true;                         // 0x020B02AC = 1
                }
                deck.CopyTo(DeckSaveData.TempDeck(g));                       // FUN_02070D28: 0x5C bytes → 0x020AFF4C
                break;
            }
            case 2:
            {
                var rec = g.PlayerRecords.Of(0).Slice(0x14, 0x20);           // FUN_0207260C(FUN_02070CDC(0), name, 0)
                if (!rec.SequenceEqual(_value.AsSpan(0, 0x20))) _value.AsSpan(0, 0x20).CopyTo(rec);
                break;
            }
        }
    }

    // ------------------------------------------------------------------ tasks

    public void Update()
    {
        if (Finished || _halted || _game.Halted) return;
        _frame++;                                                            // DAT_02093C24
        _window.Update();
        Dispatch();
        if (_halted) return;
        UpdateWidgets();
        if (_halted) return;
        switch (_phase)
        {
            case Phase.FadeIn:                                               // FUN_02160094
                if (_game.Fade.Step()) { Unlock(); _phase = Phase.Main; }
                MainTask();
                break;
            case Phase.Main:
                MainTask();
                break;
            case Phase.Window:                                               // FUN_021605F8
                if (!_window.Closed) break;
                int id = _window.MessageId;
                bool leave = id switch
                {
                    0x34 or 0x35 or 0x76 => false,
                    0x36 or 0x75 => true,
                    _ => _window.Answer == 0,                                // func_0x021BACFC
                };
                if (leave) { _game.Fade.Start(FadeKind.ToBlack, 1); _phase = Phase.FadeOut; }   // FUN_021603FC
                else _phase = Phase.Resume;
                break;
            case Phase.Resume:                                               // FUN_02160674
                FocusGroup(_current);
                _phase = Phase.ResumeUnlock;
                break;
            case Phase.ResumeUnlock:                                         // FUN_02160698
                _ctl.Locked = _keys.Locked = false;
                _phase = Phase.Main;
                break;
            case Phase.FadeOut:                                              // FUN_02160418
                if (_game.Fade.Step())
                {
                    if (_code == 0) Commit();
                    AlWidgetState.InputLockAll = false;                      // the cleanup's func_0x021B526C … (task ends)
                    _game.Globals.Director.ExitCode = _code;                 // DAT_020AFCB8 = +8
                    Finished = true;
                    return;
                }
                break;
        }
        BgTasks();
        _header.Update(); _caption.Update(); _caretSprite.Update(); _up.Update(); _down.Update();
        _arrows[0].Update(); _arrows[1].Update();
        _skin1.Update(); _skin2.Update(); _skin3.Update();
        _skinPulse?.Update();
        Draw();
    }

    /// <summary>FUN_021606C0 (mode_bg) and FUN_02160734 (txt_bg), run until they reach 0.</summary>
    private void BgTasks()
    {
        if (!_messageVisible)
        {
            _modeBgY += 0x12;
            if (_modeBgY > 0) { _modeBgY = 0; _messageVisible = true; }
        }
        if (_txtSliding)
        {
            _txtX += 0x20;
            if (_txtX > 0) { _txtX = 0; _txtSliding = false; if (Mode == 4) _downVisible = true; }
        }
    }
    private bool _txtSliding = true;

    /// <summary>FUN_021600C0.</summary>
    private void MainTask()
    {
        if (_redraw)
        {
            _redraw = false;
            int line = _caretLine;
            var src = _value.AsSpan(Cols * line * 2);                        // FUN_02074178(tmp, …, cols)
            int n = 0;
            while (n < 2 * Cols && n < src.Length && src[n] != 0) n++;
            if (line >= 0 && line < Lines) _lineText[line] = src[..n].ToArray();
            int q = _caret / Cols;
            int cx, cy, rem;
            if (_caret < Max) { (cx, cy) = LinePos(q); rem = _caret % Cols; }
            else { (cx, cy) = LinePos(q - 1); rem = Cols; }
            for (int i = 0; i < 2; i++) _arrowPos[i].Y = cy + 8;
            if (Mode == 4)
            {
                _prevRow = _row;
                _row = (sbyte)(q / 4);
                _scrolling = true;
                int d = _row - _prevRow;
                if (d > 0 && _row > 3 && _row < 7) _scroll++;
                if (d < 0 && _row > 2 && _row < 6 && _scroll != 0) _scroll--;
                _downVisible = _row < 6;
                _upVisible = _row >= 4;
            }
            _caretPos = (cx + rem * 0xC, cy);
        }
        if (_scrolling)
        {
            int target = _scroll * -0x18 + 8;
            if (target < _txtY) { _txtY -= 6; if (_txtY < target) _txtY = target; }
            if (_txtY < target) { _txtY += 6; if (target < _txtY) _txtY = target; }
            if (_txtY == target) _scrolling = false;
        }
        if (_leftPulse) { _leftPulse = false; _arrows[0].SetMotion(_arrows[0].MotionId); }
        if (_rightPulse) { _rightPulse = false; _arrows[1].SetMotion(_arrows[1].MotionId); }
    }

    // ------------------------------------------------------------------ drawing

    private static void Put(SpriteActor a, int x, int y, IScreen s) { a.X = x; a.Y = y; a.Draw(s); }

    private void Draw()
    {
        var top = _game.Platform.TopScreen;
        var bottom = _game.Platform.BottomScreen;
        top.Clear(0xFF000000);
        bottom.Clear(0xFF000000);
        // top: txt_bg (BG2, prio 3), mode_bg (BG3, prio 0), message lines (BG1, prio 0), the text widgets (3D, BG0)
        _txtBg.DrawWrappedAt(top, _txtX, _txtY, 0, IScreen.Height);
        _modeBg.DrawWrappedAt(top, 0, _modeBgY, 0, IScreen.Height);
        if (_messageVisible)
            for (int i = 0; i < _messageLines.Count; i++)
                VsSceneArt.Text(_alft, _messageLines[i], top, 0x10, (Mode == 4 ? 0x28 : 0x50) + i * 0x10, 0);
        for (int i = 0; i < Lines; i++)
        {
            if (_lineText[i].Length == 0) continue;
            var (x, y) = LinePos(i);
            VsSceneArt.Text(_alft, _lineText[i], top, _txtX + x, _txtY + y, 6);
        }
        // OBJs by DrawPrio, back to front: arrows 0x5F, caption 0x1F, caret / scroll arrows 0x1E, header 0x1D
        for (int i = 0; i < 2; i++) Put(_arrows[i], _txtX + _arrowPos[i].X, _txtY + _arrowPos[i].Y, top);
        Put(_caption, 0x80, 0x60 + _modeBgY, top);
        Put(_caretSprite, _txtX + _caretPos.X, _txtY + _caretPos.Y, top);
        if (_upVisible) Put(_up, 0xF2, 0x52, top);
        if (_downVisible) Put(_down, 0xF2, 0xB2, top);
        Put(_header, 0x80, 0, top);

        // bottom: input_bg0 / input_bg1 (prio 3), input_font (prio 2), controls 0x9F / 0x7F, skin 0x1F, window
        if (_bg0.Visible) _bg0.DrawWrappedAt(bottom, 0, 0, 0, IScreen.Height);
        if (_bg1.Visible) _bg1.DrawWrappedAt(bottom, 0, 0, 0, IScreen.Height);
        _font.DrawWrappedAt(bottom, BinaryPrimitives.ReadInt16LittleEndian(_fontPos.AsSpan(_page * 4)),
            BinaryPrimitives.ReadInt16LittleEndian(_fontPos.AsSpan(_page * 4 + 2)), 0, IScreen.Height);
        foreach (int prio in new[] { 0x9F, 0x7F })
            foreach (var w in _controls)
                if (w is { Sprite: { } s } && w.Prio == prio) Put(s, w.X + _ctl.X, w.Y, bottom);
        if (Leaf is { } leaf)
        {
            if (leaf.Key) Put(_skin3, leaf.X + _keys.X + 1, leaf.Y, bottom);
            else Put(leaf.Skin == 2 ? _skin2 : _skin1, leaf.X + _ctl.X, leaf.Y - 1, bottom);
        }
        _window.Draw(bottom);
    }
}
