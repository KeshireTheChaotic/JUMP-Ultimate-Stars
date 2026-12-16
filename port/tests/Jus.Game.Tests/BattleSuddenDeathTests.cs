using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>Battle_Add's sudden-death start (0x0214D858: FUN_02150318 → FUN_02156FA4 / FUN_02156FB4, FUN_02168660,
/// FUN_0215200C, FUN_0207871C, then FUN_02152028 / FUN_02152078).</summary>
public sealed class BattleSuddenDeathTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    public BattleSuddenDeathTests() => _game = new JusGame(_p, new TestExternals());

    /// <summary>Kind 8 (scene 12's retry after exit code 4) → rule 3, with the ranks of stage work +0xA / +0xB.</summary>
    private BattleScene Create(sbyte rank0, sbyte rank1)
    {
        _game.Globals.Stage.Raw[0x0A] = (byte)rank0;
        _game.Globals.Stage.Raw[0x0B] = (byte)rank1;
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/008.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        return new BattleScene(_game, new BattleSetup(8, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(Arm9.Value));
    }

    [Fact]
    public void APlayerBehindTheLeaderStartsOut()
    {
        var s = Create(0, 1);
        Assert.True(s.Flow!.Rules.SuddenDeath);
        Assert.Equal(3, s.Flow.Rules.Rule);
        var inP = s.Fighters[0]!;
        var outP = s.Fighters[1]!;
        // player 1 (+0x4C ≠ 0): FUN_02156FB4
        Assert.True(outP.Notes.Asleep);                                                   // FUN_02155674
        Assert.False(outP.Sprite.Visible);                                                // FUN_0215F3C0(CharaData, 0)
        Assert.Equal(BattleFighterLink.NoHurt | BattleFighterLink.NoBody, outP.Col3C & (BattleFighterLink.NoHurt | BattleFighterLink.NoBody));
        Assert.Equal(0x1B, outP.Chara!.Slot.NextId);                                       // FUN_0215CD2C → state 0x1B
        Assert.False(s.Decks[1]!.ChoiceMode);
        foreach (var k in s.Decks[1]!.Nodes)
        {
            Assert.NotEqual(0, k.Flags & BattleDeckKoma.FlagDown);                         // FUN_0207858C
            if (k.Kind == 0) { Assert.Equal(0, k.Hp); Assert.NotEqual(0, k.Flags & BattleDeckKoma.FlagFrozen); }   // FUN_0207871C(deck, 0)
        }
        // player 0 (+0x4C = 0): FUN_02156FA4 + FUN_0207871C(deck, 1): only the leader-sealed battle koma keeps half its HP
        Assert.False(inP.Notes.Asleep);
        Assert.True(inP.Sprite.Visible);
        foreach (var k in s.Decks[0]!.Nodes.Where(k => k.Kind == 0))
        {
            Assert.NotEqual(0, k.Flags & BattleDeckKoma.FlagFrozen);
            if ((k.Node.Flags & 0x10) != 0) { Assert.Equal(0, k.Flags & BattleDeckKoma.FlagDown); Assert.Equal(k.MaxHp / 2, k.Hp); }
            else { Assert.NotEqual(0, k.Flags & BattleDeckKoma.FlagDown); Assert.Equal(0, k.Hp); }
        }
        Assert.Equal((0, 0), (s.Decks[0]!.Gauge, s.Decks[0]!.GaugeLevel));
        Assert.Equal(0, s.CameraPlayer);                                                   // FUN_02152078(local)
    }

    [Fact]
    public void WhenTheLocalPlayerIsOutTheCameraFollowsTheNextOne()
    {
        var s = Create(1, 0);
        Assert.True(s.Fighters[0]!.Notes.Asleep);
        Assert.False(s.Fighters[1]!.Notes.Asleep);
        Assert.Equal(1, s.CameraPlayer);                                                   // FUN_02152028: target 0 forgotten
    }

    [Fact]
    public void OtherRulesDoNotRunIt()
    {
        _game.Globals.Stage.Raw[0x0B] = 1;
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/008.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var s = new BattleScene(_game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(Arm9.Value));
        Assert.False(s.Flow!.Rules.SuddenDeath);
        Assert.False(s.Fighters[1]!.Notes.Asleep);
        Assert.True(s.Fighters[1]!.Sprite.Visible);
    }
}
