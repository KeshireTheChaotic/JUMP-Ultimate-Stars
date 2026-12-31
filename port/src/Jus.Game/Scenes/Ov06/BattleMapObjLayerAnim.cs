using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// One animation record of a stage BG layer (stage/&lt;name&gt;.bin layer record, from +0xC; read by
/// BattleMapBG_Create main 0x02083FCC, the <c>BattleMapBG_SetAnime</c> / <c>_SetPriority</c> parts, runtime
/// 0x1C bytes per record at BG work +0x44 + layer·8). Every record starts with a u32 kind; the record
/// sizes are 12 (kinds 0, 1), 12 + n·8 (2), 20 (3), 8 + n·4 (4), 12 + n·4 (5) bytes.
/// </summary>
public sealed class BattleLayerAnimRecord
{
    public int Kind { get; }
    public int Offset { get; }
    public int Size { get; }
    private readonly byte[] _d;

    public BattleLayerAnimRecord(byte[] d, int o)
    {
        _d = d;
        Offset = o;
        Kind = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o));
        Size = Kind switch
        {
            0 or 1 => 12,
            2 => 12 + d[o + 10] * 8,
            3 => 20,
            4 => 8 + d[o + 4] * 4,
            5 => 12 + d[o + 8] * 4,
            _ => throw new InvalidDataException($"stage layer animation kind {Kind}"),
        };
    }

    public byte U8(int at) => _d[Offset + at];
    public short S16(int at) => BinaryPrimitives.ReadInt16LittleEndian(_d.AsSpan(Offset + at));
    public ushort U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(_d.AsSpan(Offset + at));
    public int S32(int at) => BinaryPrimitives.ReadInt32LittleEndian(_d.AsSpan(Offset + at));

    /// <summary>All animation records of the three layers of a stage .bin (header +0 → layer records).</summary>
    public static List<BattleLayerAnimRecord>[] ReadAll(byte[] bin)
    {
        var res = new List<BattleLayerAnimRecord>[3];
        int o = BinaryPrimitives.ReadInt32LittleEndian(bin);
        for (int i = 0; i < 3; i++)
        {
            res[i] = [];
            int p = o + 12;
            for (int j = 0; j < bin[o + 10]; j++)
            {
                var r = new BattleLayerAnimRecord(bin, p);
                res[i].Add(r);
                p += r.Size;
            }
            o += BinaryPrimitives.ReadUInt16LittleEndian(bin.AsSpan(o + 4));
        }
        return res;
    }
}

/// <summary>
/// A line split of a layer (FUN_02047AA0, an entry of the layer map's +0x98 list: +0 line, +4 x, +8 y,
/// 20.12), applied per line by <see cref="BattleStageLayerView"/>.
/// </summary>
public sealed class BattleLayerSplit
{
    public int Line;
    public int X, Y;
}

/// <summary>
/// The animations of the three stage BG layers (BattleMapBG_Create 0x02083FCC):
/// <list type="bullet">
/// <item>0: CommonPaletteAnime_Create(layer palette, start = +0xA low byte, 1, kind 3, 0x8A), +0x16 = s16
/// +8 (target colour), +0x18 = (u8) u32 +4 (steps), +0x19 = 1: one colour pulsing toward another.</item>
/// <item>1: CommonPaletteAnime_Create(palette, +6 low byte, +8 low byte, +0xB bit 0 (kind 0 or 1: rotate),
/// 0x8A), +0x17 = (u8) +4 (period), +0x16 = (u8) +0xA (step).</item>
/// <item>2: a scrolling band (task FUN_02085034, priority 0x8A000): split at line +8·8 with x = +4, y = +6
/// + line; n = +0xA steps of {s16 dx, s16 dy, u16 frames, u16} from +0xC: x/y += dx/dy (20.12) per frame;
/// with n == 1 it scrolls forever, else after frames+1 frames the next step, and after the last step the
/// position resets.</item>
/// <item>3: a parallax band (task FUN_020850EC, priority 0x9A000): split at line +6 + 1; {x0, y0, x1, y1,
/// ox0, oy0, ox1, oy1} s16 from +4: the camera position against the layer's (node A) position picks the
/// split offset, clamped at the ends and interpolated between (FX_Mul 0x020852F4, then the runtime divide).</item>
/// <item>4: priority bands (task FUN_02085314, vblank FUN_020854A4): +4 n, +5 the default priority,
/// n × {u16 line, u8 priority, u8} from +8. A line above the screen sets the layer priority for the frame;
/// a line on screen (0 &lt; line ≤ 0xC0) starts an H-blank change of BG2CNT (layer 2) or BG3CNT (others)
/// priority bits at that screen line (FUN_02042460 / 0208546C / 02085488).</item>
/// <item>5: an animated cell (task FUN_020854C4, priority 0x8A000): a sprite from the layer's own image
/// bank at (+4, +6), first cell +0xE (frame 0's); n = +8 frames of {u16 frames, u8 cell, u8} from +0xC; +9 player
/// filter (≠ −1: shown only while min(+9, count − 1) is the local player's team, work +0x4C + local·4).</item>
/// </list>
/// Kinds 2, 3 and 4 of layer 3 (index 2) are skipped when FUN_02086BD4 is true (0x020AFEB8 or a wireless
/// battle).
/// </summary>
public sealed class BattleMapLayerAnims
{
    public sealed class Anim
    {
        public required BattleLayerAnimRecord Record { get; init; }
        public required int Layer { get; init; }
        public PaletteAnimation? Palette;
        public BattleLayerSplit? Split;
        public byte Step;              // +0x15
        public ushort Counter;         // +0x16
        public bool Paused;            // FUN_02084CB8 (task asleep) / FUN_02084D0C
        /// <summary>Kind 4: the priority for the top of the screen this frame (+0x18) and the on-screen
        /// changes (screen line, priority).</summary>
        public byte Priority;
        public readonly List<(int Line, byte Priority)> PriorityLines = [];
        /// <summary>Kind 5: current cell and visibility.</summary>
        public int Cell;
        public bool Visible = true;
    }

    private readonly List<Anim>[] _anims = [[], [], []];
    private readonly (int X, int Y)[] _layerPos = new (int, int)[3];

    public IReadOnlyList<Anim> Layer(int i) => _anims[i];

    /// <param name="bin">The stage .bin.</param>
    /// <param name="images">Each layer's image (the palette the palette kinds animate); null = none.</param>
    /// <param name="skipLayer3Tasks">FUN_02086BD4().</param>
    public BattleMapLayerAnims(byte[] bin, IReadOnlyList<DsigImage?> images, bool skipLayer3Tasks)
    {
        var info = new Ov06StageInfo(bin);
        var all = BattleLayerAnimRecord.ReadAll(bin);
        for (int l = 0; l < 3; l++)
        {
            _layerPos[l] = (info.Layers[l].X, info.Layers[l].Y);
            foreach (var r in all[l])
            {
                var a = new Anim { Record = r, Layer = l };
                switch (r.Kind)
                {
                    case 0 when images[l] is { } img && r.U8(0xA) < img.Palette555.Length:
                        a.Palette = new PaletteAnimation(img, r.U8(0xA), 1, 3) { P16 = (ushort)r.S16(8), P18 = (byte)r.S32(4), Dir19 = 1 };
                        break;
                    case 1 when images[l] is { } img && r.U8(6) + r.U8(8) <= img.Palette555.Length && r.U8(8) > 0:
                        a.Palette = new PaletteAnimation(img, r.U8(6), r.U8(8), r.U8(0xB) & 1) { P17 = (byte)r.S16(4), P16 = r.U8(0xA) };
                        break;
                    case 2 or 3 or 4 when skipLayer3Tasks && l == 2:
                        continue;
                    case 2:
                        a.Split = new BattleLayerSplit { Line = r.U16(8) << 3, X = r.S16(4) << 12, Y = (r.S16(6) + r.U16(8) * 8) * 0x1000 };
                        break;
                    case 3:
                        a.Split = new BattleLayerSplit { Line = r.S16(6) + 1, X = r.S16(4) << 12, Y = r.S16(6) << 12 };
                        break;
                    case 4:
                        a.Priority = r.U8(5);
                        break;
                    case 5:
                        a.Cell = (sbyte)r.U8(0xE);                           // (char)psVar17[7]: frame 0's cell
                        break;
                }
                _anims[l].Add(a);
            }
        }
    }

    /// <summary>FUN_02084CB8 / FUN_02084D0C: pause or resume animation <paramref name="index"/> of a layer
    /// (the conveyors drive layer 0's, see <see cref="BattleConveyor"/>). Only kinds 0/1 (the palette animation's
    /// task, record +0x10) and 2 (the record's task +0) are put to sleep / woken (FUN_020282F4 / FUN_02028330: task
    /// +0x28 bit 2); kinds 3–5 are left running.</summary>
    public void SetPaused(int layer, int index, bool paused)
    {
        if (index < _anims[layer].Count && _anims[layer][index].Record.Kind <= 2) _anims[layer][index].Paused = paused;
    }

    /// <summary>One frame. <paramref name="cameraNodeAX"/>/<paramref name="cameraNodeAY"/>: node A
    /// (20.12, <see cref="BattleCamera.NodeAX"/>); <paramref name="localTeam"/>: the local player's value of
    /// work +0x4C + local·4 and <paramref name="playerCount"/> work +0x158 (kind 5's filter).</summary>
    public void Update(int cameraNodeAX, int cameraNodeAY, int localTeam = 0, int playerCount = 2, bool bgPauseFlag = false)
    {
        for (int l = 0; l < 3; l++)
            foreach (var a in _anims[l])
            {
                if (a.Paused) continue;
                switch (a.Record.Kind)
                {
                    case 0 or 1: a.Palette?.Update(); break;
                    case 2: Scroll(a); break;
                    case 3: Parallax(a, l, cameraNodeAX, cameraNodeAY); break;
                    case 4: PriorityBands(a, l, cameraNodeAY); break;
                    case 5: Cell(a, localTeam, playerCount, bgPauseFlag); break;
                }
            }
    }

    /// <summary>FUN_02085034.</summary>
    private static void Scroll(Anim a)
    {
        var r = a.Record;
        var s = a.Split!;
        int st = 0xC + a.Step * 8;
        s.X += r.S16(st);
        s.Y += r.S16(st + 2);
        int n = r.U8(0xA);
        if (n == 1) return;
        a.Counter++;
        if (a.Counter <= r.U16(st + 4)) return;
        a.Counter = 0;
        a.Step++;
        if (a.Step < n) return;
        a.Step = 0;
        s.X = r.S16(4) << 12;
        s.Y = (r.S16(6) + r.U16(8) * 8) * 0x1000;
    }

    /// <summary>FUN_020850EC: x from the camera x (−(nodeA.x − 0x80000)) against the layer x + x0 / x1;
    /// y likewise with 0x60000. Between the ends: o0 + (FX_Mul((o1 − o0) &lt;&lt; 12, cam − (layer + a0)) / 4096
    /// toward zero) / (a1 − a0).</summary>
    private void Parallax(Anim a, int l, int nodeAX, int nodeAY)
    {
        var r = a.Record;
        var s = a.Split!;
        short x0 = r.S16(4), y0 = r.S16(6), x1 = r.S16(8), y1 = r.S16(10), ox0 = r.S16(12), oy0 = r.S16(14), ox1 = r.S16(16), oy1 = r.S16(18);
        int lx = _layerPos[l].X << 12, ly = _layerPos[l].Y << 12;
        int cx = -(nodeAX - 0x80000);
        if (cx < lx + x0 * 0x1000) s.X = ox0 << 12;
        else if (lx + x1 * 0x1000 < cx) s.X = ox1 << 12;
        else
        {
            int m = FxMul((ox1 - ox0) << 12, cx - (lx + x0 * 0x1000));
            s.X = (ox0 + BattleDiv.Div(m / 0x1000, x1 - x0)) * 0x1000;
        }
        int cy = -(nodeAY - 0x60000);
        if (cy < ly + y0 * 0x1000) s.Y = (oy0 + s.Line) * 0x1000;
        else if (ly + y1 * 0x1000 < cy) s.Y = (oy1 + s.Line) * 0x1000;
        else
        {
            int m = FxMul((oy1 - oy0) << 12, cy - (ly + y0 * 0x1000));
            s.Y = (BattleDiv.Div(m / 0x1000, y1 - y0) + oy0 + s.Line) * 0x1000;
        }
    }

    // Reproject a tile without advancing palettes, scrolling or cell animations a second time.
    internal void Reproject(int centerX, int centerY, int top)
    {
        for (int l = 0; l < 3; l++)
            foreach (var a in _anims[l])
                if (a.Record.Kind == 3) Parallax(a, l, (128 - centerX) << 12, (96 - centerY) << 12);
                else if (a.Record.Kind == 4) PriorityBands(a, l, -top << 12);
    }

    /// <summary>FUN_020852F4: (long)a·b &gt;&gt; 12, low 32 bits.</summary>
    private static int FxMul(int a, int b) => (int)((long)a * b >> 12);

    /// <summary>FUN_02085314 (the screen top is −nodeA.y / 4096 toward zero).</summary>
    private void PriorityBands(Anim a, int l, int nodeAY)
    {
        var r = a.Record;
        int top = -nodeAY / 0x1000;
        byte prio = r.U8(5);
        a.PriorityLines.Clear();
        for (int i = 0; i < r.U8(4); i++)
        {
            int line = ((_layerPos[l].Y << 12) + r.U16(8 + i * 4) * 0x1000) / 0x1000;
            if (top < line && line <= top + 0xC0) a.PriorityLines.Add((line - top, r.U8(8 + i * 4 + 2)));
            else if (line <= top) prio = r.U8(8 + i * 4 + 2);
        }
        a.Priority = prio;
    }

    /// <summary>FUN_020854C4. <paramref name="pauseFlag"/>: BG work +0x60 (the filter only runs while it is 0).</summary>
    private static void Cell(Anim a, int localTeam, int playerCount, bool pauseFlag)
    {
        var r = a.Record;
        sbyte who = (sbyte)r.U8(9);
        if (!pauseFlag && who != -1)
        {
            int p = Math.Min(who, playerCount - 1);
            a.Visible = p == localTeam;
        }
        a.Counter++;
        if (a.Counter <= r.U16(0xC + a.Step * 4)) return;
        a.Counter = 0;
        a.Step++;
        if (r.U8(8) <= a.Step) a.Step = 0;
        a.Cell = r.U8(0xC + a.Step * 4 + 2);
    }
}
