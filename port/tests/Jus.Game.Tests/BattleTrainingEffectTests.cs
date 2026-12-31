using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class BattleTrainingEffectTests
{
    private readonly FakePlatform _platform = new();

    private void Tick(BattleScene scene, PadButtons keys = 0)
    {
        _platform.Input = InputState.Next(_platform.Input, keys, false, 0, 0);
        scene.Update();
    }

    // Build just the two battle koma. This test has no dependency on a particular save.
    private BattleScene Training()
    {
        var game = new JusGame(_platform, new TestExternals());
        game.BattleRandom.Seed(0x12345678);
        var raw = game.Globals.Battle.Raw;
        raw[0] = 2;
        raw[0x32] = 2;
        raw[0x33] = 1;
        var deck = new byte[0x5C];
        deck.AsSpan(0, 0x40).Fill(0xFF);
        BinaryPrimitives.WriteUInt16LittleEndian(deck, 823);
        deck[2] = 3; deck[3] = 0x30;
        BinaryPrimitives.WriteUInt16LittleEndian(deck.AsSpan(4), 500);
        deck[6] = 2; deck[7] = 0x40;
        var scene = new BattleScene(game, new BattleSetup(4, 2, 0, 13, 0, [deck, deck]), new Ov06JusTablesStageTable(game.Tables!));
        for (int n = 0; n < 500 && scene.Flow!.Current != BattleFlow.State.Main; n++) Tick(scene);
        Assert.Equal(BattleFlow.State.Main, scene.Flow!.Current);
        for (int n = 0; n < 100; n++) Tick(scene);
        return scene;
    }

    [Theory]
    [InlineData(false, PadButtons.X, 13)]
    [InlineData(true, PadButtons.Up | PadButtons.X, 14)]
    public void SpecialUsesTheVariantBankThenReturnsToTheBaseBank(bool swap, PadButtons keys, int attack)
    {
        var scene = Training();
        var fighter = scene.Fighters[0]!;
        if (swap)
        {
            Tick(scene, PadButtons.R);
            for (int n = 0; n < 75; n++) Tick(scene);
        }
        Assert.Equal(swap ? 500 : 823, fighter.Koma.Id);
        var bank = fighter.Sprite.Bank;
        var deck = scene.Decks[0]!;
        int gauge = deck.GaugeLevel;
        Tick(scene, keys);
        for (int n = 0; n < 10; n++) Tick(scene);
        Assert.Equal(attack, fighter.Link!.Combat.Attack);
        Assert.Equal(gauge - 1, deck.GaugeLevel);
        Assert.NotSame(bank, fighter.Sprite.Bank);
        for (int n = 0; n < 190; n++) Tick(scene);
        Assert.Same(bank, fighter.Sprite.Bank);
    }

    [Fact]
    public void CloneEmitsSmokeAtCreationAndOnTheSameFrameAsReturnToIdle()
    {
        var scene = Training();
        var fighter = scene.Fighters[0]!;
        Tick(scene, PadButtons.R);
        for (int n = 0; n < 75; n++) Tick(scene);
        Assert.Equal(500, fighter.Koma.Id);
        var seen = new HashSet<BattleEffect>();
        var smoke = new List<int>();
        int idle = -1;
        bool started = false;
        // melonDS 0x0206CA8C on the clone's GN01 and 0x0216E5E4 on shot cleanup.
        for (int n = 0; n < 90; n++)
        {
            Tick(scene, n < 4 ? PadButtons.Y : 0);
            if (fighter.Motion == 31) started = true;
            if (started && fighter.Motion == 0 && idle < 0) idle = n;
            foreach (var effect in scene.Effects.Active)
                if (effect.Id == 0x60138 && seen.Add(effect)) smoke.Add(n);
        }
        Assert.Equal(2, smoke.Count);
        Assert.Equal(idle, smoke[1]);
    }
}
