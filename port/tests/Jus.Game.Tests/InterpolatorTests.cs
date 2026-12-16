using Jus.Game.Engine;

namespace Jus.Game.Tests;

public sealed class InterpolatorTests
{
    [Fact]
    public void VectorUsesTruncatedParameterAndFlooredMultiply()
    {
        // TopMenu pulse: 1.0 -> 0x111E over 15 frames. t(1) = 4096/15 = 273, 0x11E*273 >> 12 = 19.
        Assert.Equal(0x1000, LinearInterpolator.Vector(0x1000, 0x111E, 0, 0, 15));
        Assert.Equal(0x1000 + 19, LinearInterpolator.Vector(0x1000, 0x111E, 1, 0, 15));
        Assert.Equal(0x111E, LinearInterpolator.Vector(0x1000, 0x111E, 15, 0, 15));
        // Title effects: 0x1333 -> 0x1000 over 4 frames; a negative delta floors (rounds down).
        Assert.Equal(0x1333 + ((-0x333 * 1024) >> 12), LinearInterpolator.Vector(0x1333, 0x1000, 1, 0, 4));
        Assert.Equal(0x1266, LinearInterpolator.Vector(0x1333, 0x1000, 1, 0, 4));   // floor(-204.75) = -205
        Assert.Equal(0x1000, LinearInterpolator.Vector(0x1333, 0x1000, 4, 0, 4));
    }

    [Fact]
    public void OtherCurvesWeightTheLinearParameter()
    {
        const int half = 0x800, one = 0x1000;
        // D2: t²
        Assert.Equal(0x400, LinearInterpolator.Weight(LinearInterpolator.Quadratic, half));
        // SI: (cos(π + π·t) + 1) / 2 — 0 at the start, ½ in the middle, 1 at the end
        Assert.Equal(0, LinearInterpolator.Weight(LinearInterpolator.Sine, 0));
        Assert.InRange(LinearInterpolator.Weight(LinearInterpolator.Sine, half), half - 2, half + 2);
        Assert.InRange(LinearInterpolator.Weight(LinearInterpolator.Sine, one), one - 2, one);
        // HS: cos(π + π·t/2) + 1 — an ease-in: 1 − cos 45° ≈ 0.293 at the middle
        Assert.Equal(0, LinearInterpolator.Weight(LinearInterpolator.HalfSine, 0));
        Assert.InRange(LinearInterpolator.Weight(LinearInterpolator.HalfSine, half), 1195, 1205);
        Assert.InRange(LinearInterpolator.Weight(LinearInterpolator.HalfSine, one), one - 2, one + 1);
        Assert.Equal(LinearInterpolator.Vector(0x1000, 0x111E, 5, 0, 15),
            LinearInterpolator.Vector(LinearInterpolator.Linear, 0x1000, 0x111E, 5, 0, 15));
    }

    [Fact]
    public void IntegerRoundsTowardZero()
    {
        Assert.Equal(-1, LinearInterpolator.Integer(0, -3, 1, 0, 2));   // -1.5 -> -1 (vector form would give -2)
        Assert.Equal(-2, LinearInterpolator.Vector(0, -3, 1, 0, 2));
        Assert.Equal(1, LinearInterpolator.Integer(0, 3, 1, 0, 2));
    }
}
