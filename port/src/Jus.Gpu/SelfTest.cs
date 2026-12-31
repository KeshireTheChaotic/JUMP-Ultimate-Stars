using Jus.Game;
using Jus.Game.Engine;

namespace Jus.Gpu;

/// <summary>Draws one picture with every drawing program on the card and on the processor. A card or driver that does not give the same
/// picture is not used.</summary>
public static class SelfTest
{
    /// <summary>What is wrong, or nothing. <paramref name="read"/> runs the canvas and gives its first two layers.</summary>
    public static string? Run(GpuCanvas canvas, Func<uint[]> read)
    {
        DsSurface[] Layers(Func<IDrawTarget>? target)
        {
            var before = DsSurface.NewTarget;
            DsSurface.NewTarget = target;
            try { return [new(), new(), new(), new()]; }
            finally { DsSurface.NewTarget = before; }
        }
        DsSurface[] card = Layers(canvas.NewLayer), processor = Layers(null);
        Picture(card);
        Picture(processor);
        canvas.Finish((GpuLayer)card[0].Target!, (GpuLayer)card[1].Target!);
        var shown = read();
        for (int i = 0; i < shown.Length; i++)
        {
            uint expected = processor[i / GpuCanvas.LayerWords].Pixels[i % GpuCanvas.LayerWords] | 0xFF000000;
            if (shown[i] != expected) return $"pixel {i % 256}, {i / 256} is {shown[i]:X8} instead of {expected:X8}";
        }
        return null;
    }

    private static void Picture(DsSurface[] s)
    {
        uint x = 0x2545F491;
        int Next(int n) { x ^= x << 13; x ^= x >> 17; x ^= x << 5; return (int)(x % (uint)n); }
        var palette = new uint[256];
        for (int i = 0; i < palette.Length; i++) palette[i] = 0xFF000000 | (uint)Next(1 << 24);
        var data = new byte[64 * 64];
        for (int i = 0; i < data.Length; i++) data[i] = (byte)(Next(3) == 0 ? 0 : Next(256));
        var map = new ushort[32 * 32];
        for (int i = 0; i < map.Length; i++) map[i] = (ushort)Next(0x10000);
        Gfx.Tiles(s[0], new TileLayer(data, 4, palette, map, 32, 32) { RefX = -900, RefY = 700, Pa = 0x130, Pb = -40, Pc = 25, Pd = 0xE0, Wrap = true, Backdrop = 0xFF204060 });
        for (int i = 0; i < 12; i++)
        {
            var to = s[Next(3)];
            var texels = Next(2) == 0 ? new Texels(data, 4, true, Next(4) * 64, 8, true) : new Texels(data, 4, false, 0, 64, true);
            var paint = new Paint(palette, Next(16) * 16) { Colour = Next(2) == 0 ? 0x7FFF : Next(0x8000), Alpha = Next(2) == 0 ? 256 : Next(256) };
            Gfx.Fill(to, Next(200), Next(150), 40, 30, 0xFF000000 | (uint)Next(1 << 24));
            Gfx.Blit(to, texels, paint, Next(256) - 20, Next(192) - 20, 64, 64, Next(2) == 0, Next(2) == 0);
            Gfx.BlitAffine(to, texels, paint, 60, 40, 160, 150, Next(4000) - 2000, Next(4000) - 2000, Next(600) - 300, Next(600) - 300, Next(600) - 300, Next(600) - 300, 64, 64);
            Gfx.Triangle(to, Next(256), Next(192), (-700, -500, 0, 0), (Next(900), -300, 1024, 0), (100, Next(900), 0, 1024), new(data, 4, false, 0, 64, true), 64, 128, paint);
        }
        Gfx.Merge(s[1], s[2], MergeMode.Polygon, 17);
        Gfx.MergeRect(s[2], s[0], 20, 20, 100, 100, MergeMode.Blend, 5, 9);
        Gfx.Shade(s[2], Gfx.BlendLut(-5), except: Gfx.Windows(new(40, 90, 10, 180), new(200, 30, 60, 70)));
        Gfx.Tiles(s[3], new TileLayer(data, 8, palette, map, 8, 8) { Wrap = true, Palettes = 1 });
        var stack = new LayerStack { Obj = s[1], G3 = s[2], G3Priority = 1, Mode = 1, First = 0x1F, Second = 0x3F, Eva = 7, Evb = 10, Backdrop = 0xFF305070 };
        stack.Bg[2] = s[3];
        for (int i = 0; i < stack.Priority.Length; i++) stack.Priority[i] = (byte)(i % 4);
        Gfx.Compose(s[0], stack);
        short[] cols = [0, 70, 96, 205, 975, 16383], rows = [0, 39, 885, 9960, 12287];
        Gfx.Merge(s[1], s[0], 8, cols, 8, rows, MergeMode.Scale2X);
        Gfx.Merge(s[1], s[0], 8, cols, 16, rows, MergeMode.Linear);
        Gfx.Merge(s[1], s[2], 8, cols, 24, rows, MergeMode.LinearOver);
    }
}
