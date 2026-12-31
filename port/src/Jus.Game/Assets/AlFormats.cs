using Jus.Game.Engine;
using System.Buffers.Binary;

namespace Jus.Game.Assets;

/// <summary>Nintendo LZ77 (type 0x10), as used inside the game's "DSCP" containers.</summary>
public static class Lz10
{
    public static byte[] Decompress(ReadOnlySpan<byte> src)
    {
        if (src.Length < 4 || src[0] != 0x10) throw new InvalidDataException("not LZ77 type 0x10");
        int size = src[1] | src[2] << 8 | src[3] << 16, o = 4, n = 0;
        var dst = new byte[size];
        while (n < size)
        {
            byte flags = src[o++];
            for (int bit = 0; bit < 8 && n < size; bit++)
            {
                if ((flags & (0x80 >> bit)) == 0) { dst[n++] = src[o++]; continue; }
                int b1 = src[o++], b2 = src[o++];
                int len = (b1 >> 4) + 3, disp = ((b1 & 0xF) << 8 | b2) + 1;
                for (int i = 0; i < len && n < size; i++, n++) dst[n] = dst[n - disp];
            }
        }
        return dst;
    }
}

/// <summary>"DSCP" + LZ77 data. Files without the magic are returned as they are.</summary>
public static class Dscp
{
    public static byte[] Unpack(byte[] file) =>
        file.Length >= 8 && file[0] == 'D' && file[1] == 'S' && file[2] == 'C' && file[3] == 'P'
            ? Lz10.Decompress(file.AsSpan(4))
            : file;
}

/// <summary>"DSIG" image (.dig): +5 format, +6 palette count (in 16-colour units), +8 width, +0xA
/// height (pixels), +0xC palettes (BGR555), then the pixels. Formats, by the engine's switch in
/// jus_Class_02094130::vfunc_07 (0x020394D0):
/// 0x10 jus_TagNCG1 4bpp 8x8 tiles; 0x11 jus_TagNG18 8bpp tiles with extended palettes;
/// 0x20 jus_TagPL4R linear 4bpp; 0x50 jus_TagLCP4 = LZ77-compressed linear 4bpp (decompressed with
/// FUN_020519C8, then uploaded like PL4R, FUN_02044774);
/// 0x30 jus_TagNFC4 (not in the ROM); 0x40 jus_TagFFL4 = 4bpp frames streamed from another file
/// through a u32 frame table (+8 = entry count; version 2 has one more u32 before it), used by the
/// battle characters (chr/*_4c.aar) — not ported.</summary>
public sealed class DsigImage
{
    public int Format { get; }
    public bool Is8Bpp => Format == 0x11;
    public int Width { get; }
    public int Height { get; }
    /// <summary>The palette as the game keeps it (BGR555); palette animations edit this.</summary>
    public ushort[] Palette555 { get; }
    /// <summary>The palette as BGRA, 16 entries per 4bpp palette (refreshed by <see cref="Refresh"/>).</summary>
    public uint[] Palette { get; }
    [Net.SharedInSnapshots] public byte[] Tiles { get; }
    public int PaletteCount => Palette.Length / 16;

    /// <summary>The palette with the first colour that is not 0 (FUN_02029DC4 → +0xA). The engine uploads a texture's palettes from
    /// there on (FUN_02044EE4), and the palettes of block cells count from it (texture +0x54, vfunc_07 0x02040250).</summary>
    public int FirstPalette { get; }

    public DsigImage(byte[] data)
    {
        if (data.Length < 12 || BinaryPrimitives.ReadUInt32LittleEndian(data) != 0x47495344) throw new InvalidDataException("not DSIG");
        Format = data[5];
        // 0x20: 4bpp as well (0.5 bytes per pixel; used for the translucent Title effect sprites)
        if (Format is not (0x10 or 0x11 or 0x20 or 0x40 or 0x50)) throw new NotSupportedException($"DSIG format 0x{Format:X2}");
        int pals = data[6];                 // a byte: FFL4 files use +7 for something else (the engine reads +6 only)
        Width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8));
        Height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(10));
        Palette555 = new ushort[pals * 16];
        for (int i = 0; i < Palette555.Length; i++)
            Palette555[i] = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(12 + 2 * i));
        Palette = new uint[Palette555.Length];
        Refresh();
        FirstPalette = Math.Max(0, Array.FindIndex(Palette555, c => c != 0)) / 16;
        if (Format == 0x40)
        {
            // jus_TagFFL4: [version 2: u32] then a frame table {u16 count, u16} + count × {u16 offset/4,
            // u16 size} (offsets from the table start); each frame is LZ77 OBJ tile data (FUN_0203F440)
            _raw = data;
            _frameTable = 12 + pals * 32 + (data[4] == 1 ? 0 : 4);
            FrameCount = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(_frameTable));
            Tiles = [];
            return;
        }
        Tiles = Format == 0x50
            ? Lz10.Decompress(data.AsSpan(12 + pals * 32))
            : data.AsSpan(12 + pals * 32).ToArray();
    }

    [Net.SharedInSnapshots] private readonly byte[]? _raw;
    private readonly int _frameTable;
    [Net.SharedInSnapshots] private readonly Dictionary<int, byte[]> _frames = [];

    /// <summary>Format 0x40: frames of 4bpp OBJ tiles, chosen per cell by its first part's u16.</summary>
    public bool IsFrames => Format == 0x40;
    public int FrameCount { get; }

    /// <summary>Frame <paramref name="index"/> of a format-0x40 image (table entry index + 1), decompressed.</summary>
    public byte[] Frame(int index)
    {
        if (_raw is null || index < 0 || index >= FrameCount) return [];
        if (_frames.TryGetValue(index, out var f)) return f;
        int e = _frameTable + (index + 1) * 4;
        int off = _frameTable + BinaryPrimitives.ReadUInt16LittleEndian(_raw.AsSpan(e)) * 4;
        int size = BinaryPrimitives.ReadUInt16LittleEndian(_raw.AsSpan(e + 2));
        return _frames[index] = Lz10.Decompress(_raw.AsSpan(off, size));
    }

    public static DsigImage Load(IAssetSource assets, string path) => new(Dscp.Unpack(assets.Read(path)));
    public static DsigImage Load(ResourceManager res, string path) => new(res.Read(path));

    /// <summary>Re-convert <see cref="Palette555"/> after it was edited.</summary>
    public void Refresh()
    {
        for (int i = 0; i < Palette555.Length; i++) Palette[i] = Bgr555(Palette555[i]);
    }

    public static uint Bgr555(ushort c)
    {
        uint r = (uint)(c & 31), g = (uint)((c >> 5) & 31), b = (uint)((c >> 10) & 31);
        r = r << 3 | r >> 2; g = g << 3 | g >> 2; b = b << 3 | b >> 2;
        return 0xFF000000 | r << 16 | g << 8 | b;
    }

    /// <summary>Formats 0x20 and 0x50 (after decompression) are linear (texture-style) 4bpp bitmaps,
    /// row-major, not 8x8 tiles.</summary>
    public bool IsLinear => Format is 0x20 or 0x50;

    /// <summary>Colour index at bitmap position (x, y) of a linear 4bpp image (low nibble = even x).</summary>
    public int PixelAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return 0;
        int o = (y * Width + x) >> 1;
        return o < Tiles.Length ? (Tiles[o] >> ((x & 1) * 4)) & 0xF : 0;
    }

    /// <summary>Colour index at (x, y) when a linear texture is read as 4-colour (2bpp, GX format 2) at
    /// twice its 4bpp width, as 3D sprite parts with flag 0x40 do (low bits = leftmost pixel).</summary>
    public int PixelAt2Bpp(int x, int y)
    {
        int w2 = Width * 2;
        if (x < 0 || y < 0 || x >= w2 || y >= Height) return 0;
        int i = y * w2 + x;
        return (i >> 2) < Tiles.Length ? (Tiles[i >> 2] >> ((i & 3) * 2)) & 3 : 0;
    }

    [Net.SharedInSnapshots] private byte[]? _tiled;

    /// <summary>The picture as 8x8 tiles, as <see cref="Pixel"/> numbers them.</summary>
    public byte[] TileData => !IsLinear ? Tiles : _tiled ??= CutTiles();
    public int TileBits => Is8Bpp ? 8 : 4;

    private byte[] CutTiles()
    {
        var r = new byte[(Width / 8) * (Height / 8) * 32];
        for (int i = 0; i < r.Length * 2; i++) r[i >> 1] |= (byte)(Pixel(i >> 6, i & 7, i >> 3 & 7) << (i & 1) * 4);
        return r;
    }

    /// <summary>The picture as texels: tiles from <paramref name="tile"/> on with <paramref name="stride"/> tiles per row.</summary>
    public Engine.Texels TileTexels(int tile, int stride) => new(TileData, TileBits, true, tile * 64, stride, true);
    /// <summary>A linear picture as texels, read as 4bpp or (<see cref="PixelAt2Bpp"/>) 2bpp.</summary>
    public Engine.Texels LinearTexels(bool twoBpp = false) => new(Tiles, twoBpp ? 2 : 4, false, 0, twoBpp ? Width * 2 : Width, true);

    /// <summary>Colour index of pixel (x, y) of tile <paramref name="tile"/>.</summary>
    public int Pixel(int tile, int x, int y)
    {
        if (IsLinear)
        {
            int cols = Width / 8;
            return PixelAt((tile % cols) * 8 + x, (tile / cols) * 8 + y);
        }
        if (Is8Bpp)
        {
            int p = tile * 64 + y * 8 + x;
            return p < Tiles.Length ? Tiles[p] : 0;
        }
        int o = tile * 32 + y * 4 + (x >> 1);
        return o < Tiles.Length ? (Tiles[o] >> ((x & 1) * 4)) & 0xF : 0;
    }
}

/// <summary>"ALTM" tile map (.atm): header 0x18 bytes (+0xC tile size, +0x10 width, +0x12 height
/// in tiles), then NDS BG screen entries (tile 0-9, h-flip 10, v-flip 11, palette 12-15).</summary>
public sealed class AltmMap
{
    public int Width { get; }
    public int Height { get; }
    public ushort[] Entries { get; }

    public AltmMap(byte[] data)
    {
        if (data.Length < 0x18 || BinaryPrimitives.ReadUInt32LittleEndian(data) != 0x4D544C41) throw new InvalidDataException("not ALTM");
        Width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x10));
        Height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x12));
        Entries = new ushort[Width * Height];
        for (int i = 0; i < Entries.Length; i++)
            Entries[i] = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x18 + 2 * i));
    }

    public static AltmMap Load(IAssetSource assets, string path) => new(Dscp.Unpack(assets.Read(path)));
    public static AltmMap Load(ResourceManager res, string path) => new(res.Read(path));
}

/// <summary>A tiled background: an ALTM map over a DSIG image, drawn natively into a screen.
/// Colour 0 is transparent (shows <see cref="Backdrop"/>), as on the DS.</summary>
public sealed class TileBackground(DsigImage image, AltmMap map)
{
    public DsigImage Image => image;
    /// <summary>The map drawn (its entries may be rewritten, e.g. the battle's wall blocks on BG1).</summary>
    public AltmMap Map => map;
    public int ScrollX { get; set; }
    public int ScrollY { get; set; }
    /// <summary>The scroll of a layer whose node is at (x, y), 20.12. FUN_0203D658 divides toward zero, so the info/bg picture that goes
    /// a quarter of a pixel right and up in every frame moves both ways in the same frame.</summary>
    public void ScrollFor(int x, int y) => (ScrollX, ScrollY) = (-(x / 0x1000), -(y / 0x1000));
    public bool Visible { get; set; } = true;
    public const uint Black = 0xFF000000;
    /// <summary>What colour 0 shows when this is the back layer. BG palette entry 0 never comes from a layer's palette: the
    /// upload FUN_02044EE4 skips colour 0 when a palette lands at the start of the BG palette memory (and a palette whose first
    /// used colour is 2 or more has 0 there). It is the display's own colour (+0x8B8, written once when +0x8FC is set,
    /// jus_Class_0209737c::vfunc_23 0x0203BBC4), which every scene change sets to black on both displays (jus_Scene_Update
    /// 0x0206E1DC, FUN_0206E4A8). The scenes that set it themselves also use black, except the deck check (white).</summary>
    public uint Backdrop { get; set; } = Black;

    /// <summary>Draw as a full-screen, wrapping layer; colour 0 shows <see cref="Backdrop"/>.</summary>
    public void Draw(IScreen screen) => Render(screen, wrap: true, opaque: true, 0, 0);

    /// <summary>Draw as a full-screen, wrapping layer over what is below (colour 0 transparent): a BG layer
    /// that is not the backmost.</summary>
    public void DrawOver(IScreen screen) => Render(screen, wrap: true, opaque: false, 0, 0);

    /// <summary>Draw the map once with its top-left at (x, y); colour 0 leaves what is below.</summary>
    public void DrawAt(IScreen screen, int x, int y) => Render(screen, wrap: false, opaque: false, x, y);

    /// <summary><see cref="DrawAt(IScreen, int, int)"/> limited to screen lines <paramref name="y0"/> ≤ y &lt;
    /// <paramref name="y1"/> (a window that hides the layer outside it).</summary>
    public void DrawAt(IScreen screen, int x, int y, int y0, int y1) => Render(screen, wrap: false, opaque: false, x, y, y0, y1);

    /// <summary>Draw scanlines of a wrapping map with its origin at (x, y).</summary>
    public void DrawWrappedAt(IScreen screen, int x, int y, int y0, int y1) =>
        Render(screen, wrap: true, opaque: false, x, y, y0, y1);

    /// <summary><see cref="DrawWrappedAt(IScreen, int, int, int, int)"/> limited to the columns <paramref name="x0"/> ≤ x &lt;
    /// <paramref name="x1"/> too (a hardware window).</summary>
    public void DrawWrappedAt(IScreen screen, int x, int y, int y0, int y1, int x0, int x1)
    {
        (_x0, _x1) = (x0, x1);
        Render(screen, wrap: true, opaque: false, x, y, y0, y1);
        (_x0, _x1) = (0, IScreen.Width);
    }

    private void Render(IScreen screen, bool wrap, bool opaque, int ox, int oy, int y0 = 0, int y1 = IScreen.Height)
    {
        if (!Visible) return;
        Gfx.Tiles(screen, Layer(map.Entries, map.Width, map.Height) with
        {
            RefX = ((wrap ? ScrollX : 0) - ox) * 0x100, RefY = ((wrap ? ScrollY : 0) - oy) * 0x100, Wrap = wrap,
            Backdrop = opaque ? Backdrop : 0, Left = _x0, Right = _x1, Top = y0, Bottom = y1,
        });
    }

    private int _x0, _x1 = IScreen.Width;

    /// <summary><see cref="DrawAt(IScreen, int, int, int, int)"/> limited to the columns <paramref name="x0"/> ≤ x &lt; <paramref name="x1"/>
    /// too.</summary>
    public void DrawAt(IScreen screen, int x, int y, int y0, int y1, int x0, int x1)
    {
        (_x0, _x1) = (x0, x1);
        Render(screen, wrap: false, opaque: false, x, y, y0, y1);
        (_x0, _x1) = (0, IScreen.Width);
    }

    /// <summary>This picture under other map entries (tile bits 0–9, flips 10 / 11, palette 12–15). 8bpp maps use extended palettes
    /// (entry bits 12–15 pick a 256-colour bank); 4bpp maps pick a 16-colour palette.</summary>
    public TileLayer Layer(ushort[] entries, int width, int height) =>
        new(image.TileData, image.TileBits, image.Palette, entries, width, height) { Palettes = Math.Max(1, image.PaletteCount), Missing = Black };

    /// <summary>
    /// Draw as a DS affine (rotation/scaling) BG over what is below: reference point (<paramref name="refX"/>,
    /// <paramref name="refY"/>) in 20.8 (BGxX/BGxY, the low 28 bits sign-extended) and the 8.8 parameters PA..PD.
    /// Screen pixel (x, y) samples the map at ((refX + PB·y + PA·x) &gt;&gt; 8, (refY + PD·y + PC·x) &gt;&gt; 8): the
    /// hardware adds PB / PD to its internal reference once per line and PA / PC once per dot. Outside the map the
    /// pixel is transparent unless <paramref name="wrap"/> (the area-overflow bit, BGxCNT bit 13) repeats it.
    /// </summary>
    public void DrawAffine(IScreen screen, int refX, int refY, short pa, short pb, short pc, short pd, bool wrap)
    {
        if (!Visible) return;
        Gfx.Tiles(screen, Layer(map.Entries, map.Width, map.Height) with
            { RefX = refX << 4 >> 4, RefY = refY << 4 >> 4, Pa = pa, Pb = pb, Pc = pc, Pd = pd, Wrap = wrap });
    }
}
