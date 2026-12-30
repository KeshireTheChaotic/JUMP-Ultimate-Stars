using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The deck's choice mode (FUN_02078A04 / FUN_02076510's choice branch / FUN_02078A30), deck code 10 and the
/// kind-4 support's targeting (0x02169718), plus the 2026-11-30 checks of the out-of-range writes (FUN_02081A58 /
/// FUN_02080F14, ov11 +0x107, FUN_0216E3D0).</summary>
public sealed class BattleChoiceModeTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);

    public BattleChoiceModeTests() => _game = new JusGame(_p, new TestExternals());

    private sealed class Hook : IBattleDeckHook
    {
        public readonly List<(int Code, int A)> Calls = [];
        public int Request(BattleDeck deck, int code, BattleDeckKoma? koma, int a, int b) { Calls.Add((code, a)); return 0; }
    }

    private static int[] ChoiceTable() =>
        [.. Enumerable.Range(0, 5).Select(j => BitConverter.ToInt32(Tables.Value.ReadRange(0x0209F534u + (uint)j * 4, 4)))];

    private static BattleDeck Deck(int player, int count, Hook hook, Func<uint>? rnd = null) =>
        new(LoadPage())
        { Player = player, PlayerCount = count, Hook = hook, ChoiceTable = ChoiceTable(), Random = rnd ?? (() => 0) };

    private static Scenes.Ov05.ComicDeck LoadPage()
    {
        var page = new Scenes.Ov05.ComicDeck(KomaTable.Load(RomAssetsForTests.Instance), KomaShapes.Load(RomAssetsForTests.Instance));
        page.Load(BattleTests.CpuDeckStatic("deck/jadv/008.bin"));
        return page;
    }

    [Fact]
    public void TheQuadrantTableIsTheRomOne()
    {
        var t = ChoiceTable();
        Assert.Equal([0, 2, 1, 3], t[..4]);                                             // [(x >> 7)·2 + y / 0x60]
        Assert.True(t[4] > 3);                                                         // 0x0209F544: a pointer, never a player
    }

    [Fact]
    public void ATouchOnAnotherPlayersQuadrantPicksItOnRelease()
    {
        var hook = new Hook();
        var d = Deck(0, 4, hook);
        d.StartChoice(600);                                                            // FUN_02078A04
        Assert.True(d.ChoiceMode);
        Assert.Equal((8, -1, (short)600), (d.Cooldown, (int)d.Choice, d.ChoiceTimer));
        for (int i = 0; i < 8; i++) { d.ApplyInput(true, 200, 150); d.Step(); }      // +0x5FA counts down first
        Assert.Equal(0, d.Cooldown);
        Assert.Equal(-1, d.Choice);
        d.ApplyInput(false, 0, 0); d.Step();                                          // the touch was held through: no edge yet
        d.ApplyInput(true, 20, 20); d.Step();                                         // own quadrant (player 0): nothing
        Assert.Equal(-1, d.Choice);
        d.ApplyInput(false, 0, 0); d.Step();
        d.ApplyInput(true, 200, 150); d.Step();                                       // x ≥ 128, y ≥ 96 → [3] = player 3
        Assert.Equal(3, d.Choice);
        Assert.Empty(hook.Calls);                                                      // still touching
        d.ApplyInput(false, 0, 0); d.Step();                                          // released → code 10 with 3
        Assert.Equal([(10, 3)], hook.Calls);
        Assert.False(d.ChoiceMode);
        Assert.Equal(0, d.ChoiceTimer);
    }

    [Fact]
    public void APlayerPastTheCountIsNotPickable()
    {
        var hook = new Hook();
        var d = Deck(1, 2, hook);
        d.StartChoice(600);
        for (int i = 0; i < 8; i++) d.Step();
        d.ApplyInput(true, 20, 150); d.Step();                                        // [1] = player 2 ≥ count 2
        Assert.Equal(-1, d.Choice);
        d.ApplyInput(false, 0, 0); d.Step();
        d.ApplyInput(true, 20, 20); d.Step();                                         // [0] = player 0
        d.ApplyInput(false, 0, 0); d.Step();
        Assert.Equal([(10, 0)], hook.Calls);
    }

    [Fact]
    public void TheTimerPicksAtRandomSkippingTheOwnPlayer()
    {
        var hook = new Hook();
        var d = Deck(1, 3, hook, () => 4);                                             // 4 % 3 = 1 = own → 2
        d.StartChoice(10);
        for (int i = 0; i < 10; i++) d.Step();
        Assert.Empty(hook.Calls);
        d.Step();                                                                      // +0x5FC −1 < 0
        Assert.Equal([(10, 2)], hook.Calls);
        hook.Calls.Clear();
        var e = Deck(2, 3, hook, () => 5);                                             // 5 % 3 = 2 = own → 3 ≥ count → 0
        e.StartChoice(0);
        e.Step();
        Assert.Equal([(10, 0)], hook.Calls);
    }

    [Fact]
    public void EndChoiceLeavesTheModeWithTheCooldown()
    {
        var d = Deck(0, 2, new Hook());
        d.StartChoice(100);
        d.EndChoice();                                                                 // FUN_02078A30
        Assert.False(d.ChoiceMode);
        Assert.Equal(8, d.Cooldown);
    }

    private BattleScene? KindFourBattle()
    {
        var s = new BattleScene(_game, new BattleSetup(0, 2, 0, 0, 0, [BattleTests.CpuDeckStatic("deck/jadv/008.bin"),
            BattleTests.CpuDeckStatic("deck/jadv/002.bin")]), new Ov06Arm9StageTable(Arm9.Value));
        return s.Fighters[0]?.Link is null ? null : s;
    }

    private InputState _prev;
    private void Step(BattleScene s, bool touch = false, int x = 0, int y = 0)
    {
        _prev = InputState.Next(_prev, 0, touch, x, y);
        _p.Input = _prev;
        s.Update();
    }

    [Fact]
    public void AKindFourSupportGoesToThePlayerPickedInTheChoiceMode()
    {
        var s = KindFourBattle();
        Assert.NotNull(s);
        var deck = s!.Decks[0]!;
        var chrS = BattleChrSTable.Load(RomAssetsForTests.Instance);
        var koma = deck.Nodes.First(k => k.Kind == 1 && k.Node.Koma.ShapeGroup is 1 or 2 && chrS.Entry(k.Character, k.Node.Koma.ShapeGroup).Kind == 4);
        Assert.Equal(49, koma.Character);                                              // jadv/008: koma 590 (chr_s 49 type 2: kind 4)
        for (int i = 0; i < 300 && s.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        for (int i = 0; i < 30; i++) Step(s);
        deck.GaugeLevelMax = 4;
        deck.GaugeLevel = 2;
        var link = s.Fighters[0]!.Link!;
        Assert.Equal(0, deck.CallSupport(koma));                                       // code 7
        var sup = link.SupportObject;
        Assert.True(sup is not null, string.Join("|", _p.Logs.Where(l => l.Contains("upport"))));
        Assert.Equal(4, sup!.Kind);
        Assert.Equal(0xFF, sup.Target33);
        int frames = 0;
        for (; frames < 600 && !deck.ChoiceMode && link.SupportObject is not null; frames++) Step(s);
        Assert.True(deck.ChoiceMode, $"no note command 0 within {frames} frames");    // FUN_0215807C case 0 → FUN_02078A04
        Assert.True(deck.ChoiceTimer > 0);
        for (int i = 0; i < 8; i++) Step(s);                                           // the cooldown
        Step(s, true, 200, 40);                                                        // top-right quadrant: [2] = player 1
        Assert.Equal(-1, deck.Choice);                                                 // the character's task (0x85000) only stores the touch
        Step(s);
        Assert.Equal(1, deck.Choice);                                                  // the deck task (0x81000) reads it a frame later
        _p.SoundLog.Effects.Clear();
        Step(s);                                                                       // release → code 10
        Assert.False(deck.ChoiceMode);
        Assert.Equal(1, sup.Target33);                                                 // support +0x33
        Assert.Equal(1, link.Target1E5);                                               // chara +0x1E5
        Assert.Contains((0x78, 0xB), _p.SoundLog.Effects);
        for (int i = 0; i < 3 && (sup.Flags3A & 8) == 0; i++) Step(s);                 // the next manager task places it
        Assert.NotEqual(0, sup.Flags3A & 8);
        var target = s.Fighters[1]!;
        int expectX = target.Move.X + sup.Off34 * 0x100 * (target.FacingLeft ? -1 : 1);
        // FUN_0216220C found nothing on the way (flat floor), so the move step started from exactly target + (+0x34, +0x36)
        Assert.Equal((expectX, target.Move.Y + (sup.Off36 << 8)), (sup.Move!.PrevX, sup.Move.PrevY));
        Assert.Equal(target.Move.X - sup.Move.X < 0, sup.Obj!.FacingLeft);              // FUN_02083950
    }

    // ---- the out-of-range writes ----

    private static byte[] Mem(uint addr, int n) => Tables.Value.ReadRange(addr, n);
    private sealed class ZeroRandom : IBattleRandom { public uint Next() => 0; }

    private static (BattleHitBox, BattleHitBox) Boxes(uint hurt, uint attack, uint attack18 = 0)
    {
        var v = new BattleHitObject { PixelX = 100, PixelY = 100 };
        var a = new BattleHitObject { PixelX = 80, PixelY = 100 };
        var data = new BattleAttackData(1, 1, 0, 0, 10, 2, 3, 0, 0, 0, -1, -1, 0, 0);
        return (new BattleHitBox { Owner = v, Flags14 = BattleHitBox.HurtBox | hurt, Box = new BattleBox(0, -16, 8, 16) },
            new BattleHitBox { Owner = a, Flags14 = attack, Flags18 = attack18, Data = data, Box = new BattleBox(16, -16, 8, 8) });
    }

    [Fact]
    public void FUN_02081A58ReadsTheWordsAfterItsTable()
    {
        var r = new BattleHitResolver(BattleHitTables.FromArm9(Mem), new ZeroRandom());
        Assert.Equal(0x11, r.Slot(0, 0));
        Assert.Equal(-1, r.Slot(3, 0));
        Assert.Equal(0, r.Slot(14, 0));                                                // the string's terminator
        Assert.Equal(0x74746142, r.Slot(9, 0));                                        // "Batt"
        Assert.Equal(unchecked(4 + 0x4D5F656C), r.Slot(10 << 4, 0));                   // "le_M" + the high-nibble base
    }

    [Fact]
    public void AStatisticsWriteThatLandsInTheMatrixIsKept()
    {
        var r = new BattleHitResolver(BattleHitTables.FromArm9(Mem), new ZeroRandom());
        var (h, a) = Boxes(3, 2);                                                      // v = −1, a = 1: +0x154 + 0xC0 − 0x30 = record (0, 3)
        r.Apply(h, a);
        Assert.Equal(10 * 0x100 >> 2, r.Stat(0, 3, 0));
        Assert.Equal(2 * 0x100, r.Stat(0, 3, 6));
        Assert.Equal(0, r.StatWritesOutside);
        var (h2, a2) = Boxes(2, 0x10, 0x40);                                           // +0x18 bit 0x40, low nibble 0: a = 0x11
        r.Apply(h2, a2);
        Assert.Equal(2, r.StatWritesOutside);                                          // pool object 6 +0xC0 / +0xD8
    }

    [Fact]
    public void TheCpuNearestIndexIsAByte()
    {
        var o = new Scenes.Ov11.BattleAiPlayer(0);
        Assert.IsType<byte>(o.Nearest);                                               // ldrb +0x107, starts 0 (zeroed work)
        Assert.Equal(-1, o.Dist[o.Nearest]);
    }

    [Fact]
    public void AShotMotionNoSetHoldsStillMakesABareNode()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/gt_b_02.aar");
        for (int v = 1; v <= 9; v++)
            try { res.Mount($"chr/gt_b_02_{v}.aar"); } catch (Exception e) when (e is FileNotFoundException or IOException) { }
        var lookup = new BattleShotNodeLookup(res);
        Assert.Null(lookup.Create(0x182A1));
        var node = lookup.CreateNode(0x182A1);
        Assert.IsType<BattleShotBareNode>(node);                                       // FUN_0216E3D0 makes the object anyway
        Assert.Null(node!.CollisionMotion);                                            // no CollisionType / Enable / Rect
        Assert.Equal(0x8A000, node.DrawPrio);
        Assert.IsType<BattleShotNode>(lookup.CreateNode(0x182A0));                    // a motion the set holds
    }
}
