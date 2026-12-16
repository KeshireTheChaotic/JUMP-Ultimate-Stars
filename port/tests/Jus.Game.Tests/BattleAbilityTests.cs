using System.Buffers.Binary;
using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The type-1 ability object at chara +0x130 (BattleAbilityObject: FUN_0215FAC4 … FUN_0215FFA0) and its
/// wiring into the battle.</summary>
public sealed class BattleAbilityTests
{
    private static readonly Lazy<BattleExAddTable> ExAdd = new(() => BattleExAddTable.Load(RomAssetsForTests.Instance));

    private static readonly Lazy<(short[] Walk, short[] Jump)> Speeds = new(() =>
    {
        var rom = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds"));
        var ov = rom.Arm9Overlays[6];
        var b = rom.ReadOverlay(ov);
        short[] T(uint a) => [.. Enumerable.Range(0, 8).Select(i => BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan((int)(a - ov.RamAddress) + i * 2)))];
        return (T(0x02171108), T(0x02171118));
    });

    private static BattleCharaParams Params(int character, int type = 3) =>
        new(BattleChrBTable.Load(RomAssetsForTests.Instance), BattleAbilityTable.Load(RomAssetsForTests.Instance),
            character, type, Speeds.Value.Walk, Speeds.Value.Jump);

    private sealed class Host : IBattleAbilityHost
    {
        public readonly List<int> Adds = [];
        public int Flashes;
        public short Hp = 0x1000, MaxHp = 0x1000;
        public byte ComboValue, Hits;
        public void AddGauge(int delta) => Adds.Add(delta);
        public (short Hp, short MaxHp) CurrentHp => (Hp, MaxHp);
        public byte Combo => ComboValue;
        public byte HitsInDamage => Hits;
        public void AbilityFlash() => Flashes++;
    }

    private static (BattleAbilityObject, Host) Make(params int[] events)
    {
        var h = new Host();
        var a = new BattleAbilityObject(ExAdd.Value) { Host = h };
        a.Setup(events);
        return (a, h);
    }

    [Fact]
    public void ExAddHasOneEntryPerEvent()
    {
        Assert.Equal(16, ExAdd.Value.Count);                      // handler table 0x0217221C: 16 events
        Assert.Equal(20, ExAdd.Value.B(7));                       // the two timer events use B
        Assert.Equal(10, ExAdd.Value.B(11));
    }

    [Fact]
    public void ResetTakesTheDefaultRatesFromEntries0To4()
    {
        var (a, _) = Make();
        var x = ExAdd.Value;
        Assert.Equal((ushort)(x.A(0) << 8), a.Hit);               // FUN_0215FB88
        Assert.Equal((ushort)(x.A(1) << 8), a.Damaged);
        Assert.Equal((ushort)(x.A(2) << 8), a.Guard);
        Assert.Equal((ushort)(x.A(3) << 8), a.Blocked);
        Assert.Equal((ushort)(x.A(4) << 8), a.Special);
        Assert.Equal(a.Hit, a.BaseHit);
        Assert.Equal(a.Blocked, a.BaseBlocked);
        Assert.Equal(0x1B0, a.SinceHelp);
        Assert.Equal(0u, a.Events);
    }

    [Fact]
    public void EachFurtherHitOfAnAttackGainsHalf()
    {
        var (a, h) = Make();
        a.ArmAttack();                                            // FUN_0215FCB8
        int start = a.Hit;
        for (int i = 0; i < 8; i++) a.PayHit();                   // FUN_0215FD48 → FUN_0215FFA0
        var expected = new List<int>();
        for (int v = start; v != 0; v = (v >> 1) < 0x100 ? 0 : v >> 1) expected.Add(v);
        Assert.Equal(expected, h.Adds);
        Assert.Equal(0, a.HitLeft);
    }

    [Fact]
    public void StandingFor0x121FramesAddsBEveryFrame()
    {
        var (a, h) = Make(7);
        for (int i = 0; i < 0x121; i++) a.Fire(7);               // FUN_0215FEAC: counts while ≤ 0x120
        Assert.Empty(h.Adds);
        a.Fire(7);
        a.Fire(7);
        Assert.Equal([20, 20], h.Adds);                           // exadd[7].B every call from then on
        a.ResetStand();                                           // FUN_0215FCA0 (FUN_0215D53C)
        a.Fire(7);
        Assert.Equal(2, h.Adds.Count);
    }

    [Fact]
    public void NoSwitchFor0x2D1FramesAddsB()
    {
        var (a, h) = Make(11);
        for (int i = 0; i < 0x2D1; i++) a.Fire(11);              // FUN_0215FF74: counts while ≤ 0x2D0
        Assert.Empty(h.Adds);
        a.Fire(11);
        Assert.Equal([10], h.Adds);
        a.ResetNoSwitch();                                        // FUN_0215FCAC (deck codes 1 / 7 / 9)
        a.Fire(11);
        Assert.Single(h.Adds);
    }

    [Fact]
    public void HelpAttacksWithin0x1B0FramesAddA()
    {
        var (a, h) = Make(15);
        a.Fire(15);                                               // +0x12 starts at 0x1B0: nothing
        Assert.Empty(h.Adds);
        for (int i = 0; i < 0x1AF; i++) a.Tick();                 // FUN_02158B20: +0x142 + 1
        a.Fire(15);
        Assert.Equal([ExAdd.Value.A(15) << 8], h.Adds);
        for (int i = 0; i < 0x1B0; i++) a.Tick();
        a.Fire(15);
        Assert.Single(h.Adds);
        for (int i = 0; i < 0x9000; i++) a.Tick();
        Assert.Equal(0x7FFF, a.SinceHelp);
    }

    [Fact]
    public void Event5RaisesTheRatesPermanently()
    {
        var (a, _) = Make(5);                                     // FUN_0215FAC4 fires event 5 after the setup
        int add = ExAdd.Value.A(5) << 8;
        Assert.Equal((ExAdd.Value.A(0) << 8) + add, a.Hit);
        Assert.Equal(a.Hit, a.BaseHit);
        Assert.Equal((ExAdd.Value.A(3) << 8) + add, a.Blocked);
    }

    [Fact]
    public void PinchRaisesTheHitGainAtAQuarterHp()
    {
        var (a, h) = Make(10);
        h.Hp = 0x401; h.MaxHp = 0x1000;                           // 25.0…% → 25: ≤ 0x19
        a.Fire(10);
        Assert.Equal(a.BaseHit + (ExAdd.Value.A(10) << 8), a.Hit);
        h.Hp = 0x420;                                             // 25.78% → 25
        a.Fire(10);
        Assert.Equal(a.BaseHit + (ExAdd.Value.A(10) << 8), a.Hit);
        h.Hp = 0x430;                                             // 26%
        a.Fire(10);
        Assert.Equal(a.BaseHit, a.Hit);
    }

    [Fact]
    public void ComboBoostFromTheThirdChainedAttack()
    {
        var (a, h) = Make(6);
        h.ComboValue = 2;
        a.Fire(6);
        Assert.Equal(a.BaseHit, a.Hit);
        a.ArmAttack();
        h.ComboValue = 3;
        a.Fire(6);                                                // +0x66 == +0x56 and +0x68 == +0x58: no flash
        Assert.Equal(a.BaseHit + (ExAdd.Value.A(6) << 8), a.Hit);
        Assert.Equal(0, h.Flashes);
        a.PayHit();                                               // +0x66 halved
        a.Fire(6);
        Assert.Equal(1, h.Flashes);
    }

    [Fact]
    public void UnsetEventsDoNothing()
    {
        var (a, h) = Make();
        for (int n = 0; n < 16; n++) a.Fire(n);
        Assert.Empty(h.Adds);
        Assert.Equal(0, h.Flashes);
    }

    [Fact]
    public void TypeOneAbilitiesBecomeEvents()
    {
        // chr_b +3..+7 ability ids with ability.bin type 1: event = ability +1 (FUN_0215FB64)
        Assert.Equal([10], Params(1).AbilityEvents);
        Assert.Equal([5, 10, 11], Params(32).AbilityEvents);
        Assert.Equal([14, 13, 7], Params(59).AbilityEvents);
        Assert.Empty(Params(0).AbilityEvents);
    }

    // ---- in a battle ----

    private readonly FakePlatform _p = new();
    private InputState _prev;

    private BattleScene Create()
    {
        var game = new JusGame(_p, new TestExternals());
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var arm9 = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary;
        return new BattleScene(game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(arm9));
    }

    private void Step(BattleScene s, PadButtons held)
    {
        _prev = InputState.Next(_prev, held, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    private void RunTo(BattleScene s, Func<bool> until, int limit = 2000)
    {
        for (int n = 0; n < limit && !until() && !s.Finished; n++) Step(s, 0);
    }

    private static int Total(BattleDeck d) => d.GaugeLevel * 0x6400 + d.Gauge;

    [Fact]
    public void HittingAndBeingHitFillTheGauge()
    {
        var s = Create();
        RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
        RunTo(s, () => false, 30);
        var me = s.Fighters[0]!; var foe = s.Fighters[1]!;
        me.Move.X = me.Move.PrevX = foe.X - (24 << 8);
        RunTo(s, () => false, 10);
        var mine = me.Chara!.Ability; var theirs = foe.Chara!.Ability;
        bool paid = false, damaged = false;
        for (int n = 0; n < 90; n++)
        {
            Step(s, n < 2 ? PadButtons.B : 0);
            // after the first hit FUN_0215FD48 has paid +0x66 and halved it; the victim's FUN_0215FED8 likewise
            paid |= mine.HitLeft == (mine.Hit >> 1 < 0x100 ? 0 : mine.Hit >> 1);
            damaged |= theirs.DamagedLeft == (theirs.Damaged >> 1 < 0x100 ? 0 : theirs.Damaged >> 1) && foe.Chara.Slot.Id == 8;
        }
        Assert.True(mine.Hit > 0);
        Assert.True(paid, $"hit gain left {mine.HitLeft:X}, rate {mine.Hit:X}");
        Assert.True(damaged, $"damage gain left {theirs.DamagedLeft:X}, rate {theirs.Damaged:X}");
    }

    [Fact]
    public void AStandAbilityFillsTheGaugeInABattle()
    {
        var s = Create();
        RunTo(s, () => s.Flow!.Current == BattleFlow.State.Main);
        var me = s.Fighters[0]!;
        var deck = s.Decks[0]!;
        me.Chara!.ApplyParams(Params(27));                       // FUN_02157114 with a koma whose ability 40 is event 7
        Assert.True(me.Chara.Ability.Has(7));
        var cur = deck.Current!;
        int inPlay = cur.GaugeInPlayA + cur.GaugeInPlayB;         // FUN_02077D40's per-frame gain
        // stand still well past the 0x121-frame threshold, then compare one window of frames with the in-play gain
        RunTo(s, () => me.Chara.Ability.StandCount > 0x120, 0x200);
        Assert.Equal(0, me.Chara.Slot.Id);
        int before = Total(deck);
        const int frames = 30;
        RunTo(s, () => false, frames);
        if (deck.GaugeLevel < deck.GaugeLevelMax)
            Assert.True(Total(deck) - before >= frames * (inPlay + ExAdd.Value.B(7)) - inPlay - ExAdd.Value.B(7),
                $"{before} -> {Total(deck)}, in play {inPlay}/frame");
    }
}
