using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov00;

/// <summary>
/// Ending part 0, EndingPiece.cpp (overlay 0): one page per series the player has koma of (EndingPiece_Create 0x0215B084,
/// work 0x1E4 bytes; show FUN_0215B8B8, start FUN_0215BDA0, end FUN_0215BEB4).
///
/// <para><b>Pages.</b> ending/TitleOrder.bin: records of 0x58 bytes {u32 series, 3 × 0x1C-byte Shift-JIS lines} up to series 0;
/// kept are those whose bit is set in the save's koma series (0x020B0B9C = save +0x8E4).</para>
///
/// <para><b>Four panels</b> (+0x44 A, +0xA0 B, +0xFC C, +0x158 D; 0x5C bytes each). A and B are on display 0x0203B3E4 (main
/// engine) / 0x0203B3F4 (sub engine), C and D the other way round, and C always shows A's page and D shows B's: the odd pages
/// show A and B with the main engine on the top screen (FUN_02043264(0)), the even ones C and D with it on the bottom
/// (FUN_02043264(1)). So the page's character always is on the main engine, whose 3D layer has its effects: with the picture on
/// the top screen on odd pages, on the bottom one on even pages.
/// <list type="bullet">
/// <item>Panel create FUN_0215C04C (A, C) and FUN_0215C35C (B, D): the picture frame (motion 0xA03000 / 0xA03001, priority 0xAF) at
/// (−128, 96) / (384, 96), a sign (0xA03002 / 0xA03003, 0x83) and one icon per page (0xA01000 + 2·(series − 1) + side, 0xAE − i)
/// 48 pixels apart at y = 180, which run to the left / right (tasks 0x0215DFE8 / 0x0215E0C8: past the edge they go back by 48
/// pixels per page). All of A and C run at A's speed (+0x68), all of B and D at B's (+0xC4).</item>
/// <item>Contents FUN_0215C628 (text lines, at (64, 72) for one, (64, 60 / 84) for two, (64, 102 / 120 / 138) for three: static
/// initializer 0x02160988) and FUN_0215C7D8, a frame later by the task 0x0215C7A8: the picture ending/illust_NN.aar on the
/// frame, the title demo/CODE_title on BG3 of the other engine (centre (128, 96) at (128, 72)), and for A and D the
/// character (<see cref="Demo"/>).</item>
/// </list></para>
///
/// <para><b>Course</b> (root task): 0x0215CBBC until the left sign has run out (3.6 pixels per frame, then 1.1), 0x0215CC6C the
/// same for the right one, then A's frame slides in ('D2', 30 frames). 0x0215CE88 / 0x0215D020: text and character appear, one
/// engine frame, screens set. 0x0215D20C / 0x0215D2E4: 16 frames, the character moves, the other pair gets the next page.
/// 0x0215D3BC / 0x0215D488: until frame 44, then the title comes out of white in place of the text (fader 0x0214BD60, kind
/// 0xD on BG3). 0x0215D554 / 0x0215D594: until it is there. 0x0215D5D4 / 0x0215D64C: until frame 121, then the title (kind
/// 0xE) and the character go to white. 0x0215D8B8 / 0x0215DB1C: when that is done the frame leaves and the next one comes, or
/// after the last page 0x0215DF38 waits for the frames and asks for the staff roll (FUN_0214EC4C(owner, 1)).</para>
///
/// <para>The tasks 0x0215CDB8, 0x0215D1B4, 0x0215D6C4, 0x0215D740 and 0x0215DD68 are never reached: 0x0215CC6C sets the first of
/// them and replaces it by 0x0215CE88 in the same call. DAT_020A10A8 = 0xC00 while the part runs is not identified.</para>
/// </summary>
public sealed class EndingPiece
{
    private const int RecordSize = 0x58, LineSize = 0x1C, Fast = 0x3999, Slow = 0x1199;
    private const int MainObj = 0, SubObj = 1, Main3D = 2;

    /// <summary>A panel; the offsets are those in the original's 0x5C-byte block.</summary>
    private sealed class Panel
    {
        public required bool Right;                         // +0x59: the pages that come from the right
        public required bool MainEngine;                    // +0x50: the display of its sprites
        public required Widget Group;                       // +0x00
        public required SpriteWidget Frame;                 // +0x0C
        public required SpriteWidget Sign;                  // +0x14
        public required SpriteWidget[] Icons;
        public required TextWidget[] Lines;                 // +0x18
        public bool SignRuns = true;
        public TileBackground? Title;                       // +0x04
        public bool TitleShown;
        public SpriteWidget? Picture;                       // +0x10
        public Demo? Character;                             // +0x28 (A and D, +0x5A)
        public byte[]? Record;                              // +0x4C
        public bool Pending;                                // +0x58
        public Tween? Move;                                 // the 'IPMV' "Position" controller of +0x0C
    }

    private readonly JusGame _game;
    private readonly ResourceManager _res;
    private readonly DstxBank _frameBank;
    private readonly AlmtMotionSet _frameMotions;
    private readonly TileBackground _infoMain, _infoSub, _back0, _back1;
    private readonly Widget _infoNode = new();
    private readonly Stage _stage = new();
    private readonly ResultScreenCompositor _compositor = new();
    private readonly CharaDisplay _effects;                 // CommonEffect_Init(+0x04)
    private readonly LayerFade _titleFade = new();          // 0x0214BD60
    private readonly List<byte[]> _pages = [];              // +0x40, +0x1B4, +0x1B8
    private readonly Panel _a, _b, _c, _d;
    private Action _task;
    private bool _running, _extraFrame;
    private bool _swapped;                                  // FUN_02043264
    private int _next;                                      // +0x1B5
    private int _counter;                                   // +0x1B6
    private int _speedLeft, _speedRight;                    // +0x68, +0xC4

    /// <summary>Set when the part asks the scene for part 1 (FUN_0214EC4C(owner, 1)).</summary>
    public bool RequestStaffRoll { get; private set; }
    public int SeriesCount => _pages.Count;
    /// <summary>The series whose page is on the screens, 0 while there is none.</summary>
    public int CurrentSeries => (_swapped ? _d : _a).Record is { } r && _task != WaitLeftSign && _task != WaitRightSign ? Series(r) : 0;
    public string TaskName => _task.Method.Name;
    public bool ScreensSwapped => _swapped;
    public bool TitleShown => (_swapped ? _d : _a).TitleShown;
    public bool TextShown => (_swapped ? _d : _a).Lines[0].Visible;
    /// <summary>The page's character: a battle character's index, or −1 for one of the ending's own, null for none.</summary>
    public int? Character => (_swapped ? _d : _a).Character?.Index;

    public EndingPiece(JusGame game)
    {
        _game = game;
        _res = new ResourceManager(game.Platform.Assets);
        _res.Mount("ending/ending.aar");
        _res.Mount("chr/ChrArc.aar");
        _res.Mount("demo/demo.aar");
        _res.Mount("ending/window_00.aar");
        _res.Mount("ending/sakuhin_chr.aar");
        byte[] order = _res.Read("ending/TitleOrder.bin");
        byte[] save = game.Globals.Save.Image.Data;
        for (int o = 0; o + RecordSize <= order.Length; o += RecordSize)
        {
            int id = BinaryPrimitives.ReadInt32LittleEndian(order.AsSpan(o));
            if (id == 0) break;
            if ((save[0x8E4 + id / 8] & 1 << id % 8) != 0) _pages.Add(order.AsSpan(o, RecordSize).ToArray());
        }
        // main: BG2 bg_00 (+0x24) or bg_01 (+0x3C); sub: bg_01 (+0x34) or bg_00 (+0x2C); BG1 info/bg on both (+0x28, +0x38), which
        // run from (0, 0) to (256, −256) in 0x400 frames
        _infoMain = Bg("info/bg.dig", "info/bg.atm");
        _infoSub = Bg("info/bg.dig", "info/bg.atm");
        _back0 = Bg("ending/bg.dig", "ending/bg_00.atm");
        _back1 = Bg("ending/bg.dig", "ending/bg_01.atm");
        _infoNode.Attach(Tween.Position(_infoNode, 0x100000, unchecked((int)0xFFF00000), 0x400, Tween.FlagWrap, repeat: true));

        _frameBank = new DstxBank(_res.Read(0xA03000, (byte)'@'));
        _frameMotions = new AlmtMotionSet(_res.Read(0xA03000, (byte)'A'));
        var font = AlftFont.Load(game.Platform.Assets, "font/jskfont.aft");
        _a = Create(right: false, mainEngine: true, font);
        _b = Create(right: true, mainEngine: false, font);
        _c = Create(right: false, mainEngine: false, font);
        _d = Create(right: true, mainEngine: true, font);
        _effects = new CharaDisplay(game, _res, _stage.Root);
        _task = WaitLeftSign;
    }

    private static int Series(byte[] record) => BinaryPrimitives.ReadInt32LittleEndian(record);

    private TileBackground Bg(string dig, string atm) => new(DsigImage.Load(_res, dig), AltmMap.Load(_res, atm));

    /// <summary>FUN_0215C04C (left) / FUN_0215C35C (right), and the text nodes of EndingPiece_Create (FUN_0214EEF8: jskfont, width
    /// 0x79, centred, priority 0x60; palette 8 for A and C, 2 for B and D).</summary>
    private Panel Create(bool right, bool mainEngine, AlftFont font)
    {
        int side = right ? 1 : 0, obj = mainEngine ? MainObj : SubObj;
        var group = _stage.Add(new Widget { Visible = false });
        SpriteWidget Sprite(DstxBank bank, AlmtMotionSet motions, int motion, int prio, int x, int y)
        {
            var w = group.Add(new SpriteWidget(bank, motions, motion) { Layer = obj, DrawPrio = prio });
            w.SetPixelPosition(x, y);
            return w;
        }
        var frame = Sprite(_frameBank, _frameMotions, 0xA03000 + side, 0xAF000, right ? 0x180 : -0x80, 0x60);
        var sign = Sprite(_frameBank, _frameMotions, 0xA03002 + side, 0x83000, right ? -0x28 : 0x128, 0xB4);
        var icons = new SpriteWidget[_pages.Count];
        var banks = new Dictionary<int, (DstxBank, AlmtMotionSet)>();
        for (int i = 0; i < icons.Length; i++)
        {
            int s = Series(_pages[i]) - 1, bank = (s - s % 14) * 2 + 0xA01000;
            if (!banks.TryGetValue(bank, out var b))
                banks[bank] = b = (new DstxBank(_res.Read(bank, (byte)'@')), new AlmtMotionSet(_res.Read(bank, (byte)'A')));
            icons[i] = Sprite(b.Item1, b.Item2, 0xA01000 + s * 2 + side, (0xAE - i) << 12, right ? -0x28 - (i + 1) * 0x30 : 0x128 + (i + 1) * 0x30, 0xB4);
            icons[i].Visible = false;
        }
        var lines = new TextWidget[3];
        for (int i = 0; i < 3; i++)
            lines[i] = group.Add(new TextWidget(new TextCanvas(font, 0x79, font.CellHeight) { Alignment = 2, PaletteIndex = right ? 2 : 8 })
                { Layer = mainEngine ? SubObj : MainObj, DrawPrio = 0x60000, Visible = false });
        return new Panel { Right = right, MainEngine = mainEngine, Group = group, Frame = frame, Sign = sign, Icons = icons, Lines = lines };
    }

    /// <summary>FUN_0215BDA0.</summary>
    public void Start()
    {
        _a.Group.Visible = _b.Group.Visible = true;
        Assign(_a);
        _next--;
        Assign(_c);
        _running = true;
        _speedLeft = Fast;
        _c.Group.Visible = _d.Group.Visible = false;
    }

    /// <summary>A whole frame of this part alone; <see cref="EndingScene"/> runs its own task between the two halves.</summary>
    public void Update()
    {
        RunTasks();
        StepControllers();
    }

    /// <summary>The tasks, all with the default priority 0x80000, the last one added first (FUN_0201CCA0): the contents
    /// (0x0215C7A8, woken last, 0x0215BE64), the root task, then the panels' runs (never asleep).</summary>
    public void RunTasks()
    {
        foreach (var p in (Panel[])[_a, _c, _b, _d])
            if (_running && p.Pending) LoadPage(p);
        if (_extraFrame) _extraFrame = false;
        else if (_running) _task();
        foreach (var p in Panels) Run(p);
    }

    /// <summary>The "Position" controllers and the characters' motions (0xC0000 in the list the task 0x02012AB8 runs at 0xA0000),
    /// after every task of this part.</summary>
    public void StepControllers()
    {
        foreach (var t in _infoNode.Controllers) t.Step();
        foreach (var p in Panels) p.Move?.Step();
        _effects.Update();
        foreach (var p in Panels) p.Character?.Update();
    }

    private Panel[] Panels => [_a, _b, _c, _d];

    /// <summary>0x0215DFE8 / 0x0215E0C8 on the sign and the icons.</summary>
    private void Run(Panel p)
    {
        if (p.SignRuns) RunNode(p, p.Sign);
        foreach (var icon in p.Icons) RunNode(p, icon);
    }

    private void RunNode(Panel p, Widget w)
    {
        if (!p.Right)
        {
            if (w.X < -0x18000) { w.X += _pages.Count * 0x30000; w.Visible = false; }
            else if (w.X < 0x128000) w.Visible = true;
            w.X -= _speedLeft;
        }
        else
        {
            if (w.X > 0x118000) { w.X -= _pages.Count * 0x30000; w.Visible = false; }
            else if (w.X > -0x28000) w.Visible = true;
            w.X += _speedRight;
        }
    }

    private static void StopSign(Panel p) { p.Sign.Visible = false; p.SignRuns = false; }

    /// <summary>FUN_0215C628: the next page's lines, or nothing after the last page.</summary>
    private void Assign(Panel p)
    {
        Clear(p);
        p.Record = null;
        foreach (var l in p.Lines) l.Canvas.Clear();                                       // FUN_0215C77C
        if (_next < _pages.Count)
        {
            var record = p.Record = _pages[_next];
            p.Pending = true;
            int n = 0;
            for (int i = 0; i < 3; i++)
            {
                var line = record.AsSpan(4 + i * LineSize, LineSize);
                int end = line.IndexOf((byte)0);
                if (end >= 0) line = line[..end];
                p.Lines[i].Canvas.Print(line);
                if (line.Length != 0) n++;
            }
            for (int i = 0; i < 3; i++)
            {
                (p.Lines[i].X, p.Lines[i].Y) = (n, i) switch                                // 0x02161758 + (n − 1)·0x24 + i·0xC
                {
                    (1, 0) => (0x40000, 0x48000),
                    (2, 0) => (0x40000, 0x3C000), (2, 1) => (0x40000, 0x54000),
                    (3, _) => (0x40000, 0x66000 + i * 0x12000),
                    _ => (0, 0),
                };
            }
        }
        else p.Frame.Visible = false;
        _next++;
    }

    /// <summary>FUN_0215CB48.</summary>
    private void Clear(Panel p)
    {
        p.Picture?.Destroy();
        p.Picture = null;
        p.Title = null;
        p.TitleShown = false;
        p.Character?.Destroy();
        p.Character = null;
    }

    /// <summary>FUN_0215C7D8.</summary>
    private void LoadPage(Panel p)
    {
        p.Pending = false;
        int series = Series(p.Record!), s = series - 1, side = p.Right ? 1 : 0, bank = 0xA00000 + (s - s % 3) * 2;
        var illust = new ResourceManager(_game.Platform.Assets);
        illust.Mount("ending/ending.aar");
        illust.Mount($"ending/illust_{s / 3:D2}.aar");
        p.Picture = p.Frame.Add(new SpriteWidget(new DstxBank(illust.Read(bank, (byte)'@')), new AlmtMotionSet(illust.Read(bank, (byte)'A')),
            0xA00000 + s * 2 + side) { Layer = p.MainEngine ? MainObj : SubObj, DrawPrio = 0xB0000 });
        string code = _game.Tables!.SeriesCodes[series]!;                                  // 0x0209E840
        p.Title = Bg($"demo/{code}_title.dig", $"demo/{code}_title.atm");
        if (p.MainEngine) p.Character = Demo.Create(_game, _res, _effects, p.Group, series, code, p.Right);
    }

    /// <summary>FUN_02013C48 on the frame's 'IPMV' controller ('D2', 30 frames, flags 3): from where it is.</summary>
    private static void Slide(Panel p, int toX) =>
        p.Move = Tween.Position(p.Frame, toX << 12, 0x60000, 0x1E, 3, repeat: false, LinearInterpolator.Quadratic);

    private static bool Slid(Panel p) => p.Move is not { Running: true };

    /// <summary>0x0215CBBC.</summary>
    private void WaitLeftSign()
    {
        if (_a.Sign.X >= -0x18000) return;
        _task = WaitRightSign;
        StopSign(_a);
        StopSign(_c);
        _speedLeft = Slow;
        _speedRight = Fast;
    }

    /// <summary>0x0215CC6C.</summary>
    private void WaitRightSign()
    {
        if (_b.Sign.X <= 0x118000) return;
        StopSign(_b);
        StopSign(_d);
        _speedRight = Slow;
        Slide(_a, 0x80);
        Slide(_c, 0x80);
        _task = ShowPage;
    }

    /// <summary>The panel whose page is next on (or on) the screens with its twin on the other engine.</summary>
    private (Panel Shown, Panel Twin) Now => _left ? (_a, _c) : (_d, _b);
    private (Panel Shown, Panel Twin) Other => _left ? (_d, _b) : (_a, _c);
    private bool _left = true;

    /// <summary>0x0215CE88 (A, C) / 0x0215D020 (B, D).</summary>
    private void ShowPage()
    {
        if (!Slid(Now.Shown)) return;
        _task = StartCharacter;
        foreach (var l in Now.Shown.Lines.Concat(Now.Twin.Lines)) l.Visible = true;
        Now.Shown.Character?.Show();                                                         // FUN_0214F5A8
        _a.Group.Visible = _b.Group.Visible = _left;
        _c.Group.Visible = _d.Group.Visible = !_left;
        _extraFrame = true;                                                                  // (*DAT_020A0E18)()
        _swapped = !_left;                                                                   // FUN_02043264
        if (_left) _titleFade.Start(0xD, 2, 8);
        else _counter = 0;
    }

    /// <summary>0x0215D20C / 0x0215D2E4.</summary>
    private void StartCharacter()
    {
        if (++_counter <= 0xF) return;
        _task = ShowTitle;
        Now.Shown.Character?.Play();                                                         // FUN_0214F7A4
        Assign(Other.Twin);
        _next--;
        Assign(Other.Shown);
        _counter = 0;
    }

    /// <summary>0x0215D3BC / 0x0215D488.</summary>
    private void ShowTitle()
    {
        if (++_counter < 0x2C) return;
        _task = WaitTitle;
        foreach (var l in Now.Shown.Lines.Concat(Now.Twin.Lines)) l.Visible = false;
        _titleFade.Start(0xD, 2, 8);
        Now.Shown.TitleShown = Now.Twin.TitleShown = true;
    }

    /// <summary>0x0215D554 / 0x0215D594.</summary>
    private void WaitTitle()
    {
        _counter++;
        if (_titleFade.Step()) _task = HoldPage;                                             // FUN_02073868
    }

    /// <summary>0x0215D5D4 / 0x0215D64C.</summary>
    private void HoldPage()
    {
        Now.Shown.Character?.Loop();                                                         // FUN_0214F8E0
        if (++_counter < 0x79) return;
        _counter = 0;
        _titleFade.Start(0xE, 2, 8);
        Now.Shown.Character?.FadeOut();                                                      // FUN_0214FA3C
        _task = LeavePage;
    }

    /// <summary>0x0215D8B8 / 0x0215DB1C.</summary>
    private void LeavePage()
    {
        if (!_titleFade.Step()) return;
        foreach (var l in Now.Shown.Lines.Concat(Now.Twin.Lines)) l.Visible = false;
        Now.Shown.TitleShown = Now.Twin.TitleShown = false;
        Now.Shown.Character?.Hide();                                                         // FUN_0214FADC
        int outX = _left ? 0x180 : -0x80;
        Slide(Now.Shown, outX);
        Slide(Now.Twin, outX);
        if (_pages.Count < _next)
        {
            _task = WaitEnd;
            return;
        }
        foreach (var p in new[] { Other.Shown, Other.Twin })
        {
            p.Frame.X = outX << 12;                                                          // FUN_0215DAFC
            Slide(p, 0x80);
        }
        _left = !_left;
        _task = ShowPage;
    }

    /// <summary>0x0215DF38.</summary>
    private void WaitEnd()
    {
        if (!Slid(_a) || !Slid(_b)) return;
        RequestStaffRoll = true;
        _running = false;
    }

    /// <summary>FUN_0215BEB4: everything hidden, FUN_02043264(0), no brightness.</summary>
    public void End()
    {
        _running = false;
        foreach (var p in Panels) { p.Group.Visible = false; Clear(p); }
        _swapped = false;
        _titleFade.Reset();
    }

    public void Draw(IScreen top, IScreen bottom)
    {
        _infoMain.ScrollX = _infoSub.ScrollX = -(_infoNode.X / 0x1000);
        _infoMain.ScrollY = _infoSub.ScrollY = -(_infoNode.Y / 0x1000);
        // BG1 info/bg 3, BG2 2, BG3 the title 0, BG0 1 (main engine: the 3D layer)
        var (main, sub) = _swapped ? (bottom, top) : (top, bottom);
        _compositor.Compose(main, 1,
        [
            new(1, 3, s => _infoMain.Draw(s)),
            new(2, 2, s => (_swapped ? _back1 : _back0).DrawOver(s)),
            new(3, 0, s => { DrawTitle(_b, s); DrawTitle(_c, s); }),
        ], _stage, MainObj, Main3D, default, _effects);
        _compositor.Compose(sub, 1,
        [
            new(1, 3, s => _infoSub.Draw(s)),
            new(2, 2, s => (_swapped ? _back0 : _back1).DrawOver(s)),
            new(3, 0, s =>
            {
                DrawTitle(_a, s);
                DrawTitle(_d, s);
                LayerFade.Shade(s, _titleFade.Sub.Value);
            }),
        ], _stage, SubObj, -1, default);
    }

    /// <summary>Position (128, 72), centre (128, 96) (vfunc 0x124), under the group's node.</summary>
    private static void DrawTitle(Panel p, IScreen s)
    {
        if (p.TitleShown && p.Group.Visible) p.Title?.DrawAt(s, 0, -24);
    }

    /// <summary>
    /// The character of a page (EndingDemo's 0x20-byte block): FUN_0214EFAC with display 0x0203B3E4. The series' first battle
    /// character (table 0x020924B0, bits 14–19 of the second word; 37 → 38 and 66 → 67, 0x0215FF5C) shows its motion 0x19; a series
    /// without one has its own pictures, ending/CODE.aar (0xA04000 + 16·series) and ending/CODE_e.aar in front of it on the 3D
    /// layer (0xA05000 + 16·series, two of them), which repeat. All of them stand at (128, 112) in the panel's group.
    /// They come out of white and go back to it in 16 frames (CommonPaletteAnime kinds 9 and 8 on every colour but the first).
    /// </summary>
    private sealed class Demo
    {
        private readonly CharaDisplay _display;
        private readonly Widget _node;                                       // CharaData +8 or +0xC
        private readonly Ov06CharaSprite? _chara;                            // +0x00
        private readonly int _base;
        private readonly SpriteActor[] _sprites = [];                        // +0x0C, +0x10, +0x14
        private readonly Widget[] _nodes;
        private readonly DsigImage _image;
        private PaletteAnimation? _palette;                                  // +0x18
        private bool _playing;

        public int Index { get; }

        public static Demo? Create(JusGame game, ResourceManager res, CharaDisplay display, Widget group, int series, string code, bool right)
        {
            var names = game.Tables!.BattleCharaNames ?? [];
            int index = Array.FindIndex(names, n => (n.Base >> 14 & 0x3F) == series);
            index = index switch { 37 => 38, 66 => 67, _ => index };
            if (index >= 0)
            {
                var sprite = ResultMissionPanel.LoadChara(game, res, index, "ending", out int id, out var motions, archives: false);
                if (sprite is null) return null;
                sprite.SetFacing(right, CharaDisplay.FacingSwap(game, index));                // FUN_0207506C
                return new Demo(display, group, index, sprite, motions!, id);
            }
            var own = new ResourceManager(game.Platform.Assets);
            own.Mount("ending/ending.aar");
            own.Mount($"ending/{code}.aar");
            own.Mount($"ending/{code}_e.aar");
            return new Demo(display, group, own, 0xA04000 + series * 0x10, 0xA05000 + series * 0x10, right ? 1 : 0);
        }

        private Demo(CharaDisplay display, Widget group, int index, Ov06CharaSprite sprite, AlmtMotionSet motions, int id)
        {
            _display = display;
            Index = index;
            _chara = sprite;
            _base = id;
            _image = sprite.Bank.Texture;
            _node = group.Add(new CustomWidget((w, screen) =>
            {
                var (x, y) = w.WorldPosition;
                sprite.Draw(screen, x >> 12, y >> 12);
            }) { Layer = MainObj, DrawPrio = 0x83000, Visible = false });
            _node.SetPixelPosition(0x80, 0x70);
            _nodes = [_node];
            display.Add(sprite, motions, id, _node);
        }

        private Demo(CharaDisplay display, Widget group, ResourceManager own, int chara, int effects, int side)
        {
            _display = display;
            Index = -1;
            SpriteActor Actor(int bank, int motion)
                => new(new DstxBank(own.Read(bank, (byte)'@')), new AlmtMotionSet(own.Read(bank, (byte)'A')), motion);
            Widget Node(SpriteActor actor, int layer, int prio)
            {
                var n = group.Add(new CustomWidget((w, screen) =>
                {
                    var (x, y) = w.WorldPosition;
                    (actor.X, actor.Y) = (x >> 12, y >> 12);
                    actor.Draw(screen);
                }) { Layer = layer, DrawPrio = prio, Visible = false });
                n.SetPixelPosition(0x80, 0x70);
                return n;
            }
            _sprites = [Actor(chara, chara + side), Actor(effects, effects + side * 2), Actor(effects, effects + side * 2 + 1)];
            _image = _sprites[0].Bank.Texture;
            _node = Node(_sprites[0], MainObj, 0x83000);
            _nodes = [_node, Node(_sprites[1], Main3D, 0x82000), Node(_sprites[2], Main3D, 0x81000)];
        }

        /// <summary>FUN_0214F5A8.</summary>
        public void Show()
        {
            foreach (var n in _nodes) n.Visible = true;
            if (_chara is not null) _display.SetMotion(_chara, _base);                        // FUN_0214F768(chara, 0)
            _palette = new PaletteAnimation(_image, 1, _image.Palette555.Length - 1 & 0xFF, 9)
                { P16 = 0xFFFF, P18 = 0x10, Counter = 0x10, Dir19 = -1 };
            _palette.Update();
        }

        /// <summary>FUN_0214F7A4.</summary>
        public void Play()
        {
            _playing = true;
            if (_chara is not null) _display.SetMotion(_chara, _base + 0x19);
        }

        /// <summary>FUN_0214F8E0: the ending's own pictures start again at their end.</summary>
        public void Loop()
        {
            foreach (var s in _sprites)
                if (s.Ended) s.SetMotion(s.MotionId);
        }

        /// <summary>FUN_0214FA3C: to white, motions stopped (FUN_0214F834), effects gone.</summary>
        public void FadeOut()
        {
            if (_palette is not null)
            {
                _palette.Restore();                                                           // FUN_0206AEEC(anim, 8)
                _palette = new PaletteAnimation(_image, 1, _palette.Count, 8) { P16 = 0xFFFF, P18 = 0x10, Dir19 = 1 };
            }
            _playing = false;
            if (_chara is not null) _display.Stop(_chara);
            for (int i = 1; i < _nodes.Length; i++) _nodes[i].Visible = false;
        }

        /// <summary>FUN_0214FADC.</summary>
        public void Hide() { foreach (var n in _nodes) n.Visible = false; }

        public void Update()
        {
            _palette?.Update();
            if (_playing) foreach (var s in _sprites) s.Update();
        }

        /// <summary>FUN_0214F4C0.</summary>
        public void Destroy()
        {
            if (_chara is not null) _display.Remove(_chara);
            foreach (var n in _nodes) n.Destroy();
        }
    }
}
