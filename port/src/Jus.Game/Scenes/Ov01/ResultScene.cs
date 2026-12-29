using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// Scenes 13 and 45 both call Result::Result_Add 0x02165EA4; scene 13 wrapper 0x0206EFF0 passes its parameter
/// byte, scene 45 wrapper 0x0207037C passes 4 (work +0x94). Cleanup 0x02166414 writes work +0x95 to the exit
/// code DAT_020AFCB8.
///
/// Translated:
/// - music (Result_Add): player x = battle setup +8 (FUN_02166078); its flag is stage work +0x0E[x]
///   (0x020AFEEA, FUN_02166068) when battle setup +0x2D (FUN_02166058) is set, else stage work +0x0A[x]
///   (0x020AFEE6, FUN_02166088); flag 0 → BGM 0x30, otherwise 0x31 (FUN_020734E0 + FUN_0207361C);
/// - fade in FUN_02073EBC(2, 1), waited by 0x02166098; input locked (0x021B65BC) until 0x021660FC;
/// - the main engine (top screen), FUN_021665EC: BG0 = 3D (priority 0), BG1 64×32 priority 1, BG2 64×32 priority 2,
///   BG3 32×32 priority 3 (vfunc 0x94(1)); then ALNodeImp::Create 0x02166778 (Thumb; read with capstone from
///   0x02166994 on, where the Ghidra export is mis-decoded), see <see cref="BuildTop"/>;
/// - the sub engine (bottom screen): ResultRank_Create(+0x94 == 0 ? 0 : 1) (<see cref="ResultRankPanel"/>, +0x70) and
///   the next button;
/// - the timeline (OS tick at the end of Result_Add, work +0x80): 0x021660FC waits until more than 0xD8FAC ticks have
///   passed (FUN_02169034 plays the rank rows, input unlocked 0x021B65CC), 0x02166140 until more than 0xE1808
///   (FUN_02169034 again; "Position" controllers (jus_TagIPMV 'LI', to (0, 0, 0), 6 frames, flags 0xB) on +0x5C and
///   +0x58), 0x02166250 counts 14 frames, 0x02166284 sets the characters' motions (+0x19 for flag 0, else +0x1A,
///   FUN_0216638C) and a delayed set (FUN_02014080 → jus_TagDLSE) of node +0x4C's "Disp" to 0x1000 after 4 frames,
///   0x021663B0 counts 180 frames and then enables the next button (+0x30, vfunc 0x14C(8)) unless FUN_02087724
///   returns 2;
/// - the next button (0x02166778: bank 0x510000 on display 0x0203B3F4, motion 0x510014, DrawPrio 0xA1000; idle
///   0x510014 (0x021B3F78), state 3 0x510014 (0x021B3FB0), states 8/10 0x510016 (0x021B400C), pressed 0x510015
///   (0x021B3FC4); box (−48, −16)…(0, 0); position (0x100000, 0xC0000); end handler 0x02167645 for flag 4
///   (0x021B6760); +0xAA = 1; shortcut key 0x10 = A (0x021B77A8); disabled (vfunc 0x148(8))); 0x02167644: SE 0x78/0;
///   with work +0x94 == 0 it calls 0x021665B4 (fade 3, speed 1) and the cleanup 0x02166414 (BGM 0x30/0x31 faded out
///   with FUN_0207367C(8), FUN_020735E4) leaves with +0x95 = 0.
/// - after a battle of a group (+0x94 ≠ 0): Result_Add stops the synchronised input (FUN_0208730C) and adds the points of
///   the place (<see cref="AddPoints"/>), which the top screen shows; <see cref="SelectStandbyBar"/> without a picture (type
///   2, +0x7C) gets the session's messages. The next button of the host starts the task 0x02166558
///   (<see cref="GoOn"/>), that of a guest asks the host for it (0x02165C6C); a watcher has none. Everybody leaves when the
///   host goes on (0x021676E8, code 0), or with code 1 when somebody is gone (0x021676A0, over wireless also a
///   communication error) or the session is broken (0x02167688). Scene 45 (+0x94 = 4) keeps the rule header and sends no
///   records.
///
/// Port notes: the A key puts the button into state 4 (the ov12 key dispatch is replaced by the trigger check, as in
/// <see cref="JGalaxyResultScene"/>); jus_TagDLST sleeps are counted per frame before the widgets update.
///
/// The characters' effects are <see cref="CharaDisplay"/>.
/// Not translated: the empty nodes +0x50 / +0x54 (their delayed slides
/// move nothing visible); node DrawPrio values (+0x58 0xA0000, +0x4C 0xE0000).
/// </summary>
public sealed class ResultScene : ISceneTask
{
    private enum Phase { FadeIn, WaitRank, WaitTween, Count14, Count180, Ready, FadeOut }

    /// <summary>0x021660FC / 0x02166140: the scene waits until more than these OS ticks have passed.</summary>
    public static readonly TimeSpan RankDelay = OsTicks.ToTime(0xD8FAC), TweenDelay = OsTicks.ToTime(0xE1808);

    /// <summary>Static initializer 0x0216B188: 0x0216D780 + 12·i (pixels).</summary>
    public static readonly (int X, int Y)[] Positions =
    [
        (128, 0), (67, 53), (190, 53), (67, 133), (190, 133), (128, 180), (-24, 32), (88, 24), (212, 24), (88, 104),
        (212, 104), (-59, -29), (-48, -16), (128, 176), (168, 176), (208, 176), (128, 184), (168, 184), (208, 184),
        (-62, -29),
    ];

    public const int LayerG3 = 0, LayerObj = 1;

    private readonly JusGame _game;
    private readonly int _mode;
    private readonly TimeSpan _start;
    private readonly ResourceManager _res;
    private readonly ResultScreenCompositor _compositor = new();
    private readonly Stage _top = new();
    private readonly Widget _root = new(), _left = new(), _right = new(), _disp = new();   // +0x34, +0x58, +0x5C, +0x4C
    private readonly Widget[] _nodes = new Widget[5];                                      // +0x38 + 4i
    private readonly Widget _vsNode = new(), _infoNode = new();
    private readonly TileBackground _vs, _info;
    private readonly List<(Ov06CharaSprite Sprite, int Base)> _charas = [];
    private readonly CharaDisplay _display;
    private readonly List<(int Sleep, Widget Target, Tween Tween)> _sleeping = [];        // jus_TagDLST
    private readonly List<PaletteAnimation> _paletteAnims = [];
    private readonly byte[] _dirRaw;                                                       // +0x1C, result/result_dir.dtx
    private readonly DstxBank _dir;
    private readonly List<(Widget Node, int Cell, (int X, int Y) At)> _dirs = [];
    private readonly Dictionary<int, (DstxBank Bank, AlmtMotionSet Motions)> _banks = [];
    private readonly SpriteWidget _button;
    private Phase _phase = Phase.FadeIn;
    private int _counter, _frames, _dispDelay = -1;
    private readonly int[] _points = new int[6];                                           // +0x88
    private readonly SelectStandbyBar? _bar;                                               // +0x7C
    private IEnumerator<int>? _goOn;                                                       // the task +8
    private int _code;                                                                     // +0x95

    public ResultScene(JusGame game, int mode)
    {
        _game = game;
        _mode = mode & 0xFF;                                        // +0x94
        var p = game.Platform;
        _res = new ResourceManager(p.Assets);
        _res.Mount("result/result.aar");                            // +0xC
        _res.Mount("Common/button.aar");                            // +0x10 ("common/button.aar")
        _res.Mount("result/result_vs_obj.aar");                     // +0x14 (bank 0x811000)
        _res.Mount("result/result_dir_obj.aar");                    // +0x18 (bank 0x812000)
        var comm = game.Comm.Wrappers;
        if (comm.IsActive)
        {
            comm.StopSync();
            comm.StartVoice();
            AddPoints();
        }

        _vs = Background("result/result_vs", _mode == 0 ? null : "result/t_result_vs.ncl");
        _info = Background("info/bg", _mode == 0 ? "JArena/arena_bg.ncl" : "Commu/com_bg.ncl");
        _dirRaw = _res.Read("result/result_dir.dtx");
        _dir = new DstxBank(_dirRaw);
        if (_mode != 0) ApplyNcl(_dir.Texture, _res.Read("result/t_result_dir.ncl"));
        _paletteAnims.AddRange(PaletteAnimation.Load(_dir.Texture, _res.Read("result/result_dir.bin")));   // +0x78
        _display = new CharaDisplay(game, _res, _root);             // CommonEffect_Init(+0x34)
        BuildTop();
        Rank = new ResultRankPanel(game, _mode == 0 ? 0 : 1, _ => CommState());
        if (_mode != 0)
            _bar = new SelectStandbyBar(game, 0x20, 2) { Error = () => Broken(false), Left = MemberLeft, Proceed = GroupProceeds, Custom = GuestAsks };

        var bank = new DstxBank(_res.Read(0x510000, (byte)'@'));
        var motions = new AlmtMotionSet(_res.Read(0x510000, (byte)'A'));
        _button = Rank.Stage.Add(new SpriteWidget(bank, motions, 0x510014) { DrawPrio = 0xA1000, Layer = ResultRankPanel.LayerObj });
        _button.State.SetIdleMotion(0x510014);                      // 0x021B3F78
        _button.State.SetStateMotion(3, 0x510014);                  // 0x021B3FB0
        _button.State.SetStateMotion(8, 0x510016);                  // 0x021B400C: states 8 and 10
        _button.State.SetStateMotion(10, 0x510016);
        _button.State.SetPressedMotion(0x510015);                   // 0x021B3FC4
        _button.TouchBox = (-48, -16, 0, 0);                        // ALCollision box (0xFFD0, 0xFFF0, 0, 0)
        _button.SetPixelPosition(0x100, 0xC0);                      // FUN_021511C8(0x100000, 0xC0000)
        _button.State.OnEnd(4, Next);                               // 0x021B6760(…, 4, 0x02167645)
        _button.State.SetState(_button, 8);                         // vfunc 0x148(8)

        game.Fade.Start(FadeKind.FromBlack, 1);                     // FUN_02073EBC(2, 1)
        Music = PlayerFlag(BitConverter.ToInt32(game.Globals.Battle.Raw, 8)) == 0 ? 0x30 : 0x31;
        game.PlayMusic(Music, 0);
        _start = p.Clock;                                           // OS_GetTick → +0x80
        AlWidgetState.InputLockAll = true;                          // 0x021B65BC
    }

    /// <summary>Stage work +0x0E[i] when battle setup +0x2D is set, else +0x0A[i] (FUN_02166058/68/88).</summary>
    private int PlayerFlag(int i)
    {
        var stage = _game.Globals.Stage.Raw;
        return (sbyte)(_game.Globals.Battle.Raw[0x2D] != 0 ? stage[0x0E + i] : stage[0x0A + i]);
    }

    /// <summary>FUN_02167414: the points for the place (0x0216A078 [players or teams − 2][place][6]), added to the six
    /// J Power balances of the save (FUN_02072870). A watcher gets none.</summary>
    private void AddPoints()
    {
        if (CommState() == 2) return;
        var battle = _game.Globals.Battle.Raw;
        int sides = _game.Globals.Battle.I32(0);
        if (battle[0x2D] != 0) sides = battle.AsSpan(0x2E, Math.Min(sides, 4)).ToArray().Where(t => t < 3).Distinct().Count();
        var table = _game.Tables?.ReadRange(0x0216A078, 3 * 4 * 6 * 2);
        int row = (sides - 2) * 24 + PlayerFlag(_game.Globals.Battle.I32(8)) * 6;
        if (table is null || row < 0 || row + 6 > table.Length / 2)
        {
            _game.Platform.Log($"Result: no points for {sides} sides (0x0216A078)");
            return;
        }
        for (int i = 0; i < 6; i++)
        {
            _points[i] = BitConverter.ToUInt16(table, (row + i) * 2);
            JGalaxyResultScene.AddScore(_game, i, _points[i]);
        }
    }

    public int Mode => _mode;
    /// <summary>The six numbers of the top screen.</summary>
    public IReadOnlyList<int> Points => _points;
    public int Music { get; }
    public bool Finished { get; private set; }
    public int DisplayFrames => _frames;
    public ResultRankPanel Rank { get; }
    /// <summary>0x02166284 has run (badges set).</summary>
    public bool BadgeRevealed => _phase >= Phase.Count180;
    /// <summary>0x021663B0 has finished counting.</summary>
    public bool BadgePresentationFinished => _phase >= Phase.Ready;
    /// <summary>The next button (+0x30) is enabled.</summary>
    public bool NextEnabled => (_button.State.Flags & 8) == 0;
    /// <summary>Node +0x4C (the win/lose plates) is shown ("Disp").</summary>
    public bool PlatesShown => _disp.Visible;
    /// <summary>The characters' current motion ids, per player.</summary>
    public IReadOnlyList<BattleEffect> CharaEffects => _display.Effects;
    public IEnumerable<int> CharaMotions => _charas.Select(c => c.Sprite.MotionId);
    /// <summary>The top screen's nodes +0x58 (left) and +0x5C (right).</summary>
    public Widget LeftNode => _left;
    public Widget RightNode => _right;

    /// <summary>0x021674BC(name, layer): name + ".atm" / ".dig" as a BG widget; the .ncl palette swap of
    /// FUN_0215853C + FUN_0201710C as <see cref="DeckSelectScene"/> applies it.</summary>
    private TileBackground Background(string name, string? ncl)
    {
        var img = DsigImage.Load(_res, name + ".dig");
        if (ncl is not null) ApplyNcl(img, _res.Read(ncl));
        return new TileBackground(img, AltmMap.Load(_res, name + ".atm"));
    }

    /// <summary>FUN_0201710C, read as CommuMenuTopPage.ApplyNcl does: "NCCL" + 0x10 header, colours from +0x20.</summary>
    internal static void ApplyNcl(DsigImage image, byte[] ncl)
    {
        if (ncl.Length < 0x20 || ncl[0x10] != (byte)'P') return;
        int n = Math.Min(image.Palette555.Length, (ncl.Length - 0x20) / 2);
        for (int i = 0; i < n; i++) image.Palette555[i] = BitConverter.ToUInt16(ncl, 0x20 + 2 * i);
        image.Refresh();
    }

    /// <summary>
    /// ALNodeImp::Create 0x02166778. Nodes: root +0x34 (shown); +0x58 at (−256, 0) and +0x5C at
    /// (256, 0) linked to it (FUN_0214E688 = vfunc 0xB4); five nodes +0x38 + 4i (shown) at 0x0216D780 + 12·(i + 1),
    /// linked to +0x5C and parented to it (FUN_0214F7C0 = vfunc 0xD4), then nodes 0 and 2 parented to +0x58; +0x4C
    /// linked to the root and hidden (vfunc 0xD8(0)).
    /// <list type="bullet">
    /// <item>BG2 (+0x20) result/result_vs (+0x94 ≠ 0: result/t_result_vs.ncl) at x = 256 with a "Position" controller
    /// (jus_TagIPMV 'LI', to (0, 0, 0), 8 frames, flags 0xB); BG3 (+0x24) info/bg with JArena/arena_bg.ncl (+0x94 = 0)
    /// or Commu/com_bg.ncl and a jus_TagIPCT "Position" from (0, 0, 0) to (256, −256) over 0x400 frames, flag 2.</item>
    /// <item>+0x94 ∈ {0, 4}: the rule header DAT_020AFEA0 + 0x812008 (bank 0x812000, display 0x0203B3E4) at 0x0216D780,
    /// DrawPrio 0x61000, under the root (0x02167570(motion, bank, display, parent, position, prio): DrawPrio prio·0x1000,
    /// 'SP01', shown, motion played, linked + parented).</item>
    /// <item>Other +0x94: DAT_020AFEA0 + 0x81200B there, 0x811000 at 0x0216D7BC (0x22000, +0x5C) and the six numbers +0x88 at
    /// 0x0216D81C + 12·k (0x811001 + digit, 0x21000, +0x5C): 8 px per digit, 4 px for a hidden zero in front.</item>
    /// <item>Per player i &lt; DAT_020AFE90 (node +0x38 + 4i; flag = stage work +0x0E[i] when battle setup +0x2D is set,
    /// else +0x0A[i]): CharaData_Create(3, stage work +0x12[i], 0x0203B3E4, 0, 0) (+0x60 + 4i) with DrawPrio 0x60000,
    /// motion base + 0 (FUN_0216638C), at 0x0216D7C8 + the node's position (not parented), moved 256 px out (even i to the
    /// left, odd to the right) and brought in by a "Position" controller ('LI', 8 frames, flags 0xB) put to sleep for 8
    /// frames (jus_TagDLST); the plate flag ? 0x81100C : 0x81100B (bank 0x811000, display 0x0203B404) at 0x0216D780 +
    /// 12·(i + 7) under +0x4C, DrawPrio 0xE0000; flag + 0x812000 (DrawPrio 0xA0000) and flag + 0x812004 (0x62000) at the
    /// node; when FUN_02087724() ≠ 2 and i = DAT_020AFE98: 0x81100D at 0x0216D810 (0xE1000) and flag ? 0x81200F :
    /// 0x81200E (0x63000) with CommonPaletteAnime_Create(its palette, 0x61, 0xE, 5, 0x80), +0x18 = 0, +0x16 = 0x79F,
    /// +0x1A = 0x1E, +0x1B = +0x1C = 1 (+0x74).</item>
    /// </list>
    /// </summary>
    private void BuildTop()
    {
        var battle = _game.Globals.Battle.Raw;
        var stage = _game.Globals.Stage.Raw;
        _top.Add(_root);
        _top.Add(_left);
        _left.X = unchecked((int)0xFFF00000);
        _top.Add(_right);
        _right.X = 0x100000;
        for (int i = 0; i < 5; i++)
        {
            var n = (i is 0 or 2 ? _left : _right).Add(new Widget());
            n.SetPixelPosition(Positions[i + 1].X, Positions[i + 1].Y);
            _nodes[i] = n;
        }
        _top.Add(_disp);
        _disp.Visible = false;

        _top.Add(_vsNode);
        _vsNode.X = 0x100000;
        _vsNode.Attach(Tween.Position(_vsNode, 0, 0, 8, 0xB, false));
        _top.Add(_infoNode);
        _infoNode.Attach(Tween.Position(_infoNode, 0x100000, unchecked((int)0xFFF00000), 0x400, Tween.FlagWrap, repeat: true));

        int rule = BitConverter.ToInt32(battle, 0x10);                         // DAT_020AFEA0
        if (_mode is 0 or 4) Sprite(rule + 0x812008, Positions[0], 0x61, _root, LayerObj);
        else
        {
            Sprite(rule + 0x81200B, Positions[0], 0x61, _root, LayerObj);
            Sprite(0x811000, Positions[5], 0x22, _right, LayerG3);
            for (int k = 0; k < 6; k++)
            {
                var (x, y) = Positions[13 + k];
                var digits = new SpriteWidget[3];
                for (int j = 0; j < 3; j++) digits[j] = Sprite(0x811001, (x + 8 * j, y), 0x21, _right, LayerG3);
                bool any = false;
                for (int j = 0, value = _points[k], unit = 100; j < 3; j++, value %= unit, unit /= 10)
                {
                    int d = value / unit;
                    any |= d != 0;
                    digits[j].SetMotion(0x811001 + d);
                    digits[j].SetPixelPosition(x, y);
                    digits[j].Visible = any || j == 2;
                    x += any ? 8 : 4;
                }
            }
        }

        int count = BitConverter.ToInt32(battle, 0);                           // DAT_020AFE90
        int local = BitConverter.ToInt32(battle, 8);                           // DAT_020AFE98
        for (int i = 0; i < count && i < 4; i++)
        {
            var node = _nodes[i];
            int flag = PlayerFlag(i);
            var sprite = ResultMissionPanel.LoadChara(_game, _res, (sbyte)stage[0x12 + i], "Result", out int baseId, out var motions);
            if (sprite is not null)
            {
                _charas.Add((sprite, baseId));
                var w = _top.Add(new CustomWidget((w, screen) =>
                {
                    var (wx, wy) = w.WorldPosition;
                    sprite.Draw(screen, wx >> 12, wy >> 12);
                }) { Layer = LayerObj, DrawPrio = 0x60000 });
                _display.Add(sprite, motions!, baseId, w);
                _display.SetMotion(sprite, baseId);                             // FUN_0216638C(chara, 0)
                int tx = (Positions[6].X << 12) + node.X, ty = (Positions[6].Y << 12) + node.Y;
                w.X = tx + ((i & 1) == 0 ? unchecked((int)0xFFF00000) : 0x100000);
                w.Y = ty;
                var tween = new Tween(LinearInterpolator.Linear, [w.X, w.Y], [tx, ty], 8, 0xB, false, v => { w.X = v[0]; w.Y = v[1]; });
                _sleeping.Add((8, w, tween));                                   // jus_TagDLST(…, 8, 1)
            }
            // 0x021675E8: block cell (0 / 1, flag set 2 / 3; odd players the second) under the node
            _dirs.Add((node, (i & 1) + (flag == 0 ? 0 : 2), Positions[(i & 1) == 0 ? 11 : 19]));
            Sprite(flag == 0 ? 0x81100B : 0x81100C, Positions[i + 7], 0xE0, _disp, LayerG3);
            Sprite(flag + 0x812000, (0, 0), 0xA0, node, LayerObj);
            Sprite(flag + 0x812004, (0, 0), 0x62, node, LayerObj);
            if (CommState() != 2 && i == local)
            {
                Sprite(0x81100D, Positions[12], 0xE1, node, LayerG3);
                var you = Sprite(flag == 0 ? 0x81200E : 0x81200F, (0, 0), 0x63, node, LayerObj);
                _paletteAnims.Add(new PaletteAnimation(_banks[0x812000].Bank.Texture, 0x61, 0xE, 5) { P16 = 0x79F, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 });
            }
        }
    }

    /// <summary>0x02167570 with the bank of the motion's group (0x811000 / 0x812000).</summary>
    private SpriteWidget Sprite(int motion, (int X, int Y) pos, int prio, Widget parent, int layer)
    {
        int id = motion & ~0xFFF;
        if (!_banks.TryGetValue(id, out var b))                     // one texture/palette per bank (FUN_020329EC)
            _banks[id] = b = (new DstxBank(_res.Read(id, (byte)'@')), new AlmtMotionSet(_res.Read(id, (byte)'A')));
        var s = parent.Add(new SpriteWidget(b.Bank, b.Motions, motion) { DrawPrio = prio << 12, Layer = layer });
        s.SetPixelPosition(pos.X, pos.Y);
        return s;
    }

    public void Update()
    {
        if (Finished) return;
        var elapsed = _game.Platform.Clock - _start;
        if (_goOn is { } go && !go.MoveNext() && _goOn == go) _goOn = null;
        switch (_phase)
        {
            case Phase.FadeIn:
                if (_game.Fade.Step()) _phase = Phase.WaitRank;     // 0x02166098
                break;
            case Phase.WaitRank:
                if (elapsed > RankDelay)                            // 0x021660FC
                {
                    Rank.Play();                                    // FUN_02169034
                    AlWidgetState.InputLockAll = false;             // 0x021B65CC
                    _phase = Phase.WaitTween;
                }
                break;
            case Phase.WaitTween:
                if (elapsed > TweenDelay)                           // 0x02166140
                {
                    Rank.Play();
                    _right.Attach(Tween.Position(_right, 0, 0, 6, 0xB, false));
                    _left.Attach(Tween.Position(_left, 0, 0, 6, 0xB, false));
                    _counter = 0;
                    _phase = Phase.Count14;
                }
                break;
            case Phase.Count14:
                if (_counter < 14) _counter++;                       // 0x02166250
                else                                                 // 0x02166284
                {
                    for (int i = 0; i < _charas.Count; i++)
                        _display.SetMotion(_charas[i].Sprite, _charas[i].Base + (PlayerFlag(i) == 0 ? 0x19 : 0x1A));
                    _dispDelay = 4;                                  // FUN_02014080("Disp", 0x1000, 4, 1)
                    _counter = 0;
                    _phase = Phase.Count180;
                }
                break;
            case Phase.Count180:
                if (_counter < 180) _counter++;                      // 0x021663B0
                else
                {
                    _phase = Phase.Ready;
                    if (CommState() != 2) _button.State.ClearState(_button, 8);   // vfunc 0x14C(8)
                }
                break;
            case Phase.Ready:
                if (!AlWidgetState.InputLockAll && NextEnabled && (_game.Platform.Input.Trigger.HasFlag(PadButtons.A)
                    || _game.Platform.Input.TouchTrigger && _button.Contains(_game.Platform.Input.TouchX, _game.Platform.Input.TouchY)))   // +0xAA = 1
                    _button.State.SetState(_button, 4);              // shortcut key 0x10
                break;
            case Phase.FadeOut:
                if (_game.Fade.Step())                               // 0x02166414
                {
                    if (Music is 0x30 or 0x31) _game.Platform.Sound.FadeOutMusic(8);   // FUN_0207367C(8)
                    _game.Platform.Sound.ReleaseSceneSoundData();           // FUN_020735E4
                    _bar?.End();
                    _game.Globals.Director.ExitCode = _code;
                    AlWidgetState.InputLockAll = false;
                    Finished = true;
                    return;
                }
                break;
        }
        if (_phase > Phase.FadeIn) _frames++;

        for (int i = _sleeping.Count - 1; i >= 0; i--)
        {
            var (sleep, target, tween) = _sleeping[i];
            if (--sleep > 0) { _sleeping[i] = (sleep, target, tween); continue; }
            target.Attach(tween);
            _sleeping.RemoveAt(i);
        }
        if (_dispDelay > 0 && --_dispDelay == 0) _disp.Visible = true;
        _top.Update();
        _display.Update();
        foreach (var a in _paletteAnims) a.Update();
        Rank.Update();
        Draw();
    }

    /// <summary>FUN_02087724 (<see cref="Scenes.CommState"/>).</summary>
    private int CommState() => Scenes.CommState.Fun02087724(_game.Comm);

    /// <summary>0x02167644.</summary>
    private void Next()
    {
        AlWidgetState.InputLockAll = true;
        _game.Platform.Sound.PlayEffect(0x78, 0);
        if (_mode == 0) Leave();
        else if (_game.Comm.Wrappers.IsHost) _goOn ??= GoOn().GetEnumerator();
        else SelectStandbyBar.SendCustom(_game);
    }

    /// <summary>0x021665B4.</summary>
    private void Leave()
    {
        AlWidgetState.InputLockAll = true;
        if (_mode != 0) _game.Comm.Wrappers.StopVoiceIfDone();
        _game.Fade.Start(FadeKind.ToBlack, 1);
        _phase = Phase.FadeOut;
        _goOn = null;
    }

    /// <summary>0x02166558: the host takes the group to the next deck select. <c>yield return</c> is a frame of
    /// FUN_020883F4's wait.</summary>
    private IEnumerable<int> GoOn()
    {
        var comm = _game.Comm.Wrappers;
        comm.SendWiFiMessage102();
        bool missing = comm.CheckMembers();
        if (missing)
        {
            comm.SendWiFiMessage105();
            comm.StopVoice();
        }
        if (_mode != 4)
        {
            comm.BeginExchange(_game.Globals.Save.Image.Data.AsSpan(0xAB8, 0x4C));
            while (!comm.ExchangeDone) yield return 0;
        }
        if (!missing) comm.SetMatchingFlag();
        comm.SendProceed();
        GroupProceeds();
    }

    /// <summary>0x021676E8.</summary>
    private void GroupProceeds()
    {
        _game.Comm.ClearReady();
        _game.Comm.ClearProceed();
        Leave();
    }

    /// <summary>0x02167688; <paramref name="raise"/>: 0x021676A0.</summary>
    private void Broken(bool raise)
    {
        _code = 1;
        _game.Comm.Wrappers.StopVoice();
        if (raise) _game.Comm.Wrappers.RaiseError();
        Leave();
    }

    /// <summary>0x021676A0.</summary>
    private void MemberLeft()
    {
        if (!_game.Comm.Wrappers.IsWiFi) Broken(true);
        else if (_game.Comm.Wrappers.IsHost && _bar!.CustomSeen) _goOn ??= GoOn().GetEnumerator();
    }

    /// <summary>0x021676FC: a guest wants to go on.</summary>
    private void GuestAsks()
    {
        if (_game.Comm.Wrappers.IsHost && !_bar!.CustomSeen) _goOn ??= GoOn().GetEnumerator();
    }

    private void Draw()
    {
        var p = _game.Platform;
        _vs.ScrollX = -(_vsNode.X >> 12);
        _info.ScrollX = -(_infoNode.X >> 12);
        _info.ScrollY = -(_infoNode.Y >> 12);
        _compositor.Compose(p.TopScreen, 0,
        [
            new(1, 1, DrawDirs),
            new(2, 2, s => _vs.DrawOver(s)),
            new(3, 3, s => _info.Draw(s)),
        ], _top, LayerObj, LayerG3, new(0, 0, 0, 0, 0), _display);
        Rank.Draw(p.BottomScreen);
    }

    /// <summary>The blocks on BG1: whole tiles (jus_TagSPDB::vfunc_07 takes the position >> 15).</summary>
    private void DrawDirs(IScreen screen)
    {
        foreach (var (node, cell, at) in _dirs)
        {
            var (x, y) = node.WorldPosition;
            DstxBgBlock.Draw(screen, _dir, cell, DstxBgBlock.ReadEntry(_dirRaw, cell), x + (at.X << 12) >> 15 << 3, y + (at.Y << 12) >> 15 << 3, _dir.Texture.Palette);
        }
    }
}
