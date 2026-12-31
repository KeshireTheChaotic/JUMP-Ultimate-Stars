using Jus.Game;

namespace Jus.Host;

internal enum ScreenArrangement { Auto, Stacked, SideBySide }
internal enum Upscaler { Integer, Fit }

internal readonly record struct Resolution(int Width, int Height)
{
    public override string ToString() => $"{Width}x{Height}";

    public static readonly Resolution[] Presets =
    [
        new(512, 768), new(768, 1152),                              // stacked
        new(640, 480), new(800, 600), new(1024, 768), new(1280, 960), new(1600, 1200),
        new(1280, 720), new(1366, 768), new(1600, 900), new(1920, 1080),
        new(2560, 1440), new(3840, 2160), new(4096, 2160),
        new(1280, 800), new(1920, 1200), new(2560, 1600),
        new(2560, 1080), new(3440, 1440), new(3840, 1600), new(5120, 2160),
        new(3840, 1080), new(5120, 1440), new(7680, 2160),
    ];

    public static bool TryParse(string? text, out Resolution result)
    {
        result = default;
        var parts = text?.Trim().ToLowerInvariant().Split('x', '×');
        if (parts is not [var width, var height] || !int.TryParse(width, out int w) || !int.TryParse(height, out int h)
            || w is < 256 or > 8192 || h is < 192 or > 8192) return false;
        result = new(w, h);
        return true;
    }

    public static T ParseMode<T>(string text) where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
            if (value.ToString().Equals(text.Replace("-", ""), StringComparison.OrdinalIgnoreCase)) return value;
        throw new ArgumentException($"Expected {string.Join(" or ", Enum.GetNames<T>())}.");
    }
}

/// <summary>One nearest-neighbour copy from the vertical source atlas to the client area.</summary>
internal readonly record struct DisplayRect(int X, int Y, int W, int H, int SourceX, int SourceY, int SourceW, int SourceH)
{
    public int Right => X + W;
    public int Bottom => Y + H;
    public bool MapTouch(int x, int y, out int tx, out int ty)
    {
        tx = ty = 0;
        if (x < X || x >= Right || y < Y || y >= Bottom) return false;
        tx = (x - X) * IScreen.Width / W;
        ty = (y - Y) * IScreen.Height / H;
        return true;
    }
}

/// <summary>Use one plan for the three renderers and the pointer. Integer scaling fits the
/// largest complete blocks of source pixels, including the 512x384 shared view.</summary>
internal readonly record struct DisplayLayout(DisplayRect Top, DisplayRect Deck, DisplayRect Left, DisplayRect Right)
{
    public int Count => Left.W != 0 ? 3 : Deck.W != 0 ? 2 : 1;
    public DisplayRect this[int i] => i switch
    {
        0 => Top, 1 => Deck.W != 0 ? Deck : Left, 2 => Right,
        _ => throw new ArgumentOutOfRangeException(nameof(i))
    };

    public static DisplayLayout Create(int width, int height, ScreenArrangement arrangement, Upscaler upscaler,
        bool topOnly, int detail = 1, bool panorama = false)
    {
        int cw = Math.Max(1, width), ch = Math.Max(1, height);
        bool across = !topOnly && (arrangement == ScreenArrangement.SideBySide ||
            arrangement == ScreenArrangement.Auto && cw * 3 > ch * 4);
        int cols = across ? 2 : 1, rows = across || topOnly ? 1 : 2;
        int sw = IScreen.Width * detail, sh = IScreen.Height * detail;
        int scale = Math.Min(cw / (cols * sw), ch / (rows * sh));
        int w = sw * scale, h = sh * scale;
        // A user can drag the window below native size. Preserve the complete picture.
        if (scale == 0 || upscaler == Upscaler.Fit)
        {
            w = Math.Max(1, Math.Min(cw / cols, ch * 4 / (3 * rows)));
            h = Math.Max(1, Math.Min(ch / rows, cw * 3 / (4 * cols)));
        }
        int x = (cw - cols * w) / 2, y = (ch - rows * h) / 2;
        var top = new DisplayRect(x, y, w, h, 0, 0, sw, sh);
        if (!topOnly)
            return new(top, top with { X = across ? x + w : x, Y = across ? y : y + h, SourceY = sh }, default, default);
        if (!panorama || cw * 3 <= ch * 4) return new(top, default, default, default);

        // Each extra view is one adjacent screen of the stage. Crop only the outer edges.
        int sourceWidth = Math.Min(sw, x * sw / w) / detail * detail;
        int side = sourceWidth * w / sw;
        if (side == 0) return new(top, default, default, default);
        return new(top, default,
            new(x - side, y, side, h, sw - sourceWidth, sh, sourceWidth, sh),
            new(x + w, y, side, h, 0, sh * 2, sourceWidth, sh));
    }
}
