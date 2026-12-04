using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>A body box as the collision code reads it: {s16 x, s16 y, s16 half-width, s16 half-height} in px,
/// relative to the object's position (the y extent is y ± half-height; the x extent the collision uses is
/// a fixed ±4 px).</summary>
public readonly record struct BattleBox(short X, short Y, short HalfWidth, short HalfHeight);

/// <summary>
/// The stage collision grid and its queries (BattleMap / BattleCol, battle callbacks set by FUN_02161BBC).
///
/// Grid: the stage .bin's map info (u32 at +4) holds +4 the row stride (0x40) and, from +0x34, one 8-byte
/// cell per 16×16 px: {s16 record, u8 kind, u8 flag, u16 left px, u16 top px, u16}. Cell index =
/// (y &gt;&gt; 12)·0x40 + (x &gt;&gt; 12) (FUN_02161BAC, positions in 1/256 px). A cell collides only when its
/// flag is 0. Records (u32 at +8, 0x18 bytes) are the floor records the cells point at (+0x15 bit 8 = soft
/// friction).
/// </summary>
public sealed class BattleStageCollision
{
    private readonly byte[] _bin;
    private readonly int _grid, _cells, _records, _stride, _info, _table1C;
    private readonly JusTables.BattleCollisionTables _t;

    /// <param name="gimmicksOn">0x020AFEBC (setup +0x2C): BattleMapInit 0x02161CB4 clears every record's +0x15 bit 8
    /// when it is 0 (the bin is copied first, so the shared file data is not changed).</param>
    public BattleStageCollision(byte[] stageBin, JusTables.BattleCollisionTables tables, bool gimmicksOn = true)
    {
        _t = tables;
        int info = BinaryPrimitives.ReadInt32LittleEndian(stageBin.AsSpan(4));
        _info = info;
        _table1C = BinaryPrimitives.ReadInt32LittleEndian(stageBin.AsSpan(0xC));
        int count = BinaryPrimitives.ReadUInt16LittleEndian(stageBin.AsSpan(info + 0x2E));
        int recs = BinaryPrimitives.ReadInt32LittleEndian(stageBin.AsSpan(8));
        if (!gimmicksOn && count != 0)
        {
            stageBin = (byte[])stageBin.Clone();
            for (int i = 0; i < count; i++) stageBin[recs + i * 0x18 + 0x15] &= 0xF7;
        }
        _bin = stageBin;
        _stride = BinaryPrimitives.ReadInt16LittleEndian(stageBin.AsSpan(info + 4));
        _grid = info + 0x34;
        _records = BinaryPrimitives.ReadInt32LittleEndian(stageBin.AsSpan(8));
        _cells = (Math.Min(_records, stageBin.Length) - _grid) / 8;
    }

    public int CellCount => _cells;

    /// <summary>FUN_02161BAC.</summary>
    public static int CellIndex(int x, int y) => (y >> 12) * 0x40 + (x >> 12);

    private int Cell(int i) => _grid + i * 8;
    private bool InGrid(int i) => i >= 0 && i < _cells;
    public int Record(int i) => InGrid(i) ? BinaryPrimitives.ReadInt16LittleEndian(_bin.AsSpan(Cell(i))) : -1;
    public int Kind(int i) => InGrid(i) ? _bin[Cell(i) + 2] : 0;
    public int Flag(int i) => InGrid(i) ? _bin[Cell(i) + 3] : 1;
    private int Left(int i) => InGrid(i) ? BinaryPrimitives.ReadUInt16LittleEndian(_bin.AsSpan(Cell(i) + 4)) : (i & 0x3F) * 16;
    private int Top(int i) => InGrid(i) ? BinaryPrimitives.ReadUInt16LittleEndian(_bin.AsSpan(Cell(i) + 6)) : (i >> 6) * 16;
    public byte RecordByte(int record, int offset) => _bin[_records + record * 0x18 + offset];

    /// <summary>FUN_02162AD4(map, x, y, out) (24.8 px): from the cell at the point downwards (+0x40 per row, until the
    /// index passes 0xFFF), the first cell with a record (≠ −1) that collides (flag 0) or has kind 7; out = that
    /// record's first 16 bytes (FUN_02162980), returns record | kind &lt;&lt; 16, or −1 when none. The result's FloorY is
    /// out +4 (the record's s32 +4).</summary>
    public (short Record, sbyte Kind, int FloorY) FloorUnder(int x, int y)
    {
        for (int i = (y >> 12) * 0x40 + (x >> 12); i <= 0xFFF; i += 0x40)
        {
            if (!InGrid(i)) break;                                                   // the grid is 0x40 × 0x40 cells
            int rec = Record(i);
            if (rec == -1) continue;
            if (Flag(i) != 0 && Kind(i) != 7) continue;
            int floorY = BinaryPrimitives.ReadInt32LittleEndian(_bin.AsSpan(_records + rec * 0x18 + 4));
            return ((short)rec, (sbyte)Kind(i), floorY);
        }
        return (-1, -1, 0);
    }

    // ---- record queries of the battle map (map +0x10 info, +0x14 grid, +0x18 records, +0x1C table = bin +0xC)
    /// <summary>Map info +0x2E: the record count.</summary>
    public int RecordCount => BinaryPrimitives.ReadUInt16LittleEndian(_bin.AsSpan(_info + 0x2E));
    /// <summary>FUN_0216293C: −1 when the record is out of range, else its first 16 bytes (FUN_02162980) and kind +0x14.</summary>
    public sbyte RecordBox(int rec, Span<int> box)
    {
        if (rec < 0 || rec >= RecordCount) return -1;
        int o = _records + (short)rec * 0x18;
        for (int i = 0; i < 4; i++) box[i] = BinaryPrimitives.ReadInt32LittleEndian(_bin.AsSpan(o + i * 4));
        return (sbyte)_bin[o + 0x14];
    }
    /// <summary>0x02162DC4 / 0x02162E0C: record s16 +0x10 (left) / +0x12 (right) unless −1; kind 2 then takes the wall
    /// map +0x1C entry [s16 +0x16] s16 +0x28 / +0x2A, which BattleMapInitWall 0x021671E8 copies from the bin +0xC entry
    /// (0x14 bytes) +8 / +0xA; else −1.</summary>
    public int RecordLink(int rec, bool right)
    {
        int o = _records + (short)rec * 0x18;
        short v = BinaryPrimitives.ReadInt16LittleEndian(_bin.AsSpan(o + (right ? 0x12 : 0x10)));
        if (v != -1) return v;
        if (_bin[o + 0x14] != 2) return -1;
        int w = BinaryPrimitives.ReadInt16LittleEndian(_bin.AsSpan(o + 0x16));
        if (w < 0 || w >= WallCount) return -1;                                      // outside the allocated walls
        return BinaryPrimitives.ReadInt16LittleEndian(_bin.AsSpan(_table1C + w * 0x14 + (right ? 0xA : 8)));
    }
    /// <summary>Map info +0x2C: the wall count (BattleMapInitWall).</summary>
    public int WallCount => _bin[_info + 0x2C];
    /// <summary>FUN_0207E338 case 8: wall [s16 record +0x16] +0x2C == 3 (the wall is broken, <see cref="BattleMapWalls"/>).
    /// The original reads the wall table for any record; a record whose +0x16 is not a wall index (or a stage without
    /// walls, map +0x1C = 0) reads outside the table there — false here.</summary>
    public bool RecordTableKind3(int rec)
    {
        if (Walls is not { } w || rec < 0 || rec >= RecordCount) return false;
        int i = RecordS16(rec, 0x16);
        return i >= 0 && i < w.Walls.Count && w.State(i) == 3;
    }
    /// <summary>0x02162D38: false when a moving floor (map +0x30) is under the point (FUN_02085D00,
    /// <see cref="MoveFloorAt"/>); else from the cell at the point downwards (step map info s16 +4), kind 7 → true,
    /// kinds 0 / 0xB continue, any other kind or the end → false.</summary>
    public bool PitBelow(int x, int y)
    {
        if (MoveFloorAt?.Invoke(x, y) == true) return false;
        for (int i = (y >> 12) * 0x40 + (x >> 12); i <= 0xFFF; i += _stride)
        {
            int k = Kind(i);
            if (k == 7) return true;
            if (k != 0xB && k != 0) return false;
            if (_stride <= 0) return false;
        }
        return false;
    }
    /// <summary>0x02162A80: from the cell at the point downwards (+0x40 per row) the first record ≠ −1 whose cell
    /// collides (flag 0); −1 when none.</summary>
    public short RecordBelow(int x, int y)
    {
        for (int i = (y >> 12) * 0x40 + (x >> 12); i <= 0xFFF; i += 0x40)
        {
            if (!InGrid(i)) break;
            int r = Record(i);
            if (r != -1 && Flag(i) == 0) return (short)r;
        }
        return -1;
    }

    // ---- the map work's other parts, for the stage objects (BattleMapWall.cs, BattleMapFloorCol.cs)
    /// <summary>Map +0x3C: bit 0 walls take no damage (rule inits 0x02150684 / 0x021508BC / 0x02150B60), bit 1 every
    /// wall is broken (FUN_02167A20), bit 2 quake gimmick (0x0216417C), bit 3 conveyors ignored (FUN_02162A1C).</summary>
    public uint MapFlags { get; set; }
    /// <summary>Map +0x20: the conveyors (BattleMapInit, <see cref="BattleStageObjects.Conveyors"/>), null without the map work.</summary>
    public BattleConveyor[]? Conveyors { get; set; }
    /// <summary>The conveyor push speeds 0x0209FED8 (s32 × 3, JUS table range); null when the data has none.</summary>
    public int[]? ConveyorSpeeds { get; set; }
    /// <summary>Map +0x1C (BattleMapInitWall 0x021671E8), null when the stage has no walls.</summary>
    public BattleMapWalls? Walls { get; set; }
    /// <summary>Map +0x30 → FUN_02085D00 (the moving floors' "on a floor" test), null without moving floors.</summary>
    public Func<int, int, bool>? MoveFloorAt { get; set; }
    internal byte[] Bin => _bin;
    internal int WallTableOffset => _table1C;
    /// <summary>Map info s16 +4: the grid row stride.</summary>
    public int Stride => _stride;
    public short RecordS16(int rec, int offset) => BinaryPrimitives.ReadInt16LittleEndian(_bin.AsSpan(_records + rec * 0x18 + offset));
    public void SetRecordS16(int rec, int offset, short v) => BinaryPrimitives.WriteInt16LittleEndian(_bin.AsSpan(_records + rec * 0x18 + offset), v);
    public void SetRecordByte(int rec, int offset, byte v) => _bin[_records + rec * 0x18 + offset] = v;
    /// <summary>The floor-contact table 0x02171548 (16 entries).</summary>
    public bool FloorContactKind(int kind) => (uint)kind < (uint)_t.FloorContact.Length && _t.FloorContact[kind] != 0;

    /// <summary>FUN_02162BA4(map, record): +0x15 &amp;= 8, the links to and from the neighbours (+0x10 / +0x12) are
    /// dropped (the left one loses +0x15 bit 1 and its +0x12, the right one bit 0 and its +0x10), then every cell of
    /// the record's box (rows FUN_02162928(y) … FUN_02162928(y + h) by the stride, columns x &gt;&gt; 12 … (x + w) &gt;&gt; 12)
    /// becomes {record −1, kind 0, flag 1}.</summary>
    public void ClearRecordCells(int rec)
    {
        int o = _records + rec * 0x18;
        _bin[o + 0x15] &= 8;
        short l = RecordS16(rec, 0x10), r = RecordS16(rec, 0x12);
        if (l != -1) { SetRecordS16(l, 0x12, -1); _bin[_records + l * 0x18 + 0x15] &= 0xFD; }
        if (r != -1) { SetRecordS16(r, 0x10, -1); _bin[_records + r * 0x18 + 0x15] &= 0xFE; }
        SetRecordS16(rec, 0x10, -1);
        SetRecordS16(rec, 0x12, -1);
        _bin[o + 0x15] &= 0xFC;
        int x = BinaryPrimitives.ReadInt32LittleEndian(_bin.AsSpan(o)), y = BinaryPrimitives.ReadInt32LittleEndian(_bin.AsSpan(o + 4));
        int w = BinaryPrimitives.ReadInt32LittleEndian(_bin.AsSpan(o + 8)), h = BinaryPrimitives.ReadInt32LittleEndian(_bin.AsSpan(o + 0xC));
        int end = Row(y + h);
        for (int row = Row(y); row <= end; row += _stride)
        {
            for (int c = x >> 12; c <= (x + w) >> 12; c++)
            {
                int i = row + c;
                if (!InGrid(i)) continue;
                int p = Cell(i);
                BinaryPrimitives.WriteInt16LittleEndian(_bin.AsSpan(p), -1);
                _bin[p + 2] = 0;
                _bin[p + 3] = 1;
            }
            if (_stride <= 0) break;
        }
    }

    /// <summary>FUN_0207F030: collision +0x98 / +0x9A = −1.</summary>
    private static void ClearFloorLinks(BattleHitObject col) { col.FloorRec98[0] = col.FloorRec98[1] = -1; }

    /// <summary>FUN_0207E050: the kind of the cell at a point.</summary>
    public int KindAt(int x, int y) => Kind(CellIndex(x, y));

    /// <summary>FUN_02162928.</summary>
    private int Row(int y) => (y >> 12) * _stride;

    /// <summary>
    /// FUN_0216220C: sweep a box ({left, top, right, bottom}, 1/256 px) from its previous place (the previous
    /// box, clipped to the move delta) to the current one, cell by cell along three leading corners
    /// (order 0x021714E8 by the move direction). A collidable cell that is not pass-through (top corners, or
    /// all corners with <paramref name="passFlag"/>, pass 0x02171558 kinds) stops the corner: entering it
    /// sideways pushes x back (non-pass-through kinds only), downwards pushes y up (a floor; the cell is
    /// remembered), upwards pushes y down for 0x02171528 kinds; the corner then slides along the other
    /// axis. Kind 7 ends the corner. Pushes move the later corners too. <paramref name="push"/> gets the
    /// pushed edges {left, top, right, bottom}; the hit flags (1 top, 2 right, 4 bottom, 8 left) are masked
    /// per corner (0x02171524). Returns the floor cell of a bottom corner, or −1.
    /// </summary>
    public int Sweep(int[] box, int[] prev, int dx, int dy, int[] push, out uint hits, bool passFlag)
    {
        hits = 0;
        Array.Clear(push);
        int result = -1;
        int L = box[0], T = box[1], R = box[2], B = box[3];
        int pL = L - dx; if (pL <= prev[0]) pL = prev[0];
        int pR = R - dx; if (prev[2] <= pR) pR = prev[2];
        int pT = T - dy; if (pT <= prev[1]) pT = prev[1];
        int pB = B - dy; if (prev[3] <= pB) pB = prev[3];
        int[] c = [L, T, R, T, L, B, R, B];
        int[] p = [pL, pT, pR, pT, pL, pB, pR, pB];
        int oi = (dx < 0 ? 2 : 0) + (dy < 0 ? 1 : 0);
        for (int n = 0; n < 3; n++)
        {
            int k = _t.CornerOrder[oi * 3 + n];
            int cx = c[k * 2], cy = c[k * 2 + 1];
            bool onlyPass = k < 2 || passFlag;                     // local_70
            int pushX = 0, pushY = 0, found = -1;
            int rowC = Row(cy);
            int px = p[k * 2], py = p[k * 2 + 1];
            int rowP = Row(py);
            int cur = rowP + (px >> 12);
            if (rowC + (cx >> 12) != cur)
            {
                int floorCell = -1;
                int nx, dirX, distX, offX, ny, dirY, distY, offY;
                if (px < cx) { nx = (cx >> 12) - (px >> 12); dirX = 1; distX = cx - px; offX = px - Left(cur) * 0x100; }
                else { nx = (px >> 12) - (cx >> 12); dirX = -1; distX = px - cx; offX = Left(cur + 1) * 0x100 - px - 1; }
                if (py < cy) { ny = rowC - rowP; dirY = 0x40; distY = cy - py; offY = py - Top(cur) * 0x100; }
                else { ny = rowP - rowC; dirY = -0x40; distY = py - cy; offY = Top(cur + 0x40) * 0x100 - py - 1; }
                uint steps = (uint)(nx + (ny >> 6));
                int frac, slope, major, minor;
                if (distY < distX)
                {
                    int t = (offX * distY * 0x10) / distX;
                    frac = py < cy ? (py * 0x10 - t) - Top(cur) * 0x1000
                        : cy < py ? Top(cur + 0x40) * 0x1000 - (t + py * 0x10) : 0;
                    slope = (distY << 16) / distX;
                    minor = dirY; major = dirX;
                }
                else
                {
                    int t = (offY * distX * 0x10) / distY;
                    frac = px < cx ? (px * 0x10 - t) - Left(cur) * 0x1000
                        : cx < px ? Left(cur + 1) * 0x1000 - (t + px * 0x10) : 0;
                    slope = (distX << 16) / distY;
                    minor = dirX; major = dirY;
                }
                bool stopped = false;
                for (uint i = 0; i < steps;)
                {
                    int prevCell = cur;
                    frac += slope;
                    int step = major;
                    if (frac > 0xFFFF) { frac = frac - 0x10000 - slope; step = minor; }
                    cur = prevCell + step;
                    int kind = Kind(cur);
                    if (kind == 7) { found = cur; stopped = true; break; }
                    i++;
                    if (Flag(cur) != 0) continue;
                    if (onlyPass && _t.PassThrough[kind] != 0) continue;
                    if (_t.PassThrough[kind] == 0)
                    {
                        if (cur == prevCell + 1)
                        {
                            pushX = Left(cur) * 0x100 - cx - 1;
                            int c2 = CellIndex(cx + pushX, cy + pushY);
                            slope = 0; frac = 0; i = 0;
                            steps = (uint)Math.Abs((c2 >> 6) - (prevCell >> 6));
                            major = dirY; cur = prevCell;
                        }
                        else if (cur == prevCell - 1)
                        {
                            pushX = Left(cur + 1) * 0x100 - cx;
                            int c2 = CellIndex(cx + pushX, cy + pushY);
                            slope = 0; frac = 0; i = 0;
                            steps = (uint)Math.Abs((c2 >> 6) - (prevCell >> 6));
                            major = dirY; cur = prevCell;
                        }
                    }
                    if (cur == prevCell + 0x40)
                    {
                        pushY = Top(cur) * 0x100 - cy - 1;
                        int c2 = CellIndex(cx + pushX, cy + pushY);
                        steps = (uint)Math.Abs((c2 & 0x3F) - (prevCell & 0x3F));
                        slope = 0; frac = 0; i = 0;
                        major = dirX; floorCell = cur; cur = prevCell;
                    }
                    else if (cur == prevCell - 0x40 && _t.BlockFromBelow[kind] != 0)
                    {
                        pushY = Top(cur + 0x40) * 0x100 - cy;
                        int c2 = CellIndex(cx + pushX, cy + pushY);
                        steps = (uint)Math.Abs((c2 & 0x3F) - (prevCell & 0x3F));
                        slope = 0; frac = 0; i = 0;
                        major = dirX; cur = prevCell;
                    }
                }
                if (!stopped) found = floorCell;
            }
            if (k > 1 && found >= 0) result = found;
            if (pushX != 0 || pushY != 0)
            {
                for (int j = n + 1; j < 3; j++)
                {
                    int kk = _t.CornerOrder[oi * 3 + j];
                    c[kk * 2] += pushX;
                    c[kk * 2 + 1] += pushY;
                }
                uint f = 0;
                if (pushX > 0) { f = 8; push[0] = pushX + c[k * 2]; }
                else if (pushX < 0) { f = 2; push[2] = pushX + c[k * 2]; }
                if (pushY > 0) { f |= 1; push[1] = pushY + c[k * 2 + 1]; }
                else if (pushY < 0) { f |= 4; push[3] = pushY + c[k * 2 + 1]; }
                hits |= f & (uint)_t.CornerMask[k];
            }
        }
        return result;
    }

    // collision object +0x78 bits
    public const uint HitTop = 1, Grounded = 2, WallLeft = 4, WallRight = 8, SoloFloor = 0x100, WallFlag = 0x400,
        InPit = 0x400000;

    /// <summary>
    /// The stage contact of one object, the battle callback 0x0207E864 (slot +0x104): sweep its body box
    /// (x ±4 px, y by the box) from the previous position, push it out, set the contact bits (1 ceiling,
    /// 2 grounded, 4 / 8 walls) and stop the velocity into the surface. The floor records +0x90 / +0x98 / +0x9C
    /// (2026-11-18, from the assembly 0x0207EE58…0x0207EFCC) are kept when <c>col</c> is given. The conveyor push
    /// (0x0207EF20…0x0207EF8C, 2026-11-25): on a remembered floor record without +0x78 bit 0x200000 and with kind 6,
    /// FUN_02162A1C gives the record's conveyor (+3 direction, +2 speed index, true when running): direction 0 → move
    /// +0x38 = −speed, 1 → +speed (<see cref="ConveyorSpeeds"/>, the s32 table at literal 0x0207F02C = 0x0209FED8).
    /// The sweep result is dropped (0x0207EB40…0x0207EB8C) when the object has +0x34 bits 0x1000 and 0x200 and one of
    /// its records (<paramref name="records"/>) has +0x18 bit 2. The attached-object contacts (0x0207EB90…0x0207EC40,
    /// the joints of collision +0x28) are <see cref="BattleColJoints.ContactBits"/>. Not ported: the display node update
    /// (node = move position &lt;&lt; 4, done by the port's display code). The quake-gimmick bit (0x0207EFDC) is
    /// QuakeAfterContact in BattleScene.Gimmicks.cs. The moving floors are not grid cells: they are object
    /// floors (BattleMapFloorCol.cs). In the original this callback runs in the manager task FUN_0207FB60 at 0xA5000.
    /// </summary>
    public uint Contact(BattleMoveObject m, BattleBox? box, BattleBox? prevBox, uint flags78, out int floorKind,
        BattleHitObject? col = null, IEnumerable<BattleHitBox>? records = null)
    {
        floorKind = -1;
        if (col is not null && (m.Flags & 0x10) != 0) ClearFloorLinks(col);           // 0x0207E8C4 → FUN_0207F030
        if ((flags78 & 0x200) != 0 && m.Y == m.PrevY) m.PrevY = m.Y - m.Vy;
        int newX = m.X, newY = m.Y;
        (int top, int bottom) Span(int y, BattleBox? b) => b is { } v
            ? (y + (v.Y - v.HalfHeight) * 0x100, y + (v.Y + v.HalfHeight) * 0x100)
            : (y - 0x10, y);
        var (cT, cB) = Span(m.Y, box);
        int cL = m.X - 0x400, cR = m.X + 0x400;
        var (pT, pB) = Span(m.PrevY, prevBox);
        int pL = m.PrevX - 0x400, pR = m.PrevX + 0x400;
        int yq = m.Y > 0x3FFFF ? 0x3FF00 : m.Y;                         // literal 0x0207F01C
        int kindL = KindAt(Math.Max(cL, 0), yq);
        int kindR = KindAt(cR > 0x3FFFF ? 0x3FF00 : cR, yq);
        if ((cB & ~0xFF) <= (cT & ~0xFF)) { cB = m.Y; cT = cB - 0x800; }
        if ((pB & ~0xFF) <= (pT & ~0xFF)) { pB = m.PrevY; pT = pB - 0x800; }
        if ((cR & ~0xFF) <= (cL & ~0xFF)) { cL = m.X - 0x400; cR = m.X + 0x400; }
        if ((pR & ~0xFF) <= (pL & ~0xFF)) { pL = m.PrevX - 0x400; pR = m.PrevX + 0x400; }
        int dx = m.X - m.PrevX, dy = m.Y - m.PrevY;
        bool pass = (flags78 & 0xE0000) != 0 || (m.Flags & BattleMoveObject.FlagRising) != 0;
        var push = new int[4];
        int cell = Sweep([cL, cT, cR, cB], [pL, pT, pR, pB], dx, dy, push, out uint hits, pass);
        if (hits != 0 && col is not null && (col.Flags34 & 0x1000) != 0 && (col.Flags34 & 0x200) != 0
            && records is not null && records.Any(r => (r.Flags18 & 2) != 0))
            hits = 0;                                                                 // 0x0207EB50…0x0207EB7C
        if (col is not null) flags78 |= BattleColJoints.ContactBits(col, m);           // 0x0207EB90…0x0207EC40 (BattleColJoint.cs)
        if ((hits & 1) != 0)
        {
            newY = m.Y - (cT - push[1]);
            flags78 |= HitTop;
            if (m.Vy < 0) m.Vy = 0;
        }
        if ((hits & 4) != 0)
        {
            newY = m.Y - (cB - push[3]);
            flags78 |= Grounded;
            if (kindL != 1 && kindR != 1 && _t.SoloFloor[kindL] == 0 && _t.SoloFloor[kindR] == 0) flags78 |= SoloFloor;
            if (m.Vy > 0) m.Vy = 0;
            flags78 &= ~0x40000u;
        }
        if ((hits & 8) != 0)
        {
            newX = m.X - (cL - push[0]);
            flags78 |= WallLeft;
            if (m.Vx < 0) m.Vx = 0;
            if (_t.WallFlag[kindL] != 0) flags78 |= WallFlag;
        }
        if ((hits & 2) != 0)
        {
            newX = m.X - (cR - push[2]);
            flags78 |= WallRight;
            if (m.Vx > 0) m.Vx = 0;
            if (_t.WallFlag[kindR] != 0) flags78 |= WallFlag;
        }
        if ((flags78 & 0x100000) == 0) { m.X = newX; m.Y = newY; }
        if (kindL == 7 || kindR == 7)
        {
            flags78 |= InPit;
            if (col is not null) ClearFloorLinks(col);                                // 0x0207EE74 → FUN_0207F030
        }
        else if ((hits & 4) == 0)
        {
            if ((flags78 & Grounded) != 0)
            {
                if (m.Vy > 0) m.Vy = 0;
                if (m.Vy < 0) flags78 &= ~Grounded;
            }
            else if (col is not null) col.FloorKind9C[0] = (byte)kindL;              // 0x0207EFCC: +0x9C = the left kind
        }
        else if (cell >= 0)
        {
            floorKind = Kind(cell);
            int rec = Record(cell);
            // 0x0207EE88…0x0207EF1C: only a record on a floor-contact kind (table 0x02171548) is remembered in the
            // first free (or its own) slot of +0x90 (with +0x98 = −1, +0x9C = kind), and only then is the record's
            // +0x15 bit 8 (soft friction) applied
            if (rec >= 0 && _t.FloorContact[floorKind & 0xF] != 0 && floorKind < _t.FloorContact.Length)
            {
                if (col is not null)
                    for (int i = 0; i < 2; i++)
                    {
                        if (col.FloorRec90[i] == rec) break;
                        if (col.FloorRec90[i] < 0)
                        {
                            col.FloorRec90[i] = (short)rec;
                            col.FloorRec98[i] = -1;
                            col.FloorKind9C[i] = (byte)floorKind;
                            break;
                        }
                    }
                if ((RecordByte(rec, 0x15) & 8) != 0) m.Flags |= BattleMoveObject.FlagSoftFriction;
                // 0x0207EF20: the conveyor (FUN_02162A1C: kind 6, map +0x3C bit 3 clear)
                if ((flags78 & 0x200000) == 0 && floorKind == 6 && (MapFlags & 8) == 0 && Conveyors is { } cv && ConveyorSpeeds is { } sp)
                {
                    int ci = RecordS16(rec, 0x16);
                    if ((uint)ci < (uint)cv.Length && cv[ci].Active)
                    {
                        sbyte dir = (sbyte)cv[ci].P3, idx = (sbyte)cv[ci].P2;
                        if ((uint)idx < (uint)sp.Length)
                        {
                            if (dir == 0) m.ExtraX = (short)-sp[idx];
                            if (dir == 1) m.ExtraX = (short)sp[idx];
                        }
                    }
                }
            }
        }
        return flags78;
    }
}
