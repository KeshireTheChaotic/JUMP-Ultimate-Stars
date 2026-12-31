using static Jus.Gpu.Node;

namespace Jus.Gpu;

/// <summary>The drawing programs: <see cref="Jus.Game.Engine.Gfx"/>'s operations for one pixel, with the same whole-number arithmetic, so the
/// picture is the same bit for bit (KernelTests). The parameters follow the order in which <see cref="GpuCanvas"/> gives them.</summary>
public static class Kernels
{
    private static readonly Node Inside = X < Param(3) & Y < Param(4);
    private static readonly Node PixelX = Param(1) + X, PixelY = Param(2) + Y;
    internal static readonly Node Here = Param(0) + PixelY * 256 + PixelX;
    private static readonly Node Below = Pixel(Inside, Here);

    private static Node Data(Node valid, Node at) => Make(Op.Data, If(valid, at, 0));
    private static Node Pixel(Node valid, Node at) => Make(Op.Pixel, If(valid, at, 0));
    /// <summary>Entry <paramref name="i"/> of a table of signed 16-bit / of 8-bit values.</summary>
    private static Node Half(Node valid, Node table, Node i) => Data(valid, table + (i >> 1)) << (16 - (i & 1) * 16) >> 16;
    private static Node Byte(Node valid, Node table, Node i) => Data(valid, table + (i >> 2)) >> (i & 3) * 8 & 0xFF;

    private static Node Drawn(Node pixel) => Not(pixel >>> 24, 0);
    private static Node Channel(Node pixel, int shift) => pixel >> shift & 0xFF;
    private static Node Channels(Func<int, Node> channel) => (Node)0xFF000000u | channel(16) << 16 | channel(8) << 8 | channel(0);
    /// <summary>5 bits to 8.</summary>
    private static Node Wide(Node v) => v << 3 | v >> 2;

    private static Node Mix(Node s, Node d, Node a) => Channels(c => Channel(s, c) * a + Channel(d, c) * (256 - a) >> 8);
    private static Node BlendPolygon(Node s, Node d, Node a) => Channels(c => Channel(s, c) * (a + 1) + Channel(d, c) * (31 - a) >> 5);
    private static Node Blend5(Node s, Node d, Node eva, Node evb) =>
        Channels(c => Wide(Min(31, (s >> c + 3 & 0x1F) * eva + (d >> c + 3 & 0x1F) * evb >> 4)));
    private static Node Look(Node valid, Node lut, Node s) => Channels(c => Byte(valid, lut, Channel(s, c)));
    private static Node Modulate(Node s, Node colour)
    {
        static Node Six(Node v) => If(Is(v, 0), 0, v * 2 + 1);
        return Channels(c => Wide((Six(s >> c + 3 & 0x1F) + 1) * (Six(colour >> (16 - c) / 8 * 5 & 0x1F) + 1) - 1 >> 7));
    }

    /// <summary>Hands out the parameters after the common five.</summary>
    private sealed class Next(int at = 5)
    {
        public Node P() => Param(at++);
        public (Node, Node, Node) P3() => (P(), P(), P());
    }

    /// <summary>Gfx.Put: texel (tx, ty), read and coloured. Parameters: first word, bits, tiled, base, stride, texel count; palette (word,
    /// base, length), colour, alpha, skip, background, solid, tile palettes (word or −1, stride).</summary>
    private static (Node When, Node Value) Texel(Next p, Node on, Node tx, Node ty)
    {
        Node words = p.P(), bits = p.P(), tiled = p.P(), first = p.P(), stride = p.P(), count = p.P();
        Node palette = p.P(), start = p.P(), length = p.P(), colour = p.P(), alpha = p.P();
        Node skip = p.P(), background = p.P(), solid = p.P(), sets = p.P(), setStride = p.P();
        var at = first + If(Not(tiled, 0), ((ty >> 3) * stride + (tx >> 3)) * 64 + (ty & 7) * 8 + (tx & 7), ty * stride + tx);
        var there = on & at >= 0 & at < count;
        var whole = Is(bits, 32);
        var word = Data(there, words + (at * bits >> 5));
        var n = If(there, word >>> (at * bits & 31) & If(whole, -1, ((Node)1 << (bits & 31)) - 1), 0);
        var empty = !whole & n <= skip;
        var ink = If(sets >= 0, (Byte(on & sets >= 0, sets, (ty >> 3) * setStride + (tx >> 3)) + 1) * 16, start) + n;
        var known = on & !whole & ink < length;
        var c = If(whole, n, If(empty, background, If(Not(solid, 0), solid, Data(known, palette + ink))));
        var when = on & If2(whole, Drawn(n), If2(empty, Not(background, 0), known));
        c = If(Is(colour, 0x7FFF), c, Modulate(c, colour));
        return (when, If(alpha >= 256, c, Mix(c, Below, alpha)));
    }

    private static Node If2(Node when, Node then, Node otherwise) => when & then | !when & otherwise;

    /// <summary>+ colour.</summary>
    public static readonly Kernel Fill = new("fill", Inside, Param(5));

    /// <summary>+ column table, row table, texel.</summary>
    public static readonly Kernel Blit = MakeBlit();
    private static Kernel MakeBlit()
    {
        var p = new Next();
        Node tx = Half(Inside, p.P(), X), ty = Half(Inside, p.P(), Y);
        var (when, value) = Texel(p, Inside & tx >= 0 & ty >= 0, tx, ty);
        return new("blit", when, value);
    }

    /// <summary>+ reference x, y, pa, pb, pc, pd, picture width, height, texel.</summary>
    public static readonly Kernel BlitAffine = MakeBlitAffine();
    private static Kernel MakeBlitAffine()
    {
        var p = new Next();
        Node rx = p.P(), ry = p.P(), pa = p.P(), pb = p.P(), pc = p.P(), pd = p.P(), w = p.P(), h = p.P();
        Node tx = rx + pa * X + pb * Y >> 8, ty = ry + pc * X + pd * Y >> 8;
        var (when, value) = Texel(p, Inside & tx >= 0 & ty >= 0 & tx < w & ty < h, tx, ty);
        return new("affine", when, value);
    }

    /// <summary>+ reference x, y, pa, pb, pc, pd, map (word, width, height in tiles), wrap, tiles (word, bits, texel count), palette (word,
    /// length), palettes, backdrop, missing.</summary>
    public static readonly Kernel Tiles = MakeTiles();
    private static Kernel MakeTiles()
    {
        var p = new Next();
        Node rx = p.P(), ry = p.P(), pa = p.P(), pb = p.P(), pc = p.P(), pd = p.P();
        Node map = p.P(), width = p.P(), height = p.P(), wrap = p.P(), tiles = p.P(), bits = p.P(), count = p.P();
        Node palette = p.P(), length = p.P(), palettes = p.P(), backdrop = p.P(), missing = p.P();
        Node w = width * 8, h = height * 8;
        Node sx = rx + pb * PixelY + pa * PixelX >> 8, sy = ry + pd * PixelY + pc * PixelX >> 8;
        var inMap = sx >= 0 & sx < w & sy >= 0 & sy < h;
        static Node Around(Node v, Node size) => (v % size + size) % size;
        sx = If(Not(wrap, 0), Around(sx, w), sx);
        sy = If(Not(wrap, 0), Around(sy, h), sy);
        var on = Inside & (Not(wrap, 0) | inMap);
        var e = Half(on, map, (sy >> 3) * width + (sx >> 3)) & 0xFFFF;
        var tx = If(Is(e & 0x400, 0), sx & 7, 7 - (sx & 7));
        var ty = If(Is(e & 0x800, 0), sy & 7, 7 - (sy & 7));
        var at = (e & 0x3FF) * 64 + ty * 8 + tx;
        var there = on & at < count;
        var c = If(there, Data(there, tiles + (at * bits >> 5)) >>> (at * bits & 31) & ((Node)1 << bits) - 1, 0);
        var ink = If(Is(bits, 8), (e >> 12) * 256, (e >> 12) % palettes * 16) + c;
        var known = on & ink < length;
        var colour = If(Is(c, 0), backdrop, If(known, Data(known, palette + ink), missing));
        return new("tiles", on & Not(colour, 0), colour);
    }

    /// <summary>+ three edges, S, T (value, step in x, step in y each), texture width, height, texel.</summary>
    public static readonly Kernel Triangle = MakeTriangle();
    private static Kernel MakeTriangle()
    {
        // 5 + 15 + 2 + 16 parameters would be too many: a triangle's texels are linear and have no skip, background, solid or sets
        var p = new Next();
        Node At((Node At, Node X, Node Y) e) => e.At + e.X * X + e.Y * Y;
        Node a = At(p.P3()), b = At(p.P3()), c = At(p.P3()), s = At(p.P3()) >> 16, t = At(p.P3()) >> 16;
        Node w = p.P(), h = p.P(), words = p.P(), bits = p.P(), count = p.P(), palette = p.P(), start = p.P(), length = p.P(), colour = p.P(), alpha = p.P();
        var on = Inside & (a | b | c) >= 0;
        var at = Min(Max(t, 0), h - 1) * w + Min(Max(s, 0), w - 1);
        var there = on & at >= 0 & at < count;
        var n = If(there, Data(there, words + (at * bits >> 5)) >>> (at * bits & 31) & ((Node)1 << bits) - 1, 0);
        var known = on & Not(n, 0) & start + n < length;
        var v = Data(known, palette + start + n);
        v = If(Is(colour, 0x7FFF), v, Modulate(v, colour));
        return new("triangle", known, If(alpha >= 256, v, Mix(v, Below, alpha)));
    }

    /// <summary>+ source layer, column table, row table, mode (Over 0, Copy 1, Polygon 2, Blend 3), a, b, tag.</summary>
    public static readonly Kernel Merge = MakeMerge();
    private static Kernel MakeMerge()
    {
        var p = new Next();
        Node source = p.P(), sx = Half(Inside, p.P(), X), sy = Half(Inside, p.P(), Y), mode = p.P(), a = p.P(), b = p.P(), tag = p.P();
        var on = Inside & sx >= 0 & sy >= 0;
        var s = Pixel(on, source + sy * 256 + sx);
        var old = Below >>> 24;
        var over = a < 31 & Not(old, 0);
        var polygon = If(over, BlendPolygon(s, Below, a), s) & 0xFFFFFF | If(over, Max(a, old), a) << 24;
        var blend = If(Not(old, 0), Blend5(s, Below, a, b), s);
        var plain = If(Not(tag, 0), s & 0xFFFFFF | tag << 24, s);
        return new("merge", on & (Drawn(s) | Is(mode, 1)), If(Is(mode, 2), polygon, If(Is(mode, 3), blend, plain)));
    }

    public static readonly Kernel Scale2X = MakeScale(true), Linear = MakeScale(false), LinearOver = MakeScale(false, true);
    private static Kernel MakeScale(bool pixelArt, bool transparent = false)
    {
        var p = new Next();
        Node source = p.P(), u = Half(Inside, p.P(), X), v = Half(Inside, p.P(), Y);
        var on = Inside & u >= 0 & v >= 0;
        Node x = u >> 6, y = v >> 6;
        Node At(Node a, Node b) => Pixel(on, source + Min(191, Max(b, 0)) * 256 + Min(255, Max(a, 0)));
        var c = At(x, y);
        if (pixelArt)
        {
            Node dx = If(Is(u & 32, 0), -1, 1), dy = If(Is(v & 32, 0), -1, 1);
            var h = At(x + dx, y);
            var edge = Is(h, At(x, y + dy)) & Not(h, At(x - dx, y)) & Not(h, At(x, y - dy));
            return new("scale2x", on, If(edge, h, c));
        }
        Node right = At(x + 1, y), down = At(x, y + 1), diagonal = At(x + 1, y + 1);
        Node fx = u & 63, fy = v & 63;
        Node Sample(int shift) =>
            ((Channel(c, shift) * (64 - fx) + Channel(right, shift) * fx) * (64 - fy)
             + (Channel(down, shift) * (64 - fx) + Channel(diagonal, shift) * fx) * fy + 2048) >> 12;
        return transparent ? new("linearOver", on & Sample(24) >= 128, Channels(Sample))
            : new("linear", on, Channels(Sample));
    }

    /// <summary>+ table, everything, spans (word or −1).</summary>
    public static readonly Kernel Shade = MakeShade();
    private static Kernel MakeShade()
    {
        var p = new Next();
        Node lut = p.P(), everything = p.P(), spans = p.P();
        var some = Inside & spans >= 0;
        Node? kept = null;
        for (int i = 0; i < 4; i++)
        {
            var s = Data(some, spans + PixelY * 4 + i);
            var hit = PixelX >= (s & 0xFFFF) & PixelX < (s >>> 16);
            kept = kept is null ? hit : kept | hit;
        }
        return new("shade", Inside & (Drawn(Below) | Not(everything, 0)) & !(some & kept!), Look(Inside, lut, Below));
    }

    /// <summary>+ OBJ, 3D, BG1, BG2, BG3 (layer or −1), 3D priority, priority table, backdrop, mode, first, second, eva, evb, table.</summary>
    public static readonly Kernel Compose = MakeCompose();
    private static Kernel MakeCompose()
    {
        var p = new Next();
        Node obj = p.P(), g3 = p.P(), b1 = p.P(), b2 = p.P(), b3 = p.P(), g3Priority = p.P(), priority = p.P(), backdrop = p.P();
        Node mode = p.P(), first = p.P(), second = p.P(), eva = p.P(), evb = p.P(), lut = p.P();
        Node k1 = int.MaxValue, k2 = int.MaxValue, bit1 = 0x20, bit2 = 0x20, c1 = backdrop, c2 = backdrop;
        void Offer(Node layer, Func<Node, Node> key, int bit)
        {
            var on = Inside & layer >= 0;
            var c = Pixel(on, layer + PixelY * 256 + PixelX);
            var drawn = on & Drawn(c);
            var k = key(c);
            var front = drawn & k < k1;
            var next = drawn & !front & k < k2;
            (k2, c2, bit2) = (If(front, k1, If(next, k, k2)), If(front, c1, If(next, c, c2)), If(front, bit1, If(next, bit, bit2)));
            (k1, c1, bit1) = (If(front, k, k1), If(front, c, c1), If(front, bit, bit1));
        }
        Offer(obj, c => (c >> 24 & 3) * 8, 0x10);
        Offer(g3, _ => g3Priority * 8 + 1, 1);
        Offer(b1, _ => Byte(Inside, priority, PixelY + 192) * 8 + 2, 2);
        Offer(b2, _ => Byte(Inside, priority, PixelY + 384) * 8 + 3, 4);
        Offer(b3, _ => Byte(Inside, priority, PixelY + 576) * 8 + 4, 8);
        var glass = Is(bit1, 1) & c1 >>> 24 < 31;
        var chosen = Not(first & bit1, 0);
        var r = If(glass, BlendPolygon(c1, c2, c1 >>> 24),
            If(Is(mode, 2) & chosen, Look(Inside & Is(mode, 2), lut, c1),
            If(Is(mode, 1) & chosen & Not(second & bit2, 0), Blend5(c1, c2, eva, evb), c1)));
        return new("compose", Inside, r | 0xFF000000u);
    }

    public static readonly Kernel[] All = [Fill, Blit, BlitAffine, Tiles, Triangle, Merge, Shade, Compose, Scale2X, Linear, LinearOver];
}
