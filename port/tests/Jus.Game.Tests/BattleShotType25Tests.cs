using Jus.Game;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Assets;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>Shot type 25 (create 0x0216B9D8, update 0x0216C430; the only ROM record is bc_b_02 13, fired by motion
/// 0x7422B, speed 6000, life 25). Fired here as db_b_01's type-1 record retyped with that speed, so the node lookup has its
/// motions. Each new segment adds 0x1800 to the countdown +0x58 and each frame takes 6000, so a segment is due on every
/// frame until all 32 entries are in use (the record's life 25 is not counted: +0x26 bit 1); bc_b_02's motion 0x7422B ends
/// the shot 16 frames after firing it (note command 3 at frame 69).</summary>
public sealed class BattleShotType25Tests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    public BattleShotType25Tests() => _game = new JusGame(_p, new TestExternals());

    private InputState _prev;
    private void Step(BattleScene s)
    {
        _prev = InputState.Next(_prev, 0, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    private (BattleScene S, BattleShotRecord Rec) Load()
    {
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/017.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var s = new BattleScene(_game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(Arm9.Value));
        var d = s.ShotDataFor(0)!;
        var rec = Enumerable.Range(0, d.Count).Select(i => d[i]!).First(r => r.Type == 1);
        for (int i = 0; i < 200 && s.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        for (int i = 0; i < 10; i++) Step(s);
        return (s, rec);
    }

    private static BattleShot Fire(BattleScene s, BattleShotRecord rec)
    {
        var me = s.FighterObject(0)!;
        var shot = s.Shots!.FireAt(me, s.ShotDataFor(0)!, rec, false, me.Move!.X, me.Move.Y - 0x2000, 0, null, null, -1, 0, 0);
        return shot ?? s.Shots.Live[^1];
    }

    [Fact]
    public void ANewSegmentEveryFrameAndOnlyTheNewOneIsStepped()
    {
        var (s, rec) = Load();
        var shot = Fire(s, rec with { Type = 25, Angle = 0, Speed = 6000 });
        Assert.Equal(0, shot.PoolSlot);
        Assert.All(shot.Segments!.Where(e => e.Live), e => Assert.NotEqual(0, e.Flags & 4));   // 0x0216B9D8
        Assert.True(shot.SegTaskAsleep);                                                         // FUN_020282F4
        int live = shot.Segments!.Count(e => e.Live);
        for (int f = 0; f < 6; f++)
        {
            Step(s);
            Assert.False(_game.Halted);
            Assert.Equal(live + f + 1, shot.Segments!.Count(e => e.Live));
        }
        // each entry was stepped at most once: on the frame it was made (the walk starts at the new entry)
        Assert.All(shot.Segments!.Where(e => e.Live), e => Assert.InRange(e.Age, 0, 1));
    }

    [Fact]
    public void WithoutANewSegmentTheUpdateReadsAddress0x199AndTheGameStops()
    {
        var (s, rec) = Load();
        Fire(s, rec with { Type = 25, Angle = 0x80, Speed = 6000 });                   // direction (−256, 0): +0x58 only grows
        Step(s);
        Assert.True(_game.Halted);
    }

    [Fact]
    public void TheWalkStepsTheNextPoolSlotsSegmentsWithTheType25Context()
    {
        var (s, rec) = Load();
        var t25 = Fire(s, rec with { Type = 25, Angle = 0, Speed = 6000 });
        var t1 = Fire(s, rec);
        Assert.Equal(1, t1.PoolSlot);
        var head = t1.Segments![0];
        for (int f = 0; f < 4; f++) Step(s);
        Assert.False(_game.Halted);
        // the type-1 trail steps its own entries once a frame (FUN_0216CD10); from the frame type 25's new entry index
        // reaches 2 its walk also covers the next slot's entry 0 (index 33 = next slot + 0)
        Assert.True(head.Age > 4, $"age {head.Age}");
    }

    [Fact]
    public void WithoutAnEndRequestTheHalfwordCountdownWrapsAndTheGameStops()
    {
        // +0x58 is a halfword (ldrsh / strh 0x0216C478 / 0x0216C48C): once all 32 entries are in use nothing refills it, so
        // it falls by 6000 a frame until it wraps positive and no segment is due → the 0x199 read
        var (s, rec) = Load();
        var shot = Fire(s, rec with { Type = 25, Angle = 0, Speed = 6000 });
        for (int f = 0; f < 60 && !_game.Halted; f++) Step(s);
        Assert.True(_game.Halted);
        Assert.Equal(32, shot.Segments!.Count(e => e.Live));
        Assert.True(shot.SegAccX > 0);
    }

    [Fact]
    public void WithThePoolFullTheCreateStops()
    {
        var (s, rec) = Load();
        for (int i = 0; i < 9; i++) Fire(s, rec);
        Assert.False(_game.Halted);
        s.Shots!.FireAt(s.FighterObject(0)!, s.ShotDataFor(0)!, rec with { Type = 25 }, false, 0x10000, 0x10000, 0, null, null, -1, 0, 0);
        Assert.True(_game.Halted);
    }
}
