using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu page 1, CommuMenuTop.cpp (overlay 7): CommuMenuTop_Add, Thumb 0x0214E150 (work 0xB0), its
/// tasks 0x0214ED54 (wait for the fade, enable input) and 0x0214EF7C (start-up), the cleanup 0x0214ED70
/// and the widget callbacks. The communication menu that TopMenu's "Communication" item leads to.
///
/// Screens are swapped (FUN_02150678(0x40, 0x20, 0x6000, 1) → FUN_02043264(1)): everything below is on
/// the bottom touch screen; the top screen shows CommonInfo (ov12 CommonInfo_Create(9, 0, 1, −1)).
///
/// Layout (all from CommuMenuTop_Add):
/// - BG3: CMMenuCmn_BaseBG_Create 0x021509AC: info/bg.dig/.atm with the palette Commu/com_bg.ncl, moved
///   by its widget's update 0x0215095C (counter +1 per frame, position (c>>2, −(c>>2)) px).
/// - BG2: Commu/top_right.atm/.dig (FUN_02150F80), attached to widget +0x58 inside the right container.
/// - Archives (Commu/commu_pack.aar, CMMenuCmn_PackArc_InitLoad 0x02150D44): Common/button.aar,
///   Commu/top_obj_3d.aar (group 0x810000), Commu/top_left_obj_3d.aar (0x818000).
/// - Title sprite 0x810000 at (128, 0), priority 0x70 (FUN_02150B7C).
/// - Back button 0x510000 at (256, 192) on the 2D display, box (−48, −16)–(0, 0), key B (FUN_02150BDC);
///   handler 0x0214F834: SE 0x78/1, leave (the exit code stays 0).
/// - Left container +0x2C (priority 0x14): motion 3 slides it in from x = −80 (frames 8–16, 'LI'),
///   motion 4 = in place. Child +0x48: the left column art, sprite 0x818000 cell 2 at (0, 96),
///   priority 0x88; it shows cell (id − 4) while left item id 4/5/6 has the focus, cell 2 otherwise
///   (FUN_0214F9DC). Three invisible focus/touch widgets, ids 4–6 (table 0x02169564).
/// - Right container +0x30 (priority 0xA): motion 1 slides it in from x = 448 (8 frames, 'LI'),
///   motion 2 = in place. Two panels at (92, 32): +0x34 ids 8–12 (5 items at (72, 16 + 27i)) and
///   +0x38 ids 13–15 (3 items at (72, 43 + 27i)); item art 0x810000 | (i + 4) (panel 1) or
///   0x810000 | (i + 10) (panel 2), priority 0x80, with a marker sprite (panel 1: cell 1 on every
///   item, panel 2: cell 2 on items 0 and 2, table 0x02168A1C) at (58, 0), priority 0x7E.
///   Item motions (FUN_0214F4C4, p = i for panel 1, i + 1 for panel 2): 5 = slide in from x + 164
///   (frames 2p + 4 → 2p + 12, 'LI'), 6 = shown, 7 = slide out (frames 0 → 8, hidden at 8), 8 = hidden.
/// - Arrow +0x7C: sprite 0x810003 (priority 0x70), moved next to the focused left item.
/// - Focus cursor: the global ALWidget focus decoration (DAT_021D5154 = ALDrawLinkImp_021d0e50 with
///   create 0x0214F8C0 and update 0x0214F970). Create: sprite 0x810000 cell 0xE at priority 0x7F
///   (FUN_021510F0(.., 0x810000, 0xE, 0x7F)), decoration priority 0x7F000. Update: hidden when the focus
///   rectangle (impl +0xA0, four s16) has zero width or height, else shown at its (x0, y0) with the
///   motion of the shape of the same size (FUN_0214F908: shapes 0x02169544, motions 0x02168A2C). Its
///   palette colours 0x21–0x23 glow (CommonPaletteAnime kind 5 to 0x8DF, 30 steps).
///
/// Behaviour:
/// - Item locks: no usable deck (+0xAB = FUN_021517F4 false) shows alternate art on ids 8, 9, 11 (cells
///   0x10, 0x11, 0x12) and 13 (0x13); choosing them buzzes (SE 0x78/2) and shows CommonWindow message
///   0x50 (FUN_0214F814 / 0x0214EF08). Id 12 needs progress flag 0x20 (+0xAC; cell 9, SE 0x78/2 only).
/// - Focus on a left item (0x0214FA3C) opens its panel (id 4 → panel 1, id 5 → panel 2, id 6 → none),
///   closing the other one first (state +0xA4..+0xA7, tasks 0x0215054C / 0x021505A0; a pad trigger
///   0x3C finishes the animations at once, 0x021503D0); SE 0x78/3 on a move.
/// - Input reaches the widgets through the ov12 ALWidget engine (input is off while DAT_021D5160 is
///   above the frame counter, FUN_021B65BC / FUN_021B65CC; a widget with +0xA8 set, FUN_0214FD84, or a
///   locked ancestor gets none, FUN_021B712C):
///   - Pad: the pad object (FUN_02028F98, ctor 0x02028B90: repeat after 0xF frames held, then every 4)
///     posts 0x80000000 with the triggered bits and 0x80000002 with triggered | repeated bits. They go
///     down the focus chain (each container's focused child = its first child with impl +0x90 bit 0,
///     0x021B7ED0) and the deepest widget's handler FUN_021B74BC runs first. On 0x80000002 (+0xA4 = 1,
///     ctor 0x021B4C04) it follows the links (FUN_0214F70C → 1 = Up, FUN_0214F748 → 2 = Down; cyclic in
///     each column), else asks the +0xEC callback with the pad bits: Right (4) on left 4/5 → 0x02150344
///     (the panel item whose +0x90 bit 0 is set), Left (8) on a panel item → 0x021503B0 / 0x021503C0
///     (left item 4 / 5). On 0x80000000 the decide mask +0xB8 = 0x10 (A, DAT_021D28E8) presses the
///     widget (vfunc 0x15C = 0x021B6244 → state 4 → message 0x80011000, which the collision handlers
///     0x0214FD04 / 0x0215022C / 0x0214F834 test with flag 4).
///   - B is the back button's shortcut key (func_0x021B77A8(back, 0x20) in FUN_02150BDC): its message
///     handler 0x021B6470 presses it on 0x80000002 (+0xAA = 1, so without taking the focus).
///   - Touch: on the touch-down frame (0x10000; +0xA5 = 0) the widget under the stylus gets 0x021B6FE4.
///     The back button (+0xAA = 1) is pressed at once. Items (+0xAC = 0, +0xAA = 0) are pressed only when
///     they already have the focus (+0x90 bits 1 and 2); otherwise the touch focuses them (and their
///     container).
///   - Every container's first child gets +0x90 bit 0 when it is added (AddChild 0x021B7A58), and that
///     bit stays until a sibling takes it (FUN_021B59A4; clearing a container's focus, 0x021B7E34, does
///     not clear its children's). So a panel remembers its last item and starts on its first (8 / 13).
/// - A on left 4/5 (0x0214FD04) focuses the right container +0x30 and the panel (func_0x021B6214), so
///   the panel's remembered item gets the focus; A on left 6: SE 0x78/0, exit code 1.
/// - Item handlers (table at 0x02169504 by id; 0x0215022C): 8 → page 2, 9 → exit 6, 10 → page 6,
///   11 → exit 7, 12 → page 0xB, 13 → WFC connection then page 0xE, 14 → page 0x13, 15 → save (message
///   0x10) and exit 0xD. Pages get +0x14 = id − 7 (FUN_0214FA20) so they can return to the item.
/// - Messages: CommonWindow (func_0x021BA49C(0, 1, 1): main engine = the bottom screen here), ported as
///   <see cref="Ov05.Ov05MessageWindow"/>. Messages 0x25 / 0x50 are kind 3 (closed by A or a touch,
///   SE 0x78/0, FUN_021BBAEC); 0x10 / 0x44 are kind 5, closed by FUN_021516F0 itself: 0x14 frames,
///   RecordSave (not translated), 10 frames, FUN_021BACE0 (+0xA6), then it waits for the window to close.
/// - Leaving (FUN_0214F7DC → 0x0214ED70): 4 frames, fade to black (FUN_02073EBC(3, 1)), music fade
///   (FUN_020735E4).
///
/// Not translated (unknown):
/// - the focus decoration's position: 0x0214F970 places it at the (x0, y0) of the rectangle at its impl
///   +0xA0 (stored by its vfunc 0x13C, 0x021B89F8), but the caller that passes that rectangle for a
///   plain widget is not found, so the cursor sprite is not drawn;
/// - RecordSave for item 15 / message 0x44 (its failure path shows message 0x11, FUN_021516F0).
/// </summary>
public sealed class CommuMenuTopPage : ISceneTask
{
    /// <summary>Left items, table 0x02169564 (0x1C bytes each): position, arrow position (+8/+0xC),
    /// box shape (+0x18), up link (+0x19), down link (+0x1A).</summary>
    private static readonly (int X, int Y, int ArrowX, int ArrowY, int Shape, int Up, int Down)[] LeftItems =
        [(0x25, 0x35, 0x52, 0x39, 1, 6, 5), (0x25, 0x6A, 0x52, 0x6F, 1, 4, 6), (0x24, 0xA0, 0, 0x180, 2, 5, 4)];

    /// <summary>Box shapes, filled by the overlay's static initializer 0x02168BEC (FUN_021502EC).</summary>
    private static readonly (int X0, int Y0, int X1, int Y1)[] Shapes =
        [(-48, -16, 0, 0), (-34, -25, 33, 25), (-21, -19, 21, 20), (-68, -12, 68, 12)];

    /// <summary>Focus cursor motion per shape, table 0x02168A2C (0 = none).</summary>
    private static readonly int[] CursorMotions = [0, 0x81000E, 0x81000F, 0x81000D];

    /// <summary>Panel 2 items with a marker sprite, bytes at 0x02168A1C.</summary>
    private static readonly bool[] Panel2Marker = [true, false, true];

    private enum Phase { Starting, Menu, Leaving }

    private readonly JusGame _game;
    private readonly CommuMenuScene _menu;
    private readonly Stage _stage = new();
    private readonly TileBackground _baseBg, _topRight;
    internal CommonInfo HelpPanel { get; }
    private int _baseCounter;                                  // BaseBG work +4
    private readonly Widget _left, _right;                     // +0x2C, +0x30
    private readonly RecordedMotionPlayer _leftMotion, _rightMotion;
    private readonly SpriteWidget _leftArt, _arrow, _back, _cursor, _title;
    private readonly Dictionary<int, Widget> _byId = [];        // ids 4–6, 8–15
    private readonly RecordedMotionPlayer[][] _panelItems = new RecordedMotionPlayer[2][];
    private readonly PaletteAnimation _cursorGlow;

    private Phase _phase = Phase.Starting;
    private bool _fadeDone, _inputOn;
    private readonly int _param;                               // +0x8C
    private int _focusLeft, _focusItem, _mode;                 // +0x94, +0x98, +0x9C
    private bool _startInPanel;                                // +0xAA
    private readonly bool _hasDeck, _quizLocked;               // +0xAB, +0xAC
    private bool _initial = true;                              // +0xAD
    private int _focus;                                        // the focused widget id (0 = none)
    /// <summary>Per panel, the item with impl +0x90 bit 0 (read by 0x02150344 and by the container's
    /// focused-child lookup 0x021B7ED0): the first item from AddChild 0x021B7A58, then the last focused.</summary>
    private readonly int[] _retained = [8, 13];
    private readonly PadRepeat _pad = new();
    private sbyte _closingTarget = -1, _next = -1, _closing = -1, _opening = -1;   // +0xA4..+0xA7
    private Func<bool>? _panelTask;                            // +0xA0
    private readonly Ov05.Ov05MessageWindow _window;               // +0x84, CommonWindow
    private IEnumerator<int>? _blocking;                         // a task that waits inside (FUN_021516F0 ...)
    private bool _locked;                                        // FUN_0214FD84 / FUN_0214FDA4: +0xA8 on the widgets
    private int _leaveWait;

    /// <summary>The item FUN_0214F784 last chose the CommonInfo text for (ids 4–15).</summary>
    public int InfoItem { get; private set; }
    public int Focus => _focus;
    /// <summary>The CommonWindow message on screen or requested.</summary>
    public int? Message => _window.Open ? _window.MessageId : null;
    public bool PanelVisible(int panel) => _panelItems[panel - 3].Any(m => m.Widget.Visible);
    public bool Finished { get; private set; }

    public CommuMenuTopPage(JusGame game, CommuMenuScene menu, int param)
    {
        _game = game;
        _menu = menu;
        _param = param;
        var p = game.Platform;
        var res = new ResourceManager(p.Assets);
        res.Mount("Commu/commu_pack.aar");                                     // CMMenuCmn_PackArc_InitLoad

        _hasDeck = HasUsableDeck(game.Globals.Save.Image.Data,                  // FUN_021517F4
            new ComicDeck(KomaTable.Load(p.Assets), KomaShapes.Load(p.Assets)));
        _quizLocked = (game.Globals.Save.ProgressFlags & 0x20) == 0;            // 0x020B0B38 + 0x58 = save +0x8D8
        // +0x94 / +0x98 / +0x9C from the entry item
        if (param is >= 1 and <= 5) (_focusLeft, _focusItem, _mode) = (4, param + 7, 3);
        else if (param is >= 6 and <= 8) (_focusLeft, _focusItem, _mode) = (5, param + 7, 4);
        else (_focusLeft, _focusItem, _mode) = (param == 9 ? 6 : 4, 8, 1);
        _startInPanel = param != 0;

        // BG3: CMMenuCmn_BaseBG_Create; the palette comes from Commu/com_bg.ncl (FUN_0215102C → FUN_0201710C)
        var baseImg = DsigImage.Load(res, "info/bg.dig");
        ApplyNcl(baseImg, res.Read("Commu/com_bg.ncl"));
        _baseBg = new TileBackground(baseImg, AltmMap.Load(res, "info/bg.atm"));
        _topRight = new TileBackground(DsigImage.Load(res, "Commu/top_right.dig"), AltmMap.Load(res, "Commu/top_right.atm"));
        HelpPanel = new CommonInfo(game, 9, title: 0);                          // CommonInfo_Create(9, 0, 1, -1)
        if (game.Tables?.CommuTopInfo is null)
            p.Log("CommuMenuTop: help message tables unavailable (ov07 0x02168A20/0x02168A3C); re-run jus extract");

        res.Mount("Common/button.aar");
        res.Mount("Commu/top_obj_3d.aar");
        res.Mount("Commu/top_left_obj_3d.aar");
        var bank = new DstxBank(res.Read(0x810000, (byte)'@'));
        var motions = new AlmtMotionSet(res.Read(0x810000, (byte)'A'));
        var leftBank = new DstxBank(res.Read(0x818000, (byte)'@'));
        var leftMotions = new AlmtMotionSet(res.Read(0x818000, (byte)'A'));
        SpriteWidget Sprite(DstxBank b, AlmtMotionSet m, int id, int prio) => new(b, m, id) { DrawPrio = prio << 12 };

        // the focus cursor (ALWidget focus decoration) and its glow on colours 0x21-0x23
        _cursor = _stage.Add(Sprite(bank, motions, 0x81000E, 0x7F));            // 0x0214F8C0: cell 0xE, priority 0x7F
        _cursor.Visible = false;                                                 // position unknown (class summary)
        _cursorGlow = new PaletteAnimation(bank.Texture, 0x21, 3, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };

        _title = _stage.Add(Sprite(bank, motions, 0x810000, 0x70));             // FUN_02150B7C(base, 0x810000, 0)
        _title.SetPixelPosition(0x80, 0);
        _back = _stage.Add(new SpriteWidget(new DstxBank(res.Read(0x510000, (byte)'@')), new AlmtMotionSet(res.Read(0x510000, (byte)'A')), 0x510000)
            { DrawPrio = 0x70000, TouchBox = Shapes[0] });                     // FUN_02150BDC
        _back.SetPixelPosition(0x100, 0xC0);

        // left container +0x2C, motions 3 (slide in) and 4 (in place)
        _left = _stage.Add(new Widget { DrawPrio = 0x14000 });
        _leftMotion = new RecordedMotionPlayer(_left);
        _leftMotion.Add(new RecordedMotion(3, [(0, -0x50000, 0), (8, -0x50000, 0), (16, 0, 0)], [(0, true)], linear: true));
        _leftMotion.Add(new RecordedMotion(4, [(0, 0, 0)], [(0, true)], linear: false));
        _leftArt = _left.Add(Sprite(leftBank, leftMotions, 0x818002, 0x88));   // +0x48: FUN_02151538(.., 0x818000, 2, 0x88, (0, 0x60))
        _leftArt.SetPixelPosition(0, 0x60);
        for (int i = 0; i < 3; i++)
        {
            var it = LeftItems[i];
            var w = _left.Add(new Widget { TouchBox = Shapes[it.Shape] });
            w.SetPixelPosition(it.X, it.Y);
            _byId[4 + i] = w;
        }

        // right container +0x30, motions 1 (slide in from x = 448) and 2 (in place); BG2 hangs on it
        _right = _stage.Add(new Widget { DrawPrio = 0xA000 });
        _rightMotion = new RecordedMotionPlayer(_right);
        _rightMotion.Add(new RecordedMotion(1, [(0, 0x1C0000, 0), (8, 0, 0)], [(0, true)], linear: true));
        _rightMotion.Add(new RecordedMotion(2, [(0, 0, 0)], [(0, true)], linear: false));
        for (int panel = 0; panel < 2; panel++)
        {
            var container = _right.Add(new Widget());
            container.SetPixelPosition(0x5C, 0x20);
            int n = panel == 0 ? 5 : 3;
            _panelItems[panel] = new RecordedMotionPlayer[n];
            for (int i = 0; i < n; i++)
            {
                int cell = panel == 0 ? i + 4 : i + 10;
                if (panel == 0 && i == 4 && _quizLocked) cell = 9;
                else if (!_hasDeck && panel == 0 && i is 0 or 1 or 3) cell = i == 3 ? 0x12 : 0x10 + i;
                else if (!_hasDeck && panel == 1 && i == 0) cell = 0x13;
                int bx = 0x48, by = (panel == 0 ? 0x10 : 0x2B) + 0x1B * i;
                var item = container.Add(Sprite(bank, motions, 0x810000 | cell, 0x80));
                item.TouchBox = Shapes[3];
                if (panel == 0 || Panel2Marker[i])
                {
                    var marker = item.Add(Sprite(bank, motions, 0x810000 | (panel == 0 ? 1 : 2), 0x7E));
                    marker.SetPixelPosition(0x3A, 0);
                }
                var m = new RecordedMotionPlayer(item);
                int q = panel == 0 ? i : i + 1;
                int bx12 = bx << 12, by12 = by << 12, outX = (bx + 0xA4) << 12;
                m.Add(new RecordedMotion(5, [(0, outX, by12), (2 * q + 4, outX, by12), (0x14 - 2 * (4 - q), bx12, by12)], [(0, true)], linear: true));
                m.Add(new RecordedMotion(6, [(0, bx12, by12), (1, bx12, by12)], [(0, true), (1, true)], linear: false));
                m.Add(new RecordedMotion(7, [(0, bx12, by12), (8, outX, by12)], [(0, true), (8, false)], linear: true));
                m.Add(new RecordedMotion(8, [(0, outX, by12), (1, outX, by12)], [(0, false), (1, false)], linear: false));
                m.Play(8);                                                     // FUN_02150448 / FUN_02150480(p, 8)
                _panelItems[panel][i] = m;
                _byId[(panel == 0 ? 8 : 13) + i] = item;
            }
        }
        _arrow = _stage.Add(Sprite(bank, motions, 0x810003, 0x70));            // FUN_021510F0(.., 0x810000, 3, 0x70)
        _arrow.SetPixelPosition(0, 0x180);
        _window = new Ov05.Ov05MessageWindow(game, CommWinMessages.Load(p.Assets),   // func_0x021BA49C(0, 1, 1)
            AlftFont.Load(p.Assets, "font/jskfont.aft"));

        Info(_mode == 1 ? _focusLeft : _focusItem);                              // FUN_0214F784
        game.Fade.Start(param == 8 ? FadeKind.FromWhite : FadeKind.FromBlack, 1);  // FUN_02073EBC(+0x8C == 8 ? 0 : 2, 1)
        game.PlayMusic(5, 0);                                                   // FUN_020734E0(5), FUN_0207361C(5, 0)
        _rightMotion.Play(1);
        _leftMotion.Play(3);
    }

    /// <summary>FUN_021517F4: build a deck object (FUN_02076908) and, for each saved deck i below the
    /// count FUN_02071F54 (save +0xAB4), load record FUN_02071F10(i) (save +0xB04 + 0x5C·i) with
    /// FUN_020769CC; the first one with FUN_0207879C = 0 (battle, support and help koma, leader seal)
    /// and FUN_02078814 ≠ 0 (record check) makes it true.</summary>
    public static bool HasUsableDeck(byte[] save, ComicDeck deck)
    {
        int count = DeckSaveData.DeckCount(save);
        for (int i = 0; i < count; i++)
        {
            var rec = DeckSaveData.Deck(save, i);
            deck.Load(rec);
            if (deck.Validity() == 0 && deck.CheckRecord(rec)) return true;
        }
        return false;
    }

    /// <summary>Commu/com_bg.ncl (FUN_0215102C → FUN_0201710C → FUN_02029730, whose format handler in
    /// the registry 0x020A1690 is not read): "NCCL" header (0x10) and a "PALT" section whose colours
    /// start at +0x10 (0x200 bytes, 256 colours). The section layout is read from the file only.</summary>
    internal static void ApplyNcl(DsigImage image, byte[] ncl)
    {
        if (ncl.Length < 0x20 || ncl[0x10] != (byte)'P') return;
        int n = Math.Min(image.Palette555.Length, (ncl.Length - 0x20) / 2);
        for (int i = 0; i < n; i++) image.Palette555[i] = BitConverter.ToUInt16(ncl, 0x20 + 2 * i);
        image.Refresh();
    }

    public void Update()
    {
        if (Finished) return;
        var input = _game.Platform.Input;
        if (!_fadeDone && _game.Fade.Step())                                    // task 0x0214ED54
        {
            _fadeDone = true;
            _inputOn = true;                                                    // func_0x021b65cc
        }
        _baseCounter++;                                                         // 0x0215095C
        _pad.Update(input);                                                     // FUN_02028F98
        _leftMotion.Step();
        _rightMotion.Step();
        foreach (var panel in _panelItems) foreach (var m in panel) m.Step();
        _window.Update();                                                       // the CommonWindow task
        if (_blocking is not null)
        {
            if (!_blocking.MoveNext()) _blocking = null;
        }
        else switch (_phase)
        {
            case Phase.Starting: StartUp(input); break;
            case Phase.Menu:
                SkipPanelAnimations(input);
                _panelTask?.Invoke();
                if (_inputOn && !_locked) HandleInput(input);
                break;
            case Phase.Leaving:
                if (_leaveWait > 0)
                {
                    if (--_leaveWait == 0) _game.Fade.Start(FadeKind.ToBlack, 1);   // after 4 frames: FUN_02073EBC(3, 1)
                }
                else if (_game.Fade.Step())
                {
                    _game.Platform.Sound.ReleaseSceneSoundData();                       // FUN_020735E4
                    Finished = true;
                }
                break;
        }
        _stage.Update();
        _cursorGlow.Update();
        HelpPanel.Update();
        Draw();
    }

    /// <summary>Task 0x0214EF7C: wait for the left column's slide-in (any pad trigger, or entering on an
    /// item, snaps both containers in place), then the WFC checks on a plain entry, then the focus.</summary>
    private void StartUp(InputState input)
    {
        bool done = !_leftMotion.Playing;
        if (!done && (_startInPanel || input.Trigger != 0))
        {
            _rightMotion.Play(2);
            _leftMotion.Play(4);
            done = true;
        }
        if (!done) return;
        _phase = Phase.Menu;
        _blocking = StartUpTail().GetEnumerator();
        if (!_blocking.MoveNext()) _blocking = null;
    }

    /// <summary>The rest of 0x0214EF7C, which waits inside: on a plain entry FUN_0214FD84, the WFC checks
    /// (message 0x25 when func_0x02199E58 fails; FUN_021516F0(win, 0x44) when 0x0219BA50 created the
    /// user data), 0x0219BACC, FUN_0214FDA4; then the focus.</summary>
    private IEnumerable<int> StartUpTail()
    {
        if (_param == 0)
        {
            _locked = true;                                                     // FUN_0214FD84
            var comm = _menu.Comm;
            if (!comm.InitWiFi())                                               // func_0x02199e58 = 0
            {
                _window.Show(0x25);                                             // func_0x021BAC28
                while (!_window.Closed) yield return 0;                         // func_0x021BAD2C
            }
            var save = _game.Globals.Save.Image.Data;
            if (comm.EnsureUserData(save))                                      // 0x0219BA50
                foreach (var f in SaveWithMessage(0x44)) yield return f;
            comm.ExportUserData(save);                                          // 0x0219BACC
            _locked = false;                                                    // FUN_0214FDA4
        }
        if (_mode == 1) SetFocus(_focusLeft);
        else
        {
            SetFocus(_mode == 3 ? 4 : 5);
            SetFocus(_focusItem);
        }
        _startInPanel = false;
        _initial = false;
    }

    /// <summary>FUN_021516F0(win, id): show the message (FUN_021BAC28, FUN_021BAD88(win, 1)), wait 0x14
    /// frames, RecordSave, wait 10 frames, ask the window to close (FUN_021BACE0) and wait for it.
    /// RecordSave is not translated, so its failure path (message 0x11, 0x14 frames, FUN_0206DD40) is not
    /// taken; FUN_0206DCDC(0/1) around it is not ported.</summary>
    private IEnumerable<int> SaveWithMessage(int id)
    {
        _window.Show(id);
        for (int i = 0; i < 0x14; i++) yield return 0;                          // FUN_021517C4(0x14)
        _game.Platform.Log("CommuMenuTop: RecordSave is not translated");
        for (int i = 0; i < 10; i++) yield return 0;                            // FUN_021517C4(10)
        RequestClose(_window);                                                  // FUN_021BACE0
        while (!_window.Closed) yield return 0;
    }

    /// <summary>FUN_021BACE0: window +0xA6 = 1.</summary>
    private static void RequestClose(Ov05.Ov05MessageWindow window) => window.RequestClose();

    /// <summary>One frame of engine input for the page's widgets (see the class summary).</summary>
    private void HandleInput(InputState input)
    {
        var trg = (uint)input.Trigger;
        var trgOrRepeat = trg | _pad.Repeat;                                    // 0x80000002 bits
        if (input.TouchTrigger)
        {
            // 0x021B67F0 -> 0x021B6FE4 on the touch-down frame (0x10000) for the widget under the stylus
            var hit = _stage.HitTest(input.TouchX, input.TouchY);
            if (hit == _back) { Back(); return; }                               // +0xAA = 1: pressed at once
            int id = _byId.FirstOrDefault(kv => kv.Value == hit).Key;
            if (id != 0)
            {
                if (id == _focus) Decide(id);                                   // focused (+0x90 bits 1, 2): press
                else SetFocus(id);                                              // otherwise focus only
                return;
            }
        }
        // the back button's shortcut 0x20 on 0x80000002 (0x021B6470)
        if ((trgOrRepeat & (uint)PadButtons.B) != 0) { Back(); return; }
        if (_focus == 0) return;
        // FUN_021B74BC on the focused widget, 0x80000002: links, then the +0xEC callback
        if ((trgOrRepeat & (uint)PadButtons.Up) != 0) { SetFocus(Link(_focus, up: true)); return; }
        if ((trgOrRepeat & (uint)PadButtons.Down) != 0) { SetFocus(Link(_focus, up: false)); return; }
        if ((trgOrRepeat & (uint)PadButtons.Right) != 0 && _focus is 4 or 5)
        {
            SetFocus(_retained[_focus - 4]);                                    // 0x02150344
            return;
        }
        if ((trgOrRepeat & (uint)PadButtons.Left) != 0 && _focus >= 8)
        {
            SetFocus(_focus <= 12 ? 4 : 5);                                     // 0x021503B0 (+0x4C) / 0x021503C0 (+0x50)
            return;
        }
        // 0x80000000: the decide mask 0x10 (A) presses the focused widget
        if ((trg & (uint)PadButtons.A) != 0) Decide(_focus);
    }

    /// <summary>The up/down links: left items from table 0x02169564, panel items cyclic
    /// ((i ± 1) mod n, CommuMenuTop_Add's FUN_0200D12C loops).</summary>
    private static int Link(int id, bool up)
    {
        if (id <= 6) return up ? LeftItems[id - 4].Up : LeftItems[id - 4].Down;
        int first = id <= 12 ? 8 : 13, n = id <= 12 ? 5 : 3, i = id - first;
        return first + (up ? (i + n - 1) % n : (i + 1) % n);
    }

    private static int PanelOf(int id) => id is >= 8 and <= 12 ? 3 : id is >= 13 and <= 15 ? 4 : -1;

    /// <summary>The focus moves to <paramref name="id"/>; its focus-in callback 0x0214FA3C runs (SE 0x78/3
    /// when the widget has +0x90 bits 1 and 2 and +0xAD, the start-up flag, is clear).</summary>
    private void SetFocus(int id)
    {
        _focus = id;
        if (id is >= 4 and <= 6)
        {
            int oldPanel = -1, newPanel = id == 4 ? 3 : id == 5 ? 4 : -1;
            if (_focusLeft != id)
            {
                if (_focusLeft == 4) oldPanel = 3;
                if (_focusLeft == 5) oldPanel = 4;
                _focusItem = 0;
            }
            _leftArt.SetMotion(0x818000 | (id - 4));                                           // FUN_0214F9DC(new, 1)
            _focusLeft = id;
            var it = LeftItems[id - 4];
            _arrow.SetPixelPosition(it.ArrowX, it.ArrowY);
            SwitchPanel(oldPanel, newPanel);
        }
        else
        {
            _focusItem = id;                                                    // +0x98
            _retained[PanelOf(id) - 3] = id;
        }
        Info(id);
        if (!_initial) _game.Platform.Sound.PlayEffect(0x78, 3);
    }

    /// <summary>The panel switch in 0x0214FA3C with its state bytes +0xA4 (panel to close), +0xA5 (panel
    /// to open), +0xA6 (closing), +0xA7 (opening) and the task +0xA0.</summary>
    private void SwitchPanel(int oldPanel, int newPanel)
    {
        sbyte o = (sbyte)oldPanel, n = (sbyte)newPanel;
        if (_next == n) return;
        if (_panelTask is null) { _closingTarget = o; _next = n; }
        else if (oldPanel < 0 || _opening != o)
        {
            if (oldPanel >= 0 && _closing == o) { _next = n; return; }
            if (newPanel >= 0 && _opening == n) return;
            if (newPanel < 0 || _closing != n) { _closingTarget = o; _next = n; }
            else { oldPanel = -1; _opening = -1; _closingTarget = -1; _next = n; }
        }
        else
        {
            PlayPanel(oldPanel, 8);
            oldPanel = -1;
            _opening = -1;
            _closingTarget = -1;
            _next = n;
        }
        if (oldPanel < 0)
        {
            _panelTask = null;
            if (newPanel >= 0)
            {
                _opening = n;
                PlayPanel(newPanel, _startInPanel ? 6 : 5);
                _panelTask = WaitOpened;
            }
        }
        else
        {
            _closing = o;
            PlayPanel(oldPanel, 7);
            _panelTask = WaitClosed;
        }
    }

    /// <summary>0x0215054C: once the closing panel's items stopped, open the next one.</summary>
    private bool WaitClosed()
    {
        if (PanelPlaying(_closingTarget)) return false;
        _closing = -1;
        if (_next >= 0)
        {
            _opening = _next;
            PlayPanel(_next, 5);
            _panelTask = WaitOpened;
        }
        else _panelTask = null;
        return true;
    }

    /// <summary>0x021505A0: once the opening panel's items stopped, done.</summary>
    private bool WaitOpened()
    {
        if (PanelPlaying(_next)) return false;
        _opening = -1;
        _panelTask = null;
        return true;
    }

    /// <summary>0x021503D0: a pad trigger in 0x3C (right, left, A, B) finishes the panel animations.</summary>
    private void SkipPanelAnimations(InputState input)
    {
        if (((uint)input.Trigger & 0x3C) == 0) return;
        if (_closing < 0)
        {
            if (_opening >= 0)
            {
                PlayPanel(_next, 6);
                _opening = -1;
            }
        }
        else
        {
            PlayPanel(_closingTarget, 8);
            if (_next >= 0) PlayPanel(_next, 6);
            _closing = -1;
        }
        _panelTask = null;
    }

    private bool PanelPlaying(int panel) => panel is 3 or 4 && _panelItems[panel - 3].Any(m => m.Playing);

    /// <summary>FUN_021504B8 → FUN_02150448 / FUN_02150480: one motion on every item of a panel.</summary>
    private void PlayPanel(int panel, int motion)
    {
        if (panel is not (3 or 4)) return;
        foreach (var m in _panelItems[panel - 3]) m.Play(motion);
    }

    /// <summary>FUN_0214F784: the CommonInfo text for the focused item (tables 0x02168A20 / 0x02168A3C;
    /// id 12 while locked uses message 4) → CommonInfo func_0x021BD730.</summary>
    private void Info(int id)
    {
        InfoItem = id;
        if (id == 12 && _quizLocked) HelpPanel.Show(4);
        else if (_game.Tables?.CommuTopInfo is { } messages)
        {
            int message = id switch
            {
                >= 4 and <= 6 when id - 4 < messages.Left.Length => messages.Left[id - 4],
                >= 8 and <= 15 when id - 8 < messages.Right.Length => messages.Right[id - 8],
                _ => 0x92,
            };
            if (message != 0x92) HelpPanel.Show(message);
        }
    }

    /// <summary>Decide on a focused widget: the left items' collision handler 0x0214FD04 and focus target
    /// 0x02150344, the items' handler 0x0215022C → table 0x02169504[id].</summary>
    private void Decide(int id)
    {
        switch (id)
        {
            case 4 or 5:
                // FUN_0214FD04: focus the right container +0x30 and the panel (+0x34 / +0x38); the panel's
                // focused child (0x021B7ED0) is its item with +0x90 bit 0
                SetFocus(_retained[id - 4]);
                break;
            case 6:
                _game.Platform.Sound.PlayEffect(0x78, 0);
                _menu.EndWith(1);                                               // FUN_0214DD6C(menu, 1)
                Leave();
                break;
            case 8: ToPage(id, 2, needsDeck: true, clearBattle: true); break;                 // 0x0214FDCC
            case 9: ToExit(id, 6, withArg: true); break;                                       // 0x0214FEB8
            case 10: ToPage(id, 6, needsDeck: false, clearBattle: false); break;              // 0x0214FE30
            case 11: ToExit(id, 7, withArg: false); break;                                     // 0x0214FE70
            case 12:                                                                           // 0x0214FF30
                if (_quizLocked) { _game.Platform.Sound.PlayEffect(0x78, 2); break; }
                ToPage(id, 0xB, needsDeck: false, clearBattle: false);
                break;
            case 13: WiFi(); break;                                                            // 0x0214FFE8
            case 14:                                                                           // 0x0214FF88
                _game.Platform.Sound.PlayEffect(0x78, 0);
                _menu.Arg14 = id - 7;
                _menu.Arg18 = 0;                                                // FUN_0214DD8C(menu, 0)
                _menu.Page = 0x13;
                Leave();
                break;
            case 15:                                                                           // 0x021501F8
                _game.Platform.Sound.PlayEffect(0x78, 0);
                _locked = true;                                                 // FUN_0214FD84
                RunBlocking(SaveThenEnd());
                break;
        }
    }

    private bool NoDeck()
    {
        if (_hasDeck) return false;
        _game.Platform.Sound.PlayEffect(0x78, 2);
        _locked = true;                                                         // FUN_0214F814: FUN_0214FD84
        RunBlocking(MessageThenUnlock(0x50));                                   // task 0x0214EF08
        return true;
    }

    /// <summary>0x021501F8 after its SE: FUN_021516F0(win, 0x10), FUN_0214DD6C(menu, 0xD), FUN_0214F7DC.</summary>
    private IEnumerable<int> SaveThenEnd()
    {
        foreach (var f in SaveWithMessage(0x10)) yield return f;
        _menu.EndWith(0xD);
        Leave();
    }

    /// <summary>Show a message, wait until it has closed (func_0x021BAC28 … func_0x021BAD2C), then
    /// FUN_0214FDA4 (widgets unlocked).</summary>
    private IEnumerable<int> MessageThenUnlock(int id)
    {
        _window.Show(id);
        while (!_window.Closed) yield return 0;
        _locked = false;
    }

    private void RunBlocking(IEnumerable<int> task)
    {
        _blocking = task.GetEnumerator();
        if (!_blocking.MoveNext()) _blocking = null;
    }

    private void ToPage(int id, int page, bool needsDeck, bool clearBattle)
    {
        if (needsDeck && NoDeck()) return;
        _game.Platform.Sound.PlayEffect(0x78, 0);
        _menu.Arg14 = id - 7;                                                   // FUN_0214DD80(menu, FUN_0214FA20(id))
        _menu.Page = page;                                                      // FUN_0214DD60
        if (clearBattle) ClearBattleFlags();
        Leave();
    }

    private void ToExit(int id, int code, bool withArg)
    {
        if (NoDeck()) return;
        _game.Platform.Sound.PlayEffect(0x78, 0);
        if (withArg) _menu.Arg14 = id - 7;
        _menu.EndWith(code);
        ClearBattleFlags();
        Leave();
    }

    /// <summary>strb 0 to 0x020AFEB0 and 0x020AFEB4 (battle setup block +0x20 / +0x24).</summary>
    private void ClearBattleFlags()
    {
        _game.Globals.Battle.Raw[0x20] = 0;
        _game.Globals.Battle.Raw[0x24] = 0;
    }

    /// <summary>0x0214FFE8: Nintendo Wi-Fi Connection.</summary>
    private void WiFi()
    {
        if (NoDeck()) return;
        _game.Platform.Sound.PlayEffect(0x78, 0);
        _locked = true;                                                         // +0xA8 = 0, FUN_0214FD84
        var comm = _menu.Comm;
        if (!comm.InitWiFi()) { RunBlocking(MessageThenUnlock(0x25)); return; } // settings erased
        switch (comm.ConnectWfc())
        {
            case WfcConnectResult.Error:
                Leave();                                                        // the switch then opens page 0x18
                break;
            case WfcConnectResult.Cancelled:
                _locked = false;                                                // FUN_0214FDA4, back to the menu
                break;
            case WfcConnectResult.Connected:
                comm.ExportUserData(_game.Globals.Save.Image.Data);
                _menu.Arg14 = 13 - 7;
                _menu.Page = 0xE;
                ClearBattleFlags();
                Leave();
                break;
        }
    }

    /// <summary>0x0214F834: the back button (touch or B).</summary>
    private void Back()
    {
        _back.SetMotion(0x510001);                                              // the button's pressed motion (func_0x021b3fc4)
        _game.Platform.Sound.PlayEffect(0x78, 1);
        Leave();
    }

    /// <summary>FUN_0214F7DC: input off, then the cleanup 0x0214ED70 (4 frames, fade to black).</summary>
    private void Leave()
    {
        _inputOn = false;
        _focus = 0;
        _phase = Phase.Leaving;
        _leaveWait = 4;
    }

    private void Draw()
    {
        var p = _game.Platform;
        var bottom = p.BottomScreen;
        bottom.Clear(0xFF000000);
        int s = _baseCounter >> 2;
        _baseBg.ScrollX = -s;
        _baseBg.ScrollY = s;
        _baseBg.Draw(bottom);
        _topRight.ScrollX = -(_right.X >> 12);
        _topRight.ScrollY = -(_right.Y >> 12);
        _topRight.Backdrop = 0;
        DrawLayer(bottom, _topRight);
        // the focus decoration 0x0214F970 is not drawn: the rectangle that places it is not found
        _cursor.Visible = false;
        _stage.Draw(bottom);

        var top = p.TopScreen;
        top.Clear(0xFF000000);
        HelpPanel.Draw(top);
        _window.Draw(bottom);                                                   // main engine = bottom here
    }

    /// <summary>A wrapping BG layer whose colour 0 is transparent (Backdrop 0 marks it).</summary>
    private static void DrawLayer(IScreen screen, TileBackground bg)
    {
        Span<uint> under = screen.Pixels.ToArray();
        bg.Draw(screen);
        var px = screen.Pixels;
        for (int i = 0; i < px.Length; i++) if (px[i] == 0) px[i] = under[i];
    }
}

/// <summary>The pad object's trigger and repeat bits (FUN_02028F98; ctor 0x02028B90: +0x10 = 0xF frames
/// before the first repeat, +0x14 = 4 frames between repeats). A bit held for n frames (n counts the
/// trigger frame as 1) repeats when n first exceeds 0xF, then whenever (n − 0xF) is a multiple of 4;
/// releasing it resets its counter and its repeating state.</summary>
public sealed class PadRepeat
{
    private const int Delay = 0xF, Interval = 4;
    private readonly int[] _count = new int[16];
    private uint _repeating;                                     // +0x2C

    /// <summary>+0x28: the bits that repeat this frame.</summary>
    public uint Repeat { get; private set; }

    public void Update(InputState input)
    {
        uint held = (uint)input.Held;
        Repeat = 0;
        _repeating &= held;
        for (int i = 0; i < 16; i++)
        {
            uint bit = 1u << i;
            if ((held & bit) == 0) { _count[i] = 0; continue; }
            _count[i]++;
            if ((_repeating & bit) == 0)
            {
                if (_count[i] > Delay) { _repeating |= bit; Repeat |= bit; }
            }
            else if ((_count[i] - Delay) % Interval == 0) Repeat |= bit;
        }
    }
}
