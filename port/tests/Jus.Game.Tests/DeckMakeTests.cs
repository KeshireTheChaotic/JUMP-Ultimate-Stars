using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Tests;

public sealed class DeckMakeTests
{
    private static (FakePlatform P, JusGame G) GameWithSave()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        Assert.Equal(SaveLoadResult.Ok, g.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));
        return (p, g);
    }


    private static ComicDeck NewDeck(IAssetSource a) => new(KomaTable.Load(a), KomaShapes.Load(a));

    private static HashSet<(int, int, int)> Slots(ReadOnlySpan<byte> rec)
    {
        var set = new HashSet<(int, int, int)>();
        for (int i = 0; i < 16; i++)
        {
            int id = (short)(rec[i * 4] | rec[i * 4 + 1] << 8);
            if (id >= 0) set.Add((id, rec[i * 4 + 2], rec[i * 4 + 3]));
        }
        return set;
    }

    [Fact]
    public void DataFilesHaveTheExpectedShape()
    {
        var a = new FakePlatform().Assets;
        var komas = KomaTable.Load(a);
        Assert.Equal(890, komas.Records.Count);
        Assert.All(komas.Records, k => Assert.Equal(k.Index, k.Id));
        var shapes = KomaShapes.Load(a);
        foreach (var k in komas.Records)
        {
            var s = shapes.For(k);
            // the mask is exactly the non-empty cells
            uint m = 0;
            for (int i = 0; i < 20; i++) if (s.Cells[i] != 0) m |= 1u << i;
            Assert.Equal(s.Mask, m);
        }
        var msg = CommWinMessages.Load(a);
        Assert.Equal(3, msg.LineCount(99));
        Assert.Equal(2, msg.Kind(99));                               // three buttons: save / leave / back
        Assert.Equal(3, msg.Kind(0xD));
        Assert.NotEmpty(KomaText.Load(a).NameBytes(0));
    }

    [Fact]
    public void SaveDecksLoadAndStoreBackToTheSameSlots()
    {
        var (p, g) = GameWithSave();
        var image = g.Globals.Save.Image.Data;
        int n = DeckSaveData.DeckCount(image);
        Assert.InRange(n, 1, DeckSaveData.MaxDecks);
        var deck = NewDeck(p.Assets);
        for (int i = 0; i < n; i++)
        {
            var rec = DeckSaveData.Deck(image, i).ToArray();
            deck.Load(rec);
            Assert.True(deck.CheckRecord(rec), $"deck {i}");
            var back = new byte[ComicDeck.RecordSize];
            deck.Store(back);
            Assert.Equal(Slots(rec), Slots(back));
            Assert.Equal(rec.AsSpan(0x40, 0x1A).ToArray(), back.AsSpan(0x40, 0x1A).ToArray());
            Assert.Equal(0, deck.Validity());                        // the player's decks are usable
        }
    }

    [Fact]
    public void PlacementFollowsTheShapeAndOccupancyRules()
    {
        var a = new FakePlatform().Assets;
        var deck = NewDeck(a);
        // 2×2 battle koma (mask 0b1100011)
        var one = deck.Komas.Records.First(k => k.Kind == 0 && deck.Shapes.For(k).Mask == 99);
        Assert.Equal(ComicDeck.PlaceOk, deck.PlaceAndUpdate(one.Index, 3, 2, 0));
        Assert.Equal(ComicDeck.PlaceDuplicate, deck.Place(one.Index, 0, 0, 0));
        Assert.Same(deck.At(3, 2), deck.At(4, 3));
        var other = deck.Komas.Records.First(k => k.Index != one.Index && deck.Shapes.For(k).Mask == 99);
        Assert.Equal(ComicDeck.PlaceNoFit, deck.Place(other.Index, 2, 2, 0));     // overlaps column 3
        Assert.Equal(ComicDeck.PlaceNoFit, deck.Place(other.Index, 4, 0, 0));     // crosses the right edge
        Assert.Equal(ComicDeck.PlaceNoFit, deck.Place(other.Index, 0, 3, 0));     // crosses the bottom edge
        Assert.Equal(1 | 0x10 | 2 | 4, deck.Validity() | 1);                      // no support / help / seal
        Assert.Equal(0x16, deck.Validity());
        Assert.True(deck.Seal(0, 4, 3));
        Assert.Equal(6, deck.Validity());
        Assert.Equal((4, 3), deck.LeaderCell);                                    // the right-most cell
        Assert.Equal(one.Id, deck.Remove(4, 3)?.Id);
        Assert.Equal(0u, deck.Occupied);
    }

    [Fact]
    public void AppendDeckIsAPureImageEdit()
    {
        var image = new byte[SaveImage.Size];
        var dirty = new List<(int, int)>();
        int i = DeckSaveData.AppendDeck(image, [0x41, 0x42], dirty);
        Assert.Equal(0, i);
        Assert.Equal(1, image[0xAB4]);
        Assert.Equal(0xFF, image[0xB04]);
        Assert.Equal(0x41, image[0xB04 + 0x40]);
        Assert.Equal([(0xB04, 0x11F8), (0xAB4, 1)], dirty);
        image[0xAB4] = 0x32;
        Assert.Equal(-1, DeckSaveData.AppendDeck(image, []));
    }

}
