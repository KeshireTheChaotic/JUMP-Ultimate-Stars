using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>The stage layers' 64 × 64 streamed BG map (FUN_0203C5AC / FUN_02047D5C).</summary>
public class BattleStageRingTests
{
    [Fact]
    public void TheFirstWindowHoldsTheMapsTopLeftCorner()
    {
        var ring = new BattleStageRing(176, 128);
        ring.Update(0, 0);
        Assert.Equal(0, ring.Cell(0, 0));
        Assert.Equal(63 * 176 + 63, ring.Cell(63, 63));
        // area overflow: tile (-1, 0) is ring cell 63, which holds map tile (63, 0)
        Assert.Equal(63, ring.Cell(-1, 0));
    }

    [Fact]
    public void SharedViewNeverReplaysTheOtherEdgeOrChangesTheMap()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("stage/stage.aar");
        res.Mount("stage/bg_cs.aar");
        var map = Ov06PackedMap.Load(res.Read(0x400000, (byte)'F'));
        var image = BattleStageLayerView.Bank(res, 0x400100)?.Texture ?? new DsigImage(res.Read(0x400100, (byte)'B'));
        var bg = new TileBackground(image, map);
        var view = new BattleStageLayerView();
        var expected = new DsSurface();
        var shown = new DsSurface();
        var before = map.Entries.ToArray();
        foreach (int x in new[] { 0, 16 - map.Width * 8, 120, -512, 32 - map.Width * 8 })
        {
            expected.Clear(0xFF112233);
            shown.Clear(0xFF112233);
            bg.DrawAt(expected, x, -536);
            view.Draw(shown, bg, 0, x, -536, null, sharedView: true);
            Assert.True(expected.Pixels.SequenceEqual(shown.Pixels));
        }
        Assert.Equal(before, map.Entries);
    }

    [Fact]
    public void PastTheMapEdgeTheRingKeepsTheTilesStreamedEarlier()
    {
        var ring = new BattleStageRing(176, 128);
        ring.Update(0, 0);
        // hofs 1280: a = 160 tiles, the window moves to [144, 208); map tiles 144..175 go to cells 16..47
        ring.Update(1280, 0);
        Assert.Equal(150, ring.Cell(150, 0));
        // tiles 176..207 lie outside the map: cells 48..63 still hold map tiles 48..63 from the first window
        Assert.Equal(48, ring.Cell(176, 0));
        Assert.Equal(63, ring.Cell(191, 0));
        // cells 0..15 (tiles 192..207) still hold map tiles 0..15
        Assert.Equal(5, ring.Cell(197, 0));
    }

    [Fact]
    public void ScrollingBackRewritesTheWholeWindow()
    {
        var ring = new BattleStageRing(176, 128);
        ring.Update(0, 0);
        ring.Update(1280, 0);
        ring.Update(640, 0);           // a = 80: the window moves left to [80, 144)
        Assert.Equal(100, ring.Cell(100, 0));
        Assert.Equal(86, ring.Cell(150, 0));    // cell 22 now holds tile 86 of the new window
    }

    [Fact]
    public void AMapAsWideAsTheRingIsWrittenWholeAndRepeats()
    {
        var ring = new BattleStageRing(64, 64);
        ring.Update(0, 0);
        Assert.Equal(3 * 64 + 5, ring.Cell(64 + 5, 3));
        Assert.Equal(10 * 64 + 2, ring.Cell(2, 64 + 10));
    }

    [Fact]
    public void CellsNoMapTileReachesKeepTheClear()
    {
        var ring = new BattleStageRing(40, 40);
        ring.Update(0, 0);
        Assert.Equal(-1, ring.Cell(50, 0));
        Assert.Equal(39, ring.Cell(39, 0));
    }
}
