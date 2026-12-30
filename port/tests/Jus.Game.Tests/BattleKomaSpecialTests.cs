using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;
using Xunit.Abstractions;

namespace Jus.Game.Tests;

/// <summary>Touching battle koma during a fight: the special 0xC (deck callback code 4 → chara +0xD1 → FUN_0215A720), koma lined up
/// for it (FUN_02077E70, FUN_02076510) and the lock of the koma in play (FUN_02157494 flag 0x10); and the frozen state 0x12.</summary>
public sealed class BattleKomaSpecialTests(ITestOutputHelper log)
{
    private readonly FakePlatform _p = new();
    private InputState _prev;

    private void Step(BattleScene s, PadButtons held = 0)
    {
        _prev = InputState.Next(_prev, held, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    /// <summary>A running battle of two players without a CPU; player 0 stands with full HP and a full gauge.</summary>
    private (BattleScene S, BattleFighterLink Link, BattleDeck Deck, BattleDeckKoma[] Koma) Running()
    {
        var game = new JusGame(_p, new TestExternals());
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/010.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var arm9 = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary;
        var s = new BattleScene(game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(arm9));
        for (int n = 0; n < 2000 && s.Flow!.Current != BattleFlow.State.Main; n++) Step(s);
        for (int n = 0; n < 60; n++) Step(s);
        var deck = s.Decks[0]!;
        return (s, s.Fighters[0]!.Link!, deck, deck.Nodes.Where(k => k.Kind == 0).ToArray());
    }

    [Fact]
    public void TouchingAnotherKomaDuringTheSpecialCarriesItOn()
    {
        var (s, link, deck, koma) = Running();
        Assert.True(koma.Length > 1);
        var first = deck.Current!;
        var second = koma.First(k => k != first);
        Assert.Equal(0, first.Flags & BattleDeckKoma.FlagLocked);
        Assert.Equal(0, deck.Touch(first));
        for (int n = 0; n < 3 && link.Combat.Attack != 0xC; n++) Step(s);
        Assert.Equal(0xC, link.Combat.Attack);
        Step(s);                                                              // the state itself changes a frame later
        Assert.Equal(0xB, link.Chara.Slot.Id);
        Assert.Equal(BattleDeckKoma.FlagLocked | BattleDeckKoma.FlagPendingReady,
            first.Flags & (BattleDeckKoma.FlagLocked | BattleDeckKoma.FlagPendingReady));

        for (int n = 0; n < 4; n++) Step(s);
        Assert.Equal(0, deck.Touch(second));                                  // lined up, not switched yet
        Assert.Equal((first, second), (deck.Current, deck.Pending));
        int frame = 0;
        while (deck.Current != second && frame++ < 200) Step(s);
        log.WriteLine($"switched after {frame} frames, attack {link.Combat.Attack:X}, state {link.Chara.Slot.Id:X}");
        Assert.Same(second, deck.Current);
        Assert.Null(deck.Pending);
        Step(s);
        Assert.Equal((0xC, 1), ((int)link.Combat.Attack, (int)link.Combat.SpecialCount));

        for (int n = 0; n < 400 && link.Chara.Slot.Id == 0xB; n++) Step(s);
        Assert.NotEqual(0xB, link.Chara.Slot.Id);
        Assert.Equal((0, null), (deck.Mask, deck.Pending));                   // FUN_02078A70 at the exit
        Assert.Equal(0, deck.Current!.Flags & (BattleDeckKoma.FlagPendingReady | BattleDeckKoma.FlagPendingGo));
    }

    [Fact]
    public void AKomaTouchedDuringAnAttackComesInWhenTheAttackIsOver()
    {
        var (s, link, deck, koma) = Running();
        var first = deck.Current!;
        var second = koma.First(k => k != first);
        for (int n = 0; n < 6 && link.Chara.Slot.Id is not (9 or 10); n++) Step(s, PadButtons.Y);
        Assert.InRange(link.Chara.Slot.Id, (byte)9, (byte)10);
        int x = second.FirstColumn * 0x30 + 8, y = second.FirstRow * 0x30;
        deck.TouchPrevious = false;
        deck.ApplyInput(true, x + 8, y + 8);
        deck.Step();
        Assert.Same(first, deck.Current);                                     // locked: refused and queued
        Assert.Same(second, deck.Queued);
        int frame = 0;
        while ((first.Flags & BattleDeckKoma.FlagLocked) != 0 && frame++ < 200) { Assert.Same(first, deck.Current); Step(s); }
        log.WriteLine($"attack over after {frame} frames");
        Assert.InRange(frame, 1, 199);
        Assert.Same(first, deck.Current);                                     // the character's task (0x85000) ends the attack …
        Step(s);
        Assert.Same(second, deck.Current);                                    // … and the deck task (0x81000) finds out a frame later
        Assert.Null(deck.Queued);
    }

    [Fact]
    public void AFrozenCharacterStandsStill()
    {
        var (s, link, _, _) = Running();
        var sprite = s.Fighters[0]!.Sprite;
        Assert.True(link.StartStatus(0x20));
        link.RequestState(link.Combat, 0x12, BattleFighterState.Status20);
        Step(s);
        int frame = sprite.Frame;
        for (int n = 0; n < 10; n++) Step(s);
        Assert.Equal((0x12, frame), ((int)link.Chara.Slot.Id, sprite.Frame));
        link.ClearStatusSlot(1);
        for (int n = 0; n < 5; n++) Step(s);
        Assert.NotEqual(0x12, link.Chara.Slot.Id);
        Assert.False(sprite.Ended);
    }
}
