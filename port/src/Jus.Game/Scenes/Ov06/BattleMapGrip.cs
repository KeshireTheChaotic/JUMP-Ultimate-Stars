using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The grips (BattleMapItem.cpp: BattleMapGripLoad 0x02166B48, map +0x2C; BattleMapGripInit 0x02166EC8; enable FUN_02166D04;
/// destroy FUN_02166CA8) and how characters hang on them (main BattleCol*.cpp: FUN_0207FBD0's list +0xA0, FUN_020826A0,
/// the kind-2 joints FUN_0207BF50 / FUN_0207C190 / FUN_0207C070 / FUN_0207D180).
/// <list type="bullet">
/// <item>Load: per .mob grip record an object FUN_02083624(BattleMapGripInit, record, 0x10000, 0, 0) — collision +0x34 =
/// 0x10000, so category 8 — at the record's position (24.8 px, FUN_02165438), its move object out of the move manager
/// (FUN_02083A90 → FUN_02082DAC: +0x34 bit 8 cleared), collision +0x6C = the item work's BattlePrmData (chr/col/item.bin),
/// +0x40 |= 8 (FUN_021650B4), props reset (FUN_0207A878), motion 0x300042 + record +8 (item/item01|02.aar) started
/// (vfunc 0x6C), move +0x34 |= 2 (FUN_02165D10), move friction +0x3C = 0, collision +0x78 |= 0x30000.</item>
/// <item>FUN_02166D04(grips, i, on): props reset, motion 0x300042 + image (on) or 0x300044 (off). The walls call it
/// (BattleMapWall.cs, <see cref="BattleMapWalls.GripChanged"/>).</item>
/// <item>Hanging: the grip motions give collision type 7 / 8 records (+0x14 bit 0x10000, table 0x0209FB84); a character's
/// type-9 record has 0x20000. A new contact between the two (FUN_0207FBD0, the else branch of the +0x20000 / +0x10000 test)
/// goes to list +0xA0, and FUN_020826A0 (from FUN_02080C28) hangs the character: when the grip holds no joint (+0x64) and
/// the character was not hit (+0x40 bit 0x10), the character's +0x40 |= 2 (grip node type 7) or 4, effect 0x230003 at the
/// grip, and a kind-2 joint FUN_0207BF50(grip, chara, 2, grip node, chara node, ∓4, 4) in both +0x64. The character's
/// state 0x10 (FUN_0215E534, BattleFighterLink.Grip.cs) reads +0x40 bits 6.</item>
/// <item>The joint (task 0xA2000, FUN_0207C190's first loop, before the kind-0 floor joints): while both nodes are on with
/// rects (FUN_0207C3F8) the character's move position = the grip's + (grip rect 0 + (+0x18, +0x1A)) − the character's
/// rect 0, in px · 0x100; else FUN_0207C070 releases it.</item>
/// </list>
/// </summary>
public sealed class BattleMapGrips
{
    /// <summary>A kind-2 joint (0x20 bytes, the joint manager Battle_ColJointManCreate 0x0207BD40, list +0x10).</summary>
    public sealed class Joint
    {
        public required BattleHitObject Grip;        // +8
        public required BattleHitObject Chara;       // +0xC
        public required BattleColNode GripNode;      // +0x10
        public required BattleColNode CharaNode;     // +0x14
        public short OffX, OffY;                     // +0x18 / +0x1A
        public byte Flags1D;                         // +0x1D: 1 released, 2 / 4 the flags it set
        public required BattleColObj? CharaObj;
    }

    private readonly BattleObjManager _man;
    private readonly BattleObj?[] _grips;
    private readonly BattleGripRecord[] _records;
    private readonly Dictionary<BattleHitObject, Joint> _held = [];               // +0x64 of both objects
    private readonly List<Joint> _joints = [];                                      // joint manager list +0x10

    public IReadOnlyList<BattleObj?> Objects => _grips;
    public IReadOnlyList<Joint> Joints => _joints;
    /// <summary>FUN_0206C7FC(id, x, y, 0).</summary>
    public Action<uint, int, int>? Effect { get; set; }

    /// <summary>BattleMapGripLoad(item work, grip block): null when the block is empty.</summary>
    public static BattleMapGrips? Load(BattleMobFile mob, BattleObjManager man, IReadOnlyList<(DstxBank Bank, AlmtMotionSet Set)> sources,
        BattleColWorks? works) => mob.Grips.Count == 0 ? null : new BattleMapGrips(mob, man, sources, works);

    private BattleMapGrips(BattleMobFile mob, BattleObjManager man, IReadOnlyList<(DstxBank Bank, AlmtMotionSet Set)> sources,
        BattleColWorks? works)
    {
        _man = man;
        _records = [.. mob.Grips];
        _grips = new BattleObj?[_records.Length];
        for (int i = 0; i < _records.Length; i++)
        {
            var r = _records[i];
            var obj = man.Create(o =>
            {
                // FUN_02085AAC(obj, 0x300000, display +0x88, 0x400, 0xA3): the node's DrawPrio binding (+0x64 vfunc 0x10) = 0xA3 << 12
                var node = new BattleStageObjNode(sources) { Visible = true, DrawPrio = 0xA3000 };
                o.SetNode(node);
                return r;
            }, 0x10000, 0, 0, 0, works, _ => (r.X, r.Y));
            if (obj is null) continue;
            var m = obj.Move!;
            man.Moves.Remove(m);                                                      // FUN_02083A90 → FUN_02082DAC
            m.Flags &= ~BattleMoveObject.FlagUnk8;
            obj.Col!.Flags40 |= 8;                                                    // FUN_021650B4(obj, 1)
            obj.Props?.Reset();                                                       // FUN_0207A878
            var n = (BattleStageObjNode)obj.Node!;
            n.Play(r.Image + 0x300042);
            obj.BindMotion();
            n.ClearEnded();                                                           // vfunc 0x6C
            m.Flags |= BattleMoveObject.FlagNoGravity;                                // FUN_02165D10(obj, 1)
            m.FrictionX = m.FrictionY = 0;                                            // move +0x3C = 0 (s16)
            obj.Col.Flags78 |= 0x30000;
            _grips[i] = obj;
        }
    }

    /// <summary>FUN_02166D04(grips, i, on).</summary>
    public void SetEnabled(int i, bool on)
    {
        if ((uint)i >= (uint)_grips.Length || _grips[i] is not { } obj) return;
        obj.Props?.Reset();
        ((BattleStageObjNode)obj.Node!).Play(on ? _records[i].Image + 0x300042 : 0x300044);
        obj.BindMotion();
    }

    /// <summary>The motion of grip i (for tests).</summary>
    public int MotionOf(int i) => (_grips.ElementAtOrDefault(i)?.Node as BattleStageObjNode)?.MotionId ?? -1;

    /// <summary>FUN_020826A0 over list +0xA0 (pairs: A = the character's type-9 record, B = the grip's).</summary>
    public void HangPass(IEnumerable<BattleHitPair> list, Func<BattleHitObject, BattleColObj?> colObjOf)
    {
        foreach (var p in list)
        {
            var grip = p.B.Owner;
            var chara = p.A.Owner;
            if (_held.ContainsKey(grip) || (chara.Flags40 & 0x10) != 0) continue;
            if (p.B.Node is not { } gn || p.A.Node is not { } cn) continue;
            bool left = gn.Type == 7;
            chara.Flags40 |= left ? 2u : 4u;
            short r9 = (short)(left ? -4 : 4);
            Effect?.Invoke(0x230003, grip.Move.X >> 8, grip.Move.Y >> 8);
            if (Attach(grip, chara, gn, cn, r9, 4, colObjOf(chara)) is not { } j) continue;   // +0x64 = 0 (pool empty)
            _held[grip] = j;
            _held[chara] = j;
        }
    }

    /// <summary>FUN_0207BF50(grip, chara, 2, grip node, chara node, x, y): +0x18 = x, negated when the grip's node is not
    /// flipped (node +0x64 +0x48; the grips never flip); the character's move +0x34 |= 0x400 (frozen), its engine nodes
    /// +0x18 |= 0x40 (FUN_0207B3C0), vx = vy = 0; the grip record's +0x18 bit 0x2000 → +0x1D |= 2 and the character's +0x40
    /// |= 0x80, bit 0x10000 → +0x1D |= 4 and +0x44 |= 2.</summary>
    private Joint? Attach(BattleHitObject grip, BattleHitObject chara, BattleColNode gn, BattleColNode cn, short x, short y, BattleColObj? co)
    {
        if (Pool?.Take() == false) return null;                                   // FUN_0207BF50 returns 0
        var j = new Joint { Grip = grip, Chara = chara, GripNode = gn, CharaNode = cn, OffX = (short)-x, OffY = y, CharaObj = co };
        chara.Move.Flags |= 0x400;
        SetNoOrigin(co, true);
        chara.Move.Vx = chara.Move.Vy = 0;
        uint r18 = gn.Record?.Flags18 ?? 0;
        if ((r18 & 0x2000) != 0) { j.Flags1D |= 2; chara.Flags40 |= 0x80; }
        if ((r18 & 0x10000) != 0) { j.Flags1D |= 4; chara.Flags44 |= 2; }
        _joints.Add(j);
        return j;
    }

    /// <summary>FUN_0207B3C0(engine object, on): every node's +0x18 bit 0x40.</summary>
    private static void SetNoOrigin(BattleColObj? co, bool on)
    {
        if (co is null) return;
        foreach (var n in co.Works)
            n.Flags18 = on ? (byte)(n.Flags18 | 0x40) : (byte)(n.Flags18 & ~0x40);
    }

    private static bool Active(BattleColNode n) => (n.Flags18 & 1) != 0 && n.Count != 0;   // FUN_0207C3F8

    /// <summary>FUN_0207C190's first loop (kind-2 joints, task 0xA2000); released joints leave the list (FUN_0207C3A8).</summary>
    public void Step()
    {
        _joints.RemoveAll(j => (j.Flags1D & 1) != 0);
        foreach (var j in _joints.ToArray())
        {
            // FUN_0207C070 appends the joint to the released list (+0x20) at its tail, so its next link is 0 and the loop
            // ends there (FUN_02037B98): the joints after it wait for the next frame
            if (!Active(j.GripNode) || !Active(j.CharaNode)) { Release(j); break; }
            var g = j.Grip.Move;
            var c = j.Chara.Move;
            c.X = g.X + (j.GripNode.Rects[0].X + j.OffX) * 0x100 - j.CharaNode.Rects[0].X * 0x100;
            c.Y = g.Y + (j.GripNode.Rects[0].Y + j.OffY) * 0x100 - j.CharaNode.Rects[0].Y * 0x100;
        }
    }

    /// <summary>FUN_0207C070 for a kind-2 joint (not when +0x1D bit 0).</summary>
    private void Release(Joint j)
    {
        if ((j.Flags1D & 1) != 0) return;
        if (_held.TryGetValue(j.Grip, out var a) && a == j) _held.Remove(j.Grip);
        if (_held.TryGetValue(j.Chara, out var b) && b == j) _held.Remove(j.Chara);
        j.Chara.Move.Flags &= ~0x400u;
        SetNoOrigin(j.CharaObj, false);
        if ((j.Flags1D & 2) != 0) { j.Chara.Flags40 &= ~0x80u; j.Flags1D &= 0xFD; }
        if ((j.Flags1D & 4) != 0) { j.Chara.Flags44 &= ~2u; j.Flags1D &= 0xFB; }
        j.Chara.Flags78 &= 0xFFFDFFFF;
        j.Flags1D |= 1;
        _joints.Remove(j);
        Pool?.Release();
    }

    /// <summary>FUN_0207D180(col): the object's joint (+0x64) released, then +0x40 &amp;= ~6.</summary>
    public void Detach(BattleHitObject col)
    {
        if (!_held.TryGetValue(col, out var j)) return;
        Release(j);
        col.Flags40 &= ~6u;
    }

    /// <summary>FUN_0207C070(col +0x64) without FUN_0207D180's +0x40 change (FUN_02080F14 / FUN_0207CCD4).</summary>
    public void ReleaseHeld(BattleHitObject col)
    {
        if (_held.TryGetValue(col, out var j)) Release(j);
    }

    /// <summary>The joint manager's shared pool (<see cref="BattleJointPool"/>).</summary>
    public BattleJointPool? Pool { get; set; }

    /// <summary>+0x64 ≠ 0.</summary>
    public bool Holds(BattleHitObject col) => _held.ContainsKey(col);

    /// <summary>FUN_02166CA8.</summary>
    public void Destroy()
    {
        for (int i = 0; i < _grips.Length; i++)
            if (_grips[i] is { } o) { _man.Remove(o); _grips[i] = null; }
    }
}
