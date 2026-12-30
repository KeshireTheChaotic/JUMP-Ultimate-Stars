using Jus.Game.Assets;

namespace Jus.Game.Engine;

/// <summary>
/// Native ALTextDS (ov12, vtable 0x021D4A2C): a 4bpp text bitmap that Shift-JIS strings are printed into
/// with an <see cref="AlftFont"/>, then drawn with one of the font image's palettes.
///
/// From the engine:
/// - Two kinds, chosen by the display a text is created on (CreateDrawFunc 0x021C78EC): BG texts (class 021d4a2c, a tile
///   bitmap; <see cref="Tiles"/>) and sprite texts (021d4b9c on OBJs, 021d4c54 on the 3D layer; both use ALTextImp's
///   functions below). They differ in the size and in the width of a space.
/// - Size (vfunc_34/35/36): a BG text rounds width and height up to multiples of 8 (0x021C9C78); a sprite text keeps them
///   (0x021C76E0), and uses the width only to align.
/// - Alignment (vfunc_33, +0xF8): 0 left, 1 right, 2 centre. Print (vfunc_26, 0x021C69F4) applies it once,
///   before the first character, from the width of the first line (vfunc_37): x = width − line (right) or
///   (width − line) / 2 (centre, unsigned), y unchanged.
/// - Print walks the string: lead bytes 0x80–0x9F / 0xE0–0xFF take two bytes (code = b0 &lt;&lt; 8 | b1);
///   '\n' (vfunc_29, 0x021C6B04) sets x = 0 and moves y down by the cell height; anything else goes to
///   <see cref="Put"/>.
/// - Put (vfunc_25, 0x021C8B18; sprite texts 0x021C67DC): ' ' advances half a cell in a BG text, and in a sprite text a
///   full cell unless the font counts half-width glyphs (FUN_021CB320); 0x8140 (ideographic space) a full cell; any other
///   code copies the glyph's whole cell to the cursor and advances a full cell, or half a cell for
///   half-width glyphs (font flag 4 only). Each 8x8 tile it touches takes the current palette index
///   (SetFontPaletteIndex, +0x174 / the tile map at +0x194).
/// - Clear (vfunc_28): cursor to (0, 0), bitmap cleared.
/// - Inline glyphs (Put after the two space checks): a code in the text's own table (+0x40) or the font's table (font
///   +0x1C, <see cref="AlftFont.InlineGlyphs"/>) draws no pixels: the entry's node is copied (vfunc 0x18), parented to
///   the text node (+0x38, vfunc 0xD4 / 0xB4) and shown; with entry +0xE ≠ 0 (always for FUN_021CB798's entries) it is
///   placed at (x − left, y − top) and the cursor advances by |right − left| (FUN_021AD69C). The text's own table (+0x40)
///   is not used by any translated caller. The port records the placements in <see cref="Inline"/>; the caller draws the
///   nodes. Alignment (vfunc_37) does not count them (no translated caller aligns text with inline glyphs).
///
/// Palette: SetPalette (vfunc 0xA8, +0x173) n uses the font's palette n + 1. All three drawers add the one: the BG text
/// 0x021C8510 (+0x10 + n·0x20 + 0x20), the OBJ text 0x021C9D84 (+0x10 entries when the font has more than 16 colours) and
/// the 3D text 0x021C7A48 (PLTT_BASE + (n + 1)·0x20, same condition). Palette 0 repeats palette 1 in the ROM's fonts.
/// A 1bpp font (font/DSFont.aft) has one palette and ignores n.
///
/// Background: a text is transparent by default (+0x172 = 1, colour +0x170 = 0 = black: constructor 0x021C79EC). For a BG
/// text, vfunc 0xA4(0) (0x021C9758) fills the whole bitmap with colour 1, Put (0x021C8B18) writes a glyph's colour 0 as 1,
/// and the palette upload in 0x021C8510 puts the colour +0x170 (vfunc 0x98 / 0x9C / 0xA0) into entry 1: the text's box is
/// opaque (<see cref="Background"/>). OBJ and 3D texts only store the flag (0x021BC194) and never read it. No glyph in the
/// ROM's fonts uses colour 1 itself.
/// </summary>
public sealed class TextCanvas
{
    private readonly byte[] _pixels;
    private readonly byte[] _tilePalette;

    public AlftFont Font { get; set; }
    public int Width { get; }
    public int Height { get; }
    /// <summary>A BG text (class 021d4a2c); false = a sprite text on OBJs or the 3D layer.</summary>
    public bool Tiles { get; }
    private readonly int _lineWidth;                                           // +0xFC, the width lines are aligned in
    public int Alignment { get; set; }
    public int PaletteIndex { get; set; }
    public int CursorX { get; set; }
    public int CursorY { get; set; }

    /// <summary>An inline glyph placed by <see cref="Put"/>: the node registered for <paramref name="Code"/> at
    /// (<paramref name="X"/>, <paramref name="Y"/>) relative to the text node.</summary>
    public readonly record struct InlinePlacement(int Code, int X, int Y, object? Node);

    /// <summary>The inline glyphs placed since the last <see cref="Clear"/>, in print order.</summary>
    public List<InlinePlacement> Inline { get; } = [];

    public TextCanvas(AlftFont font, int width, int height, bool tiles = false)
    {
        Font = font;
        Tiles = tiles;
        Width = (width + 7) & ~7;
        _lineWidth = tiles ? Width : width;
        Height = (height + 7) & ~7;
        _pixels = new byte[Width * Height];
        _tilePalette = new byte[(Width / 8) * (Height / 8)];
    }

    public int PixelAt(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? 0 : _pixels[y * Width + x];
    public int PaletteAt(int x, int y) => _tilePalette[(y >> 3) * (Width >> 3) + (x >> 3)];

    public void Clear()
    {
        CursorX = CursorY = 0;
        Array.Clear(_pixels);
        Inline.Clear();
    }

    public void Print(string text) => Print(ShiftJis.Encode(text));

    public void Print(ReadOnlySpan<byte> text)
    {
        if (Alignment == 1) CursorX = _lineWidth - Font.MeasureLine(text);
        else if (Alignment == 2) CursorX = (int)((uint)(_lineWidth - Font.MeasureLine(text)) >> 1);
        for (int i = 0; i < text.Length && text[i] != 0;)
        {
            byte b = text[i];
            if (ShiftJis.IsLead(b))
            {
                Put(b << 8 | (i + 1 < text.Length ? text[i + 1] : 0));
                i += 2;
            }
            else
            {
                if (b == 10) NewLine();
                else Put(b);
                i++;
            }
        }
    }

    /// <summary>ALTextImp vfunc 0x6C (0x021C6AA0): UTF-16 codes up to a 0, for a Unicode font (font/DSFont.aft). 10 is
    /// <see cref="NewLine"/>; the text is not aligned.</summary>
    public void PrintWide(ReadOnlySpan<byte> utf16)
    {
        for (int i = 0; i + 1 < utf16.Length; i += 2)
        {
            int c = utf16[i] | utf16[i + 1] << 8;
            if (c == 0) return;
            if (c == 10) NewLine();
            else Put(c);
        }
    }

    /// <summary>The vertex colour of a text on the 3D layer (vfunc 0xFC), which multiplies DSFont's white; null = the
    /// font's palette.</summary>
    public uint? Ink { get; set; }

    /// <summary>The colour behind an opaque BG text (vfunc 0xA4(0)); null = transparent, the default.</summary>
    public uint? Background { get; set; }

    public void NewLine()
    {
        CursorX = 0;
        CursorY += Font.CellHeight;
    }

    public void Put(int code)
    {
        int w = Font.CellWidth, h = Font.CellHeight;
        if (code == 0x20) { CursorX += Tiles || Font.IsHalfWidth(code) ? w >> 1 : w; return; }
        if (code == 0x8140) { CursorX += w; return; }
        if (Font.InlineGlyphs.TryGetValue(code, out var g))
        {
            Inline.Add(new InlinePlacement(code, CursorX - g.Left, CursorY - g.Top, g.Node));
            CursorX += Math.Abs(g.Right - g.Left);                                        // FUN_021AD69C
            return;
        }
        int glyph = Font.GlyphIndex(code);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int px = CursorX + x, py = CursorY + y;
                if (px < 0 || py < 0 || px >= Width || py >= Height) continue;
                int c = Font.GlyphPixel(glyph, x, y);
                _pixels[py * Width + px] = (byte)(c == 0 ? 1 : c);
            }
        for (int ty = Math.Max(0, CursorY) >> 3; ty < Math.Min(Height, CursorY + h + 7) >> 3; ty++)
            for (int tx = Math.Max(0, CursorX) >> 3; tx < Math.Min(Width, CursorX + w + 7) >> 3; tx++)
                _tilePalette[ty * (Width >> 3) + tx] = (byte)PaletteIndex;
        CursorX += Font.IsHalfWidth(code) ? w >> 1 : w;
    }

    /// <summary>Draw the bitmap with its top-left corner at (x, y).</summary>
    public void Draw(IScreen screen,int x,int y,double alpha=1.0)=>DrawClipped(screen,x,y,0,0,IScreen.Width,IScreen.Height,alpha);

    public void DrawClipped(IScreen screen,int x,int y,int left,int top,int right,int bottom,double alpha=1.0)
    {
        left = Math.Max(0, left); top = Math.Max(0, top); right = Math.Min(IScreen.Width, right); bottom = Math.Min(IScreen.Height, bottom);
        int x0 = Math.Max(x, left), y0 = Math.Max(y, top), w = Math.Min(x + Width, right) - x0, h = Math.Min(y + Height, bottom) - y0;
        if (w <= 0 || h <= 0) return;
        Span<short> cols = stackalloc short[w], rows = stackalloc short[h];
        for (int i = 0; i < w; i++) cols[i] = (short)(x0 - x + i);
        for (int i = 0; i < h; i++) rows[i] = (short)(y0 - y + i);
        var pal = Font.Image.Palette;
        Gfx.Blit(screen, new(_pixels, 8, false, 0, Width, false), new(pal)
        {
            Skip = 1, Background = Background ?? 0, Solid = Ink ?? 0, Alpha = (int)Math.Round(Math.Clamp(alpha, 0, 1) * 256),
            TilePalettes = pal.Length > 16 ? _tilePalette : null, TilePaletteStride = Width >> 3,
        }, x0, cols, y0, rows);
    }

}

/// <summary>A BG text layer's offset (jus_HwBgLayer +0x918 / +0x91C = BGxHOFS / BGxVOFS, written by FUN_0203D36C) and
/// its "set from the next text" flag +0x954 (set by the constructor 0x0203C0DC and when the layer is shown,
/// vfunc_23 0x0203C4BC; cleared by the first text drawn).</summary>
public sealed class TextLayerOffset
{
    public int X, Y;
    public bool Pending = true;
}

/// <summary>A text widget. The engine picks the drawer from the display or BG layer the node is created on (0x020A0DD0;
/// ALTextDS CreateDrawFunc 0x021C78EC): OBJ text ALTextDS_021d4b9c::vfunc_07 0x021C9D84 on a display (vfunc 0x74 and 0x78
/// return 0), 3D text 0x021C7A48 on 0x0203B404 (vfunc 0x74), else BG text 0x021C8510. All three put every glyph at the
/// node's world position + the glyph's own offset, so the node is the text's top-left corner. OBJ and 3D text sit on the
/// exact pixel (OBJ: truncated toward zero).
/// BG text (<see cref="TextLayer"/> set) goes into the layer's tile map: if the layer's flag is set, the layer offset
/// becomes (px &amp; 7, py &amp; 7) (FUN_0203D658); the bitmap goes to tile column trunc((offset.X + px) / 8) and row
/// trunc((offset.Y + py) / 8), so on screen its top-left is at column·8 − offset.X, row·8 − offset.Y.</summary>
public sealed class TextWidget(TextCanvas canvas) : Widget
{
    public TextCanvas Canvas => canvas;
    /// <summary>The BG layer a BG text is written to (null = OBJ or 3D text); widgets on one layer share its offset.</summary>
    public TextLayerOffset? TextLayer { get; set; }

    public override void Draw(IScreen screen)
    {
        var (x, y) = WorldPosition;
        int px = x / 4096, py = y / 4096;                                  // (v + (v >> 11 >>> 20)) >> 12: toward zero
        if (TextLayer is { } layer)
        {
            if (layer.Pending) { layer.Pending = false; layer.X = px & 7; layer.Y = py & 7; }
            px = (layer.X + px) / 8 * 8 - layer.X;                         // also toward zero
            py = (layer.Y + py) / 8 * 8 - layer.Y;
        }
        canvas.Draw(screen, px, py, Alpha / 4096.0);
    }
}
