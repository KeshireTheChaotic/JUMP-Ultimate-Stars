using Jus.Game.Assets;

namespace Jus.Game.Engine;

/// <summary>Native stand-in for an AL sprite widget ('SP01', created by e.g. Title's FUN_02151238):
/// a DSTX bank drawn as DS OBJ pieces at an integer position, with an ALMT motion choosing the cell.
/// Motions advance one frame per display frame (their rate is 60) and hold at the end; <see cref="AtEnd"/>
/// reports that the current motion has reached its length (the widget's motion "end" query).</summary>
public sealed class SpriteActor(DstxBank bank, AlmtMotionSet motions, int motionId)
{
    private SpriteMotion _motion = motions.Get(motionId);
    private SpriteMotionTime _time;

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
    /// <summary>The motion task 0x0201C118 (after the logic of the frame) evaluates first and advances then, so the picture is the one
    /// of the time before the step. That is so where the port steps the motions after everything that may start one, as the battle
    /// does. A scene that steps them before its logic shows a motion started afterwards at time 0 in the same frame and at 1 in the
    /// next: the same picture with the time after the step (both compared in melonDS, 2026-12-31).</summary>
    public bool StepsLast { get; set; }
    public int Cell => FixedCell ?? _motion.ValueAt(StepsLast ? _time.Shown : _time.Frame);
    public bool AtEnd => _time.Frame >= _motion.Length;
    /// <summary>The motion's "ended" flag (+0x28: vfunc 0x68 reads it, vfunc 0x70 sets it, vfunc 0x6C clears
    /// it). FUN_0201BDEC sets it when a non-looping motion's time passes its length; a looping motion never
    /// ends.</summary>
    public bool Ended => _time.Ended;
    /// <summary>vfunc 0xA8 = 0x0204B00C: the loop flag (+0x32 bit 1).</summary>
    public bool Looping => _motion.Loop;

    /// <summary>Whether the bank's motion set has <paramref name="id"/> (FUN_02023924 fails otherwise).</summary>
    public bool HasMotion(int id) => motions.Motions.Any(m => m.Id == id);

    /// <summary>FUN_02023894(widget, id, 0) + play: time 0, ended flag cleared.</summary>
    public void SetMotion(int id)
    {
        _motion = motions.Get(id);
        _time = default;
    }

    /// <summary>The motion part of FUN_021B7170: if it has not ended, end it (vfunc 0x70) and set the time to
    /// its length (vfunc 0xB8 with vfunc 0x98 &lt;&lt; 12).</summary>
    public void JumpToEnd()
    {
        if (Ended) return;
        _time.Ended = true;
        _time.Set(_motion.Length);
    }

    /// <summary>One motion step (<see cref="SpriteMotionTime.Step"/>); Title's 0x710001 is a 4-frame white flash that
    /// settles on the normal logo.</summary>
    public void Update() => _time.Step(_motion, _motion.Loop);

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
        if (Rotation is { } angle && (angle & 0xFFFF) != 0 && !tex.IsLinear && !tex.IsFrames)
        {
            DrawAffine(screen, parts, tex, angle);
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
                false, false, false, Colour, a);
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
        Span<short> columns = stackalloc short[IScreen.Width], lines = stackalloc short[IScreen.Height];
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
            if (linear)
            {
                // a 3D sprite: corners and texture positions as the 3D engine has them
                int sx = (int)Math.Round(s * 0x1000), sy = (int)Math.Round(sv * 0x1000);
                int l = FlatPolygon.Column(X, part.X, sx), t = FlatPolygon.Line(Y, part.Y, sy);
                int r = FlatPolygon.Column(X, part.X + w, sx), b = FlatPolygon.Bottom(t, Y, part.Y + h, sy);
                int l0 = Math.Max(l, Math.Max(0, left)), t0 = Math.Max(t, Math.Max(0, top));
                int r1 = Math.Min(r, Math.Min(IScreen.Width, right)), b1 = Math.Min(b, Math.Min(IScreen.Height, bottom));
                if (l0 >= r1 || t0 >= b1) continue;
                var across = columns[..(r1 - l0)];
                var down = lines[..(b1 - t0)];
                FlatPolygon.Texels(across, l0 - l, r - l, hflip ? w * 16 - 8 : 0, hflip ? -8 : w * 16);
                FlatPolygon.Texels(down, t0 - t, b - t, vflip ? h * 16 - 8 : 0, vflip ? -8 : h * 16);
                var picture = tex.LinearTexels(twoBpp);
                Region(across, u0, picture.Stride);
                Region(down, v0, tex.Height);
                Gfx.Blit(screen, picture, new(tex.Palette, tex.Is8Bpp ? 0 : part.Palette * 16) { Colour = Colour, Alpha = a }, l0, across, t0, down);
                continue;
            }
            // destination rectangle of this part
            int x0 = Math.Max(Math.Max(0, left), (int)Math.Floor(X + part.X * s)), y0 = Math.Max(Math.Max(0, top), (int)Math.Floor(Y + part.Y * sv));
            int x1 = Math.Min(Math.Min(IScreen.Width, right), (int)Math.Ceiling(X + (part.X + w) * s));
            int y1 = Math.Min(Math.Min(IScreen.Height, bottom), (int)Math.Ceiling(Y + (part.Y + h) * sv));
            if (x0 >= x1 || y0 >= y1) continue;
            var cols = columns[..(x1 - x0)];
            var rows = lines[..(y1 - y0)];
            for (int i = 0; i < cols.Length; i++)
            {
                int x = (int)Math.Floor((x0 + i + 0.5 - X) / s) - part.X;
                cols[i] = (short)(x < 0 || x >= w ? -1 : hflip ? w - 1 - x : x);
            }
            for (int i = 0; i < rows.Length; i++)
            {
                int y = (int)Math.Floor((y0 + i + 0.5 - Y) / sv) - part.Y;
                rows[i] = (short)(y < 0 || y >= h ? -1 : vflip ? h - 1 - y : y);
            }
            // OBJ textures use 1D tile mapping
            var texels = frame is not null ? new Texels(frame, 4, true, frameBase[k] * 64, tilesPerRow, true) : tex.TileTexels(part.Tile, tilesPerRow);
            Gfx.Blit(screen, texels, new(tex.Palette, tex.Is8Bpp ? 0 : part.Palette * 16) { Colour = Colour, Alpha = a }, x0, cols, y0, rows);
        }
    }

    /// <summary>Texture positions of a part that starts at <paramref name="at"/>; past the texture there is nothing.</summary>
    internal static void Region(Span<short> table, int at, int size)
    {
        foreach (ref short t in table)
            if (t >= 0) t = (short)(at + t < size ? at + t : -1);
    }

    /// <summary>The affine path of jus_TagSPD2::vfunc_07 0x0203F5C8: the node matrix {cos, sin, -sin, cos} goes to an OAM
    /// parameter group as PA..PD in 8.8 (FUN_0204121C), each part's centre is turned about the node (20.12, rounded down) and
    /// the part is shown at double size (attribute 0 bits 8 and 9). The scale is not combined with it here.</summary>
    private void DrawAffine(IScreen screen, SpritePart[] parts, DsigImage tex, int angle)
    {
        int m0 = LinearInterpolator.CosAngle(angle), m1 = LinearInterpolator.SinAngle(angle), m2 = -m1, m3 = m0;
        foreach (var part in parts)
        {
            int code = part.Size & 0xF;
            if (code >= DstxBank.Sizes.Length) continue;
            var (w, h) = DstxBank.Sizes[code];
            int cx = part.X + w / 2, cy = part.Y + h / 2;
            int left = X + (cx * m0 >> 12) + (cy * m2 >> 12) - w, top = Y + (cy * m3 >> 12) + (cx * m1 >> 12) - h;
            // pixel (dx, dy) of the double-size square shows texel (m·(dx − w, dy − h) >> 8) + the part's middle
            Gfx.BlitAffine(screen, tex.TileTexels(part.Tile, w / 8), new(tex.Palette, tex.Is8Bpp ? 0 : part.Palette * 16),
                left, top, left + 2 * w, top + 2 * h, w / 2 * 0x100 - (m0 >> 4) * w - (m1 >> 4) * h, h / 2 * 0x100 - (m2 >> 4) * w - (m3 >> 4) * h,
                m0 >> 4, m1 >> 4, m2 >> 4, m3 >> 4, w, h);
        }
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

/// <summary>
/// The time of a motion controller bound to an ALMT motion (jus_Class_0209cac0), at one frame per step. Read from the
/// code 2026-12-29:
/// <list type="bullet">
/// <item>The motion task 0x0201C118 first evaluates the tracks at the current time (vfunc 0xCC), then steps, so what is
/// drawn is the value of the time before the step (<see cref="Shown"/>).</item>
/// <item>Step 0x0201BDEC: a looping motion (+0x32 bit 1) subtracts its length as soon as the time reaches it (FUN_02013A3C), and
/// the time before becomes the same. Another one ends (vfunc 0x70, flag +0x28) and holds when the time would pass its
/// length, so the flag comes one step after the last frame was reached.</item>
/// <item>Then 0x0201F7EC: a time that comes into a marker FF8n, from another marker (+0x2E), goes back to FF0n (vfunc 0xEC),
/// clears the end flag and evaluates again. Bit 2 of +0x32 (vfunc 0x100) lets one such marker pass.</item>
/// </list></summary>
public struct SpriteMotionTime
{
    /// <summary>+0x38 and +0x3C, the time now and before the last step (in frames).</summary>
    public int Frame { get; private set; }
    public int Previous { get; private set; }
    /// <summary>The time of the last evaluation.</summary>
    public int Shown { get; private set; }
    /// <summary>+0x28 (vfunc 0x68 reads it, 0x70 sets it, 0x6C clears it): the motion's task sleeps. FUN_020123D8 takes it off the run
    /// list (FUN_0201199C) or puts it back, so the time stands still until the flag is cleared or another motion starts. The end of
    /// a motion sets it, and so does battle state 0x12 for a frozen character (0x0215B0EC).</summary>
    public bool Ended { get; set; }
    /// <summary>+0x32 bit 2.</summary>
    public bool PassMarker { get; set; }
    /// <summary>The last step went back to a marker FF0n.</summary>
    public bool LoopJumped { get; private set; }

    /// <summary>vfunc 0xB8 (0x0201F9B8: the time before too) / 0xBC (0x0201BFF0: only the time); both evaluate at once.
    /// The time the motion already has changes nothing: no evaluation, and the time before stays (false).</summary>
    public bool Set(int frame, bool currentOnly = false)
    {
        if (Frame == frame) return false;
        Frame = Shown = frame;
        if (!currentOnly) Previous = frame;
        return true;
    }

    public void Step(SpriteMotion motion, bool loop)
    {
        LoopJumped = false;
        if (Ended) return;
        Previous = Shown = Frame;
        Frame++;
        if (loop)
        {
            if (motion.Length > 0 && Frame >= motion.Length) Previous = Frame -= motion.Length;
        }
        else if (Frame > motion.Length)
        {
            Frame = motion.Length;
            Ended = true;
        }
        if (motion.Markers.Count == 0) return;
        int marker = motion.Markers[motion.MarkerIndex(Frame)].Value;
        if ((marker & 0xFFF0) != 0xFF80 || marker == motion.Markers[motion.MarkerIndex(Shown)].Value) return;
        if (PassMarker) { PassMarker = false; return; }
        Ended = false;
        LoopJumped = true;
        foreach (var (at, value) in motion.Markers)
            if (value == (marker & 0xF | 0xFF00)) { Set(at); break; }
    }

    /// <summary>vfunc 0xFC = 0x0201C06C: go to the next marker FF8n after the one the time is in (vfunc 0xF4), so that the
    /// motion leaves its loop. Without one nothing happens.</summary>
    public bool NextMarker(SpriteMotion motion)
    {
        for (int i = motion.MarkerIndex(Frame) + 1; i > 0 && i < motion.Markers.Count; i++)
            if ((motion.Markers[i].Value & 0xFFF0) == 0xFF80) return Set(motion.Markers[i].Frame);
        return false;
    }
}
