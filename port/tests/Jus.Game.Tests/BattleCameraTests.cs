using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class BattleCameraTests
{
    [Fact]
    public void Mt19937MatchesTheReferenceGenerator()
    {
        // reference genrand_int32 for seed 5489 (= 0x1571, the default FUN_02030F68 uses when never seeded)
        var a = new Mt19937(5489);
        Assert.Equal(3499211612u, a.Next());
        Assert.Equal(581869302u, a.Next());
        var b = new Mt19937();
        Assert.Equal(3499211612u, b.Next());
        var c = new Mt19937(5489);
        uint v = 0;
        for (int i = 0; i < 10000; i++) v = c.Next();
        Assert.Equal(4123659995u, v);
    }

    [Fact]
    public void RuntimeDivideEdgeCases()
    {
        Assert.Equal(7, BattleDiv.Div(7, 0));      // FUN_0200D12C: a / 0 = a
        Assert.Equal(-3, BattleDiv.Div(-7, 2));
        Assert.Equal(0u, BattleDiv.UMod(12345, 0)); // FUN_0200D338: r1 stays 0
        Assert.Equal(1u, BattleDiv.UMod(12345, 8));
    }

    [Fact]
    public void FollowsWithAQuarterStepEase()
    {
        var cam = new BattleCamera(new Mt19937(1));
        (int X, int Y) pos = (300 << 8, 200 << 8);
        cam.SetTarget(0, () => pos);
        Assert.True(cam.Follow(0));
        Assert.Equal((300 << 8, 200 << 8), (cam.X, cam.Y));
        pos = (340 << 8, 200 << 8);
        cam.Update();
        Assert.Equal((300 << 8) + ((40 << 8) >> 2), cam.X);
        Assert.Equal((0x80 - (cam.X >> 8)) << 12, cam.NodeAX);
        Assert.Equal((0x78 - 200) << 12, cam.NodeAY);
        Assert.Equal(-(cam.X >> 8) << 12, cam.NodeBX);
        for (int i = 0; i < 100; i++) cam.Update();
        Assert.Equal((340 << 8) - 3, cam.X);          // d >> 2 is 0 once d < 4: it settles 3/256 px short
        Assert.Equal((10 + 0x80 - 339, 5 + 0x78 - 200), cam.ToScreen(10, 5));
    }

    [Fact]
    public void HoldStopsFollowingAndFollowNextSkipsMissingTargets()
    {
        var cam = new BattleCamera(new Mt19937(1));
        (int X, int Y) p0 = (100 << 8, 100 << 8), p2 = (500 << 8, 300 << 8);
        cam.SetTarget(0, () => p0);
        cam.SetTarget(2, () => p2);
        cam.Follow(0);
        cam.Update();
        cam.Hold(0, true);
        p0 = (200 << 8, 100 << 8);
        cam.Update();
        Assert.Equal(100 << 8, cam.X);
        Assert.True(cam.Follow(2));                  // held: answers 1 and changes nothing
        Assert.Equal(0, cam.Player);
        cam.Hold(0, false);
        cam.FollowNext();                            // 1 has no target → 2
        Assert.Equal(2, cam.Player);
        Assert.Equal(500 << 8, cam.X);
        cam.ClearTarget(2);
        Assert.False(cam.Follow(2));
    }

    [Fact]
    public void QuakeShakesNodeAWithinTheAmplitudeAndEndsCentred()
    {
        var cam = new BattleCamera(new Mt19937(42));
        (int X, int Y) pos = (400 << 8, 300 << 8);
        cam.SetTarget(0, () => pos);
        cam.Follow(0);
        cam.Quake(8, 4, 8);
        int bx = (0x80 - 400) << 12, by = (0x78 - 300) << 12;
        for (int i = 0; i < 8; i++)
        {
            cam.Update();
            int ox = (cam.NodeAX - bx) >> 12, oy = (cam.NodeAY - by) >> 12;
            Assert.InRange(ox, 0, 3);
            Assert.InRange(oy, 0, 7);
            // The downward 2P arrow during Up+X stays put as the stage shakes.
            Assert.Equal((154, 200), cam.MarkerPosition(426, 380));
            Assert.Equal((154 + ox, 200 + oy), cam.ToScreen(426, 380));
            if (i == 7) Assert.Equal((0, 0), (ox, oy));   // n = 0: amplitude·0/0 = 0
        }
        Assert.Equal(0, cam.QuakeLeft);
        cam.Update();
        Assert.Equal((bx, by), (cam.NodeAX, cam.NodeAY));
    }
}
