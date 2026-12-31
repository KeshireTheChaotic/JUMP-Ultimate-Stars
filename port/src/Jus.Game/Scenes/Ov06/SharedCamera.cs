namespace Jus.Game.Scenes.Ov06;

/// <summary>Port camera in world pixels. The original 0x02151E2C task still runs, including its quake RNG.
/// Frame all live fighters with room for their sprites and the HUD. Ease in, expand immediately on a launch.</summary>
public sealed class SharedCamera
{
    private double _x, _y, _scale;
    public int Left { get; private set; }
    public int Top { get; private set; }
    public int Width { get; private set; } = IScreen.Width;
    public int Height => Width * 3 / 4;

    // Minimise total distance to the four corners of the spawn rectangle. Solve the
    // assignment once, so two nearby spawns never claim the same corner or swap after a KO.
    public static int[] SpawnCorners((int X, int Y)[] points)
    {
        if (points.Length is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(points));
        int left = points.Min(p => p.X), right = points.Max(p => p.X);
        int top = points.Min(p => p.Y), bottom = points.Max(p => p.Y);
        var path = new int[points.Length];
        var result = new int[points.Length];
        long best = long.MaxValue;
        Visit(0, 0, 0);
        return result;

        void Visit(int i, int used, long cost)
        {
            if (cost >= best) return;
            if (i == points.Length) { best = cost; path.CopyTo(result, 0); return; }
            for (int corner = 0; corner < 4; corner++)
            {
                if ((used & 1 << corner) != 0) continue;
                long dx = points[i].X - ((corner & 1) == 0 ? left : right);
                long dy = points[i].Y - (corner < 2 ? top : bottom);
                path[i] = corner;
                Visit(i + 1, used | 1 << corner, cost + dx * dx + dy * dy);
            }
        }
    }

    public void Frame(ReadOnlySpan<(int X, int Y)> points, int shakeX = 0, int shakeY = 0, bool cornerHud = false)
    {
        if (points.IsEmpty) return;
        var (x0, y0) = points[0];
        int x1 = x0, y1 = y0;
        foreach (var (x, y) in points)
        {
            x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
            y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
        }
        double cx = (x0 + x1) * .5, cy = (y0 + y1) * .5 - (cornerHud ? 10 : 24);
        if (_scale == 0) (_x, _y) = (cx, cy);
        _x += (cx - _x) * .2;
        _y += (cy - _y) * .2;
        // Reserve space above the head and below the player marker when both HUD rows are visible.
        double rx = Math.Max(_x - x0, x1 - _x) + 28;
        double ry = cornerHud ? Math.Max(_y - y0 + 40, y1 - _y + 20) : Math.Max(_y - y0 + 24, y1 - 24 - _y) + 42;
        double fit = Math.Clamp(Math.Max(rx / 100, ry / (cornerHud ? 60 : 74)), 1, 4);
        _scale = Math.Max(fit, _scale + (fit - _scale) * .075);
        Width = 4 * (int)Math.Ceiling(_scale * 64 - 0.001);
        Left = (int)Math.Round(_x) - Width / 2 - shakeX;
        Top = (int)Math.Round(_y) - Height / 2 - shakeY;
    }

    // Pin to the stage artwork where possible. A launched fighter outside the map
    // still gets the priority over the scenery. Centre an undersized map just once.
    public void FitStage(int x, int y, int width, int height, ReadOnlySpan<(int X, int Y)> fighters)
    {
        int left = width >= Width ? Math.Clamp(Left, x, x + width - Width) : x + (width - Width) / 2;
        int top = height >= Height ? Math.Clamp(Top, y, y + height - Height) : y + (height - Height) / 2;
        foreach (var p in fighters)
        {
            left = Math.Clamp(left, p.X + 24 - Width, p.X - 24);
            top = Math.Clamp(top, p.Y + 20 - Height, p.Y - 60);
        }
        Left = left;
        Top = top;
    }

    public (int X, int Y) Project(int x, int y) =>
        ((x - Left) * IScreen.Width / Width, (y - Top) * IScreen.Height / Height);
}
