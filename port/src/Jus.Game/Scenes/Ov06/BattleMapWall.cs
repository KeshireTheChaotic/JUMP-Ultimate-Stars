using System.Buffers.Binary;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The breakable walls of a stage (BattleMapWall.cpp, ov06). BattleMapInitWall 0x021671E8 (called by BattleMapInit
/// 0x02161CB4 only when map info +0x2C ≠ 0) builds map +0x1C: one 0x34-byte entry per bin +0xC entry (0x14 bytes):
/// <list type="bullet">
/// <item>+0..+0x10 five sprites (FUN_02167E10): +0 the wall (cell 0, depth 0x32) and, for bin +0xE..+0x11 ≠ −1, the
/// edge pieces at (0, −16), (0, +56), (−16, 0), (+64, 0) px from the record (depth 0x2D). +0x14 the hit effect
/// (0x210012, cleared by its end callback FUN_02167F0C).</item>
/// <item>+0x18 record (bin +0), +0x1A / +0x22 strength (bin +2), +0x1C strength / 2, +0x1E strength / 5
/// (FUN_0200D12C), +0x20 = 0: the thresholds of the damage states 0..2; +0x24 / +0x26 / +0x28 / +0x2A the records
/// above / below / left / right (bin +4..+0xA); +0x2C state (0, 3 = broken); +0x2D / +0x2E grips (bin +0x12 / +0x13,
/// disabled at creation by FUN_02166D04(grips, i, 0)); +0x2F first damage image (bin +0xC), +0x30 broken image
/// (bin +0xD).</item>
/// </list>
/// Map +0x38 counts the broken walls; map +0x3C bit 0 = walls take no damage (set by the rule inits 0x02150684,
/// 0x021508BC, 0x02150B60), bit 1 = every wall is broken (rule 0xF's check 0x02150880 reads it), bit 2 = the
/// quake gimmick 0x0216417C is shaking.
/// <para>Damage: the collision manager's +0xFC callback FUN_0207E664 (battle table ov06 0x02161C68; run by
/// FUN_0207FB60, the manager task at priority 0xA5000, before +0x100 0x0207F050 and the stage contact +0x104) sends
/// each attack rect of list +0x70 to FUN_02166FD4 (<see cref="Hit"/>).</para>
/// <para>The sprites' visibility and cell are kept as the code sets them (<see cref="Wall.Shown"/>, <see cref="Wall.Cell"/>);
/// they are drawn as blocks of the stage's type-6 DSTX 0x400100 written into the BG1 map (BattleMapWallSprites.cs); the hit effect
/// 0x210012 goes through <see cref="SpawnEffect"/> (+0x14 holds it until it is destroyed); the grip states are kept in
/// <see cref="GripEnabled"/> and passed to the grip objects (BattleMapGrip.cs) through <see cref="GripChanged"/> (FUN_02166D04
/// switches the grip's motion between 0x300042 + image and 0x300044).</para>
/// </summary>
public sealed class BattleMapWalls
{
    public sealed class Wall
    {
        public short Record;                       // +0x18
        public short MaxHp;                        // +0x1A
        public readonly short[] Threshold = new short[3];   // +0x1C / +0x1E / +0x20
        public short Hp;                           // +0x22
        public short Up, Down, Left, Right;        // +0x24 / +0x26 / +0x28 / +0x2A
        public byte State;                         // +0x2C
        public sbyte GripA, GripB;                 // +0x2D / +0x2E
        public byte Image, BrokenImage;            // +0x2F / +0x30
        /// <summary>+0..+0x10: whether the sprite exists (the wall always, the pieces when bin +0xE + i ≠ −1).</summary>
        public readonly bool[] Present = new bool[5];
        /// <summary>The last argument given to each sprite's vfunc 0xD8 (FUN_02167E10 passes 0 at creation,
        /// FUN_021679E0 passes 1).</summary>
        public readonly bool[] Shown = new bool[5];
        /// <summary>The wall sprite's cell (FUN_02167A10: node +0x64 → +0x4A).</summary>
        public int Cell;
        /// <summary>The cells of the pieces +4..+0x10 (bin +0xE..+0x11, set once by FUN_02167E10; −1 = no piece).</summary>
        public readonly sbyte[] PieceCell = new sbyte[4];
        /// <summary>+0x14: the hit effect (cleared by its destroy callback FUN_02167F0C).</summary>
        public Func<bool>? Effect;
        /// <summary>+0x14 ≠ 0: the hit effect is alive.</summary>
        public bool EffectAlive => Effect?.Invoke() ?? false;
    }

    private readonly BattleStageCollision _map;
    private readonly Wall[] _walls;

    /// <summary>Map +0x3C (kept on the map, <see cref="BattleStageCollision.MapFlags"/>).</summary>
    public uint MapFlags { get => _map.MapFlags; set => _map.MapFlags = value; }
    /// <summary>Map +0x38.</summary>
    public byte BrokenCount { get; private set; }
    /// <summary>The grips' enable state (FUN_02166D04); all on until a wall turns one off.</summary>
    public bool[] GripEnabled { get; }
    public IReadOnlyList<Wall> Walls => _walls;

    /// <summary>FUN_0206C7FC(id, x, y, 0) with the owner's flip (null: none) → a probe that tells whether the effect
    /// still exists (null when no effect object was created).</summary>
    public Func<uint, int, int, bool?, Func<bool>?>? SpawnEffect { get; set; }
    /// <summary>FUN_0207342C(arc, n).</summary>
    public Action<int, int>? PlaySe { get; set; }
    /// <summary>The game RNG FUN_02031070(*(0x020A0DA8) + 4).</summary>
    private readonly Mt19937 _rng;

    /// <summary>BattleMapInitWall 0x021671E8.</summary>
    /// <param name="gripCount">The grip block's count (BattleMapGripLoad 0x02166B48, map +0x2C).</param>
    public BattleMapWalls(BattleStageCollision map, Mt19937 rng, int gripCount)
    {
        _map = map;
        _rng = rng;
        GripEnabled = Enumerable.Repeat(true, gripCount).ToArray();
        var bin = map.Bin;
        int n = map.WallCount;
        _walls = new Wall[n];
        for (int i = 0; i < n; i++)
        {
            int s = map.WallTableOffset + i * 0x14;
            var w = new Wall
            {
                Record = BinaryPrimitives.ReadInt16LittleEndian(bin.AsSpan(s)),
                MaxHp = BinaryPrimitives.ReadInt16LittleEndian(bin.AsSpan(s + 2)),
                Up = BinaryPrimitives.ReadInt16LittleEndian(bin.AsSpan(s + 4)),
                Down = BinaryPrimitives.ReadInt16LittleEndian(bin.AsSpan(s + 6)),
                Left = BinaryPrimitives.ReadInt16LittleEndian(bin.AsSpan(s + 8)),
                Right = BinaryPrimitives.ReadInt16LittleEndian(bin.AsSpan(s + 0xA)),
                GripA = (sbyte)bin[s + 0x12],
                GripB = (sbyte)bin[s + 0x13],
                Image = bin[s + 0xC],
                BrokenImage = bin[s + 0xD],
            };
            w.Hp = w.MaxHp;
            w.Threshold[0] = (short)(w.MaxHp / 2);
            w.Threshold[1] = (short)BattleDiv.Div(w.MaxHp, 5);
            w.Threshold[2] = 0;
            w.Present[0] = true;
            for (int k = 0; k < 4; k++)
            {
                w.PieceCell[k] = (sbyte)bin[s + 0xE + k];
                w.Present[k + 1] = w.PieceCell[k] != -1;
            }
            _walls[i] = w;
            if (w.GripA != -1) SetGrip(w.GripA, false);
            if (w.GripB != -1) SetGrip(w.GripB, false);
        }
    }

    /// <summary>Wall i's state +0x2C (FUN_0207E338 case 8 compares it with 3).</summary>
    public int State(int i) => _walls[i].State;

    private void SetGrip(int i, bool on)
    {
        if (i < 0 || i >= GripEnabled.Length) return;
        GripEnabled[i] = on;
        GripChanged?.Invoke(i, on);                                               // FUN_02166D04 on the grip object (BattleMapGrip.cs)
    }
    /// <summary>FUN_02166D04(grips, i, on) on the grip objects (set by the scene once the grips exist; the walls made
    /// before that are applied from <see cref="GripEnabled"/>).</summary>
    public Action<int, bool>? GripChanged { get; set; }

    private Wall? WallOfRecord(int rec)
    {
        if (rec < 0 || rec >= _map.RecordCount) return null;
        int w = _map.RecordS16(rec, 0x16);
        return w >= 0 && w < _walls.Length ? _walls[w] : null;
    }

    /// <summary>
    /// FUN_02166FD4(map, x0, y0, x1, y1, damage) (24.8 px box): −1 when every wall is broken (map +0x3C bit 1), else
    /// the cells of the box's left column are walked from its top cell to its bottom cell in steps of 4 rows (64 px;
    /// the bottom cell once more when the steps miss it), each row through FUN_02167740 (<see cref="Row"/>). When some
    /// walls without a live effect were damaged one of them is picked (FUN_02031070 % count, FUN_0200D338) and the
    /// effect 0x210012 is placed at a random point of the box clipped to that wall's record (FUN_0215B3E0 = random % n
    /// for x and y); an SE 0x7A/n plays when any wall was touched (n = 0xF damaged, 0x2B not damageable).
    /// Returns the last wall record touched, or −1.
    /// </summary>
    public int Hit(int x0, int y0, int x1, int y1, int damage)
    {
        if ((MapFlags & 2) != 0) return -1;
        int topLeft = BattleStageCollision.CellIndex(x0, y0);
        int bottomLeft = BattleStageCollision.CellIndex(x0, y1);
        int span = BattleStageCollision.CellIndex(x1, y0) - topLeft;
        short outRec = -1, maxWall = -1, se = -1;
        var list = new byte[32];
        byte count = 0;
        int last = 0;
        for (int c = topLeft; c <= bottomLeft; c += _map.Stride * 4)
        {
            Row(c, c + span, ref outRec, ref maxWall, damage, list, ref count, ref se);
            last = c;
        }
        if (last != bottomLeft) Row(bottomLeft, bottomLeft + span, ref outRec, ref maxWall, damage, list, ref count, ref se);
        if (count != 0)
        {
            var w = _walls[list[BattleDiv.UMod(_rng.Next(), count)]];
            Span<int> r = stackalloc int[4];
            _map.RecordBox(w.Record, r);
            if (x0 <= r[0]) x0 = r[0];
            if (r[0] + r[2] <= x1) x1 = r[0] + r[2];
            if (y0 <= r[1]) y0 = r[1];
            if (r[1] + r[3] <= y1) y1 = r[1] + r[3];
            int ex = (int)BattleDiv.UMod(_rng.Next(), (uint)(x1 - x0));            // FUN_0215B3E0
            int ey = (int)BattleDiv.UMod(_rng.Next(), (uint)(y1 - y0));
            w.Effect = SpawnEffect?.Invoke(0x210012, (x0 + ex) >> 8, (y0 + ey) >> 8, null);
        }
        if (se != -1) PlaySe?.Invoke(0x7A, se);                                  // FUN_0207342C(0x7A, se)
        return outRec;
    }

    /// <summary>FUN_02167740(map, from, to, …): the cells from..to (exclusive) in steps of 4 (64 px), then cell
    /// <paramref name="to"/>: a kind-2 cell whose wall index (record +0x16) is above the highest one handled in this
    /// call becomes the result; unless map +0x3C bit 0 is set or the wall's +0x22 is −1 it takes the damage
    /// (FUN_02167958) and, when its effect is not alive, joins the list (SE 0xF); otherwise SE 0x2B if none yet.</summary>
    private void Row(int from, int to, ref short outRec, ref short maxWall, int damage, byte[] list, ref byte count, ref short se)
    {
        for (int c = from; c < to; c += 4) Cell(c, ref outRec, ref maxWall, damage, list, ref count, ref se);
        Cell(to, ref outRec, ref maxWall, damage, list, ref count, ref se);
    }

    private void Cell(int c, ref short outRec, ref short maxWall, int damage, byte[] list, ref byte count, ref short se)
    {
        // the original reads record [cell +0] +0x16 before testing the kind; only kind-2 cells (wall records) use it
        if (_map.Kind(c) != 2) return;
        short rec = (short)_map.Record(c);
        short wi = (short)_map.RecordS16(rec, 0x16);
        if (maxWall >= wi) return;
        outRec = rec;
        maxWall = wi;
        if (wi < 0 || wi >= _walls.Length) return;                               // outside map +0x1C (not in the ROM's stages)
        var w = _walls[wi];
        if ((MapFlags & 1) == 0 && w.Hp != -1)
        {
            Damage(w, damage);
            if (!w.EffectAlive)
            {
                list[count++] = (byte)wi;
                se = 0xF;
            }
        }
        else if (se == -1) se = 0x2B;
    }

    /// <summary>FUN_02167958(map, wall, damage): +0x22 −= damage; the new state is the first s ≥ +0x2C with
    /// threshold[s] &lt; +0x22; past state 2 the wall breaks (FUN_02167A20 + SE 0x7A/0x37); a changed state shows
    /// image +0x2F + s − 1 (FUN_021679E0).</summary>
    private void Damage(Wall w, int damage)
    {
        w.Hp = (short)(w.Hp - damage);
        uint s = w.State;
        while (true)
        {
            if (s > 2)
            {
                Break(w);
                PlaySe?.Invoke(0x7A, 0x37);
                return;
            }
            if (w.Threshold[s] < w.Hp) break;
            s = (s + 1) & 0xFF;
        }
        if (w.State == s) return;
        w.State = (byte)s;
        Show(w, 0, (w.Image + (int)s - 1) & 0xFF);
    }

    /// <summary>FUN_021679E0: sprite <paramref name="piece"/>'s cell (FUN_02167A10), then vfunc 0xD8(1).</summary>
    private static void Show(Wall w, int piece, int cell)
    {
        w.Cell = cell;
        w.Shown[piece] = true;
    }

    /// <summary>
    /// FUN_02167A20(map, wall): state 3, the broken image (FUN_021679E0 with +0x30), the record's cells become empty
    /// (FUN_02162BA4, <see cref="BattleStageCollision.ClearRecordCells"/>), then the neighbours:
    /// <list type="bullet">
    /// <item>above (+0x24): a wall (kind 2) hides its bottom piece (+8); if it is not broken this wall's top piece (+4)
    /// is shown; its grips are turned off. A kind-3 record shows this wall's top piece.</item>
    /// <item>below (+0x26): a wall hides its top piece (+4, if any); if it is not broken this wall's bottom piece (+8)
    /// is shown, this wall's grips are turned on, the record gets +0x15 bit 2 and its left / right neighbours (+0x10 /
    /// +0x12) are linked to it (bits 1 / 0, +0x12 / +0x10). Kind 1: the bottom piece, the grips on, +0x15 bit 2.
    /// Another kind with a floor-contact entry (0x02171548): +0x15 bit 2.</item>
    /// <item>left (+0x28) / right (+0x2A): a wall hides its right (+0x10) / left (+0xC) piece; if it is not broken
    /// this wall's left (+0xC) / right (+0x10) piece is shown.</item>
    /// </list>
    /// Map +0x38 += 1; when it reaches the wall count map +0x3C |= 2.
    /// </summary>
    private void Break(Wall w)
    {
        w.State = 3;
        Show(w, 0, w.BrokenImage);
        _map.ClearRecordCells(w.Record);
        if (w.Up != -1)
        {
            int k = _map.RecordByte(w.Up, 0x14);
            if (k == 2 && WallOfRecord(w.Up) is { } o)
            {
                o.Shown[2] = false;
                if (o.State != 3 && w.Present[1]) w.Shown[1] = true;
                if (o.GripA != -1) SetGrip(o.GripA, false);
                if (o.GripB != -1) SetGrip(o.GripB, false);
            }
            else if (k == 3) w.Shown[1] = true;
        }
        if (w.Down != -1)
        {
            int k = _map.RecordByte(w.Down, 0x14);
            if (k == 2 && WallOfRecord(w.Down) is { } o)
            {
                if (o.Present[1]) o.Shown[1] = false;
                if (o.State != 3)
                {
                    w.Shown[2] = true;
                    if (w.GripA != -1) SetGrip(w.GripA, true);
                    if (w.GripB != -1) SetGrip(w.GripB, true);
                    _map.SetRecordByte(w.Down, 0x15, (byte)(_map.RecordByte(w.Down, 0x15) | 4));
                    short l = (short)_map.RecordS16(w.Down, 0x10), r = (short)_map.RecordS16(w.Down, 0x12);
                    if (l != -1)
                    {
                        _map.SetRecordByte(l, 0x15, (byte)(_map.RecordByte(l, 0x15) | 2));
                        _map.SetRecordS16(l, 0x12, w.Down);
                    }
                    if (r != -1)
                    {
                        _map.SetRecordByte(r, 0x15, (byte)(_map.RecordByte(r, 0x15) | 1));
                        _map.SetRecordS16(r, 0x10, w.Down);
                    }
                }
            }
            else if (k == 1)
            {
                w.Shown[2] = true;
                if (w.GripA != -1) SetGrip(w.GripA, true);
                if (w.GripB != -1) SetGrip(w.GripB, true);
                _map.SetRecordByte(w.Down, 0x15, (byte)(_map.RecordByte(w.Down, 0x15) | 4));
            }
            else if (k != 2 && _map.FloorContactKind(k))
                _map.SetRecordByte(w.Down, 0x15, (byte)(_map.RecordByte(w.Down, 0x15) | 4));
        }
        if (w.Left != -1 && _map.RecordByte(w.Left, 0x14) == 2 && WallOfRecord(w.Left) is { } lw)
        {
            if (lw.Present[4]) lw.Shown[4] = false;
            if (lw.State != 3 && w.Present[3]) w.Shown[3] = true;
        }
        if (w.Right != -1 && _map.RecordByte(w.Right, 0x14) == 2 && WallOfRecord(w.Right) is { } rw)
        {
            if (rw.Present[3]) rw.Shown[3] = false;
            if (rw.State != 3 && w.Present[4]) w.Shown[4] = true;
        }
        BrokenCount++;
        if (BrokenCount == _walls.Length) MapFlags |= 2;
    }

    // ---- the collision manager's +0xFC callback FUN_0207E664 and its list +0x70

    private readonly List<BattleHitBox> _list70 = [];

    /// <summary>
    /// The part of FUN_0207F480's list building (task 0x9E000, before the hit passes) that fills list +0x70: for each
    /// object with +0x40 &amp; 0x300 = 0 and +0x34 &amp; 0x900 = 0, its records with +0x14 bit 0x10000000 (attack),
    /// without 0x8000000 / 0x800000, +0x18 bit 0x200 clear, +0x2A bit 0 clear and a node with rects.
    /// Call after the per-record "+0x2A bit 0 cleared when the node has no rect" step.
    /// </summary>
    public void CollectAttacks(BattleHitObject obj, IEnumerable<BattleHitBox> records)
    {
        if ((obj.Flags40 & 0x300) != 0 || (obj.Flags34 & 0x900) != 0) return;
        foreach (var r in records)
        {
            uint f = r.Flags14;
            if ((f & 0x10000000) != 0 && (f & 0x8000000) == 0 && (f & 0x800000) == 0 && (r.Flags18 & 0x200) == 0
                && (r.Flags2A & 1) == 0 && r.Node is { Count: > 0 })
                _list70.Add(r);
        }
    }

    /// <summary>
    /// FUN_0207E664 over list +0x70 (then the list is emptied, as FUN_0207F480 does at its next start): for each
    /// record, its node's rects in order (count +0xC, rects +0x3C) in world 24.8 px around the owner's move position,
    /// clamped to x, y ≥ 0 and right / bottom &gt; 0x40000 → 0x3FF00, go to <see cref="Hit"/> with the damage
    /// (rate · power · 0x100) &gt;&gt; 16: a character box (record +0x26 = collision type 1) uses the owner's +0x180
    /// and the scale 0x0209FB64[+0x16E &gt;&gt; 6], others the owner's +0x184 and the attack's power (data +4);
    /// record +0x18 bit 0x40000 → 0x7FFF. The first rect that touches a wall ends the record: +0x2A |= 1, owner
    /// +0x40 |= 0x40000; type 1 also places effect 0x210012 (x = the record's left edge, or left + width when the
    /// left edge is at or left of the owner's pixel x — the original passes this 24.8 value as a pixel position),
    /// quakes the camera (FUN_021520DC(8, 8, 0)) and plays SE 0x7A/0x29; other records with +0x14 bit 0x1000 and
    /// +0x18 bit 0 set their node's +0x18 bit 2.
    /// </summary>
    public void DamagePass(int[] reactionScale, Action<short, byte, byte>? quake)
    {
        foreach (var rec in _list70)
        {
            var obj = rec.Owner;
            var node = rec.Node!;
            var m = obj.Move;
            for (int i = 0; i < node.Count; i++)
            {
                var b = node.Rects[i];
                bool character = node.Type == 1;
                int rate, power;
                if (!character) { rate = obj.Rate184; power = rec.Data.Damage; }
                else
                {
                    rate = obj.DamageShown;
                    int ri = obj.HpRatio >> 6;                                     // +0x16E ≤ 0x100 in the port's sums: index ≤ 4
                    power = (uint)ri < (uint)reactionScale.Length ? reactionScale[ri] : 0;
                }
                int damage = (int)((uint)rate * (uint)power * 0x100) >> 16;
                if ((rec.Flags18 & 0x40000) != 0) damage = 0x7FFF;
                int l = m.X + (b.X - b.HalfWidth) * 0x100, r = m.X + (b.X + b.HalfWidth) * 0x100;
                int t = m.Y + (b.Y - b.HalfHeight) * 0x100, btm = m.Y + (b.Y + b.HalfHeight) * 0x100;
                if (l < 0) l = 0;
                if (t < 0) t = 0;
                if (0x40000 < r) r = 0x3FF00;
                if (0x40000 < btm) btm = 0x3FF00;
                int hit = Hit(l, t, r, btm, damage);
                if (hit < 0) continue;
                rec.Flags2A |= 1;
                obj.Flags40 |= 0x40000;
                if (character)
                {
                    Span<int> box = stackalloc int[4];
                    _map.RecordBox(hit, box);
                    int px = m.X >> 8;
                    int ex = box[0] <= px ? box[0] + box[2] : box[0];
                    SpawnEffect?.Invoke(0x210012, ex, b.Y + (m.Y >> 8), obj.FacingLeft);   // flip: FUN_0206CF28(owner +0x30)
                    quake?.Invoke(8, 8, 0);
                    PlaySe?.Invoke(0x7A, 0x29);
                }
                else if ((rec.Flags14 & 0x1000) != 0 && (rec.Flags18 & 1) != 0) node.Flags18 |= 2;
                break;
            }
        }
        _list70.Clear();
    }
}
