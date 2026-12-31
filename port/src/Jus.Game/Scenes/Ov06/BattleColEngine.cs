using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>A collision work / engine node (Battle_ColObjAddColWork main 0x0207B11C, 100 bytes).</summary>
public sealed class BattleColNode
{
    public required BattleColObj Obj;            // +0x20
    public ushort Count;                         // +0xC: rects in use
    public short Type;                           // +0xE
    public uint Mask10, Mask14;                  // +0x10 = record +0x14, +0x14 = record +0x1C (FUN_0207D440)
    /// <summary>+0x18: 0x20 created, 1 on (FUN_0207B2D0), 2 off, 4 touched this frame, 0x10 delete, 0x40 no origin
    /// union, 0x80 contacts get pair flag 0x10.</summary>
    public byte Flags18 = 0x20;
    public BattleHitBox? Record;                 // +0x1C
    public BattleBox Cur, Prev;                  // +0x2C / +0x34 (relative to the object position, px)
    public readonly BattleBox[] Rects = new BattleBox[5];   // +0x3C, 8 bytes each (100-byte work)
    /// <summary>The work-table entry index of the prop block that owns this node (node +0x24 → entry).</summary>
    public int Entry = -1;
}

/// <summary>A contact record (0x14 bytes, pool of 0xC0 in Battle_ColManCreate 0x0207AD3C): +8 node A, +0xC node B,
/// +0x10 flags (2 rect contact, 6 node contact, 1 continuing, 0x10 notify, 0x20 ended), +0x11 / +0x12 rect indices.</summary>
public sealed class BattleContact
{
    public required BattleColNode A, B;
    public byte Flags, RectA, RectB;
}

/// <summary>A collision object (Battle_ColObjCreate main 0x0207AEDC, 0x40 bytes): its works (+8), its contact list
/// (+0x10), the display node it follows (+0x18) and the owner (+0x28, the battle collision object).</summary>
public sealed class BattleColObj
{
    public short LatchedX, LatchedY; // native +0x34/+0x36, sampled by FUN_0207B414
    public required BattleHitObject Owner;                        // +0x28
    /// <summary>The display node position (20.12), FUN_0207AFDC. Battle_ColObjCreate takes it once at the creation (+0x34 / +0x36), so
    /// an object without works keeps the position it was created at.</summary>
    public required Func<(int X, int Y)> Position
    {
        get;
        init { field = value; Latch(); }
    }
    public void Latch()
    {
        var (x, y) = Position();
        (LatchedX, LatchedY) = ((short)BattleColManager.Px(x), (short)BattleColManager.Px(y));
    }
    public readonly List<BattleColNode> Works = [];               // +8
    public readonly LinkedList<BattleContact> Contacts = new();   // +0x10
    /// <summary>+0x70 / +0x74 of the owner: the node whose box is the body box (FUN_0207D440).</summary>
    public BattleColNode? BodyNode;
    /// <summary>+0x70 points at the empty box 0x02092E50: the body node was removed (FUN_0207D858). It is not 0, so only a
    /// hurt box becomes the body box again.</summary>
    public bool BodyRemoved;
    /// <summary>FUN_0207F480 at 0x0207F9E0, per hit pass for a field object (owner +0x34 &amp; 0x2000 without 0x1000): with no record
    /// left it has no body box at all (+0x70 = +0x74 = 0, so the CPU does not walk round it); without a body box it takes the
    /// first record's node.</summary>
    public void UpdateFieldBody(BattleColNode? first)
    {
        if (first is null) { BodyNode = null; BodyRemoved = false; }
        else if (Body is null) BodyNode = first;
    }
    /// <summary>The boxes +0x70 / +0x74 point at (null = 0: the object never had a box).</summary>
    public (BattleBox Cur, BattleBox Prev)? Body => BodyNode is { } n ? (n.Cur, n.Prev) : BodyRemoved ? (default, default) : null;
}

/// <summary>
/// The battle collision engine (main module, BattleCol.cpp): manager Battle_ColManCreate 0x0207AD3C, whose task
/// (priority 0x9D000, after the characters' 0x85000) runs FUN_0207B3EC:
/// <list type="bullet">
/// <item>FUN_0207B414: per node that is on (+0x18 bit 1, count ≠ 0, bit 2 clear): previous box = current; current =
/// rect 0 or the union of the rects; unless +0x18 bit 0x40, the box is extended to contain the object's origin; the
/// node goes into the 4×4 grid of 256-px buckets it covers (at most 0x180 entries).</item>
/// <item>FUN_0207B7F0: per bucket, every ordered node pair A ≠ B with (A +0x14 &amp; B +0x10) = 0 whose boxes overlap
/// (|Δ| ≤ half sum) gets a contact per overlapping rect pair (flags 2) and one node contact (flags 6), | 0x10 when
/// either node has +0x18 bit 0x80 (FUN_0207ACB8: from the pool, appended to A's object list).</item>
/// <item>FUN_0207BAC8: per object list, duplicates of an older contact (same A, B and bit 4) are freed and the older
/// one gets bit 1 (continuing); a contact not renewed is freed (or flagged 0x21 when it has 0x10); renewed
/// nodes get +0x18 bit 4; bit 2 is cleared.</item>
/// </list>
/// Node deletion (+0x18 bit 0x10, FUN_0207B274 / FUN_0207B1C0) comes from the props reset (BattleColProps.Reset).
/// </summary>
public sealed class BattleColManager
{
    public const int PoolSize = 0xC0, MaxBucketEntries = 0x180;
    /// <summary>+0x98: the node masks a props reset deletes (FUN_0207B274: node +0x10 &amp; this ≠ 0), set to 0x50000000 by
    /// Battle_ColPrmManCreate 0x0207C4C0 (its first argument is this manager, DAT_0214BE08); no other writer. Of the
    /// per-type masks 0x0209FB84 that is types 1, 2 and 12.</summary>
    public uint DeleteMask { get; init; } = 0x50000000;
    /// <summary>FUN_0207D858's call FUN_0207C070(owner +0x64) for a removed record with +0x14 bit 0x1000000 (the owner's
    /// held kind-2 joint; BattleMapGrips.ReleaseHeld).</summary>
    public Action<BattleHitObject>? ReleaseHeld { get; set; }
    public readonly List<BattleColObj> Objects = [];               // +8
    private int _free = PoolSize;                                  // the pool's free list (+0)
    private readonly List<BattleColNode>[] _buckets = [.. Enumerable.Range(0, 16).Select(_ => new List<BattleColNode>())];

    /// <summary>The 20.12 → px conversion of FUN_0207B414 / FUN_0207B7F0: ((v + rounding) · 0x10) &gt;&gt; 0x10.</summary>
    internal static int Px(int v) => ((v + (int)((uint)(v >> 11) >> 20)) * 0x10) >> 0x10;

    /// <summary>Battle_ColObjAddColWork 0x0207B11C: a new node of <paramref name="type"/>, its record from the add-work
    /// callback (FUN_0207D440), node +0x10 / +0x14 = record +0x14 / +0x1C.</summary>
    public BattleColNode AddWork(BattleColObj obj, short type, Func<BattleColNode, BattleHitBox> addWork)
    {
        var node = new BattleColNode { Obj = obj, Type = type };
        obj.Works.Add(node);
        var rec = addWork(node);
        node.Record = rec;
        rec.Node = node;
        node.Mask10 = rec.Flags14;
        node.Mask14 = rec.Flags1C;
        return node;
    }

    /// <summary>FUN_0207B2D0(node, on): bit 1 on; off also frees its contacts (FUN_0207BC2C).</summary>
    public void SetOn(BattleColNode node, bool on)
    {
        if ((node.Flags18 & 0x20) == 0) return;
        if (on) { node.Flags18 |= 1; return; }
        node.Flags18 &= 0xFE;
        FreeContactsOf(node);
    }

    /// <summary>FUN_0207B000(man, obj) (from FUN_0207CB58, the object manager's release): the contacts of the object's
    /// nodes go back to the pool (FUN_0207AD04 / FUN_0207BC2C), its nodes are freed, then the object.</summary>
    public void RemoveObject(BattleColObj obj)
    {
        foreach (var n in obj.Works) { FreeContactsOf(n); n.Flags18 &= 0xDE; }
        _free += obj.Contacts.Count;
        obj.Contacts.Clear();
        obj.Works.Clear();
        obj.BodyNode = null;
        Objects.Remove(obj);
    }

    /// <summary>FUN_0207B1C0(collision object, node): only for a created node (+0x18 bit 0x20); its own callback +0x28
    /// (the props entry's 0x0207A068: entry node = 0), the object's +0x20 callback = FUN_0207D858 (set by 0x0207C988) on
    /// the node's record, FUN_0207BC2C (its contacts back to the pool) and FUN_0207AC70 (the node freed).
    /// FUN_0207D858(obj, node, record): with record +0x14 bit 0x1000000 and owner +0x64 set, FUN_0207C070(+0x64); the
    /// record leaves the frame list DAT_0214BE10 + 0x70 (built and read only inside FUN_0207F480's pass, which the port
    /// rebuilds per frame, so nothing to do here); the owner's body boxes +0x70 / +0x74 pointing at this node's boxes become
    /// the empty box 0x02092E50 (<see cref="BattleColObj.BodyRemoved"/>); the record is unlinked from the owner's list +8 and pooled.</summary>
    public void RemoveWork(BattleColObj obj, BattleColNode node)
    {
        if ((node.Flags18 & 0x20) == 0) return;
        if (node.Record is { } rec)
        {
            if ((rec.Flags14 & 0x1000000) != 0) ReleaseHeld?.Invoke(rec.Owner);
            rec.List?.Remove(rec);
            rec.List = null;
            rec.Node = null;
        }
        FreeContactsOf(node);
        node.Flags18 &= 0xDE;
        obj.Works.Remove(node);
        if (obj.BodyNode == node) { obj.BodyNode = null; obj.BodyRemoved = true; }
    }

    /// <summary>FUN_0207BC2C: every contact with this node as A or B goes back to the pool.</summary>
    private void FreeContactsOf(BattleColNode node)
    {
        foreach (var o in Objects)
            for (var c = o.Contacts.First; c is not null;)
            {
                var next = c.Next;
                if (c.Value.A == node || c.Value.B == node) { o.Contacts.Remove(c); _free++; }
                c = next;
            }
    }

    /// <summary>FUN_0207ACB8.</summary>
    private BattleContact? NewContact(BattleColNode a, BattleColNode b)
    {
        if (_free == 0) return null;
        _free--;
        var c = new BattleContact { A = a, B = b };
        a.Obj.Contacts.AddLast(c);
        return c;
    }

    /// <summary>FUN_0207B3EC.</summary>
    public void Step()
    {
        Broad();
        Narrow();
        Settle();
    }

    /// <summary>FUN_0207B414.</summary>
    private void Broad()
    {
        foreach (var b in _buckets) b.Clear();
        int entries = 0;
        foreach (var obj in Objects)
        {
            if (obj.Works.Count == 0) continue;                                    // +8 = 0: the position is not taken either
            var (wx, wy) = obj.Position();
            obj.Latch();
            foreach (var n in obj.Works.ToArray())
            {
                byte f = n.Flags18;
                if ((f & 0x10) != 0) continue;                                    // deletion: not translated (never requested)
                n.Flags18 = (byte)(f & 0xFB);
                if ((f & 1) == 0 || n.Count == 0 || (f & 2) != 0) continue;
                n.Prev = n.Cur;
                if (n.Count == 1) n.Cur = n.Rects[0];
                else
                {
                    var r0 = n.Rects[0];
                    int l = r0.X - r0.HalfWidth, rr = r0.X + r0.HalfWidth, t = r0.Y - r0.HalfHeight, bb = r0.Y + r0.HalfHeight;
                    for (int i = 1; i < n.Count; i++)
                    {
                        var r = n.Rects[i];
                        l = Math.Min(l, r.X - r.HalfWidth); t = Math.Min(t, r.Y - r.HalfHeight);
                        rr = Math.Max(rr, r.X + r.HalfWidth); bb = Math.Max(bb, r.Y + r.HalfHeight);
                    }
                    short hw = (short)((rr - l) >> 1), hh = (short)((bb - t) >> 1);
                    n.Cur = new BattleBox((short)(l + hw), (short)(t + hh), hw, hh);
                }
                int px = Px(wx), py = Px(wy);
                int left = n.Cur.X + px - n.Cur.HalfWidth, right = n.Cur.HalfWidth + n.Cur.X + px;
                int bottom = n.Cur.Y + py, top = bottom - n.Cur.HalfHeight;
                bottom = n.Cur.HalfHeight + bottom;
                if ((n.Flags18 & 0x40) == 0)
                {
                    if (px < left) left = px;
                    if (py < top) top = py;
                    if (right < px) right = px;
                    short cy, hh;
                    if (bottom < py)
                    {
                        hh = (short)((py - top) >> 1);
                        cy = (short)((short)(top + hh) - (short)py);
                        hh = (short)-cy;
                        bottom = py;
                    }
                    else
                    {
                        hh = (short)((bottom - top) >> 1);
                        cy = (short)((short)(top + hh) - (short)py);
                    }
                    short hw = (short)(((right - left) + 1) >> 1);
                    n.Cur = new BattleBox((short)((short)(left + hw) - (short)px), cy, hw, hh);
                }
                int x0 = Math.Clamp(left >> 8, 0, 3), y0 = Math.Clamp(top >> 8, 0, 3);
                int x1 = Math.Clamp(right >> 8, 0, 3), y1 = Math.Clamp(bottom >> 8, 0, 3);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        if (entries < MaxBucketEntries)
                        {
                            entries++;
                            _buckets[(x + y * 4) & 0xFFFF].Add(n);
                        }
            }
        }
    }

    private static (int X, int Y) NodePx(BattleColNode n)
    {
        var (x, y) = n.Obj.Position();
        return (Px(x), Px(y));
    }

    /// <summary>FUN_0207B7F0.</summary>
    private void Narrow()
    {
        foreach (var bucket in _buckets)
            foreach (var a in bucket)
            {
                var (ax, ay) = NodePx(a);
                foreach (var b in bucket)
                {
                    if (a == b || (a.Mask14 & b.Mask10) != 0) continue;
                    var (bx, by) = NodePx(b);
                    if (Math.Abs(a.Cur.X + ax - (b.Cur.X + bx)) > a.Cur.HalfWidth + b.Cur.HalfWidth) continue;
                    if (Math.Abs(a.Cur.Y + ay - (b.Cur.Y + by)) > a.Cur.HalfHeight + b.Cur.HalfHeight) continue;
                    bool notify = (a.Flags18 & 0x80) != 0 || (b.Flags18 & 0x80) != 0;
                    for (int i = 0; i < a.Count; i++)
                        for (int j = 0; j < b.Count; j++)
                        {
                            var ra = a.Rects[i]; var rb = b.Rects[j];
                            if (Math.Abs(ra.X + ax - (rb.X + bx)) > ra.HalfWidth + rb.HalfWidth) continue;
                            if (Math.Abs(ra.Y + ay - (rb.Y + by)) > ra.HalfHeight + rb.HalfHeight) continue;
                            if (NewContact(a, b) is { } c)
                            {
                                c.Flags = (byte)(2 | (notify ? 0x10 : 0));
                                c.RectA = (byte)i; c.RectB = (byte)j;
                            }
                        }
                    if (NewContact(a, b) is { } nc)
                    {
                        nc.Flags = (byte)(6 | (notify ? 0x10 : 0));
                        nc.RectA = nc.RectB = 0xFF;
                    }
                }
            }
    }

    /// <summary>FUN_0207BAC8.</summary>
    private void Settle()
    {
        foreach (var obj in Objects)
        {
            var list = obj.Contacts;
            for (var rn = list.First; rn is not null;)
            {
                var r = rn.Value;
                r.Flags &= 0xFE;
                var next = rn.Next;
                if (r.A.Record is not null && r.B.Record is not null)
                {
                    for (var qn = list.First; qn is not null;)
                    {
                        var qnext = qn.Next;
                        var q = qn.Value;
                        if (qn != rn && q.B == r.B && q.A == r.A && ((r.Flags & 4) != 0) == ((q.Flags & 4) != 0))
                        {
                            if ((r.Flags & 2) == 0) r.Flags |= 1;
                            if (next == qn) next = qnext;
                            list.Remove(qn); _free++;
                        }
                        qn = qnext;
                    }
                    if ((r.Flags & 3) == 0)
                    {
                        if ((r.Flags & 0x10) == 0) { list.Remove(rn); _free++; rn = next; continue; }
                        r.Flags |= 0x21;
                    }
                    else
                    {
                        r.A.Flags18 |= 4;
                        r.B.Flags18 |= 4;
                    }
                    if ((r.Flags & 2) != 0) r.Flags &= 0xFD;
                }
                else { list.Remove(rn); _free++; }
                rn = next;
            }
        }
    }
}

/// <summary>
/// The collision props of one object (BattleProp.cpp, Battle_CharaPropInit 0x0207AA7C: CollisionType0–6
/// 0x0207A2A8, CollisionEnable0–6 0x0207A3CC, CollisionRect0–6 0x0207A54C). The block (object +0x10) has 7 slots
/// of 0x10 bytes {+4 rect l, t, r, b; +0xC type; +0xE bit 7 on, bits 0–5 work entry; +0xF bit 7 initialised,
/// bit 6 rect set, bits 0–5 rect index} and at +0x70 a table of 8 works {node, type, count}. Slots of the same type
/// share one work, one rect each.
/// </summary>
public sealed class BattleColProps
{
    public const int Slots = 7, Entries = 8;
    private readonly short[] _l = new short[Slots], _t = new short[Slots], _r = new short[Slots], _b = new short[Slots];
    private readonly short[] _type = new short[Slots];
    private readonly bool[] _on = new bool[Slots], _init = new bool[Slots], _rectSet = new bool[Slots];
    private readonly int[] _entry = new int[Slots], _rect = new int[Slots];
    private readonly BattleColNode?[] _work = new BattleColNode?[Entries];
    private readonly short[] _workType = new short[Entries];
    private readonly ushort[] _workCount = new ushort[Entries];

    private readonly BattleColManager _man;
    private readonly BattleColObj _obj;                       // block +0xD0
    private readonly Func<BattleColNode, BattleHitBox> _addWork;
    private readonly Func<(bool X, bool Y)> _flip;

    /// <summary>Battle_CharaPropChrInit 0x0207A744: the block is zeroed, every work entry's type = 0xFFFF, +0xD0 = the
    /// collision object.</summary>
    public BattleColProps(BattleColManager man, BattleColObj obj, Func<BattleColNode, BattleHitBox> addWork, Func<(bool X, bool Y)> flip)
    {
        _man = man; _obj = obj; _addWork = addWork; _flip = flip;
        Array.Fill(_workType, (short)-1);
    }

    public BattleColNode? Work(int entry) => _work[entry];

    /// <summary>FUN_02079DFC: first use of a slot.</summary>
    private void Init(int s)
    {
        if (_init[s]) return;
        _entry[s] = 0x3F; _rect[s] = 0x3F; _type[s] = -1; _on[s] = false; _init[s] = true;
    }

    private static int S6(int v) => v == 0x3F ? -1 : v;

    /// <summary>BattleProp_0209f96c::vfunc_09 0x0207A2F4.</summary>
    public void SetType(int s, short v)
    {
        Init(s);
        if (_type[s] == v) return;
        if (_on[s] && S6(_rect[s]) != -1)
        {
            Remove(s);
            _type[s] = v;
            Add(s);
            return;
        }
        if (_on[s] && S6(_rect[s]) == -1)
        {
            _type[s] = v;
            Add(s);
            return;
        }
        _type[s] = v;
    }

    /// <summary>BattleProp_0209fa18::vfunc_09 0x0207A424.</summary>
    public void SetEnable(int s, bool v)
    {
        Init(s);
        if (_on[s] == v) return;
        _on[s] = v;
        if (_type[s] == -1 || !_rectSet[s]) return;
        if (_on[s] && S6(_rect[s]) == -1) { Add(s); return; }
        if (S6(_rect[s]) == -1) return;
        Remove(s);
    }

    /// <summary>BattleProp_0209f8c4::vfunc_09 0x0207A5A4 (called through FUN_0207A658 only when the key changed).</summary>
    public void SetRect(int s, short l, short t, short r, short b)
    {
        Init(s);
        _l[s] = l; _t[s] = t; _r[s] = r; _b[s] = b;
        _rectSet[s] = true;
        if (!_on[s] || _type[s] == -1) return;
        if (S6(_rect[s]) == -1) { Add(s); return; }
        PutRect(s);
    }

    /// <summary>FUN_0207AA20 (from FUN_02083950, the facing change): every slot with a rect index puts its rect again
    /// with the node's new flip (FUN_02079E40).</summary>
    public void Reflip()
    {
        for (int s = 0; s < Slots; s++)
            if (_init[s] && S6(_rect[s]) != -1) PutRect(s);
    }

    /// <summary>FUN_0207A878 (the props reset before a motion change: the characters' FUN_02157450, the items, gimmicks…): every slot off (+0xE bit 7),
    /// its rect unset (+0xF bit 6) and no rect index (0x3F; the slot's binding gets vfunc 0xD8(0)); every work's rect count 0
    /// (FUN_0207B274(node, 0)) and kept for eviction (0x8000), except a node whose +0x10 meets the manager's +0x98
    /// (<see cref="BattleColManager.DeleteMask"/>): FUN_0207B274 sets its +0x18 bit 0x10 and returns 1, the node is
    /// deleted (FUN_0207B1C0) and the entry is zeroed with type 0xFFFF.</summary>
    public void Reset()
    {
        for (int s = 0; s < Slots; s++)
        {
            _on[s] = false;
            _rectSet[s] = false;
            _rect[s] = 0x3F;
        }
        for (int e = 0; e < Entries; e++)
        {
            if (_work[e] is not { } w) continue;
            if ((w.Flags18 & 0x20) != 0)
            {
                w.Count = 0;
                if ((_man.DeleteMask & w.Mask10) != 0)
                {
                    w.Flags18 |= 0x10;
                    _man.RemoveWork(_obj, w);                                       // FUN_0207B1C0(block +0xD0, node)
                    _work[e] = null;                                                // FUN_020517FC(entry, 0, 0xC)
                    _workType[e] = -1;
                    _workCount[e] = 0;
                    continue;
                }
            }
            _workCount[e] = 0x8000;
        }
    }

    /// <summary>The rect FUN_0207A658 compares the new key with (rect set and equal → no call).</summary>
    public bool RectEquals(int s, short l, short t, short r, short b) =>
        _rectSet[s] && _l[s] == l && _r[s] == r && _t[s] == t && _b[s] == b;

    /// <summary>FUN_02079E40: the slot's rect into its work's rect index, x / y negated when the display node is
    /// flipped (+0x48 / +0x49).</summary>
    private void PutRect(int s)
    {
        var (fx, fy) = _flip();
        short cx = (short)((fx ? -1 : 1) * (short)((_r[s] + _l[s]) / 2));
        short cy = (short)((fy ? -1 : 1) * (short)((_b[s] + _t[s]) / 2));
        var box = new BattleBox(cx, cy, (short)((_r[s] - _l[s]) / 2), (short)((_b[s] - _t[s]) / 2));
        int e = S6(_entry[s]), ri = S6(_rect[s]);
        if (e >= 0 && ri is >= 0 and < 5 && _work[e] is { } node && (node.Flags18 & 0x20) != 0)
            node.Rects[ri] = box;                                                  // FUN_0207B22C
    }

    /// <summary>FUN_0207A098.</summary>
    private void Add(int s)
    {
        int e = S6(_entry[s]);
        if (e == -1 || _type[s] != _workType[e])
        {
            int empty = -1, evict = -1, found = -1;
            for (int i = 0; i < Entries; i++)
            {
                if (empty == -1 && _work[i] is null) empty = i;
                if ((_workCount[i] & 0x8000) != 0) evict = i;
                if (_workType[i] == _type[s]) { found = i; break; }
            }
            if (found >= 0) e = found;
            else
            {
                if (empty == -1)
                {
                    // FUN_0207B1C0 on the last entry marked 0x8000 (the original indexes entry −1 when none is marked;
                    // FUN_02157450's reset before every motion marks them all, so that does not happen in play)
                    if (evict == -1) throw new InvalidOperationException("collision work table full and no entry marked for eviction");
                    if (_work[evict] is { } evicted) _man.RemoveWork(_obj, evicted);
                    _work[evict] = null;
                    empty = evict;
                }
                e = empty;
                var node = _man.AddWork(_obj, _type[s], _addWork);
                node.Entry = e;
                _work[e] = node;
                _workType[e] = _type[s];
                _workCount[e] &= 0x8000;
            }
            _entry[s] = e;
        }
        int old = _workCount[e] & 0x7FFF;
        _workCount[e] = (ushort)((_workCount[e] & 0x8000) | ((old + 1) & 0x7FFF));
        _rect[s] = old & 0x3F;
        if (_work[e] is { } w) w.Count = (ushort)(_workCount[e] & 0x7FFF);       // FUN_0207B25C
        PutRect(s);
        if ((_workCount[e] & 0x7FFF) == 1 && _work[e] is { } w1) _man.SetOn(w1, true);
    }

    /// <summary>FUN_02079F08.</summary>
    private void Remove(int s)
    {
        int e = S6(_entry[s]);
        if (e < 0) return;
        _workCount[e] = (ushort)((_workCount[e] & 0x8000) | (((_workCount[e] & 0x7FFF) - 1) & 0x7FFF));
        if (_work[e] is { } w) w.Count = (ushort)(_workCount[e] & 0x7FFF);
        if ((_workCount[e] & 0x7FFF) != S6(_rect[s]))
        {
            _workCount[e] &= 0x8000;
            for (int i = 0; i < Slots; i++)
            {
                if (_type[i] != _type[s] || !_on[i]) continue;
                int c = _workCount[e];
                _workCount[e] = (ushort)((c & 0x8000) | (((c & 0x7FFF) + 1) & 0x7FFF));
                _rect[i] = c & 0x3F;
                PutRect(i);
            }
        }
        _rect[s] = 0x3F;
        if ((_workCount[e] & 0x7FFF) == 0 && _work[e] is { } w0) _man.SetOn(w0, false);
    }

    // ---- the motion binder (jus_Class_0209cac0::vfunc_53 0x0201F11C) ----

    private int _motion = int.MinValue, _start = -1;
    /// <summary>This start of the motion is applied already.</summary>
    public bool Bound(int motionId, int startCount) => motionId == _motion && startCount == _start;

    /// <summary>Apply a motion's collision tracks of target 0: at a (re)start every constant track once (vfunc 0x24),
    /// then every frame the keyed tracks at <paramref name="frame"/> — CollisionType / CollisionEnable with the
    /// step evaluator FUN_0201E1E4 (their prop +4 is 0), CollisionRect with its own FUN_0207A658 (set only on a change).
    /// Props the motion does not list keep their values.</summary>
    public void Apply(AlmtMotionSet set, int motionId, int startCount, int frame)
    {
        var d = set.Data;
        bool restart = motionId != _motion || startCount != _start;
        _motion = motionId; _start = startCount;
        foreach (var (target, t) in set.MotionTracks(motionId))
        {
            if (target != 0) continue;
            var name = set.PropertyNames.ElementAtOrDefault(t.Property);
            if (name is null || !name.StartsWith("Collision", StringComparison.Ordinal)) continue;
            int slot = name[^1] - '0';
            if (slot is < 0 or >= Slots) continue;
            bool rect = name.StartsWith("CollisionRect", StringComparison.Ordinal);
            int size = rect ? 8 : 2;
            int at;
            if (!t.Keyed)
            {
                if (!restart) continue;
                at = t.Offset;
            }
            else
            {
                int stride = 2 + ((size + 1) & ~1);
                at = -1;
                for (int p = t.Offset; ; p += stride)
                {
                    int f = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p));
                    if (f == 0xFFFF || f > frame) break;
                    at = p + 2;
                }
                if (at < 0) continue;
            }
            short v0 = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at));
            if (rect)
            {
                short v1 = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at + 2));
                short v2 = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at + 4));
                short v3 = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at + 6));
                if (t.Keyed && RectEquals(slot, v0, v1, v2, v3)) continue;
                SetRect(slot, v0, v1, v2, v3);
            }
            else if (name.StartsWith("CollisionType", StringComparison.Ordinal)) SetType(slot, v0);
            else SetEnable(slot, (v0 & 1) != 0);
        }
    }
}
