using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;
using Xunit;

namespace Jus.Game.Tests;

/// <summary>The shot node rotations (FUN_0216DE40 / 0x0216F7AC / FUN_0216C028 / 0x0216CB04 → FUN_02023738) and the
/// rotated path of the 3D sprite writer (ITCM 0x01FF804C).</summary>
public sealed class BattleShotRotationTests
{
    [Theory]
    // expected values from the same single-precision steps computed independently (numpy float32)
    [InlineData(256, 0, 0x0000)]
    [InlineData(0, 256, 0x3FFD)]
    [InlineData(-256, 0, 0x7FFE)]
    [InlineData(0, -256, 0xC003)]
    [InlineData(181, 181, 0x1FFD)]
    [InlineData(-100, 37, 0x718F)]
    [InlineData(3, -250, 0xC07F)]
    public void TheAngleFollowsTheFloatArithmetic(short x, short y, int angle)
        => Assert.Equal(angle, BattleShotRotation.Angle(x, y));

    [Fact]
    public void FacingLeftSubtractsAHalfTurn()
        => Assert.Equal(0x3FFD - 0x8000, BattleShotRotation.Facing(0, 256, true));

    private static BattleShotNode Node()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/hs_b_01.aar");
        for (int v = 1; v <= 9; v++)
            try { res.Mount($"chr/hs_b_01_{v}.aar"); } catch (Exception e) when (e is FileNotFoundException or IOException) { }
        var node = new BattleShotNodeLookup(res).Create(0x7C143)!;
        Assert.True(node.Sprite.Bank.Texture.IsLinear);                                 // a 3D (linear texture) cell
        return node;
    }

    private static uint[] Draw(Ov06CharaSprite sprite)
    {
        var screen = new FakeScreen();
        sprite.Draw(screen, 128, 96);
        return screen.Pixels.ToArray();
    }

    [Fact]
    public void AngleZeroWithoutTheInsetDrawsAsTheUnrotatedCell()
    {
        var sprite = Node().Sprite;
        var plain = Draw(sprite);
        Assert.Contains(plain, p => p != 0);
        sprite.Rotation = 0;
        sprite.TexInset = false;
        Assert.Equal(plain, Draw(sprite));
    }

    [Fact]
    public void AHalfTurnDrawsAsBothFlips()
    {
        // m = (cos π, sin π, …) = (−0x1000, 0, 0, −0x1000): every corner mirrors through the node origin, and the texture
        // runs backwards as the flipped path's does
        var sprite = Node().Sprite;
        sprite.Flipped = true; sprite.FlippedV = true;
        var flipped = Draw(sprite);
        sprite.Flipped = false; sprite.FlippedV = false;
        sprite.Rotation = 0x8000;
        sprite.TexInset = false;
        Assert.Equal(flipped, Draw(sprite));
    }

    [Fact]
    public void AQuarterTurnPutsTheCellOnItsSide()
    {
        var sprite = Node().Sprite;
        var plain = Draw(sprite);
        sprite.Rotation = 0x4000;
        sprite.TexInset = true;
        var turned = Draw(sprite);
        static (int W, int H) Box(uint[] px)
        {
            int x0 = 256, x1 = -1, y0 = 192, y1 = -1;
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i] == 0) continue;
                int x = i % 256, y = i / 256;
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
            }
            return (x1 - x0, y1 - y0);
        }
        var (w, h) = Box(plain);
        var (w2, h2) = Box(turned);
        Assert.InRange(w2, h - 2, h + 2);                                               // the inset trims at most a texel
        Assert.InRange(h2, w - 2, w + 2);
    }
}
