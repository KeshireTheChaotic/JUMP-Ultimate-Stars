using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The status slots (BattleFighterLink.Status.cs: FUN_02158ED0, the FUN_02158B20 slot loop, the handlers of
/// 0x02171168, FUN_0215911C).</summary>
public sealed class BattleStatusTests
{
    private readonly FakePlatform _p = new();
    private InputState _prev;

    private BattleScene Create()
    {
        var game = new JusGame(_p, new TestExternals());
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var arm9 = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary;
        return new BattleScene(game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(arm9));
    }

    private void Step(BattleScene s, PadButtons held = 0)
    {
        _prev = InputState.Next(_prev, held, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    private BattleScene Running()
    {
        var s = Create();
        for (int n = 0; n < 2000 && s.Flow!.Current != BattleFlow.State.Main; n++) Step(s);
        for (int n = 0; n < 30; n++) Step(s);
        return s;
    }

    private static BattleStatusTables Tables() =>
        BattleStatusTables.Load(RomAssetsForTests.Instance, JusTables.TryLoad(RomAssetsForTests.Instance))!;

    [Fact]
    public void TheTablesHaveOneRowPerStatus()
    {
        var t = Tables();
        Assert.Equal(0x2A, t.Count);                                    // state.bin: 336 bytes
        Assert.Equal(0x02159500u, t.Handler(0x13));                       // poison
        Assert.Equal(0x02159344u, t.Handler(0xC));                        // hit-stop
        Assert.Equal(0x10, t.Flags(0x13) & 0x10);                         // slot 1
        Assert.Equal(-4, t.Value(0x13));
        Assert.Equal(0x220001u, t.EffectId(0));
        Assert.Equal(1, t.NoteStatus(0));                                 // 0x0217215C
        Assert.Equal(0x23, t.NoteStatus(0x11));
    }

    [Fact]
    public void PoisonGoesIntoSlotOneAndDrainsFourHpAFrame()
    {
        var s = Running();
        var f = s.Fighters[0]!; var link = f.Link!; var deck = s.Decks[0]!;
        int h0 = deck.Current!.Hp; Step(s); int idle = deck.Current!.Hp - h0;
        Assert.True(link.StartStatus(0x13));
        var slot = f.Chara!.StatusSlots[1];
        Assert.Equal(0x13, f.Chara.Status1);
        var t = Tables();
        int dur = t.Duration(0x13);
        int rank = s.Flow!.Rules.Rank[0];
        Assert.Equal(dur + dur / 10 * rank * 2, slot.Timer);              // FUN_02158ED0: + (d / 10)·(rank·2)
        int h1 = deck.Current!.Hp; Step(s); int poisoned = deck.Current!.Hp - h1;
        Assert.Equal(-4, poisoned - idle);
        Assert.Equal(dur + dur / 10 * rank * 2 - 1, slot.Timer);
        slot.Timer = 1;
        Step(s);
        Assert.Equal(0, f.Chara.Status1);                                 // FUN_0215911C(chara, 1) at 0
    }

    [Fact]
    public void ConfusionSwapsLeftAndRightUntilTheSlotEnds()
    {
        var s = Running();
        var f = s.Fighters[0]!;
        f.Link!.StartStatus(0x14);
        Assert.True(f.Chara!.Input.SwapLeftRight);                        // 0x02159538: chara +0x78 = 1
        f.Link.ClearStatusSlot(1);
        Assert.False(f.Chara.Input.SwapLeftRight);
    }

    [Fact]
    public void AttackUpRaisesTheCollisionRateFromTheHitRecord()
    {
        var s = Running();
        var f = s.Fighters[0]!;
        Assert.Equal(0, Tables().Flags(7) & 0x10);                        // slot 0
        f.Col!.DownPositive = 7;                                          // as the hit pass leaves it for the next frame
        Step(s);
        Assert.Equal(7, f.Chara!.Status0);
        Assert.Equal(0x140, f.Link!.Rate0BC);                             // 0x0215930C
        Assert.Equal(0x140, f.Col.Rate184);                               // FUN_02158B20: +0xBC + +0xBE
        f.Chara.StatusSlots[0].Timer = 1;
        Step(s);
        Assert.Equal(0, f.Chara.Status0);
        Assert.Equal(0x100, f.Link.Rate0BC);                              // FUN_0215911C slot 0
    }

    [Fact]
    public void AnAbilityResistsTheStatus()
    {
        var s = Running();
        var f = s.Fighters[0]!;
        f.Chara!.AbilityBits |= 1u << 0x1D;                               // FUN_02159500 checks bit 0x1D
        f.Link!.StartStatus(0x13);
        Assert.Equal(0, f.Chara.Status1);                                 // +0x15 = 0 → id 0
        Assert.Equal(0, f.Chara.StatusSlots[1].Timer);
    }

    [Fact]
    public void DoomKnocksOutAndCreditsTheAttacker()
    {
        var s = Running();
        var f = s.Fighters[0]!;
        Assert.Equal(0x10, Tables().Flags(0x17) & 0x10);
        f.Col!.Bits182 = 1;                                               // collision +0x182: player 1
        f.Link!.StartStatus(0x17);
        Assert.Equal(1, f.Chara!.StatusSlots[1].Attacker12);
        int before = s.Flow!.Rules.KoPoints[1];
        f.Chara.StatusSlots[1].Timer = 1;
        Step(s);
        Assert.Equal(0x18, f.Chara.Slot.Id);                              // FUN_0215C690
        Assert.True(s.Flow.Rules.KoPoints[1] > before || s.Flow.Rules.Score[1] > 0);
        Assert.Equal(0, f.Chara.Status1);
    }

    [Fact]
    public void NoteCommandTenStartsTheMappedStatus()
    {
        var s = Running();
        var f = s.Fighters[0]!;
        // command 10, arg 0x12 → 0x0217215C[0x12] = 0x24 (s16 +2 command, s16 +4 arg)
        var note = new BattleNote(0, 0, [0, 3, 10, 0, 0x12, 0]);
        Assert.True(BattleNoteCommands.TryRead(note, out int cmd, out int arg));
        Assert.Equal((10, 0x12), (cmd, arg));
        Assert.Equal(0x24, f.Link!.Statuses!.NoteStatus(arg));
        f.Link!.StatusNote(note);
        Assert.Equal(0x24, f.Chara!.Status0);
    }
}
