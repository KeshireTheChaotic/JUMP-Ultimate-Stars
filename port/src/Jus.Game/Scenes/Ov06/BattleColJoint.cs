namespace Jus.Game.Scenes.Ov06;

/// <summary>A kind-1 joint (0x20-byte record of the joint manager Battle_ColJointManCreate 0x0207BD40, list +8).</summary>
public sealed class BattleColJoint
{
    public required BattleHitObject A;          // +8: the holder (the attacker)
    public required BattleHitObject B;          // +0xC: the held object
    public required BattleColNode NodeA;        // +0x10: the attack box's engine node
    public required BattleColNode NodeB;        // +0x14: the hurt box's engine node
    public short X18, Y1A;                      // +0x18 / +0x1A: the offset (px)
    /// <summary>+0x1D: 1 released, 2 it set B +0x40 bit 0x80, 4 it set B +0x44 bit 2.</summary>
    public byte Flags1D;

    /// <summary>The null joint FUN_02082780 / FUN_02082984 link into both +0x28 lists when FUN_0207BF50 finds the pool
    /// empty (entry +8 = 0). A, B and the nodes are the pair's, for bookkeeping only: the original entry holds nothing.</summary>
    public bool IsNull { get; init; }
    /// <summary>The freeze a read through the null joint causes (<see cref="JusGame.Halt"/>).</summary>
    public Action<string>? Abort { get; init; }

    /// <summary>A reader that dereferences the entry's joint: through the null joint it reads address 8 / 0xC / 0x10, which
    /// no MPU region covers (crt0 0x02000A8C, regions from 0x02000B28: none below 0x01000000) → data abort → the endless
    /// loop 0x0205495C. True (after the abort) for the null joint.</summary>
    public bool Faults(string reader)
    {
        if (!IsNull) return false;
        Abort?.Invoke($"{reader} read a null +0x28 joint (joint pool empty) → data abort");
        return true;
    }
}

/// <summary>
/// The grab / join joints (main BattleColJoint.cpp, joint kind 1) and the parts of the collision manager's hit pass
/// that make them (BattleCol*.cpp). Kind 0 (moving floors) is in BattleMapFloorCol.cs and kind 2 (grips) in
/// BattleMapGrip.cs; this class handles kind 1 and the +0x28 lists.
/// <list type="bullet">
/// <item>FUN_02081AB0 (<see cref="Queue"/>; called by FUN_02080F14 and FUN_02081DDC for an attack box with +0x14 &amp;
/// 0x3000000 on a hurt box without +0x14 &amp; 0x37F0 whose owner lacks +0x40 bit 0x4000000): without bit 0x1000000 the pair
/// goes to list +0xC0 ("join"); with it, to list +0xB8 ("grab"), but only while the attacker (the attack record's owner)
/// holds no joint (+0x28 empty).</item>
/// <item>FUN_02082780 (list +0xB8, from FUN_02080C28 after FUN_020826A0): pairs sharing the attack record with another
/// hurt record, or the hurt record with another attack record, are thinned out: per conflict FUN_02031070 bit 3 clear →
/// the outer pair is dropped (and its search ends), set → the other one. Then, like FUN_02082984 on list +0xC0 (no
/// thinning), each pair becomes FUN_0207BF50(attacker, victim, 1, attack node, hurt node, data +0xC, data +0xD), linked
/// into the victim's +0x28 and then the attacker's.</item>
/// <item>FUN_0207BF50 (<see cref="Create"/>): +0x18 = x, negated when the attacker's node is not flipped (FUN_0206CF28 ==
/// 0); the victim's move +0x34 |= 0x400 (frozen) and v = 0; attack record +0x18 bit 0x2000 → +0x1D |= 2 and victim +0x40
/// |= 0x80, bit 0x10000 → +0x1D |= 4 and victim +0x44 |= 2.</item>
/// <item>The joint task FUN_0207C190 (0xA2000; third loop, after the kind-2 and kind-0 ones) (<see cref="Step"/>): a joint
/// with a node that is off or without rects (FUN_0207C3F8) is released, and the loop ends there (the released joint is
/// appended to the released list's tail, FUN_02037B98, so its next link is 0); otherwise, unless either object has +0x40
/// bit 0x100 (released object), the victim +0x78 |= 0x20000 and its move position = the attacker's + (attack rect 0 x +
/// +0x18, +0x1A · (1 − 2 · victim node +0x49) + attack rect 0 y) px · 0x100, v = 0.</item>
/// <item>FUN_0207C070 (<see cref="Release"/>): unlinked from both objects (FUN_0207C414), victim move +0x34 &amp;= ~0x400,
/// the +0x1D bits 2 / 4 undone, victim +0x78 &amp;= ~0x20000, +0x1D |= 1. FUN_0207D418 (<see cref="ReleaseAll"/>) releases
/// an object's whole +0x28.</item>
/// <item>The hit pass FUN_02080F14: an attack box with bit 0x1000000 never hits an object with a kind-2 joint (+0x64)
/// (<see cref="Holds64"/>); an attack box with +0x14 &amp; 0x3000000 does nothing to a victim that already has a joint to
/// that attack node (<see cref="AlreadyJoined"/>); a landing hit releases the victim's grip (+0x40 &amp; 6 → FUN_0207D180,
/// +0x64 → FUN_0207C070) and, unless the victim has +0x44 bit 2, its +0x28 joints (<see cref="ReleaseOnHit"/>).</item>
/// <item>FUN_0207FBD0's second loop: an object with +0x44 bit 2 is only hit by an object it is joined to (BattleGuard.cs).</item>
/// <item>The stage contact 0x0207EB90…0x0207EC40 (BattleStageCollision.cs): for each joint the object holds (+8 == it),
/// the held object's previous ceiling / left / right contact bits (+0x78 0x10 / 0x40 / 0x80) become the holder's 1 / 4 / 8,
/// stopping its velocity into that side.</item>
/// <item>FUN_0207FB60 (0xA5000) → FUN_0207CCD4 for the released objects: +0x64 and +0x28 released (<see cref="ReleaseRemoved"/>).</item>
/// </list>
/// The three kinds share one pool of 0x80 joints (<see cref="BattleJointPool"/>). With the pool empty FUN_02082780 /
/// FUN_02082984 still link the null result into both objects' +0x28 lists (<see cref="BattleColJoint.IsNull"/>). Its
/// readers: the counts (FUN_02081AB0, the hit reactions, note condition 10, the shot's +0x400) only test the list; the
/// stage contact 0x0207EBA8 (joint +8), FUN_0207FBD0's held test (joint +8) and FUN_02080F14's already-joined test
/// (joint +0x10) read address 8 / 0x10 → data abort; FUN_0207D418 passes 0 to FUN_0207C070, which returns at once, so it
/// loops forever on the entry. Each of these freezes the game (<see cref="Abort"/> = <see cref="JusGame.Halt"/>). The
/// +0x28 link entries come from the collision manager's own list +0xD8, whose exhaustion is not traced.
/// </summary>
public sealed class BattleJointPool
{
    /// <summary>Battle_ColJointManCreate 0x0207BD40: 0x1040 bytes = the header and 0x80 joints of 0x20 bytes.</summary>
    public const int Size = 0x80;
    /// <summary>The free list +0x18.</summary>
    public int Free { get; private set; } = Size;
    /// <summary>The released list +0x20 (FUN_0207C070, and the kind-0 joints done in the joint task's second loop).</summary>
    public int Released { get; private set; }

    /// <summary>FUN_0207BEF4 / FUN_0207BF50: a joint from the free list (false: the list is empty and they return 0).</summary>
    public bool Take()
    {
        if (Free == 0) return false;
        Free--;
        return true;
    }

    /// <summary>A joint to the released list +0x20.</summary>
    public void Release(int count = 1) => Released += count;

    /// <summary>FUN_0207C3A8 at the start of the joint task FUN_0207C190 (0xA2000): the released joints become free.</summary>
    public void Recycle()
    {
        Free += Released;
        Released = 0;
    }
}

public sealed class BattleColJoints
{
    /// <summary>The joint manager's shared pool.</summary>
    public BattleJointPool? Pool { get; set; }
    /// <summary>The freeze of a read through a null +0x28 joint (<see cref="JusGame.Halt"/>).</summary>
    public Action<string>? Abort { get; set; }

    private readonly List<BattleColJoint> _list = [];                                   // manager +8
    private readonly List<(BattleHitBox Hurt, BattleHitBox Attack)> _b8 = [], _c0 = [];  // collision manager +0xB8 / +0xC0

    /// <summary>The grips (kind-2 joints, +0x64), when the stage has them.</summary>
    public Func<BattleMapGrips?>? Grips { get; set; }

    public IReadOnlyList<BattleColJoint> Joints => _list;

    private BattleMapGrips? G => Grips?.Invoke();

    /// <summary>+0x64 ≠ 0 (a kind-2 joint).</summary>
    public bool Holds64(BattleHitObject o) => G?.Holds(o) ?? false;

    /// <summary>FUN_02081AB0(manager, attack record, pair).</summary>
    public void Queue(BattleHitBox hurt, BattleHitBox attack)
    {
        if ((attack.Flags14 & 0x1000000) == 0) _c0.Add((hurt, attack));
        else if (attack.Owner.Joints.Count == 0) _b8.Add((hurt, attack));
    }

    /// <summary>FUN_02080F14's skip: attack +0x14 &amp; 0x3000000 and a joint in the victim's +0x28 whose +0x10 is the pair's
    /// attack node.</summary>
    public static bool AlreadyJoined(BattleHitBox hurt, BattleHitBox attack) =>
        (attack.Flags14 & 0x3000000) != 0 && attack.Node is { } n
        && hurt.Owner.Joints.Exists(j => !j.Faults("FUN_02080F14 (joint +0x10)") && j.NodeA == n);

    /// <summary>LAB_020811A8 of FUN_02080F14 (0x020811C4…0x0208121C) for the victim.</summary>
    public void ReleaseOnHit(BattleHitObject vic)
    {
        var g = G;
        if ((vic.Flags40 & 6) != 0) g?.Detach(vic);                                    // FUN_0207D180
        g?.ReleaseHeld(vic);                                                            // +0x64 → FUN_0207C070
        if ((vic.Flags44 & 2) == 0) ReleaseAll(vic);
    }

    /// <summary>FUN_0207D180(col): the kind-2 joint (+0x64) released and +0x40 &amp;= ~6 (BattleMapGrip.cs).</summary>
    public void Detach(BattleHitObject o) => G?.Detach(o);

    /// <summary>FUN_0207D418(col).</summary>
    public void ReleaseAll(BattleHitObject o)
    {
        while (o.Joints.Count != 0)
        {
            var j = o.Joints[0];
            if (j.IsNull)
            {
                // FUN_0207C070(0) returns without unlinking: FUN_0207D418 spins on the same entry for ever
                j.Abort?.Invoke("FUN_0207D418 looped on a null +0x28 joint (joint pool empty): endless loop");
                return;
            }
            Release(j);
        }
    }

    /// <summary>FUN_0207C070 for a kind-1 joint.</summary>
    public void Release(BattleColJoint j)
    {
        j.A.Joints.Remove(j);                                                           // FUN_0207C414(joint, +8)
        j.B.Joints.Remove(j);                                                           // FUN_0207C414(joint, +0xC)
        j.B.Move.Flags &= ~0x400u;
        _list.Remove(j);
        if ((j.Flags1D & 2) != 0) { j.B.Flags40 &= ~0x80u; j.Flags1D &= 0xFD; }
        if ((j.Flags1D & 4) != 0) { j.B.Flags44 &= ~2u; j.Flags1D &= 0xFB; }
        j.B.Flags78 &= 0xFFFDFFFF;
        j.Flags1D |= 1;
        Pool?.Release();
    }

    /// <summary>FUN_0207BF50(a, b, 1, nodeA, nodeB, x, y); null when the pool is empty.</summary>
    public BattleColJoint? Create(BattleHitObject a, BattleHitObject b, BattleColNode nodeA, BattleColNode nodeB, short x, short y)
    {
        if (Pool?.Take() == false) return null;
        var j = new BattleColJoint { A = a, B = b, NodeA = nodeA, NodeB = nodeB, X18 = a.FacingLeft ? x : (short)-x, Y1A = y };
        b.Move.Flags |= 0x400;
        b.Move.Vx = b.Move.Vy = 0;
        uint r18 = nodeA.Record?.Flags18 ?? 0;
        if ((r18 & 0x2000) != 0) { j.Flags1D |= 2; b.Flags40 |= 0x80; }
        if ((r18 & 0x10000) != 0) { j.Flags1D |= 4; b.Flags44 |= 2; }
        _list.Add(j);
        return j;
    }

    /// <summary>FUN_02082780 (list +0xB8) then FUN_02082984 (list +0xC0), the end of FUN_02080C28. The lists are this
    /// frame's (FUN_0207F480 starts them empty).</summary>
    public void CreatePass(IBattleRandom rng)
    {
        Thin(_b8, rng);
        foreach (var (h, a) in _b8) Join(h, a);
        foreach (var (h, a) in _c0) Join(h, a);
        _b8.Clear();
        _c0.Clear();
    }

    /// <summary>The thinning of FUN_02082780.</summary>
    private static void Thin(List<(BattleHitBox Hurt, BattleHitBox Attack)> list, IBattleRandom rng)
    {
        int i = 0;
        while (i < list.Count)
        {
            var (hurt, att) = list[i];
            bool dropped = false;
            for (int k = 0; k < list.Count;)
            {
                if (k == i) { k++; continue; }
                var (oh, oa) = list[k];
                bool clash = ReferenceEquals(att, oa) ? !ReferenceEquals(hurt, oh) : ReferenceEquals(hurt, oh);
                if (!clash) { k++; continue; }
                if (((rng.Next() >> 3) & 1) == 0) { list.RemoveAt(i); dropped = true; break; }
                list.RemoveAt(k);
                if (k < i) i--;
            }
            if (!dropped) i++;
        }
    }

    private void Join(BattleHitBox hurt, BattleHitBox attack)
    {
        if (attack.Node is not { } na || hurt.Node is not { } nb) return;
        var j = Create(attack.Owner, hurt.Owner, na, nb, attack.Data.KnockX, attack.Data.KnockY)
            ?? new BattleColJoint { A = attack.Owner, B = hurt.Owner, NodeA = na, NodeB = nb, IsNull = true, Abort = Abort };   // pool empty: entry +8 = 0
        hurt.Owner.Joints.Add(j);                                                       // the victim's +0x28 first
        attack.Owner.Joints.Add(j);
    }

    private static bool Active(BattleColNode n) => (n.Flags18 & 1) != 0 && n.Count != 0;   // FUN_0207C3F8

    /// <summary>FUN_0207C190's kind-1 loop.</summary>
    public void Step()
    {
        foreach (var j in _list.ToArray())
        {
            if (!Active(j.NodeA) || !Active(j.NodeB)) { Release(j); break; }
            if ((j.A.Flags40 & 0x100) != 0 || (j.B.Flags40 & 0x100) != 0) continue;
            var b = j.B.Move;
            var a = j.A.Move;
            j.B.Flags78 |= 0x20000;
            var r = j.NodeA.Rects[0];
            b.X = a.X + (r.X + j.X18) * 0x100;
            b.Y = a.Y + (j.Y1A * (j.B.FlippedV ? -1 : 1) + r.Y) * 0x100;
            b.Vx = b.Vy = 0;
        }
    }

    /// <summary>FUN_0207CCD4's joint part for the objects released this frame (+0x40 bit 0x100), from FUN_0207FB60
    /// (0xA5000): +0x64 (FUN_0207C070) and every +0x28 joint.</summary>
    public void ReleaseRemoved()
    {
        foreach (var j in _list.ToArray())
            foreach (var o in new[] { j.A, j.B })
                if ((o.Flags40 & 0x100) != 0)
                {
                    G?.ReleaseHeld(o);
                    ReleaseAll(o);
                }
    }

    /// <summary>The stage contact's joint part (0x0207EB90…0x0207EC40) for <paramref name="obj"/>: returns the contact bits
    /// to add (1 / 4 / 8) and stops the velocity into those sides.</summary>
    public static uint ContactBits(BattleHitObject obj, BattleMoveObject m)
    {
        uint add = 0;
        foreach (var j in obj.Joints)
        {
            if (j.Faults("the stage contact 0x0207EBA8 (joint +8)")) break;
            if (j.A != obj) continue;
            uint b78 = j.B.Flags78;
            if ((b78 & 0x10) != 0) { add |= 1; if (m.Vy < 0) m.Vy = 0; }
            if ((b78 & 0x40) != 0) { add |= 4; if (m.Vx < 0) m.Vx = 0; }
            if ((b78 & 0x80) != 0) { add |= 8; if (m.Vx > 0) m.Vx = 0; }
        }
        return add;
    }
}

public sealed partial class BattleHitResolver
{
    /// <summary>FUN_02082780 and FUN_02082984, the last passes of FUN_02080C28 (after the sums and FUN_020826A0), with
    /// the engine RNG.</summary>
    public void JointPass() => Joints?.CreatePass(Rng);
}
