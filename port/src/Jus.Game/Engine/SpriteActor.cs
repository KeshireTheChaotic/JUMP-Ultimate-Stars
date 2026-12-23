using Jus.Game.Assets;

namespace Jus.Game.Engine;

/// <summary>Native stand-in for an AL sprite widget ('SP01', created by e.g. Title's FUN_02151238):
/// a DSTX bank drawn as DS OBJ pieces at an integer position, with an ALMT motion choosing the cell.
/// Motions advance one frame per display frame (their rate is 60) and hold at the end; <see cref="AtEnd"/>
/// reports that the current motion has reached its length (the widget's motion "end" query).</summary>
public sealed class SpriteActor(DstxBank bank, AlmtMotionSet motions, int motionId)
{
    private SpriteMotion _motion = motions.Get(motionId);
    private int _frame;

    public DstxBank Bank => bank;
    public int X { get; set; }
    public int Y { get; set; }
    public bool Visible { get; set; } = true;
    /// <summary>Uniform scale (the node scale set by FUN_020235dc), 1 = original size.</summary>
    public double Scale { get; set; } = 1.0;
    /// <summary>The node's own y scale (FUN_02023700); null = <see cref="Scale"/>.</summary>
    public double? ScaleY { get; set; }
    /// <summary>The node's "2DRot" (FUN_02023738), 0x10000 = one turn; null while the node has none. Tile textures are
    /// drawn by <see cref="DrawAffine"/>, linear ones by the rotated path of ITCM 0x01FF804C
    /// (<see cref="Ov06CharaSprite.DrawQuads"/>; its texture inset 0x020A0C4D is set in battle only).</summary>
    public int? Rotation { get; set; }
    /// <summary>Opacity 0..1 (widget vfunc 0xF8); below 1 the sprite is blended over what is drawn.</summary>
    public double Alpha { get; set; } = 1.0;
    /// <summary>The vertex colour of a 3D sprite (widget vfunc 0x104 = FUN_02023BD8), BGR555; it multiplies the texture as the
    /// 3D engine does. 0x7FFF = unchanged.</summary>
    public ushort Colour { get; set; } = 0x7FFF;
    public int MotionId => _motion.Id;
    /// <summary>When set, this cell is drawn instead of the motion's (engine code that picks cells directly).</summary>
    public int? FixedCell { get; set; }
    public int Cell => FixedCell ?? _motion.ValueAt(_frame);
    public bool AtEnd => _frame >= _motion.Length;
    /// <summary>The motion's "ended" flag (+0x28: vfunc 0x68 reads it, vfunc 0x70 sets it, vfunc 0x6C clears
    /// it). FUN_0201BDEC sets it when a non-looping motion's time passes its length; a looping motion never
    /// ends.</summary>
    public bool Ended { get; private set; }
    /// <summary>vfunc 0xA8 = 0x0204B00C: the loop flag (+0x32 bit 1).</summary>
    public bool Looping => _motion.Loop;

    /// <summary>Whether the bank's motion set has <paramref name="id"/> (FUN_02023924 fails otherwise).</summary>
    public bool HasMotion(int id) => motions.Motions.Any(m => m.Id == id);

    /// <summary>FUN_02023894(widget, id, 0) + play: time 0, ended flag cleared.</summary>
    public void SetMotion(int id)
    {
        _motion = motions.Get(id);
        _frame = 0;
        Ended = false;
    }

    /// <summary>The motion part of FUN_021B7170: if it has not ended, end it (vfunc 0x70) and set the time to
    /// its length (vfunc 0xB8 with vfunc 0x98 &lt;&lt; 12).</summary>
    public void JumpToEnd()
    {
        if (Ended) return;
        Ended = true;
        _frame = _motion.Length;
    }

    /// <summary>Advance one frame: the motion time step FUN_0201BDEC (time +0x38 += speed +0x34, here one
    /// frame). A motion without the ALMT loop flag (record +7 bit 0 → +0x32 bit 1, set in
    /// jus_Class_0209cac0::vfunc_53 0x0201F11C) holds at its length once the time passes it (vfunc 0x70,
    /// time = length · 0x1000; Title's 0x710001 is a 4-frame white flash that settles on the normal logo);
    /// a looping one subtracts the length as soon as the time reaches it (FUN_02013A3C: time ≥ length).</summary>
    public void Update()
    {
        if (!_motion.Loop && _frame + 1 > _motion.Length) Ended = true;        // vfunc 0x70
        _frame = SpriteMotionClock.Step(_motion, _frame);
    }

    /// <summary>Draw the current cell, scaled around the actor's origin. Earlier parts have higher OBJ
    /// priority, so they are drawn last.</summary>
    public void Draw(IScreen screen)=>DrawClipped(screen,0,0,IScreen.Width,IScreen.Height);

    /// <summary>Render OBJ pixels only inside the native list window (exclusive right/bottom).</summary>
    public void DrawClipped(IScreen screen,int left,int top,int right,int bottom)
    {
        if (!Visible || Scale <= 0 || ScaleY <= 0 || Alpha <= 0) return;
        int cell = Cell;
        if (cell < 0 || cell >= bank.Cells.Count) return;
        var parts = bank.Cells[cell];
        var tex = bank.Texture;
        var px = screen.Pixels;
        if (Rotation is { } angle && (angle & 0xFFFF) != 0 && !tex.IsLinear && !tex.IsFrames)
        {
            DrawAffine(px, parts, tex, angle);
            return;
        }
        double s = Scale, sv = ScaleY ?? s;
        int a = (int)Math.Round(Math.Clamp(Alpha, 0, 1) * 256);
        if (Rotation is { } turn && (turn & 0xFFFF) != 0 && tex.IsLinear)
        {
            // 0x0202A7C0: rotation x scale, m0 and m1 by sx, m2 and m3 by sy (FUN_02018AC8, floor)
            int sx = (int)Math.Round(s * 0x1000), sy = (int)Math.Round(sv * 0x1000);
            int cos = LinearInterpolator.CosAngle(turn), sin = LinearInterpolator.SinAngle(turn);
            static int Mul(int p, int q) => (int)((long)p * q >> 12);
            Ov06CharaSprite.DrawQuads(screen, X, Y, parts, tex, (Mul(cos, sx), Mul(sin, sx), Mul(-sin, sy), Mul(cos, sy)),
                false, false, false, (texel, dst) =>
                {
                    if (Colour != 0x7FFF) texel = Modulate(texel);
                    return a >= 256 ? texel : Blend(texel, dst, a);
                });
            return;
        }
        // FFL4 (format 0x40): the first part's u16 is the frame; the parts' 4bpp tiles follow each other
        // in that frame (FUN_0203F5C8 / FUN_0203F440)
        byte[]? frame = tex.IsFrames && parts.Length > 0 ? tex.Frame(parts[0].Tile) : null;
        var frameBase = frame is not null ? CharaFrameSlots.TileOffsets(parts) : new int[parts.Length];
        // part order, the last part in front for both kinds:
        // - OBJ cells (jus_TagSPD2::vfunc_07 0x0203F5C8) write their parts in ascending order into top-down OAM
        //   entries (FUN_02041164 uploads entry i to slot i), so a later part has a lower OAM index;
        // - 3D cells (jus_TagSPD3, ITCM 0x01FF804C) translate the node by z = display +0x4BC << 8 (MTX_TRANS at
        //   0x01FF82B8..C8), emit the parts in ascending order with MTX_TRANS z += 0x100 after each (FUN_020661C4),
        //   and add the part count to +0x4BC, so z grows along the draw walk; that walk draws the highest DrawPrio
        //   (the back) first (FUN_02031EAC), so a larger z is further front.
        for (int k = 0; k < parts.Length; k++)
        {
            var part = parts[k];
            // linear (3D, jus_TagSPD3) textures: size byte = size code | 0x10 h-flip | 0x20 v-flip |
            // 0x40 4-colour (2bpp) at double width; the tile is (column = bits 0–4, row = bits 5+) in 8 px
            bool linear = tex.IsLinear;
            int code = part.Size & 0xF;
            if (code >= DstxBank.Sizes.Length) continue;
            bool hflip = (part.Size & 0x10) != 0, vflip = (part.Size & 0x20) != 0;
            bool twoBpp = linear && (part.Size & 0x40) != 0;
            var (w, h) = DstxBank.Sizes[code];
            int tilesPerRow = w / 8;
            int u0 = (part.Tile & 31) * 8, v0 = (part.Tile >> 5) * 8;
            // destination rectangle of this part
            int x0 = (int)Math.Floor(X + part.X * s), y0 = (int)Math.Floor(Y + part.Y * sv);
            int x1 = (int)Math.Ceiling(X + (part.X + w) * s), y1 = (int)Math.Ceiling(Y + (part.Y + h) * sv);
            for (int dy = Math.Max(Math.Max(0,top), y0); dy < Math.Min(Math.Min(IScreen.Height,bottom), y1); dy++)
            {
                int y = (int)Math.Floor((dy + 0.5 - Y) / sv) - part.Y;
                if (y < 0 || y >= h) continue;
                for (int dx = Math.Max(Math.Max(0,left), x0); dx < Math.Min(Math.Min(IScreen.Width,right), x1); dx++)
                {
                    int x = (int)Math.Floor((dx + 0.5 - X) / s) - part.X;
                    if (x < 0 || x >= w) continue;
                    // OBJ textures use 1D tile mapping; linear textures are a 2D region at (u0, v0)
                    int sx = hflip ? w - 1 - x : x, sy = vflip ? h - 1 - y : y;
                    int c = frame is not null
                        ? FramePixel(frame, frameBase[k] + (sy >> 3) * tilesPerRow + (sx >> 3), sx & 7, sy & 7)
                        : linear
                        ? (twoBpp ? tex.PixelAt2Bpp(u0 + sx, v0 + sy) : tex.PixelAt(u0 + sx, v0 + sy))
                        : tex.Pixel(part.Tile + (sy >> 3) * tilesPerRow + (sx >> 3), sx & 7, sy & 7);
                    if (c == 0) continue;
                    int index = tex.Is8Bpp ? c : part.Palette * 16 + c;
                    if (index >= tex.Palette.Length) continue;
                    ref uint dst = ref px[dy * IScreen.Width + dx];
                    uint texel = Colour == 0x7FFF ? tex.Palette[index] : Modulate(tex.Palette[index]);
                    dst = a >= 256 ? texel : Blend(texel, dst, a);
                }
            }
        }
    }

    /// <summary>The affine path of jus_TagSPD2::vfunc_07 0x0203F5C8: the node matrix {cos, sin, -sin, cos} goes to an OAM
    /// parameter group as PA..PD in 8.8 (FUN_0204121C), each part's centre is turned about the node (20.12, rounded down) and
    /// the part is shown at double size (attribute 0 bits 8 and 9). The scale is not combined with it here.</summary>
    private void DrawAffine(Span<uint> px, SpritePart[] parts, DsigImage tex, int angle)
    {
        int m0 = LinearInterpolator.CosAngle(angle), m1 = LinearInterpolator.SinAngle(angle), m2 = -m1, m3 = m0;
        foreach (var part in parts)
        {
            int code = part.Size & 0xF;
            if (code >= DstxBank.Sizes.Length) continue;
            var (w, h) = DstxBank.Sizes[code];
            int cx = part.X + w / 2, cy = part.Y + h / 2;
            int left = X + (cx * m0 >> 12) + (cy * m2 >> 12) - w, top = Y + (cy * m3 >> 12) + (cx * m1 >> 12) - h;
            for (int dy = Math.Max(0, top); dy < Math.Min(IScreen.Height, top + 2 * h); dy++)
                for (int dx = Math.Max(0, left); dx < Math.Min(IScreen.Width, left + 2 * w); dx++)
                {
                    int rx = dx - left - w, ry = dy - top - h;
                    int x = ((m0 >> 4) * rx + (m1 >> 4) * ry >> 8) + w / 2, y = ((m2 >> 4) * rx + (m3 >> 4) * ry >> 8) + h / 2;
                    if ((uint)x >= w || (uint)y >= h) continue;
                    int c = tex.Pixel(part.Tile + (y >> 3) * (w / 8) + (x >> 3), x & 7, y & 7);
                    int index = tex.Is8Bpp ? c : part.Palette * 16 + c;
                    if (c != 0 && index < tex.Palette.Length) px[dy * IScreen.Width + dx] = tex.Palette[index];
                }
        }
    }

    private static int FramePixel(byte[] frame, int tile, int x, int y)
    {
        int o = tile * 32 + y * 4 + (x >> 1);
        return o < frame.Length ? (frame[o] >> ((x & 1) * 4)) & 0xF : 0;
    }

    /// <summary>((T + 1) · (V + 1) − 1) / 64 on 6-bit channels.</summary>
    private uint Modulate(uint texel)
    {
        static int Six(int c) => c == 0 ? 0 : c * 2 + 1;
        uint Ch(int shift, int vertex)
        {
            uint c = (uint)((Six((int)(texel >> shift + 3 & 0x1F)) + 1) * (Six(vertex & 0x1F) + 1) - 1 >> 7);
            return c << 3 | c >> 2;
        }
        return 0xFF000000 | Ch(16, Colour) << 16 | Ch(8, Colour >> 5) << 8 | Ch(0, Colour >> 10);
    }

    private static uint Blend(uint src, uint dst, int a)
    {
        uint Ch(int shift) => (uint)((((src >> shift) & 0xFF) * a + ((dst >> shift) & 0xFF) * (256 - a)) >> 8);
        return 0xFF000000 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }
}

/// <summary>Where the parts of an FFL4 / NFB4 / NFC4 frame lie in that frame (jus_TagSPD2::vfunc_07 0x0203F5C8): the frame is
/// uploaded once (FUN_0203F440) and each part's OAM tile is r11 &gt;&gt; 6, r11 advancing by the part's tiles · 0x20 rounded up
/// to 0x40, so every part starts on a 64-byte slot (an 8x8 part takes two tiles).</summary>
public static class CharaFrameSlots
{
    /// <summary>The first 32-byte tile of each part in the frame.</summary>
    public static int[] TileOffsets(IReadOnlyList<SpritePart> parts)
    {
        var r = new int[parts.Count];
        for (int k = 1; k < parts.Count; k++)
        {
            var (pw, ph) = DstxBank.Sizes[Math.Min(parts[k - 1].Size & 0xF, DstxBank.Sizes.Length - 1)];
            r[k] = r[k - 1] + ((pw * ph / 64 * 0x20 + 0x3F) >> 6 << 1);
        }
        return r;
    }
}

/// <summary>The AL motion time step FUN_0201BDEC for a forward motion at one frame per step.</summary>
public static class SpriteMotionClock
{
    /// <summary>Non-looping (+0x32 bit 1 clear): time += 1; past the length it is clamped to the length
    /// (vfunc 0x70 = end). Looping: time += 1; when time ≥ length (FUN_02013A3C) time −= length.</summary>
    public static int Step(SpriteMotion motion, int frame)
    {
        frame++;
        if (motion.Loop)
        {
            if (motion.Length > 0 && frame >= motion.Length) frame -= motion.Length;
        }
        else if (frame > motion.Length) frame = motion.Length;
        return frame;
    }
}
