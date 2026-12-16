using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>The floor-edge pass 0x0207F050 / FUN_020838C4, the conveyor push of 0x0207E864 and the note type-1
/// watches FUN_021567E8.</summary>
public sealed class BattleStageEdgeTests
{
    private static IEnumerable<(string Name, byte[] Bin)> Stages()
    {
        var aar = RomAssetsForTests.Instance.Read("stage/stage.aar");
        var arc = new AlarArchive(aar);
        foreach (var e in arc.Entries)
            if (e.Name.StartsWith("stage/bg_", StringComparison.Ordinal) && e.Name.EndsWith(".bin", StringComparison.Ordinal))
                yield return (e.Name, aar.AsSpan(e.Offset, e.Size).ToArray());
    }

    private static byte[] Bin(string name) => Stages().First(s => s.Name == $"stage/{name}.bin").Bin;
    private static JusTables Tables => JusTables.TryLoad(RomAssetsForTests.Instance)!;
    private static int[] Speeds()
    {
        var b = Tables.ReadRange(0x0209FED8, 12);
        return [.. Enumerable.Range(0, 3).Select(i => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(i * 4)))];
    }

    [Fact]
    public void EveryConveyorIndexesTheSpeedTable()
    {
        Assert.Equal([0x55, 0x80, 0x100], Speeds());
        int n = 0;
        foreach (var (_, bin) in Stages())
            foreach (var c in new BattleStageObjects(bin, true).Conveyors)
            {
                Assert.InRange(c.P2, 0, 2);                                       // no read past 0x0209FED8 + 3 words
                Assert.InRange(c.P3, 0, 1);
                n++;
            }
        Assert.Equal(4, n);                                                       // bg_bb and bg_old_bu, two each
    }

    [Fact]
    public void AConveyorPushesAnObjectStandingOnIt()
    {
        var bin = Bin("bg_bb");
        var so = new BattleStageObjects(bin, true);
        var s = new BattleStageCollision(so.Bin, Tables.BattleCollision!) { Conveyors = so.Conveyors, ConveyorSpeeds = Speeds() };
        // a colliding kind-6 cell with a record
        int cell = Enumerable.Range(0, s.CellCount).First(i => s.Kind(i) == 6 && s.Flag(i) == 0 && s.Record(i) >= 0);
        int rec = s.Record(cell);
        var c = so.Conveyors[s.RecordS16(rec, 0x16)];
        Span<int> box = stackalloc int[4];
        s.RecordBox(rec, box);
        var body = new BattleBox(0, -8, 4, 8);
        var m = new BattleMoveObject { X = ((cell & 0x3F) * 16 + 8) << 8, Y = box[1] - 0x1000, MaxSpeed = 0x10 };
        var col = new BattleHitObject { Move = m };
        uint flags = 0;
        for (int i = 0; i < 60 && (flags & BattleStageCollision.Grounded) == 0; i++)
        {
            m.Step(0x29);
            flags = s.Contact(m, body, body, 0, out _, col);
        }
        Assert.NotEqual(0u, flags & BattleStageCollision.Grounded);
        Assert.Equal(c.P3 == 0 ? -0x100 : 0x100, m.ExtraX);
        // stopped (FUN_02162CC0) → no push; +0x78 bit 0x200000 → no push
        c.Active = false;
        m.ExtraX = 0; m.Step(0x29);
        s.Contact(m, body, body, 0, out _, col);
        Assert.Equal(0, m.ExtraX);
        c.Active = true;
        m.ExtraX = 0; m.Step(0x29);
        s.Contact(m, body, body, 0x200000, out _, col);
        Assert.Equal(0, m.ExtraX);
    }

    private static (BattleStageCollision S, int Rec, int Left, int Right) UnlinkedFloor()
    {
        var s = new BattleStageCollision(Bin("bg_op"), Tables.BattleCollision!);
        Span<int> box = stackalloc int[4];
        for (int r = 0; r < s.RecordCount; r++)
        {
            if ((s.RecordByte(r, 0x15) & 3) != 0 || s.RecordBox(r, box) == 0xC || box[2] <= 0x2000) continue;
            return (s, r, box[0], box[0] + box[2]);
        }
        throw new InvalidOperationException("no unlinked floor record in bg_op");
    }

    [Fact]
    public void NearTheLeftEndAnEdgeStoppingObjectIsHeld()
    {
        var (s, rec, left, _) = UnlinkedFloor();
        var col = new BattleHitObject { Flags78 = 0x20 | 0x4000000 };
        col.FloorRec94[0] = (short)rec;
        col.Move.X = left + 0x200;
        col.Move.Vx = -0x80;
        Assert.True(BattleStageEdge.InList90(col));
        BattleStageEdge.Pass(s, [col], null);
        Assert.Equal(0x200, col.Edge88);
        Assert.Equal(-1, col.Edge8C);                                            // the left end ends the object
        Assert.NotEqual(0u, col.Flags78 & 0x8000000);
        Assert.Equal(BattleMoveObject.FlagOneSideX, col.Move.Flags & 0xC0);
        // past the end: put back on it, the current record = last frame's
        col.Move.Flags = 0;
        col.Move.X = left - 0x100;
        BattleStageEdge.Pass(s, [col], null);
        Assert.Equal(left, col.Move.X);
        Assert.Equal(0, col.Edge88);
        Assert.Equal((short)rec, col.FloorRec90[0]);
    }

    [Fact]
    public void WithoutTheStopBitOnlyTheDistancesAreKept()
    {
        var (s, rec, left, right) = UnlinkedFloor();
        var col = new BattleHitObject { Flags78 = 0x20 };
        col.FloorRec94[0] = (short)rec;
        col.Move.X = right - 0x300;
        col.Move.Vx = 0x80;
        BattleStageEdge.Pass(s, [col], null);
        Assert.Equal(right - 0x300 - left, col.Edge88);
        Assert.Equal(0x300, col.Edge8C);
        Assert.Equal(0u, col.Move.Flags & 0xC0);
        Assert.Equal(right - 0x300, col.Move.X);
        // FUN_020838C4
        Assert.True(BattleStageEdge.EdgeWithin(col, 0));                         // +0x78 bit 0x8000000
        Assert.True(BattleStageEdge.EdgeWithin(col, 0x400));                     // 0x300 < 0x400 going right
        Assert.False(BattleStageEdge.EdgeWithin(col, 0x300));
        col.Move.Vx = -0x80;
        Assert.False(BattleStageEdge.EdgeWithin(col, 0x400));                    // going left, far from the left end
        col.Edge88 = col.Edge8C = 0;
        Assert.False(BattleStageEdge.EdgeWithin(col, 0));
    }

    [Fact]
    public void ObjectsNotGroundedLastFrameAreNotInTheList()
    {
        Assert.False(BattleStageEdge.InList90(new BattleHitObject { Flags78 = 2 }));
        Assert.False(BattleStageEdge.InList90(new BattleHitObject { Flags78 = 0x10020 }));
        Assert.False(BattleStageEdge.InList90(new BattleHitObject { Flags78 = 0x20, Flags34 = 0x800 }));
        Assert.False(BattleStageEdge.InList90(new BattleHitObject { Flags78 = 0x20, Flags40 = 0x100 }));
    }

    private static AlmtMotionSet Motions(string name)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        var arc = res.Mount($"chr/{name}.aar");
        return new AlmtMotionSet(arc.Read(arc.Entries.First(x => x.Kind == (byte)'A')));
    }

    [Fact]
    public void TheWallWatchTurnsTheObjectRoundOnce()
    {
        var set = Motions("bb_b_01");
        var track = new BattleNoteTrack(set);
        uint c78 = 0;
        var turns = new List<bool>();
        track.Watch = new BattleNoteWatchHost(() => c78, _ => false, turns.Add);
        track.SetMotion(set.Motions[0].Id);
        track.Flags |= 0x10000;                                                   // armed by a sub-5 note
        var move = new BattleMoveObject { Vx = 0x100, Vy = 0x40 };
        track.Update(0, move, facingLeft: false);
        Assert.Empty(turns);
        c78 = 8;                                                                  // a wall on the right
        track.Update(1, move, facingLeft: false);
        Assert.Equal([true], turns);                                              // FUN_02083950(obj, flip == 0)
        Assert.Equal((0, 0), ((int)move.Vx, (int)move.Vy));
        track.Update(2, move, facingLeft: true);
        Assert.Single(turns);                                                     // +0x20000 latches
        c78 = 0;
        track.Update(3, move, facingLeft: true);
        Assert.Equal(0u, track.Flags & 0x20000);
    }

    [Fact]
    public void TheEdgeWatchAsksForFourPixels()
    {
        var set = Motions("bb_b_01");
        var track = new BattleNoteTrack(set);
        var asked = new List<uint>();
        var turns = new List<bool>();
        track.Watch = new BattleNoteWatchHost(() => 0, d => { asked.Add(d); return true; }, turns.Add);
        track.SetMotion(set.Motions[0].Id);
        track.Flags |= 0x40000;                                                   // armed by a sub-7 note
        track.Update(0, new BattleMoveObject(), facingLeft: true);
        Assert.Equal([0x400u], asked);
        Assert.Equal([false], turns);
    }
}
