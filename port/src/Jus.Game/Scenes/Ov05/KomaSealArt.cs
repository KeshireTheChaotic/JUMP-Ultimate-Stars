using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov05;

/// <summary>Port-owned SP01 sprites. See tools/build-koma-seals.mjs for the pixel sheet
/// and the three sets of eight motions (panel, disabled, placed).</summary>
internal static class KomaSealArt
{
    public const int First = 0x6F0100;
    public const int Badge = First + 2 * KomaSeals.Count;
    public static readonly DstxBank Bank = new(Read("KomaSeals.dtx"));
    public static readonly AlmtMotionSet Motions = new(Read("KomaSeals.amt"));

    private static byte[] Read(string name)
    {
        using var stream = typeof(KomaSealArt).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"Missing seal sprite resource {name}");
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    // Continue the white panel and its two-pixel border at the right edge of motion 0x820000.
    private static readonly uint[] Cap = EndCap();
    private static uint[] EndCap()
    {
        var pixels = new uint[130 * 76];
        for (int row = 0; row < 76; row++)
        {
            int d = Math.Min(row, 75 - row);
            int cut = d switch { 0 => 17, 1 => 13, 2 => 10, 3 => 8, 4 => 6, 5 => 5, 6 => 4, 7 => 3, < 11 => 2, < 14 => 1, _ => 0 };
            var line = pixels.AsSpan(row * 130, 130 - cut);
            line.Fill(0xFF5A5A5A);
            if (d >= 2) line[..^(d < 5 ? 5 : 2)].Fill(0xFFFFFFFF);
        }
        return pixels;
    }

    public static void ExtendPanel(IScreen screen, int x, int y) =>
        Gfx.Blit(screen, new Texels(Cap, 32, false, 0, 130, true), new Paint([]), x, y - 38, 130, 76);
}
