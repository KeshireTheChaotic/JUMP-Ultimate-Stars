using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class BattleMoveTests
{
    [Fact]
    public void InputVelocityFrictionAndSnapToZero()
    {
        var o = new BattleMoveObject { X = 0x1000, Y = 0x2000, FrictionX = 0x40, MaxSpeed = 0x10, Flags = BattleMoveObject.FlagNoGravity };
        o.InVx = 0x200;
        o.Step(0x40);
        // vx = 0x200, friction (0x40·0x200) << 8 >> 16 = 0x80 → 0x180; no gravity (flag 2)
        Assert.Equal((short)0x180, o.Vx);
        Assert.Equal(0x1180, o.X);
        Assert.Equal((0x1000, 0x2000), (o.PrevX, o.PrevY));
        Assert.Equal((short)0, o.InVx);                                // inputs are cleared after the step
        // with no input the friction keeps slowing it; below 0x10 it snaps to 0 and the object counts as stopped
        for (int i = 0; i < 30; i++) o.Step(0);
        Assert.Equal((short)0, o.Vx);
        Assert.NotEqual(0u, o.Flags & BattleMoveObject.FlagStopped);
    }

    [Fact]
    public void GravityMaxSpeedAndBounds()
    {
        var o = new BattleMoveObject { X = 0x100, Y = 0x100, MaxSpeed = 2 };
        o.Step(0x80);
        Assert.Equal((short)0x80, o.Vy);                               // gravity after the clamp
        Assert.NotEqual(0u, o.Flags & BattleMoveObject.FlagFalling);
        o.InVy = -0x1000;
        o.Step(0x80);
        Assert.Equal((short)(-0x200 + 0x80), o.Vy);                    // clamped to −2·256, then gravity
        Assert.NotEqual(0u, o.Flags & BattleMoveObject.FlagRising);
        Assert.Equal(0u, o.Flags & BattleMoveObject.FlagFalling);      // cleared at the start of the frame
        o.InVx = -0x7000; o.MaxSpeed = 0x7F;
        o.Step(0);
        Assert.Equal(0, o.X);                                          // positions clamp at 0
    }

    [Fact]
    public void SoftFrictionAndFrozen()
    {
        var o = new BattleMoveObject { Vx = 0x100, MaxSpeed = 0x10, Flags = BattleMoveObject.FlagSoftFriction | BattleMoveObject.FlagNoGravity };
        o.Step(0);
        Assert.Equal((short)(0x100 - 6), o.Vx);                        // (v·6) >> 8 with no input
        Assert.Equal(0u, o.Flags & BattleMoveObject.FlagSoftFriction);
        var f = new BattleMoveObject { X = 5, Vx = 0x100, Flags = 0x200 };
        f.Step(0x40);
        Assert.Equal(5, f.X);                                          // frozen: nothing moves
        Assert.NotEqual(0u, f.Flags & BattleMoveObject.FlagStopped);
    }

    [Fact]
    public void StateSlotSwitchesWithExitCallbacks()
    {
        var log = new List<string>();
        var slot = new BattleStateSlot<string>();
        void A(string c) { if (slot.FirstFrame()) log.Add("enterA"); log.Add("A"); }
        void B(string c) { if (slot.FirstFrame()) log.Add("enterB"); log.Add("B"); }
        slot.Request("c", 1, A, _ => log.Add("exitA"));
        slot.Run("c");
        slot.Run("c");
        slot.Request("c", 2, B, null);
        slot.Run("c");
        Assert.Equal(["enterA", "A", "A", "exitA", "enterB", "B"], log);
        Assert.Equal((2, 1), (slot.Id, slot.PreviousId));
    }
}
