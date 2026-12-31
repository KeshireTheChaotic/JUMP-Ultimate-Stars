namespace Jus.Game.Engine;

/// <summary>
/// Where the DS 3D engine puts the upright pictures of the game: 3D sprites (ITCM 0x01FF804C) and part lists (FUN_0202B9E4). Read from
/// the code and checked against the display lists and pictures of the original in melonDS (2026-12-29).
/// <list type="bullet">
/// <item>The projection is MTX_ORTHO (FUN_020666F0) with w = 0x400000: a pixel is 0x8000 clip units wide and 43691 high (0x400000 / 96
/// rounded up).</item>
/// <item>A sprite's node is cut to whole pixels (0x01FF82A0..C0), its scale goes to MTX_SCALE · 256 (0x01FF82F0..8324) and its corners are
/// pixels · 16.</item>
/// <item>The viewport division halves coordinates and w when w is above 0xFFFF. Because of the lost half, a corner at line 1
/// comes out at line 0; all other whole lines stay.</item>
/// <item>A polygon cut off at the top of the screen whose last corner comes out at line 0 still fills that line (<see cref="Bottom"/>).</item>
/// <item>A polygon fills the pixels from its first corner up to, not including, the last. Pixel i of n shows the texture at i / n of the
/// way (in 1/16 texels, rounded down), not at the pixel's middle.</item>
/// <item>A flipped part's texture runs from (end − ½) to (start − ½) texel (0x01FF804C, −0x800).</item>
/// </list></summary>
public static class FlatPolygon
{
    private const int LineHeight = 43691;

    /// <summary>The screen column of a corner <paramref name="offset"/> pixels from a node, at a 20.12 scale.</summary>
    public static int Column(int node, int offset, int scale = 0x1000) => node + (int)((long)offset * scale >> 12);

    /// <summary>The screen line of a corner.</summary>
    public static int Line(int node, int offset, int scale = 0x1000) => (int)((Clip(node, offset, scale) >> 1) * 192 >> 22);

    /// <summary>The screen line of a polygon's lower corner, with the first corner at line <paramref name="top"/>. When both come out at line
    /// 0, the polygon has no height and is drawn as one line (measured with a strip and the clock, each with one line left on the screen).</summary>
    public static int Bottom(int top, int node, int offset, int scale = 0x1000)
    {
        int line = Line(node, offset, scale);
        return line == 0 && top <= 0 && Clip(node, offset, scale) > 0 ? 1 : line;
    }

    private static long Clip(int node, int offset, int scale)
    {
        long row = (long)scale * 256 * -LineHeight >> 12;
        return (long)LineHeight * node - (offset * 16L * row >> 12);
    }

    /// <summary>The texel of each pixel of a side of <paramref name="size"/> pixels, from pixel <paramref name="first"/> on. The texture runs from
    /// <paramref name="from"/> to <paramref name="to"/>, in 1/16 texels.</summary>
    public static void Texels(Span<short> table, int first, int size, int from, int to)
    {
        for (int k = 0; k < table.Length; k++)
        {
            int i = first + k;
            long t = from <= to ? from + (long)(to - from) * i / size : to + (long)(from - to) * (size - i) / size;
            table[k] = (short)(t >> 4);
        }
    }
}
