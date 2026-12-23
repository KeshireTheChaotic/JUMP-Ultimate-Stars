namespace Jus.Game.Assets;

/// <summary>
/// A DSTX type 4–6 block cell shown by a widget on a BG layer. Native stand-in for the BG sprite part
/// <c>jus_TagSPDB::vfunc_07</c> (main 0x02040250) and its map writers FUN_02040D70 / FUN_02040E94.
/// <list type="bullet">
/// <item>Block rectangle in tiles: the widget position (20.12) plus the layer scroll (+0x928 / +0x92C), &gt;&gt; 15,
/// so pixel / 8. It spans that tile plus the cell's width × height (<c>FUN_02044E78</c> → the jus_TagBBDS entry).</item>
/// <item>Map entry for each tile: the cell's u16 (tile bits 0–9, flips 10/11, palette 12–15), plus the texture's VRAM
/// tile and palette offsets (+0x50 &gt;&gt; 5, +0x54 &gt;&gt; 5 · 0x1000), plus one per column.</item>
/// <item>Tile order inside the block is row-major with a stride of the block width. This is the order in which
/// FUN_02043C7C converts the same block to OBJ parts: its tile counter keeps running across rows.</item>
/// <item>A bank of type 5 or 6 has a map per cell (FUN_02045220): its value takes the place of the running counter
/// (FUN_02040B3C / FUN_02040E94).</item>
/// </list>
/// Natively the tile offset is not needed (the tile indexes the texture); the palette offset is
/// <see cref="DsigImage.FirstPalette"/>. Colour 0 is transparent (BG layer).
/// </summary>
public static class DstxBgBlock
{
    /// <summary>Draws block cell <paramref name="cell"/> of <paramref name="bank"/> with its top-left at pixel (x, y), with
    /// <paramref name="paletteBgra"/> (16 entries per palette).</summary>
    /// <param name="entryBase">The cell's u16 entry (<see cref="ReadEntry"/>).</param>
    public static void Draw(IScreen screen, DstxBank bank, int cell, int entryBase, int x, int y, ReadOnlySpan<uint> paletteBgra)
    {
        if ((uint)cell >= (uint)bank.Blocks.Count) return;
        var blk = bank.Blocks[cell];
        var tex = bank.Texture;
        var px = screen.Pixels;
        var data = bank.BlockData(cell);
        for (int ty = 0; ty < blk.Height; ty++)
            for (int tx = 0; tx < blk.Width; tx++)
            {
                int i = ty * blk.Width + tx, entry = entryBase + (data is not null ? data[i] : i);
                int tile = entry & 0x3FF, pal = (entry >> 12) + tex.FirstPalette & 0xF;
                bool hf = (entry & 0x400) != 0, vf = (entry & 0x800) != 0;
                for (int py = 0; py < 8; py++)
                {
                    int sy = y + ty * 8 + py;
                    if ((uint)sy >= IScreen.Height) continue;
                    for (int pxl = 0; pxl < 8; pxl++)
                    {
                        int sx = x + tx * 8 + pxl;
                        if ((uint)sx >= IScreen.Width) continue;
                        int c = tex.Pixel(tile, hf ? 7 - pxl : pxl, vf ? 7 - py : py);
                        if (c == 0) continue;
                        int ink = tex.Is8Bpp ? c : pal * 16 + c;
                        if ((uint)ink < (uint)paletteBgra.Length) px[sy * IScreen.Width + sx] = paletteBgra[ink];
                    }
                }
            }
    }

    /// <summary>The u16 entry of block cell <paramref name="cell"/> in the raw DSTX bytes (+0xA + 4·cell; its tile bits are
    /// <see cref="DstxBlock.FirstTile"/>, plus flips and palette).</summary>
    public static int ReadEntry(ReadOnlySpan<byte> dstx, int cell) => dstx[0xA + 4 * cell] | dstx[0xB + 4 * cell] << 8;
}
