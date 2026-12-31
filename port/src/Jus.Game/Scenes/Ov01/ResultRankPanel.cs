using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// ResultRank.cpp (ov01): ResultRank::ResultRank_Create 0x02168548 (work 0x50 bytes; +0x48 = the parameter: Result_Add
/// passes 0 when its +0x94 is 0, else 1). The rank table on the sub engine (the bottom screen).
/// <list type="bullet">
/// <item>Sub BG0/BG1 (size 0, priority 0/1, empty here), BG2 64×32 priority 2, BG3 priority 3 (32×32 with parameter 2,
/// else size 0; vfunc 0x94(1)). Mounts result/result.aar (+0) and result/result_rank_obj.aar (+4, bank 0x810000).</item>
/// <item>The rank function +0x4C: battle setup +0x2D (DAT_020AFEBD) ≠ 0 → FUN_0216907C (stage work +0x0E[p],
/// 0x020AFEEA), else FUN_0216908C (stage work +0x0A[p], 0x020AFEE6); s8, 0 = first place.</item>
/// <item>Root node +0x10 (shown) with four row nodes +0x14 + 4r (shown, parented: FUN_0214F7C0 + FUN_0214E688) at the
/// positions 0x0216DC44 + 12·(r + 1). Each row gets a code-built motion (FUN_02023940; FUN_02023C60 "Position" keys:
/// (x, y + 192) at frames 0 and 6r, (x, y) at 6(r + 1); FUN_02023C80 'LI'), is put back to (x, y + 192) and the motion
/// stopped (vfunc 0x70). FUN_02169034 plays them (vfunc 0x6C), see <see cref="Play"/>. The root's task 0x0216924C only
/// changes the communication markers (FUN_020872B0 is 0 without communication).</item>
/// <item>Parameter ≠ 2: BG2 = result/result_rank (FUN_0216909C: name + ".atm"/".dig"), with parameter 1 the palette
/// result/t_result_rank.ncl (FUN_0215853C + FUN_0201710C). BG2 starts at x = 256 (FUN_021511C8) and a "Position"
/// controller (jus_TagIPMV, 'LI', to (0, 0, 0), 8 frames, flags 0xB) brings it in.</item>
/// <item>The order +0x90[0..4] (start 4 = empty): players count−1 … 0 (DAT_020AFE90) are inserted by an insertion sort on
/// the rank function: a player goes before the first entry whose rank is not smaller (ties: the lower player first).</item>
/// <item>Sprites (FUN_02169150(motion, bank 0x810000, display 0x0203B3F4, parent, position, prio): DrawPrio prio·0x1000,
/// motion played, shown): parameter ≠ 2: the rule header DAT_020AFEA0 + 0x810000 at 0x0216DC44 (prio 0xA2, root). Per
/// row r with a player p: the place rank(p) + 0x810006 (0xAB); with rank 0 the highlight 0x810005 at 0x0216DC80 (0xA9);
/// when FUN_02087724() ≠ 2 and p = DAT_020AFE98 (battle setup +8, the local player) the marker 0x81000F at 0x0216DC98
/// (0xA4) and 0x810027 (0xAA) with CommonPaletteAnime_Create(its palette, 0x21, 0xE, 5, 0x80), +0x16 = 0x79F, +0x18 = 0,
/// +0x1A = 0x1E, +0x1B = +0x1C = 1; the player number p + 0x81000B at 0x0216DCA4 (0xA6); the communication marker
/// 0x810028 at 0x0216DCD4 (0xA5, hidden; 0x0216DCE0 for the local player); three digits 0x810010 from 0x0216DCBC,
/// 0xB000 apart (0xA8): with parameter 2 or rule DAT_020AFEA0 ≠ 1 the s16 score stage work +0x16 + 2p (0x020AFEF2):
/// digit = |v / 10^k| (FUN_0200D12C), leading zeros hidden, the last digit always shown, a negative score adds the minus
/// 0x81001B at 0x0216DCBC.x + (2 − shown)·0xB000; else all three show 0x81001B; the label 0x81001A at 0x0216DCC8
/// (0xA8). A row without a player shows 0x81000A (0xAB). Finally 0x810004 at 0x0216DC8C on row 0 (0xA3).</item>
/// </list>
/// Positions from the static initializer 0x0216B6F8 (pixels). The player names (FUN_021691C0) are
/// OBJ text in font/DSFont.aft at 0x0216DCB0, DrawPrio 0xA7: the player's record FUN_02070CDC(p), or the UTF-16 string
/// 0x0216A108 + 14·p for a CPU (bit p of DAT_020AFEC2). The voice markers follow FUN_020872B0(p) every frame (0x0216924C: 1 =
/// 0x810028, 2 = 0x810029, else hidden).
/// <para>Parameter 2 is J Quiz, which has its own copy of the function (ov04 0x0215C0C0; names 0x0215CDF0, markers
/// 0x0215CE7C): BG3 = info/bg with jquiz/quiz_bg.ncl, moving (0, 0) → (256, −256) in 0x400 frames again and again; BG2 =
/// jquiz/com_result00_b; no rule header; always digits.</para>
/// </summary>
public sealed class ResultRankPanel
{
    /// <summary>Static initializer 0x0216B6F8: 0x0216DC44 + 12·i (pixels).</summary>
    public static readonly (int X, int Y)[] Positions =
    [
        (128, 8), (128, 36), (128, 76), (128, 116), (128, 156), (0, 0), (72, -16), (-44, -9), (-68, -8), (-76, 0),
        (55, 0), (98, 0), (-50, -9), (-22, -9),
    ];

    private const int Bank = 0x810000;
    private readonly JusGame _game;
    private readonly DstxBank _bank;
    private readonly AlmtMotionSet _motions;
    private readonly TileBackground _bg2;
    private readonly TileBackground? _bg3;                                     // parameter 2
    private int _bg3Counter;
    private readonly SpriteWidget?[] _voice = new SpriteWidget?[4];
    private readonly Widget _bg2Node = new();
    private readonly List<PaletteAnimation> _paletteAnims = [];
    private readonly ResultScreenCompositor _compositor = new();
    private readonly Widget[] _rows = new Widget[4];
    private bool _played;

    public const int LayerObj = 1;
    public Stage Stage { get; } = new();
    /// <summary>+0x10.</summary>
    public Widget Root { get; } = new();
    public IReadOnlyList<Widget> Rows => _rows;
    /// <summary>+0x90: the player in each row (4 = none).</summary>
    public IReadOnlyList<int> Order { get; }
    /// <summary>The digit sprites per row (empty for a row without a player).</summary>
    public IReadOnlyList<IReadOnlyList<SpriteWidget>> Score { get; }

    public ResultRankPanel(JusGame game, int param, Func<int, int> commState)
    {
        _game = game;
        var res = new ResourceManager(game.Platform.Assets);
        res.Mount("result/result.aar");
        res.Mount("result/result_rank_obj.aar");
        if (param == 2) res.Mount("jquiz/jquiz_pack.aar");
        _bank = new DstxBank(res.Read(Bank, (byte)'@'));
        _motions = new AlmtMotionSet(res.Read(Bank, (byte)'A'));
        var battle = game.Globals.Battle.Raw;
        var stage = game.Globals.Stage.Raw;
        Func<int, int> rank = battle[0x2D] != 0 ? p => (sbyte)stage[0x0E + p] : p => (sbyte)stage[0x0A + p];   // +0x4C

        Stage.Add(Root);                                                       // shown (vfunc 0xD8(1))
        for (int r = 0; r < 4; r++)
        {
            var row = Root.Add(new Widget());
            var (x, y) = Positions[r + 1];
            var dm = new DynamicMotionSet();                                   // FUN_02023940
            row.DynamicMotions = dm;
            row.SetPixelPosition(x, y + 192);                                  // FUN_021511C8(row, x, y + 0xC0000)
            dm.AddPositionKey(row, 0);
            dm.AddPositionKey(row, r * 6);
            row.SetPixelPosition(x, y);                                        // FUN_0214F864
            dm.AddPositionKey(row, (r + 1) * 6);
            dm.SetCurve(LinearInterpolator.Linear);                            // 'LI' 0x494C
            row.SetPixelPosition(x, y + 192);                                  // motion stopped (vfunc 0x70)
            _rows[r] = row;
        }

        // BG2 result/result_rank (FUN_0216909C), parameter 1 → t_result_rank.ncl
        string bg2 = param == 2 ? "jquiz/com_result00_b" : "result/result_rank";
        var img = DsigImage.Load(res, bg2 + ".dig");
        if (param == 1) ResultScene.ApplyNcl(img, res.Read("result/t_result_rank.ncl"));
        _bg2 = new TileBackground(img, AltmMap.Load(res, bg2 + ".atm"));
        if (param == 2) _bg3 = Ov04.JQuizScene.BaseBackground(res);
        Stage.Add(_bg2Node);
        _bg2Node.X = 0x100000;
        _bg2Node.Attach(Tween.Position(_bg2Node, 0, 0, 8, 0xB, false));        // jus_TagIPMV 'LI', 8, flags 0xB

        // the order (+0x90)
        int count = BitConverter.ToInt32(battle, 0);                           // DAT_020AFE90
        var order = new int[] { 4, 4, 4, 4, 4 };
        for (int u = count - 1; u >= 0; u--)
        {
            int cur = u;
            for (int i = 0; i < 4; i++)
            {
                int v = order[i];
                if (v == 4 || rank(cur) <= rank(v)) { order[i] = cur; cur = v; }
                if (cur == 4) break;
            }
        }
        Order = order;

        int rule = BitConverter.ToInt32(battle, 0x10);                         // DAT_020AFEA0
        int local = BitConverter.ToInt32(battle, 8);                           // DAT_020AFE98
        if (param != 2) Sprite(rule + 0x810000, Positions[0], 0xA2, Root);
        var font = AlftFont.Load(game.Platform.Assets, "font/DSFont.aft");
        var scores = new List<IReadOnlyList<SpriteWidget>>();
        for (int r = 0; r < 4; r++)
        {
            var row = _rows[r];
            if (r >= count) { Sprite(0x81000A, (0, 0), 0xAB, row); scores.Add([]); continue; }
            int p = order[r];
            Sprite(rank(p) + 0x810006, (0, 0), 0xAB, row);
            if (rank(p) == 0) Sprite(0x810005, Positions[5], 0xA9, row);
            if (commState(p) != 2 && p == local)
            {
                Sprite(0x81000F, Positions[7], 0xA4, row);
                Sprite(0x810027, (0, 0), 0xAA, row);
                _paletteAnims.Add(new PaletteAnimation(_bank.Texture, 0x21, 0xE, 5) { P16 = 0x79F, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 });
            }
            Sprite(p + 0x81000B, Positions[8], 0xA6, row);
            var marker = Sprite(0x810028, p == local ? Positions[13] : Positions[12], 0xA5, row);
            marker.Visible = false;
            _voice[p] = marker;
            var name = new TextCanvas(font, 0x80, 0x10);                       // FUN_021691C0
            if (!game.Comm.Wrappers.IsActive && game.Globals.Director.BattleKind == 3 && p > 0 && (game.LocalPlay.LastVsMask & (1 << p)) != 0)
                name.PrintWide(System.Text.Encoding.Unicode.GetBytes($"Player {p + 1}"));
            else name.PrintWide((battle[0x32] >> p & 1) != 0 ? game.Tables?.ResultCpuName(p) ?? [] : game.Globals.PlayerRecords.Of(p)[..0x14]);
            row.Add(new TextWidget(name) { DrawPrio = 0xA7000, Layer = LayerObj }).SetPixelPosition(Positions[9].X, Positions[9].Y);
            short v = BitConverter.ToInt16(stage, 0x16 + 2 * p);                // 0x020AFEF2
            var digits = new List<SpriteWidget>();
            var (dx, dy) = Positions[10];
            for (int k = 0; k < 3; k++) digits.Add(Sprite(0x810010, (dx, dy), 0xA8, row, 0xB000 * k));
            if (param == 2 || rule != 1)
            {
                bool any = false;
                int shown = 0, div = 100, left = v;
                for (int k = 0; k < 3; k++)
                {
                    int d = left / div;                                        // FUN_0200D12C (toward zero)
                    digits[k].SetMotion(Math.Abs(d) + 0x810010);
                    if (any || d != 0) { digits[k].Visible = true; any = true; shown++; }
                    else digits[k].Visible = false;
                    left -= div * d;
                    div /= 10;
                }
                digits[2].Visible = true;
                if (v < 0) Sprite(0x81001B, (dx, dy), 0xA8, row, (2 - shown) * 0xB000);
            }
            else
                foreach (var d in digits) d.SetMotion(0x81001B);
            Sprite(0x81001A, Positions[11], 0xA8, row);
            scores.Add(digits);
        }
        Score = scores;
        Sprite(0x810004, Positions[6], 0xA3, _rows[0]);
    }

    /// <summary>FUN_02169150 (x offset in 20.12 added to the position, for the digit and minus placement).</summary>
    private SpriteWidget Sprite(int motion, (int X, int Y) pos, int prio, Widget parent, int dx = 0)
    {
        var s = parent.Add(new SpriteWidget(_bank, _motions, motion) { DrawPrio = prio << 12, Layer = LayerObj });
        s.SetPixelPosition(pos.X, pos.Y);
        s.X += dx;
        return s;
    }

    /// <summary>FUN_02169034: every row's motion is played (vfunc 0x6C). The first call starts the stopped slides; a
    /// later call only clears the ended flag (Result calls it at 0xD8FAC and again at 0xE1808 ticks).</summary>
    public void Play()
    {
        foreach (var row in _rows)
        {
            if (!_played) { row.DynamicMotions!.Bind(0); row.DynamicMotions.Restart(); }
            else row.DynamicMotions!.ClearEnded();
        }
        _played = true;
    }

    public void Update()
    {
        for (int p = 0; p < 4; p++)                                            // 0x0216924C
        {
            if (_voice[p] is not { } v) continue;
            int state = _game.Comm.Wrappers.VoiceOf(p);
            if (v.Visible = state is 1 or 2) v.SetMotion(0x810027 + state);
        }
        _bg3Counter = (_bg3Counter + 1) % 0x400;
        Stage.Update();
        foreach (var a in _paletteAnims) a.Update();
    }

    /// <summary>The sub engine: BG2 (priority 2, drawn opaque over the black backdrop) and the OBJs.</summary>
    public void Draw(IScreen screen)
    {
        if (_bg3 is { } base3)
        {
            (base3.ScrollX, base3.ScrollY) = (-(_bg3Counter >> 2), _bg3Counter >> 2);
            _compositor.Compose(screen, 0, [new(2, 2, s => _bg2.DrawAt(s, _bg2Node.X >> 12, 0)), new(3, 3, s => base3.Draw(s))],
                Stage, LayerObj, -1, new(0, 0, 0, 0, 0));
            return;
        }
        _bg2.ScrollFor(_bg2Node.X, _bg2Node.Y);
        _compositor.Compose(screen, 0, [new(2, 2, s => _bg2.Draw(s))], Stage, LayerObj, -1, new(0, 0, 0, 0, 0));
    }
}
