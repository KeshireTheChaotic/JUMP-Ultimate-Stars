namespace Jus.Game.Engine;

/// <summary>Shared-camera reconstruction. Coordinates are in 1/64 source pixels.
/// Match Kernels.MakeScale on the graphics card.</summary>
internal static class PixelFilter
{
    public static uint Sample(ReadOnlySpan<uint> pixels, int u, int v, MergeMode mode)
    {
        int x = u >> 6, y = v >> 6, i = y * IScreen.Width + x;
        int left = x == 0 ? 0 : -1, right = x == IScreen.Width - 1 ? 0 : 1;
        int up = y == 0 ? 0 : -IScreen.Width, down = y == IScreen.Height - 1 ? 0 : IScreen.Width;
        if (mode == MergeMode.Scale2X)
        {
            // Scale2x selects the neighbour at an unambiguous diagonal corner.
            // Straight outlines and isolated pixels keep the original colour.
            if ((u & 32) != 0) (left, right) = (right, left);
            if ((v & 32) != 0) (up, down) = (down, up);
            uint h = pixels[i + left];
            return h == pixels[i + up] && h != pixels[i + right] && h != pixels[i + down] ? h : pixels[i];
        }
        uint a = pixels[i], b = pixels[i + right], c = pixels[i + down], d = pixels[i + down + right];
        uint fx = (uint)u & 63, fy = (uint)v & 63;
        uint Channel(int s) =>
            ((((a >> s & 255) * (64 - fx) + (b >> s & 255) * fx) * (64 - fy)
            + ((c >> s & 255) * (64 - fx) + (d >> s & 255) * fx) * fy + 2048) >> 12);
        if (mode == MergeMode.LinearOver && Channel(24) < 128) return 0;
        return 0xFF000000 | Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }
}
