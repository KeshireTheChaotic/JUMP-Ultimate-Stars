using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// Scene 32 Database (Database.cpp, Database_Add 0x02166CF0; ov05 0x02166CF0–0x0216D508). The Arg selects the start:
/// low half 1 = menu with cursor 1, 2 = the demo list (its cursor on demo id Arg &gt;&gt; 16; the return from a demo),
/// 3 = the personal page with focus 3 (the return from name input), anything else the menu with cursor 0.
///
/// Translated:
/// - Database_Add 0x02166CF0 (work 0x44): +0x34 = Arg &gt;&gt; 16, +0x30 = −1; Arg == 0 clears player record work 0
///   (FUN_020725A0) and takes location and introduction from the save's player record (FUN_02071F08 = save +0xAB8),
///   else from the work record; +0x3C = that location (FUN_0207265C / FUN_0207260C into the work record, no change
///   flag); screens swapped (FUN_02043264(1): main engine = bottom); CommonInfo(0x18, −1, engine 1, 0); music 6
///   (FUN_020734E0 + FUN_0207361C); fade from black (FUN_02073EBC(2, 1)).
/// - The scene task: FUN_02166F14 (fade in, then FUN_02073EBC(3, 1) arms the fade out, idle FUN_02166F48), the page
///   change FUN_02167058 / FUN_021670C8 / FUN_021671AC over the row table 0x0217154C (8 × {destroy, create, pre,
///   post}; rows with a pre or post fade both screens, kind 3 → 2, the others the bottom only, kind 7 → 6, through
///   the second fader <see cref="DatabaseFade"/>; between destroy and create the engine runs two frames,
///   DAT_020A0E18), the exit FUN_02166F4C / FUN_02166F6C (fade out; save player record +0x35 = +0x3C and +0x14 = the
///   work record's (FUN_0207265C / FUN_0207260C with the change flag 0x020B02AC); pages and CommonInfo destroyed,
///   FUN_020735E4; exit code DAT_020AFCB8 = +0x34 &lt;&lt; 16 | code).
/// - Callbacks: menu FUN_02167288, personal FUN_021673E0, list FUN_02167524, piece FUN_02167654, location
///   FUN_021676DC (CommonInfo icons 0x18 / 0x19 / 0x1A / 0x1B + list kind, messages FUN_021BD730, item text lines
///   FUN_021BD7C0).
/// - Pages: <see cref="MenuPage"/> (Database_MenuCreate 0x0216774C), <see cref="ListPage"/> (Database_ListCreate
///   0x021685F4), <see cref="PiecePage"/> (Database_PieceCreate 0x0216A280), <see cref="PersonalPage"/>
///   (Database_PersonalCreate 0x0216AE64), <see cref="LocationPage"/> (Database_LocationCreate 0x0216C038). Their
///   button records (0x24 bytes: u32 bank, u32 idle motion, u32 pressed motion, u32 shortcut key, s16 x, s16 y, s16
///   box[4] (written by the static initializers 0x0216EC7C / 0x0216ED94 / 0x0216EDF8 / 0x0216EE60 / 0x0216F080),
///   u32 handler, s8 skin) and layout tables come from the exported overlay data (JusTablesExport, ov05 ranges).
/// - Media: BGM preview (list kind 1) plays through the sound driver; a demo is played by scene 0xE (exit 2); the
///   manga page shows the comic picture and story text. Nothing on these pages needs a player the port lacks.
///
/// Not translated (see also each page):
/// - The scroll bars of both lists (ALWidget 0x021AF358 with FUN_021697D4 / FUN_02169998 and FUN_0216CC74 /
///   FUN_0216CE3C; slider 0x021AF494).
/// - The skins (ALWidgetBase::RegistSkin 0x021B3B7C, FUN_021B7744): the skin sprite is drawn on the focused widget (lists:
///   at the cursor row, the box FUN_021AD6E0 passes; its x is taken as the list's). The SE of the follow functions
///   FUN_021683B0 / FUN_02169760 / FUN_0216BDC8 / FUN_0216CC00 has the engine's timing (<see cref="FocusFollow{T}"/>).
/// - Widget colour vfunc 0x100 (FUN_02023B14, colour (0, 0, 0, 1.0)) on the personal page's DS-font text, and the
///   text background colour (ALTextDS vfunc_39) of the BG text widgets.
/// - The engine's task order within a frame (the port runs input, widgets, page task, scene task, then draws), and
///   the backdrop colour (palette RAM 0 of the BG palettes is not tracked; black is used).
/// </summary>
public sealed class DatabaseScene : ISceneTask
{
    /// <summary>The page shown (the original keeps one pointer per page in the work: +4 menu, +0xC list, +0x10 piece,
    /// +8 personal, +0x14 location).</summary>
    public enum Page { None, Menu, List, Piece, Personal, Location }

    private enum Task { FadeIn, Idle, PageOut, EngineFrames, PageIn, Exit, Done }

    private readonly JusGame _game;
    private Task _task = Task.FadeIn;
    private int _engineFrames;
    private bool _halted;

    // work (Database_Add, 0x44 bytes)
    private CommonInfo? _info;                               // +0
    private int _code;                                       // +0x18
    private int _row;                                        // +0x24
    private int _menuCursor;                                 // +0x28
    private int _listKind;                                   // +0x2C
    private int _lastKind = -1;                              // +0x30
    private int _listArg;                                    // +0x34
    private int _personalFocus;                              // +0x38
    private int _location;                                   // +0x3C
    private bool _bothScreens;                               // +0x40

    internal readonly DatabaseFade Fade2 = new();
    internal readonly JusTables? Tables;
    internal readonly ResourceManager Resources;
    internal DatabaseTable? Pieces, Bgm, Demos, Locations, Names;

    private DbPage? _page;

    public bool Finished { get; private set; }
    public Page CurrentPage => _page switch
    {
        MenuPage => Page.Menu, ListPage => Page.List, PiecePage => Page.Piece, PersonalPage => Page.Personal,
        LocationPage => Page.Location, _ => Page.None,
    };
    /// <summary>The scene task is idle and no widget input lock is set.</summary>
    public bool Ready => _task == Task.Idle && !AlWidgetState.InputLockAll && _page is { RootLocked: false };
    public int MenuCursor => _menuCursor;
    public int ListKind => _listKind;
    public int ListArg => _listArg;
    public int Location => _location;
    public CommonInfo? Info => _info;
    internal DbPage? PageObject => _page;
    public MenuPage? Menu => _page as MenuPage;
    public ListPage? List => _page as ListPage;
    public PiecePage? Piece => _page as PiecePage;
    public PersonalPage? Personal => _page as PersonalPage;
    public LocationPage? LocationList => _page as LocationPage;
    public (int Mask, int Value) BottomBlend => Fade2.Bottom;

    public DatabaseScene(JusGame game, int arg)
    {
        _game = game;
        Tables = game.Tables;
        var assets = game.Platform.Assets;
        Resources = new ResourceManager(assets);
        try
        {
            Pieces = new DatabaseTable(assets, "bin/piece.bin", 0x60);           // PieceData_Create 0x0216D284
            Bgm = new DatabaseTable(assets, "bin/bgm.bin", 0x18);                // BgmData_Create
            Demos = new DatabaseTable(assets, "bin/demo.bin", 0x14);             // DemoData_Create 0x0216D3C8
            Locations = new DatabaseTable(assets, "bin/location.bin", 8);       // LocationData_Create
            Names = new DatabaseTable(assets, "bin/pname.bin", 4);              // PopularNameData_Create
        }
        catch (IOException e) { Halt($"Database: game data missing ({e.Message})"); return; }
        if (Tables?.ReadOv05(0x021715ECu, 0x0C + 6 * 0x24) is null || Tables.ReadOv05(0x0216D78Cu, 0x9C) is null
            || Tables.ReadOv05(0x02171EE8u, 15 * 0x24) is null)
        {
            Halt("Database: ov05 tables 0x0216D78C / 0x021715EC … not in the data (re-run `jus extract`)");
            return;
        }

        // Database_Add 0x02166CF0
        _listArg = arg >> 16 & 0xFFFF;                                        // +0x34 (asr #16, lsr #16)
        var work = game.Globals.PlayerRecords.Of(0);                          // FUN_02070CDC(0)
        var save = game.Globals.Save.Image.Data.AsSpan(0xAB8, PlayerRecordWork.Size);   // FUN_02071F08
        byte location;
        byte[] intro;
        if (arg == 0)
        {
            work.Clear();                                                     // FUN_020725A0
            location = save[0x35];
            intro = save.Slice(0x14, 0x20).ToArray();
        }
        else
        {
            location = work[0x35];
            intro = work.Slice(0x14, 0x20).ToArray();
        }
        _location = location;                                                 // +0x3C
        work[0x35] = location;                                                // FUN_0207265C(work, location, 0)
        intro.CopyTo(work.Slice(0x14, 0x20));                                 // FUN_0207260C(work, src, 0)
        _info = new CommonInfo(game, 0x18, 0, -1, engine: 1);                // func_0x021BCF1C(0x18, −1, 1, 0)
        switch (arg & 0xFFFF)
        {
            case 1: _menuCursor = 1; CreateMenu(); break;
            case 2: _menuCursor = 4; _listKind = 2; _lastKind = 2; CreateList(); break;
            case 3: _menuCursor = 0; _personalFocus = 3; CreatePersonal(); break;
            default: CreateMenu(); break;
        }
        game.PlayMusic(6, 0);                                                 // FUN_020734E0(6), FUN_0207361C(6, 0)
        game.Fade.Start(FadeKind.FromBlack, 1);                               // FUN_02073EBC(2, 1)
    }

    internal void Halt(string reason)
    {
        if (_halted) return;
        _halted = true;
        _game.Halt(reason);
    }

    internal JusGame Game => _game;
    internal void Sound(int n) => _game.Platform.Sound.PlayEffect(0x78, n);   // FUN_0207342C(0x78, n)

    // ------------------------------------------------------------------ page creation (the row table's functions)

    /// <summary>FUN_02167228.</summary>
    private void CreateMenu()
    {
        _info?.SetIcon(0x18);
        var menu = new MenuPage(this, _menuCursor);
        _page = menu;
        menu.SetCallback(MenuCallback);                                      // FUN_0216812C: event 4 at once
    }

    /// <summary>FUN_02167470.</summary>
    private void CreateList()
    {
        _info?.SetIcon(0x1B + _listKind);                                    // kinds 0 / 1 / 2 → 0x1B / 0x1C / 0x1D
        var list = new ListPage(this, _listKind, _listArg);
        _page = list;
        list.SetCallback(ListCallback);                                      // FUN_02169364: FUN_02169624 at once
    }

    /// <summary>FUN_02167380.</summary>
    private void CreatePersonal()
    {
        _info?.SetIcon(0x19);
        var p = new PersonalPage(this, _personalFocus);
        _page = p;
        p.SetCallback(PersonalCallback);                                     // FUN_0216BAA0: event 1 at once
    }

    /// <summary>FUN_02167608.</summary>
    private void CreatePiece()
    {
        var p = new PiecePage(this, _listArg);
        _page = p;
        p.SetCallback(PieceCallback);                                        // FUN_0216AC3C
    }

    /// <summary>FUN_0216767C.</summary>
    private void CreateLocation()
    {
        _info?.SetIcon(0x1A);
        var p = new LocationPage(this, _location);
        _page = p;
        p.SetCallback(LocationCallback);                                     // FUN_0216CB60
    }

    private void DestroyPage()                                               // FUN_02167264 / 02167500 / 021673BC / 02167630 / 021676B8
    {
        _page?.Destroy();
        _page = null;
    }

    /// <summary>The row table 0x0217154C: {destroy, create, pre, post}. Rows 4 (pre FUN_02167204: CommonInfo
    /// destroyed) and 5 (post FUN_021671D4: CommonInfo created) are the only ones with a pre / post.</summary>
    private static bool HasPrePost(int row) => row is 4 or 5;

    private void CreateRow(int row)
    {
        switch (row)
        {
            case 0: CreatePersonal(); break;                                 // menu → personal
            case 1: CreateMenu(); break;                                     // personal → menu
            case 2: CreateList(); break;                                     // menu → list
            case 3: CreateMenu(); break;                                     // list → menu
            case 4: CreatePiece(); break;                                    // list → piece
            case 5: CreateList(); break;                                     // piece → list
            case 6: CreateLocation(); break;                                 // personal → location
            case 7: CreatePersonal(); break;                                 // location → personal
        }
    }

    /// <summary>FUN_02167058(work, row).</summary>
    private void ChangePage(int row)
    {
        _row = row;
        if (!HasPrePost(row)) Fade2.Start(7, 0, 0x3F);                       // FUN_02073EF0(7, 0)
        else
        {
            _bothScreens = true;
            Fade2.Start(3, 0, 0x3F);                                         // FUN_02073EF0(3, 0)
        }
        _task = Task.PageOut;
        PageOutStep();                                                       // FUN_021670C8 is called once at once
    }

    /// <summary>FUN_021670C8.</summary>
    private void PageOutStep()
    {
        if (!Fade2.Step()) return;
        if (_row == 4) { _info = null; }                                     // pre FUN_02167204 (FUN_021BD500)
        DestroyPage();
        _engineFrames = 2;                                                   // (*DAT_020A0E18)() twice
        _task = Task.EngineFrames;
    }

    private void PageInStart()
    {
        if (_row == 5) _info ??= new CommonInfo(_game, 0x18, 0, -1, engine: 1);   // post FUN_021671D4
        CreateRow(_row);
        if (_bothScreens) { _bothScreens = false; Fade2.Start(2, 0, 0x3F); }  // FUN_02073EF0(2)
        else Fade2.Start(6, 0, 0x3F);                                        // FUN_02073EF0(6)
        _task = Task.PageIn;
    }

    /// <summary>FUN_02166F4C(work, code).</summary>
    private void Exit(int code)
    {
        _code = code;
        _task = Task.Exit;
    }

    /// <summary>FUN_02166F6C, once the fade is done.</summary>
    private void Finish()
    {
        var work = _game.Globals.PlayerRecords.Of(0);
        var saveSpan = _game.Globals.Save.Image.Data.AsSpan(0xAB8, PlayerRecordWork.Size);
        if (saveSpan[0x35] != (byte)_location)                               // FUN_0207265C(save, +0x3C, 1)
        {
            saveSpan[0x35] = (byte)_location;
            _game.Globals.Save.AutoSaveRequested = true;
        }
        if (!saveSpan.Slice(0x14, 0x20).SequenceEqual(work.Slice(0x14, 0x20)))   // FUN_0207260C(save, work + 0x14, 1)
        {
            work.Slice(0x14, 0x20).CopyTo(saveSpan.Slice(0x14, 0x20));
            _game.Globals.Save.AutoSaveRequested = true;
        }
        DestroyPage();
        _info = null;                                                        // FUN_02167204
        _game.Platform.Sound.ReleaseSceneSoundData();                        // FUN_020735E4
        _game.Globals.Director.ExitCode = _listArg << 16 | _code & 0xFFFF;   // DAT_020AFCB8
        _task = Task.Done;
        Finished = true;
    }

    // ------------------------------------------------------------------ callbacks

    /// <summary>FUN_02167288 (menu).</summary>
    private void MenuCallback(int ev, int value)
    {
        if (ev == 0)
        {
            switch (value)
            {
                case 0: ChangePage(0); break;
                case 1: Exit(1); break;
                case 2: _listKind = 0; ChangePage(2); break;
                case 3: _listKind = 1; ChangePage(2); break;
                case 4: _listKind = 2; ChangePage(2); break;
                case 5: Exit(0); break;
            }
            if (value != 5) _menuCursor = value;
        }
        else if (ev == 4) _info?.Show(value);                                // func_0x021BD730
        if (_lastKind != _listKind) { _lastKind = _listKind; _listArg = 0; }
    }

    /// <summary>FUN_021673E0 (personal).</summary>
    private void PersonalCallback(int ev, int value)
    {
        if (ev == 0)
        {
            if (value == 2) { _personalFocus = 2; ChangePage(6); }
            else if (value == 3) { _personalFocus = 3; Exit(3); }
            else if (value == 0xB) { _personalFocus = 0; ChangePage(1); }
        }
        else if (ev == 1) _info?.Show(value);
    }

    /// <summary>FUN_02167524 (list).</summary>
    private void ListCallback(int ev, int value)
    {
        switch (ev)
        {
            case 0:
                if (value == 0) ChangePage(3);
                break;
            case 2:
                if (_listKind == 0) ChangePage(4);
                else if (_listKind == 2) Exit(2);
                _listArg = value;
                break;
            case 3:
                _info?.Show(value);
                break;
            case 4:
                for (int i = 0; i < 3; i++)                                  // FUN_02169674 never returns null
                    if (List?.ItemString(value, i) is { } s) _info?.SetLine(i, s);   // func_0x021BD7C0
                break;
        }
    }

    /// <summary>FUN_02167654 (piece).</summary>
    private void PieceCallback(int ev, int value)
    {
        if (ev == 0 && value == 0) ChangePage(5);
    }

    /// <summary>FUN_021676DC (location).</summary>
    private void LocationCallback(int ev, int value)
    {
        if (ev == 0) { if (value == 0xE) ChangePage(7); }
        else if (ev == 2)
        {
            if (_location != value)
            {
                _location = value;
                _game.Globals.PlayerRecords.Of(0)[0x35] = (byte)value;       // FUN_0207265C(work, +0x3C & 0xFF, 0)
            }
            ChangePage(7);
        }
    }

    // ------------------------------------------------------------------ frame

    public void Update()
    {
        if (Finished || _halted) return;
        if (_task == Task.EngineFrames)
        {
            if (--_engineFrames == 0) PageInStart();
            Draw();
            return;
        }
        _page?.Update();
        _info?.Update();
        if (_halted) return;
        switch (_task)
        {
            case Task.FadeIn:                                                // FUN_02166F14
                if (_game.Fade.Step()) { _game.Fade.Start(FadeKind.ToBlack, 1); _task = Task.Idle; }
                break;
            case Task.PageOut: PageOutStep(); break;
            case Task.PageIn:                                                // FUN_021671AC
                if (Fade2.Step()) _task = Task.Idle;
                break;
            case Task.Exit:                                                  // FUN_02166F6C
                if (_game.Fade.Step()) { Finish(); return; }
                break;
        }
        if (_task != Task.EngineFrames) Draw();
    }

    private void Draw()
    {
        var p = _game.Platform;
        var top = new DbScreen();
        var bottom = new DbScreen();
        _page?.Draw(top, bottom);
        if (_info is not null && _page is not PiecePage) top.Custom(_info.Draw);
        top.Render(p.TopScreen, Fade2.Top);
        bottom.Render(p.BottomScreen, Fade2.Bottom);
    }
}

/// <summary>
/// The second screen fader (state 0x0214BD70): FUN_02073EF0(kind, speed) = FUN_02073F24(kind, speed, 0x3F), step
/// FUN_02073840 → FUN_0207387C (counter += 4, level = counter &gt;&gt; speed, done at ≥ 16; true only once it was
/// already done). The callbacks 0x0209E698 write the blend brightness of a display (FUN_0206E468: BLDCNT effect
/// brightness on the masked layers, value &lt; 0 darker): 2 0x02073AE0 both displays level − 16, 3 0x02073B1C both
/// −level, 6 0x02073BA0 display 0x0203B3E4 level − 16, 7 0x02073BC4 0x0203B3E4 −level, 8 0x02073BE8 0x0203B3E4
/// (level − 16) &gt;&gt; 1, 9 0x02073C10 0x0203B3E4 −level &gt;&gt; 1. With the screens swapped 0x0203B3E4 is the bottom.
/// The registers keep their last value.
/// </summary>
public sealed class DatabaseFade
{
    private int _kind, _speed, _mask = 0x3F;
    private ushort _counter;
    private bool _done = true;

    public (int Mask, int Value) Top { get; private set; } = (0x3F, 0);
    public (int Mask, int Value) Bottom { get; private set; } = (0x3F, 0);
    public bool Done => _done;

    public void Start(int kind, int speed, int mask)
    {
        _kind = kind; _speed = speed; _mask = mask;
        _counter = 0;
        _done = false;
        Apply(0);
    }

    public bool Step()
    {
        if (_done) return true;
        _counter += 4;
        int level = (_counter >> _speed) & 0xFFFF;
        if (level > 15) { level = 16; _done = true; }
        Apply(level);
        return false;
    }

    private void Apply(int level)
    {
        switch (_kind)
        {
            case 2: Top = Bottom = (_mask, level - 16); break;
            case 3: Top = Bottom = (_mask, -level); break;
            case 6: Bottom = (_mask, level - 16); break;
            case 7: Bottom = (_mask, -level); break;
            case 8: Bottom = (_mask, (level - 16) >> 1); break;
            case 9: Bottom = (_mask, -level >> 1); break;
            default: throw new NotSupportedException($"fade 0x0214BD70 kind {_kind} is not used by Database");
        }
    }
}

/// <summary>
/// One screen's layers, composed the way the DS does: per priority 3 → 0, BG3 … BG0, then the OBJs of that
/// priority (OBJ priority = DrawPrio &gt;&gt; 6; among OBJs the higher DrawPrio is further back, and of equal ones the
/// one added last is in front). BG0 is the 3D layer when its sprites / texts are added with <see cref="ThreeD"/>.
/// The blend brightness (BLDCNT mask, BLDY) applies to the pixels of the masked layers that end up in front.
/// </summary>
public sealed class DbScreen
{
    private readonly List<(int Key, int Seq, DsLayers Kind, Action<IScreen> Draw)> _layers = [];
    private readonly List<(int DrawPrio, int Seq, Action<IScreen> Draw)> _objs = [], _3d = [];
    private int _seq;
    private int _3dPrio = -1;
    private readonly List<Action<IScreen>> _custom = [];

    public void Bg(int bg, int prio, Action<IScreen> draw) => _layers.Add((prio * 8 + 1 + bg, _seq++, (DsLayers)(1 << bg), draw));
    public void Obj(int drawPrio, Action<IScreen> draw) => _objs.Add((drawPrio, _seq++, draw));
    public void ThreeD(int drawPrio, Action<IScreen> draw) => _3d.Add((drawPrio, _seq++, draw));
    /// <summary>The 3D layer's BG0 priority (layer vfunc 0x10).</summary>
    public void ThreeDPriority(int prio) => _3dPrio = prio;
    /// <summary>A self-drawing screen (CommonInfo), drawn first; the blend applies to all of it.</summary>
    public void Custom(Action<IScreen> draw) => _custom.Add(draw);

    public void Render(IScreen output, (int Mask, int Value) blend)
    {
        var px = output.Pixels;
        px.Fill(0xFF000000);
        foreach (var c in _custom) c(output);
        if (_custom.Count > 0 && blend.Value != 0) Darken(output, blend.Value);
        var all = new List<(int Key, int Seq, DsLayers Kind, Action<IScreen> Draw)>(_layers);
        if (_3dPrio >= 0 && _3d.Count > 0)
        {
            var items = _3d.OrderByDescending(o => o.DrawPrio).ThenBy(o => o.Seq).ToArray();
            all.Add((_3dPrio * 8 + 1, -1, DsLayers.Bg0, s => { foreach (var i in items) i.Draw(s); }));
        }
        foreach (var g in _objs.GroupBy(o => o.DrawPrio >> 6))
        {
            var items = g.OrderByDescending(o => o.DrawPrio).ThenBy(o => o.Seq).ToArray();
            all.Add((g.Key * 8, -1, DsLayers.Obj, s => { foreach (var i in items) i.Draw(s); }));
        }
        var surface = new DsSurface();
        foreach (var l in all.OrderByDescending(l => l.Key))
        {
            surface.Clear(0);
            l.Draw(surface);
            if (blend.Value != 0 && (blend.Mask & (int)l.Kind) != 0) Darken(surface, blend.Value);
            DsDisplay.Overlay(output, surface, 0, 0);
        }
    }

    private static void Darken(IScreen s, int value)
    {
        var px = s.Pixels;
        for (int i = 0; i < px.Length; i++)
            if ((px[i] >> 24) != 0)
                px[i] = DsDisplay.Color(px[i], 0, value < 0 ? DsBlendMode.Darken : DsBlendMode.Brighten, 0, 0, Math.Abs(value));
    }
}
