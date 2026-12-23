using Jus.Game.Assets;

namespace Jus.Game.Engine;

/// <summary>
/// Native ALTextDS (ov12, vtable 0x021D4A2C): a 4bpp text bitmap that Shift-JIS strings are printed into
/// with an <see cref="AlftFont"/>, then drawn with one of the font image's palettes.
///
/// From the engine:
/// - Size (vfunc_34/35/36): width and height are rounded up to multiples of 8.
/// - Alignment (vfunc_33, +0xF8): 0 left, 1 right, 2 centre. Print (vfunc_26, 0x021C69F4) applies it once,
///   before the first character, from the width of the first line (vfunc_37): x = width − line (right) or
///   (width − line) / 2 (centre, unsigned), y unchanged.
/// - Print walks the string: lead bytes 0x80–0x9F / 0xE0–0xFF take two bytes (code = b0 &lt;&lt; 8 | b1);
///   '\n' (vfunc_29, 0x021C6B04) sets x = 0 and moves y down by the cell height; anything else goes to
///   <see cref="Put"/>.
/// - Put (vfunc_25, 0x021C8B18): ' ' advances half a cell, 0x8140 (ideographic space) a full cell; any other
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
/// Drawing: colour 0 is empty. In the engine's default mode (+0x172 = 0, vfunc_41 0x021C9758 switches it)
/// Put (0x021C8B18) writes a glyph's colour 0 as colour 1, and the palette upload FUN_021C8510 replaces
/// entry 1 of each 16-colour palette with the colour at +0x170 (set by FUN_021CA838 / FUN_021CA854; no
/// ALTextDS constructor sets it). No glyph in the ROM's fonts uses colour 1 itself. How that background
/// colour shows on screen is not read (unknown: no caller of FUN_021CA838/854 was traced and the BG/blend
/// setup of the text layer is not read); the port draws colour 1 as empty (to check in melonDS).
/// </summary>
public sealed class TextCanvas
{
    private readonly byte[] _pixels;
    private readonly byte[] _tilePalette;

    public AlftFont Font { get; set; }
    public int Width { get; }
    public int Height { get; }
    public int Alignment { get; set; }
    public int PaletteIndex { get; set; }
    public int CursorX { get; set; }
    public int CursorY { get; set; }

    /// <summary>An inline glyph placed by <see cref="Put"/>: the node registered for <paramref name="Code"/> at
    /// (<paramref name="X"/>, <paramref name="Y"/>) relative to the text node.</summary>
    public readonly record struct InlinePlacement(int Code, int X, int Y, object? Node);

    /// <summary>The inline glyphs placed since the last <see cref="Clear"/>, in print order.</summary>
    public List<InlinePlacement> Inline { get; } = [];

    public TextCanvas(AlftFont font, int width, int height)
    {
        Font = font;
        Width = (width + 7) & ~7;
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
        if (Alignment == 1) CursorX = Width - Font.MeasureLine(text);
        else if (Alignment == 2) CursorX = (int)((uint)(Width - Font.MeasureLine(text)) >> 1);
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

    public void NewLine()
    {
        CursorX = 0;
        CursorY += Font.CellHeight;
    }

    public void Put(int code)
    {
        int w = Font.CellWidth, h = Font.CellHeight;
        if (code == 0x20) { CursorX += w >> 1; return; }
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
        var px = screen.Pixels;
        var pal = Font.Image.Palette;
        int a = (int)Math.Round(Math.Clamp(alpha, 0, 1) * 256);
        for (int ty = 0; ty < Height; ty++)
        {
            int dy = y + ty;
            if (dy < Math.Max(0,top) || dy >= Math.Min(IScreen.Height,bottom)) continue;
            for (int tx = 0; tx < Width; tx++)
            {
                int dx = x + tx;
                if (dx < Math.Max(0,left) || dx >= Math.Min(IScreen.Width,right)) continue;
                int c = _pixels[ty * Width + tx];
                if (c <= 1) continue;
                int index = pal.Length > 16 ? (PaletteAt(tx, ty) + 1) * 16 + c : c;
                if (index >= pal.Length) continue;
                ref uint dst = ref px[dy * IScreen.Width + dx];
                uint colour = Ink ?? pal[index];
                dst = a >= 256 ? colour : Blend(colour, dst, a);
            }
        }
    }

    private static uint Blend(uint src, uint dst, int a)
    {
        uint Ch(int shift) => (uint)((((src >> shift) & 0xFF) * a + ((dst >> shift) & 0xFF) * (256 - a)) >> 8);
        return 0xFF000000 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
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

/// <summary>A text widget: ALTextDS_021d4a2c::vfunc_07 0x021C8510 (the text node made by FUN_02042BB4, registered as
/// the ov12 text factory 0x021D52A8 by FUN_02042BA0) writes its glyph tiles into a BG layer. The node's world position
/// is truncated toward zero to pixels (px, py); if the layer's flag is set, the layer offset becomes (px &amp; 7, py &amp; 7)
/// (FUN_0203D658). The bitmap goes to tile column trunc((offset.X + px) / 8) and row trunc((offset.Y + py) / 8), so on
/// screen its top-left is at column·8 − offset.X, row·8 − offset.Y. Without a shared <see cref="TextLayer"/> each widget
/// has its own.</summary>
public sealed class TextWidget(TextCanvas canvas) : Widget
{
    public TextCanvas Canvas => canvas;
    /// <summary>The BG layer the text is written to; widgets on one layer share its offset.</summary>
    public TextLayerOffset TextLayer { get; set; } = new();

    public override void Draw(IScreen screen)
    {
        var (x, y) = WorldPosition;
        int px = x / 4096, py = y / 4096;                                  // (v + (v >> 11 >>> 20)) >> 12: toward zero
        if (TextLayer.Pending) { TextLayer.Pending = false; TextLayer.X = px & 7; TextLayer.Y = py & 7; }
        int col = (TextLayer.X + px) / 8, row = (TextLayer.Y + py) / 8;          // also toward zero
        canvas.Draw(screen, col * 8 - TextLayer.X, row * 8 - TextLayer.Y, Alpha / 4096.0);
    }
}
