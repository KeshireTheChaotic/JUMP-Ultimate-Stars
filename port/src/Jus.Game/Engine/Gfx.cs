namespace Jus.Game.Engine;

/// <summary>Colour indices of 2, 4 or 8 bits (low bits first) or whole BGRA pixels (32), read by texel number:
/// tiled, tile t = 64 texels from t · 64 and <paramref name="Stride"/> tiles per row; linear, <paramref name="Stride"/> texels
/// per row. Texels past the end count as 0. <paramref name="Fixed"/>: the array never changes, so a graphics card may keep
/// it.</summary>
public readonly record struct Texels(Array Data, int Bits, bool Tiled, int Base, int Stride, bool Fixed)
{
    public int Count => Data is uint[] p ? p.Length : Data.Length * 8 / Bits;

    public int At(int x, int y) => Base + (Tiled ? ((y >> 3) * Stride + (x >> 3)) * 64 + (y & 7) * 8 + (x & 7) : y * Stride + x);

    /// <summary>The value at texel number <paramref name="i"/>, for the index formats.</summary>
    public static int Read(byte[] d, int bits, int i)
    {
        int o = bits == 8 ? i : bits == 4 ? i >> 1 : i >> 2;
        if ((uint)o >= (uint)d.Length) return 0;
        return bits == 8 ? d[o] : bits == 4 ? d[o] >> ((i & 1) * 4) & 0xF : d[o] >> ((i & 3) * 2) & 3;
    }
}

/// <summary>How texels become pixels. An index c above <see cref="Skip"/> takes <see cref="Palette"/>[base + c] (nothing when that is
/// past its end); others are transparent, or <see cref="Background"/> when it is not 0.</summary>
public readonly record struct Paint(uint[] Palette, int Base = 0)
{
    /// <summary>BGR555 vertex colour that multiplies the texel (<see cref="Gfx.Modulate"/>); 0x7FFF = none.</summary>
    public int Colour { get; init; } = 0x7FFF;
    /// <summary>0–256: (texel · a + below · (256 − a)) &gt;&gt; 8.</summary>
    public int Alpha { get; init; } = 256;
    public int Skip { get; init; }
    public uint Background { get; init; }
    /// <summary>Used in place of the palette's colour when it is not 0.</summary>
    public uint Solid { get; init; }
    /// <summary>One palette per 8x8 block of the picture; the base is then (n + 1) · 16.</summary>
    public byte[]? TilePalettes { get; init; }
    public int TilePaletteStride { get; init; }
}

/// <summary>A tile map as the BG hardware shows it: pixel (x, y) reads the map at ((RefX + Pb·y + Pa·x) &gt;&gt; 8,
/// (RefY + Pd·y + Pc·x) &gt;&gt; 8).</summary>
public readonly record struct TileLayer(byte[] Tiles, int Bits, uint[] Palette, ushort[] Entries, int MapW, int MapH)
{
    public int RefX { get; init; }
    public int RefY { get; init; }
    public int Pa { get; init; } = 0x100;
    public int Pb { get; init; }
    public int Pc { get; init; }
    public int Pd { get; init; } = 0x100;
    public bool Wrap { get; init; }
    /// <summary>4bpp: the entry's palette is taken modulo this.</summary>
    public int Palettes { get; init; } = 16;
    /// <summary>Drawn for colour 0; 0 = transparent.</summary>
    public uint Backdrop { get; init; }
    /// <summary>Drawn for a colour past the palette's end; 0 = nothing.</summary>
    public uint Missing { get; init; }
    public int Left { get; init; }
    public int Top { get; init; }
    public int Right { get; init; } = IScreen.Width;
    public int Bottom { get; init; } = IScreen.Height;
}

/// <summary>A textured triangle, set up for whole-number steps per pixel: three edge functions (inside = all ≥ 0) and the
/// texture position in 1/65536 texel, all given at pixel (Left, Top). Built by <see cref="Gfx.Triangle"/>.</summary>
public readonly record struct TriangleSteps(int Left, int Top, int Right, int Bottom,
    (int At, int X, int Y) Ea, (int At, int X, int Y) Eb, (int At, int X, int Y) Ec, (int At, int X, int Y) S, (int At, int X, int Y) T,
    int TexW, int TexH);

public enum MergeMode
{
    /// <summary>Drawn pixels replace what is below.</summary>
    Over,
    /// <summary>Every pixel, also the empty ones.</summary>
    Copy,
    /// <summary>The 3D layer: a pixel of polygon alpha A goes over what the layer holds as (s·(A+1) + d·(31−A)) / 32; the pixel's top
    /// byte keeps the larger alpha.</summary>
    Polygon,
    /// <summary>The 2D blend min(31, (s·A + d·B) &gt;&gt; 4) on 5-bit channels, plain where nothing is below.</summary>
    Blend,
    // World resampling. The two coordinate tables use 6 fractional bits.
    Scale2X, Linear,
    // Reducing transparent HUD layers. Keep pixels with at least half coverage.
    LinearOver,
}

/// <summary>The last step of a screen made of layers. The front-most drawn pixel by (priority, OBJ before BG0 before BG1…3) wins;
/// OBJ pixels carry 0x80 | priority in their top byte, 3D ones their polygon alpha.</summary>
public sealed class LayerStack
{
    public DsSurface? Obj, G3;
    /// <summary>BG1…BG3 at 1…3.</summary>
    public readonly DsSurface?[] Bg = new DsSurface?[4];
    /// <summary>Priority of BGn on line y at n · 192 + y (n = 1…3).</summary>
    public readonly byte[] Priority = new byte[4 * IScreen.Height];
    public int G3Priority;
    public uint Backdrop = 0xFF000000;
    /// <summary>BLDCNT: 0 off, 1 alpha blend, 2 <see cref="Lut"/> (brightness). A translucent 3D pixel in front always blends with its own
    /// alpha instead.</summary>
    public int Mode, First, Second, Eva, Evb;
    public byte[]? Lut;
}

/// <summary>What a graphics card has to offer to draw the game itself; without one the same operations run on the processor
/// (<see cref="Gfx"/>).</summary>
public interface IDrawTarget
{
    void Fill(int x, int y, int w, int h, uint colour);
    void Blit(in Texels texels, in Paint paint, int x0, ReadOnlySpan<short> columns, int y0, ReadOnlySpan<short> rows);
    void BlitAffine(in Texels texels, in Paint paint, int left, int top, int right, int bottom, int refX, int refY, int pa, int pb, int pc, int pd, int w, int h);
    void Tiles(in TileLayer layer);
    void Triangle(in Texels texels, in Paint paint, in TriangleSteps steps);
    void Merge(IDrawTarget source, MergeMode mode, int a, int b, uint tag, int x0, ReadOnlySpan<short> columns, int y0, ReadOnlySpan<short> rows);
    void Shade(byte[] lut, bool everything, ReadOnlySpan<uint> except);
    void Compose(LayerStack stack);
}

/// <summary>
/// The drawing operations of the game. The original hands its picture to the 2D and 3D engines; here every picture is made of these
/// few operations, which either run on the graphics card (<see cref="IDrawTarget"/>, the host's) or, bit for bit the same, on
/// the processor. Nothing else in the game reads or writes pixels.
/// </summary>
public static class Gfx
{
    private const int W = IScreen.Width, H = IScreen.Height;

    private static IDrawTarget? Card(IScreen s) => s as IDrawTarget ?? (s as DsSurface)?.Target;

    public static void Fill(IScreen s, int x, int y, int w, int h, uint colour)
    {
        int x1 = Math.Min(W, x + w), y1 = Math.Min(H, y + h);
        x = Math.Max(0, x); y = Math.Max(0, y);
        if (x >= x1 || y >= y1) return;
        if (Card(s) is { } card) { card.Fill(x, y, x1 - x, y1 - y, colour); return; }
        var px = s.Pixels;
        for (; y < y1; y++) px.Slice(y * W + x, x1 - x).Fill(colour);
    }

    /// <summary>Pixel (x0 + i, y0 + j) shows texel (columns[i], rows[j]); negative ones are skipped.</summary>
    public static void Blit(IScreen s, in Texels texels, in Paint paint, int x0, ReadOnlySpan<short> columns, int y0, ReadOnlySpan<short> rows)
    {
        if (!Clip(ref x0, ref columns, W) || !Clip(ref y0, ref rows, H) || paint.Alpha <= 0) return;
        if (Card(s) is { } card) { card.Blit(texels, paint, x0, columns, y0, rows); return; }
        var px = s.Pixels;
        for (int j = 0; j < rows.Length; j++)
        {
            int ty = rows[j];
            if (ty < 0) continue;
            var line = px.Slice((y0 + j) * W + x0, columns.Length);
            for (int i = 0; i < line.Length; i++)
                if (columns[i] >= 0) Put(ref line[i], texels, paint, columns[i], ty);
        }
    }

    private static bool Clip(ref int at, ref ReadOnlySpan<short> table, int size)
    {
        if (at < 0) { if (-at >= table.Length) return false; table = table[-at..]; at = 0; }
        if (at >= size) return false;
        if (at + table.Length > size) table = table[..(size - at)];
        return table.Length > 0;
    }

    /// <summary>A whole picture, unscaled, with its top-left at (x, y).</summary>
    public static void Blit(IScreen s, in Texels texels, in Paint paint, int x, int y, int w, int h, bool flipX = false, bool flipY = false)
    {
        Span<short> cols = stackalloc short[w], rows = stackalloc short[h];
        for (int i = 0; i < w; i++) cols[i] = (short)(flipX ? w - 1 - i : i);
        for (int i = 0; i < h; i++) rows[i] = (short)(flipY ? h - 1 - i : i);
        Blit(s, texels, paint, x, cols, y, rows);
    }

    private static void Put(ref uint dst, in Texels t, in Paint p, int tx, int ty)
    {
        int at = t.At(tx, ty);
        uint c;
        if (t.Bits == 32)
        {
            var d = (uint[])t.Data;
            c = (uint)at < (uint)d.Length ? d[at] : 0;
            if (c >> 24 == 0) return;
        }
        else
        {
            int n = Texels.Read((byte[])t.Data, t.Bits, at);
            if (n <= p.Skip)
            {
                if (p.Background == 0) return;
                c = p.Background;
            }
            else
            {
                int ink = p.TilePalettes is { } tp ? (tp[(ty >> 3) * p.TilePaletteStride + (tx >> 3)] + 1) * 16 + n : p.Base + n;
                if (ink >= p.Palette.Length) return;
                c = p.Solid != 0 ? p.Solid : p.Palette[ink];
            }
        }
        if (p.Colour != 0x7FFF) c = Modulate(c, p.Colour);
        dst = p.Alpha >= 256 ? c : Mix(c, dst, p.Alpha);
    }

    /// <summary>Pixel (x, y) of the rectangle shows texel ((refX + pa·x + pb·y) &gt;&gt; 8, (refY + pc·x + pd·y) &gt;&gt; 8), x and y counted
    /// from its top-left corner, where that lies in w x h.</summary>
    public static void BlitAffine(IScreen s, in Texels texels, in Paint paint, int left, int top, int right, int bottom, int refX, int refY, int pa, int pb, int pc, int pd, int w, int h)
    {
        if (left < 0) { refX -= pa * left; refY -= pc * left; left = 0; }
        if (top < 0) { refX -= pb * top; refY -= pd * top; top = 0; }
        right = Math.Min(W, right); bottom = Math.Min(H, bottom);
        if (left >= right || top >= bottom) return;
        if (Card(s) is { } card) { card.BlitAffine(texels, paint, left, top, right, bottom, refX, refY, pa, pb, pc, pd, w, h); return; }
        var px = s.Pixels;
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
            {
                int tx = refX + pa * (x - left) + pb * (y - top) >> 8, ty = refY + pc * (x - left) + pd * (y - top) >> 8;
                if ((uint)tx < (uint)w && (uint)ty < (uint)h) Put(ref px[y * W + x], texels, paint, tx, ty);
            }
    }

    public static void Tiles(IScreen s, in TileLayer l)
    {
        int x0 = Math.Max(0, l.Left), y0 = Math.Max(0, l.Top), x1 = Math.Min(W, l.Right), y1 = Math.Min(H, l.Bottom);
        if (x0 >= x1 || y0 >= y1 || l.MapW <= 0 || l.MapH <= 0) return;
        if (Card(s) is { } card) { card.Tiles(l with { Left = x0, Top = y0, Right = x1, Bottom = y1 }); return; }
        var px = s.Pixels;
        int mapW = l.MapW * 8, mapH = l.MapH * 8;
        for (int y = y0; y < y1; y++)
        {
            int lx = l.RefX + l.Pb * y, ly = l.RefY + l.Pd * y;
            for (int x = x0; x < x1; x++)
            {
                int sx = lx + l.Pa * x >> 8, sy = ly + l.Pc * x >> 8;
                if (l.Wrap)
                {
                    if ((uint)sx >= (uint)mapW) sx = (sx % mapW + mapW) % mapW;
                    if ((uint)sy >= (uint)mapH) sy = (sy % mapH + mapH) % mapH;
                }
                else if ((uint)sx >= (uint)mapW || (uint)sy >= (uint)mapH) continue;
                int e = l.Entries[(sy >> 3) * l.MapW + (sx >> 3)];
                int tx = (e & 0x400) != 0 ? 7 - (sx & 7) : sx & 7, ty = (e & 0x800) != 0 ? 7 - (sy & 7) : sy & 7;
                int c = Texels.Read(l.Tiles, l.Bits, (e & 0x3FF) * 64 + ty * 8 + tx);
                uint colour;
                if (c == 0) colour = l.Backdrop;
                else
                {
                    int ink = l.Bits == 8 ? (e >> 12) * 256 + c : (e >> 12) % l.Palettes * 16 + c;
                    colour = ink < l.Palette.Length ? l.Palette[ink] : l.Missing;
                }
                if (colour != 0) px[y * W + x] = colour;
            }
        }
    }

    /// <summary>A triangle of a 3D cell: corners in 1/16 pixel from (ox, oy), texture positions in 1/16 texel; a pixel is drawn when its
    /// centre is inside, with the texel its centre falls on (no filter), clamped to the texture.</summary>
    public static void Triangle(IScreen s, int ox, int oy, (int X, int Y, int S, int T) a, (int X, int Y, int S, int T) b,
        (int X, int Y, int S, int T) c, in Texels texels, int texW, int texH, in Paint paint)
    {
        long area = (long)(b.X - a.X) * (c.Y - a.Y) - (long)(b.Y - a.Y) * (c.X - a.X);
        if (area == 0 || paint.Alpha <= 0) return;
        if (area < 0) { (b, c) = (c, b); area = -area; }
        int x0 = Math.Max(0, ox + (Math.Min(a.X, Math.Min(b.X, c.X)) >> 4)), x1 = Math.Min(W, ox + (Math.Max(a.X, Math.Max(b.X, c.X)) >> 4) + 1);
        int y0 = Math.Max(0, oy + (Math.Min(a.Y, Math.Min(b.Y, c.Y)) >> 4)), y1 = Math.Min(H, oy + (Math.Max(a.Y, Math.Max(b.Y, c.Y)) >> 4) + 1);
        if (x0 >= x1 || y0 >= y1) return;
        long cx = (x0 - ox) * 16 + 8, cy = (y0 - oy) * 16 + 8;
        (long At, long X, long Y) Edge((int X, int Y, int, int) p, (int X, int Y, int, int) q) =>
            ((p.X - cx) * (q.Y - cy) - (p.Y - cy) * (q.X - cx), 16L * (p.Y - q.Y), 16L * (q.X - p.X));
        var ea = Edge(b, c);
        var eb = Edge(c, a);
        (long At, long X, long Y) ec = (area - ea.At - eb.At, -ea.X - eb.X, -ea.Y - eb.Y);
        static (int, int, int) Int((long At, long X, long Y) e) => (unchecked((int)e.At), unchecked((int)e.X), unchecked((int)e.Y));
        // the steps are rounded, so a position right on a texel's edge could fall to either side: 1/256 texel puts it on the far one
        (int, int, int) Tex(int ta, int tb, int tc)
        {
            double k = 4096.0 / area;
            int V(long wa, long wb, long wc) => unchecked((int)(long)Math.Round((wa * (double)ta + wb * (double)tb + wc * (double)tc) * k));
            return (V(ea.At, eb.At, ec.At) + 256, V(ea.X, eb.X, ec.X), V(ea.Y, eb.Y, ec.Y));
        }
        var t = new TriangleSteps(x0, y0, x1, y1, Int(ea), Int(eb), Int(ec), Tex(a.S, b.S, c.S), Tex(a.T, b.T, c.T), texW, texH);
        if (Card(s) is { } card) { card.Triangle(texels, paint, t); return; }
        var px = s.Pixels;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int i = x - x0, j = y - y0;
                int At((int At, int X, int Y) e) => unchecked(e.At + e.X * i + e.Y * j);
                if ((At(t.Ea) | At(t.Eb) | At(t.Ec)) < 0) continue;
                Put(ref px[y * W + x], texels, paint, Math.Clamp(At(t.S) >> 16, 0, texW - 1), Math.Clamp(At(t.T) >> 16, 0, texH - 1));
            }
    }

    /// <summary>A layer onto a screen (or another layer). <paramref name="tag"/>, when not 0, replaces the top byte of the pixels
    /// (<see cref="LayerStack"/>).</summary>
    public static void Merge(IScreen s, IScreen source, MergeMode mode = MergeMode.Over, int a = 0, int b = 0, uint tag = 0)
    {
        Span<short> cols = stackalloc short[W];
        for (int i = 0; i < W; i++) cols[i] = (short)i;
        Merge(s, source, 0, cols, 0, cols[..H], mode, a, b, tag);
    }

    /// <summary>The part of the layer inside the rectangle [x0, x1) x [y0, y1), moved by (dx, dy).</summary>
    public static void MergeRect(IScreen s, IScreen source, int x0, int y0, int x1, int y1, MergeMode mode, int dx = 0, int dy = 0)
    {
        x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(W, x1); y1 = Math.Min(H, y1);
        if (x0 >= x1 || y0 >= y1) return;
        Span<short> cols = stackalloc short[x1 - x0], rows = stackalloc short[y1 - y0];
        for (int i = 0; i < cols.Length; i++) cols[i] = (short)(x0 + i);
        for (int i = 0; i < rows.Length; i++) rows[i] = (short)(y0 + i);
        Merge(s, source, x0 + dx, cols, y0 + dy, rows, mode);
    }

    private static short[][] DoubleAxis(int size) => [.. Enumerable.Range(0, 2).Select(q =>
        Enumerable.Range(0, size).Select(i => (short)((q * size + i) / 2)).ToArray())];
    private static readonly short[][] DoubleX = DoubleAxis(IScreen.Width), DoubleY = DoubleAxis(IScreen.Height);

    /// <summary>One quadrant of a 2× nearest-neighbour overlay or lower display.</summary>
    public static void DoubleQuadrant(IScreen to, IScreen source, int quadrant, MergeMode mode = MergeMode.Over) =>
        Merge(to, source, 0, DoubleX[quadrant & 1], 0, DoubleY[quadrant >> 1], mode);

    /// <summary>Pixel (x0 + i, y0 + j) takes the layer's pixel (columns[i], rows[j]); negative ones are skipped.
    /// Scale2X and Linear use coordinates in sixty-fourths of a pixel.</summary>
    public static void Merge(IScreen s, IScreen source, int x0, ReadOnlySpan<short> columns, int y0, ReadOnlySpan<short> rows,
        MergeMode mode = MergeMode.Over, int a = 0, int b = 0, uint tag = 0)
    {
        if (!Clip(ref x0, ref columns, W) || !Clip(ref y0, ref rows, H)) return;
        if (Card(s) is { } card) { card.Merge(Card(source)!, mode, a, b, tag, x0, columns, y0, rows); return; }
        var src = source.Pixels;
        var px = s.Pixels;
        for (int j = 0; j < rows.Length; j++)
        {
            if (rows[j] < 0) continue;
            if (mode is MergeMode.Scale2X or MergeMode.Linear or MergeMode.LinearOver)
            {
                var line = px.Slice((y0 + j) * W + x0, columns.Length);
                for (int i = 0; i < columns.Length; i++)
                {
                    if (columns[i] < 0) continue;
                    uint sample = PixelFilter.Sample(src, columns[i], rows[j], mode);
                    if (sample != 0 || mode != MergeMode.LinearOver) line[i] = sample;
                }
                continue;
            }
            var from = src.Slice(rows[j] * W, W);
            var to = px.Slice((y0 + j) * W + x0, columns.Length);
            for (int i = 0; i < to.Length; i++)
            {
                if (columns[i] < 0) continue;
                uint c = from[columns[i]], d = to[i];
                if (c >> 24 == 0 && mode != MergeMode.Copy) continue;
                switch (mode)
                {
                    case MergeMode.Polygon:
                        uint old = d >> 24;
                        bool over = a < 31 && old != 0;
                        d = (over ? BlendPolygon(c, d, a) : c) & 0xFFFFFF | (over ? Math.Max((uint)a, old) : (uint)a) << 24;
                        break;
                    case MergeMode.Blend: d = d >> 24 != 0 ? Blend5(c, d, a, b) : c; break;
                    default: d = tag != 0 ? c & 0xFFFFFF | tag << 24 : c; break;
                }
                to[i] = d;
            }
        }
    }

    /// <summary>Every channel of the screen through a table of 256 values; empty pixels stay empty unless
    /// <paramref name="everything"/>. <paramref name="except"/>: 4 spans per line (left | right &lt;&lt; 16, right exclusive) that keep their
    /// colours, or nothing.</summary>
    public static void Shade(IScreen s, byte[] lut, bool everything = false, ReadOnlySpan<uint> except = default)
    {
        if (Card(s) is { } card) { card.Shade(lut, everything, except); return; }
        var px = s.Pixels;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                ref uint c = ref px[y * W + x];
                if (!everything && c >> 24 == 0) continue;
                if (except.Length != 0 && Inside(except.Slice(y * 4, 4), x)) continue;
                c = Look(lut, c);
            }
    }

    private static bool Inside(ReadOnlySpan<uint> spans, int x)
    {
        foreach (uint s in spans)
            if (x >= (int)(s & 0xFFFF) && x < (int)(s >> 16)) return true;
        return false;
    }

    /// <summary>The spans of <see cref="Shade"/> for the hardware's two windows.</summary>
    public static uint[] Windows(DsWindow? w0, DsWindow? w1)
    {
        var r = new uint[H * 4];
        for (int k = 0; k < 2; k++)
        {
            if ((k == 0 ? w0 : w1) is not { } w) continue;
            for (int y = 0; y < H; y++)
            {
                if (!(w.Top < w.Bottom ? y >= w.Top && y < w.Bottom : w.Top > w.Bottom && (y >= w.Top || y < w.Bottom))) continue;
                (r[y * 4 + k * 2], r[y * 4 + k * 2 + 1]) = w.Left < w.Right ? ((uint)w.Left | (uint)w.Right << 16, 0u)
                    : w.Left > w.Right ? ((uint)w.Left | 256u << 16, (uint)w.Right << 16) : (0u, 0u);
            }
        }
        return r;
    }

    public static void Compose(IScreen s, LayerStack k)
    {
        if (Card(s) is { } card) { card.Compose(k); return; }
        var px = s.Pixels;
        ReadOnlySpan<uint> obj = k.Obj is { } o ? o.Pixels : default, g3 = k.G3 is { } g ? g.Pixels : default;
        ReadOnlySpan<uint> b1 = k.Bg[1] is { } l1 ? l1.Pixels : default, b2 = k.Bg[2] is { } l2 ? l2.Pixels : default, b3 = k.Bg[3] is { } l3 ? l3.Pixels : default;
        for (int i = 0; i < px.Length; i++)
        {
            int k1 = int.MaxValue, k2 = int.MaxValue, bit1 = 0x20, bit2 = 0x20, y = i / W;
            uint c1 = k.Backdrop, c2 = k.Backdrop;
            void Offer(int key, uint c, int bit)
            {
                if (c >> 24 == 0) return;
                if (key < k1) { k2 = k1; c2 = c1; bit2 = bit1; k1 = key; c1 = c; bit1 = bit; }
                else if (key < k2) { k2 = key; c2 = c; bit2 = bit; }
            }
            if (obj.Length != 0) Offer((int)(obj[i] >> 24 & 3) * 8, obj[i], 0x10);
            if (g3.Length != 0) Offer(k.G3Priority * 8 + 1, g3[i], 1);
            if (b1.Length != 0) Offer(k.Priority[H + y] * 8 + 2, b1[i], 2);
            if (b2.Length != 0) Offer(k.Priority[2 * H + y] * 8 + 3, b2[i], 4);
            if (b3.Length != 0) Offer(k.Priority[3 * H + y] * 8 + 4, b3[i], 8);
            uint r = c1;
            if (bit1 == 1 && c1 >> 24 < 31) r = BlendPolygon(c1, c2, (int)(c1 >> 24));
            else if (k.Mode == 2 && (k.First & bit1) != 0) r = Look(k.Lut!, c1);
            else if (k.Mode == 1 && (k.First & bit1) != 0 && (k.Second & bit2) != 0) r = Blend5(c1, c2, k.Eva, k.Evb);
            px[i] = r | 0xFF000000;
        }
    }

    // --- colours ---

    private static uint Look(byte[] lut, uint c) =>
        0xFF000000 | (uint)lut[c >> 16 & 0xFF] << 16 | (uint)lut[c >> 8 & 0xFF] << 8 | lut[c & 0xFF];

    private static uint Mix(uint src, uint dst, int a)
    {
        uint Ch(int shift) => (uint)((int)(src >> shift & 0xFF) * a + (int)(dst >> shift & 0xFF) * (256 - a) >> 8);
        return 0xFF000000 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }

    /// <summary>The 3D engine's blend with a polygon alpha of 0–31: (s·(a+1) + d·(31−a)) / 32 per channel.</summary>
    public static uint BlendPolygon(uint src, uint dst, int a)
    {
        uint Ch(int sh) => (uint)((int)(src >> sh & 0xFF) * (a + 1) + (int)(dst >> sh & 0xFF) * (31 - a) >> 5);
        return 0xFF000000 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }

    /// <summary>The 2D engine's alpha blend on 5-bit channels: min(31, (s·eva + d·evb) &gt;&gt; 4).</summary>
    public static uint Blend5(uint src, uint dst, int eva, int evb)
    {
        uint Ch(int sh)
        {
            int v = Math.Min(31, (int)(src >> sh + 3 & 0x1F) * eva + (int)(dst >> sh + 3 & 0x1F) * evb >> 4);
            return (uint)(v << 3 | v >> 2);
        }
        return 0xFF000000 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }

    /// <summary>Texture times vertex colour, ((T + 1) · (V + 1) − 1) / 64 on 6-bit channels; <paramref name="colour"/> is BGR555.</summary>
    public static uint Modulate(uint texel, int colour)
    {
        static int Six(int c) => c == 0 ? 0 : c * 2 + 1;
        uint Ch(int shift, int vertex)
        {
            uint c = (uint)((Six((int)(texel >> shift + 3 & 0x1F)) + 1) * (Six(vertex & 0x1F) + 1) - 1 >> 7);
            return c << 3 | c >> 2;
        }
        return 0xFF000000 | Ch(16, colour) << 16 | Ch(8, colour >> 5) << 8 | Ch(0, colour >> 10);
    }

    private static readonly byte[]?[] Master = new byte[]?[33], Blend = new byte[]?[33];

    /// <summary>The master brightness (−16 … 16) on 8-bit channels (<see cref="Brightness.Apply"/>).</summary>
    public static byte[] BrightnessLut(int level) => Master[Math.Clamp(level, -16, 16) + 16] ??= Table(c => Brightness.Apply((uint)c, level));

    /// <summary>The blend unit's brightness on 5-bit channels: &gt; 0 brighter, &lt; 0 darker, 16 = full.</summary>
    public static byte[] BlendLut(int level) => Blend[Math.Clamp(level, -16, 16) + 16] ??=
        Table(c => DsDisplay.Color((uint)c, 0, level < 0 ? DsBlendMode.Darken : DsBlendMode.Brighten, 0, 0, Math.Abs(level)));

    private static byte[] Table(Func<int, uint> f)
    {
        var t = new byte[256];
        for (int i = 0; i < 256; i++) t[i] = (byte)f(i);
        return t;
    }
}
