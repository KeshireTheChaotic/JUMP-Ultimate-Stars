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
