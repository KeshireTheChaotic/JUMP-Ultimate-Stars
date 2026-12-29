using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov05;

/// <summary>Scene 30 J Power: JPower_Add ov05 0x02162410 (work 0x110, Arg = tree index +0x104, used unchecked) with
/// JPowerInfo_Create 0x021653D0 on the top screen. FUN_02043264(1) puts the main engine (the tree, layers
/// FUN_0203B414, display 0x0203B404, back button display 0x0203B3E4) on the bottom screen; JPowerInfo uses the sub
/// engine (layers FUN_0203B424, display 0x0203B3F4) on the top.
/// <list type="bullet">
/// <item>Bottom: BG3 info/bg with the wrapping "Position" tween (0, 0) → (0x100000, 0xFFF00000), 0x400 frames, flags 2
///   (jus_TagIPCT 'LI'); the root node +8 with the code-built "Position" keys (0, −192) @0, (0, 0) @8 'LI', restarted
///   at the end of JPower_Add; BG2 jpower/jp parented to it. Back button (0x510000, idle 0x510000, pressed 0x510001,
///   display 0x0203B3E4, prio 0x60, at 0x02171218 with box 0x021711F0, +0xAA = 1, +0xB1 = 1, +0xAB = 0, key B) in
///   group +0x7C; node group +0x80 (skin 1) parented to the root node; the root widget +0xC4 (0x02171224, box
///   0x021711F8, prio 0x85, sprite 0xB00002, focus → FUN_02164D1C, press end → FUN_02164E04).</item>
/// <item>15 node widgets (column c, row r) at 0x02171230 + (c·0x28000, r·0x38000), box 0x021711F8, prio 0x85, the icon
///   sprite FUN_02164140 (prio 0x85), focus → FUN_02164D34; the cost panel (0xB00012, prio 0x82, transform parent
///   the node, at 0x0217123C, on the root node's draw list) with, for each nonzero cost, the slot icon
///   0xB00015 + slot (prio 0x81) at row − (14, 0) and three digits 0xB0001B (prio 0x81, FUN_021640C0 step 7), the
///   row starting at 0x02171248 and moving down 8 px per shown cost. Not owned: route FUN_021641F8(node, c,
///   0xB00025) (prio 0x83), node prio 0x83000, press end → FUN_02164EBC. Owned: route base 0xB0002A (prio 0x84),
///   node prio 0x84000, press end → 0x0216524C, focus end → FUN_02164DB0, cost panel hidden. Route sprites sit
///   at (−12, 0). Dynamic motions FUN_02163E70 ("Disp" 0x021713C4): disabled (states 8/10, FUN_021B400C) = hidden.</item>
/// <item>Then FUN_02164AEC (disable unavailable nodes), FUN_021634D0 (links), FUN_02164B94 (cost panels and press
///   handlers), fade from black (2, 1), music FUN_020734E0(4) + FUN_0207361C(4, 0). Task 0x02163200 waits for the
///   fade, focuses groups +0x78/+0x80 and the root widget, and unlocks input (0x021B65CC).</item>
/// </list>
/// The cursor sits on the focused widget: 0x021B6044 hands the skin the box (0, 0, width, height) of that widget. The
/// preview koma is entry 0 of a cleared deck record (FUN_02078AA0: position and flags 0), so FUN_02076E38 puts it at cell (0, 0)
/// without seals; ComicDeckCreate(1, 1) makes FUN_020790F0 hang its parts under the display's node at (8, 0) (FUN_0207903C),
/// which slides with JPowerInfo +0xC, and leaves the other cells empty. A cost panel's transform parent is its node (vfunc 0xD4,
/// FUN_021500CC), so it is hidden with it (FUN_02014CC4).
/// Layers, back to front. Bottom: BG3 info/bg (priority 3), BG2 jpower/jp (2), BG0 = the 3D tree (1), the back button (OBJ
/// 0x60: 1). Top: BG2 info/bg (3), BG1 jp_top (2), the OBJs and texts (0xA1-0xA5: 2), BG3 deck_base (1), BG0 with the
/// root and preview koma (0) (0x021624F0-0x021626AC, 0x02165494-0x02165688).</summary>
public sealed class JPowerScene : ISceneTask
{
    private const int RootWidget = 15;                // the port's index for the root widget +0xC4

    private sealed class Obj
    {
        public required SpriteActor Actor;
        public int Prio;
        public long Seq;
        public bool Visible = true;
        public int X, Y;                              // pixels, relative to Parent
        public Func<(int X, int Y)> Parent = () => (0, 0);
        public Func<bool> ParentVisible = () => true;
    }

    private enum PressKind { Purchase, Unaffordable, Owned }

    private sealed class NodeWidget
    {
        public required JPowerTreeData.Node Data;
        public int X, Y;                              // pixels, relative to the root node
        public bool Disabled;                         // state flag 8
        public readonly List<(int Mask, int Target)> Links = [];   // 0x021B62DC
        public PressKind Press;                       // OnEnd(4)
        public bool HideCostOnBlur;                   // OnEnd(1, FUN_02164DB0)
        public required Obj Icon, Route, CostPanel;
        public readonly List<Obj> CostParts = [];
    }

    private readonly JusGame _game;
    private readonly JusTables _tables;
    private readonly KomaTable _komas;
    private readonly KomaText _names;
    private readonly KomaShapes _shapes;
    private readonly AlftFont _font;
    private readonly ResourceManager _res, _komaResources;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _icons, _top, _buttons, _series;
    private readonly TileBackground _bottomBg, _jp, _topBg, _jpTop, _deckBase;
    private readonly Widget _rootNode = new(), _bottomScroll = new(), _infoNode = new(), _previewNode = new(), _topScroll = new();
    private readonly List<Obj> _bottomObjs = [], _topObjs = [];
    private readonly List<TextWidget> _texts = [];
    private readonly NodeWidget[] _nodes = new NodeWidget[15];
    private readonly List<(int Mask, int Target)> _rootLinks = [];
    private readonly Obj _cursor, _unlock, _back;
    private Obj _marker = null!;
    private readonly Obj[][] _balanceDigits = new Obj[6][], _rowDigits = new Obj[6][];
    private readonly PaletteAnimation[] _cursorGlow;
    private readonly PadRepeat _pad = new();
    private readonly Ov05MessageWindow _window;
    private readonly KomaRecord _root;
    private readonly int[] _rowOrder;                 // 0x0216D73C: 3 × 3 s32
    private readonly (int X0, int Y0, int X1, int Y1) _nodeBox, _backBox;
    private readonly (int X, int Y) _rootPos, _backPos;
    private readonly Dictionary<int, (DstxBank Bank, byte[] Raw)> _artCache = [];
    private long _seq;
    private int _frame, _lockUntil;
    private int? _focus, _skinFocus;
    private int? _pressed;
    private bool _backPressed, _groupLocked, _fadeIn = true, _exiting, _previewTask;
    private IEnumerator<bool>? _handler;
    private int _previewId = -1;

    public JPowerTreeData Data { get; }
    /// <summary>Work +0x104: the tree index (scene Arg).</summary>
    public int TreeIndex { get; }
    /// <summary>The focused widget: node index column·3 + row, 15 for the root widget, null before the first focus.</summary>
    public int? Focus => _focus;
    public JPowerTreeData.Node Node(int column, int row) => _nodes[column * 3 + row].Data;
    public bool Disabled(int column, int row) => _nodes[column * 3 + row].Disabled;
    /// <summary>The link targets of a widget (0x021B6388), by mask 1 Up / 2 Down / 4 Right / 8 Left.</summary>
    public int? LinkOf(int widget, int mask)
    {
        var links = widget == RootWidget ? _rootLinks : _nodes[widget].Links;
        foreach (var (m, t) in links) if (m == mask) return t;
        return null;
    }
    public bool Finished { get; private set; }
    /// <summary>Input is accepted (no fade, handler, window or lock).</summary>
    public bool Ready => !_fadeIn && !_exiting && _handler is null && !Locked && !_window.Open;
    public Ov05MessageWindow Window => _window;
    public int PreviewKomaId => _previewId;
    /// <summary>The preview node's x in pixels (JPowerInfo +0xC).</summary>
    public int PreviewOffset => _previewNode.X >> 12;
    public bool PreviewVisible => _previewId >= 0 && PreviewOffset is > -256 and < 256;

    public JPowerScene(JusGame game, int index)
    {
        _game = game;
        _tables = game.Tables ?? throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");
        var a = game.Platform.Assets;
        Data = new JPowerTreeData(game);
        TreeIndex = index;
        _komas = KomaTable.Load(a); _names = KomaText.Load(a); _shapes = KomaShapes.Load(a);
        _font = AlftFont.Load(a, "font/jskfont.aft");
        _komaResources = new ResourceManager(a); _komaResources.Mount("koma/koma.aar");
        AlWidgetState.InputLockAll = true;                                   // 0x021B65BC
        // archives 0x02171200 (JPower_Add) and those JPowerInfo_Create loads its art from
        _res = new ResourceManager(a);
        foreach (var path in new[] { "jpower/jpower.aar", "jgalaxy/jgalaxy.aar", "Common/button.aar", "jpower/jp_icon.aar",
                     "jpower/jp_top_obj.aar", "Common/title_icon_2d.aar", "info/info.aar" })
            _res.Mount(path);
        _icons = VsSceneArt.Bank(_res, 0xB00000); _top = VsSceneArt.Bank(_res, 0xB20000);
        _buttons = VsSceneArt.Bank(_res, 0x510000); _series = VsSceneArt.Bank(_res, 0xA01000);
        _bottomBg = VsSceneArt.Background(_res, "info/bg"); _jp = VsSceneArt.Background(_res, "jpower/jp");
        _topBg = VsSceneArt.Background(_res, "info/bg"); _jpTop = VsSceneArt.Background(_res, "jpower/jp_top");
        _deckBase = VsSceneArt.Background(_res, "deckselect/deck_base");
        _window = new Ov05MessageWindow(game, CommWinMessages.Load(a), _font);   // CommonWindow func_0x021BA49C(0, 1, 1)
        _rowOrder = ReadInts(0x0216D73Cu, 9);
        _nodeBox = Box(0x021711F8u); _backBox = Box(0x021711F0u);
        _backPos = Vec(0x02171218u); _rootPos = Vec(0x02171224u);

        int rootId = Data.RootKoma(index) ?? Fail<int>($"J Power: tree {index} is outside jpower.bin");
        _root = _komas.Get(rootId) ?? Fail<KomaRecord>($"J Power: root koma {rootId} of tree {index} is outside koma.bin");

        // root node +8 and the bottom layers
        _rootNode.DynamicMotions = new DynamicMotionSet();
        _rootNode.Y = unchecked((int)0xFFF40000); _rootNode.DynamicMotions.AddPositionKey(_rootNode, 0);
        _rootNode.Y = 0; _rootNode.DynamicMotions.AddPositionKey(_rootNode, 8);
        _rootNode.Y = unchecked((int)0xFFF40000);
        _rootNode.DynamicMotions.SetCurve(LinearInterpolator.Linear);
        _bottomScroll.Attach(Tween.Position(_bottomScroll, 0x100000, unchecked((int)0xFFF00000), 0x400, Tween.FlagWrap, repeat: true));

        _unlock = AddBottom(0xB0002F, _icons, 0x80, 0, 0, RootOffset);      // FUN_02163B38(0xB0002F, …, root node, 0x80)
        _unlock.Visible = false;
        // focus skin func_0x021AF26C(FUN_02163898, FUN_02163900): 0xB00000, prio 0x6C, sprite at (−12, 0)
        _cursor = AddBottom(0xB00000, _icons, 0x6C, -12, 0, CursorOrigin);
        // CommonPaletteAnime_Create(cursor palette, 0x41, 1, 3, 0x80) + FUN_02163884(0x8DF, 0x1E), and (0x31, 0x73F, 8)
        _cursorGlow =
        [
            new PaletteAnimation(_icons.Bank.Texture, 0x41, 1, 3) { P16 = 0x8DF, P18 = 0x1E, Dir19 = 1 },
            new PaletteAnimation(_icons.Bank.Texture, 0x31, 1, 3) { P16 = 0x73F, P18 = 8, Dir19 = 1 },
        ];
        _back = AddBottom(0x510000, _buttons, 0x60, _backPos.X, _backPos.Y, () => (0, 0));
        AddBottom(0xB00002, _icons, 0x85, _rootPos.X, _rootPos.Y, RootOffset);

        var origin = Vec(0x02171230u);
        var panelPos = Vec(0x0217123Cu);
        var rowStart = Vec(0x02171248u);
        for (int c = 0; c < 5; c++)
            for (int r = 0; r < 3; r++)
            {
                var n = Data.NodeAt(index, c, r) ?? Fail<JPowerTreeData.Node>("J Power: node outside jpower.bin");
                int x = origin.X + c * 0x28, y = origin.Y + r * 0x38, i = c * 3 + r;
                var icon = AddBottom(IconMotion(n), _icons, 0x85, x, y, RootOffset);
                bool owned = Data.Owned(n);
                var panel = AddBottom(0xB00012, _icons, 0x82, x + panelPos.X, y + panelPos.Y, RootOffset);
                var w = new NodeWidget
                {
                    Data = n, X = x, Y = y, Icon = icon, CostPanel = panel,
                    Route = AddBottom(RouteMotion(n, owned ? 0xB0002A : 0xB00025), _icons, owned ? 0x84 : 0x83, x - 12, y, RootOffset),
                };
                _nodes[i] = w;
                icon.ParentVisible = () => !w.Disabled;
                w.Route.ParentVisible = () => !w.Disabled;
                panel.ParentVisible = () => !w.Disabled;
                int row = rowStart.Y;
                for (int s = 0; s < 6; s++)
                {
                    if (n.Cost[s] == 0) continue;
                    var slotIcon = AddBottom(0xB00015 + s, _icons, 0x81, panel.X + rowStart.X - 14, panel.Y + row, RootOffset);
                    var digits = Enumerable.Range(0, 3).Select(_ => AddBottom(0xB0001B, _icons, 0x81, 0, 0, RootOffset)).ToArray();
                    Digits(n.Cost[s], digits, 0xB0001B, panel.X + rowStart.X, panel.Y + row, 7);
                    foreach (var o in digits.Prepend(slotIcon))
                    {
                        o.ParentVisible = () => !w.Disabled && panel.Visible;
                        w.CostParts.Add(o);
                    }
                    row += 8;
                }
                w.Press = owned ? PressKind.Owned : PressKind.Purchase;
                w.HideCostOnBlur = owned;
                if (owned) panel.Visible = false;
            }
        UpdateDisabled();                                                    // FUN_02164AEC
        UpdateLinks();                                                       // FUN_021634D0
        UpdateCostPanels();                                                  // FUN_02164B94

        // JPowerInfo_Create 0x021653D0 (top)
        _infoNode.DynamicMotions = new DynamicMotionSet();
        _infoNode.Y = 0xC0000; _infoNode.DynamicMotions.AddPositionKey(_infoNode, 0);
        _infoNode.Y = 0; _infoNode.DynamicMotions.AddPositionKey(_infoNode, 8);
        _infoNode.DynamicMotions.SetCurve(LinearInterpolator.Linear);
        _previewNode.DynamicMotions = new DynamicMotionSet();
        _previewNode.X = 0x100000; _previewNode.DynamicMotions.AddPositionKey(_previewNode, 0); _previewNode.DynamicMotions.AddPositionKey(_previewNode, 4);
        _previewNode.X = 0; _previewNode.DynamicMotions.AddPositionKey(_previewNode, 0xC);
        _previewNode.DynamicMotions.SetCurve(LinearInterpolator.Linear); _previewNode.DynamicMotions.SetId(1);
        _previewNode.DynamicMotions.NewMotion();
        _previewNode.X = 0; _previewNode.DynamicMotions.AddPositionKey(_previewNode, 0); _previewNode.DynamicMotions.AddPositionKey(_previewNode, 4);
        _previewNode.X = unchecked((int)0xFFF00000); _previewNode.DynamicMotions.AddPositionKey(_previewNode, 0xC);
        _previewNode.DynamicMotions.SetCurve(LinearInterpolator.Linear); _previewNode.DynamicMotions.SetId(2);
        _previewNode.X = 0x100000;
        _topScroll.Attach(Tween.Position(_topScroll, 0x100000, unchecked((int)0xFFF00000), 0x400, Tween.FlagWrap, repeat: true));
        BuildInfo();

        _rootNode.DynamicMotions.Bind(0); _rootNode.DynamicMotions.Restart();
        game.Fade.Start(FadeKind.FromBlack, 1);                              // FUN_02073EBC(2, 1)
        _infoNode.DynamicMotions.Bind(0); _infoNode.DynamicMotions.Restart();   // FUN_02166234
        game.PlayMusic(4, 0);                                                // FUN_020734E0(4) + FUN_0207361C(4, 0)
    }

    /// <summary>The original reads on past its data here; the port halts the game instead (<see cref="JusGame.Halt"/>)
    /// and unwinds the scene's construction (<see cref="Create"/>).</summary>
    private T Fail<T>(string reason)
    {
        _game.Halt(reason);
        throw new HaltedException(reason);
    }

    private sealed class HaltedException(string reason) : Exception(reason);

    /// <summary>A scene that does nothing: the game is halted.</summary>
    private sealed class HaltedScene : ISceneTask
    {
        public bool Finished => false;
        public void Update() { }
    }

    /// <summary>The scene for the director: a halted stand-in when construction reads outside the data.</summary>
    public static ISceneTask Create(JusGame game, int index)
    {
        try { return new JPowerScene(game, index); }
        catch (HaltedException) { return new HaltedScene(); }
    }

    private (int X, int Y) Vec(uint address)
    {
        var b = _tables.ReadOv05(address, 8) ?? Fail<byte[]>($"0x{address:X8} is missing from jus/arm9tables.json (re-run `jus extract`)");
        return (BinaryPrimitives.ReadInt32LittleEndian(b) >> 12, BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4)) >> 12);
    }

    private (int, int, int, int) Box(uint address)
    {
        var b = _tables.ReadOv05(address, 8) ?? Fail<byte[]>($"0x{address:X8} is missing from jus/arm9tables.json (re-run `jus extract`)");
        return (BinaryPrimitives.ReadInt16LittleEndian(b), BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(2)),
            BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(4)), BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(6)));
    }

    private int[] ReadInts(uint address, int count)
    {
        var b = _tables.ReadOv05(address, count * 4) ?? Fail<byte[]>($"0x{address:X8} is missing from jus/arm9tables.json (re-run `jus extract`)");
        return [.. Enumerable.Range(0, count).Select(i => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(i * 4)))];
    }

    private (int, int) RootOffset() => (_rootNode.X >> 12, _rootNode.Y >> 12);
    private (int, int) InfoOffset() => (_infoNode.X >> 12, _infoNode.Y >> 12);

    private (int, int) WidgetPosition(int widget)
    {
        var (ox, oy) = RootOffset();
        return widget == RootWidget ? (ox + _rootPos.X, oy + _rootPos.Y) : (ox + _nodes[widget].X, oy + _nodes[widget].Y);
    }

    private (int, int) CursorOrigin() => _focus is int f ? WidgetPosition(f) : (0, 0);

    private Obj AddBottom(int motion, (DstxBank Bank, AlmtMotionSet Motions) bank, int prio, int x, int y, Func<(int, int)> parent)
    {
        var o = new Obj { Actor = new SpriteActor(bank.Bank, bank.Motions, motion), Prio = prio, Seq = ++_seq, X = x, Y = y, Parent = parent };
        _bottomObjs.Add(o);
        return o;
    }

    private Obj AddTop(int motion, (DstxBank Bank, AlmtMotionSet Motions) bank, int prio, int x, int y, bool onInfoNode)
    {
        var o = new Obj { Actor = new SpriteActor(bank.Bank, bank.Motions, motion), Prio = prio, Seq = ++_seq, X = x, Y = y,
            Parent = onInfoNode ? InfoOffset : () => (0, 0) };
        _topObjs.Add(o);
        return o;
    }

    private static void SetMotion(Obj o, int motion) => o.Actor.SetMotion(motion);   // FUN_02023894 + vfunc 0x6C

    /// <summary>FUN_02164140: the node icon. Not owned (FUN_02164234) 0xB00001; by kind 0 0xB0000F, 1 0xB00002 + the
    /// koma's s8 +8, 2 0xB0000D, 3 0xB0000E, 4 0xB00010, 5 0xB0000C, 6 0xB00011, 7 0xB0000B, 8–10 0xB0000A, other
    /// 0xB0000F.</summary>
    private int IconMotion(JPowerTreeData.Node n)
    {
        if (!Data.Owned(n)) return 0xB00001;
        return n.Kind switch
        {
            1 => 0xB00002 + (_komas.Get(n.Target) ?? Fail<KomaRecord>($"J Power: koma {n.Target} is outside koma.bin")).ShapeGroup,
            2 => 0xB0000D, 3 => 0xB0000E, 4 => 0xB00010, 5 => 0xB0000C, 6 => 0xB00011, 7 => 0xB0000B,
            8 or 9 or 10 => 0xB0000A,
            _ => 0xB0000F,
        };
    }

    /// <summary>FUN_021641F8(node, column, base): link 0 base, 1 +3, 2 +2, 3 +4, other base.</summary>
    private static int RouteMotion(JPowerTreeData.Node n, int baseMotion) => baseMotion + n.Link switch { 1 => 3, 2 => 2, 3 => 4, _ => 0 };

    /// <summary>FUN_02163F64 + FUN_021640C0(value, digits, base, n, pos, step): each digit sprite gets motion base +
    /// digit (most significant first, divisor 10^(n−1)); leading zeros are hidden and the last digit always shows;
    /// the shown digits are centred on pos: the last at pos.x + (shown − 1)·step / 2, then step px to the left each.</summary>
    private static void Digits(int value, Obj[] digits, int baseMotion, int x, int y, int step)
    {
        int n = digits.Length, divisor = 1, shown = 0;
        for (int i = 1; i < n; i++) divisor *= 10;
        bool leading = true;
        for (int i = 0; i < n; i++)
        {
            int d = value / divisor;                                         // FUN_0200D338
            SetMotion(digits[i], baseMotion + d);
            if (d == 0 && leading) digits[i].Visible = false;
            else { digits[i].Visible = true; leading = false; shown++; }
            value -= d * divisor;
            divisor /= 10;
        }
        if (!digits[n - 1].Visible) { digits[n - 1].Visible = true; shown++; }
        int px = x + (shown - 1) * step / 2;
        for (int i = n - 1; i >= n - shown; i--) { digits[i].X = px; digits[i].Y = y; px -= step; }
    }

    // ---------------------------------------------------------------- tree state

    /// <summary>FUN_02164AEC: SetState(8) (vfunc 0x148) on nodes FUN_0216458C rejects, ClearState(8) (0x14C) on the
    /// rest. Disabling the focused node clears its focus (FUN_021B59A4).</summary>
    private void UpdateDisabled()
    {
        foreach (var w in _nodes)
        {
            w.Disabled = !Data.Available(w.Data);
            if (w.Disabled && _focus == w.Data.Index) SetFocus(null);
        }
    }

    private bool IsDisabled(int widget) => widget != RootWidget && _nodes[widget].Disabled;

    /// <summary>0x021B62DC: replace the link with that mask, else append.</summary>
    private void SetLink(int widget, int mask, int target)
    {
        var links = widget == RootWidget ? _rootLinks : _nodes[widget].Links;
        int i = links.FindIndex(l => l.Mask == mask);
        if (i >= 0) links[i] = (mask, target); else links.Add((mask, target));
    }

    /// <summary>FUN_02163784(work, column, row): from the column leftwards, the first node not disabled in the row
    /// order 0x0216D73C[row]; the root widget past column 0. FUN_02163804 is the same rightwards, root past 4.</summary>
    private int Scan(int column, int row, int step)
    {
        for (; column >= 0 && column <= 4; column += step)
            for (int k = 0; k < 3; k++)
            {
                int r = _rowOrder[row * 3 + k];
                if (!_nodes[column * 3 + r].Disabled) return column * 3 + r;
            }
        return RootWidget;
    }

    /// <summary>FUN_021644E8(work, column, row): the non-disabled node of the row with the smallest column distance
    /// (ties: the lower column); none: the root widget for row 1, else the node (column, row) itself.</summary>
    private int Nearest(int column, int row)
    {
        int best = 5, idx = -1;
        for (int k = 0; k < 5; k++)
            if (!_nodes[k * 3 + row].Disabled && Math.Abs(column - k) < best) { best = Math.Abs(column - k); idx = k; }
        if (idx != -1) return idx * 3 + row;
        return row == 1 ? RootWidget : column * 3 + row;
    }

    /// <summary>FUN_021634D0: root Right = FUN_02163804(0, 1), Left = FUN_02163784(4, 1), Up = the first column's
    /// row-0 node not disabled, Down = the first column's row-2 node not disabled (each left unchanged when none);
    /// each node: Left FUN_02163784(c − 1, r), Right FUN_02163804(c + 1, r), Up FUN_021644E8(c, r − 1, row 2 from
    /// row 0), Down FUN_021644E8(c, r + 1, row 0 from row 2). Masks 1 Up, 2 Down, 4 Right, 8 Left
    /// (FUN_0216370C / FUN_02163748 / FUN_02163694 / FUN_021636D0).</summary>
    private void UpdateLinks()
    {
        SetLink(RootWidget, 4, Scan(0, 1, 1));
        SetLink(RootWidget, 8, Scan(4, 1, -1));
        for (int c = 0; c < 5; c++) if (!_nodes[c * 3].Disabled) { SetLink(RootWidget, 1, c * 3); break; }
        for (int c = 0; c < 5; c++) if (!_nodes[c * 3 + 2].Disabled) { SetLink(RootWidget, 2, c * 3 + 2); break; }
        for (int c = 0; c < 5; c++)
            for (int r = 0; r < 3; r++)
            {
                int i = c * 3 + r;
                SetLink(i, 8, Scan(c - 1, r, -1));
                SetLink(i, 4, Scan(c + 1, r, 1));
                SetLink(i, 1, Nearest(c, r == 0 ? 2 : r - 1));
                SetLink(i, 2, Nearest(c, r == 2 ? 0 : r + 1));
            }
    }

    /// <summary>FUN_02164B94: not owned → FUN_02164458 ok: panel 0xB00012, press → FUN_02164EBC; else 0xB00013,
    /// press → FUN_02164E18; owned → 0xB00014, press → 0x0216524C; the panel motion restarts.</summary>
    private void UpdateCostPanels()
    {
        var tmp = new int[6];
        foreach (var w in _nodes)
        {
            if (!Data.Owned(w.Data))
            {
                bool ok = Data.CostCheck(w.Data, tmp);
                SetMotion(w.CostPanel, ok ? 0xB00012 : 0xB00013);
                w.Press = ok ? PressKind.Purchase : PressKind.Unaffordable;
            }
            else
            {
                SetMotion(w.CostPanel, 0xB00014);
                w.Press = PressKind.Owned;
            }
        }
    }

    // ---------------------------------------------------------------- focus and input

    /// <summary>SetState(1) on a widget of the node group: the previously focused one loses flag 1 first (its focus-end
    /// handler: FUN_02164DB0 on owned nodes), then the new one's focus handler runs (FUN_02164D34 nodes, FUN_02164D1C
    /// root).</summary>
    private void SetFocus(int? widget)
    {
        if (widget == _focus) return;
        if (_focus is int old && old != RootWidget && _nodes[old].HideCostOnBlur) _nodes[old].CostPanel.Visible = false;   // FUN_02164DB0
        _focus = widget;
        if (widget == RootWidget) InfoReset();                               // FUN_02164D1C → FUN_02166650
        else if (widget is int i)                                            // FUN_02164D34
        {
            InfoUpdate(_nodes[i].Data);                                      // FUN_02166344
            _nodes[i].CostPanel.Visible = true;                              // work +0x10C = index; panel vfunc 0xD8(1)
        }
    }

    private bool Locked => AlWidgetState.InputLockAll || _groupLocked || _frame < _lockUntil;

    /// <summary>The pad messages of FUN_02028F98 (0x80000000 trigger, 0x80000002 trigger | repeat via
    /// <see cref="PadRepeat"/>) and touch (vfunc 0x134 = 0x021B6FE4), as the widgets take them (defaults from the
    /// ALWidgetBaseImp ctor 0x021B4C04: +0xA4 = 1, +0xA5 = 0, +0xAB = 1, decide mask +0xB8 = 0x10):
    /// - the back button's key B on 0x80000002 (FUN_021B6470, +0xAA): pressed;
    /// - the focused widget, FUN_021B74BC: on 0x80000000 with A it is pressed (vfunc 0x15C); on 0x80000002 without A
    ///   every link whose mask is within the keys is followed: while the target is disabled its own link of that
    ///   mask is taken (up to 0x65 times), then the target is focused (the key sound hook FUN_021B7714 has no
    ///   sound in ov05);
    /// - touch, on a hit box (inclusive): the back button (+0xAA) is pressed at once; a node or the root widget is
    ///   pressed when already focused, otherwise focused (+0xAB). Disabled nodes take no input.</summary>
    private void HandleInput()
    {
        var input = _game.Platform.Input;
        uint trg = (uint)input.Trigger;
        uint trgRep = trg | _pad.Update((uint)input.Held);
        if (Locked || _fadeIn || _exiting || _handler is not null || _pressed is not null || _backPressed) return;
        if (input.TouchEdge())
        {
            int tx = input.TouchX, ty = input.TouchY;
            if (In(_backBox, tx - _backPos.X, ty - _backPos.Y)) { PressBack(); return; }
            for (int i = RootWidget; i >= 0; i--)
            {
                if (IsDisabled(i)) continue;
                var (wx, wy) = WidgetPosition(i);
                if (!In(_nodeBox, tx - wx, ty - wy)) continue;
                if (NativeTouch.Dispatch(input, true, _focus == i) == TouchDispatch.Activate) Press(i);
                else SetFocus(i);
                return;
            }
        }
        if ((trgRep & 0x20) != 0) { PressBack(); return; }
        if (_focus is not int f) return;
        if ((trg & 0x10) != 0) { Press(f); return; }
        if ((trgRep & 0x10) != 0) return;
        var links = f == RootWidget ? _rootLinks : _nodes[f].Links;
        foreach (var (mask, target) in links.ToArray())
        {
            if ((mask & trgRep) != mask) continue;
            int? t = target;
            for (int k = 0; k < 0x65 && t is int tt && IsDisabled(tt); k++) t = LinkOf(tt, mask);
            if (t is int to) SetFocus(to);
        }
    }

    private static bool In((int X0, int Y0, int X1, int Y1) b, int dx, int dy) => dx >= b.X0 && dx <= b.X1 && dy >= b.Y0 && dy <= b.Y1;

    /// <summary>vfunc 0x15C → SetState(4): input is held for 2 frames (FUN_021B59A4); the node has no pressed motion,
    /// so the next widget update clears flag 4 and runs its press-end handler.</summary>
    private void Press(int widget)
    {
        if (_lockUntil <= _frame) _lockUntil = _frame + 2;
        _pressed = widget;
    }

    /// <summary>The back button: SetState(4) with +0xB1 locks all input (DAT_021D5160); the pressed motion 0x510001
    /// plays and its end runs FUN_02164CCC.</summary>
    private void PressBack()
    {
        AlWidgetState.InputLockAll = true;
        _backPressed = true;
        SetMotion(_back, 0x510001);
    }

    private void UpdateWidgets()
    {
        if (_backPressed && _back.Actor.Ended)
        {
            _backPressed = false;
            SetMotion(_back, 0x510000);                                      // idle motion
            // FUN_02164CCC: the exit task 0x0216325C replaces the scene task, fade to black, SE 0x78/1, unlock + lock
            _exiting = true;
            _game.Fade.Start(FadeKind.ToBlack, 1);
            _game.Platform.Sound.PlayEffect(0x78, 1);
            AlWidgetState.InputLockAll = true;
        }
        if (_pressed is int p)
        {
            _pressed = null;
            if (p == RootWidget) { _game.Platform.Sound.PlayEffect(0x78, 2); return; }   // FUN_02164E04
            var w = _nodes[p];
            IEnumerable<bool> h = w.Press switch
            {
                PressKind.Purchase => Purchase(w),
                PressKind.Unaffordable => Unaffordable(),
                _ => OwnedPress(w),
            };
            _handler = h.GetEnumerator();
            StepHandler();
        }
    }

    private void StepHandler()
    {
        if (_handler is not null && !_handler.MoveNext()) _handler = null;
    }

    /// <summary>0x021B65E0 on group +0x78, then 0x021B6214 on +0x78 and +0x80 (the focused child stays).</summary>
    private void Unlock() => _groupLocked = false;

    // ---------------------------------------------------------------- press handlers (each yield = one whole frame, DAT_020A0E18)

    /// <summary>FUN_02164E18: SE 0x78/2, lock group +0x78 (0x021B65D8), window 0x5D (0x021BAC28), wait until it closed
    /// (FUN_021BAD2C), unlock.</summary>
    private IEnumerable<bool> Unaffordable()
    {
        _game.Platform.Sound.PlayEffect(0x78, 2);
        _groupLocked = true;
        _window.Show(0x5D);
        while (!_window.Closed) yield return true;
        Unlock();
    }

    /// <summary>0x0216524C: SE 0x78/0, lock, FUN_02164A58(work, node, 1), unlock.</summary>
    private IEnumerable<bool> OwnedPress(NodeWidget w)
    {
        _game.Platform.Sound.PlayEffect(0x78, 0);
        _groupLocked = true;
        foreach (var f in Announce(w.Data, 1)) yield return f;
        Unlock();
    }

    /// <summary>FUN_02164EBC: SE 0x78/0, lock, window 0x5C; answer ≠ 0 (FUN_021BACFC false) → unlock. Otherwise fade to
    /// white (1, 2) and wait, from white (0, 1) and wait; FUN_021646F4 (save bits, message, name); FUN_02072870(i,
    /// −cost[i]) for the six slots; FUN_02166344 and FUN_02166730 (top rows); the node's 'KOMA' sprite to
    /// FUN_02164140, its 'ROUT' sprite to FUN_021641F8(node, column, 0xB0002A); node prio 0x84000; focus end →
    /// FUN_02164DB0; FUN_02164AEC, FUN_021634D0, FUN_02164B94; the unlock effect +0x68 shown with 0xB0002F at the
    /// node's position, SE 0x78/8, wait for its motion end (vfunc 0x68), hidden, SE 0x78/9; FUN_02164A58(work, node,
    /// 0); unlock.</summary>
    private IEnumerable<bool> Purchase(NodeWidget w)
    {
        var n = w.Data;
        _game.Platform.Sound.PlayEffect(0x78, 0);
        _groupLocked = true;
        _window.Show(0x5C);
        while (!_window.Closed) yield return true;
        if (_window.Answer != 0) { Unlock(); yield break; }
        _game.Fade.Start(FadeKind.ToWhite, 2);
        while (!_game.Fade.Step()) yield return true;
        _game.Fade.Start(FadeKind.FromWhite, 1);
        while (!_game.Fade.Step()) yield return true;
        Data.SetOwned(n);
        for (int i = 0; i < 6; i++) Data.AddBalance(i, -n.Cost[i]);
        InfoUpdate(n);
        InfoBalances();
        SetMotion(w.Icon, IconMotion(n));
        SetMotion(w.Route, RouteMotion(n, 0xB0002A));
        w.HideCostOnBlur = true;
        UpdateDisabled();
        UpdateLinks();
        UpdateCostPanels();
        _unlock.Visible = true;
        SetMotion(_unlock, 0xB0002F);
        _unlock.X = w.X; _unlock.Y = w.Y;
        _game.Platform.Sound.PlayEffect(0x78, 8);
        while (!_unlock.Actor.Ended) yield return true;
        _unlock.Visible = false;
        _game.Platform.Sound.PlayEffect(0x78, 9);
        foreach (var f in Announce(n, 0)) yield return f;
        Unlock();
    }

    /// <summary>FUN_02164A58(work, node, flag): FUN_021646F4 → window func_0x021BAC78(message, name, flag); kind 1
    /// also starts the preview (FUN_02166254); then waits until the window closed.</summary>
    private IEnumerable<bool> Announce(JPowerTreeData.Node n, int flag)
    {
        int? msg = Data.SetOwned(n);
        if (msg is not int id) { _game.Halt($"J Power: node kind {n.Kind} leaves FUN_021646F4's message id unset"); yield break; }
        _window.ShowItem(id, ItemName(n), flag == 1);
        if (n.Kind == 1) StartPreview(n.Target);
        while (!_window.Closed) yield return true;
    }

    /// <summary>The name half of FUN_021646F4 (FUN_0207400C copies, FUN_020741C4 appends): 1 the komatxt name, the
    /// koma's s8 +8 plus 1 as one digit (FUN_02074374(…, 1, 0): a zero digit is not written) and the suffix
    /// 0x021713CC; 2 the komatxt name of FUN_021649CC's koma; 3 the first jgalaxy.bin planet (0x48 bytes, header +0xC
    /// offset, u16 count at +2) with +0x43 = 2 and s16 +0x30 = target, else ""; 4 StageData FUN_02075190 (stage.bin
    /// entry target·8); 5 infoname.bin entry target + 1; 6 the deck name (+0x40 of FUN_02070C84's record); 7
    /// TitleData FUN_0207452C(target); 8 DemoData FUN_0216D4A4 (demo.bin + 4, 0x14 per entry); 9 BgmData
    /// FUN_02075878 (bgm.bin + 4, 0x18); 10 PieceData FUN_0216D360 (piece.bin + 4, 0x60); others "" (0x021713D4).
    /// Each entry's string is at the entry + its own first word.</summary>
    private byte[] ItemName(JPowerTreeData.Node n)
    {
        var a = _game.Platform.Assets;
        int t = n.Target;
        switch (n.Kind)
        {
            case 1:
            {
                var k = _komas.Get(t) ?? Fail<KomaRecord>($"J Power: koma {t} is outside koma.bin");
                var name = new List<byte>(_names.NameBytes(t));
                int v = k.ShapeGroup + 1;
                if (v < 0) { _game.Halt("J Power: negative koma size (FUN_02074374's sign prefix is not exported)"); return []; }
                int d = v % 10;
                var digits = _tables.DigitStrings ?? Fail<byte[][]>("digit strings are missing from jus/arm9tables.json (re-run `jus extract`)");
                if (d != 0) name.AddRange(digits[d]);
                name.AddRange(CString(_tables.ReadOv05(0x021713CCu, 9)!, 0));
                return [.. name];
            }
            case 2:
                return Data.AbilityOwner(t) is int owner ? _names.NameBytes(owner) : [];
            case 3:
            {
                var g = _res.Read("jgalaxy/jgalaxy.bin");
                int count = BinaryPrimitives.ReadUInt16LittleEndian(g.AsSpan(2));
                int planets = BinaryPrimitives.ReadInt32LittleEndian(g.AsSpan(0xC));
                for (int i = 0; i < count; i++)
                {
                    int p = planets + i * 0x48;
                    if (p + 0x48 > g.Length) { _game.Halt("J Power: planet outside jgalaxy.bin"); return []; }
                    if (g[p + 0x43] == 2 && BinaryPrimitives.ReadInt16LittleEndian(g.AsSpan(p + 0x30)) == t) return CString(g, p);
                }
                return [];
            }
            case 4: return Entry(a.Read("bin/stage.bin"), t * 8);
            case 5: return Entry(a.Read("bin/infoname.bin"), (t + 1) * 4);
            case 6:
            {
                var r = new ResourceManager(a); r.Mount("deck/Deck.aar");
                return CString(r.Read($"deck/{_tables.DeckFolders[1]}/{t % 1000:D3}.bin"), 0x40);
            }
            case 7: return Entry(a.Read("bin/title.bin"), t * 4);
            case 8: return Entry(a.Read("bin/demo.bin"), 4 + t * 0x14);
            case 9: return Entry(a.Read("bin/bgm.bin"), 4 + t * 0x18);
            case 10: return Entry(a.Read("bin/piece.bin"), 4 + t * 0x60);
            default: return [];
        }
    }

    private byte[] Entry(byte[] file, int entry)
    {
        if (entry < 0 || entry + 4 > file.Length) { _game.Halt($"J Power: name entry +0x{entry:X} is outside its file"); return []; }
        int o = entry + BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(entry));
        if (o < 0 || o >= file.Length) { _game.Halt($"J Power: name at +0x{o:X} is outside its file"); return []; }
        return CString(file, o);
    }

    private static byte[] CString(byte[] b, int start)
    {
        int e = Array.IndexOf(b, (byte)0, start);
        return b[start..(e < 0 ? b.Length : e)];
    }

    // ---------------------------------------------------------------- JPowerInfo (top)

    /// <summary>JPowerInfo_Create's objects: the heading 0xB20000 (prio 0xA1) at 0x02171430 on node +8's draw list
    /// (not parented); 0xB20001 (0xA2) at 0x02171454, 8 px lower when the title is split; the series icon 0xA00FFF +
    /// series (bank 0xA01000, 0xA4) and 0xB20024 (0xA5) at 0x02171448 (8 px higher when split) moved left by
    /// len(first line)·12/2 and 10 px; the "not enough" marker 0xB20002 (0xA2, +0x20) at 0x02171460; balances: 6 rows
    /// of 5 digits 0xB20003 (0xA3) from 0x0217146C − 15 px, 6 px per digit, 10 px between rows; the remaining rows
    /// 0xB20018 from 0x02171478 alike; texts FUN_021667CC (jskfont, width w + 1, palette 0, centred, prio 0xA1000):
    /// the title at 0x02171484 (width 0xA0; split: 8 px higher, the second line at +(8, 16) with width 0x90), the root
    /// koma's name (FUN_0214E030) at 0x02171490 (width 0x90, 8 px lower when split). The title split FUN_02166934 uses
    /// the byte table 0x0216D760[series − 1]: n ≠ 0 → the first n two-byte characters, then the rest
    /// (FUN_02074178).</summary>
    private void BuildInfo()
    {
        var heading = AddTop(0xB20000, _top, 0xA1, 0, 0, false);
        (heading.X, heading.Y) = Vec(0x02171430u);
        var (first, second) = SplitTitle(_root.Series - 1);
        bool split = second is not null;
        var sub = Vec(0x02171454u);
        AddTop(0xB20001, _top, 0xA2, sub.X, sub.Y + (split ? 8 : 0), true);
        var pos = Vec(0x02171448u);
        if (split) pos.Y -= 8;
        pos.X -= first.Length / 2 * 12 / 2;                                  // FUN_02074294: bytes / 2
        pos.X -= 10;
        AddTop(0xA00FFF + _root.Series, _series, 0xA4, pos.X, pos.Y, true);
        AddTop(0xB20024, _top, 0xA5, pos.X, pos.Y, true);
        var m = Vec(0x02171460u);
        _marker = AddTop(0xB20002, _top, 0xA2, m.X, m.Y, true);
        var b = Vec(0x0217146Cu);
        var r = Vec(0x02171478u);
        for (int s = 0; s < 6; s++)
        {
            _balanceDigits[s] = [.. Enumerable.Range(0, 5).Select(k => AddTop(0xB20003, _top, 0xA3, b.X - 15 + s * 34 + k * 6, b.Y, true))];
            _rowDigits[s] = [.. Enumerable.Range(0, 5).Select(k => AddTop(0xB20018, _top, 0xA3, r.X - 15 + s * 34 + k * 6, r.Y, true))];
        }
        InfoBalances();
        var tp = Vec(0x02171484u);
        if (split)
        {
            AddText(first, tp.X, tp.Y - 8, 0xA0);
            AddText(second!, tp.X + 8, tp.Y + 8, 0x90);
        }
        else AddText(first, tp.X, tp.Y, 0xA0);
        var np = Vec(0x02171490u);
        AddText(_names.NameBytes(_root.Id), np.X, np.Y + (split ? 8 : 0), 0x90);
        InfoReset();                                                         // FUN_02166650 after JPowerInfo_Create
    }

    private (byte[] First, byte[]? Second) SplitTitle(int series)
    {
        var splitTable = _tables.ReadOv05(0x0216D760u + (uint)series, 1)
            ?? Fail<byte[]>($"J Power: series {series + 1}: 0x{0x0216D760 + series:X8} is not in jus/arm9tables.json");
        var titles = _game.Platform.Assets.Read("bin/title.bin");
        byte[] title = Entry(titles, series * 4);                            // FUN_0207452C(TitleData, series − 1)
        int n = splitTable[0];
        if (n == 0) return (title, null);
        if (2 * n > title.Length) { _game.Halt($"J Power: title split {n} is past the end of series {series + 1}'s title"); return (title, null); }
        return (title[..(2 * n)], title[(2 * n)..]);
    }

    private void AddText(byte[] text, int x, int y, int width)
    {
        var canvas = new TextCanvas(_font, width + 1, 16) { Alignment = 2, PaletteIndex = 0 };
        canvas.Print(text);
        var t = _infoNode.Add(new TextWidget(canvas) { DrawPrio = 0xA1000 });
        t.SetPixelPosition(x, y);
        _texts.Add(t);
    }

    /// <summary>FUN_02166730: the six balances (FUN_0207281C) in 5 digits 0xB20003, step 6, centred on 0x0217146C
    /// + slot·34.</summary>
    private void InfoBalances()
    {
        var b = Vec(0x0217146Cu);
        for (int s = 0; s < 6; s++) Digits(Data.Balance(s), _balanceDigits[s], 0xB20003, b.X + s * 34, b.Y, 6);
    }

    /// <summary>FUN_02166650: the marker hidden; every remaining row shows 0xB20022 in its middle digit at the row
    /// position (0x02171478 + slot·34).</summary>
    private void InfoReset()
    {
        _marker.Visible = false;
        for (int s = 0; s < 6; s++) RowSpecial(s, 0xB20022);
    }

    private void RowSpecial(int s, int motion)
    {
        var r = Vec(0x02171478u);
        foreach (var d in _rowDigits[s]) d.Visible = false;
        var mid = _rowDigits[s][2];
        SetMotion(mid, motion);
        mid.Visible = true;
        mid.X = r.X + s * 34; mid.Y = r.Y;
    }

    /// <summary>FUN_02166344(info, node): owned → as <see cref="InfoReset"/>; affordable (FUN_02164458) → marker
    /// hidden, each slot 0xB20022 when the remainder equals the balance, else the remainder in 0xB20018 digits;
    /// not affordable → marker shown, each slot 0xB20017 when its shortage is 0, else the shortage in 0xB2000D
    /// digits.</summary>
    private void InfoUpdate(JPowerTreeData.Node n)
    {
        if (Data.Owned(n)) { InfoReset(); return; }
        var r = Vec(0x02171478u);
        var v = new int[6];
        bool ok = Data.CostCheck(n, v);
        _marker.Visible = !ok;
        for (int s = 0; s < 6; s++)
        {
            if (ok && v[s] == Data.Balance(s)) RowSpecial(s, 0xB20022);
            else if (!ok && v[s] == 0) RowSpecial(s, 0xB20017);
            else Digits(v[s], _rowDigits[s], ok ? 0xB20018 : 0xB2000D, r.X + s * 34, r.Y, 6);
        }
    }

    /// <summary>FUN_02166254(info, koma, window): the preview deck gets the koma (FUN_02076C18 / FUN_020769CC /
    /// FUN_0207907C), node +0xC binds motion 1 and restarts, and the info task FUN_021662D8 starts: once the window's
    /// +0xA6 is set (func_0x021BACEC) it plays motion 2 (FUN_0216630C) and pauses.</summary>
    private void StartPreview(int koma)
    {
        _previewId = koma;
        _previewNode.DynamicMotions!.Bind(1);
        _previewNode.DynamicMotions.Restart();
        _previewTask = true;
    }

    private void UpdateInfoTask()
    {
        if (!_previewTask || !_window.Decided) return;
        _previewNode.DynamicMotions!.Bind(2);
        _previewNode.DynamicMotions.Restart();
        _previewTask = false;
    }

    // ---------------------------------------------------------------- frame

    public void Update()
    {
        try { UpdateFrame(); }
        catch (HaltedException) { }                                          // the game is halted (Fail)
    }

    private void UpdateFrame()
    {
        if (Finished) return;
        _frame++;
        if (_exiting)
        {
            if (_game.Fade.Step())                                           // the exit task 0x0216325C
            {
                AlWidgetState.InputLockAll = false;                          // 0x021B65CC
                _game.Platform.Sound.ReleaseSceneSoundData();                // FUN_020735E4
                Finished = true;                                             // the director's exit 0x0206E5D0 uses Next
                return;
            }
        }
        else if (_fadeIn && _game.Fade.Step())                               // task 0x02163200
        {
            _fadeIn = false;
            SetFocus(RootWidget);
            _skinFocus = RootWidget;
            AlWidgetState.InputLockAll = false;
        }
        HandleInput();
        if (_handler is not null) StepHandler();
        else UpdateWidgets();
        _window.Update();
        UpdateInfoTask();
        foreach (var w in new[] { _rootNode, _bottomScroll, _infoNode, _previewNode, _topScroll }) w.Tick();
        foreach (var o in _bottomObjs) o.Actor.Update();
        foreach (var o in _topObjs) o.Actor.Update();
        foreach (var g in _cursorGlow) g.Update();
        // FUN_02163900: SE 0x78/3 when the skin had another widget (+0x9C) before and input is not locked
        if (_focus != _skinFocus)
        {
            if (_skinFocus is not null && _focus is not null && !Locked) _game.Platform.Sound.PlayEffect(0x78, 3);
            _skinFocus = _focus;
        }
        _cursor.Visible = _focus is not null;
        Draw();
    }

    private void DrawObjs(List<Obj> objs, IScreen screen)
    {
        foreach (var o in objs.Where(o => o.Visible && o.ParentVisible()).OrderByDescending(o => o.Prio).ThenBy(o => o.Seq))
        {
            var (px, py) = o.Parent();
            o.Actor.X = px + o.X; o.Actor.Y = py + o.Y;
            o.Actor.Draw(screen);
        }
    }

    private void DrawKoma(int id, IScreen screen, int x, int y, bool root)
    {
        var k = _komas.Get(id) ?? Fail<KomaRecord>($"J Power: koma {id} is outside koma.bin");
        if (!_artCache.TryGetValue(id, out var art))
        {
            var raw = _komaResources.Read(ComicDeckDisp.ArtPath(k, i => _tables.SeriesCodes[i]));
            art = (new DstxBank(raw), raw);
            _artCache.Add(id, art);
        }
        var shape = _shapes.For(k).Cells;
        int first = Array.FindIndex(shape, c => c != 0);
        int ox = root ? x - first % 5 * 48 : x, oy = root ? y - first / 5 * 48 : y;
        int part = 0;
        for (int i = 0; i < shape.Length && part < art.Bank.Blocks.Count && (!root || part < 8); i++)
            if (shape[i] != 0)
            {
                DstxBgBlock.Draw(screen, art.Bank, part, DstxBgBlock.ReadEntry(art.Raw, part), ox + i % 5 * 48, oy + i / 5 * 48, art.Bank.Texture.Palette);
                part++;
            }
    }

    private void Draw()
    {
        var p = _game.Platform;
        var b = p.BottomScreen;
        _bottomBg.ScrollX = -(_bottomScroll.X >> 12); _bottomBg.ScrollY = -(_bottomScroll.Y >> 12);
        _bottomBg.Draw(b);
        _jp.DrawAt(b, 0, _rootNode.Y >> 12);
        DrawObjs(_bottomObjs, b);
        _window.Draw(b);

        var t = p.TopScreen;
        _topBg.ScrollX = -(_topScroll.X >> 12); _topBg.ScrollY = -(_topScroll.Y >> 12);
        _topBg.Draw(t);
        var (ix, iy) = InfoOffset();
        _jpTop.DrawAt(t, ix, iy);
        DrawObjs(_topObjs, t);
        foreach (var tw in _texts) tw.Draw(t);
        int px = PreviewOffset;
        bool preview = px > -256 && px < 256;
        if (preview) _deckBase.DrawAt(t, px, 0);
        var kp = Vec(0x0217143Cu);                                           // FUN_0214CF50 first cell, then relative
        DrawKoma(_root.Id, t, ix + kp.X, iy + kp.Y, true);
        if (preview && _previewId >= 0) DrawKoma(_previewId, t, px + ComicDeckDisp.OffsetX, ComicDeckDisp.OffsetY, false);
    }
}
