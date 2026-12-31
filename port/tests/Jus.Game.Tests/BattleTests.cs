using Jus.Game;
using Jus.Game.Engine;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

public sealed class BattleTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    public BattleTests() => _game = new JusGame(_p, new TestExternals());

    internal static byte[] CpuDeckStatic(string path) => CpuDeck(path);
    private static byte[] CpuDeck(string path)
    {
        var a = new AlarArchive(Dscp.Unpack(RomAssetsForTests.Instance.Read("deck/Deck.aar")));
        return a.Read(a.Find(path)!);
    }

    private int Run(BattleScene s, Func<int, PadButtons>? input = null, int limit = 400)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, input?.Invoke(n) ?? 0, false, 0, 0);
            _p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    private BattleScene Create(int stage = 0, int kind = 0)
    {
        var decks = new byte[]?[] { CpuDeck("deck/jadv/001.bin"), CpuDeck("deck/jadv/002.bin") };
        return new BattleScene(_game, new BattleSetup(kind, 2, 0, stage, 0, decks), new Ov06Arm9StageTable(Arm9.Value));
    }

    [Fact]
    public void CharacterBasesDeriveFromKomaData()
    {
        var komas = Ov06KomaTable.Load(RomAssetsForTests.Instance);
        // compare with the arm9 table 0x020924B4 for every battle character (read at test time, not copied)
        var arm9 = Arm9.Value;
        foreach (int c in komas.Records.Where(k => k.Kind == 0).Select(k => k.Character).Distinct())
        {
            int expected = BitConverter.ToInt32(arm9, 0x924B4 + c * 8) & 0xFFFF00;
            Assert.Equal(expected, komas.BattleCharacterBase(c));
        }
        Assert.Equal("chr/bb_b_01.aar", Ov06CharaArchives.FindByBase(RomAssetsForTests.Instance, 0x084100));
    }

    [Fact]
    public void DeckOrderPutsFlaggedBattleKomaFirst()
    {
        var komas = Ov06KomaTable.Load(RomAssetsForTests.Instance);
        var deck = new Ov06Deck(CpuDeck("deck/jadv/001.bin"));
        var order = deck.BuildOrder(komas);
        Assert.NotEmpty(order);
        // slot 2 (koma 0x36C) carries flag 0x10 and is a battle koma
        Assert.Equal(0x36C, order[0].Id);
        Assert.Equal(0, deck.StartingKoma(komas)!.Value.Kind);
    }

    [Fact]
    public void StageAndCharactersLoadAndDraw()
    {
        var s = Create();
        Assert.Equal("bg_es", s.StageName);
        Assert.All(s.Fighters, f => Assert.NotNull(f));
        // bg_es start positions (map info +8/+0x18): 0x1A000 / 0x26000, y 0x2A000 − 1
        Assert.Equal(0x1A000, s.Fighters[0]!.X);
        Assert.Equal(0x29FFF, s.Fighters[0]!.Y);
        Assert.False(s.Fighters[0]!.Sprite.Flipped);
        Assert.True(s.Fighters[1]!.Sprite.Flipped);
        // the camera follows the local player (FUN_02152078 at create); its task (0x99000) places node A in the first
        // world frame, before the first draw: the camera point is the screen centre (128, 120)
        Assert.Equal((0x1A000 >> 8, 0x29FFF >> 8), (s.CameraX, s.CameraY));
        _pStatic = _p; _prev = default;
        Step(s, 0);
        Assert.Equal((128, 120), s.ToScreen(s.CameraX, s.CameraY));
        Run(s, limit: 30);
        var px = _p.TopScreen.Pixels.ToArray();
        Assert.True(px.Distinct().Count() > 16, "the stage and characters draw");
    }

    private static void RunTo(BattleScene s, Func<bool> until, int limit = 2000, Func<int, PadButtons>? input = null)
    {
        for (int n = 0; n < limit && !until() && !s.Finished; n++) Step(s, input?.Invoke(n) ?? 0);
    }

    private static InputState _prev;
    private static void Step(BattleScene s, PadButtons held)
    {
        _prev = InputState.Next(_prev, held, false, 0, 0);
        _pStatic!.Input = _prev;
        s.Update();
    }
    private static FakePlatform? _pStatic;

    [Fact]
    public void ThePauseMenuEndsTheBattle()
    {
        var s = Create();
        _pStatic = _p; _prev = default;
        RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
        Assert.Equal(BattleFlow.State.Main, s.Flow!.Current);
        var deckPixels = _p.BottomScreen.Pixels.ToArray();
        Step(s, PadButtons.Start); Step(s, 0);
        Assert.True(s.Flow.Pause.Paused);
        var menuPixels = _p.BottomScreen.Pixels.ToArray();
        Assert.False(deckPixels.AsSpan().SequenceEqual(menuPixels));
        Assert.True(menuPixels.Distinct().Count() > 8, "pause art replaces the deck");
        Step(s, PadButtons.Down); Step(s, 0);
        menuPixels = _p.BottomScreen.Pixels.ToArray();
        Step(s, PadButtons.A); Step(s, 0);
        var after = _p.BottomScreen.Pixels.ToArray();
        Assert.InRange(after.Zip(menuPixels).Count(x => x.First != x.Second), 0, after.Length / 10);    // the menu stays (0x0214F0D8)
        RunTo(s, () => false);
        Assert.True(s.Finished);
        Assert.InRange(_game.Globals.Director.ExitCode, 1, 3);           // quit / deck select / retry (pause item kinds)
    }

    [Fact]
    public void TheStripsLieInFrontOfTheStartSign()
    {
        var s = Create();
        _pStatic = _p; _prev = default;
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        object Field(object o, string name) => o.GetType().GetField(name, Hidden)!.GetValue(o)!;
        var overlays = Field(s, "_battleOverlays");
        var strips = (List<(SpriteWidget Widget, bool Right)>)Field(overlays, "_bands");
        RunTo(s, () => strips.Any(b => b.Widget.Visible));
        var sign = (SpriteWidget)Field(overlays, "_start");
        Assert.True(sign.Visible);
        Assert.All(strips, b => Assert.Equal((sign.DrawPrio, true), (b.Widget.DrawPrio, b.Widget.Sequence > sign.Sequence)));   // 0x02153108
        int x = strips.First(b => b.Right).Widget.X;
        Step(s, 0); Step(s, 0);
        Assert.Equal(x + 0x6000, strips.First(b => b.Right).Widget.X);       // 3 pixels a frame (0x021536D8)
    }

    [Fact]
    public void StockRuleEndsWhenTheLocalDeckHasNoEligibleBattleKoma()
    {
        BitConverter.TryWriteBytes(_game.Globals.Battle.Raw.AsSpan(0x10), 0xA);
        var s = Create(kind: 1);
        var rules = s.Flow!.Rules;
        Assert.Equal(0xA, rules.Rule);
        rules.Enable();
        Assert.False(rules.Check());
        foreach (var koma in s.Decks[0]!.BattleKoma) koma.Flags |= BattleDeckKoma.FlagDown;
        Assert.True(rules.Check());
    }

    [Fact]
    public void TimeUpEndsTheBattle()
    {
        BitConverter.TryWriteBytes(_game.Globals.Battle.Raw.AsSpan(0x1C), 0x200);   // 0x020AFEAC time limit
        var s = Create();
        _pStatic = _p; _prev = default;
        RunTo(s, () => false, limit: 3000);
        Assert.True(s.Finished);
        Assert.Contains(_game.Globals.Director.ExitCode, new[] { 0, 4 });
    }

    [Fact]
    public void TheLocalCharacterStandsOnTheFloorAndWalks()
    {
        var s = Create();
        _pStatic = _p; _prev = default;
        RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
        var me = s.Fighters[0]!;
        RunTo(s, () => false, limit: 30);
        Assert.NotEqual(0u, me.Contact & BattleStageCollision.Grounded);  // on the stage floor, not falling
        int y = me.Y, x = me.X;
        RunTo(s, () => false, limit: 40, input: _ => PadButtons.Right);
        Assert.True(me.X > x + (20 << 8), $"walked right: {x >> 8} → {me.X >> 8}");
        Assert.Equal(1, me.Chara!.Slot.Id);                                  // walk state
        Assert.Equal(y, me.Y);
    }

    [Fact]
    public void WithoutAStageTableTheSceneStillRuns()
    {
        var decks = new byte[]?[] { CpuDeck("deck/jadv/001.bin"), null };
        var s = new BattleScene(_game, new BattleSetup(0, 2, 0, 0, 0, decks), null);
        Assert.Null(s.StageName);
        Assert.Null(s.Fighters[1]);
        _pStatic = _p; _prev = default;
        RunTo(s, () => false, limit: 60);
        Assert.False(s.Finished);
    }

    [Fact]
    public void AnAttackNextToTheOpponentDamagesIt()
    {
        var s = Create();
        _pStatic = _p; _prev = default;
        RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
        RunTo(s, () => false, limit: 30);
        var me = s.Fighters[0]!; var foe = s.Fighters[1]!;
        // stand right next to the opponent, facing it
        me.Move.X = me.Move.PrevX = foe.X - (24 << 8);
        RunTo(s, () => false, limit: 10);
        var deck = s.Decks[1]!.Current!;
        int hp = deck.Hp;
        var log = new System.Text.StringBuilder();
        bool attacked = false, damaged = false;
        for (int n = 0; n < 90; n++)
        {
            Step(s, n < 2 ? PadButtons.B : 0);
            attacked |= me.Chara!.Slot.Id == 9 && me.Sprite.MotionId == me.Base + 0x1E;   // ground attack (table 0x021712B8)
            damaged |= foe.Chara!.Slot.Id == 8;
            log.Append($"{n}:{me.Chara.Slot.Id}/{me.Sprite.MotionId:X}@{me.Sprite.Frame} foe {foe.Chara.Slot.Id} hp {deck.Hp}; ");
        }
        Assert.True(attacked, log.ToString());
        Assert.True(damaged, log.ToString());
        Assert.True(deck.Hp < hp, log.ToString());
        int after = deck.Hp;
        RunTo(s, () => false, limit: 40);
        Assert.Equal(after, deck.Hp);                                       // one hit per attack
        Assert.Equal(0, foe.Chara!.Slot.Id);                                // back to stand
    }

    private static uint CpuSeed = 1;

    [Fact]
    public void ALongCpuBattleKeepsItsCollisionTable()
    {
        // FUN_02157450 resets the props (FUN_0207A878) before every motion, so FUN_0207A098 can evict work entries;
        // without it the 8-entry table filled and the battle threw after a while
        _game.Globals.Battle.Raw[0x32] = 3;                                     // both players are CPUs
        _game.BattleRandom.Seed(7);
        try
        {
            var s = Create();
            _pStatic = _p; _prev = default;
            RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
            for (int n = 0; n < 3000 && !s.Finished; n++) Step(s, 0);
        }
        finally { _game.Globals.Battle.Raw[0x32] = 0; }
    }

    [Fact]
    public void ACpuPlayerIsBoundAndThinks()
    {
        _game.Globals.Battle.Raw[0x32] = 2;                                     // 0x020AFEC2: player 1 is a CPU
        _game.BattleRandom.Seed(CpuSeed);                                       // FUN_02030F24 (the game seeds it from OS_GetTick)
        var s = Create();
        try
        {
            Assert.NotNull(s.Ai);
            Assert.Equal(2, s.Ai!.Flags34 & 3);                                  // 0x02173024 sets bit p for CPUs only
            Assert.NotNull(s.Ai.Players[1].State);
            _pStatic = _p; _prev = default;
            RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
            var cpu = s.Fighters[1]!;
            int x0 = cpu.X;
            var states = new HashSet<int>();
            uint pressed = 0;
            var steps = new HashSet<string>();
            var moves = new HashSet<string>();
            for (int n = 0; n < 600 && !s.Finished; n++)
            {
                Step(s, 0);
                states.Add(cpu.Chara!.Slot.Id);
                pressed |= s.Ai.Pad(1).Current;
                steps.Add($"{s.Ai.Players[1].Action}:{s.Ai.Players[1].F39}:{s.Ai.Players[1].F3A}");
                if (s.Ai.Players[1].Deck?.Current?.Move is { } mv) moves.Add($"m{mv.Mode}p{mv.Path.Count}");
            }
            // the CPU drives its character through the virtual pad: it presses something and the character acts
            Assert.True(pressed != 0, $"the CPU never pressed a button; actions/steps seen {string.Join(",", steps)}, moves {string.Join(",", moves)}");
            Assert.True(cpu.X != x0 || states.Count > 1, $"x {x0}->{cpu.X}, states {string.Join(",", states)}");
        }
        finally { _game.Globals.Battle.Raw[0x32] = 0; }
    }

    [Fact]
    public void TheSpecialGaugeHasALevelLimitAndFills()
    {
        var s = Create();
        var deck = s.Decks[0]!;
        // FUN_02077610: +1 per koma whose size nibble is not 3 and that is not a help koma, +1 more for battle koma (≤ 0x10)
        int expected = 0;
        foreach (var k in deck.Nodes)
            if (k.Node.Koma.LowNibble != 3 && k.Kind != 2) expected = Math.Min(expected + (k.Kind == 0 ? 2 : 1), 0x10);
        Assert.True(expected > 0);
        Assert.Equal(expected, deck.GaugeLevelMax);
        Assert.Equal(Math.Min(0x10, expected), deck.GaugeLevel);                // FUN_020769CC: +0x5CD = min(0x10, +0x5CC)
        Assert.All(deck.Nodes.Where(k => k.Kind == 0), k => Assert.True(k.Regen > 0));   // FUN_02077C0C: +0x49 (chr_b, 0 → 4)
        deck.GaugeLevel = 0;
        deck.AddGauge(0x6400 + 0x100);                                          // FUN_020781E4: one level and a bit
        Assert.Equal(1, deck.GaugeLevel);
        Assert.Equal(0x100, deck.Gauge);
    }

    [Fact]
    public void TheKomaInPlayEarnsGaugeWhileTheBattleRuns()
    {
        var s = Create();
        _pStatic = _p; _prev = default;
        RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
        var deck = s.Decks[0]!;
        var cur = deck.Current!;
        // FUN_02077D40: the koma in play gets +0x4B + +0x4C gauge per frame once the deck callback answers code 0xC
        // with 1 (FUN_021574CC: 1 except in states 8 / 0x17–0x19)
        int perFrame = cur.GaugeInPlayA + cur.GaugeInPlayB;
        int Total() => deck.GaugeLevel * 0x6400 + deck.Gauge;
        int before = Total();
        RunTo(s, () => false, limit: 60);
        if (perFrame > 0) Assert.True(Total() > before, $"{before} -> {Total()} (+{perFrame}/frame)");
        else Assert.True(deck.GaugeLevelMax > 0);
    }

    [Fact]
    public void AWhiffedAttackPlaysItsNoteSounds()
    {
        var s = Create();
        _pStatic = _p; _prev = default;
        RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
        RunTo(s, () => false, limit: 30);
        var me = s.Fighters[0]!; var foe = s.Fighters[1]!;
        Assert.True(Math.Abs(foe.X - me.X) > (64 << 8));                        // nothing to hit
        _p.SoundLog.Effects.Clear();
        for (int n = 0; n < 60; n++) Step(s, n < 2 ? PadButtons.B : 0);
        // note type 4 sub 0 (0x021569CC): FUN_0207342C(0x7A, s16 +2); no hit happened, so these come from the notes
        Assert.Contains(_p.SoundLog.Effects, e => e.Id == 0x7A);
    }

    [Fact]
    public void BodyPushFollowsFun02080510()
    {
        BattleHitObject Obj(int x, int y) { var o = new BattleHitObject(); o.Move.X = x; o.Move.Y = y; return o; }
        BattleHitBox Box(BattleHitObject o) => new() { Owner = o, Flags14 = 0x20000500 };
        var a = Obj(0x1000, 0x2000); var b = Obj(0x1800, 0x1000);
        BattleHitResolver.BodyPush([new BattleHitPair(Box(a), Box(b), 2)]);
        Assert.Equal((-0x80, 0x60), ((int)a.Move.Ax, (int)a.Move.Ay));            // A left of B, below it
        var c = Obj(0x1000, 0x1000); var d = Obj(0x1000, 0x1000);
        BattleHitResolver.BodyPush([new BattleHitPair(Box(c), Box(d), 2)]);
        Assert.Equal((0x1001, 0xFFF), (c.Move.X, d.Move.X));                     // FUN_020804E8 on both
        Assert.Equal(0x100u, c.Move.Flags & 0x100);
        var e = Obj(0x1000, 0); var f = Obj(0x1000, 0);
        BattleHitResolver.BodyPush([new BattleHitPair(Box(e), Box(f), 0x21)]);    // ended contact
        Assert.Equal(0x1000, e.Move.X);
    }

    [Fact]
    public void AKoSwitchesToTheNextKomaAndTheCharacterGetsUp()
    {
        var s = Create();
        _pStatic = _p; _prev = default;
        RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
        RunTo(s, () => false, limit: 30);
        var me = s.Fighters[0]!; var foe = s.Fighters[1]!;
        me.Move.X = me.Move.PrevX = foe.X - (24 << 8);
        RunTo(s, () => false, limit: 10);
        var deck = s.Decks[1]!;
        var first = deck.Current!;
        first.Hp = 1;
        int koHp = 1;
        int firstBase = foe.Base;
        var log = new System.Text.StringBuilder();
        var seen = new List<int>();
        for (int n = 0; n < 400; n++)
        {
            Step(s, n < 2 ? PadButtons.B : 0);
            koHp = Math.Min(koHp, first.Hp);
            int id = foe.Chara!.Slot.Id;
            if (seen.Count == 0 || seen[^1] != id) { seen.Add(id); log.Append($"{n}:{id:X} m{foe.Motion:X} base {foe.Base:X} cur {deck.Current?.Index}; "); }
        }
        Assert.Equal(0, koHp);                                                  // KO'd (a benched down koma then recovers
                                                                                // at +0x49·2 per frame, FUN_02077D40)
        Assert.NotEqual(0, first.Flags & BattleDeckKoma.FlagDown);
        Assert.Contains(0x18, seen);
        Assert.Contains(0x19, seen);
        Assert.NotSame(first, deck.Current);
        Assert.Equal(0, foe.Chara!.Slot.Id);                          // standing again with the next koma
        Assert.False(foe.Link!.KnockedOut);
        Assert.NotEqual(firstBase, foe.Base);                          // the next koma's character
    }

    [Fact]
    public void FallingIntoAPitRespawnsAtTheStartPoint()
    {
        var tables = JusTables.TryLoad(RomAssetsForTests.Instance)!;
        var stages = new Ov06Arm9StageTable(Arm9.Value);
        // the first stage with a pit cell (collision kind 7)
        int stage = -1, px = 0, py = 0;
        for (int st = 0; st < 36 && stage < 0; st++)
        {
            var res = new ResourceManager(RomAssetsForTests.Instance);
            string name = stages.Name(st)!;
            res.Mount("stage/stage.aar");
            res.Mount($"stage/{name}.aar");
            var col = new BattleStageCollision(res.Read($"stage/{name}.bin"), tables.BattleCollision!);
            for (int i = 0; i < col.CellCount; i++)
            {
                if (col.Kind(i) != 7) continue;
                stage = st; px = (i % 0x40) * 16 + 8; py = (i / 0x40) * 16 + 8;
                break;
            }
        }
        Assert.True(stage >= 0, "no stage with a pit");
        var s = Create(stage);
        _pStatic = _p; _prev = default;
        RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
        var foe = s.Fighters[1]!;
        var deck = s.Decks[1]!;
        var first = deck.Current!;
        foe.Move.X = foe.Move.PrevX = px << 8;
        foe.Move.Y = foe.Move.PrevY = (py - 24) << 8;
        var log = new System.Text.StringBuilder();
        var seen = new List<int>();
        bool respawned = false;
        int koHp = first.Hp;
        for (int n = 0; n < 400; n++)
        {
            koHp = Math.Min(koHp, first.Hp);
            Step(s, 0);
            int id = foe.Chara!.Slot.Id;
            if (seen.Count == 0 || seen[^1] != id) { seen.Add(id); log.Append($"{n}:{id:X} ({foe.X >> 8},{foe.Y >> 8}); "); }
            respawned |= id == 0x18 && foe.X == foe.RespawnX;
        }
        Assert.True(seen.Contains(0x17), $"stage {stage} pit ({px},{py}): {log}");
        Assert.True(respawned, log.ToString());
        Assert.Equal(0, koHp);                                         // the koma is lost (it recovers on the bench unless
                                                                       // the rules set +0x3C bit 0x2000, FUN_0215C488)
        Assert.Contains(0x19, seen);
        Assert.Equal(0, foe.Chara!.Slot.Id);
    }

    [Fact]
    public void Scene12RetryKinds()
    {
        var d = new DirectorWork { BattleKind = 6, Unk16 = 1 };
        Assert.Equal(7, BattleSetup.KindForScene12(d));
        Assert.Equal(0, d.Unk16);
        Assert.Equal(6, BattleSetup.KindForScene12(d));
    }
}
