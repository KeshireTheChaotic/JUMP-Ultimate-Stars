using Jus.Game.Assets;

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

    /// <summary>Upright jus_TagSPD3 cells (ITCM 0x01FF804C). MTX_SCALE (0x01FF82F0) acts on the
    /// corners before the viewport division. Interpolate over the resulting integer rectangle,
    /// including the part of it outside the clip window. Flipping a node mirrors the part's
    /// placement as well as its texture. A flip in the part itself only mirrors the texture.</summary>
    internal static void DrawSprite(IScreen screen, SpritePart[] parts, DsigImage tex, int x, int y,
        int sx, int sy, bool flipped, bool flippedV, int colour, int alpha,
        int left = 0, int top = 0, int right = IScreen.Width, int bottom = IScreen.Height, uint[]? palette = null)
    {
        if (sx == 0 || sy == 0) return;
        left = Math.Max(0, left);
        top = Math.Max(0, top);
        right = Math.Min(IScreen.Width, right);
        bottom = Math.Min(IScreen.Height, bottom);
        Span<short> columns = stackalloc short[IScreen.Width], lines = stackalloc short[IScreen.Height];
        foreach (var part in parts)
        {
            int code = part.Size & 0xF;
            if (code >= DstxBank.Sizes.Length) continue;
            var (w, h) = DstxBank.Sizes[code];
            int px = flipped ? -part.X - w : part.X, py = flippedV ? -part.Y - h : part.Y;
            int l = Column(x, px, sx), t = Line(y, py, sy);
            int r = Column(x, px + w, sx), b = Bottom(t, y, py + h, sy);
            int l0 = Math.Max(l, left), t0 = Math.Max(t, top);
            int r1 = Math.Min(r, right), b1 = Math.Min(b, bottom);
            if (l0 >= r1 || t0 >= b1) continue;

            // Flag 0x40 selects four colours at double width (FUN_020660D0).
            var picture = tex.LinearTexels((part.Size & 0x40) != 0);
            var across = columns[..(r1 - l0)];
            var down = lines[..(b1 - t0)];
            Map(across, l0 - l, r - l, w, flipped ^ (part.Size & 0x10) != 0, (part.Tile & 31) * 8, picture.Stride);
            Map(down, t0 - t, b - t, h, flippedV ^ (part.Size & 0x20) != 0, (part.Tile >> 5) * 8, tex.Height);
            Gfx.Blit(screen, picture, new(palette ?? tex.Palette, part.Palette * 16) { Colour = colour, Alpha = alpha }, l0, across, t0, down);
        }
    }

    private static void Map(Span<short> table, int first, int size, int source, bool flip, int at, int limit)
    {
        if (size == source)
        {
            for (int i = 0; i < table.Length; i++)
                table[i] = (short)(flip ? source - 1 - first - i : first + i);
        }
        else Texels(table, first, size, flip ? source * 16 - 8 : 0, flip ? -8 : source * 16);
        foreach (ref short t in table)
            t = (short)(t >= 0 && at + t < limit ? at + t : -1);
    }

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
