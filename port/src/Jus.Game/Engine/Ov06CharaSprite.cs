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
    public int MotionId => _motion.Id;
    public int Cell => _motion.ValueAt(_frame);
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
        int cell = Cell;
        var bk = Bank;
        if (cell < 0 || cell >= bk.Cells.Count) return;
        var parts = bk.Cells[cell];
        var tex = bk.Texture;
        var px = screen.Pixels;
        // FFL4: the first part's u16 selects the frame; the parts' tiles follow each other in it
        // (FUN_0203F5C8 / FUN_0203F440)
        byte[]? frame = tex.IsFrames && parts.Length > 0 ? tex.Frame(parts[0].Tile) : null;
        var frameBase = frame is not null ? CharaFrameSlots.TileOffsets(parts) : new int[parts.Length];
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

    private static int FramePixel(byte[] frame, int tile, int x, int y)
    {
        int o = tile * 32 + y * 4 + (x >> 1);
        return o < frame.Length ? (frame[o] >> ((x & 1) * 4)) & 0xF : 0;
    }
}
