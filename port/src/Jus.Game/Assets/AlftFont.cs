using System.Buffers.Binary;

namespace Jus.Game.Assets;

/// <summary>
/// An "ALFT" font file (font/*.aft), as read by ALFont::Create (ov12 0x021CB140) and its classes.
///
/// Layout:
///   +0 "ALFT", +5 flags (bit 1 = glyphs cached on demand, class ALFont_021d4f60; else fixed bounds,
///   ALFont_021d4fb8; bit 2 = count the half-width glyphs, FUN_021CACE4), +8 u8 cell width, +9 u8 cell
///   height, +0xA u8 columns (glyphs per image row), +0xC u16 range count N, +0xE N × {u16 first, u16 last,
///   u16 glyph index} (Shift-JIS codes; ALFont_021d4ed0), then the glyph image at 0xE + 6N, rounded up to a
///   multiple of 4 (a DSIG, e.g. format 0x20 linear 4bpp, 512 px wide, 14 colour palettes).
///
/// Lookup (ALFont_021d4ed0::vfunc_04): the first range with first ≤ code ≤ last gives index − first + code;
/// no range gives glyph 0. Later ranges that repeat an earlier code (the files pad with many 0x8145
/// entries) are never reached. Glyph i sits at ((i mod W/w)·w, (i div W/w)·h) in the image
/// (ALFont_021d4f60::vfunc_07, the path without half-width glyphs).
///
/// font/DSFont.aft (flags 1, fixed bounds) holds a 1bpp BMP; it is expanded to the internal linear 4bpp representation.
/// </summary>
[Net.SharedInSnapshots]
public sealed class AlftFont
{
    public int Flags { get; }
    public int CellWidth { get; }
    public int CellHeight { get; }
    public int Columns { get; }
    public IReadOnlyList<(int First, int Last, int Index)> Ranges { get; }
    public DsigImage Image { get; }
    /// <summary>+0x10 of the character map: the glyphs in the leading ranges below 0x100, counted only with flag 4.</summary>
    public int HalfWidthCount { get; }

    public AlftFont(byte[] data)
    {
        if (data.Length < 0x10 || BinaryPrimitives.ReadUInt32LittleEndian(data) != 0x54464C41) throw new InvalidDataException("not ALFT");
        Flags = data[5];
        CellWidth = data[8];
        CellHeight = data[9];
        Columns = data[10];
        int n = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0xC));
        var ranges = new (int, int, int)[n];
        for (int i = 0; i < n; i++)
        {
            var s = data.AsSpan(0xE + 6 * i);
            ranges[i] = (BinaryPrimitives.ReadUInt16LittleEndian(s), BinaryPrimitives.ReadUInt16LittleEndian(s[2..]), BinaryPrimitives.ReadUInt16LittleEndian(s[4..]));
        }
        Ranges = ranges;
        int img = 0xE + 6 * n;
        if ((img & 3) == 2) img += 2;
        if (BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(img)) == 0x47495344)
            Image = new DsigImage(data[img..]);
        else if ((Flags&1)!=0 && data.AsSpan(img,2).SequenceEqual("BM"u8))
            Image = ExpandBmp(data.AsSpan(img));
        else throw new NotSupportedException("Unsupported ALFT glyph image");
        if ((Flags & 4) != 0)
            foreach (var (first, last, _) in ranges)
            {
                if (first > 0xFF) break;
                HalfWidthCount += last - first + 1;
            }
    }

    // ALFont::MakeFixBounds 021CB33C uses the declared glyph columns (16 in DSFont).
    // BMP is bottom-up with MSB-first 1bpp rows padded to 32 bits. Expand white
    // source bits to ink index 2, preserving TextCanvas's reserved background index 1.
    private static DsigImage ExpandBmp(ReadOnlySpan<byte> bmp)
    {
        if(bmp.Length<62||BinaryPrimitives.ReadInt32LittleEndian(bmp[14..])<40||
           BinaryPrimitives.ReadUInt16LittleEndian(bmp[28..])!=1||BinaryPrimitives.ReadUInt32LittleEndian(bmp[30..])!=0)
            throw new InvalidDataException("ALFT BMP must be uncompressed 1bpp");
        int w=BinaryPrimitives.ReadInt32LittleEndian(bmp[18..]),signedH=BinaryPrimitives.ReadInt32LittleEndian(bmp[22..]);
        if(w<=0||w>4096||signedH==0||signedH is < -4096 or >4096)throw new InvalidDataException("ALFT BMP dimensions");
        int h=Math.Abs(signedH),stride=((w+31)/32)*4,off=BinaryPrimitives.ReadInt32LittleEndian(bmp[10..]);
        if(off<62||off>bmp.Length-stride*h)throw new InvalidDataException("ALFT BMP pixels truncated");
        byte[] raw=new byte[44+(w*h+1)/2];
        "DSIG"u8.CopyTo(raw);raw[4]=1;raw[5]=0x20;raw[6]=1;
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(8),(ushort)w);
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(10),(ushort)h);
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(16),0x7fff);
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
        {
            int src=off+(signedH>0?h-1-y:y)*stride+x/8;
            if((bmp[src]&(0x80>>(x&7)))!=0)
            {
                int i=y*w+x;raw[44+i/2]|=(byte)(2<<((i&1)*4));
            }
        }
        return new DsigImage(raw);
    }

    public static AlftFont Load(IAssetSource assets, string path) => new(assets.Read(path));

    /// <summary>A character drawn by a widget node instead of a glyph: FUN_021CB4D4(font, node, code, box) →
    /// FUN_021CB798(font +0x1C, …) stores {s16 left, s16 top, s16 right, s16 bottom (FUN_0214DC98 order), node*, u16 code,
    /// u8 1}; a code already present gets the new node and box.</summary>
    public readonly record struct InlineGlyph(short Left, short Top, short Right, short Bottom, object? Node);

    /// <summary>The font's inline-glyph table (font +0x1C, entry size +0x20).</summary>
    public Dictionary<int, InlineGlyph> InlineGlyphs { get; } = [];

    /// <summary>FUN_021CB4D4: registers <paramref name="node"/> for <paramref name="code"/> (see <see cref="InlineGlyph"/>).</summary>
    public void RegisterInlineGlyph(int code, object? node, short left, short top, short right, short bottom)
        => InlineGlyphs[code] = new InlineGlyph(left, top, right, bottom, node);

    /// <summary>ALFont_021d4ed0::vfunc_04: glyph index of a character code (0 when no range has it).</summary>
    public int GlyphIndex(int code)
    {
        foreach (var (first, last, index) in Ranges)
            if (first <= code && code <= last) return index + code - first;
        return 0;
    }

    /// <summary>ALFont_021d4ed0::vfunc_05: drawn at half the cell width.</summary>
    public bool IsHalfWidth(int code) => HalfWidthCount != 0 && HalfWidthCount != Ranges.Count && code < 0x100;

    /// <summary>Top-left corner of glyph <paramref name="index"/> in <see cref="Image"/>.</summary>
    public (int X, int Y) GlyphOrigin(int index)
    {
        int cols = (Flags&1)!=0 ? Columns : Image.Width / CellWidth;
        return (index % cols * CellWidth, index / cols * CellHeight);
    }

    /// <summary>Colour index (0..15) of glyph pixel (x, y).</summary>
    public int GlyphPixel(int index, int x, int y)
    {
        var (gx, gy) = GlyphOrigin(index);
        return Image.PixelAt(gx + x, gy + y);
    }

    /// <summary>FUN_021CB4E8 / ALTextDS vfunc_37: the width of the first line of a Shift-JIS string —
    /// two-byte characters count a full cell, single bytes half a cell, ending at NUL or '\n'.</summary>
    public int MeasureLine(ReadOnlySpan<byte> text)
    {
        int w = 0;
        for (int i = 0; i < text.Length && text[i] != 0;)
        {
            byte b = text[i];
            if (ShiftJis.IsLead(b)) { w += CellWidth; i += 2; }
            else if (b == 10) break;
            else { w += CellWidth >> 1; i++; }
        }
        return w;
    }
}

/// <summary>Shift-JIS helpers: the engine treats 0x80–0x9F and 0xE0–0xFF as lead bytes.</summary>
public static class ShiftJis
{
    public static bool IsLead(byte b) => b is >= 0x80 and <= 0x9F or >= 0xE0;

    private static readonly System.Text.Encoding Encoding = CreateEncoding();

    private static System.Text.Encoding CreateEncoding()
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        return System.Text.Encoding.GetEncoding(932);
    }

    public static byte[] Encode(string s) => Encoding.GetBytes(s);
    public static string Decode(ReadOnlySpan<byte> b)
    {
        int n = b.IndexOf((byte)0);
        return Encoding.GetString(n < 0 ? b : b[..n]);
    }
}
