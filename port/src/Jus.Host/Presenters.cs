using Jus.Game;
using Jus.Gpu;

namespace Jus.Host;

/// <summary>Puts the two 256x192 screens (brightness already applied) into the window,
/// scaled to fit with the aspect ratio kept. Implementations: GDI, Vulkan, Direct3D 12 (--renderer).</summary>
internal interface IPresenter : IDisposable
{
    string Name { get; }
    void Present(ReadOnlySpan<uint> top, ReadOnlySpan<uint> bottom, ReadOnlySpan<uint> right = default);
    /// <summary>Write the next presented frame, as it is in the swap chain, to a BMP (verification).</summary>
    void CaptureNext(string path) { }
}

/// <summary>A presenter that can also draw the game on the graphics card (Jus.Gpu).</summary>
internal interface IDrawingPresenter : IPresenter
{
    /// <summary>Prepares the drawing programs and buffers; throws when the card or its driver cannot.</summary>
    GpuCanvas StartDrawing(Action<GpuLayer, int, int, string, uint> text);
    /// <summary>Runs what the canvas collected and shows its first two layers.</summary>
    void PresentFinished(int[]? quadrants = null);
    /// <summary>Runs what the canvas collected; the first two layers' pixels, top above bottom.</summary>
    uint[] ReadFinished();
}

internal static class PresenterFactory
{
    /// <summary>The requested backend, falling back to GDI (and logging why) if it cannot start.</summary>
    public static IPresenter Create(string? name, nint hwnd, Action<string> log)
    {
        string want = (name ?? "vulkan").ToLowerInvariant();
        foreach (var candidate in want == "gdi" ? ["gdi"] : new[] { want, "gdi" })
        {
            try
            {
                IPresenter p = candidate switch
                {
                    "vulkan" => new VulkanPresenter(hwnd),
                    "d3d12" => new D3D12Presenter(hwnd),
                    "gdi" => new GdiPresenter(hwnd),
                    _ => throw new ArgumentException($"unknown renderer '{candidate}' (vulkan, d3d12, gdi)"),
                };
                log($"renderer: {p.Name}");
                return p;
            }
            catch (Exception ex) when (candidate != "gdi")
            {
                log($"renderer: {candidate} unavailable ({ex.Message}); falling back");
            }
        }
        throw new InvalidOperationException("no renderer");
    }

    // Only affects presentation. Both layers still render for snapshots and the Bluetooth display.
    public static bool TopOnly { get; set; }
    internal static int ScreenCount => TopOnly ? 1 : 2;

    public static ScreenArrangement Arrangement { get; set; }
    public static Upscaler Scaling { get; set; }
    public static DisplayLayout Layout(int width, int height, int detail = 1, bool panorama = false) =>
        DisplayLayout.Create(width, height, Arrangement, Scaling, TopOnly, detail, panorama);

    // A maximum of three 512×384 views in one texture. The first is always the
    // main screen. The remaining space contains the deck or the two stage extensions.
    public const int AtlasWidth = IScreen.Width * 2, AtlasHeight = IScreen.Height * 6;
    public const int AtlasPixels = AtlasWidth * AtlasHeight;
    public static void Stack(ReadOnlySpan<uint> top, ReadOnlySpan<uint> bottom, ReadOnlySpan<uint> right, Span<uint> dst)
    {
        top.CopyTo(dst);
        bottom.CopyTo(dst[top.Length..]);
        right.CopyTo(dst[(top.Length + bottom.Length)..]);
    }
}

/// <summary>The original GDI path: StretchBlt from DIB sections (nearest neighbour).</summary>
internal sealed unsafe class GdiPresenter : IPresenter
{
    private readonly nint _hwnd, _dc, _bitmap, _old;
    private readonly uint* _bits;

    public GdiPresenter(nint hwnd)
    {
        _hwnd = hwnd;
        nint wdc = Win32.GetDC(hwnd);
        var bmi = new Win32.BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(Win32.BITMAPINFOHEADER), biWidth = PresenterFactory.AtlasWidth, biHeight = -PresenterFactory.AtlasHeight,
            biPlanes = 1, biBitCount = 32,
        };
        _dc = Win32.CreateCompatibleDC(wdc);
        _bitmap = Win32.CreateDIBSection(wdc, bmi, Win32.DIB_RGB_COLORS, out var bits, 0, 0);
        Win32.ReleaseDC(hwnd, wdc);
        if (_dc == 0 || _bitmap == 0) throw new InvalidOperationException("CreateDIBSection failed");
        _bits = (uint*)bits;
        _old = Win32.SelectObject(_dc, _bitmap);
    }

    public string Name => "GDI";

    private string? _capture;
    public void CaptureNext(string path) => _capture = path;

    public void Present(ReadOnlySpan<uint> top, ReadOnlySpan<uint> bottom, ReadOnlySpan<uint> right = default)
    {
        int scale = top.Length == IScreen.Width * IScreen.Height ? 1 : 2;
        var source = new Span<uint>(_bits, PresenterFactory.AtlasPixels);
        if (scale == 2) PresenterFactory.Stack(top, bottom, right, source);
        else
        {
            for (int i = 0; i < (right.IsEmpty ? 2 : 3); i++)
            {
                var pixels = i == 0 ? top : i == 1 ? bottom : right;
                for (int row = 0; row < IScreen.Height; row++)
                    pixels.Slice(row * IScreen.Width, IScreen.Width)
                        .CopyTo(source[((i * IScreen.Height + row) * PresenterFactory.AtlasWidth)..]);
            }
        }
        Win32.GetClientRect(_hwnd, out var rc);
        if (rc.right <= 0 || rc.bottom <= 0) return;
        var layout = PresenterFactory.Layout(rc.right, rc.bottom, scale, !right.IsEmpty);
        nint dc = Win32.GetDC(_hwnd);
        try
        {
            Paint(dc);
            if (_capture is not { } path) return;
            _capture = null;
            var bmi = new Win32.BITMAPINFOHEADER
            {
                biSize = (uint)sizeof(Win32.BITMAPINFOHEADER), biWidth = rc.right, biHeight = -rc.bottom,
                biPlanes = 1, biBitCount = 32
            };
            nint copy = Win32.CreateCompatibleDC(dc);
            nint bitmap = Win32.CreateDIBSection(dc, bmi, Win32.DIB_RGB_COLORS, out var bits, 0, 0);
            nint old = Win32.SelectObject(copy, bitmap);
            try
            {
                if (copy == 0 || bitmap == 0) throw new InvalidOperationException("GDI capture allocation failed");
                Paint(copy);
                Win32.GdiFlush();
                Bmp.Write(path, new ReadOnlySpan<uint>((void*)bits, rc.right * rc.bottom), rc.right, rc.bottom);
            }
            finally { Win32.SelectObject(copy, old); Win32.DeleteObject(bitmap); Win32.DeleteDC(copy); }
        }
        finally { Win32.ReleaseDC(_hwnd, dc); }

        void Paint(nint target)
        {
            Win32.SetStretchBltMode(target, Win32.COLORONCOLOR);
            int l = layout.Top.X, t = layout.Top.Y, r = layout.Top.Right, b = layout.Top.Bottom;
            for (int i = 0; i < layout.Count; i++)
            {
                var d = layout[i];
                l = Math.Min(l, d.X); r = Math.Max(r, d.Right); b = Math.Max(b, d.Bottom);
                Win32.StretchBlt(target, d.X, d.Y, d.W, d.H, _dc, d.SourceX, d.SourceY, d.SourceW, d.SourceH, Win32.SRCCOPY);
            }
            // Clear only the exposed borders to avoid flashing during a resize.
            if (l > 0) Win32.PatBlt(target, 0, 0, l, rc.bottom, 0x42);
            if (t > 0) Win32.PatBlt(target, 0, 0, rc.right, t, 0x42);
            if (r < rc.right) Win32.PatBlt(target, r, 0, rc.right - r, rc.bottom, 0x42);
            if (b < rc.bottom) Win32.PatBlt(target, 0, b, rc.right, rc.bottom - b, 0x42);
        }
    }

    public void Dispose()
    {
        Win32.SelectObject(_dc, _old);
        Win32.DeleteObject(_bitmap);
        Win32.DeleteDC(_dc);
    }
}
