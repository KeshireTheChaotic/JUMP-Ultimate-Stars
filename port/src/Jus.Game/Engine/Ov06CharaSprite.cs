using Jus.Game.Assets;

namespace Jus.Game.Engine;

/// <summary>A battle character's 'SP01' sprite node: a DSTX bank (type 0x83, texture by resource id, e.g.
/// the FFL4 frames of chr/&lt;name&gt;c.aar) with an ALMT motion picking the cell. Like
/// <see cref="SpriteActor"/>, plus the whole-cell horizontal flip the battle needs: the facing set through
/// FUN_02083950 → FUN_0207506C → drawable vfunc 0x5C = FUN_02032E80 (+0x48 = flag). The OBJ writer
/// jus_TagSPD2::vfunc_07 0x0203F5C8 (unscaled path) places a part at x = node x − ((w/2 + part x)·(2·flip − 1)
/// + w/2), i.e. node x − part x − w when flipped, and sets OBJ h-flip = flag ^ part bit 4 (v-flip = +0x49 ^
/// bit 5; not used here). Motions advance with the AL time step (<see cref="SpriteMotionClock"/>,
/// FUN_0201BDEC).</summary>
public sealed class Ov06CharaSprite(DstxBank bank, AlmtMotionSet motions, int motionId)
{
    private SpriteMotion _motion = motions.Get(motionId);
    private int _frame;

    public DstxBank Bank => BankResolver?.Invoke(_motion.Id, _frame) ?? bank;
    /// <summary>The 'SP01' node's TextureID property (jus_Prop_TextureID::vfunc_09 0x0202507C binds the DSTX resource of
    /// the value) as a function of (motion, frame); null when the node keeps one bank. A null result keeps the bank.</summary>
    public Func<int, int, DstxBank?>? BankResolver { get; set; }
    public bool Flipped { get; set; }
    /// <summary>The vertical flip (+0x49, vfunc 0x60 = FUN_02032EC4): 0x0203F5C8 places a part at y − part y − h and
    /// sets OBJ v-flip = flag ^ part bit 5 (the same formula as x).</summary>
    public bool FlippedV { get; set; }
    public bool Visible { get; set; } = true;
    /// <summary>The node transform's angle (0x10000 = one turn) once FUN_02023738 gave the node the rotating transform
    /// (<see cref="Scenes.Ov06.BattleShotRotation"/>); null while it has none. Only the 3D writer (ITCM 0x01FF804C, linear
    /// textures) is translated here; the OBJ writer's affine path (0x0203F5C8) is in <see cref="SpriteActor.Rotation"/>.</summary>
    public int? Rotation { get; set; }
    /// <summary>0x020A0C4D: set by Battle_Add 0x0214CD20, cleared by FUN_0214DFFC. With it the rotated path of
    /// 0x01FF804C insets every part's texture coordinates by one texel and shifts them by half the matrix's row sums.</summary>
    public bool TexInset { get; set; }
    /// <summary>The node transform's scale (20.12; +0x34 / +0x38 of the transform FUN_02023580 installs, set by vfuncs
    /// 0x28 / 0x2C with flag 4), or null while the scale flag is clear. Only the 3D writer uses it: without rotation it
    /// writes MTX_SCALE = (sx·0x100, sy·0x100, 1.0) (ITCM 0x01FF82F0, each rounded toward zero through / 64 · 4) and
    /// emits the unrotated corners; with rotation the matrix is rotation × scale (0x0202A7C0).</summary>
    public int? ScaleX { get; set; }
    public int? ScaleY { get; set; }
    public int MotionId => _motion.Id;
    public int Cell => _motion.ValueAt(_frame);
    /// <summary>Drawable +0x4C, added to the cell (+0x4A) by the OBJ writer 0x0203F5C8 (FUN_02043C18 / FUN_02043C5C take
    /// +0x4A + +0x4C). Only the facing swap writes it (<see cref="SetFacing(bool, bool)"/>).</summary>
    public int CellOffset { get; set; }

    /// <summary>FUN_0207506C(CharaData, flip): with CharaData +0x8E (<paramref name="swap"/>, bit 0 of the character's
    /// table word, FUN_02074728 / FUN_02074CF4) the drawable's +0x4C becomes 0, or, when flipped, half the cell count of
    /// the drawable's bank (FUN_02032748 → bank +0x1C +4 = the DSTX cell count, FUN_02043678) through FUN_020750D0; then
    /// the flip (vfunc 0x5C).</summary>
    public void SetFacing(bool left, bool swap)
    {
        if (swap) CellOffset = left ? Bank.Cells.Count >> 1 : 0;
        Flipped = left;
    }
    public int Frame => _frame;

    public void SetMotion(int id)
    {
        _motion = motions.Get(id);
        _frame = 0;
    }

    public void Update() => _frame = SpriteMotionClock.Step(_motion, _frame);

    /// <summary>Set the motion time (vfunc 0xB8 / 0xBC, e.g. the note track's marker jump 0x0201F93C).</summary>
    public void SetFrame(int frame) => _frame = frame;

    /// <summary>Draw the current cell with its origin at screen (x, y). The parts are drawn in ascending order, the
    /// last part in front: the 2D writer jus_TagSPD2::vfunc_07 0x0203F5C8 takes OAM entries from the top down (display
    /// +0x4A4 decremented per part) and FUN_02041164 copies entry i to OAM slot i, so a later part has the lower OAM
    /// index; the 3D writer (ITCM 0x01FF804C) steps the depth per part the same way. (Corrected 2026-11-26: the parts
    /// were drawn in reverse.)</summary>
    public void Draw(IScreen screen, int x, int y)
    {
        if (!Visible) return;
        int cell = Cell + CellOffset;
        var bk = Bank;
        if (cell < 0 || cell >= bk.Cells.Count) return;
        var parts = bk.Cells[cell];
        var tex = bk.Texture;
        var px = screen.Pixels;
        // FFL4: the first part's u16 selects the frame; the parts' tiles follow each other in it
        // (FUN_0203F5C8 / FUN_0203F440)
        byte[]? frame = tex.IsFrames && parts.Length > 0 ? tex.Frame(parts[0].Tile) : null;
        var frameBase = frame is not null ? CharaFrameSlots.TileOffsets(parts) : new int[parts.Length];
        if ((Rotation is not null || ScaleX is not null) && frame is null && tex.IsLinear)
        {
            DrawTransformed(screen, x, y, parts, tex);
            return;
        }
        for (int k = 0; k < parts.Length; k++)
        {
            var part = parts[k];
            int code = part.Size & 0xF;
            if (code >= DstxBank.Sizes.Length) continue;
            var (w, h) = DstxBank.Sizes[code];
            bool hflip = ((part.Size & 0x10) != 0) ^ Flipped, vflip = ((part.Size & 0x20) != 0) ^ FlippedV;
            int left = Flipped ? x - part.X - w : x + part.X, top = FlippedV ? y - part.Y - h : y + part.Y;
            int tilesPerRow = w / 8;
            for (int py = 0; py < h; py++)
            {
                int dy = top + py;
                if ((uint)dy >= IScreen.Height) continue;
                int sy = vflip ? h - 1 - py : py;
                for (int pxl = 0; pxl < w; pxl++)
                {
                    int dx = left + pxl;
                    if ((uint)dx >= IScreen.Width) continue;
                    int sx = hflip ? w - 1 - pxl : pxl;
                    int c = frame is not null
                        ? FramePixel(frame, frameBase[k] + (sy >> 3) * tilesPerRow + (sx >> 3), sx & 7, sy & 7)
                        : tex.IsLinear
                        // 3D cells (ITCM 0x01FF804C): part flag 0x40 → TEXIMAGE_PARAM format 2 (4-colour) at width
                        // size + 1 (FUN_020660D0(…, 2, 1, w + 1, …)), palette base + palette·0x20 (FUN_0206609C(…, 2))
                        ? ((part.Size & 0x40) != 0
                            ? tex.PixelAt2Bpp((part.Tile & 31) * 8 + sx, (part.Tile >> 5) * 8 + sy)
                            : tex.PixelAt((part.Tile & 31) * 8 + sx, (part.Tile >> 5) * 8 + sy))
                        : tex.Pixel(part.Tile + (sy >> 3) * tilesPerRow + (sx >> 3), sx & 7, sy & 7);
                    if (c == 0) continue;
                    int index = tex.Is8Bpp ? c : part.Palette * 16 + c;
                    if (index < tex.Palette.Length) px[dy * IScreen.Width + dx] = tex.Palette[index];
                }
            }
        }
    }

    /// <summary>
    /// The rotated path of ITCM 0x01FF804C (node transform flag bit 1), and its scaled unrotated path. The matrix is the transform's vfunc 0x4C
    /// (0x0202A7C0 → FUN_02019F00): m = (cos, sin, −sin, cos) of the angle (FUN_02018EFC / FUN_02019F5C), times the
    /// scale when the scale flag is set. Per part, in ascending order:
    /// <list type="bullet">
    /// <item>The unrotated corners in 1/16 px: x = (1 − 2·flip)·part x·16 − flip·w·16 (as s16), y likewise with the
    /// vertical flip; each corner (lx, ly) goes to (lx·m0 + ly·m2, lx·m1 + ly·m3) / 0x1000 rounded toward zero (FUN_02018AC8
    /// on lx &lt;&lt; 12, then the sum's division), as s16.</item>
    /// <item>Texture coordinates in 1/0x1000 texel: s from (tile &amp; 31)·8 to + w, t from (tile &gt;&gt; 5)·8 to + h; a
    /// flip (node flag ^ part bit 4 / 5) runs them from the far edge − 0x800 back to the near edge − 0x800. With
    /// <see cref="TexInset"/> both ends move one texel inward and all shift by ±(m0 + m1) / 2 (s) and ±(m2 + m3) / 2 (t),
    /// negative when flipped (&gt;&gt; 1). TEXCOORD keeps s &gt;&gt; 8 (12.4, FUN_02066178).</item>
    /// <item>Corner order (left, top), (right, top), (right, bottom), (left, bottom) with (s0, t0), (s1, t0), (s1, t1),
    /// (s0, t1); colour 0 is transparent, the texture does not repeat (TEXIMAGE_PARAM repeat 0: clamped).</item>
    /// </list>
    /// The pixels are the port's rasterisation of that quad (two triangles, sampled at pixel centres, texel = floor): the
    /// game's data and arithmetic stop at the vertices and texture coordinates, the rest is the 3D hardware's.
    /// </summary>
    /// <remarks>Scale (<see cref="ScaleX"/>): with rotation, 0x0202A7C0 multiplies m0, m1 by sx and m2, m3 by sy
    /// (FUN_02018AC8, floor). Without rotation the writer takes its other path: the corners go out unrotated with
    /// MTX_SCALE (sx, sy) and no inset (the inset is in the rotated branch only); the port applies (sx, 0, 0, sy) to the
    /// corners the same way.</remarks>
    private void DrawTransformed(IScreen screen, int x, int y, SpritePart[] parts, DsigImage tex)
    {
        int m0, m1, m2, m3;
        bool rotated = Rotation is not null;
        if (Rotation is { } angle)
        {
            m0 = LinearInterpolator.CosAngle(angle); m1 = LinearInterpolator.SinAngle(angle); m2 = -m1; m3 = m0;
            if (ScaleX is { } rx && ScaleY is { } ry)
            {
                m0 = FxMul(m0, rx); m2 = FxMul(m2, ry); m1 = FxMul(m1, rx); m3 = FxMul(m3, ry);
            }
        }
        else
        {
            m0 = ScaleX ?? 0x1000; m3 = ScaleY ?? 0x1000; m1 = m2 = 0;
        }
        DrawQuads(screen, x, y, parts, tex, (m0, m1, m2, m3), rotated && TexInset, Flipped, FlippedV, null);
    }

    /// <summary>The parts of a cell as quads under the matrix <paramref name="m"/> (see <see cref="DrawTransformed"/>);
    /// <paramref name="shade"/> (texel, pixel below) gives the written pixel, null = the texel.</summary>
    internal static void DrawQuads(IScreen screen, int x, int y, SpritePart[] parts, DsigImage tex, (int, int, int, int) m,
        bool inset, bool flipped, bool flippedV, Func<uint, uint, uint>? shade)
    {
        var (m0, m1, m2, m3) = m;
        Span<(int X, int Y, int S, int T)> v = stackalloc (int, int, int, int)[4];
        for (int k = 0; k < parts.Length; k++)
        {
            var part = parts[k];
            int code = part.Size & 0xF;
            if (code >= DstxBank.Sizes.Length) continue;
            var (w, h) = DstxBank.Sizes[code];
            int fx = flipped ? 1 : 0, fy = flippedV ? 1 : 0;
            int lx0 = (short)((1 - 2 * fx) * part.X * 16 - fx * w * 16), ly0 = (short)((1 - 2 * fy) * part.Y * 16 - fy * h * 16);
            int lx1 = (short)(lx0 + w * 16), ly1 = (short)(ly0 + h * 16);
            bool hf = flipped ^ (part.Size & 0x10) != 0, vf = flippedV ^ (part.Size & 0x20) != 0;
            int sL = (part.Tile & 31) * 0x8000, sR = sL + w * 0x1000, tT = (part.Tile >> 5) * 0x8000, tB = tT + h * 0x1000;
            int s0 = hf ? sR - 0x800 : sL, s1 = hf ? sL - 0x800 : sR;
            int t0 = vf ? tB - 0x800 : tT, t1 = vf ? tT - 0x800 : tB;
            int ds = 0, dt = 0;
            if (inset)
            {
                if (!hf) { s0 += 0x1000; s1 -= 0x1000; ds = (m0 + m1) >> 1; }
                else { s0 -= 0x1000; s1 += 0x1000; ds = -(m0 + m1) >> 1; }
                if (!vf) { t0 += 0x1000; t1 -= 0x1000; dt = (m2 + m3) >> 1; }
                else { t0 -= 0x1000; t1 += 0x1000; dt = -(m2 + m3) >> 1; }
            }
            v[0] = (Rot(lx0, ly0, m0, m2), Rot(lx0, ly0, m1, m3), Tc(s0 + ds), Tc(t0 + dt));
            v[1] = (Rot(lx1, ly0, m0, m2), Rot(lx1, ly0, m1, m3), Tc(s1 + ds), Tc(t0 + dt));
            v[2] = (Rot(lx1, ly1, m0, m2), Rot(lx1, ly1, m1, m3), Tc(s1 + ds), Tc(t1 + dt));
            v[3] = (Rot(lx0, ly1, m0, m2), Rot(lx0, ly1, m1, m3), Tc(s0 + ds), Tc(t1 + dt));
            bool twoBpp = (part.Size & 0x40) != 0;
            int palBase = part.Palette * 16;
            Triangle(screen, x, y, v[0], v[1], v[2], tex, twoBpp, palBase, shade);
            Triangle(screen, x, y, v[0], v[2], v[3], tex, twoBpp, palBase, shade);
        }
    }

    private static int FxMul(int a, int b) => (int)((long)a * b >> 12);

    private static int Rot(int lx, int ly, int ma, int mb)
    {
        long sum = (long)lx * ma + (long)ly * mb;
        int si = (int)sum;
        return (short)((si + (int)((uint)(si >> 11) >> 20)) >> 12);
    }

    private static int Tc(int s) => (short)(s >> 8);

    /// <summary>One triangle of a rotated part: vertices in 1/16 px from the node origin (x, y), texture coordinates in
    /// 1/16 texel, interpolated barycentrically at pixel centres.</summary>
    private static void Triangle(IScreen screen, int ox, int oy, (int X, int Y, int S, int T) a, (int X, int Y, int S, int T) b,
        (int X, int Y, int S, int T) c, DsigImage tex, bool twoBpp, int palBase, Func<uint, uint, uint>? shade)
    {
        long area = (long)(b.X - a.X) * (c.Y - a.Y) - (long)(b.Y - a.Y) * (c.X - a.X);
        if (area == 0) return;
        int minX = Math.Min(a.X, Math.Min(b.X, c.X)), maxX = Math.Max(a.X, Math.Max(b.X, c.X));
        int minY = Math.Min(a.Y, Math.Min(b.Y, c.Y)), maxY = Math.Max(a.Y, Math.Max(b.Y, c.Y));
        int px0 = Math.Max(0, ox + (minX >> 4)), px1 = Math.Min(IScreen.Width - 1, ox + (maxX >> 4));
        int py0 = Math.Max(0, oy + (minY >> 4)), py1 = Math.Min(IScreen.Height - 1, oy + (maxY >> 4));
        int texW = twoBpp ? tex.Width * 2 : tex.Width, texH = tex.Height;
        var px = screen.Pixels;
        for (int sy = py0; sy <= py1; sy++)
        {
            int cy = (sy - oy) * 16 + 8;
            for (int sx = px0; sx <= px1; sx++)
            {
                int cx = (sx - ox) * 16 + 8;
                long wa = (long)(b.X - cx) * (c.Y - cy) - (long)(b.Y - cy) * (c.X - cx);
                long wb = (long)(c.X - cx) * (a.Y - cy) - (long)(c.Y - cy) * (a.X - cx);
                long wc = area - wa - wb;
                if (area > 0 ? wa < 0 || wb < 0 || wc < 0 : wa > 0 || wb > 0 || wc > 0) continue;
                double fa = (double)wa / area, fb = (double)wb / area, fc = 1 - fa - fb;
                int s = (int)Math.Floor((fa * a.S + fb * b.S + fc * c.S) / 16.0);
                int t = (int)Math.Floor((fa * a.T + fb * b.T + fc * c.T) / 16.0);
                s = Math.Clamp(s, 0, texW - 1);
                t = Math.Clamp(t, 0, texH - 1);
                int col = twoBpp ? tex.PixelAt2Bpp(s, t) : tex.PixelAt(s, t);
                if (col == 0) continue;
                int index = tex.Is8Bpp ? col : palBase + col;
                if (index >= tex.Palette.Length) continue;
                ref uint dst = ref px[sy * IScreen.Width + sx];
                dst = shade is null ? tex.Palette[index] : shade(tex.Palette[index], dst);
            }
        }
    }

    private static int FramePixel(byte[] frame, int tile, int x, int y)
    {
        int o = tile * 32 + y * 4 + (x >> 1);
        return o < frame.Length ? (frame[o] >> ((x & 1) * 4)) & 0xF : 0;
    }
}
