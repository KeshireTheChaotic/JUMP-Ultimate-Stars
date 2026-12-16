using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>ComicDeckDisp (ComicDeck_DispCreate main 0x02078CD4, panel build FUN_020790F0) and CommonHSV
/// (0x0206D054 / 0x0206D4A0).</summary>
public sealed class ComicDeckDispTests
{
    private static IAssetSource Assets => RomAssetsForTests.Instance;
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.Parse(Assets.Read(JusTables.FileName)));
    private static string? Code(int i) => (uint)i < (uint)Tables.Value.SeriesCodes.Length ? Tables.Value.SeriesCodes[i] : null;

    private static BattleDeck Deck(string path = "deck/jadv/001.bin") => BattleDeck.Load(Assets, BattleTests.CpuDeckStatic(path));

    private static BattleDeck MixedDeck()
    {
        var a = new AlarArchive(Dscp.Unpack(Assets.Read("deck/Deck.aar")));
        foreach (var e in a.Entries.Where(e => e.Name.EndsWith(".bin")))
        {
            var d = BattleDeck.Load(Assets, a.Read(e));
            if (d.BattleKoma.Count() >= 2 && d.Nodes.Any(n => n.Kind == 1) && d.Nodes.Any(n => n.Kind == 2)) return d;
        }
        throw new InvalidOperationException("no mixed deck");
    }

    [Fact]
    public void ArtNameUsesSeriesCodeAndTwoDigits()
    {
        var r = new KomaRecord(0, 0, 0, 1, 7, 0, 0, 0, 0, 0, 0);
        Assert.Equal("koma/es_07.dtx", ComicDeckDisp.ArtPath(r, Code));
        Assert.Equal("koma/es_23.dtx", ComicDeckDisp.ArtPath(r with { Number = 23 }, Code));
    }

    [Fact]
    public void EveryCoveredCellShowsTheNthPartAndEmptyCellsTheBlank()
    {
        var deck = MixedDeck();
        var disp = new ComicDeckDisp(Assets, deck, Code);
        Assert.Equal(deck.Nodes.Count, disp.Arts.Count);
        for (int row = 0; row < 4; row++)
            for (int col = 0; col < 5; col++)
            {
                var c = disp.At(col, row)!.Value;
                Assert.Equal(col * 48 + 8, c.X);
                Assert.Equal(row * 48, c.Y);
                var k = deck.At(col, row);
                if (k is null) { Assert.Null(c.Koma); continue; }
                Assert.Same(k, c.Koma!.Koma);
                // n = the number of this koma's cells before this one in row-major order from its origin
                int n = 0;
                for (int p = k.Node.Y * 5 + k.Node.X; p < row * 5 + col; p++)
                    if (deck.At(p % 5, p / 5) == k) n++;
                Assert.Equal(n, c.BoundsIndex);
                Assert.True(n < c.Koma.Bank.Blocks.Count);
                Assert.Equal((6, 6), (c.Koma.Bank.Blocks[n].Width, c.Koma.Bank.Blocks[n].Height));
            }
        // CommonHSV only for kind != 2
        Assert.All(disp.Arts, a => Assert.Equal(a.Koma.Kind != 2, a.Hsv is not null));
    }

    [Fact]
    public void PaletteFixUpSwapsKeyAndLines()
    {
        var deck = Deck();
        var disp = new ComicDeckDisp(Assets, deck, Code);
        var a = disp.Arts[0];
        var res = new ResourceManager(Assets);
        res.Mount("koma/koma.aar");
        var original = new DstxBank(res.Read(a.Path)).Texture;
        Assert.NotEqual(0, original.Palette555[0] & 0x7FFF);              // green key in the file
        Assert.Equal(0, a.Bank.Texture.Palette555[0]);
        Assert.Equal(0x8000, a.Bank.Texture.Palette555[1]);
        for (int i = 0x20; i < original.Tiles.Length; i++)
            for (int sh = 0; sh <= 4; sh += 4)
            {
                int o = original.Tiles[i] >> sh & 0xF, n = a.Bank.Texture.Tiles[i] >> sh & 0xF;
                Assert.Equal(o == 0 ? 1 : o == 1 ? 0 : o, n);
            }
        Assert.Equal(original.Tiles[0], a.Bank.Texture.Tiles[0]);         // tile 0 (bytes < 0x20) untouched
    }

    [Fact]
    public void ShownPaletteAppliesTintThenColourOne()
    {
        var deck = Deck();
        var disp = new ComicDeckDisp(Assets, deck, Code, _ => (0x32, 0), _ => 0x801F);
        var a = disp.Arts.First(x => x.Hsv is not null);
        var pal = disp.ShownPalette(a);
        Assert.Equal(0x801F, pal[1]);
        // S' = 0: grey of half the brightness
        for (int i = 2; i < 16; i++)
        {
            int c = a.Bank.Texture.Palette555[i];
            int v = Math.Max(c & 31, Math.Max(c >> 5 & 31, c >> 10 & 31)) * 50 / 100;
            if (a.Hsv!.PaletteCount > 0 && (a.Bank.Texture.Palette555[4] != 0 || i <= 3))
                Assert.Equal(v | v << 5 | v << 10, pal[i]);
        }
        var plain = new ComicDeckDisp(Assets, deck, Code, _ => (100, 100), _ => 0xFFFF);
        var p2 = plain.ShownPalette(plain.Arts.First(x => x.Hsv is not null));
        Assert.Equal(a.Bank.Texture.Palette555.Skip(2), p2.Skip(2));
    }

    [Fact]
    public void HsvRoundTripsPrimaryColours()
    {
        ushort[] pal = new ushort[16];
        pal[1] = 0x001F; pal[2] = 0x03E0; pal[3] = 0x7C00; pal[4] = 0x7FFF; pal[5] = 0x0210;
        var h = new CommonHsv(pal, 1, 8);
        var o = pal.ToArray();
        h.Apply(o, 99, 99);                                                // forces the conversion path
        var full = pal.ToArray();
        h.Apply(full, 100, 100);
        Assert.Equal(pal, full);
        // value 100, saturation 0: grey of max
        var grey = pal.ToArray();
        h.Apply(grey, 100, 0);
        Assert.Equal(0x7FFF, grey[1]);
        Assert.Equal((ushort)(16 | 16 << 5 | 16 << 10), grey[5]);
    }

    [Fact]
    public void HiddenPanelsDrawNothing()
    {
        var disp = new ComicDeckDisp(Assets, Deck(), Code);
        var s = new FakeScreen();
        s.Clear(0xFF123456);
        disp.SetVisible(false);
        disp.Draw(s);
        Assert.All(s.Pixels.ToArray(), p => Assert.Equal(0xFF123456u, p));
        disp.SetVisible(true);
        disp.Draw(s);
        Assert.Contains(s.Pixels.ToArray(), p => p != 0xFF123456u);
    }

}
