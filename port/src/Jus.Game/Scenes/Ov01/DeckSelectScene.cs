using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;
using Jus.Game.Net.Wfc;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov07;
using PadRepeat = Jus.Game.Engine.PadRepeat;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// Scene 4 (DeckSelect.cpp), overlay 1. Entry: DeckSelect_Add 0x021572B8 (work 0x318, +0x310 = the mode); wrapper: main
/// 0x0206E884 (mode 6 when director +0x14 is set).
/// <para>Decks (DeckSelect_InitDeckData 0x021591C8, FUN_021571A8 / FUN_0215716C):
/// tab 0 = user decks at save +0xB04 (count byte +0xAB4, 0x5C per entry, 0x02071F10/54);
/// tab 1 = unlocked builtin decks, bit arrays at save +0x9EC/+0xA04/+0xA14 for types 1/7/8 (deck/Deck.aar, folders from
/// arm9 0x0209E590 through FUN_02070A28);
/// tab 2 = stored decks at save +0x2BD4 (count byte +0xAB5, 0x02072070/D8).
/// Names at record +0x40 (0x1A bytes). 0x0215728C / 0x02157268 map the chosen tab/list index into battle setup
/// 0x020AFEB0 (+0x20) and 0x020AFEB4 (+0x24).</para>
/// <para>Mode set-up (InitDeckData calls table 0x02169D8C[mode]): translated for mode 5 (0x0215C4D0: tab = 0x020AFEB0,
/// cursor = 0x020AFEB4, the first Y button +0x78 hidden and disabled (0x0215A9CC), the list's press handler 0x0215C7F4;
/// tab 0 without user decks → tab 1) and mode 4 (0x0215C528: tab 0, cursor = 0x020AFEB4, tabs 1 and 2 hidden
/// (0x0215AA74), both Y buttons hidden), mode 6 (VS CPU, 0x0215C748: mode 5's set-up on slot DAT_020AFEDD of
/// 0x020AFEB0/B4, Start +0x74 hidden too, press handler 0x0215CA44 = 0x0215C7F4 on that slot) and modes 7–12.</para>
/// <para>The communication menu's modes: 8 (exchange, 0x0215CCE8) and 9 (0x0215CD74) choose an own deck and open with message
/// 0x5B / 0x5A, or with 0x74 on tab 2 when the list of received decks is full; 10 shows a password (0x0215D724); 11
/// (0x0215CDF0, press handler 0x0215D4F0) puts the owner of a received deck on the friend list; 12 (0x0215CD90, 0x0215D338),
/// which scene 37 opens when there is no room for a new deck (0x020701F0), deletes one and leaves with code 0.</para>
/// <para>Mode 0, a wireless group (0x0215C580, 0x0215C61C): the slot 0x020AFE98 chooses among the user decks only.
/// <see cref="SelectStandby"/> (+0x2E0) covers the top screen (BG3, priority 1) after Y (0x0215A30C, +0x313),
/// <see cref="SelectStandbyBar"/> (+0x2E4) shows who is ready, <see cref="CommWrapDisconnect"/> (+0x2EC) watches the group;
/// <see cref="CommWrapNewComer"/> (+0x2F0) only acts in a Wi-Fi group of friends. Slot 0 chooses with A and goes on to the stage select.
/// The others have an OK button (+0x90, record 0x0216C918, key Start) and then wait under message 0x4B until the host
/// starts the battle (0x0215C944). Modes 2 and 3, a Wi-Fi group (0x0215C5C4), are the same with the voice chat and a time
/// limit (0x0215CB54): when it is over, the deck under the cursor is chosen, or the first one that can fight.</para>
/// <para>Presentation (0x0215754C; FUN_02043264 is not called, so the main engine is the top screen):</para>
/// <list type="bullet">
/// <item>Sub BG1 deck_sel00 (+0x20), sub BG2 deck_sel01 (+0x24, y = 8), sub BG3 info/bg (+0x28, a jus_TagIPCT "Position"
/// (0,0) → (256, −256) over 0x400 frames, flag 2, repeating: jus_TagIPCT::vfunc_42 0x02013A50), main BG2 deck_base (+0x2C).
/// By mode: deck_sel00 takes deckselect/deck_t_sel00.ncl (default), deck_a_sel00.ncl (1, 4) or deck_c_sel00.ncl (6), and
/// info/bg Commu/com_bg.ncl (default) or JArena/arena_bg.ncl (1, 4) (FUN_0215853C + FUN_0201710C).</item>
/// <item>Sprites (table 0x0216C4F0, 12 × {x, y, motion, bank}, FUN_02158CA4): 0–10 on the sub display 0x0203B3F4,
/// parented to node +0x150; 11 (the "invalid deck" plate 0x882005, +0x5C) on the main display, node +0x154, DrawPrio 0xA0.
/// +0x30 = the mode's header 0x880000 + {2 default, 1 for 1/4, 0 for 5, 3 for 6} (DrawPrio 0xA1); +0x34 the list header
/// 0x880017 / 0x880018 (tab 2) at (0xCC, 0x2C), DrawPrio 0x61; +0x38/+0x3C/+0x40 the tab plates 0x880008 + 2i (+1 for the
/// current tab), children of the tab widgets; +0x44 / +0x48 (0x880006 / 0x880007) the tab-row ends, hidden with fewer than
/// two tabs (InitDeckData positions them from the visible tabs' widths 0x02169D74); 7–10 belong to the Y panels.</item>
/// <item>List group +0x60 (sprites +0x34…+0x48 and BG1/BG2 are its children) slides in from x = 256 by its "show" motion
/// 1 (0x02158AA0: x 256 at frame 0, 0 at frame 8, 'LI'; the B and Start buttons' "Disp" keys hide them until frame 8),
/// started by FUN_02150094 (SetState 0x10) in DeckSelect_Add.</item>
/// <item>Buttons (records 0x0216C5B0, 7 × 0x28: x, y, idle motion, bank, pressed motion, disabled motion (states 8/10,
/// FUN_021B400C), handler, key, box; FUN_02158DC8: sprite DrawPrio 0x66, widget 0x40, +0xAA = 1, +0xB1 = 1 with a key):
/// B (0x100, 0xC0) → 0x0215A274 at the end of 0x510001; Start (0x9C, 0xC0) → 0x0215A298 at the end of 0x51000D; two Y
/// buttons (0xCE, 0xC0); the three tab widgets (no art) whose handlers run at the press (FUN_021B65E8).</item>
/// <item>Tab state 0x021594EC: tab plates, tab keys (R = 0x200 for the tab after the current one, L = 0x100 otherwise;
/// a hidden tab hands its key on to the next / previous visible tab, else to 0x0215A4E0 which does nothing), the Start
/// button enabled only on tab 0 with user decks in modes 5/4/1, the second Y button only on tabs 1/2; the list header;
/// the tab-row tiles of BG2 (map vfunc 0x84 = jus_Class_0209b4f0::vfunc_33 0x020497DC: tile bits 0–9).</item>
/// <item>Row palettes of BG2 (map vfunc 0x88 = vfunc_34 0x020497DC: bits 12–15): all 0xB (0x02159AC4), then (tab 0,
/// mode ≠ 7: 0x02159AEC from the list's scroll row) per visible row 0xB for a usable deck (FUN_0207879C = 0), else 10;
/// rows past the list 10 (0x02159BF4).</item>
/// <item>The cursor deck on the top screen: 0x0215A778 → <see cref="DeckSelectDeckDisp"/>; the plate +0x5C shown when
/// the deck is not usable (FUN_0207879C &amp; 0x1F ≠ 0 or FUN_02078814 fails).</item>
/// </list>
/// <para>Input:</para>
/// <list type="bullet">
/// <item>The list (ov12 list widget, ALWidgetImp::Create 0x021AE114 at (10, 0x30), 0xE0 × 0x78, rows 0xE0 × 0x18, 5 shown,
/// +0x13C = 1, +0x140 = 1 wraps, +0x141 = 1 pages; key handler 0x021AE8DC on trigger | repeat (FUN_02028F98)): Down / Up
/// one row (wrapping), Right / Left one page (vfunc 0x1A4 = FUN_021ADB60). Each move plays the key sound FUN_021B7714 →
/// DAT_021D514C = 0x02158A64 → SE 0x78/3 (registered for keys 1/2/4/8/0x10000 with 0x30078).</item>
/// <item>A on the list → 0x0215C7F4 (event 4): nothing on an empty list; the check 0x0215A664: FUN_0207879C ≠ 0 → SE
/// 0x78/2 and CommonWindow message 0xD (0xE / 0xF for bit 0x10 with / without bits 0–3), waited for; else FUN_02078814 on
/// the stored record fails → SE 0x78/2; else 0x020AFEB0 = FUN_0215728C, 0x020AFEB4 = FUN_02157268, +0x311 = 0, SE 0x78/0,
/// fade out (0x02159EF4).</item>
/// <item>B → 0x0215A274: +0x311 = 1, SE 0x78/1, fade out. Start → 0x0215A298: when the cursor is in the list 0x020AFEB0 =
/// the tab, 0x020AFEB4 = FUN_02157268(cursor), +0x311 = 4, else +0x311 = 2; SE 0x78/0; fade out.</item>
/// <item>Tabs 0x0215A3B4 / 0x0215A418 / 0x0215A47C: the current tab only refocuses the list; another tab sets +0x304,
/// 0x021594EC, 0x0215A778, cursor 0 when the list is not empty, SE 0x78/3.</item>
/// </list>
/// The list rows (0x0215AB48, FUN_02159CAC, FUN_0215B140 → FUN_0215B20C) print the row number, the deck name and the
/// battle / support / help counts with inline glyphs registered by FUN_021CB4D4 (see <see cref="DrawRows"/>).
/// Presentation timing still requires DS framebuffer comparison.
/// </summary>
public sealed class DeckSelectScene : ISceneTask
{
    public sealed record DeckEntry(int Kind, int Index, string Name, byte[] Record);

    public const int ListX = 10, ListY = 0x30, RowHeight = 0x18, VisibleRows = 5;

    private enum Phase { FadeIn, Opening, Browse, Message, Menu, Password, FadeOut }
    private readonly JusGame _game;
    private readonly AlftFont _font,_smallFont;
    private readonly ResourceManager _deckResources;
    private readonly TileBackground _personalBg;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _personalArt;
    private readonly byte[] _personalNames,_locations;
    private bool _personalView;
    /// <summary>DeckSelect_PersonalCreate's first argument (0x0215754C switch on +0x310: 5/6 → 0, 1/4 → 1, the rest → 2).</summary>
    private int _personalKind;
    /// <summary>0x02169DE0: digit fields (2 × 6), text fields 0x02169DEC (4 × 4), BG colours 0x02169DFC / 0x02169E12.</summary>
    private readonly byte[] _personalLayout;
    /// <summary>DeckSelectPersonal +0xC, set by FUN_0215EFFC from FUN_0215A778; null hides the digits (FUN_0215F124(0)).</summary>
    private byte[]? _panelRecord;
    /// <summary>The four text fields (+0x28..+0x34) as task 0x0215EE38 last set them (initially "", 0x0216CB8C); they
    /// are only rewritten while +0xC is set, so a null record keeps them.</summary>
    private readonly byte[][] _panelTexts=[[],[],[],[]];
    private readonly byte[] _deckSuffix;                                // 0x02169D6C
    private readonly DeckPasswordPage? _passwordPage;                   // mode 10: +0x2E8
    public bool PersonalView=>_personalView;
    /// <summary>The record the personal panel shows (DeckSelectPersonal +0xC), null = digits hidden.</summary>
    public byte[]? PanelRecord=>_panelRecord;
    public byte[]? Password=>_passwordPage?.Password?.ToArray();
    public int PasswordScroll=>-(_passwordPage?.Y??0);
    public (int X,int Y) TabPosition(int i)=>(_tabs[i].WorldPosition.X>>12,_tabs[i].WorldPosition.Y>>12);
    /// <summary>The password page's thumb y, and whether it takes input.</summary>
    public (int Thumb,bool Ready) PasswordPage=>(_passwordPage?.ThumbY??0,_passwordPage?.Ready??false);
    private readonly List<DeckEntry>[] _pages = [[], [], []];
    private readonly int _mode;
    /// <summary>The entry of 0x020AFEB0 / 0x020AFEB4 the choice goes to.</summary>
    private readonly int _slot;
    private readonly SelectStandby? _board;                             // +0x2E0
    private readonly SelectStandbyBar? _bar;                            // +0x2E4
    private readonly CommWrapDisconnect? _disconnect;                   // +0x2EC
    private readonly CommWrapNewComer? _newComer;                       // +0x2F0
    private bool _timedOut;                                             // +0x301
    private IEnumerator<int>? _timeUpTask;                              // 0x0215CBA4
    private readonly SpriteWidget? _okButton;                           // +0x90
    private bool _boardShown;                                           // +0x313
    private bool _locked;                                               // +0xA8 of the group +0x60, which holds the list and the buttons
    private readonly Stage _sub = new(), _main = new();
    private readonly TileBackground _sel00, _sel01, _info, _base;
    private readonly Widget _infoNode = new(), _node150 = new(), _node154 = new(), _group60 = new(), _group64 = new();
    private readonly SpriteWidget _header, _listHeader, _plate;
    private readonly SpriteWidget[] _tabPlates = new SpriteWidget[3];
    private readonly SpriteWidget?[] _rowEnds = new SpriteWidget?[2];
    private readonly Widget[] _tabs = new Widget[3];
    private readonly bool[] _tabShown = [true, true, true];
    private readonly SpriteWidget _bButton, _startButton, _y1Button, _y2Button;
    private readonly int[] _tabKey = new int[3];
    private readonly Action?[] _tabHandler = new Action?[3];
    private readonly ComicDeck _rowDeck, _shownDeck;
    private readonly BattleAbilityTable _abilities;
    private readonly DeckSelectDeckDisp _disp;
    private readonly Ov05MessageWindow _window;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _glyphBank,_manageBank,_buttonArt;
    private int _swapSource=-1,_pendingManage=-1;
    private readonly DeckSelectMenu _menu=new();
    /// <summary>Layers 0x3E are darkened by <see cref="JusGame.Fade2"/> (0x0215AAA0 … 0x0215AAF4), except window 0 while it is on.</summary>
    private bool _dimmed,_menuWindow;
    private Action? _afterDim;
    /// <summary>+0x2DC: CommonPaletteAnime_Create(the row cursor's palette, 0x21, 5, 5, 0x80), +0x16 = 0x8DF, +0x18 = 0, +0x1A = 0x1E.</summary>
    private readonly PaletteAnimation _skinGlow;
    private readonly int _openingMessage=-1;                            // +0x30C
    public bool ManagementOpen=>_menu.Shown;
    public DeckSelectMenu Menu=>_menu;
    public bool SwapPending=>_swapSource>=0;
    public int ActionIndex=>_menu.Focus;
    private bool HasNewRow=> (_mode==7&&_tab==0 || _mode==10&&_tab==2)&&_pages[_tab].Count<50;
    private int ListCount=>_pages[_tab].Count+(HasNewRow?1:0);
    private bool NewRow=>HasNewRow&&_cursor==_pages[_tab].Count;
    private int[] Actions=>_mode!=7?[4,5]:NewRow?[6,5]:_pages[0].Count>=DeckSaveData.MaxDecks?[0,1,3,4,5]:_pages[0].Count<2?[0,1,2,4,5]:[0,1,2,3,4,5];
    /// <summary>One sprite per glyph motion. It runs from the scene's start, and every row shows a copy of it, so the "new" marks
    /// (0x880019 / 0x88001A, 24 frames) blink together; a tab change does not restart them (seen in melonDS).</summary>
    private readonly Dictionary<int, SpriteActor> _glyphActors = [];
    private readonly TextCanvas?[] _rowText = new TextCanvas?[VisibleRows];

    /// <summary>The text of visible row <paramref name="r"/> as last drawn (text node +0x158[r]).</summary>
    public TextCanvas? RowCanvas(int r) => _rowText[r];

    /// <summary>A registered inline glyph's node: the sprite's motion and its x offset in the node.</summary>
    private sealed record RowGlyph(int Motion, int OffsetX);
    private readonly PadRepeat _repeat = new();
    private readonly DynamicMotionSet _show = new();
    private int _tab, _cursor, _scroll, _exitCode = -1;
    /// <summary>FUN_02158FC0: the scroll bar at (0xF6, −0xC) of the list, margin 0xC, thumb 0x0215911C; its press callback
    /// 0x021591B8 does nothing.</summary>
    private readonly ScrollBar _scrollBar = new(0x88, 0xC, 0x20)
        { X = ListX + 0xF6, Y = ListY - 0xC, Box = (-16, 0, 0, 0x88), ThumbBox = (-13, 0, 0, 0x20) };
    private (bool Hit, ScrollCommand Command, int Value) _scrollTouch;
    private Phase _phase = Phase.FadeIn;

    public DeckSelectScene(JusGame game, int mode)
    {
        _game = game;
        var p = game.Platform;
        _mode = game.Globals.Director.Unk14 != 0 ? 6 : mode & 0xFF;
        // 0x0215C748 indexes 0x020AFEB0 / 0x020AFEB4 by DAT_020AFEDD (stage work +1) as it is; the arrays have 4 entries
        _slot = _mode == 6 ? game.Globals.Stage.Raw[1] : Group ? game.Globals.Battle.I32(8) : 0;
        if ((uint)_slot > 3) { p.Log($"DeckSelect: mode {_mode} slot {_slot} reads past 0x020AFEB0[4]; slot 0 used"); _slot = 0; }
        _font = AlftFont.Load(p.Assets, "font/jskfont.aft");
        var tables = game.Tables ?? throw new InvalidDataException("jus/arm9tables.json is missing (deck folders 0x0209E590): re-run `jus extract`");
        var data = game.Globals.Save.Image.Data;

        // DeckSelect_InitDeckData 0x021591C8
        int nUser = Math.Min((int)data[0xAB4], 50);
        for (int i = 0; i < nUser; i++)
            AddDeck(0, i, data.AsSpan(0xB04 + i * 0x5C, 0x5C).ToArray(), _pages[0]);
        var deckRes = _deckResources = new ResourceManager(p.Assets);
        deckRes.Mount("deck/Deck.aar");
        foreach (var (kind, count, offset) in new[] { (1, 4, 0x9EC), (7, 50, 0xA04), (8, 20, 0xA14) })
        {
            string group = "deck/" + tables.DeckFolders[kind];
            for (int i = 0; i < count; i++)
                if ((data[offset + (i >> 3)] & (1 << (i & 7))) != 0)
                    AddDeck(kind, i, deckRes.Read($"{group}/{i:D3}.bin"), _pages[1]);
        }
        int nOther = Math.Min((int)data[0xAB5], 50);
        for (int i = 0; i < nOther; i++)
            AddDeck(2, i, data.AsSpan(0x2BD4 + i * 0x5C, 0x5C).ToArray(), _pages[2]);

        var komas = KomaTable.Load(p.Assets);
        var shapes = KomaShapes.Load(p.Assets);
        _rowDeck = new ComicDeck(komas, shapes);                        // +0x2D0
        _shownDeck = new ComicDeck(komas, shapes);                      // +0x2CC
        _abilities = BattleAbilityTable.Load(p.Assets);
        _window = new Ov05MessageWindow(game, CommWinMessages.Load(p.Assets), _font);   // func_0x021BA49C(1, 0, 0) → +0x2D8

        // 0x0215754C: archives and BG layers
        var res = new ResourceManager(p.Assets);
        res.Mount("deckselect/deckselect.aar");
        res.Mount("deckselect/deck_sel_tex.aar");
        res.Mount("deckselect/deck_sel_obj00.aar");
        res.Mount("deckselect/deck_sel_obj01.aar");
        _manageBank=VsSceneArt.Bank(res,0x881000);
        res.Mount("deckselect/password_obj.aar");
        res.Mount("Common/button.aar");
        _buttonArt=VsSceneArt.Bank(res,0x510000);
        var personalRes=new ResourceManager(p.Assets);
        personalRes.Mount("database/database.aar");personalRes.Mount("database/personal_obj.aar");
        _personalBg=VsSceneArt.Background(personalRes,"database/personal_bg2");
        _personalArt=VsSceneArt.Bank(personalRes,0x800000);
        _smallFont=AlftFont.Load(p.Assets,"font/DSFont.aft");
        _personalNames=Dscp.Unpack(p.Assets.Read("bin/pname.bin"));
        _locations=Dscp.Unpack(p.Assets.Read("bin/location.bin"));
        _personalLayout=tables.ReadRange(0x02169DE0,0x48);
        _deckSuffix = tables.ReadRange(0x02169D6C, 6) ?? throw new InvalidDataException("0x02169D6C not exported (re-run jus extract)");
        var sel00 = DsigImage.Load(res, "deckselect/deck_sel00.dig");
        var info = DsigImage.Load(res, "info/bg.dig");
        int header;
        switch (_mode)
        {
            case 1 or 4: ApplyNcl(sel00, res.Read("deckselect/deck_a_sel00.ncl")); ApplyNcl(info, res.Read("JArena/arena_bg.ncl")); header = 0x880001; _personalKind = 1; break;
            case 5 or 7: header = 0x880000; break;                       // jump table 0x02157CE6: 7 as 5 (the listing hides it)
            case 6: ApplyNcl(sel00, res.Read("deckselect/deck_c_sel00.ncl")); header = 0x880003; break;
            case < 0xD: ApplyNcl(sel00, res.Read("deckselect/deck_t_sel00.ncl")); ApplyNcl(info, res.Read("Commu/com_bg.ncl")); header = 0x880002; _personalKind = 2; break;
            default: header = -1; p.Log($"DeckSelect: mode {_mode} ≥ 0xD leaves the header motion unset in 0x0215754C"); break;
        }
        ApplyPersonalColours(p);
        _sel00 = new TileBackground(sel00, AltmMap.Load(res, "deckselect/deck_sel00.atm"));
        _sel01 = new TileBackground(DsigImage.Load(res, "deckselect/deck_sel01.dig"), AltmMap.Load(res, "deckselect/deck_sel01.atm"));
        _info = new TileBackground(info, AltmMap.Load(res, "info/bg.atm"));
        _base = new TileBackground(DsigImage.Load(res, "deckselect/deck_base.dig"), AltmMap.Load(res, "deckselect/deck_base.atm"));
        _sub.Add(_infoNode);
        _infoNode.Attach(Tween.Position(_infoNode, 0x100000, unchecked((int)0xFFF00000), 0x400, Tween.FlagWrap, repeat: true));

        // sprites 0x0216C4F0
        var t = tables.ReadRange(0x0216C4F0, 12 * 16);
        int T(int i, int f) => BinaryPrimitives.ReadInt32LittleEndian(t.AsSpan(i * 16 + f * 4));
        var banks = new Dictionary<int, (DstxBank, AlmtMotionSet)>();
        SpriteWidget Sprite(int i, int prio)
        {
            int bank = T(i, 3);
            if (!banks.TryGetValue(bank, out var b)) banks[bank] = b = (new DstxBank(res.Read(bank, (byte)'@')), new AlmtMotionSet(res.Read(bank, (byte)'A')));
            var w = new SpriteWidget(b.Item1, b.Item2, T(i, 2)) { DrawPrio = prio << 12 };
            w.SetPixelPosition(T(i, 0), T(i, 1));
            return w;
        }
        _sub.Add(_node150);
        _main.Add(_node154);
        _header = _node150.Add(Sprite(0, 0xA1));
        if (header >= 0) _header.SetMotion(header);
        _node150.Add(_group60);
        _node150.Add(_group64);
        _listHeader = _group60.Add(Sprite(1, 0x61));
        _plate = _node154.Add(Sprite(11, 0xA0));
        _plate.Visible = false;                                         // InitDeckData: +0x5C hidden

        // buttons 0x0216C5B0 (FUN_02158DC8)
        var b0 = tables.ReadRange(0x0216C5B0, 7 * 0x28);
        int B(int i, int f) => BinaryPrimitives.ReadInt32LittleEndian(b0.AsSpan(i * 0x28 + f * 4));
        Widget Build(int i)
        {
            Widget w;
            if (B(i, 2) != 0)
            {
                int bank = B(i, 3);
                if (!banks.TryGetValue(bank, out var bb)) banks[bank] = bb = (new DstxBank(res.Read(bank, (byte)'@')), new AlmtMotionSet(res.Read(bank, (byte)'A')));
                var s = new SpriteWidget(bb.Item1, bb.Item2, B(i, 2)) { DrawPrio = 0x40000 };
                s.State.SetIdleMotion(B(i, 2));                         // 0x021B3F78
                s.State.SetStateMotion(3, B(i, 2));                     // 0x021B3FB0
                s.State.SetPressedMotion(B(i, 4));                      // 0x021B3FC4
                s.State.SetStateMotion(8, B(i, 5));                     // 0x021B400C: states 8 and 10
                s.State.SetStateMotion(10, B(i, 5));
                w = s;
            }
            else w = new Widget { DrawPrio = 0x40000 };
            w.SetPixelPosition(B(i, 0), B(i, 1));
            w.TouchBox = i < 4 ? (-0x30, -0x10, 0, 0) : i < 6 ? (-0x1C, -0x10, 0x1C, 0) : (-0x25, -0x10, 0x25, 0);   // record +0x20, FUN_0216A460
            if (B(i, 7) != 0) w.State.LockAllOnPress = true;            // +0xB1 = 1 with a key
            return w;
        }
        Widget Button(int i, Action? endHandler, Action? startHandler)
        {
            var w = Build(i);
            if (endHandler is not null) w.State.OnEnd(4, endHandler);   // 0x021B6760 (records 0–3)
            if (startHandler is not null) w.State.OnStart(4, startHandler);   // 0x021B65E8 (records 4–6)
            return _group64.Add(w);
        }
        if (_mode == 10) _passwordPage = new DeckPasswordPage(game, res, _font, (SpriteWidget)Build(0));   // FUN_0215D724
        _bButton = (SpriteWidget)Button(0, Back, null);                 // 0x0215A274
        _startButton = (SpriteWidget)Button(1, StartButton, null);      // 0x0215A298
        _y1Button = (SpriteWidget)Button(2, ToggleBoard, null);         // 0x0215A30C
        _y2Button = (SpriteWidget)Button(3, TogglePersonal, null);       // 0x0215A354
        for (int i = 0; i < 3; i++)
        {
            int k = i;
            _tabs[i] = Button(4 + i, null, () => _tabHandler[k]?.Invoke());
            _tabHandler[i] = () => ChangeTab(k);                        // 0x0215A3B4 / 0x0215A418 / 0x0215A47C
            _tabPlates[i] = _tabs[i].Add(Sprite(2 + i, 0x6D));
        }
        _rowEnds[0] = _group60.Add(Sprite(5, 0x6D));
        _rowEnds[1] = _group60.Add(Sprite(6, 0x6D));

        // 0x0215754C: the list rows' inline glyphs, registered into font/jskfont.aft (+0x144) with FUN_021CB4D4. Each is a
        // node (FUN_020152D4) holding a bank-0x880000 sprite (FUN_02158CA4(motion, 0x880000, 0x0203B3F4, 0x68)), or the
        // sprite itself for 0xF380 / 0xF390, or an empty node for 0xF0A0 / 0xF0A1; boxes from FUN_0214DC98. The DSFont
        // registrations (0xF3A0+ / 0xF3B0+, and the copies of 0xF080+ / 0xF090+ / 0xF0A0 / 0xF0A1 / 0xF380) serve the
        // rows of the received decks (FUN_0215B22C).
        if (!banks.TryGetValue(0x880000, out _glyphBank)) banks[0x880000] = _glyphBank = (new DstxBank(res.Read(0x880000, (byte)'@')), new AlmtMotionSet(res.Read(0x880000, (byte)'A')));
        _skinGlow = new PaletteAnimation(_glyphBank.Bank.Texture, 0x21, 5, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };
        for (int i = 0; i < 10; i++) _font.RegisterInlineGlyph(0xF080 + i, new RowGlyph(0x88001B + i, 0), 0, -12, 7, 8);
        for (int i = 0; i < 10; i++) _font.RegisterInlineGlyph(0xF090 + i, new RowGlyph(0x880025 + i, 0), 0, -12, 7, 8);
        _font.RegisterInlineGlyph(0xF0A0, null, 0, 0, 4, 8);
        _font.RegisterInlineGlyph(0xF0A1, null, 0, 0, 3, 8);
        for (int i = 0; i < 0x15; i++) _font.RegisterInlineGlyph(0xF180 + i, new RowGlyph(0x88002F + i, 0), -11, -13, 4, 8);
        _font.RegisterInlineGlyph(0xF280, new RowGlyph(0x88002F, 0), -11, -13, 4, 8);
        for (int i = 0; i < 0x14; i++) _font.RegisterInlineGlyph(0xF281 + i, new RowGlyph(0x880044 + i, 0), -11, -13, 4, 8);
        foreach (int mark in new[] { 0x880019, 0x88001A }) _glyphActors[mark] = new SpriteActor(_glyphBank.Bank, _glyphBank.Motions, mark);
        _font.RegisterInlineGlyph(0xF3C0, new RowGlyph(0x880019, -0x18), 0, -15, 0, 8);   // sprite x = −0x18000 (FUN_0214F764)
        _font.RegisterInlineGlyph(0xF380, new RowGlyph(0x880019, 0), -2, -15, 24, 8);
        _font.RegisterInlineGlyph(0xF390, new RowGlyph(0x88001A, 0), -2, -15, 24, 8);
        for (int i = 0; i < 10; i++) _smallFont.RegisterInlineGlyph(0xF080 + i, new RowGlyph(0x88001B + i, 0), 0, -12, 7, 8);
        for (int i = 0; i < 10; i++) _smallFont.RegisterInlineGlyph(0xF090 + i, new RowGlyph(0x880025 + i, 0), 0, -12, 7, 8);
        _smallFont.RegisterInlineGlyph(0xF0A0, null, 0, 0, 4, 8);
        _smallFont.RegisterInlineGlyph(0xF0A1, null, 0, 0, 3, 8);
        for (int i = 0; i < 5; i++) _smallFont.RegisterInlineGlyph(0xF3A0 + i, new RowGlyph(0x880059 + i, 0), -23, -8, 24, 8);
        for (int i = 0; i < 3; i++) _smallFont.RegisterInlineGlyph(0xF3B0 + i, new RowGlyph(0x88005E + i, 0), -7, -8, 10, 8);
        _smallFont.RegisterInlineGlyph(0xF380, new RowGlyph(0x880019, 0), -2, -15, 24, 8);

        // the mode's set-up (table 0x02169D8C)
        if (_mode is 1 or 5)                                         // both point to 0x0215C4D0 in 0x02169D8C
        {
            int kind=game.Globals.Battle.Raw[0x20],index=game.Globals.Battle.Raw[0x24];
            _tab=kind==0?0:kind==2?2:1;
            _cursor=Math.Max(0,_pages[_tab].FindIndex(e=>e.Kind==kind&&e.Index==index));
            Hide(_y1Button);                                            // 0x0215A9CC(+0x78)
            if (_tab == 0 && _pages[0].Count == 0) _tab = 1;
        }
        else if (_mode == 6)                                            // 0x0215C748: mode 5's set-up on slot DAT_020AFEDD
        {
            int kind = game.Globals.Battle.Raw[0x20 + _slot];
            int index = game.Globals.Battle.Raw[0x24 + _slot];
            _tab = kind == 0 ? 0 : kind == 2 ? 2 : 1;
            _cursor = Math.Max(0, _pages[_tab].FindIndex(e => e.Kind == kind && e.Index == index));
            Hide(_y1Button);                                            // 0x0215A9CC(+0x78)
            Hide(_startButton);                                         // 0x0215A9CC(+0x74)
            if (_tab == 0 && _pages[0].Count == 0) _tab = 1;            // FUN_02071F54 = save deck count 0x020B0D6C
        }
        else if (_mode == 4)
        {
            _tab = 0;                                                   // 0x0215C528
            _cursor = game.Globals.Battle.Raw[0x24];
            _tabShown[1] = _tabShown[2] = false;                        // 0x0215AA74(1), (2)
            _tabPlates[1].Visible = _tabPlates[2].Visible = false;
            Hide(_y2Button);
            Hide(_y1Button);
        }
        else if(_mode==7)
        {
            _tab=0;_cursor=game.Globals.Battle.Raw[0x24];
            _tabShown[1]=_tabShown[2]=false;_tabPlates[1].Visible=_tabPlates[2].Visible=false;
            Hide(_startButton);Hide(_y1Button);Hide(_y2Button);
        }
        else if (_mode is >= 8 and <= 12)
        {
            _tabShown[1] = false;                                       // 0x0215AA74(1)
            _tabPlates[1].Visible = false;
            Hide(_startButton);
            Hide(_y1Button);
            if (_mode >= 11)                                            // 0x0215CDF0, 0x0215CD90
            {
                _tabShown[0] = false;
                _tabPlates[0].Visible = false;
                _tab = 2;
                _cursor = 0;
            }
            else
            {
                _cursor = game.Globals.Battle.Raw[0x24];
                if (_mode == 10) _tab = _pages[0].Count == 0 ? 2 : 0;   // 0x0215D724
                else
                {
                    _tab = (sbyte)game.Globals.Battle.Raw[0x20];        // 0x0215CCE8
                    if (_tab == 0)
                    {
                        bool full = _pages[2].Count == ReceivedDecks.Limit;
                        if (full) _tab = 2;
                        _openingMessage = full ? 0x74 : _mode == 9 ? 0x5A : 0x5B;
                    }
                }
            }
        }
        else if (Group)                                                 // 0x0215C580 / 0x0215C5C4, 0x0215C61C
        {
            if (_mode != 0) game.Comm.Wrappers.StartVoice();
            _board = new SelectStandby(game);
            _bar = new SelectStandbyBar(game, 0x61, _mode == 0 ? 0 : 1) { Proceed = GroupProceeds, Error = GroupBroken, TimeUp = TimeUp };
            _tabShown[1] = _tabShown[2] = false;                        // 0x0215AA74(1), (2)
            _tabPlates[1].Visible = _tabPlates[2].Visible = false;
            Hide(_startButton);
            Hide(_y2Button);
            _tab = 0;
            _cursor = game.Globals.Battle.Raw[0x24 + _slot];
            _disconnect = new CommWrapDisconnect(game, _window, GroupEnded, () => _locked = true, Unlock);
            _newComer = new CommWrapNewComer(game, _window, _disconnect, () => _locked = true, Unlock);
            _bar.Disconnect = _disconnect;
            _bar.NewComer = _newComer;
            if (_slot != 0)
            {
                var ok = tables.ReadRange(0x0216C918, 0x28);            // FUN_02158DC8 as for the buttons above
                int O(int f) => BinaryPrimitives.ReadInt32LittleEndian(ok.AsSpan(f * 4));
                var (bank, motions) = banks[O(3)];
                _okButton = _group64.Add(new SpriteWidget(bank, motions, O(2)) { DrawPrio = 0x66000 });
                _okButton.SetPixelPosition(O(0), O(1));
                _okButton.TouchBox = (-128, -12, 0, 12);                // static initializer 0x0216A724
                _okButton.State.SetIdleMotion(O(2));
                _okButton.State.SetStateMotion(3, O(2));
                _okButton.State.SetPressedMotion(O(4));
                _okButton.State.SetStateMotion(8, O(5));
                _okButton.State.SetStateMotion(10, O(5));
                _okButton.State.LockAllOnPress = true;
                _okButton.State.OnStart(4, OkPressed);                  // 0x0215C8A0
            }
        }
        else p.Log($"DeckSelect: the set-up of mode {_mode} (table 0x02169D8C) is not translated; tab 0, cursor 0");
        if ((uint)_tab > 2) _tab = 0;
        PlaceTabs(tables);

        // 0x02158AA0: the list group's show motion
        _group60.DynamicMotions = _show;
        _group60.X = 0x100000;
        _show.AddPositionKey(_group60, 0);
        _group60.X = 0;
        _show.AddPositionKey(_group60, 8);
        _show.SetCurve(LinearInterpolator.Linear);
        _show.SetId(1);
        _group60.X = 0x100000;
        _bButton.Visible = _startButton.Visible = false;                // "Disp" key at frame 0

        RowPalettesAll();                                               // 0x02159AC4
        TabState();                                                     // 0x021594EC
        int n = ListCount;                                     // list cursor (DeckSelect_Add)
        if (n != 0) { if (_cursor >= n) _cursor = 0; }
        else _cursor = 0;
        _scroll = Math.Clamp(_cursor, 0, Math.Max(0, n - VisibleRows));
        if (_tab == 0 && _mode != 7) RowPalettes();                     // 0x02159AEC
        RowPalettesPast();                                              // 0x02159BF4
        _disp = new DeckSelectDeckDisp(p.Assets, c => (uint)c < (uint)tables.SeriesCodes.Length ? tables.SeriesCodes[c] : null, _main);
        ShowDeck();                                                     // 0x0215A778 via the list focus handler 0x0215A5DC

        _show.Bind(1);                                                  // FUN_02150094: SetState(+0x60, 0x10)
        _show.Restart();
        game.Fade.Start(FadeKind.FromBlack, 1);                         // FUN_02073EBC(2, 1)
        if (_mode < 0xD) game.PlayMusic(_mode switch { < 7 => 0x2F, 7 => 4, _ => 5 }, 0);   // 0x02158A00, jump table 0x02158A18: 8 to 12 share 5
        AlWidgetState.InputLockAll = true;                              // 0x021B65BC
    }

    private static void ApplyNcl(DsigImage image, byte[] ncl)
    {
        // FUN_0201710C, read as CommuMenuTopPage.ApplyNcl does: "NCCL" + 0x10 header, colours from +0x20
        if (ncl.Length < 0x20 || ncl[0x10] != (byte)'P') return;
        int n = Math.Min(image.Palette555.Length, (ncl.Length - 0x20) / 2);
        for (int i = 0; i < n; i++) image.Palette555[i] = BitConverter.ToUInt16(ncl, 0x20 + 2 * i);
        image.Refresh();
    }

    private static void Hide(SpriteWidget w)
    {
        w.Visible = false;                                              // 0x0215A9CC: "Disp" 0, vfunc 0x148(8)
        w.State.SetState(w, 8);
    }

    /// <summary>InitDeckData's tail: the tab widgets placed from the visible tabs' widths (0x02169D74 + 4i).</summary>
    private void PlaceTabs(JusTables tables)
    {
        var widths = tables.ReadRange(0x02169D74, 12);
        int shown = 0, sum = 0;
        for (int i = 0; i < 3; i++)
            if (_tabShown[i]) { shown++; sum += BinaryPrimitives.ReadInt32LittleEndian(widths.AsSpan(4 * i)); }
        sum /= 2;
        _tabs[0].X = (0x94 - sum) << 12;
        _tabs[2].X = (sum + 0x52) << 12;
        _rowEnds[0]!.X = (0x70 - sum) << 12;
        _rowEnds[1]!.X = (sum + 0x80) << 12;
        if (shown < 2) _rowEnds[0]!.Visible = _rowEnds[1]!.Visible = false;
    }

    private static void AddDeck(int kind, int index, byte[] record, List<DeckEntry> dest)
    {
        if (record.Length < 0x5C) throw new InvalidDataException($"deck {kind}/{index} truncated");
        string title = ShiftJis.Decode(record.AsSpan(0x40, 0x1A));
        dest.Add(new DeckEntry(kind, index, title, record));
    }

    public bool Finished { get; private set; }
    public int Mode => _mode;
    /// <summary>Modes 0, 2 and 3: a group chooses.</summary>
    private bool Group => _mode is 0 or 2 or 3;
    public CommWrapNewComer? NewComer => _newComer;
    public int Tab => _tab;
    public int Cursor => _cursor;
    public int ScrollRow => _scroll;
    public ScrollBar ListBar => _scrollBar;
    public int UserDeckCount => _pages[0].Count;
    public int VisibleEntryCount=>ListCount;
    public IReadOnlyList<DeckEntry> CurrentEntries => _pages[_tab];
    public IReadOnlyList<DeckEntry> BuiltinEntries => _pages[1];
    public int OtherDeckCount => _pages[2].Count;
    public bool StartEnabled => (_startButton.State.Flags & 8) == 0;
    public bool InvalidPlateShown => _plate.Visible;
    public int ListX0 => _group60.X >> 12;
    public int? Message => _window.Open ? _window.MessageId : null;
    public DeckSelectDeckDisp Display => _disp;
    public SelectStandby? Board => _board;
    public SelectStandbyBar? Bar => _bar;
    /// <summary>The list and the buttons take no input (+0xA8 of the group +0x60).</summary>
    public bool Locked => _locked;
    /// <summary>The BG2 (deck_sel01) map, for the tab-row tiles and row palettes.</summary>
    public AltmMap RowMap => _sel01.Map;

    public void Update()
    {
        if (Finished) return;
        var input = _game.Platform.Input;
        uint repeat = _repeat.Update((uint)input.Held);                 // FUN_02028F98
        if (_disconnect is not null)
        {
            _window.Update();
            _disconnect.Update();
            _newComer!.Update();
            _bar!.Update();
            _board!.Update();
            if (_timeUpTask is { } t && !t.MoveNext()) _timeUpTask = null;
            if (_atBarrier) PassBarrier();
        }
        _scrollTouch = _scrollBar.Touch(input, _phase != Phase.Browse || AlWidgetState.InputLockAll || _locked || ManagementOpen);
        switch (_phase)
        {
            case Phase.FadeIn:
                if (_game.Fade.Step())                                  // task 0x02159F2C
                {
                    AlWidgetState.InputLockAll = false;                 // 0x021B65CC
                    _phase = _openingMessage != -1 ? Phase.Opening : Phase.Browse;
                }
                break;
            case Phase.Opening:                                         // 0x02159F6C, then 0x02159FA0
                Ask(-1, _openingMessage);
                break;
            case Phase.Browse:
                HandleInput(input, (uint)input.Trigger | repeat);
                break;
            case Phase.Message:
                if (_disconnect is null) _window.Update();
                if (_window.Closed)
                {
                    _phase=Phase.Browse;
                    _window.DimBackground = true;                       // func_0x021BAD80(+0x2D8, 1)
                    if(_pendingManage>=0)CompleteManagement();
                }              // 0x0215A664's wait loop
                break;
            case Phase.Menu:
                StepDim();
                break;
            case Phase.Password:
                _passwordPage!.Update(input, (uint)input.Trigger | repeat);
                if (!_passwordPage.Active) _phase = Phase.Browse;
                break;
            case Phase.FadeOut:
                if (_game.Fade.Step())
                {
                    _bar?.End();                                        // 0x02159FD0
                    _disconnect?.End();
                    _game.Platform.Sound.ReleaseSceneSoundData();       // FUN_020735E4; the music goes on
                    _game.Globals.Director.ExitCode = _exitCode;
                    AlWidgetState.InputLockAll = false;
                    Finished = true;
                    return;
                }
                break;
        }
        if (_show.Time >= 8 && !_bButton.Visible)
        {
            _bButton.Visible = true;                                    // "Disp" keys at frame 8 (0x02158AA0)
            _startButton.Visible = _mode is 1 or 4 or 5;
        }
        _scrollBar.Place(_scroll, ListCount, VisibleRows);              // vfunc 0x178 = 0x021AEAE8
        _skinGlow.Update();
        foreach (var a in _glyphActors.Values) a.Update();
        _disp.Update();
        _sub.Update();
        _main.Update();
        Draw();
    }

    private void HandleInput(InputState input, uint trgOrRepeat)
    {
        if (AlWidgetState.InputLockAll || _locked) return;
        uint trg = (uint)input.Trigger;
        if(ManagementOpen){ManageInput(input,trgOrRepeat);return;}
        // the buttons' shortcut keys (ALWidgetBaseImp's step 0x021B54C4: only a new press, since +0xA5 is 0; seen in melonDS)
        if ((trg & (uint)PadButtons.B) != 0 && Pressable(_bButton)) { Press(_bButton); return; }
        if ((trg & (uint)PadButtons.Start) != 0 && Pressable(_startButton)) { Press(_startButton); return; }
        if ((trg & (uint)PadButtons.Y) != 0 && _y2Button.Visible && Pressable(_y2Button)) { Press(_y2Button); return; }
        if (Group)
        {
            if ((trg & (uint)PadButtons.Y) != 0 && Pressable(_y1Button)) { Press(_y1Button); return; }
            if (_okButton is { } ok && Pressable(ok) && ((trg & (uint)PadButtons.Start) != 0
                || input.TouchEdge() && ok.Contains(input.TouchX, input.TouchY))) { Press(ok); return; }
        }
        for (int i = 0; i < 3; i++)
            if (_tabKey[i] != 0 && (trg & (uint)_tabKey[i]) == (uint)_tabKey[i] && Pressable(_tabs[i]))
            {
                Press(_tabs[i]);
                _tabs[i].State.ForceEnd(_tabs[i]);                      // FUN_021B7170 in the handler
                return;
            }
        // the list (0x021AE8DC)
        int n = ListCount;
        if (_scrollTouch.Hit) { Scrolled(_scrollTouch.Command, _scrollTouch.Value); return; }
        if(input.TouchEdge())
        {
            int x=input.TouchX,y=input.TouchY;
            foreach(var w in new Widget[]{_bButton,_startButton,_y1Button,_y2Button})   // +0xAA = 1: pressed at once
                if(w.WorldVisible&&w.Contains(x,y)){if(Pressable(w))Press(w);return;}
            for(int i=0;i<3;i++)
                if(_tabShown[i]&&_tabs[i].WorldVisible&&_tabs[i].Contains(x,y))
                {
                    if(!Pressable(_tabs[i]))return;
                    Press(_tabs[i]);
                    _tabs[i].State.ForceEnd(_tabs[i]);
                    return;
                }
            if(y>=ListY&&y<ListY+VisibleRows*RowHeight&&x>=ListX&&x<ListX+224)
            {
                int row=_scroll+(y-ListY)/RowHeight;
                if(row<n)
                {
                    if(NativeTouch.Dispatch(input,true,row==_cursor)==TouchDispatch.Activate)Select();
                    else Move(row);
                }
                return;
            }
        }
        if ((trg & (uint)PadButtons.A) != 0) { Select(); return; }      // row press → 0x0215C7F4
        if (n == 0) return;
        if ((trgOrRepeat & (uint)PadButtons.Down) != 0) Move(_cursor < n - 1 ? _cursor + 1 : 0);
        if ((trgOrRepeat & (uint)PadButtons.Up) != 0) Move(_cursor < 1 ? n - 1 : _cursor - 1);
        if ((trgOrRepeat & (uint)PadButtons.Right) != 0 && Page(1)) KeySound();
        if ((trgOrRepeat & (uint)PadButtons.Left) != 0 && Page(-1)) KeySound();
    }

    /// <summary>The list's message handler vfunc_31 0x021AC85C; every message sounds (FUN_021B7714 with 0x10000).</summary>
    private void Scrolled(ScrollCommand command, int value)
    {
        if (command == ScrollCommand.Row) { KeySound(); SetScroll(ScrollBar.Target(_scroll + value, ListCount, VisibleRows, wrap: true)); }
        else if (command == ScrollCommand.Page) { KeySound(); Page(value); }
        else if (command == ScrollCommand.To && value != _scroll)
        {
            KeySound();
            SetScroll(ScrollBar.Target(value, ListCount, VisibleRows, wrap: false));
        }
    }

    /// <summary>vfunc 0x1A0 = 0x021AEBD4: the cursor stays one row (+0x13C) inside the view.</summary>
    private void SetScroll(int row)
    {
        if (row == _scroll) return;
        _scroll = row;
        if (_cursor < row + 1) SetCursor(row + 1);
        else if (row - 1 + VisibleRows - 1 < _cursor) SetCursor(row - 1 + VisibleRows - 1);
    }

    private static bool Pressable(Widget w) => (w.State.Flags & (4 | 8)) == 0;
    private static void Press(Widget w) => w.State.SetState(w, 4);

    /// <summary>FUN_021B7714 → 0x02158A64: SE 0x78/3.</summary>
    private void KeySound() => _game.Platform.Sound.PlayEffect(0x78, 3);

    private void Move(int index)
    {
        KeySound();
        SetCursor(index);
    }

    /// <summary>vfunc 0x198 (FUN_021ACD04 with margin 1), then the focus handler 0x0215A5DC.</summary>
    private void SetCursor(int index)
    {
        _cursor = index;
        int n = ListCount;
        while (_cursor + 1 >= _scroll + VisibleRows && _scroll + VisibleRows < n) _scroll++;
        while (_cursor - 1 < _scroll && _scroll > 0) _scroll--;
        if (SwapPending) RowPalettesSwap();                             // 0x0215BB2C → 0x0215BB60
        else if (_tab == 0 && _mode != 7) RowPalettes();                // 0x0215A5DC → 0x02159AEC
        MarkReceivedRows();                                             // 0x0215AB48
        ShowDeck();                                                     // 0x0215A778
    }

    /// <summary>0x0215AB48 reads the shown rows of tab 2 through FUN_02072050, which marks them as changed.</summary>
    private void MarkReceivedRows()
    {
        if (_tab != 2) return;
        for (int row = _scroll; row < Math.Min(_scroll + VisibleRows, _pages[2].Count); row++) ReceivedDecks.Record(_game, _pages[2][row].Index);
    }

    /// <summary>vfunc 0x1A4 = FUN_021ADB60 (+0x140 wrap, +0x144 = 0), as KomaList ports it.</summary>
    private bool Page(int dir)
    {
        int count = ListCount, vis = VisibleRows;
        int i1, i2;
        if (dir < 1)
        {
            i1 = _cursor - vis; i2 = _scroll - vis;
            if (i1 < 0) { if (_cursor == 0) { i1 = count - 1; i2 = count - vis; } else { i1 = 0; i2 = 0; } }
        }
        else
        {
            i1 = _cursor + vis; i2 = _scroll + vis;
            if (count < i1) { if (count - 1 == _cursor) { i1 = 0; i2 = 0; } else { i2 = count - vis; i1 = count - 1; } }
        }
        i1 = Math.Min(i1, count - 1) < 0 ? 0 : count - 1 <= i1 ? count - 1 : i1;
        i2 = Math.Min(i2, count - vis) < 0 ? 0 : count - vis <= i2 ? count - vis : i2;
        if (i1 == _cursor) return false;
        _scroll = i2;
        SetCursor(i1);
        return true;
    }

    /// <summary>0x0215A3B4 / 0x0215A418 / 0x0215A47C.</summary>
    private void ChangeTab(int target)
    {
        if(target==_tab||!_tabShown[target])return;                                     // refocus only
        _tab = target;
        if(_tab==0)_personalView=false;
        RowPalettesAll();
        TabState();
        if (_pages[_tab].Count != 0) { _scroll = 0; SetCursor(0); }
        else { _cursor = 0; _scroll = 0; ShowDeck(); }
        RowPalettesPast();
        _game.Platform.Sound.PlayEffect(0x78, 3);
    }

    /// <summary>0x021594EC: it also empties the list and fills it again.</summary>
    private void TabState()
    {
        for (int i = 0; i < 3; i++)
        {
            if (i == _tab)
            {
                _tabPlates[i].SetMotion(0x880009 + 2 * i);
                _tabKey[i] = 0;                                         // FUN_021B77DC
                int cur = i;
                _tabHandler[i] = () => ChangeTab(cur);                  // the current tab: refocus only
                continue;
            }
            _tabPlates[i].SetMotion(0x880008 + 2 * i);
            int d = _tab - i;
            _tabKey[i] = d is -1 or 2 ? 0x200 : 0x100;
            int k = i;
            _tabHandler[i] = () => ChangeTab(k);
            if (!_tabShown[i])
            {
                int r = (i + 1) % 3, alt = i == 0 ? 2 : i - 1;
                int via = r == _tab ? alt : r;
                _tabHandler[i] = _tabShown[via] ? () => ChangeTab(via) : null;   // 0x0215A4E0 refocuses only
            }
        }
        // Start / second Y button
        if (_tab == 0)
        {
            if (_pages[0].Count == 0 || _mode is not (5 or 4 or 1)) _startButton.State.SetState(_startButton, 8);
            else _startButton.State.ClearState(_startButton, 8);
            _y2Button.State.SetState(_y2Button, 8);
        }
        else
        {
            _startButton.State.SetState(_startButton, 8);
            _y2Button.State.ClearState(_y2Button, 8);
        }
        _listHeader.SetMotion(_tab == 2 ? 0x880018 : 0x880017);
        int baseTile = _tab == 2 ? 0x76 : 0x16;
        var map = _sel01.Map;
        void SetTile(int x, int y, int tile)
        {
            if (x < map.Width && y < map.Height) map.Entries[y * map.Width + x] = (ushort)(map.Entries[y * map.Width + x] & 0xFC00 | tile & 0x3FF);
        }
        for (int x = 0x15; x < 0x1D; x++) SetTile(x, 0, baseTile + x + 0xB);
        for (int y = 2; y < 0x20; y += 3)
            for (int x = 0x15; x < 0x1D; x++)
            {
                SetTile(x, y, baseTile + x - 0x15);
                SetTile(x, y + 1, baseTile + 0x20 + x - 0x15);
            }
    }

    private void SetPalette(int x, int y, int pal)
    {
        var map = _sel01.Map;
        if (x < map.Width && y < map.Height) map.Entries[y * map.Width + x] = (ushort)(map.Entries[y * map.Width + x] & 0x0FFF | pal << 12);
    }

    /// <summary>0x02159AC4.</summary>
    private void RowPalettesAll()
    {
        for (int y = 0; y < 0x20; y++) for (int x = 0; x < 0x20; x++) SetPalette(x, y, 0xB);
    }

    /// <summary>0x02159AEC: rows from the list's scroll row (vfunc 0x19C).</summary>
    private void RowPalettes()
    {
        int n = _pages[_tab].Count, row = _scroll;
        for (int y = 5; y < 0x20; y += 3, row++)
        {
            bool ok = false;
            if (row < n)
            {
                _rowDeck.Load(_pages[_tab][row].Record);                // FUN_020769CC
                ok = _rowDeck.Validity() == 0;                          // FUN_0207879C
            }
            for (int x = 0; x < 0x20; x++) for (int k = 0; k < 3; k++) SetPalette(x, y + k, ok ? 0xB : 10);
        }
    }

    /// <summary>0x0215BB60, while a deck to swap with is chosen: palette 0xB for the other decks' rows, 10 for the rest.</summary>
    private void RowPalettesSwap()
    {
        for (int y = 5, row = _scroll; y < 0x20; y += 3, row++)
            for (int x = 0; x < 0x20; x++) for (int k = 0; k < 3; k++) SetPalette(x, y + k, row < _pages[_tab].Count && row != _swapSource ? 0xB : 10);
    }

    /// <summary>0x02159BF4: rows past the list (count − scroll) get palette 10.</summary>
    private void RowPalettesPast()
    {
        for (int y = (ListCount - _scroll) * 3 + 5; y < 0x20; y += 3)
            for (int x = 0; x < 0x20; x++) for (int k = 0; k < 3; k++) SetPalette(x, y + k, 10);
    }

    /// <summary>0x0215A778 (personal view +0x300 off).</summary>
    private void ShowDeck()
    {
        int n = ListCount;
        var tables = _game.Tables!;
        if (n == 0 || _pages[_tab].Count <= _cursor)
        {
            _disp.Show(null, _abilities, tables, _game.Platform.Log);   // FUN_02076C18 + FUN_0207974C + FUN_0207907C
            SetPanelRecord(null);                                       // FUN_0215EFFC(+0x2F4, 0)
            _plate.Visible = false;
            return;
        }
        if(_personalView)
        {
            _disp.Show(null,_abilities,tables,_game.Platform.Log);_plate.Visible=false; // FUN_0207974C + FUN_02079C30(0xE0)
            if(_tab==1)SetPanelRecord(PersonalRecord(_pages[_tab][_cursor]));          // +0x2B0 + row·0x40
            else if(_tab==2)
            {
                // FUN_02072050(row): marks save +0x1CFC + row·0x4C (0x4C bytes) dirty through FUN_02073114
                int index=_pages[_tab][_cursor].Index;
                _game.Globals.Save.Dirty.Add((0x1CFC+index*0x4C,0x4C));
                SetPanelRecord(PersonalRecord(_pages[_tab][_cursor]));
            }
            return;
        }
        var record = _pages[_tab][_cursor].Record;
        _shownDeck.Load(record);                                        // FUN_020769CC
        if (_tab == 0)
            _game.LocalPlay.SealBook.Restore(_pages[_tab][_cursor].Index, record, _shownDeck.Seals, _shownDeck.Placed);
        _disp.Show(_shownDeck, _abilities, tables, _game.Platform.Log); // FUN_0207974C + FUN_0215F3F0
        bool usable = (_shownDeck.Validity() & 0x1F) == 0 && _shownDeck.CheckRecord(StoredRecord(_shownDeck, record));
        _plate.Visible = !usable;
    }

    /// <summary>FUN_02076BBC: the page stored back as a record (ComicDeck.Store), for FUN_02078814.</summary>
    private static byte[] StoredRecord(ComicDeck deck, byte[] _)
    {
        var buffer = new byte[0x5C];
        deck.Store(buffer);
        return buffer;
    }

    /// <summary>0x0215C7F4 (A on the list) with the check 0x0215A664.</summary>
    private void Select()
    {
        switch (_mode)
        {
            case 7 when SwapPending:                                    // 0x0215C248
                if (NewRow || _cursor == _swapSource) { Effect(2); return; }
                Effect(0);
                Ask(3, 0x55);
                return;
            case 7:                                                     // 0x0215B8BC
                if (ListCount > 0) OpenActions();
                return;
            case 8 or 9 when _tab == 0:                                 // 0x0215CF70
                if (ListCount == 0) return;
                if (_pages[2].Count == ReceivedDecks.Limit)
                {
                    Ask(10, 0x74);
                    Effect(2);
                }
                else ChooseDeck();
                return;
            case 8 or 9 or 10 when _tab == 2:                           // 0x0215CF70, 0x0215DD9C
                if (NewRow)
                {
                    Effect(0);
                    Ask(8, 0x77);
                }
                else if (ListCount > 0) OpenActions();                  // 0x0215CEB4
                return;
            case 11:
                AskFriend();
                return;
            case 12:                                                    // 0x0215D338
                if (ListCount == 0) return;
                Effect(0);
                Ask(7, 0x58);
                return;
        }
        if (Group && _slot != 0) return;                           // 0x0215C930: only the OK button decides
        ChooseDeck();
    }

    /// <summary>The check 0x0215A664 of the deck under the cursor, then the choice.</summary>
    private void ChooseDeck()
    {
        if (_pages[_tab].Count == 0) return;                            // index −1: nothing
        var deck = _pages[_tab][_cursor];
        _shownDeck.Load(deck.Record);
        int v = _shownDeck.Validity();
        if ((v & 0x1F) != 0)
        {
            _game.Platform.Sound.PlayEffect(0x78, 2);
            _window.Show((v & 0x10) == 0 ? 0xD : (v & 0xF) == 0 ? 0xE : 0xF);   // func_0x021BAC28
            _phase = Phase.Message;
            return;
        }
        if (!_shownDeck.CheckRecord(StoredRecord(_shownDeck, deck.Record)))
        {
            _game.Platform.Sound.PlayEffect(0x78, 2);
            return;
        }
        if(_mode==10)
        {
            Effect(0);
            Ask(9, 0x78);
            return;
        }
        if (Group) { DeckChosen(); return; }
        StoreChoice();
        _game.Platform.Sound.PlayEffect(0x78, 0);
        Leave(0);
    }

    private void Effect(int n) => _game.Platform.Sound.PlayEffect(0x78, n);

    /// <summary>FUN_021BAC28, then the handler's wait loop; <see cref="CompleteManagement"/> goes on with
    /// <paramref name="action"/> (-1: nothing).</summary>
    private void Ask(int action, int message)
    {
        _pendingManage = action;
        _window.Show(message);
        _phase = Phase.Message;
    }

    /// <summary>0x0215B8BC (mode 7) / 0x0215CEB4 (received decks): the pop-up beside the row, the first action focused, then the
    /// darkening 0x0215AAA0, which waits for its end; mode 7 sounds after it, the received decks before.</summary>
    private void OpenActions()
    {
        int panel = _mode != 7 ? 0x881008 : NewRow ? 0x881001 : _pages[0].Count >= DeckSaveData.MaxDecks ? 0x881003
            : _pages[0].Count < 2 ? 0x881004 : 0x881002;                // 0x0215B598
        _menu.Open(_cursor - _scroll, Actions, panel);
        if (_mode != 7) Effect(0);                                      // 0x0215CF70
        _dimmed = _menuWindow = true;
        Dim(0x12, _mode == 7 ? () => Effect(0) : null);
    }

    /// <summary>0x0215AAA0 (kind 0x12) and 0x0215AAF4 (kind 0x11): layers 0x3E of the sub engine at half brightness, the input locked
    /// until the fade is over.</summary>
    private void Dim(int kind, Action? then)
    {
        _game.Fade2.Start(kind, 0, 0x3E);
        AlWidgetState.InputLockAll = true;                              // func_0x021B65BC
        _afterDim = then;
        _phase = Phase.Menu;
        StepDim();
    }

    private void StepDim()
    {
        if (!_game.Fade2.Step()) return;
        if (_game.Fade2.Sub.Value == 0) _dimmed = _menuWindow = false;  // FUN_021500B0(…, 0, 0)
        AlWidgetState.InputLockAll = false;
        _phase = Phase.Browse;
        var then = _afterDim;
        _afterDim = null;
        then?.Invoke();
    }

    /// <summary>0x0215A56C: the pop-up away, the list focused again, the darkening taken back.</summary>
    private void CloseActions(Action? then = null)
    {
        _menu.Hide();
        Dim(0x11, then);
    }

    /// <summary>An action's question: window 0 off, so the pop-up is darkened too, and no darkening by the window itself
    /// (func_0x021BAD80(+0x2D8, 0)).</summary>
    private void AskInMenu(int action, int message)
    {
        _menuWindow = false;
        _window.DimBackground = false;
        Ask(action, message);
    }

    /// <summary>0x0215D4F0: ask to put the owner of the deck on the friend list, when their record has friend data
    /// (0x021A2254) and they are not on it yet (0x021A2270).</summary>
    private void AskFriend()
    {
        if (ListCount == 0) return;
        ReceivedDecks.Record(_game, _cursor);                           // FUN_02072050 marks it as changed
        var record = FriendRecord();
        if (!WiFiGame.HasFriendData(record) || WiFiGame.IsOnList(_game, record)) { Effect(2); return; }
        Effect(0);
        Ask(11, 0x38);
    }

    private Memory<byte> FriendRecord() => ReceivedDecks.Record(_game, _cursor).ToArray();

    private void StoreChoice()
    {
        var deck = _pages[_tab][_cursor];
        _game.Globals.Battle.Raw[0x20 + _slot] = (byte)(_tab switch { 0 => 0, 1 => deck.Kind, _ => 2 });   // FUN_0215728C
        _game.Globals.Battle.Raw[0x24 + _slot] = (byte)deck.Index;              // FUN_02157268
    }

    // ---- modes 0, 2 and 3: a group ----

    /// <summary>0x0215CCC4.</summary>
    private void Unlock()
    {
        if (!_timedOut) _locked = false;
    }

    /// <summary>0x0215CB54, the bar's callback +0x38: the time limit of a Wi-Fi group.</summary>
    private void TimeUp()
    {
        _locked = true;
        _disconnect!.CloseQuestion();
        if (_window.Open) _window.RequestClose();
        _timedOut = true;
        _timeUpTask = ChooseForTheSlot().GetEnumerator();
    }

    /// <summary>0x0215CBA4.</summary>
    private IEnumerable<int> ChooseForTheSlot()
    {
        while (_window.Open) yield return 0;
        yield return 0;
        if (_disconnect!.Triggered) yield break;
        if (_pages[_tab].Count == 0) yield break;                       // (a group is not entered without a deck)
        if (!CanFight())
            for (int i = 0; i < _pages[_tab].Count; i++)
            {
                SetCursor(i);
                if (CanFight()) break;
            }
        DeckChosen();

        bool CanFight()
        {
            var deck = _pages[_tab][_cursor];
            _shownDeck.Load(deck.Record);
            return _shownDeck.Validity() == 0 && _shownDeck.CheckRecord(StoredRecord(_shownDeck, deck.Record));
        }
    }

    /// <summary>0x0215A30C: the board slides in, or out to the right.</summary>
    private void ToggleBoard()
    {
        _game.Platform.Sound.PlayEffect(0x78, 0);
        if (_boardShown) _board?.SlideOut(); else _board?.SlideIn();
        _boardShown = !_boardShown;
        AlWidgetState.InputLockAll = false;                             // func_0x021B65CC
    }

    /// <summary>0x0215C8A0, the OK button of the slots 1–3.</summary>
    private void OkPressed()
    {
        _okButton!.State.ForceEnd(_okButton);                           // func_0x021B7170
        AlWidgetState.InputLockAll = false;
        ChooseDeck();
    }

    /// <summary>0x0215C944: the choice is stored; slot 0 goes on to the stage select, the others are ready and wait for
    /// <see cref="GroupProceeds"/>.</summary>
    private void DeckChosen()
    {
        var comm = _game.Comm.Wrappers;
        StoreChoice();
        _bar!.StopCountdown();
        _game.Platform.Sound.PlayEffect(0x78, 0);
        if (_slot == 0)
        {
            comm.ClearMatchingFlag();                                   // FUN_02087628
            if (_disconnect!.TryFinish()) Leave(0);
            return;
        }
        _okButton!.State.SetIdleMotion(0x880062);
        _okButton.State.SetStateMotion(3, 0x880062);
        _okButton.State.SetPressedMotion(0x880062);
        _okButton.SetMotion(0x880062);
        _locked = true;                                                 // func_0x021B65D8(+0x60)
        _newComer!.Quiet = true;
        comm.SendReady(comm.LocalSlot);
        _board!.SlideIn();
        _window.Show(0x4B);
    }

    /// <summary>0x0215C7B4, the bar's callback +0x3C: the host starts the battle. On Wi-Fi the barrier FUN_02087390 runs
    /// frames until everybody has reached it; <see cref="Update"/> does that here.</summary>
    private void GroupProceeds()
    {
        _game.Comm.Wrappers.StopVoice();
        _game.Comm.Wrappers.BeginBarrier();
        _atBarrier = true;
        PassBarrier();
    }

    private bool _atBarrier;

    private void PassBarrier()
    {
        if (!_game.Comm.Wrappers.StepBarrier()) return;
        _atBarrier = false;
        _game.Comm.ClearReady();
        _game.Comm.ClearProceed();
        Leave(_exitCode < 0 ? 0 : _exitCode);                           // +0x311, 0 since 0x0215C944
    }

    /// <summary>0x0215C7D0, the bar's callback +0x4C.</summary>
    private void GroupBroken()
    {
        _bar!.StopCountdown();
        _game.Comm.Wrappers.StopVoice();
        Leave(6);
    }

    /// <summary>0x0215CB38, the end callback of <see cref="CommWrapDisconnect"/>.</summary>
    private void GroupEnded()
    {
        _game.Comm.Wrappers.StopVoice();
        Leave(1);
    }

    // 0215B31C / 0215B8BC: list A opens original contextual actions. The new row is not a save record.
    private void ManageInput(InputState input,uint keys)
    {
        if ((input.Trigger & PadButtons.B) != 0)                        // 0x0215A4FC, the shortcut key of +0x8C
        {
            Effect(1);
            CloseActions();
            return;
        }
        bool press = (input.Trigger & PadButtons.A) != 0;
        if (input.TouchEdge())                                          // FUN_021B6FE4: +0xAA = 0, the focus first
        {
            int item = _menu.ItemAt(input.TouchX, input.TouchY);
            if (item < 0) return;
            press = item == _menu.Focus;
            if (!press) { _menu.SetFocus(item); KeySound(); return; }
        }
        else
        {
            int step = (keys & (uint)PadButtons.Down) != 0 ? 1 : (keys & (uint)PadButtons.Up) != 0 ? -1 : 0;
            if (step != 0) { _menu.Move(step); KeySound(); }
        }
        if (!press) return;
        switch (_menu.Action)
        {
            case 5: Effect(0); CloseActions(); break;                   // 0x0215A534
            case 4 when _mode != 7: Effect(0); AskInMenu(7, 0x57); break;   // 0x0215D13C
            case 4: Effect(0); AskInMenu(4, 0x57); break;               // 0x0215BF60
            case 2: Effect(0); AskInMenu(2, 0x56); break;               // 0x0215BDCC
            case 3:                                                     // 0x0215C16C: the darkening back with the pop-up still there
                Dim(0x11, () =>
                {
                    _menu.Hide();
                    _swapSource = _cursor;                              // +0x312, +0x314 = 1 (0x02159790)
                    RowPalettesAll();
                    RowPalettesSwap();
                    Effect(0);
                });
                break;
            case 0: Effect(0); LeaveWithDeck(4); break;                            // edit 0x0215BCCC
            case 1: Effect(0); LeaveWithDeck(3); break;                            // rename 0x0215BD4C
            case 6: Effect(0); LeaveWithDeck(2); break;                            // create 0x0215BC4C
        }
    }

    private void LeaveWithDeck(int exit)
    {
        _game.Globals.Battle.Raw[0x20] = 0;
        _game.Globals.Battle.Raw[0x24] = (byte)_cursor;
        Leave(exit);
    }

    /// <summary>What a handler does once its message has closed. After "no" the action list is still there.</summary>
    private void CompleteManagement()
    {
        int action=_pendingManage;_pendingManage=-1;
        if(action==9){OpenPassword();return;}
        if (action == 10)                                               // 0x0215CF70: on to the full list
        {
            _tab = 2;
            _cursor = 0;
            RefreshList();
            return;
        }
        if (_window.Answer != 0)                                        // FUN_021BACFC: button 0 is "yes"
        {
            _menuWindow = _menu.Shown;                                  // FUN_021500B0(…, 0, 1)
            return;
        }
        if(action==8){Leave(0);return;}
        if (action == 11)                                               // 0x021A2310
        {
            var record = FriendRecord();
            var result = WiFiGame.AddFriend(_game, new(record.Slice(0x40, WfcFriendData.Size)), record.Span);
            if (result == WiFiFriendResult.ListFull) { Ask(-1, 0x39); Effect(2); }
            else if (result == WiFiFriendResult.Added) Ask(-1, 0x3A);
            return;
        }
        if(action==7)
        {
            ReceivedDecks.Remove(_game, _cursor);                       // FUN_020720E4
            if (_mode == 12) { Leave(0); return; }                      // 0x0215D338
            _pages[2].Clear();
            for (int i = 0; i < ReceivedDecks.Count(_game); i++) AddDeck(2, i, ReceivedDecks.Deck(_game, i).ToArray(), _pages[2]);
            RefreshList();
            CloseActions();
            return;
        }
        bool close=false;
        var save=_game.Globals.Save;var image=save.Image.Data;
        if(action==2&&_cursor<_pages[0].Count)
        {
            byte[] record=_pages[0][_cursor].Record;
            int index=DeckSaveData.AppendDeck(image,record.AsSpan(0x40,0x1A),save.Dirty);
            if(index>=0)
            {
                record.CopyTo(image,DeckSaveData.DeckOffset(index));
                _game.LocalPlay.SealBook.Copy(_cursor, index);
                save.AutoSaveRequested=true;_game.Globals.Battle.Raw[0x20]=0;_game.Globals.Battle.Raw[0x24]=(byte)index;Leave(3);
            }
            return;
        }
        if(action==4&&_cursor<_pages[0].Count)
        {
            int count=image[DeckSaveData.CountOffset];
            for(int i=_cursor;i<count-1;i++)DeckSaveData.Deck(image,i+1).CopyTo(DeckSaveData.Deck(image,i));
            image[DeckSaveData.CountOffset]=(byte)(count-1);
            _game.LocalPlay.SealBook.Delete(_cursor, count);
            var last=DeckSaveData.Deck(image,count-1);ComicDeck.ClearRecord(last);
            byte[] defaultName=ShiftJis.Encode(_game.Tables!.DefaultDeckName);
            defaultName.AsSpan(0,Math.Min(0x1A,defaultName.Length)).CopyTo(last[0x40..]);
            save.Dirty.Add((DeckSaveData.CountOffset,1));
            close=true;
        }
        else if(action==3&&_swapSource>=0&&_cursor<_pages[0].Count)
        {
            byte[] record=DeckSaveData.Deck(image,_swapSource).ToArray();
            DeckSaveData.Deck(image,_cursor).CopyTo(DeckSaveData.Deck(image,_swapSource));
            _game.LocalPlay.SealBook.Swap(_swapSource, _cursor);
            record.CopyTo(DeckSaveData.Deck(image,_cursor));_swapSource=-1;
        }
        else return;
        save.Dirty.Add((DeckSaveData.DecksOffset,DeckSaveData.DirtySize));save.AutoSaveRequested=true;
        _pages[0].Clear();
        for(int i=0;i<image[DeckSaveData.CountOffset];i++)AddDeck(0,i,DeckSaveData.Deck(image,i).ToArray(),_pages[0]);
        _cursor=Math.Clamp(_cursor,0,Math.Max(0,ListCount-1));_scroll=Math.Clamp(_scroll,0,Math.Max(0,ListCount-VisibleRows));
        RowPalettesAll();RowPalettesPast();ShowDeck();
        if(close)CloseActions();                                        // 0x0215BF60
    }
    /// <summary>0x021594EC with 0x02159790: the rows of the tab again, the cursor on its row or on the last one.</summary>
    private void RefreshList()
    {
        _scroll = 0;
        RowPalettesAll();
        TabState();
        SetCursor(Math.Clamp(_cursor, 0, Math.Max(0, ListCount - 1)));
        RowPalettesPast();
    }

    /// <summary>0x0215A354 (Thumb, read with DecompileThumbAt): SE 0x78/0, node +0x154 shown/hidden, +0x300 toggled,
    /// DeckSelectPersonal FUN_0215F008(+0x2F4, +0x300), list refocused, FUN_0215A778 (the panel's record: tab 1 the
    /// built-in +0x2B0 + row·0x40, tab 2 FUN_02072050(row), none past the list), unlock. No tab or cursor check: the
    /// button is disabled on tab 0 (state 8), and an empty list opens the panel without a record.</summary>
    private void TogglePersonal()
    {
        _game.Platform.Sound.PlayEffect(0x78,0);
        _personalView=!_personalView;ShowDeck();
        AlWidgetState.InputLockAll=false;                              // func_0x021B65CC
    }
    public byte[]? SelectedPersonal=>_cursor<_pages[_tab].Count?PersonalRecord(_pages[_tab][_cursor]):null;
    private byte[] PersonalRecord(DeckEntry e)
    {
        var raw=_game.Globals.Save.Image.Data;
        if(e.Kind==0)return raw.AsSpan(0xAB8,0x4C).ToArray();
        if(e.Kind==2)return raw.AsSpan(0x1CFC+e.Index*0x4C,0x4C).ToArray();
        // FUN_02070B5C: 0x40 bytes cleared, then the first 0x40 bytes of deck/<folder>/p###.bin (+0x2B0 + row·0x40)
        var record=new byte[0x4C];
        var r=_deckResources.Read($"deck/{_game.Tables!.DeckFolders[e.Kind]}/p{e.Index:D3}.bin");
        r.AsSpan(0,Math.Min(r.Length,0x40)).CopyTo(record);return record;
    }
    private static byte[] Lookup(byte[] raw,int id,int stride)
    {
        if(id>=BinaryPrimitives.ReadInt32LittleEndian(raw))return [];
        int p=4+id*stride;return VsSceneArt.CString(raw,p+BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(p)));
    }
    /// <summary>DeckSelect_PersonalCreate 0x0215E900: kind 1 writes 1 colour at 0xB1 from 0x02169DFC and 10 at 0xC2 from
    /// 0x02169DFE, kind 2 the same from 0x02169E12 / 0x02169E14 (FUN_02029C68 into personal_bg2's palette); kind 0 none.</summary>
    private void ApplyPersonalColours(IPlatform p)=>ApplyPersonalColours(_personalBg,_personalLayout,_personalKind,p);
    /// <param name="layout">The bytes from 0x02169DE0 on (0x48).</param>
    internal static void ApplyPersonalColours(TileBackground personalBg,byte[] layout,int kind,IPlatform p)
    {
        if(kind==0)return;
        int src=kind==1?0x1C:0x32;                                     // 0x02169DFC / 0x02169E12 - 0x02169DE0
        var pal=personalBg.Image.Palette555;
        if(pal.Length<0xC2+10){p.Log($"DeckSelect: personal_bg2 has {pal.Length} colours, < 0xCC");return;}
        pal[0xB1]=BinaryPrimitives.ReadUInt16LittleEndian(layout.AsSpan(src));
        for(int i=0;i<10;i++)pal[0xC2+i]=BinaryPrimitives.ReadUInt16LittleEndian(layout.AsSpan(src+2+2*i));
        personalBg.Image.Refresh();
    }
    /// <summary>FUN_0215EFFC + task 0x0215EE38: with a record, the text fields are set to its name (+0, 0x14 bytes),
    /// the popular name FUN_02075788(pname, min(+0x34, count − 1)) (≤ 24 bytes), the location FUN_02075678(location,
    /// +0x35) (≤ 32 bytes) and the comment +0x14 (≤ 32 bytes, FUN_02074178 limits).</summary>
    private void SetPanelRecord(byte[]? record)
    {
        _panelRecord=record;
        if(record is null)return;
        _panelTexts[0]=record[..0x14];
        int names=BinaryPrimitives.ReadInt32LittleEndian(_personalNames);
        _panelTexts[1]=Limit(Lookup(_personalNames,Math.Min(record[0x34],names-1),4),12);
        _panelTexts[2]=Limit(Lookup(_locations,record[0x35],8),16);
        _panelTexts[3]=Limit(VsSceneArt.CString(record,0x14),16);
        static byte[] Limit(byte[] b,int n)=>b.Length>n*2?b[..(n*2)]:b;
    }
    private void DrawPersonal(IScreen screen)
    {
        _personalBg.Draw(screen);
        VsSceneArt.Draw(_personalArt,0x800000+_personalKind,0x80,0,screen);      // FUN_0215F178(.., 0x800000, kind, 0x80, 0)
        for(int f=0;f<4;f++)                                           // text fields 0x02169DEC: {font, x, y, palette}
        {
            int t=0xC+f*4;
            bool small=_personalLayout[t]!=0;                          // DSFont, coloured (0, 0, 0, 0x1000) by vfunc 0x100
            var text=new TextCanvas(small?_smallFont:_font,224,16){PaletteIndex=_personalLayout[t+3],Ink=small?0xFF000000:null};
            if(f==0)text.PrintWide(_panelTexts[f]);                    // the name: UTF-16, vfunc 0x6C
            else text.Print(_panelTexts[f]);
            text.Draw(screen,_personalLayout[t+1],_personalLayout[t+2]);
        }
        if(_panelRecord is not byte[] r)return;                        // FUN_0215F124(0)
        for(int k=0;k<2;k++)                                           // digit fields 0x02169DE0: {count, x, y, base, zeros}
        {
            int d=k*6,count=_personalLayout[d],x=_personalLayout[d+1],y=_personalLayout[d+2],baseId=_personalLayout[d+3];
            int step=baseId==3?7:6;
            int v=BinaryPrimitives.ReadUInt16LittleEndian(r.AsSpan(0x38+2*k));
            var digits=new int[count];
            for(int j=count-1;j>=0;j--){digits[j]=v%10;v/=10;}         // the top quotient is dropped
            bool shown=_personalLayout[d+4]!=0;
            for(int j=0;j<count;j++)
            {
                if(!shown&&digits[j]==0&&j!=count-1)continue;           // leading zeros hidden, the last digit always shown
                shown=true;
                VsSceneArt.Draw(_personalArt,0x800000+baseId+digits[j],x+step*j,y,screen);
            }
        }
    }
    private void OpenPassword()
    {
        var payload=new byte[128];_game.Globals.Save.Image.Data.AsSpan(0xAB8,64).CopyTo(payload);
        _pages[0][_cursor].Record.AsSpan(0,64).CopyTo(payload.AsSpan(64));
        _passwordPage!.Open(DeckPassword.Encode(payload));
        _phase=Phase.Password;
    }

    /// <summary>0x0215A274; in a group 0x0215CB00.</summary>
    private void Back()
    {
        if (_timedOut) return;
        _game.Platform.Sound.PlayEffect(0x78, 1);
        if (SwapPending)                                                // the button's handler is 0x0215C454 then
        {
            _bButton.State.ForceEnd(_bButton);                          // func_0x021B7170
            int source = _swapSource;
            _swapSource = -1;
            RowPalettesAll();                                           // 0x02159790(0)
            RowPalettesPast();
            SetCursor(source);
            AlWidgetState.InputLockAll = false;                         // func_0x021B65CC
            return;
        }
        if (_disconnect is not null) _disconnect.Ask();
        else Leave(1);
    }

    /// <summary>0x0215A298 (Start).</summary>
    private void StartButton()
    {
        if(_tab!=0||_mode is not (1 or 4 or 5)){AlWidgetState.InputLockAll=false;return;}
        int exit = 2;
        if (_cursor < _pages[_tab].Count)                               // FUN_0215716C
        {
            _game.Globals.Battle.Raw[0x20] = (byte)_tab;                // 0x020AFEB0 = +0x304
            _game.Globals.Battle.Raw[0x24] = (byte)_pages[_tab][_cursor].Index;   // FUN_02157268
            exit = 4;
        }
        _game.Platform.Sound.PlayEffect(0x78, 0);
        Leave(exit);
    }

    /// <summary>0x021B65CC, then 0x02159EF4: fade 3 at speed 1, 0x021B65BC.</summary>
    private void Leave(int exit)
    {
        _exitCode = exit;
        _game.Fade.Start(FadeKind.ToBlack, 1);
        AlWidgetState.InputLockAll = true;
        _phase = Phase.FadeOut;
    }

    private void Draw()
    {
        var top = _game.Platform.TopScreen;
        var bottom = _game.Platform.BottomScreen;
        // top (main engine): deck_base (BG2), the deck panels, then the OBJs
        if(_personalView)DrawPersonal(top);
        else{_base.Draw(top);_disp.Draw(top);_main.Draw(top);}
        _board?.Draw(top);
        _newComer?.Draw(top);
        // bottom (sub engine): info/bg (BG3), deck_sel01 (BG2, y = 8), deck_sel00 (BG1), the rows, then the OBJs
        _info.ScrollFor(_infoNode.X, _infoNode.Y);
        _info.Draw(bottom);
        if (_passwordPage is { Shown: true } page) page.Draw(bottom);
        else DrawList(bottom);
        if (_phase == Phase.Password) LayerFade.Shade(bottom, _game.Fade2.Sub.Value);
    }

    private void DrawList(IScreen bottom)
    {
        int gx = _group60.X / 0x1000;                                   // FUN_0203D658
        _sel01.ScrollX = -gx;
        _sel01.ScrollY = -8;
        _sel01.DrawWrappedAt(bottom, 0, 0, 0x23, 0xB0, 0, 0xFF);        // window 1 (0x02158580, table 0x0216DE4C); outside it only planes 0x1A
        _sel00.ScrollX = -gx;
        _sel00.ScrollY = 0;
        _sel00.DrawOver(bottom);
        if (ListCount > 0)                                              // the focus skin 0x02158EB8: (0x6E, 8) on the row, DrawPrio 0xA2, behind the texts 0x68 / 0x69
            VsSceneArt.Draw(_glyphBank, 0x880004, ListX + gx + 0x6E, ListY + (_cursor - _scroll) * RowHeight + 8, bottom);
        DrawRows(bottom, gx);
        if (_scrollBar.Visible)
        {
            int bx = _scrollBar.X + gx;
            VsSceneArt.Draw(_glyphBank, 0x88000E, bx - 9, _scrollBar.Y + 0xC, bottom);
            VsSceneArt.Draw(_glyphBank, 0x880012, bx - 9, _scrollBar.Y + 0x7C, bottom);
            VsSceneArt.Draw(_glyphBank, 0x880010, bx - 10, _scrollBar.ThumbY, bottom);
        }
        _bar?.Draw(bottom);
        _sub.Draw(bottom);
        _menu.Draw(_manageBank, _glyphBank, bottom);
        if (_dimmed) Gfx.Shade(bottom, Gfx.BlendLut(_game.Fade2.Sub.Value), except: _menuWindow ? _menu.Window() : default);
        if (_phase == Phase.Message || _disconnect is not null && _window.Open) _window.Draw(bottom);
    }

    /// <summary>0x0215AB48 for tabs 0 and 1 (mode ≠ 7): per visible row (from the list's scroll row vfunc 0x19C, at most 5,
    /// up to the count +0x148) the row string of FUN_02159CAC, printed by FUN_0215B140 into text node +0x158[r] with font
    /// +0x144 (jskfont). Tab 0: the deck (FUN_021571A8 → FUN_02071F10) is loaded into +0x2D0 (FUN_020769CC); FUN_0207879C
    /// &amp; 0x1F = 0 → glyph bases 0xF080 / 0xF180, palette 0, else 0xF090 / 0xF280, palette 0xC. Tab 1: 0xF080 / 0xF180,
    /// palette 0.
    /// <para>FUN_0215B140(row, text, previous, node, font, palette): only when the text differs from the previous one
    /// (FUN_020742B4): the node is linked (vfunc 0xB4) and transform-parented (FUN_0214F7C0) to the row widget
    /// (FUN_0215B11C), its motion stopped, cleared (vfunc 0xC4), given the font (FUN_0215B20C: vfunc 0x60), the palette
    /// (vfunc 0xA8) and the text (vfunc 0x68), and shown. The node has no own position, so the text starts at the row's
    /// origin (drawn from its top-left, as <see cref="TextWidget"/>).</para>
    /// Tab 2 (<see cref="ReceivedRowText"/>) goes through FUN_0215B22C: DSFont, UTF-16, palette 0. The row after the last deck
    /// (tab 0 in mode 7, tab 2 in mode 10, below 50 decks) has the number and 0xF380; while a deck to swap with is chosen
    /// (+0x314) that row has 0xF390 and palette 0xC, and so has the deck chosen first (+0x312) with the grey digits.</summary>
    private void DrawRows(IScreen screen, int gx)
    {
        int n = ListCount;
        for (int r = 0; r < VisibleRows && _scroll + r < n; r++)
        {
            int row = _scroll + r;
            bool newRow=HasNewRow&&row==_pages[_tab].Count;
            var e=newRow?null:_pages[_tab][row];
            int pal = 0;
            byte[] text;
            if(newRow)
            {
                int nrow=row+1,tens=nrow/10;
                var glyphs=new List<byte>();
                void Code(int v){glyphs.Add((byte)(_tab==2?v:v>>8));glyphs.Add((byte)(_tab==2?v>>8:v));}   // FUN_02159DE8's last argument
                Code(tens==0?0xF0A0:0xF080+tens);Code(0xF080+nrow%10);
                if(nrow<10)Code(0xF0A1);Code(SwapPending?0xF390:0xF380);text=glyphs.ToArray();
                if(SwapPending)pal=0xC;
            }
            else if (_tab == 0 || _tab == 1)
            {
                int digits = 0xF080, counts = 0xF180;
                _rowDeck.Load(e!.Record);                                // FUN_020769CC (FUN_02159CAC loads it again)
                if (_tab == 0 && (_mode == 7 ? row == _swapSource : (_rowDeck.Validity() & 0x1F) != 0)) { digits = 0xF090; counts = 0xF280; pal = 0xC; }
                text = RowText(e!, row, digits, counts);
            }
            else text = ReceivedRowText(e!, row);
            var c = _rowText[r] ??= new TextCanvas(_font, 0xE0, RowHeight);
            c.Font = _tab == 2 ? _smallFont : _font;                    // +0x148 / +0x144
            c.Clear();                                                  // vfunc 0xC4
            c.PaletteIndex = pal;                                       // vfunc 0xA8
            if (_tab == 2) c.PrintWide(text);                           // FUN_0215B22C: vfunc 0x6C, UTF-16
            else c.Print(text);                                         // vfunc 0x68
            int x = ListX + gx, y = ListY + r * RowHeight;
            c.Draw(screen, x, y);
            foreach (var g in c.Inline)                                 // the copied glyph nodes (DrawPrio 0x68, in front of the text's 0x69)
            {
                if (g.Node is not RowGlyph node) continue;
                if (!_glyphActors.TryGetValue(node.Motion, out var a))
                    _glyphActors[node.Motion] = a = new SpriteActor(_glyphBank.Bank, _glyphBank.Motions, node.Motion);
                a.X = x + g.X + node.OffsetX;
                a.Y = y + g.Y;
                a.Draw(screen);
            }
        }
    }

    /// <summary>FUN_02159CAC(work, buffer, deck, row, digits, counts): FUN_02159DE8(buffer, row, digits, 0) — the row number
    /// n = row + 1 as two big-endian glyph codes (n / 10 = 0 → 0xF0A0, else digits + n / 10; then digits + n % 10), plus 0xF0A1
    /// when n &lt; 10; on tab 1 (+0x304 = 1) with FUN_021571E0 the mark 0xF3C0; the deck name (deck +0x40) padded with
    /// 0x8140 (0x0216C904) to 13 characters (FUN_02074294 = bytes / 2); then counts + the deck's +0x5E0, +0x5E1, +0x5E2
    /// (FUN_020769CC into +0x2D0).</summary>
    private byte[] RowText(DeckEntry e, int row, int digits, int counts)
    {
        var b = new List<byte>();
        void Code(int c) { b.Add((byte)(c >> 8)); b.Add((byte)c); }
        int n = row + 1;
        int tens = BattleDivTruncate(n, 10);
        Code(tens == 0 ? 0xF0A0 : (ushort)(tens + digits));            // −0xF60 as u16
        Code(digits + n % 10);
        if (n < 10) Code(0xF0A1);
        if (_tab == 1 && NewMark(e)) Code(0xF3C0);
        var name = new List<byte>();
        for (int i = 0x40; i < 0x5C && e.Record[i] != 0; i++) name.Add(e.Record[i]);
        for (int i = name.Count >> 1; i < 0xD; i++) { name.Add(0x81); name.Add(0x40); }
        b.AddRange(name);
        _rowDeck.Load(e!.Record);
        Code(counts + (sbyte)_rowDeck.BattleCount);                     // +0x5E0
        Code(counts + (sbyte)_rowDeck.SupportCount);                    // +0x5E1
        Code(counts + (sbyte)_rowDeck.HelpCount);                       // +0x5E2
        return [.. b];
    }

    /// <summary>The tab-2 part of 0x0215AB48, UTF-16: the row number as in <see cref="RowText"/>, the owner's name (up to 10
    /// characters) + the text 0x02169D6C, padded with U+3000 to 13 characters, then 0xF3A0 + (u8)(record +0x36 − 2) and
    /// 0xF3B0 + (2 without friend data 0x021A2254, 1 when on the friend list 0x021A2270, else 0). FUN_02072050 marks the
    /// record as changed (<see cref="MarkReceivedRows"/>).</summary>
    private byte[] ReceivedRowText(DeckEntry e, int row)
    {
        var record = _game.Globals.Save.Image.Data.AsSpan(0x1CFC + e.Index * 0x4C, 0x4C);   // marked by MarkReceivedRows
        var b = new List<byte>();
        void Code(int c) { b.Add((byte)c); b.Add((byte)(c >> 8)); }
        int n = row + 1;
        Code(n < 10 ? 0xF0A0 : 0xF080 + n / 10);
        Code(0xF080 + n % 10);
        if (n < 10) Code(0xF0A1);
        var name = new List<ushort>();
        for (int i = 0; i < 10 && BinaryPrimitives.ReadUInt16LittleEndian(record[(2 * i)..]) is not 0 and var c; i++) name.Add(c);
        for (int i = 0; i < 3; i++) name.Add(BinaryPrimitives.ReadUInt16LittleEndian(_deckSuffix.AsSpan(2 * i)));
        while (name.Count < 13) name.Add(0x3000);
        foreach (ushort c in name) Code(c);
        Code(0xF3A0 + (byte)(record[0x36] - 2));
        Memory<byte> copy = record.ToArray();
        Code(0xF3B0 + (!WiFiGame.HasFriendData(copy) ? 2 : WiFiGame.IsOnList(_game, copy) ? 1 : 0));
        return [.. b];
    }

    private static int BattleDivTruncate(int a, int b) => a / b;      // FUN_0200D12C

    /// <summary>FUN_021571E0: a tab-1 deck of kind 1 / 7 / 8 whose bit (index) is set in save 0x020B0CB0 / 0x020B0CC4 /
    /// 0x020B0CD0 (image +0x9F8 / +0xA0C / +0xA18); other kinds 0.</summary>
    private bool NewMark(DeckEntry e)
    {
        int offset = e.Kind switch { 1 => 0x9F8, 7 => 0xA0C, 8 => 0xA18, _ => -1 };
        if (offset < 0) return false;
        var data = _game.Globals.Save.Image.Data;
        return (data[offset + (e.Index >> 3)] & (1 << (e.Index & 7))) != 0;
    }
}
