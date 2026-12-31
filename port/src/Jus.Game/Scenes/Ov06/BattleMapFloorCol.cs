using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The moving floors as collision objects (main BattleMapObj.cpp / BattleCol.cpp). BattleMapMoveFloorCreate 0x02085704
/// creates each floor's object with FUN_02083624(BattleMapMoveFloorInit, record, 0x800, 0, 0): FUN_0207C988 gives the
/// collision object +0x34 = 0x800 (the "floor" category), +0x38 = 0, +0x3C = 0x23C000; FUN_0207D16C sets +0xA0 = the
/// floor record (map info +0x30 + i) and +0x78 |= 0x800000, so FUN_0207D440 gives a type-6 record +0x28 = +0xA0; the
/// props (FUN_0207A878) follow the floor's motion (0x401100 + image in stage/&lt;name&gt;_floor.aar: CollisionType0 /
/// Enable0 / Rect0).
/// <para>What the collision manager does with them (all from the code):</para>
/// <list type="bullet">
/// <item>FUN_0207F480 (task 0x9E000): list +0x98 = objects with +0x34 bit 0x800 whose first record's node is on with
/// rects (FUN_0207FBB4); +0x7C / +0x80 = the node's top now / last frame (move y + (box y − half-height) · 0x100).</item>
/// <item>FUN_0207FBD0's second loop (objects of list +0x58, i.e. +0x34 &amp; 0x10800 = 0): a contact whose other record
/// has +0x14 bit 0x800 goes to FUN_02080660 when the own record has +0x18 bit 0x10, or when it is a hurt box and the
/// contact is a node contact (bit 4) — not when the object's move flag 0x10 (rising) is set, nor for ended contacts.</item>
/// <item>FUN_02080660 (<see cref="Touch"/>) keeps the floors under the object; FUN_020802D0 (<see cref="Land"/>, list
/// +0x80) puts it on the nearest one, and FUN_0207BEF4(floor, obj, 0) adds a kind-0 joint, which the joint task
/// FUN_0207C190 (0xA2000) applies once (<see cref="Carry"/>: the rider moves by the floor's move this frame).</item>
/// <item>FUN_0207E148 / 0x0207E06C (collision manager +0x144 / +0x110): the nearest object floor of list +0x98 under
/// a point against the stage grid (<see cref="FloorUnder"/> / <see cref="RecordUnder"/>).</item>
/// </list>
/// The floor sprites: <see cref="BattleMapFloorSprites"/>. FUN_020805E8 (list +0xD0, objects
/// with +0x34 bit 0x80000: the trampoline gimmicks) is in BattleMapGimmick.cs.
/// </summary>
public sealed class BattleMapFloorCollision
{
    public sealed class FloorObject
    {
        public required BattleMoveFloor Floor;
        public required BattleHitObject Col;
        public required BattleColObj Obj;
        public required BattleColProps Props;
        public List<BattleHitBox> Records { get; } = [];
        /// <summary>+0x7C / +0x80 (FUN_0207F480).</summary>
        public int Top, PrevTop;
        internal int Motion = -1, Starts, Frame;
        /// <summary>+0x78 bit 0 this frame (FUN_020802D0: a character stands on it).</summary>
        public bool StoodOn;
    }

    private readonly List<FloorObject> _floors = [];
    private readonly Func<int, AlmtMotionSet?> _motions;
    private readonly List<FloorObject> _list98 = [];
    private readonly Dictionary<BattleHitObject, (List<(FloorObject Floor, int Dy)> Under, int Min, uint R78, uint Pre78)> _work = [];
    private readonly List<(FloorObject Floor, BattleHitObject Rider)> _joints = [];
    private int _carried;
    /// <summary>The joint manager's shared pool (<see cref="BattleJointPool"/>).</summary>
    public BattleJointPool? Pool { get; set; }
    private readonly HashSet<BattleHitObject> _landed = [];

    public IReadOnlyList<FloorObject> Floors => _floors;

    /// <param name="motions">The floor motion sets by id (0x401100 + n, kind 'A' of stage/&lt;name&gt;_floor.aar).</param>
    public BattleMapFloorCollision(BattleMapMoveFloors floors, BattleColManager man, BattleColWorks works,
        Func<int, AlmtMotionSet?> motions)
    {
        _motions = motions;
        foreach (var f in floors.Floors)
        {
            var col = new BattleHitObject { Move = f.Move, Flags34 = 0x800, Flags38 = 0 };   // FUN_0207C988
            var obj = new BattleColObj { Owner = col, Position = () => (f.Move.ShownX << 4, f.Move.ShownY << 4) };
            man.Objects.Add(obj);
            FloorObject? fo = null;
            var props = new BattleColProps(man, obj, node => works.MakeRecord(node, col, fo!.Records, 0x800, 0, 0x23C000),
                () => (false, false));
            fo = new FloorObject { Floor = f, Col = col, Obj = obj, Props = props };
            _floors.Add(fo);
        }
        floors.TopContact = f => _floors.FirstOrDefault(o => o.Floor == f)?.StoodOn ?? false;   // floor +0x78 bit 0
        floors.ResetCollision = f => _floors.FirstOrDefault(o => o.Floor == f)?.Props.Reset();
    }

    private FloorObject? OfRecord(BattleHitBox? r) => r is null ? null : _floors.FirstOrDefault(o => o.Records.Contains(r));

    /// <summary>The motions (0xA0000, FUN_0201C118: evaluate at the current time, then advance): the floor
    /// motion's collision props. A changed motion (FUN_02023894) restarts at frame 0; a motion holds its last frame
    /// unless its loop flag (bit 0) is set.</summary>
    public void ApplyMotions()
    {
        foreach (var o in _floors)
        {
            int id = o.Floor.CurrentMotion;
            if (id != o.Motion) { o.Motion = id; o.Starts++; o.Frame = 0; }
            if (_motions(id) is not { } set) continue;
            var m = set.Motions.FirstOrDefault(x => x.Id == id) ?? set.Motions.FirstOrDefault();
            if (m is null) continue;
            o.Props.Apply(set, m.Id, o.Starts, o.Frame);
            if (o.Frame < m.Length) o.Frame++;
            else if (m.Loop) o.Frame = 0;
        }
    }

    /// <summary>
    /// The floor part of FUN_0207F480 (task 0x9E000, before the dispatch): list +0x98; each floor's +0x78 reset
    /// (bit 0 cleared) and +0x7C / +0x80; per collision object of <paramref name="riders"/> the +0x10 list emptied,
    /// +0x84 = 0x7FFFFFFF and the post-reset +0x78 ((+0x78 &amp; 0xECBFC800) | (+0x78 &amp; 0x30F) &lt;&lt; 4) that
    /// FUN_02080660 reads. Call it before anything applies that reset to the objects' own +0x78.
    /// </summary>
    public void BeginHitPass(IEnumerable<BattleHitObject> riders)
    {
        _list98.Clear();
        _landed.Clear();
        _work.Clear();
        foreach (var o in _floors)
        {
            o.StoodOn = false;
            var node = o.Records.FirstOrDefault()?.Node;
            // FUN_0207F480 skips objects with +0x40 & 0x300 for every list; FUN_0207FBB4: node on with rects
            if ((o.Col.Flags40 & 0x300) == 0 && node is { Count: > 0 } && (node.Flags18 & 1) != 0) _list98.Add(o);
            if (node is not null)
            {
                o.Top = o.Floor.Move.Y + (node.Cur.Y - node.Cur.HalfHeight) * 0x100;
                o.PrevTop = o.Floor.Move.PrevY + (node.Prev.Y - node.Prev.HalfHeight) * 0x100;
            }
        }
        foreach (var c in riders)
            _work[c] = ([], 0x7FFFFFFF, (c.Flags78 & 0xECBFC800) | (c.Flags78 & 0x30F) << 4, c.Flags78);
    }

    /// <summary>The floor contacts of FUN_0207FBD0's second loop for one object of list +0x58 (see the class
    /// summary); returns nothing, the other contacts are left to the existing dispatch (which skips +0x14 bit 0x800).</summary>
    public void Route(BattleHitObject col, BattleColObj obj)
    {
        if ((col.Flags40 & 0x300) != 0 || (col.Flags34 & 0x10800) != 0) return;
        bool rising = (col.Move.Flags & 0x10) != 0;
        foreach (var c in obj.Contacts)
        {
            if ((c.Flags & 0x20) != 0) continue;
            if (c.A.Record is not { } ra || c.B.Record is not { } rb) continue;
            if ((rb.Flags14 & 0x800) == 0 || rising) continue;
            if ((ra.Flags18 & 0x10) != 0) Touch(col, c);
            else if ((ra.Flags14 & BattleHitBox.HurtBox) != 0 && (c.Flags & 4) != 0) Touch(col, c);
        }
    }

    /// <summary>
    /// FUN_02080660(manager, obj, contact): nothing when the floor's record (+0x28) is already one of +0x98 or +0x78
    /// has bit 0x80000. With +0x78 bit 0x10 clear: when either of the object's x ± 4 px edges is within the floor's
    /// x range, and the floor's top is within [bottom − slack, bottom] (slack 0x1000, or 0 / 0x300 when +0x78 has 0x20
    /// and the floor's move lacks flag 0x10: 0x300 with +0x78 bit 0x2000), or within [last bottom, bottom], or the floor's
    /// last top is within [last bottom, bottom] (pixels): without +0x78 bit 0x20000 the floor joins the +0x10 list with
    /// dy = top − bottom (+0x84 = the smallest dy; +0x78 bit 0x40000 cleared), with it every free +0x98 slot gets the
    /// record. With +0x78 bit 0x10 and without 0x40000: +0x98 = +0x94, +0x78 |= 0x40000, +0x9E = 0.
    /// </summary>
    private void Touch(BattleHitObject obj, BattleContact c)
    {
        if (OfRecord(c.B.Record) is not { } fo || !_work.TryGetValue(obj, out var w)) return;
        short rec = fo.Floor.Record;                                                // record +0x28 = object +0xA0
        for (int i = 0; i < 2; i++)
            if (obj.FloorRec98[i] >= 0 && obj.FloorRec98[i] == rec) return;
        uint r78 = w.R78;
        if ((r78 & 0x80000) != 0) return;
        if ((r78 & 0x10) == 0)
        {
            var a = c.A; var b = c.B;
            var m = obj.Move; var fm = fo.Floor.Move;
            int bottom = m.Y + (a.Cur.Y + a.Cur.HalfHeight) * 0x100;
            int top = fm.Y + (b.Cur.Y - b.Cur.HalfHeight) * 0x100;
            int objL = m.X - 0x400, objR = m.X + 0x400;
            int fl = fm.X + (b.Cur.X - b.Cur.HalfWidth) * 0x100, fr = fm.X + (b.Cur.X + b.Cur.HalfWidth) * 0x100;
            if ((objL < fl || fr < objL) && (objR < fl || fr < objR)) return;
            int slack = (r78 & 0x20) == 0 || (fm.Flags & 0x10) != 0 ? 0x1000 : (r78 & 0x2000) == 0 ? 0 : 0x300;
            int lo = (bottom - slack) >> 8, topPx = top >> 8, botPx = bottom >> 8;
            if (lo > topPx || topPx > botPx)
            {
                int prevBot = (m.PrevY + (a.Prev.Y + a.Prev.HalfHeight) * 0x100) >> 8;
                if (topPx < prevBot || botPx < topPx)
                {
                    int prevTop = (fm.PrevY + (b.Prev.Y - b.Prev.HalfHeight) * 0x100) >> 8;
                    if (prevBot > prevTop || prevTop > botPx) return;
                }
            }
            if ((r78 & 0x20000) == 0)
            {
                int dy = top - bottom;
                w.Under.Add((fo, dy));
                if (dy < w.Min) w.Min = dy;
                w.R78 = r78 & 0xFFFBFFFF;
            }
            else
                for (int i = 0; i < 2; i++)
                    if (obj.FloorRec98[i] < 0) obj.FloorRec98[i] = rec;
        }
        else if ((r78 & 0x40000) == 0)
        {
            for (int i = 0; i < 2; i++) obj.FloorRec98[i] = obj.FloorRec94[i];
            w.R78 = r78 | 0x40000;
            obj.Byte9E = 0;
        }
        _work[obj] = w;
    }

    /// <summary>
    /// FUN_020802D0 for one object of list +0x80 (taken before the reset: +0x78 &amp; 0xE0000 = 0, move flag 0x10 clear,
    /// +0x34 &amp; 0x7FF ≠ 0). Each floor of its +0x10 list with dy ≤ +0x84 goes into a free +0x90 slot (+0x98 = −1,
    /// +0x9C = 0xC); the nearest floor top (top − y ≤ 0x400, the last one on a tie) is chosen. Then each of last frame's
    /// records (+0x94) that is not an object floor (FUN_0207D310 → FUN_0216293C kind, FUN_0207D200 → FUN_0207E338
    /// case 2 ≠ 0xC) and is nearer (or the floor's move has flag 4) puts the object on that record instead (x = previous
    /// x, y = record y − (body box y + half-height) · 0x100). Otherwise it lands on the floor: +0x78 |= 0x202 (and the
    /// floor's +0x78 bit 0 when the object is a character: +0x34 &amp; 0xF ≠ 0 and +0x34 &amp; 0xFFFFF0 = 0), FUN_020804E8
    /// (previous = current, y = top − 1 − (box y + half-height) · 0x100, move flag 0x100) and a kind-0 joint.
    /// </summary>
    /// <param name="recordBox">FUN_0216293C: the record's kind (+0x14) and box; −1 out of range.</param>
    /// <param name="bodyBox">The object's +0x70 box (null when it has none).</param>
    public void Land(BattleHitObject obj, BattleBox? bodyBox, Func<int, int[], int> recordBox)
    {
        if (!_work.TryGetValue(obj, out var w)) return;
        if ((obj.Flags40 & 0x300) != 0 || (w.Pre78 & 0xE0000) != 0 || (obj.Move.Flags & 0x10) != 0
            || (obj.Flags34 & 0x7FF) == 0) return;
        var m = obj.Move;
        FloorObject? best = null;
        int bestDy = 0x400, bestTop = 0;
        foreach (var (fo, dy) in w.Under)
        {
            if (dy <= w.Min)
            {
                short rec = fo.Floor.Record;
                for (int i = 0; i < 2; i++)
                {
                    if (obj.FloorRec90[i] == rec) break;
                    if (obj.FloorRec90[i] < 0)
                    {
                        obj.FloorRec90[i] = rec;
                        obj.FloorRec98[i] = -1;
                        obj.FloorKind9C[i] = 0xC;
                        break;
                    }
                }
            }
            int d = fo.Top - m.Y;
            if (bestDy >= d) { bestTop = fo.Top; bestDy = d; best = fo; }
        }
        if (best is null) return;
        short stageRec = -1;
        var box = new int[4];
        for (int i = 0; i < 2; i++)
        {
            short r = obj.FloorRec94[i];
            if (r < 0) continue;
            int kind = recordBox(r, box);
            if (kind == 0xC) continue;                                            // FUN_0207E338 case 2
            int d = box[1] - m.Y;
            if ((best.Floor.Move.Flags & 4) == 0 && bestDy <= d) continue;
            bestDy = d;
            stageRec = r;
            bestTop = box[1];
            m.X = m.PrevX;
            m.Y = bodyBox is { } bb ? box[1] - (bb.Y + bb.HalfHeight) * 0x100 : box[1];
        }
        if (stageRec != -1) return;
        _landed.Add(obj);
        if ((obj.Flags34 & 0xF) != 0 && (obj.Flags34 & 0xFFFFF0) == 0) best.StoodOn = true;
        int y = bodyBox is { } b2 ? bestTop - 1 - (b2.Y + b2.HalfHeight) * 0x100 : bestTop - 1;
        m.PrevX = m.X; m.PrevY = m.Y;                                             // FUN_020804E8
        m.Y = y;
        m.Flags |= BattleMoveObject.FlagKeepPrevious;
        if (Pool?.Take() != false) _joints.Add((best, obj));                      // FUN_0207BEF4(floor, obj, 0); 0 when the pool is empty
    }

    /// <summary>+0x78 bits 0x202 FUN_020802D0 set this frame (the stage contact then keeps the object grounded).</summary>
    public uint LandedBits(BattleHitObject obj) => _landed.Contains(obj) ? 0x202u : 0;

    /// <summary>The kind-0 joints of the joint task FUN_0207C190 (0xA2000, after the move step): a new joint moves the
    /// rider by the floor's move this frame (+0xC − +0x14, +0x10 − +0x18) and is marked done; a done joint is freed on
    /// the next run, so each joint acts once.</summary>
    public void Carry()
    {
        Pool?.Release(_carried);                                                  // last run's done joints → +0x20
        _carried = _joints.Count;
        foreach (var (fo, rider) in _joints)
        {
            var f = fo.Floor.Move;
            rider.Move.X += f.X - f.PrevX;
            rider.Move.Y += f.Y - f.PrevY;
        }
        _joints.Clear();
    }

    /// <summary>
    /// FUN_0207E148(manager, x, y, out box) (24.8 px): the object floor of list +0x98 with the smallest top among those
    /// whose top (px) is at or below y and whose x range (exclusive, px) contains x; then the stage grid
    /// (FUN_02162AD4). No grid floor → −1 even when an object floor is there; the object floor wins when its top is
    /// above the grid floor's y: record = object +0xA0, kind 0xC (result +0xA0 | 0xC0000), y = its top.
    /// </summary>
    public (short Record, sbyte Kind, int FloorY) FloorUnder(int x, int y, (short Record, sbyte Kind, int FloorY) grid)
    {
        int best = int.MaxValue;
        FloorObject? hit = null;
        foreach (var o in _list98)
        {
            if (o.Obj.Body is not { } n) continue;
            var fm = o.Floor.Move;
            int l = fm.X + (n.Cur.X - n.Cur.HalfWidth) * 0x100, r = fm.X + (n.Cur.X + n.Cur.HalfWidth) * 0x100;
            int t = fm.Y + (n.Cur.Y - n.Cur.HalfHeight) * 0x100;
            if (y >> 8 <= t >> 8 && l >> 8 < x >> 8 && x >> 8 < r >> 8 && t < best) { best = t; hit = o; }
        }
        if (grid.Record == -1) return (-1, -1, 0);
        if (hit is null || grid.FloorY <= best) return grid;
        return (hit.Floor.Record, 0xC, best);
    }

    /// <summary>0x0207E06C(manager, x, y): like <see cref="FloorUnder"/> with inclusive x bounds, against the grid's
    /// 0x02162A80 record (its y from FUN_0216293C): the object floor's record (+0xA0) when it is above, else the grid's.</summary>
    public short RecordUnder(int x, int y, short gridRecord, Func<int, int> recordY)
    {
        int best = int.MaxValue;
        FloorObject? hit = null;
        foreach (var o in _list98)
        {
            if (o.Obj.Body is not { } n) continue;
            var fm = o.Floor.Move;
            int t = fm.Y + (n.Cur.Y - n.Cur.HalfHeight) * 0x100;
            if (y >> 8 <= t >> 8 && (fm.X + (n.Cur.X - n.Cur.HalfWidth) * 0x100) >> 8 <= x >> 8
                && x >> 8 <= (fm.X + (n.Cur.X + n.Cur.HalfWidth) * 0x100) >> 8 && t < best) { best = t; hit = o; }
        }
        if (gridRecord == -1) return -1;
        if (hit is null || recordY(gridRecord) <= best) return gridRecord;
        return hit.Floor.Record;
    }
}
