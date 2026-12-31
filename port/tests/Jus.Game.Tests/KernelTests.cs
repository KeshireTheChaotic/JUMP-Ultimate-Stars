using System.Linq.Expressions;
using System.Runtime.InteropServices;
using Jus.Game.Engine;
using Jus.Gpu;

namespace Jus.Game.Tests;

/// <summary>The graphics card's drawing programs (Jus.Gpu) against the software versions (Engine/Gfx.cs): the programs run here on the
/// processor, on what the canvas recorded, and every picture must be the same bit for bit.</summary>
public sealed class KernelTests
{
    private delegate void Program(int[] p, int[] data, int[] layers, int w, int h);

    private static readonly Program[] Programs = [.. Kernels.All.Select(Compile)];

    private static Program Compile(Kernel k)
    {
        ParameterExpression p = Expression.Parameter(typeof(int[])), data = Expression.Parameter(typeof(int[])), layers = Expression.Parameter(typeof(int[]));
        ParameterExpression w = Expression.Parameter(typeof(int)), h = Expression.Parameter(typeof(int)), x = Expression.Variable(typeof(int)), y = Expression.Variable(typeof(int));
        var made = new Dictionary<Node, ParameterExpression>();
        var body = new List<Expression>();
        foreach (var n in Node.Order(k.When, k.Value, k.Place))
        {
            Expression A() => made[n.A!];
            Expression B() => made[n.B!];
            Expression e = n.Op switch
            {
                Op.Const => Expression.Constant(n.Value), Op.Param => Expression.ArrayIndex(p, Expression.Constant(n.Value)), Op.X => x, Op.Y => y,
                Op.Data => Expression.ArrayIndex(data, A()), Op.Pixel => Expression.ArrayIndex(layers, A()),
                Op.Add => Expression.Add(A(), B()), Op.Sub => Expression.Subtract(A(), B()), Op.Mul => Expression.Multiply(A(), B()),
                // the card's result for a remainder by 0 is not used either
                Op.Rem => Expression.Condition(Expression.Equal(B(), Expression.Constant(0)), Expression.Constant(0), Expression.Modulo(A(), B())),
                Op.And or Op.Both => Expression.And(A(), B()), Op.Or or Op.Either => Expression.Or(A(), B()), Op.Xor => Expression.ExclusiveOr(A(), B()),
                Op.Shl => Expression.LeftShift(A(), B()), Op.Sar => Expression.RightShift(A(), B()),
                Op.Shr => Expression.Convert(Expression.RightShift(Expression.Convert(A(), typeof(uint)), B()), typeof(int)),
                Op.Eq => Expression.Equal(A(), B()), Op.Ne => Expression.NotEqual(A(), B()), Op.Lt => Expression.LessThan(A(), B()),
                Op.Le => Expression.LessThanOrEqual(A(), B()), Op.Not => Expression.Not(A()),
                _ => Expression.Condition(A(), B(), made[n.C!]),
            };
            made[n] = Expression.Variable(e.Type);
            body.Add(Expression.Assign(made[n], e));
        }
        body.Add(Expression.IfThen(made[k.When], Expression.Assign(Expression.ArrayAccess(layers, made[k.Place]), made[k.Value])));
        LabelTarget rows = Expression.Label(), cols = Expression.Label();
        var line = Expression.Loop(Expression.IfThenElse(Expression.LessThan(x, w),
            Expression.Block(made.Values, [.. body, Expression.PreIncrementAssign(x)]), Expression.Break(cols)), cols);
        var all = Expression.Loop(Expression.IfThenElse(Expression.LessThan(y, h),
            Expression.Block(Expression.Assign(x, Expression.Constant(0)), line, Expression.PreIncrementAssign(y)), Expression.Break(rows)), rows);
        return Expression.Lambda<Program>(Expression.Block([x, y], Expression.Assign(y, Expression.Constant(0)), all), p, data, layers, w, h).Compile();
    }

    /// <summary>A graphics card that is the processor.</summary>
    private sealed class Card
    {
        public readonly GpuCanvas Canvas;
        private readonly int[] _data = new int[GpuCanvas.DataWords], _layers;

        public Card(int layers = 24) => (Canvas, _layers) = (new() { Flush = Run }, new int[GpuCanvas.LayerWords * layers]);

        public void Run()
        {
            Canvas.Upload(MemoryMarshal.Cast<int, uint>(_data.AsSpan()));
            var draws = Canvas.Draws;
            // a card runs draws at the same time until one waits: none may use what another of them writes
            var used = new List<(int Layer, int X0, int Y0, int X1, int Y1, bool Write)>();
            for (int i = 0; i < draws.Length; i++)
            {
                var d = draws[i];
                var p = Canvas.Parameters.Slice(i * Kernel.Parameters, Kernel.Parameters);
                if (d.Wait) used.Clear();
                var uses = new List<(int Layer, int X0, int Y0, int X1, int Y1, bool Write)> { (p[0], p[1], p[2], p[1] + p[3], p[2] + p[4], true) };
                var kernel = Kernels.All[d.Kernel];
                if (kernel == Kernels.Merge || kernel == Kernels.Scale2X || kernel == Kernels.Linear || kernel == Kernels.LinearOver) uses.Add((p[5], 0, 0, 256, 192, false));
                if (Kernels.All[d.Kernel] == Kernels.Compose) for (int k = 5; k < 10; k++) if (p[k] >= 0) uses.Add((p[k], 0, 0, 256, 192, false));
                foreach (var a in used)
                    foreach (var b in uses)
                        Assert.False((a.Write || b.Write) && a.Layer == b.Layer && a.X0 < b.X1 && a.X1 > b.X0 && a.Y0 < b.Y1 && a.Y1 > b.Y0, $"draw {i} does not wait");
                used.AddRange(uses);
                // the card runs whole groups of 8 x 8
                Programs[d.Kernel](Canvas.Parameters.Slice(i * Kernel.Parameters, Kernel.Parameters).ToArray(), _data, _layers, (d.Width + 7) / 8 * 8, (d.Height + 7) / 8 * 8);
            }
            Canvas.Clear();
        }

        public uint[] Read(GpuLayer layer)
        {
            Run();
            return MemoryMarshal.Cast<int, uint>(_layers.AsSpan()).Slice(layer.Index * GpuCanvas.LayerWords, GpuCanvas.LayerWords).ToArray();
        }
    }

    /// <summary>The same drawing on both.</summary>
    private static void Same(int seed, Action<Random, IScreen[]> draw, int layers = 4)
    {
        var card = new Card();
        IScreen[] soft = [.. Enumerable.Range(0, layers).Select(_ => new DsSurface())], hard = [.. Enumerable.Range(0, layers).Select(_ => card.Canvas.NewLayer())];
        draw(new(seed), soft);
        draw(new(seed), hard);
        for (int i = 0; i < layers; i++)
        {
            var pixels = card.Read((GpuLayer)hard[i]);
            int at = soft[i].Pixels.CommonPrefixLength(pixels);
            Assert.True(at == pixels.Length, at == pixels.Length ? "" :
                $"layer {i} differs at ({at % 256}, {at / 256}): software {soft[i].Pixels[at]:X8}, card {pixels[at]:X8}");
        }
    }

    private static uint[] Palette(Random r, int n) => [.. Enumerable.Range(0, n).Select(_ => 0xFF000000 | (uint)r.Next(1 << 24))];

    private static byte[] Bytes(Random r, int n, bool holes = true)
    {
        var b = new byte[n];
        r.NextBytes(b);
        for (int i = 0; holes && i < n; i++) if (r.Next(3) == 0) b[i] = 0;
        return b;
    }

    private static (Texels, Paint) Picture(Random r)
    {
        int bits = r.Next(4) switch { 0 => 2, 1 => 4, 2 => 8, _ => 32 };
        bool tiled = bits is 4 or 8 && r.Next(2) == 0;
        Array data = bits == 32 ? Palette(r, 64 * 64).Select(c => r.Next(4) == 0 ? c & 0xFFFFFF : c).ToArray() : Bytes(r, 64 * 64 * bits / 8 - r.Next(9));
        var texels = new Texels(data, bits, tiled, tiled ? r.Next(3) * 64 : 0, tiled ? 8 : 64, r.Next(2) == 0);
        var paint = new Paint(Palette(r, r.Next(1, 300)), r.Next(3) * 16)
        {
            Colour = r.Next(2) == 0 ? 0x7FFF : r.Next(0x8000), Alpha = r.Next(2) == 0 ? 256 : r.Next(1, 256), Skip = r.Next(4) == 0 ? r.Next(4) : 0,
            Background = r.Next(4) == 0 ? 0xFF123456 : 0, Solid = r.Next(5) == 0 ? 0xFF00FF80 : 0,
            TilePalettes = r.Next(4) == 0 ? [.. Enumerable.Range(0, 64).Select(_ => (byte)r.Next(16))] : null, TilePaletteStride = 8,
        };
        return (texels, paint);
    }

    private static void Noise(Random r, IScreen s, int holes = 3)
    {
        var px = Palette(r, 256 * 192);
        for (int i = 0; i < px.Length; i++) if (r.Next(holes) == 0) px[i] &= 0xFFFFFF;
        Gfx.Blit(s, new(px, 32, false, 0, 256, false), new([]), 0, 0, 256, 192);
    }

    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public void PicturesAreTheSame(int seed) => Same(seed, (r, s) =>
    {
        for (int i = 0; i < 60; i++)
        {
            var to = s[r.Next(s.Length)];
            Gfx.Fill(to, r.Next(-20, 256), r.Next(-20, 192), r.Next(1, 80), r.Next(1, 80), 0xFF000000 | (uint)r.Next(1 << 24));
            var (texels, paint) = Picture(r);
            Gfx.Blit(to, texels, paint, r.Next(-60, 256), r.Next(-60, 192), 64, 64, r.Next(2) == 0, r.Next(2) == 0);
            var cols = new short[r.Next(1, 200)];
            var rows = new short[r.Next(1, 200)];
            for (int k = 0; k < cols.Length; k++) cols[k] = (short)r.Next(-3, 64);
            for (int k = 0; k < rows.Length; k++) rows[k] = (short)r.Next(-3, 64);
            Gfx.Blit(to, texels, paint, r.Next(-20, 256), cols, r.Next(-20, 192), rows);
            int x = r.Next(-60, 250), y = r.Next(-60, 190);
            Gfx.BlitAffine(to, texels, paint, x, y, x + r.Next(1, 130), y + r.Next(1, 130), r.Next(-9000, 9000), r.Next(-9000, 9000),
                r.Next(-600, 600), r.Next(-600, 600), r.Next(-600, 600), r.Next(-600, 600), 64, 64);
        }
    });

    [Theory, InlineData(4), InlineData(5)]
    public void TrianglesAreTheSame(int seed) => Same(seed, (r, s) =>
    {
        for (int i = 0; i < 80; i++)
        {
            int bits = r.Next(3) switch { 0 => 2, 1 => 4, _ => 8 };
            var texels = new Texels(Bytes(r, 64 * 64 * bits / 8), bits, false, 0, 64, true);
            var paint = new Paint(Palette(r, r.Next(4, 280)), r.Next(3) * 16) { Colour = r.Next(2) == 0 ? 0x7FFF : r.Next(0x8000), Alpha = r.Next(2) == 0 ? 256 : r.Next(1, 256) };
            (int, int, int, int) Corner() => (r.Next(-1500, 1500), r.Next(-1500, 1500), r.Next(-20, 1040), r.Next(-20, 1040));
            Gfx.Triangle(s[r.Next(s.Length)], r.Next(256), r.Next(192), Corner(), Corner(), Corner(), texels, 64, 64, paint);
        }
    });

    [Theory, InlineData(6), InlineData(7)]
    public void MapsAreTheSame(int seed) => Same(seed, (r, s) =>
    {
        for (int i = 0; i < 30; i++)
        {
            int bits = r.Next(2) == 0 ? 4 : 8, w = r.Next(1, 65), h = r.Next(1, 65), x = r.Next(-9, 200), y = r.Next(-9, 150);
            var map = new ushort[w * h];
            for (int k = 0; k < map.Length; k++) map[k] = (ushort)r.Next(0x10000);
            bool turned = r.Next(2) == 0;
            Gfx.Tiles(s[r.Next(s.Length)], new TileLayer(Bytes(r, 64 * bits / 8 * r.Next(1, 1024)), bits, Palette(r, r.Next(1, 4097)), map, w, h)
            {
                RefX = r.Next(-100000, 100000), RefY = r.Next(-100000, 100000), Wrap = r.Next(2) == 0, Palettes = r.Next(1, 17),
                Pa = turned ? r.Next(-600, 600) : 0x100, Pb = turned ? r.Next(-600, 600) : 0, Pc = turned ? r.Next(-600, 600) : 0, Pd = turned ? r.Next(-600, 600) : 0x100,
                Backdrop = r.Next(3) == 0 ? 0xFF202020 : 0, Missing = r.Next(3) == 0 ? 0xFF000000 : 0,
                Left = x, Top = y, Right = r.Next(2) == 0 ? 256 : x + r.Next(1, 90), Bottom = r.Next(2) == 0 ? 192 : y + r.Next(1, 90),
            });
        }
    });

    [Theory, InlineData(8), InlineData(9), InlineData(10)]
    public void LayersComeTogetherTheSame(int seed) => Same(seed, (r, s) =>
    {
        foreach (var l in s) Noise(r, l);
        for (int i = 0; i < 60; i++)
        {
            int to = r.Next(s.Length), from = (to + r.Next(1, s.Length)) % s.Length;
            switch (r.Next(8))
            {
                case 0: Gfx.Merge(s[to], s[from], tag: r.Next(2) == 0 ? 0 : 0x80u | (uint)r.Next(4)); break;
                case 1: Gfx.Merge(s[to], s[from], MergeMode.Polygon, r.Next(1, 32)); break;
                case 2: Gfx.Merge(s[to], s[from], MergeMode.Blend, r.Next(17), r.Next(17)); break;
                case 3: Gfx.MergeRect(s[to], s[from], r.Next(-9, 200), r.Next(-9, 150), r.Next(100, 270), r.Next(100, 200), MergeMode.Copy, r.Next(-90, 90), r.Next(-90, 90)); break;
                case 4: Gfx.Shade(s[to], Gfx.BrightnessLut(r.Next(-16, 17)), r.Next(2) == 0); break;
                case 5:
                    DsWindow Window() => new((byte)r.Next(256), (byte)r.Next(256), (byte)r.Next(193), (byte)r.Next(193));
                    Gfx.Shade(s[to], Gfx.BlendLut(r.Next(-16, 17)), r.Next(2) == 0, Gfx.Windows(Window(), r.Next(2) == 0 ? null : Window()));
                    break;
                case 6:
                    short[] cols = [.. Enumerable.Range(0, r.Next(1, 256)).Select(_ => (short)r.Next(-9, 256))], rows = [.. Enumerable.Range(0, r.Next(1, 192)).Select(_ => (short)r.Next(-9, 192))];
                    Gfx.Merge(s[to], s[from], r.Next(-9, 200), cols, r.Next(-9, 150), rows);
                    break;
                default: Noise(r, s[to], 2); break;
            }
        }
    });

    [Theory, InlineData(MergeMode.Scale2X), InlineData(MergeMode.Linear), InlineData(MergeMode.LinearOver)]
    public void FractionalSamplesAgreeAtCornersAndAcrossLayers(MergeMode mode) => Same(13, (r, s) =>
    {
        Noise(r, s[0]);
        short[] cols = [0, 31, 32, 63, .. Enumerable.Range(0, 240).Select(_ => (short)r.Next(256 * 64)), 16383];
        short[] rows = [0, 31, 32, 63, .. Enumerable.Range(0, 175).Select(_ => (short)r.Next(192 * 64)), 12287];
        Gfx.Merge(s[1], s[0], 1, cols, 1, rows, mode);
        Gfx.Merge(s[2], s[1], 0, cols, 0, rows, mode);
    });

    [Theory, InlineData(11), InlineData(12)]
    public void TheWholeScreenComesTogetherTheSame(int seed)
    {
        var card = new Card(GpuCanvas.MaxLayers);
        for (int round = 0; round < 24; round++)
        {
            uint[]? expected = null;
            for (int pass = 0; pass < 2; pass++)
            {
                DsSurface.NewTarget = pass == 0 ? null : card.Canvas.NewLayer;
                try
                {
                    var r = new Random(seed * 100 + round);
                    static short[] Quarter(int from, int n = 64) => [.. Enumerable.Range(from, n).Select(i => (short)i)];
                    DsSurface Layer(int kind)
                    {
                        var plain = new DsSurface();
                        var tagged = new DsSurface();
                        Noise(r, plain, 2);
                        if (kind == 0) for (int i = 0; i < 4; i++) Gfx.Merge(tagged, plain, i * 64, Quarter(i * 64), 0, Quarter(0, 192), tag: 0x80u | (uint)r.Next(4));
                        else Gfx.Merge(tagged, plain, MergeMode.Polygon, r.Next(1, 32));
                        return kind < 2 ? tagged : plain;
                    }
                    var k = new LayerStack
                    {
                        Obj = r.Next(4) == 0 ? null : Layer(0), G3 = r.Next(4) == 0 ? null : Layer(1), G3Priority = r.Next(4), Backdrop = 0xFF102030,
                        Mode = r.Next(3), First = r.Next(64), Second = r.Next(64), Eva = r.Next(17), Evb = r.Next(17), Lut = Gfx.BrightnessLut(r.Next(-16, 17)),
                    };
                    for (int n = 1; n < 4; n++) if (r.Next(4) != 0) k.Bg[n] = Layer(2);
                    for (int i = 0; i < k.Priority.Length; i++) k.Priority[i] = (byte)r.Next(4);
                    var screen = new DsSurface();
                    Gfx.Compose(screen, k);
                    if (pass == 0) expected = screen.Pixels.ToArray();
                    else Assert.Equal(expected!, card.Read((GpuLayer)screen.Target!));
                }
                finally { DsSurface.NewTarget = null; }
            }
        }
    }

    [Fact]
    public void AFrameThatDoesNotFitRunsInParts()
    {
        // pictures of 192 KB each that change every time, and more kept textures than fit
        Same(13, (r, s) => { for (int i = 0; i < 60; i++) Noise(r, s[i % s.Length]); });
        var card = new Card();
        var layer = card.Canvas.NewLayer();
        uint[] palette = [0, 0xFF00FF00];
        for (int i = 0; i < 40; i++)
        {
            var big = new byte[2 << 20];
            big[0] = 1;
            Gfx.Blit(layer, new(big, 8, false, 0, 64, true), new(palette), i, 0, 1, 1);
        }
        var px = card.Read(layer);
        Assert.All(Enumerable.Range(0, 40), i => Assert.Equal(0xFF00FF00, px[i]));
        Assert.Equal(0u, px[40]);
    }

    [Fact]
    public void ProgramsAreWritten()
    {
        foreach (var k in Kernels.All)
        {
            Assert.Contains("numthreads(8, 8, 1)", Hlsl.Write(k));
            var words = Spirv.Write(k);
            Assert.Equal(0x07230203u, words[0]);
            // the instructions' lengths add up, and every number is made once and below the bound
            var made = new HashSet<uint>();
            int at = 5;
            for (; at < words.Length; at += (int)(words[at] >> 16))
            {
                Assert.NotEqual(0u, words[at] >> 16);
                uint op = words[at] & 0xFFFF;
                uint? result = op is 19 or 20 or 21 or 23 or 28 or 29 or 30 or 32 or 33 or 248 ? words[at + 1]
                    : op is 43 or 54 or 59 or 61 or 65 or 81 or 124 or >= 128 and < 200 ? words[at + 2] : null;
                if (result is { } n) { Assert.True(made.Add(n)); Assert.InRange(n, 1u, words[3] - 1); }
            }
            Assert.Equal(words.Length, at);
            Assert.Equal(words[3] - 1, (uint)made.Count);
        }
    }
}
