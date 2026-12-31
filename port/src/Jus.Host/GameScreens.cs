using Jus.Game;
using Jus.Game.Engine;
using Jus.Gpu;

namespace Jus.Host;

/// <summary>Where the game's two screens are drawn: on the graphics card when the presenter can (<see cref="IDrawingPresenter"/>), else in
/// memory.</summary>
internal sealed class GameScreens : IDisposable
{
    private readonly IPresenter _presenter;
    private readonly GpuCanvas? _canvas;
    private readonly GdiScreen _text;             // for debug texts on the card

    public IScreen Top { get; }
    public IScreen Bottom { get; }

    public GameScreens(IPresenter presenter, bool onCard, nint dc, Action<string> log)
    {
        _presenter = presenter;
        _text = new GdiScreen(dc);
        if (onCard && presenter is IDrawingPresenter card)
        {
            try
            {
                var canvas = card.StartDrawing(DrawText);
                if (SelfTest.Run(canvas, card.ReadFinished) is { } wrong) throw new InvalidOperationException($"test picture: {wrong}");
                _canvas = canvas;
                DsSurface.NewTarget = canvas.NewLayer;
                (Top, Bottom) = (canvas.NewLayer(), canvas.NewLayer());
                log("drawing: graphics card");
                return;
            }
            catch (Exception ex) { log($"drawing on the graphics card is not possible ({ex.Message})"); }
        }
        log("drawing: processor");
        (Top, Bottom) = (new GdiScreen(dc), new GdiScreen(dc));
    }

    private DsSurface[]? _large;
    private int[]? _layers;
    private uint[]? _pixels;
    private readonly DsSurface?[] _shaded = new DsSurface?[12];

    // Keep the same viewport during a hit flash or fade. Always shade a fresh
    // copy because WM_PAINT can present the same source more than once.
    private DsSurface WithBrightness(DsSurface source, int slot)
    {
        if (Top.Brightness == 0) return source;
        var result = _shaded[slot] ??= new DsSurface();
        Gfx.Merge(result, source, MergeMode.Copy);
        Gfx.Shade(result, Gfx.BrightnessLut(Top.Brightness), everything: true);
        return result;
    }

    public void Present(DsSurface[]? zoom = null, DsSurface[]? sides = null)
    {
        if (sides is not null && PresenterFactory.TopOnly && zoom is null)
        {
            var left = WithBrightness(sides[0], 0);
            var right = WithBrightness(sides[1], 1);
            if (_canvas is null) _presenter.Present(((GdiScreen)Top).Presented, left.Pixels, right.Pixels);
            else
            {
                if (_layers?.Length != 3) _layers = new int[3];
                if (Top.Brightness != 0) _canvas.Finish((GpuLayer)Top, (GpuLayer)Bottom);
                _layers[0] = Top.Brightness == 0 ? ((GpuLayer)Top).Index : 0;
                _layers[1] = ((GpuLayer)left.Target!).Index;
                _layers[2] = ((GpuLayer)right.Target!).Index;
                ((IDrawingPresenter)_presenter).PresentFinished(_layers);
            }
            return;
        }
        if (zoom is not null)
        {
            PresentZoom(zoom, PresenterFactory.TopOnly ? sides : null);
            return;
        }
        if (_canvas is null) { _presenter.Present(((GdiScreen)Top).Presented, ((GdiScreen)Bottom).Presented); return; }
        _canvas.Finish((GpuLayer)Top, (GpuLayer)Bottom);
        ((IDrawingPresenter)_presenter).PresentFinished();
    }

    // Keep the full 512x384 world all the way to the swapchain. No GPU readback.
    // The lower screen remains a 256x192 input surface, doubled exactly for display.
    private void PresentZoom(DsSurface[] zoom, DsSurface[]? sides)
    {
        _large ??= [new(), new(), new(), new()];
        if (!PresenterFactory.TopOnly)
        {
            for (int i = 0; i < 4; i++)
            {
                Gfx.DoubleQuadrant(_large[i], Bottom, i, MergeMode.Copy);
                if (Bottom.Brightness != 0) Gfx.Shade(_large[i], Gfx.BrightnessLut(Bottom.Brightness), everything: true);
            }
        }
        int count = sides is null ? PresenterFactory.ScreenCount * 4 : 12;
        DsSurface Tile(int i) => i < 4 ? WithBrightness(zoom[i], i) :
            sides is not null ? WithBrightness(sides[i - 4], i) : _large[i - 4];
        if (_canvas is not null)
        {
            if (_layers?.Length != count) _layers = new int[count];
            for (int i = 0; i < count; i++)
                _layers[i] = ((GpuLayer)Tile(i).Target!).Index;
            ((IDrawingPresenter)_presenter).PresentFinished(_layers);
            return;
        }
        const int length = 4 * GpuCanvas.LayerWords;
        _pixels ??= new uint[length * 3];
        for (int i = 0; i < count; i++)
        {
            var source = Tile(i).Pixels;
            const int w = IScreen.Width, h = IScreen.Height;
            for (int y = 0; y < h; y++)
                source.Slice(w * y, w).CopyTo(_pixels.AsSpan((i / 2 * h + y) * (2 * w) + (i & 1) * w));
        }
        _presenter.Present(_pixels.AsSpan(0, length), _pixels.AsSpan(length, length),
            sides is null ? default : _pixels.AsSpan(2 * length, length));
    }

    /// <summary>The frame is not shown (another picture covers it), but its layers may be needed later.</summary>
    public void Skip() => _canvas?.Flush();

    /// <summary>Both screens as presented, top above bottom (for snapshots).</summary>
    public (uint[] Top, uint[] Bottom) Read()
    {
        if (_canvas is null) return (((GdiScreen)Top).Presented.ToArray(), ((GdiScreen)Bottom).Presented.ToArray());
        _canvas.Finish((GpuLayer)Top, (GpuLayer)Bottom);
        uint[] both = ((IDrawingPresenter)_presenter).ReadFinished();
        return (both[..GpuCanvas.LayerWords], both[GpuCanvas.LayerWords..]);
    }

    private void DrawText(GpuLayer to, int x, int y, string text, uint colour)
    {
        const int height = 16;
        _text.Clear(0);
        _text.DrawText(0, 0, text, colour);
        var pixels = _text.Pixels[..(IScreen.Width * height)].ToArray();
        foreach (ref uint c in pixels.AsSpan())
            if ((c & 0xFFFFFF) != 0) c |= 0xFF000000;
        Gfx.Blit(to, new Texels(pixels, 32, false, 0, IScreen.Width, false), new Paint([]), x, y, IScreen.Width, height);
    }

    public void Dispose()
    {
        DsSurface.NewTarget = null;
        _text.Dispose();
        (Top as IDisposable)?.Dispose();
        (Bottom as IDisposable)?.Dispose();
    }
}
