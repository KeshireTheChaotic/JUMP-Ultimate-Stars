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

    public void Present()
    {
        if (_canvas is null) { _presenter.Present(((GdiScreen)Top).Presented, ((GdiScreen)Bottom).Presented); return; }
        _canvas.Finish((GpuLayer)Top, (GpuLayer)Bottom);
        ((IDrawingPresenter)_presenter).PresentFinished();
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
