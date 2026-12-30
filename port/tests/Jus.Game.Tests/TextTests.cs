using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Tests;

public sealed class TextTests
{
    private static AlftFont Js8 => AlftFont.Load(RomAssetsForTests.Instance, "font/js8font.aft");

    [Fact]
    public void FontHeaderAndGlyphImage()
    {
        var f = Js8;
        Assert.Equal((2, 5, 8, 102), (f.Flags, f.CellWidth, f.CellHeight, f.Columns));
        Assert.Equal(114, f.Ranges.Count);
        Assert.Equal((0x20, 512, 48, 14), (f.Image.Format, f.Image.Width, f.Image.Height, f.Image.PaletteCount));
        Assert.Equal(f.Columns, f.Image.Width / f.CellWidth);         // +0xA = glyphs per image row
        Assert.Equal(0, f.HalfWidthCount);                             // flag 4 not set
        foreach (var name in new[] { "jskfont", "jskfont_q" })
        {
            var g = AlftFont.Load(RomAssetsForTests.Instance, $"font/{name}.aft");
            Assert.Equal(g.Columns, g.Image.Width / g.CellWidth);
        }
    }

    [Fact]
    public void GlyphLookupTakesTheFirstMatchingRange()
    {
        var f = Js8;
        Assert.Equal(0, f.GlyphIndex(0x8140));                         // range 0x8140–0x817E → 0
        Assert.Equal(5, f.GlyphIndex(0x8145));                         // already in the first range: the later 0x8145 filler ranges are never reached
        Assert.Equal(479 + ('A' - 0x20), f.GlyphIndex('A'));           // ASCII 0x20–0x7D → 479
        Assert.Equal(0, f.GlyphIndex(0x9FFF));                         // no range
        Assert.Equal((('A' - 0x20 + 479) % 102 * 5, ('A' - 0x20 + 479) / 102 * 8), f.GlyphOrigin(f.GlyphIndex('A')));
        bool Inked(int code) => Enumerable.Range(0, 40).Any(i => f.GlyphPixel(f.GlyphIndex(code), i % 5, i / 5) != 0);
        Assert.True(Inked('A'));
        Assert.False(Inked(0x8140));
    }

    [Fact]
    public void PrintCopiesGlyphsAndAdvances()
    {
        var f = Js8;
        var c = new TextCanvas(f, 61, 20, tiles: true) { PaletteIndex = 3 };
        Assert.Equal((64, 24), (c.Width, c.Height));                   // rounded up to 8
        c.Print("A B\nC");
        Assert.Equal((5, 8), (c.CursorX, c.CursorY));                  // 'C' on the second line
        int a = f.GlyphIndex('A');
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 5; x++)
            {
                int g = f.GlyphPixel(a, x, y);
                Assert.Equal(g == 0 ? 1 : g, c.PixelAt(x, y));         // colour 0 is written as 1
            }
        // 'A' (5) + space (half a cell: 2) → 'B' at x = 7
        Assert.Equal(f.GlyphPixel(f.GlyphIndex('B'), 0, 3) is var b && b == 0 ? 1 : b, c.PixelAt(7, 3));
        Assert.Equal(3, c.PaletteAt(0, 0));
        Assert.Equal(0, c.PixelAt(20, 0));
    }

    [Fact]
    public void AlignmentUsesTheFirstLineWidth()
    {
        var f = Js8;
        // single bytes measure half a cell, two-byte characters a full cell (FUN_021CB4E8)
        Assert.Equal(2 + 2, f.MeasureLine(ShiftJis.Encode("AB\nlonger line")));
        Assert.Equal(5, f.MeasureLine(ShiftJis.Encode("あ")));
        var right = new TextCanvas(f, 64, 8) { Alignment = 1 };
        right.Print("あい");
        Assert.Equal(64, right.CursorX);                              // starts at 64 − 10
        var centre = new TextCanvas(f, 64, 8) { Alignment = 2 };
        centre.Print("AB");
        Assert.Equal((64 - 4) / 2 + 10, centre.CursorX);               // drawn glyphs advance a full cell
    }

    [Fact]
    public void TextWidgetDrawsWithTheChosenPalette()
    {
        var f = Js8;
        var screen = new FakeScreen();
        var w = new TextWidget(new TextCanvas(f, 32, 8) { PaletteIndex = 0 });
        w.Canvas.Print("A");
        w.SetPixelPosition(10, 20);
        w.Draw(screen);
        int a = f.GlyphIndex('A');
        int x = Enumerable.Range(0, 5).First(i => Enumerable.Range(0, 8).Any(j => f.GlyphPixel(a, i, j) > 1));
        int y = Enumerable.Range(0, 8).First(j => f.GlyphPixel(a, x, j) > 1);
        Assert.Equal(f.Image.Palette[f.GlyphPixel(a, x, y)], screen.Pixels[(20 + y) * 256 + 10 + x]);
        Assert.Equal(0u, screen.Pixels[20 * 256 + 9]);
    }

    /// <summary>Only BG text goes onto whole tiles: a fresh layer takes the offset (10 &amp; 7, 20 &amp; 7) = (2, 4); column
    /// (2 + 10) / 8 = 1 → x 6, row (4 + 20) / 8 = 3 → y 20 (0x021C8510).</summary>
    [Fact]
    public void ABackgroundTextIsPlacedOnWholeTiles()
    {
        var f = Js8;
        var screen = new FakeScreen();
        var w = new TextWidget(new TextCanvas(f, 32, 8) { PaletteIndex = 0 }) { TextLayer = new() };
        w.Canvas.Print("A");
        w.SetPixelPosition(10, 20);
        w.Draw(screen);
        int a = f.GlyphIndex('A');
        int x = Enumerable.Range(0, 5).First(i => Enumerable.Range(0, 8).Any(j => f.GlyphPixel(a, i, j) > 1));
        int y = Enumerable.Range(0, 8).First(j => f.GlyphPixel(a, x, j) > 1);
        Assert.Equal(f.Image.Palette[f.GlyphPixel(a, x, y)], screen.Pixels[(20 + y) * 256 + 6 + x]);
        Assert.Equal(0u, screen.Pixels[20 * 256 + 5]);
    }

    /// <summary>vfunc 0xA4(0) 0x021C9758: the whole box of a BG text is filled, behind and beside the glyphs.</summary>
    [Fact]
    public void AnOpaqueTextFillsItsBox()
    {
        var c = new TextCanvas(Js8, 16, 8);
        c.Print("A");
        var screen = new FakeScreen();
        screen.Clear(0xFF123456);
        c.Draw(screen, 8, 8);
        uint[] clear = screen.Pixels.ToArray();
        Assert.Equal(0xFF123456u, clear[8 * 256 + 23]);
        c.Background = TileBackground.Black;
        c.Draw(screen, 8, 8);
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 16; x++)
            {
                uint before = clear[(8 + y) * 256 + 8 + x];
                Assert.Equal(before == 0xFF123456 ? TileBackground.Black : before, screen.Pixels[(8 + y) * 256 + 8 + x]);
            }
        Assert.Equal(0xFF123456u, screen.Pixels[8 * 256 + 24]);
    }

    /// <summary>FUN_02044EE4 never uploads a BG palette's colour 0 to palette entry 0, and every scene change sets the
    /// display's own colour to black (0x0206E1DC), so the holes of the back layer are black, not its palette's colour 0.</summary>
    [Fact]
    public void TheBackLayersHolesAreBlack()
    {
        var res = new ResourceManager(new FakePlatform().Assets);
        res.Mount("deckcheck/deckcheck.aar");
        var bg = new TileBackground(DsigImage.Load(res, "deckcheck/win.dig"), AltmMap.Load(res, "deckcheck/win_g.atm"));
        var a = new FakeScreen();
        var b = new FakeScreen();
        bg.Draw(a);
        bg.Backdrop = 0xFF010203;                                      // marks the holes
        bg.Draw(b);
        var holes = Enumerable.Range(0, 256 * 192).Where(i => b.Pixels[i] == 0xFF010203).ToList();
        Assert.NotEmpty(holes);
        Assert.All(holes, i => Assert.Equal(TileBackground.Black, a.Pixels[i]));
    }

    [Fact]
    public void TextNodesShareTheirLayersOffset()
    {
        var f = Js8;
        var layer = new TextLayerOffset();
        var first = new TextWidget(new TextCanvas(f, 32, 8)) { TextLayer = layer };
        var second = new TextWidget(new TextCanvas(f, 32, 8)) { TextLayer = layer };
        first.SetPixelPosition(3, 0); second.SetPixelPosition(16, 9);
        var screen = new FakeScreen();
        first.Draw(screen); second.Draw(screen);
        Assert.False(layer.Pending);
        Assert.Equal((3, 0), (layer.X, layer.Y));                      // FUN_0203D658 from the first text only
    }

    /// <summary>The text drawers 0x021C8510, 0x021C9D84 and 0x021C7A48 use the font's palette +0x173 + 1.</summary>
    [Fact]
    public void ATextPaletteIsTheFontsNextOne()
    {
        var font = AlftFont.Load(new FakePlatform().Assets, "font/jskfont.aft");
        var canvas = new TextCanvas(font, 0x10, 0x10) { PaletteIndex = 6 };
        canvas.Print("A");
        var screen = new FakeScreen();
        screen.Pixels.Fill(0xFF123456);
        canvas.Draw(screen, 0, 0);
        int inked = 0;
        for (int y = 0; y < 14; y++)
            for (int x = 0; x < 6; x++)
            {
                int c = canvas.PixelAt(x, y);
                if (c <= 1) continue;
                inked++;
                Assert.Equal(font.Image.Palette[7 * 16 + c], screen.Pixels[y * 256 + x]);
            }
        Assert.True(inked > 10);
    }
}
