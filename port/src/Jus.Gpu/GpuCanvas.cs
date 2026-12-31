using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Jus.Game;
using Jus.Game.Engine;

namespace Jus.Gpu;

/// <summary>One run of a drawing program over a rectangle; its parameters are at 32 · its number.</summary>
/// <param name="Wait">It uses what an earlier one may still be writing, or overwrites what one may still be reading.</param>
public readonly record struct Draw(int Kernel, int Width, int Height, bool Wait);

/// <summary>
/// Collects the game's drawing operations for the graphics card: the list of <see cref="Draws"/>, their <see cref="Parameters"/> and the
/// words they read (textures, palettes, maps, tables). Textures that never change stay on the card; the rest is sent anew every frame.
/// The host's presenter runs what is collected and calls <see cref="Clear"/>.
/// </summary>
public sealed class GpuCanvas
{
    /// <summary>A layer is 256 × 192 pixels of the layer buffer. The first two are the finished screens.</summary>
    public const int LayerWords = IScreen.Width * IScreen.Height, MaxLayers = 256;
    /// <summary>The data buffer: what changes every frame, then what is kept.</summary>
    public const int FrameWords = 1 << 20, DataWords = 16 << 20;
    public const int MaxDraws = 8192;
    /// <summary>More than any one operation needs besides a kept texture.</summary>
    private const int Room = 4 * LayerWords;

    private readonly uint[] _frame = new uint[FrameWords];
    private readonly Dictionary<Array, (int At, int Words)> _sent = new(ReferenceEqualityComparer.Instance);
    private readonly ConditionalWeakTable<Array, object> _kept = [];
    private readonly List<(int At, Array Data)> _new = [];
    private readonly ConcurrentQueue<int> _free = new();
    // since the last wait
    private readonly List<(int Layer, int X0, int Y0, int X1, int Y1)> _writing = [];
    private readonly HashSet<int> _reading = [];
    private Draw[] _draws = new Draw[1024];
    private int[] _parameters = new int[1024 * Kernel.Parameters];
    private readonly GpuLayer[] _finished;
    private int _count, _used, _keptEnd = FrameWords, _newFrom = FrameWords, _layers = 2;

    /// <summary>Runs everything collected so far and waits for it, then calls <see cref="Clear"/>; for the rare frame that does not fit.</summary>
    public required Action Flush { get; init; }

    /// <summary>Draws a debug text; without it texts are left out.</summary>
    public Action<GpuLayer, int, int, string, uint>? Text { get; init; }

    public GpuCanvas() => _finished = [new(this, 0), new(this, 1)];

    public ReadOnlySpan<Draw> Draws => _draws.AsSpan(0, _count);
    public ReadOnlySpan<int> Parameters => _parameters.AsSpan(0, _count * Kernel.Parameters);

    public GpuLayer NewLayer()
    {
        if (!_free.TryDequeue(out int i) && (i = _layers) < MaxLayers) _layers++;
        if (i >= MaxLayers)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            if (!_free.TryDequeue(out i)) throw new InvalidOperationException("no more layers on the graphics card");
        }
        var layer = new GpuLayer(this, i);
        layer.Fill(0, 0, IScreen.Width, IScreen.Height, 0);
        return layer;
    }

    internal void Free(int layer) => _free.Enqueue(layer);

    /// <summary>Copies the words the draws need into <paramref name="data"/>, a mirror of the data buffer, and gives the two ranges written.</summary>
    public ((int At, int Words) Frame, (int At, int Words) Kept) Upload(Span<uint> data)
    {
        _frame.AsSpan(0, _used).CopyTo(data);
        foreach (var (at, array) in _new) Bytes(array).CopyTo(MemoryMarshal.AsBytes(data[at..]));
        return ((0, _used), (_newFrom, _keptEnd - _newFrom));
    }

    /// <summary>Everything collected has been handed over.</summary>
    public void Clear()
    {
        _count = _used = 0;
        _sent.Clear();
        _new.Clear();
        _writing.Clear();
        _reading.Clear();
        _newFrom = _keptEnd;
    }

    /// <summary>The finished pictures: both screens with their brightness, in the first two layers.</summary>
    public void Finish(GpuLayer top, GpuLayer bottom)
    {
        for (int i = 0; i < 2; i++)
        {
            var from = i == 0 ? top : bottom;
            Gfx.Merge(_finished[i], from, MergeMode.Copy);
            Gfx.Shade(_finished[i], Gfx.BrightnessLut(from.Brightness), everything: true);
        }
    }

    // --- words ---

    private static ReadOnlySpan<byte> Bytes(Array a) => a switch
    {
        byte[] b => b,
        ushort[] s => MemoryMarshal.AsBytes<ushort>(s),
        uint[] w => MemoryMarshal.AsBytes<uint>(w),
        _ => throw new NotSupportedException(a.GetType().Name),
    };

    private void MakeRoom()
    {
        if (_used + Room > FrameWords || _count >= MaxDraws) Flush();
    }

    /// <summary>Where a texture that never changes is on the card.</summary>
    private int Keep(Array a)
    {
        if (_kept.TryGetValue(a, out var known)) return (int)known;
        int words = (Bytes(a).Length + 3) / 4;
        if (_keptEnd + words > DataWords)
        {
            if (FrameWords + words > DataWords) throw new NotSupportedException("texture too large for the graphics card's buffer");
            Flush();
            _kept.Clear();
            _keptEnd = _newFrom = FrameWords;
        }
        int at = _keptEnd;
        _keptEnd += words;
        _new.Add((at, a));
        _kept.Add(a, at);
        return at;
    }

    /// <summary>Sends an array with this frame, once as long as its contents stay the same.</summary>
    private int Send(Array a)
    {
        var bytes = Bytes(a);
        if (_sent.TryGetValue(a, out var s) && bytes.SequenceEqual(MemoryMarshal.AsBytes(_frame.AsSpan(s.At, s.Words))[..bytes.Length])) return s.At;
        int at = Send(bytes);
        _sent[a] = (at, _used - at);
        return at;
    }

    private int Send(ReadOnlySpan<byte> bytes)
    {
        int at = _used, words = (bytes.Length + 3) / 4;
        if (at + words > FrameWords) throw new NotSupportedException("picture too large for the graphics card's buffer");
        if (words > 0) _frame[at + words - 1] = 0;
        bytes.CopyTo(MemoryMarshal.AsBytes(_frame.AsSpan(at)));
        _used += words;
        return at;
    }

    private int Send(ReadOnlySpan<short> table) => Send(MemoryMarshal.AsBytes(table));

    // --- operations ---

    private ref struct Writer(Span<int> to)
    {
        private readonly Span<int> _to = to;
        private int _at = 5;
        public void Add(int v) => _to[_at++] = v;
        public void Add(uint v) => Add(unchecked((int)v));
        public void Add(bool v) => Add(v ? 1 : 0);
        public void Add((int At, int X, int Y) v) { Add(v.At); Add(v.X); Add(v.Y); }
    }

    /// <summary>Starts a draw that writes a rectangle of <paramref name="layer"/> and reads the layers <paramref name="from"/>.</summary>
    private Writer Begin(Kernel kernel, int layer, int x, int y, int w, int h, params ReadOnlySpan<GpuLayer?> from)
    {
        if (_count == _draws.Length)
        {
            Array.Resize(ref _draws, _count * 2);
            Array.Resize(ref _parameters, _count * 2 * Kernel.Parameters);
        }
        bool wait = _reading.Contains(layer) || Writes(layer, x, y, x + w, y + h);
        foreach (var l in from) wait |= l is not null && Writes(l.Index, 0, 0, IScreen.Width, IScreen.Height);
        if (wait)
        {
            _writing.Clear();
            _reading.Clear();
        }
        _writing.Add((layer, x, y, x + w, y + h));
        foreach (var l in from) if (l is not null) _reading.Add(l.Index);
        _draws[_count] = new(Array.IndexOf(Kernels.All, kernel), w, h, wait);
        var to = _parameters.AsSpan(_count++ * Kernel.Parameters, Kernel.Parameters);
        to.Clear();
        (to[0], to[1], to[2], to[3], to[4]) = (layer * LayerWords, x, y, w, h);
        return new(to);
    }

    /// <summary>A draw since the last wait may still be writing there.</summary>
    private bool Writes(int layer, int x0, int y0, int x1, int y1)
    {
        if (_writing.Count >= 64) return true;
        foreach (var r in _writing)
            if (r.Layer == layer && r.X0 < x1 && r.X1 > x0 && r.Y0 < y1 && r.Y1 > y0) return true;
        return false;
    }

    private readonly record struct Ink(int Words, int Palette, int Sets);

    private Ink SendTexels(in Texels t, in Paint p)
    {
        MakeRoom();
        int words = t.Fixed ? Keep(t.Data) : Send(t.Data);
        return new(words, Send(p.Palette), p.TilePalettes is { } sets ? Send(sets) : -1);
    }

    private static void AddTexels(ref Writer w, in Ink ink, in Texels t, in Paint p)
    {
        w.Add(ink.Words); w.Add(t.Bits); w.Add(t.Tiled); w.Add(t.Base); w.Add(t.Stride); w.Add(t.Count);
        w.Add(ink.Palette); w.Add(p.Base); w.Add(p.Palette.Length); w.Add(p.Colour); w.Add(p.Alpha);
        w.Add(p.Skip); w.Add(p.Background); w.Add(p.Solid); w.Add(ink.Sets); w.Add(p.TilePaletteStride);
    }

    internal void Fill(int layer, int x, int y, int w, int h, uint colour)
    {
        MakeRoom();
        Begin(Kernels.Fill, layer, x, y, w, h).Add(colour);
    }

    internal void Blit(int layer, in Texels texels, in Paint paint, int x0, ReadOnlySpan<short> columns, int y0, ReadOnlySpan<short> rows)
    {
        var ink = SendTexels(texels, paint);
        int cols = Send(columns), lines = Send(rows);
        var w = Begin(Kernels.Blit, layer, x0, y0, columns.Length, rows.Length);
        w.Add(cols); w.Add(lines);
        AddTexels(ref w, ink, texels, paint);
    }

    internal void BlitAffine(int layer, in Texels texels, in Paint paint, int left, int top, int right, int bottom,
        int refX, int refY, int pa, int pb, int pc, int pd, int width, int height)
    {
        var ink = SendTexels(texels, paint);
        var w = Begin(Kernels.BlitAffine, layer, left, top, right - left, bottom - top);
        w.Add(refX); w.Add(refY); w.Add(pa); w.Add(pb); w.Add(pc); w.Add(pd); w.Add(width); w.Add(height);
        AddTexels(ref w, ink, texels, paint);
    }

    internal void Tiles(int layer, in TileLayer l)
    {
        MakeRoom();
        int tiles = Keep(l.Tiles), map = Send(l.Entries), palette = Send(l.Palette);
        var w = Begin(Kernels.Tiles, layer, l.Left, l.Top, l.Right - l.Left, l.Bottom - l.Top);
        w.Add(l.RefX); w.Add(l.RefY); w.Add(l.Pa); w.Add(l.Pb); w.Add(l.Pc); w.Add(l.Pd);
        w.Add(map); w.Add(l.MapW); w.Add(l.MapH); w.Add(l.Wrap);
        w.Add(tiles); w.Add(l.Bits); w.Add(l.Tiles.Length * 8 / l.Bits);
        w.Add(palette); w.Add(l.Palette.Length); w.Add(Math.Max(1, l.Palettes)); w.Add(l.Backdrop); w.Add(l.Missing);
    }

    internal void Triangle(int layer, in Texels t, in Paint p, in TriangleSteps s)
    {
        if (t.Tiled || t.Bits == 32 || t.Base != 0 || t.Stride != s.TexW || p.Skip != 0 || p.Background != 0 || p.Solid != 0 || p.TilePalettes is not null)
            throw new NotSupportedException("a triangle shows a plain texture");
        var ink = SendTexels(t, p);
        var w = Begin(Kernels.Triangle, layer, s.Left, s.Top, s.Right - s.Left, s.Bottom - s.Top);
        w.Add(s.Ea); w.Add(s.Eb); w.Add(s.Ec); w.Add(s.S); w.Add(s.T); w.Add(s.TexW); w.Add(s.TexH);
        w.Add(ink.Words); w.Add(t.Bits); w.Add(t.Count); w.Add(ink.Palette); w.Add(p.Base); w.Add(p.Palette.Length); w.Add(p.Colour); w.Add(p.Alpha);
    }

    internal void Merge(int layer, GpuLayer source, MergeMode mode, int a, int b, uint tag, int x0, ReadOnlySpan<short> columns, int y0, ReadOnlySpan<short> rows)
    {
        MakeRoom();
        int cols = Send(columns), lines = Send(rows);
        var kernel = mode switch
        {
            MergeMode.Scale2X => Kernels.Scale2X, MergeMode.Linear => Kernels.Linear,
            MergeMode.LinearOver => Kernels.LinearOver, _ => Kernels.Merge
        };
        var w = Begin(kernel, layer, x0, y0, columns.Length, rows.Length, source);
        w.Add(source.Index * LayerWords); w.Add(cols); w.Add(lines); w.Add((int)mode); w.Add(a); w.Add(b); w.Add(tag);
    }

    internal void Shade(int layer, byte[] lut, bool everything, ReadOnlySpan<uint> except)
    {
        MakeRoom();
        int table = Send(lut), spans = except.Length == 0 ? -1 : Send(MemoryMarshal.AsBytes(except));
        var w = Begin(Kernels.Shade, layer, 0, 0, IScreen.Width, IScreen.Height);
        w.Add(table); w.Add(everything); w.Add(spans);
    }

    internal void Compose(int layer, LayerStack k)
    {
        MakeRoom();
        int priority = Send(k.Priority.AsSpan()), lut = k.Lut is { } l ? Send(l) : 0;
        GpuLayer?[] from = [Of(k.Obj), Of(k.G3), Of(k.Bg[1]), Of(k.Bg[2]), Of(k.Bg[3])];
        static GpuLayer? Of(DsSurface? s) => s?.Target as GpuLayer;
        var w = Begin(Kernels.Compose, layer, 0, 0, IScreen.Width, IScreen.Height, from);
        foreach (var s in from) w.Add(s is null ? -1 : s.Index * LayerWords);
        w.Add(k.G3Priority); w.Add(priority); w.Add(k.Backdrop); w.Add(k.Mode); w.Add(k.First); w.Add(k.Second); w.Add(k.Eva); w.Add(k.Evb); w.Add(lut);
    }
}

/// <summary>A picture on the graphics card: a layer of the game (<see cref="DsSurface.Target"/>) or one of its screens.</summary>
public sealed class GpuLayer : IDrawTarget, IScreen
{
    private readonly GpuCanvas canvas;
    private readonly int index;

    internal GpuLayer(GpuCanvas canvas, int index) => (this.canvas, this.index) = (canvas, index);

    public int Index => index;
    public Span<uint> Pixels => throw new NotSupportedException("the picture is on the graphics card");
    public int Brightness { get; set; }
    public void Clear(uint bgra) => Fill(0, 0, IScreen.Width, IScreen.Height, bgra);
    public void DrawText(int x, int y, string text, uint bgra = 0xFFFFFFFF) => canvas.Text?.Invoke(this, x, y, text, bgra);

    ~GpuLayer() { if (index > 1) canvas.Free(index); }

    public void Fill(int x, int y, int w, int h, uint colour) => canvas.Fill(index, x, y, w, h, colour);
    public void Blit(in Texels texels, in Paint paint, int x0, ReadOnlySpan<short> columns, int y0, ReadOnlySpan<short> rows) =>
        canvas.Blit(index, texels, paint, x0, columns, y0, rows);
    public void BlitAffine(in Texels texels, in Paint paint, int left, int top, int right, int bottom, int refX, int refY, int pa, int pb, int pc, int pd, int w, int h) =>
        canvas.BlitAffine(index, texels, paint, left, top, right, bottom, refX, refY, pa, pb, pc, pd, w, h);
    public void Tiles(in TileLayer layer) => canvas.Tiles(index, layer);
    public void Triangle(in Texels texels, in Paint paint, in TriangleSteps steps) => canvas.Triangle(index, texels, paint, steps);
    public void Merge(IDrawTarget source, MergeMode mode, int a, int b, uint tag, int x0, ReadOnlySpan<short> columns, int y0, ReadOnlySpan<short> rows) =>
        canvas.Merge(index, (GpuLayer)source, mode, a, b, tag, x0, columns, y0, rows);
    public void Shade(byte[] lut, bool everything, ReadOnlySpan<uint> except) => canvas.Shade(index, lut, everything, except);
    public void Compose(LayerStack stack) => canvas.Compose(index, stack);
}
