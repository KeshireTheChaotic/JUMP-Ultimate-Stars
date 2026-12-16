using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>Note types 2 and 3 sub 1 and the motion-change undo FUN_021554E0 (<see cref="BattleNoteActions"/>).</summary>
public sealed class BattleNoteActionsTests
{
    private static BattleScene Create()
    {
        var game = new JusGame(new FakePlatform(), new TestExternals());
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var arm9 = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary;
        return new BattleScene(game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(arm9));
    }

    private static BattleNote Note(int type, int sub, params byte[] args) => new(0, 0, [(byte)sub, (byte)type, .. args]);

    [Fact]
    public void Type2ShakesTheCameraAndHidesTheSpriteUntilTheMotionChanges()
    {
        var f = Create().Fighters[0]!;
        (short, byte, byte)? quake = null;
        Assert.True(BattleNoteActions.Run(Note(2, 0, 8, 4, 2), f.Notes, f, (_, _) => { }, (a, b, c) => quake = (a, b, c)));
        Assert.Equal(((short)8, (byte)4, (byte)2), quake);                       // FUN_021520DC(u8 +2, u8 +3, u8 +4)
        BattleNoteActions.Run(Note(2, 1, 0, 0), f.Notes, f, (_, _) => { });      // s16 +2 = 0: hide
        Assert.False(f.Sprite.Visible);
        Assert.Equal(0x100000u, f.Notes.Flags & 0x100000);
        f.PlayMotion(1);                                                          // FUN_021554E0 shows it again
        Assert.True(f.Sprite.Visible);
        Assert.Equal(0u, f.Notes.Flags);
    }

    [Fact]
    public void Type3Sub1PausesTheMotionAndEndsItForTheNoteTrack()
    {
        var f = Create().Fighters[0]!;
        f.PlayMotion(1);
        Assert.False(f.NoteTrackMotionEnded);
        BattleNoteActions.Run(Note(3, 1, 0, 0), f.Notes, f, (_, _) => { });
        Assert.True(f.Paused);
        Assert.True(f.NoteTrackMotionEnded);                                      // FUN_02155620
        f.PlayMotion(0);                                                          // FUN_02028330 on the change
        Assert.False(f.Paused);
        Assert.False(f.NoteTrackMotionEnded);
    }

    [Fact]
    public void AGravityNoteIsUndoneByTheNextMotion()
    {
        var f = Create().Fighters[0]!;
        f.Notes.Flags |= 0x200000;                                                // type 1 sub 1 with s16 +2 ≠ 0
        f.Move.Flags |= BattleMoveObject.FlagNoGravity;
        f.PlayMotion(1);
        Assert.Equal(0u, f.Move.Flags & BattleMoveObject.FlagNoGravity);
    }
}
