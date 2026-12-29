using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// ResultMission.cpp (ov01): ResultMission_Create 0x02167724 (param 0 = JGalaxyResult's call; +0x74 = param), start
/// FUN_02168274, tasks 0x021682A0 → 0x02168328, destroy FUN_021681D8. The mission result on the main engine (the top
/// screen while FUN_02043264(0) is in force).
/// <para>Work: +0x50 = stage work +0x12 (s8, player 0's result koma character, FUN_0214F950), +0x76 bit 0 = stage work
/// +8 bit 0 (cleared), +0x54/+0x58/+0x5C = FUN_020707DC (minutes, seconds, hundredths of stage work +0x30), +0x60 =
/// stage work +0x16 (s16 score), +0x64 = stage work +0x30, +0x75 = FUN_0216446C(RuleData, battle setup +0x10) (the
/// rulemess.bin row's display kind), +0x68 = the six s16 of stage work +0x60 (J Power gained).</para>
/// <list type="bullet">
/// <item>Archives (+0…+0x10, table 0x0216D9D8): result/result.aar, result/result_c00.aar, _c01, _c02, _c10.</item>
/// <item>Main BG layers: BG0 (3D) priority 0; BG1 info/bg (32×32, priority 3) scrolled by a jus_TagIPCT "Position"
/// controller (0, 0) → (256, −256) over 0x400 frames, flag 2; BG2 result/g_result_win or _lose (64×32, priority 2,
/// FUN_0216840C) and BG3 "result/" + the character's name from the arm9 table 0x020924B0 (64×64, priority 1), both
/// parented to node +0x24.</item>
/// <item>Nodes: +0x20 the group; +0x28 a code-built motion x 0x100000 → 0 over 8 frames ('LI', FUN_02023C60 /
/// FUN_02023C80), stopped (vfunc 0x70) at x = 0x100000; +0x24 the same from x = −0x100000.</item>
/// <item>Sprites (FUN_021684C0(motion, bank, prio, pos, parent, display): DrawPrio prio &lt;&lt; 12, motion played,
/// shown, parented (vfunc 0xD4) and linked, at pos) from bank 0x804000 on the 3D display 0x0203B404 unless noted;
/// positions from the static initializer 0x0216B4C0. By +0x75: 0 = the score (stage +0x16 clamped to ±999, else 999):
/// four 0x80401D at (0xAE + 10k, 0xB0) prio 0xD2 under +0x28, sprite 0 the minus sign (hidden when ≥ 0), then
/// FUN_0216835C(|v|, sprites 1–3, 3, 0x804012, 0) and the sign moved right by (3 − digits)·10; label 0x804005.
/// 1 = the time: eight 0x80401C at (0xA6 + 10k, 0xB0), FUN_0216835C on sprites 0–1 / 3–4 / 6–7 (2 digits, zeros
/// shown, 0x804012); each part clamped to 0..99 (else 99); label 0x804004. 2 = a count (+0x64 clamped to 0..99, else
/// 0): two 0x804012 at (200 + 10k, 0xB0), one digit → sprite 1 at (205, 0xB0); label 0x804004.
/// With +0x74 = 0: 0x804000 at (0x80, 0) prio 0xD3 linked to +0x20, the label at (0xAC, 0x9C) prio 0xD3 under +0x28.
/// Cleared: banner +0x2C 0x804002 at (0x80, 0x48) prio 0xD1 (linked to +0x28, not parented), OBJs 0x800000 / 0x800001
/// prio 0xE1 / 0xE0 at (0x80, 0x48) on display 0x0203B3E4 under +0x24, CommonPaletteAnime_Load(bank 0x800000's
/// palette, result/result_c00.bin); else banner 0x804003, OBJ 0x801000 (palette anime result_c01.bin) and 0x802000
/// (result_c02.bin). The banner's motion is stopped (vfunc 0x70).</item>
/// <item>Six J Power columns: +0x68[i] clamped to 0..999 (else 999), three 0x804008 at entry 7 + i (0x76/0xA6/0xD6,
/// 0x84/0x96) prio 0xD2 under +0x28, FUN_0216835C(v, 3, 0x804008, 0), then placed again from the entry: a shown digit
/// takes 10 px, a hidden one 5 (drawable +0x10 bits 0x80 and 2 = shown).</item>
/// <item>The character: CharaData_Create(3, +0x50, 0x0203B3E4, 0, 1) (FUN_02074728: archives "chr/" + name, bank and
/// motions at the table's base &amp; 0xFFFF00 = +0x88), FUN_0207506C(chara, 1) (drawable vfunc 0x5C(1) = flipped), at
/// (200, 0x71), motion +0x88 + 0 (FUN_02168304), DrawPrio 0x60000, parented to +0x28.</item>
/// <item>Music: +0x76 bit 0 → 0x30, else 0x31 (FUN_020734E0 + FUN_0207361C). Display 0x0203B3E4: +0x8E8 = 4 (BG2),
/// +0x8EC = 0x10 (OBJ), +0x8F0 = 1, +0x8C0 = +0x8C4 = 8 (alpha blend).</item>
/// <item>Task 0x021682A0 (from the create on): once more than 0xE1808 OS ticks have passed since the create (+0x48), the
/// banner's motion plays (vfunc 0x6C), the character's motion becomes +0x19 (cleared) or +0x1A (FUN_02168304), the
/// +0x3C callback runs, then task 0x02168328: when the banner's motion has ended (vfunc 0x68) the +0x40 callback runs
/// and the task sleeps.</item>
/// </list>
/// The character's effects (CommonEffect_Init(+0x28)) are <see cref="CharaDisplay"/>. Calls without a counterpart here:
/// vfunc 0xAC(0) on the slide motions clears their loop bit (0x0204AD50: +0x32 bit 1; the slides play once), the 0x80 of
/// CommonPaletteAnime_Load is the palette tasks' run-list priority (0x0206AD90: &lt;&lt; 12, vfunc 0xA0), and the BG node +0x18's
/// vfunc 0x6C in FUN_02168274 plays a motion BG widgets do not have.
/// </summary>
public sealed class ResultMissionPanel
{
    /// <summary>Static initializer 0x0216B4C0: the position vectors 0x0216D9EC + 12·i (pixels).</summary>
    public static readonly (int X, int Y)[] Positions =
    [
        (0x80, 0), (0x80, 0x48), (0xAC, 0x9C), (0x80, 0x48), (0xA6, 0xB0), (0xAE, 0xB0), (200, 0xB0),
        (0x76, 0x84), (0xA6, 0x84), (0xD6, 0x84), (0x76, 0x96), (0xA6, 0x96), (0xD6, 0x96), (200, 0x71),
    ];

    /// <summary>0x021682A0: the banner waits until more than this many OS ticks have passed since the create.</summary>
    public static readonly TimeSpan BannerDelay = OsTicks.ToTime(0xE1808);

    public const int LayerG3 = 0, LayerObj = 1;
    private const int Digit = 0x804012, SmallDigit = 0x804008, Colon = 0x80401C, Minus = 0x80401D;

    private readonly JusGame _game;
    private readonly ResourceManager _res;
    private readonly DstxBank _bank;
    private readonly AlmtMotionSet _motions;
    private readonly TileBackground _info, _result, _chara;
    private readonly Widget _infoNode = new();
    private readonly List<PaletteAnimation> _paletteAnims = [];
    private readonly TimeSpan _created;
    private readonly ResultScreenCompositor _compositor = new();
    private Ov06CharaSprite? _charaSprite;
    private int _charaBase = -1;
    private readonly CharaDisplay _display;
    private bool _bannerStopped = true;
    private int _task;                                                   // 0 = 0x021682A0, 1 = 0x02168328, 2 = asleep

    public Stage Stage { get; } = new();
    /// <summary>+0x20.</summary>
    public Widget Group { get; } = new();
    /// <summary>+0x24 (slides in from the left).</summary>
    public Widget Left { get; } = new();
    /// <summary>+0x28 (slides in from the right).</summary>
    public Widget Right { get; } = new();
    /// <summary>+0x2C.</summary>
    public SpriteWidget Banner { get; }
    public bool Cleared { get; }
    /// <summary>+0x75.</summary>
    public int DisplayKind { get; }
    /// <summary>+0x50.</summary>
    public int Character { get; }
    public int Music { get; }
    /// <summary>The digit sprites of the main number (score / time / count) and of the six J Power columns.</summary>
    public IReadOnlyList<SpriteWidget> Number { get; }
    public IReadOnlyList<IReadOnlyList<SpriteWidget>> JPower { get; }
    public CustomWidget? Chara { get; private set; }
    /// <summary>+0x3C / +0x40.</summary>
    public Action? OnBanner { get; set; }
    public Action? OnBannerEnd { get; set; }
    public bool BannerShown => !_bannerStopped;
    public bool BannerEnded => _task == 2;

    public ResultMissionPanel(JusGame game, int param)
    {
        if (param is not (0 or 1)) throw new ArgumentOutOfRangeException(nameof(param));
        _game = game;
        var p = game.Platform;
        var stage = game.Globals.Stage.Raw;
        _res = new ResourceManager(p.Assets);
        foreach (var arc in new[] { "result/result.aar", "result/result_c00.aar", "result/result_c01.aar", "result/result_c02.aar", "result/result_c10.aar" })
            _res.Mount(arc);                                                         // table 0x0216D9D8
        var rules = Ov06.RuleMessData.Load(_res);                                    // RuleData_Create
        Character = (sbyte)stage[0x12];                                              // DAT_020AFEEE
        Cleared = (stage[8] & 1) != 0;                                               // DAT_020AFEE4
        DisplayKind = rules.TimeKind(BitConverter.ToInt32(game.Globals.Battle.Raw, 0x10));   // FUN_0216446C(RuleData, DAT_020AFEA0)
        int score = BitConverter.ToInt16(stage, 0x16);                               // DAT_020AFEF2
        int count = BitConverter.ToInt32(stage, 0x30);                               // DAT_020AFF0C
        var (min, sec, hundredths) = Time(count);                                    // FUN_020707DC

        _bank = new DstxBank(_res.Read(0x804000, (byte)'@'));
        _motions = new AlmtMotionSet(_res.Read(0x804000, (byte)'A'));

        // nodes (+0x20, +0x28, +0x24) with their code-built slides
        Stage.Add(Group);
        Stage.Add(Right);
        Stage.Add(Left);
        Slide(Right, 0x100000);
        Slide(Left, unchecked((int)0xFFF00000));

        // BG layers (FUN_0216840C) and the info/bg scroll controller
        _info = new TileBackground(DsigImage.Load(_res, "info/bg.dig"), AltmMap.Load(_res, "info/bg.atm"));
        Stage.Add(_infoNode);
        _infoNode.Attach(Tween.Position(_infoNode, 0x100000, unchecked((int)0xFFF00000), 0x400, Tween.FlagWrap, repeat: true));
        string g = Cleared ? "result/g_result_win" : "result/g_result_lose";
        _result = new TileBackground(DsigImage.Load(_res, g + ".dig"), AltmMap.Load(_res, g + ".atm"));
        // FUN_02167724 +0x74 == 1: original J Arena palette overrides.
        if (param == 1)
        {
            Scenes.Ov07.CommuMenuTopPage.ApplyNcl(_result.Image,
                _res.Read(Cleared ? "result/a_result_win.ncl" : "result/a_result_lose.ncl"));
            Scenes.Ov07.CommuMenuTopPage.ApplyNcl(_info.Image,_res.Read("JArena/arena_bg.ncl"));
        }
        var names = game.Tables?.BattleCharaNames;
        string? charaName = names is not null && (uint)Character < (uint)names.Length ? names[Character].Name : null;
        if (charaName is null) throw new InvalidDataException($"result character {Character} not in the arm9 table 0x020924B0");
        _chara = new TileBackground(DsigImage.Load(_res, "result/" + charaName + ".dig"), AltmMap.Load(_res, "result/" + charaName + ".atm"));

        // the main number by +0x75
        var number = new List<SpriteWidget>();
        int label;
        if (DisplayKind == 0)
        {
            label = 0x804005;
            if (score < -999 || score > 999) score = 999;
            for (int k = 0; k < 4; k++) number.Add(Sprite(Minus, 0xD2, Positions[5].X + 10 * k, Positions[5].Y, Right, LayerG3));
            int v = score;
            if (v < 0) v = -v;
            else number[0].Visible = false;
            int shown = Digits(v, number.GetRange(1, 3), 3, Digit, false);
            number[0].X += (3 - shown) * 0xA000;
        }
        else if (DisplayKind == 1)
        {
            label = 0x804004;
            if (min is < 0 or > 99) min = 99;
            if (sec is < 0 or > 99) sec = 99;
            if (hundredths is < 0 or > 99) hundredths = 99;
            for (int k = 0; k < 8; k++) number.Add(Sprite(Colon, 0xD2, Positions[4].X + 10 * k, Positions[4].Y, Right, LayerG3));
            Digits(min, number.GetRange(0, 2), 2, Digit, true);
            Digits(sec, number.GetRange(3, 2), 2, Digit, true);
            Digits(hundredths, number.GetRange(6, 2), 2, Digit, true);
        }
        else if (DisplayKind == 2)
        {
            label = 0x804004;
            if (count is < 0 or > 99) count = 0;
            for (int k = 0; k < 2; k++) number.Add(Sprite(Digit, 0xD2, Positions[6].X + 10 * k, Positions[6].Y, Right, LayerG3));
            if (Digits(count, number, 2, Digit, false) == 1)
                number[1].SetPixelPosition(Positions[6].X + 5, Positions[6].Y);          // FUN_0215E750 + 0x5000, FUN_0214F784
        }
        else throw new InvalidDataException($"rulemess.bin display kind {DisplayKind} is not handled by ResultMission_Create");
        Number = number;

        // +0x74 == 0: the header and the label
        var header = Sprite(0x804000 + param, 0xD3, Positions[0].X, Positions[0].Y, null, LayerG3);
        Group.Add(header);
        Sprite(label + 2*param, 0xD3, Positions[2].X, Positions[2].Y, Right, LayerG3);

        // the banner and the OBJ effects
        Banner = Sprite(Cleared ? 0x804002 : 0x804003, 0xD1, Positions[1].X, Positions[1].Y, null, LayerG3);
        Stage.Add(Banner);
        if (Cleared)
        {
            var bank = Obj(0x800000, 0xE1, Positions[3], Left, out var b0);
            Obj(0x800001, 0xE0, Positions[3], Left, out _, bank, b0);
            _paletteAnims.AddRange(PaletteAnimation.Load(bank.Texture, _res.Read("result/result_c00.bin")));
        }
        else
        {
            var b1 = Obj(0x801000, 0xE1, Positions[3], Left, out _);
            _paletteAnims.AddRange(PaletteAnimation.Load(b1.Texture, _res.Read("result/result_c01.bin")));
            var b2 = Obj(0x802000, 0xE0, Positions[3], Left, out _);
            _paletteAnims.AddRange(PaletteAnimation.Load(b2.Texture, _res.Read("result/result_c02.bin")));
        }

        // the six J Power columns
        var jp = new List<IReadOnlyList<SpriteWidget>>();
        for (int i = 0; i < 6; i++)
        {
            int v = BitConverter.ToInt16(stage, 0x60 + 2 * i);                       // DAT_020AFF3C
            if (v is < 0 or > 999) v = 999;
            var (x0, y0) = Positions[7 + i];
            var col = new List<SpriteWidget>();
            for (int k = 0; k < 3; k++) col.Add(Sprite(SmallDigit, 0xD2, x0 + 10 * k, y0, Right, LayerG3));
            Digits(v, col, 3, SmallDigit, false);
            int x = x0 << 12;
            foreach (var s in col)
            {
                s.X = x;
                s.Y = y0 << 12;
                x += s.Visible ? 0xA000 : 0x5000;
            }
            jp.Add(col);
        }
        JPower = jp;

        _display = new CharaDisplay(game, _res, Right);                              // CommonEffect_Init(+0x28)
        CreateChara();

        Music = Cleared ? 0x30 : 0x31;
        game.PlayMusic(Music, 0);                                                    // FUN_020734E0 + FUN_0207361C
        _created = p.Clock;                                                          // OS_GetTick → +0x48
    }

    /// <summary>The ALMT-less slide built in the create: x = <paramref name="from"/> at frame 0, 0 at frame 8, 'LI';
    /// then x = from and the motion stopped (vfunc 0x70) until FUN_02168274 plays it.</summary>
    private static void Slide(Widget w, int from)
    {
        var dm = new DynamicMotionSet();
        w.DynamicMotions = dm;
        w.X = from;
        dm.AddPositionKey(w, 0);
        w.X = 0;
        dm.AddPositionKey(w, 8);
        dm.SetCurve(LinearInterpolator.Linear);
        w.X = from;
    }

    /// <summary>FUN_021684C0 (sprite from bank 0x804000).</summary>
    private SpriteWidget Sprite(int motion, int prio, int x, int y, Widget? parent, int layer)
    {
        var s = new SpriteWidget(_bank, _motions, motion) { DrawPrio = prio << 12, Layer = layer };
        s.SetPixelPosition(x, y);
        parent?.Add(s);
        return s;
    }

    /// <summary>FUN_021684C0 on display 0x0203B3E4 with the bank of the motion's group.</summary>
    private DstxBank Obj(int motion, int prio, (int X, int Y) pos, Widget parent, out AlmtMotionSet motions,
        DstxBank? bank = null, AlmtMotionSet? known = null)
    {
        int id = motion & ~0xFFF;
        bank ??= new DstxBank(_res.Read(id, (byte)'@'));
        motions = known ?? new AlmtMotionSet(_res.Read(id, (byte)'A'));
        var s = new SpriteWidget(bank, motions, motion) { DrawPrio = prio << 12, Layer = LayerObj };
        s.SetPixelPosition(pos.X, pos.Y);
        parent.Add(s);
        return bank;
    }

    /// <summary>FUN_0216835C(value, sprites, n, base, showZeros): digit i = value / 10^(n−1−i) (FUN_0200D12C) as motion
    /// base + digit; a leading zero is hidden unless <paramref name="showZeros"/>; the last sprite is always shown.
    /// Returns the number of digits counted from the first non-zero one.</summary>
    public static int Digits(int value, IReadOnlyList<SpriteWidget> sprites, int n, int baseMotion, bool showZeros)
    {
        int div = 1, shown = 0;
        for (int i = 1; i < n; i++) div *= 10;
        for (int i = 0; i < n; i++)
        {
            int d = value / div;
            sprites[i].SetMotion(baseMotion + d);
            if (d == 0 && !showZeros) sprites[i].Visible = false;
            else
            {
                showZeros = true;
                value -= div * d;
                shown++;
            }
            div /= 10;
        }
        sprites[n - 1].Visible = true;
        return shown;
    }

    /// <summary>FUN_020707DC(frames): minutes = frames / 60 / 60, seconds = frames / 60 % 60, hundredths =
    /// ((int)((float)frames / 60.0f · 4096.0f) − (frames / 60)·4096 + 0x14)·100 / 4096 (FUN_0200C954 int→float,
    /// FUN_0200C5AC divide, FUN_0200C9E4 multiply, FUN_0200C8E0 float→int; the final shift rounds toward zero).</summary>
    public static (int Min, int Sec, int Hundredths) Time(int frames)
    {
        int s = frames / 60;
        int m = s / 60;
        int fx = (int)((float)frames / 60.0f * 4096.0f);
        int h = (fx - s * 0x1000 + 0x14) * 100;
        return (m, s - m * 60, (h + (int)((uint)(h >> 11) >> 20)) >> 12);
    }

    /// <summary>CharaData_Create(3, +0x50, 0x0203B3E4, 0, 1) as FUN_02074728 loads it (archive found by the table's base,
    /// as <see cref="Ov00.TopMenuChara"/> does).</summary>
    private void CreateChara()
    {
        var sprite = LoadChara(_game, _res, Character, "ResultMission", out int baseId, out var motions);
        if (sprite is null) return;
        sprite.SetFacing(true, CharaDisplay.FacingSwap(_game, Character));             // FUN_0207506C(chara, 1)
        _charaSprite = sprite;
        _charaBase = baseId;
        Chara = Right.Add(new CustomWidget((w, screen) =>
        {
            var (wx, wy) = w.WorldPosition;
            sprite.Draw(screen, wx >> 12, wy >> 12);
        }) { Layer = LayerObj, DrawPrio = 0x60000 });
        Chara.SetPixelPosition(Positions[13].X, Positions[13].Y);
        _display.Add(sprite, motions!, baseId, Chara);
        CharaMotion(0);                                                               // FUN_02168304(chara, 0)
    }

    /// <summary>CharaData_Create(3, character, 0x0203B3E4, …) through FUN_02074728: the archives "chr/" + name (found by
    /// the arm9 table 0x020924B0's base &amp; 0xFFFF00, as <see cref="Ov00.TopMenuChara"/> does), bank and motions at that
    /// base. Shared by ResultMission and Result.</summary>
    internal static Ov06CharaSprite? LoadChara(JusGame game, ResourceManager res, int character, string who, out int baseId)
        => LoadChara(game, res, character, who, out baseId, out _);

    internal static Ov06CharaSprite? LoadChara(JusGame game, ResourceManager res, int character, string who, out int baseId,
        out AlmtMotionSet? motions, bool archives = true)
    {
        baseId = -1;
        motions = null;
        var names = game.Tables?.BattleCharaNames ?? throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");
        if ((uint)character >= (uint)names.Length) { game.Platform.Log($"{who}: character {character} not in the table"); return null; }
        int b = (int)(names[character].Base & 0xFFFF00);                                // +0x88
        string? arc = Ov06CharaArchives.FindByBase(game.Platform.Assets, b);
        if (arc is null) { game.Platform.Log($"{who}: no archive for character {character}"); return null; }
        if (archives) res.Mount("chr/ChrArc.aar");                                      // else the scene has it open
        res.Mount(arc);
        try { res.Mount(arc[..^4] + "c.aar"); } catch (IOException) { }
        var bank = new DstxBank(res.Read(b, (byte)'@'), id => res.Read(id, (byte)'B'));
        motions = new AlmtMotionSet(res.Read(b, (byte)'A'));
        baseId = b;
        return new Ov06CharaSprite(bank, motions, b);
    }

    /// <summary>FUN_02168304: motion +0x88 + n (FUN_02023894) played.</summary>
    private void CharaMotion(int n)
    {
        if (_charaSprite is not null) _display.SetMotion(_charaSprite, _charaBase + n);
    }

    public Ov06CharaSprite? CharaSprite => _charaSprite;

    /// <summary>The character's live effects.</summary>
    public IReadOnlyList<BattleEffect> CharaEffects => _display.Effects;

    public int CharaMotionId => _charaSprite?.MotionId ?? -1;

    /// <summary>FUN_02168274: the motions of +0x18 (none), +0x24 and +0x28 play (vfunc 0x6C).</summary>
    public void Start()
    {
        foreach (var w in new[] { Left, Right })
        {
            w.DynamicMotions!.Bind(0);
            w.DynamicMotions.Restart();
        }
    }

    /// <summary>One frame: the ResultMission task, then the widget tree and the palette animations.</summary>
    public void Update()
    {
        if (_task == 0 && _game.Platform.Clock - _created > BannerDelay)            // 0x021682A0
        {
            _bannerStopped = false;
            Banner.SetMotion(Banner.MotionId);                                       // vfunc 0x6C
            CharaMotion(Cleared ? 0x19 : 0x1A);
            OnBanner?.Invoke();
            _task = 1;
        }
        else if (_task == 1 && Banner.Actor.Ended)                                  // 0x02168328
        {
            _task = 2;
            OnBannerEnd?.Invoke();
        }
        Stage.Update();
        _display.Update();
        if (_bannerStopped) Banner.SetMotion(Banner.MotionId);                      // stopped (vfunc 0x70): frame 0
        foreach (var a in _paletteAnims) a.Update();
    }

    /// <summary>The main engine screen: BG0 3D priority 0, BG1 info/bg (3, drawn opaque over the black backdrop), BG2 the result
    /// plate (2), BG3 the character picture (1); BG2/BG3 scroll with node +0x24.</summary>
    public void Draw(IScreen screen)
    {
        int lx = Left.X >> 12;
        _info.ScrollX = -(_infoNode.X >> 12);
        _info.ScrollY = -(_infoNode.Y >> 12);
        _result.ScrollX = _chara.ScrollX = -lx;
        _compositor.Compose(screen, 0,
        [
            new(1, 3, s => _info.Draw(s)),
            new(2, 2, s => _result.DrawOver(s)),
            new(3, 1, s => _chara.DrawOver(s)),
        ], Stage, LayerObj, LayerG3, new(4, 0x10, 1, 8, 8), _display);
    }

    /// <summary>FUN_021681D8's sound part: BGM 0x30/0x31 faded out (FUN_0207367C(8)), then FUN_020735E4.</summary>
    public void Destroy()
    {
        if (Music is 0x30 or 0x31) _game.Platform.Sound.FadeOutMusic(8);
        _game.Platform.Sound.ReleaseSceneSoundData();      // FUN_020735E4
    }
}
