using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class BattleNoteTrackTests
{
    private static AlmtMotionSet Motions(string name)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        var arc = res.Mount($"chr/{name}.aar");
        var e = arc.Entries.First(x => x.Kind == (byte)'A');
        return new AlmtMotionSet(arc.Read(e));
    }

    [Fact]
    public void BattleMotionSetsNameTheirProperties()
    {
        var set = Motions("bb_b_01");
        Assert.Equal(["SP01", "GN01", "GN02", "GN03"], set.TargetClasses);
        Assert.Contains("NoteTrack", set.PropertyNames);
        Assert.Contains("CollisionRect0", set.PropertyNames);
        Assert.Equal(0, set.PropertyIndex("BoundsIndex"));
    }

    [Fact]
    public void NotesAndBodyBoxComeFromTheMotion()
    {
        var set = Motions("bb_b_01");
        var notes = BattleNoteTrack.Read(set, 0x84102);
        Assert.Equal(4, notes.Count);                                  // four notes on frame 0
        Assert.All(notes, n => Assert.Equal(0, n.Frame));
        Assert.Equal((1, 0), (notes[0].Type, notes[0].Subtype));
        // CollisionRect0 {−12, −54, 10, 0} → centre (−1, −27), half size (11, 27)
        Assert.Equal(new BattleBox(-1, -27, 11, 27), BattleNoteTrack.BodyBox(set, set.Motions[0].Id, 0));
    }

    [Fact]
    public void MovementNotesDriveTheMoveObject()
    {
        var set = Motions("bb_b_01");
        // find a motion with a "velocity now" note (type 1, subtype 3) that sets a vertical velocity
        foreach (var m in set.Motions)
        {
            var n = BattleNoteTrack.Read(set, m.Id).FirstOrDefault(x => x.Type == 1 && x.Subtype == 3 && x.S8(3) != 0);
            if (n.Data is null) continue;
            var track = new BattleNoteTrack(set);
            track.SetMotion(m.Id);
            var move = new BattleMoveObject();
            for (int f = 0; f <= n.Frame; f++)
            {
                move.InVy = 0;
                track.Update(f, move, facingLeft: false);
            }
            Assert.Equal((short)(n.S8(3) * -0x7E), move.InVy);
            return;
        }
        Assert.Fail("no type-1 subtype-3 note with a vy in bb_b_01");
    }

    [Theory]
    [InlineData(2, 0x4000000u)]                                        // 0x02156630 → FUN_02155604: stop at the floor's edge
    [InlineData(6, 0x20000u)]                                          // 0x02156664 → FUN_0207D11C: pass through floors
    public void CollisionNotesSetAFlagUntilTheMotionChanges(int subtype, uint bit)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        foreach (string name in (string[])["bb_b_01", "db_b_01", "op_b_01", "nr_b_01", "db_b_02", "nr_b_02", "bl_b_01", "yh_b_01", "hh_b_01", "kn_b_01", "bc_b_01", "bl_b_02", "db_b_04"])
        {
            AlmtMotionSet set;
            try { set = Motions(name); } catch (Exception e) when (e is FileNotFoundException or KeyNotFoundException or InvalidOperationException) { continue; }
            foreach (var m in set.Motions)
            {
                var n = BattleNoteTrack.Read(set, m.Id).FirstOrDefault(x => x.Type == 1 && x.Subtype == subtype && x.S16(2) != 0);
                if (n.Data is null) continue;
                var col = new BattleHitObject();
                col.FloorRec90[0] = 5;
                var track = new BattleNoteTrack(set) { Watch = new BattleNoteWatchHost(() => col.Flags78, _ => false, _ => { }, () => col) };
                track.SetMotion(m.Id);
                for (int f = 0; f < n.Frame; f++) track.Update(f, new BattleMoveObject(), false);
                Assert.Equal(0u, col.Flags78 & bit);
                track.Update(n.Frame, new BattleMoveObject(), false);
                Assert.Equal(bit, col.Flags78 & bit);
                if (subtype == 6) Assert.Equal(5, col.FloorRec98[0]);
                track.SetMotion(set.Motions[0].Id);                    // FUN_021554E0 takes it back
                Assert.Equal(0u, col.Flags78 & bit);
                return;
            }
        }
        Assert.Fail("no such note in these sets");
    }

    [Fact]
    public void OtherNoteTypesAreRaised()
    {
        var set = Motions("bb_b_01");
        var track = new BattleNoteTrack(set);
        var seen = new List<int>();
        track.Note += n => seen.Add(n.Type);
        track.SetMotion(0x84102);
        track.Update(0, new BattleMoveObject(), false);
        Assert.Contains(4, seen);                                      // e.g. the type-4 note on frame 0
        Assert.DoesNotContain(1, seen);
    }
}
