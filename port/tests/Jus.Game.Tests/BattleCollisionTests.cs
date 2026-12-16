using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class BattleCollisionTests
{
    private static BattleStageCollision Stage(string name)
    {
        var tables = JusTables.TryLoad(RomAssetsForTests.Instance)!.BattleCollision!;
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("stage/stage.aar");
        return new BattleStageCollision(res.Read($"stage/{name}.bin"), tables);
    }

    private static readonly BattleBox Body = new(0, -8, 4, 8);         // the default box 0x02092E50

    [Fact]
    public void GridMatchesTheStageFile()
    {
        var s = Stage("bg_op");
        Assert.Equal(64 * 64, s.CellCount);
        Assert.Equal(4, s.KindAt((20 * 16) << 8, (27 * 16) << 8));    // a one-way platform at row 27
        Assert.Equal((8, 0), (s.Kind(0), s.Flag(0)));                  // the left border (kind 8) collides
        int bg = BattleStageCollision.CellIndex((10 * 16) << 8, (20 * 16) << 8);
        Assert.Equal((11, 1), (s.Kind(bg), s.Flag(bg)));               // kind 11 cells are flagged non-colliding
    }

    [Fact]
    public void AFallingBodyLandsOnAOneWayPlatform()
    {
        var s = Stage("bg_op");
        var m = new BattleMoveObject { X = 328 << 8, Y = 420 << 8, MaxSpeed = 0x10 };
        uint flags = 0;
        for (int i = 0; i < 60 && (flags & BattleStageCollision.Grounded) == 0; i++)
        {
            m.Step(0x40);
            flags = s.Contact(m, Body, Body, 0, out _);
        }
        Assert.NotEqual(0u, flags & BattleStageCollision.Grounded);
        Assert.Equal(432, (m.Y >> 8) + 1);                            // feet on the platform top (pushed to top − 1/256)
        Assert.Equal((short)0, m.Vy);
        // standing still on it stays grounded
        m.Step(0x40);
        flags = s.Contact(m, Body, Body, 0, out _);
        Assert.NotEqual(0u, flags & BattleStageCollision.Grounded);
    }

    [Fact]
    public void JumpingUpThroughAOneWayPlatformIsAllowed()
    {
        var s = Stage("bg_op");
        // just under the platform, moving up: top corners pass through pass-through kinds
        var m = new BattleMoveObject { X = 328 << 8, Y = 450 << 8, MaxSpeed = 0x10, Flags = BattleMoveObject.FlagNoGravity };
        m.InVy = -0x800;
        m.Step(0);
        uint flags = s.Contact(m, Body, Body, 0, out _);
        Assert.Equal(0u, flags & BattleStageCollision.HitTop);
        Assert.True((m.Y >> 8) < 450);
    }
}
