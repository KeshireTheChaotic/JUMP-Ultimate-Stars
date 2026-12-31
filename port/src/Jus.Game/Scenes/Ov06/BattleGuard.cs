namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The contact dispatch of the battle collision update (main FUN_0207FBD0, both loops) and the passes that act on
/// the guard and clash lists: FUN_020808C0 (guard classification), FUN_02081B20 (blocked hits, list +0x38),
/// FUN_02081D68 (guard break, list +0x40), FUN_02080C70 / FUN_02080E5C (clash effects, lists +0x60 / +0x68) with
/// the list de-duplication FUN_02082330.
///
/// How guarding works in the original: the guard motion (chara motion 3) turns on a box of collision type 2, whose
/// +0x14 has bit 0x40000000 (table 0x0209FB84) and the owner's player bit (+0x34 = 1 &lt;&lt; player). In the first loop
/// an attack box touching it gets the guard box's flags in its +0x20 mask, so FUN_020809C8 no longer lets it hurt
/// that player (its "already hit" test); in the second loop the guard box with the attack goes through
/// FUN_020808C0 to the blocked list (or to the guard-break list when the guard is crushed or the attack breaks
/// guards, in which case the attack is not masked and hits the body).
///
/// The original walks each object's collision-node contact list (object +0x60 → +0x10, pairs {+8 own box, +0xC other box,
/// +0x10 flags 1/4/0x20}); <see cref="Dispatch"/> takes them from the caller (BattleColEngine.cs builds them). Elsewhere: stage
/// objects (+0x14 bit 0x800, FUN_02080660: BattleScene.Gimmicks.cs), the list +0xA0 (grips, BattleMapGrip.cs). The joint check (+0x44 bit 2) is in Route. The body-contact
/// lists +0x50 / +0xA8 and their passes FUN_020801FC / FUN_02080510 are translated (2026-11-17).
/// </summary>
public sealed partial class BattleHitResolver
{
    /// <summary>FUN_0207FBD0 on <paramref name="pairs"/> (the contact lists): the first loop over all pairs (attack-box
    /// masks, same-category clashes into +0x60), then the second loop (damage / guard classification).</summary>
    public static Lists Dispatch(IReadOnlyList<BattleHitPair> pairs)
    {
        var lists = new Lists();
        foreach (var p in pairs) MarkAttack(p, lists);
        foreach (var p in pairs) Route(p, lists);
        return lists;
    }

    private static bool AlwaysClash(uint f14, uint f18) => (f14 & 0x1000) != 0 && (f18 & 1) == 0;   // FUN_020808A4

    /// <summary>The first loop of FUN_0207FBD0 for one pair: A = this object's box, B = the other's.</summary>
    private static void MarkAttack(BattleHitPair p, Lists lists)
    {
        var a = p.A; var b = p.B;
        if ((a.Owner.Flags34 & 0x80800) != 0 || (p.Flags & 4) != 0) return;
        uint fb = b.Flags14, fa = a.Flags14;
        if ((fb & 0x80800) != 0 || (fa & 0x10000000) == 0 || (fa & 0x40000000) != 0
            || (b.Flags1C & 0x10000000) != 0 || (b.Owner.Flags40 & 0x80) != 0) return;
        ushort lowB = (ushort)fb;
        if ((fa & 0x8000000) == 0)
        {
            if (a.Data.Category == b.Data.Category)
            {
                if ((fb & 0x40000000) != 0 || (fa & 0x80000) != 0) return;
                if ((a.Mask24 & fb & 0xFFFFFF) != 0) return;
                a.Mask24 |= (ushort)(fb & 0xFFFFFF);
                if (AlwaysClash(fa, a.Flags18)) return;
                if ((b.Mask24 & fb & 0xFFFFFF) == 0 || AlwaysClash(fb, b.Flags18)) lists.Trade.Add(p);
                a.SpendOnce();
            }
            else if ((fb & 0x40000000) == 0)
            {
                if (b.Data.Category < a.Data.Category)
                {
                    a.Mask22 |= lowB;
                    b.Mask20 |= (ushort)fa;
                }
            }
            else if ((b.Owner.Flags40 & 0x4000) == 0 && (fa & 0x4000000) == 0)
                a.Mask20 |= lowB;                                                   // blocked by the guard box
            else
            {
                a.Mask22 |= lowB;                                                   // crushed guard / guard breaker
                a.Flags2A |= 2;
            }
        }
        else if ((fb & 0x1000) == 0)
        {
            if (b.Data.Category <= a.Data.Category)
            {
                a.Owner.Flags40 |= 0x20000;
                a.Mask22 |= lowB;
                b.Mask20 |= (ushort)fa;
            }
        }
        else
        {
            a.Mask20 |= lowB;
            b.Mask22 |= (ushort)fa;
        }
    }

    /// <summary>The second loop of FUN_0207FBD0 for one pair (LAB_0207FF1C; A = this object's box).</summary>
    private static void Route(BattleHitPair p, Lists lists)
    {
        var a = p.A; var b = p.B;
        var obj = a.Owner;
        uint fa = a.Flags14, fb = b.Flags14;
        if ((obj.Flags40 & 0x20000000) != 0 || (fb & 0x800) != 0) return;         // (B 0x800: stage objects, BattleScene.Gimmicks.cs)
        if ((fa & BattleHitBox.HurtBox) != 0 && (fb & BattleHitBox.HurtBox) != 0)
        {
            // two body boxes (0x0207FFxx, the else branch of the +0x14 bit 0x20000000 test)
            if ((p.Flags & 4) != 0 || (b.Flags1C & 0x20000000) != 0) return;
            if ((fa & 0xFF) != 0 && (fb & 0xFF) != 0 && (obj.Flags78 & 0x20) != 0) lists.BodySlow.Add(p);    // list +0x50
            if ((fa & 0x500) != 0 && (fb & 0x500) != 0 && (a.Flags1C & 0x10000000) == 0 && (b.Flags1C & 0x10000000) == 0
                && (obj.Flags38 & 0x800) == 0 && (b.Owner.Flags38 & 0x800) == 0) lists.BodyPush.Add(p);       // list +0xA8
            return;
        }
        if ((p.Flags & 4) != 0 || (obj.Flags40 & 0x8000000) != 0 || (obj.Flags40 & 0x80) != 0) return;
        // 0x0207FF5C…0x02080080: an object with +0x44 bit 2 (held, BattleColJoint.cs) only goes on with a joint in its +0x28
        // whose holder (+8) is B's owner
        if ((a.Owner.Flags44 & 2) != 0 && !a.Owner.Joints.Exists(j => !j.Faults("FUN_0207FBD0 (joint +8)") && j.A == b.Owner)) return;
        if ((fa & 0x800000) != 0 && (b.Flags1C & 0x10000000) == 0 && (b.Owner.Flags40 & 0x18000000) == 0 && (a.Mask20 & fb) == 0)
        {
            // push box: the other object is pushed by this one's velocity
            b.Owner.Move.Ax = (short)(b.Owner.Move.Ax + (short)((uint)(obj.Move.Vx * 0x5000) >> 16));
            return;
        }
        if ((p.Flags & 1) != 0) return;
        if ((fa & 0x20000) != 0 && (fb & 0x10000) != 0) { lists.Grip.Add(p); return; }   // list +0xA0 (FUN_020826A0, BattleMapGrip.cs)
        byte ca = a.Data.Category, cb = b.Data.Category;
        if (ca == cb || (fb & 0x40000000) != 0) return;
        if ((obj.Flags44 & 4) == 0)
        {
            if ((fa & 0x40000000) == 0 || (fb & BattleHitBox.HurtBox) != 0)
            {
                if (ca < cb) Classify(p, lists);
            }
            else Guard(p, lists);
        }
        else if ((fb & 0x24000100) == 0) Guard(p, lists);                              // auto-guard armed (+0x44 bit 4)
        else if (ca < cb) Classify(p, lists);
    }

    /// <summary>FUN_020808C0(manager, obj, pair): A = the guard box (or any box while auto-guard is armed), B = the attack.</summary>
    public static void Guard(BattleHitPair p, Lists lists)
    {
        var a = p.A; var b = p.B;
        if ((a.Owner.Flags40 & 0x4000) != 0 || (b.Flags14 & 0x4000000) != 0)
        {
            if ((b.Flags18 & 1) != 0 && b.Node is { } bn) bn.Flags18 &= 0xFD;
            a.Mask20 |= (ushort)b.Flags14;
            lists.GuardBreak.Add(p);
            return;
        }
        if ((b.Flags14 & 0x100) != 0 && (b.Flags1C & 0x40000000) != 0) return;
        b.SpendOnce();
        a.Mask22 |= (ushort)b.Flags14;
        a.Owner.Flags44 |= (b.Flags14 & 0x100) == 0 ? 0x200000u : 0x100000u;
        lists.Guarded.Add(p);
    }

    /// <summary>FUN_02081B20 (list +0x38): each blocked hit. The guard's owner gets +0x170 = data +6 (guard lag),
    /// +0x13C += the damage (FUN_020823E4), the knockback data +0xC · 0x40 into +0x148 (×2 on a critical, 0 for attack
    /// +0x14 bit 0x1000000), +0x40 bit 0x1000; the attacker +0x40 bit 0x100000. In the parry window (guard owner +0x40
    /// bit 0x8000) the knockback is 2000 more, negated, and goes to the attacker instead, with its +0x40 bit 0x2000
    /// ("hit back", read by the attack state). Effect 0x21000C at the hit point, SE 0x7A/0x2B.</summary>
    public void ResolveGuarded(List<BattleHitPair> guarded)
    {
        foreach (var p in guarded)
        {
            var g = p.A; var at = p.B;
            var vic = g.Owner; var att = at.Owner;
            vic.GuardLag170 = at.Data.GuardLag;
            int rf = ComputeDamage(g, at, out int dmg);
            vic.GuardDamage13C += dmg;
            bool parry = (vic.Flags40 & 0x8000) != 0;
            BattleHitObject target = vic, flagged = vic;
            if (parry)
            {
                att.Flags40 |= 0x2000;
                flagged = att;
                target = att;
            }
            short k = (short)((parry ? 2000 : 0) + (short)((at.Data.KnockX << 7) >> 1));
            if ((rf & 1) != 0) k = (short)(k * 2);
            if ((at.Flags14 & 0x1000000) != 0) k = 0;
            bool right = (at.Flags18 & 4) == 0 ? !att.FacingLeft : att.Move.X < vic.Move.X;
            if (right) { flagged.Flags40 |= 0x20; target.KnockX += k; }
            else { flagged.Flags40 &= 0xFFFFFFDF; target.KnockX -= k; }
            if (parry) target.KnockX = (short)-target.KnockX;
            vic.Flags40 |= 0x1000;
            att.Flags40 |= 0x100000;
            var (hx, hy) = HitPoint(p.BoxA, vic.PixelX, vic.PixelY, p.BoxB, att.PixelX, att.PixelY);   // 0x02081CDC: the pair's rects (+0x11 / +0x12)
            Events?.SpawnEffect(0x21000C, hx, hy);
            Events?.PlaySe(0x7A, 0x2B);
        }
    }

    /// <summary>FUN_02081D68 (list +0x40): unless the attack already hit the guard's owner (B +0x20/+0x24 against A's
    /// player bits), A +0x2A |= 4, B +0x2A |= 2 and the guard's owner +0x40 bit 0x10000 (guard broken: FUN_0215A978
    /// plays SE 0x7A/0x2C when the hit lands).</summary>
    public static void ResolveGuardBreak(List<BattleHitPair> broken)
    {
        foreach (var p in broken)
        {
            uint low = p.A.Flags14 & 0xFF;
            if ((p.B.Mask20 & low) != 0 || (p.B.Mask24 & low) != 0) continue;
            p.A.Flags2A |= 4;
            p.B.Flags2A |= 2;
            p.A.Owner.Flags40 |= 0x10000;
        }
    }

    /// <summary>FUN_02082330: drop repeated pairs (the same boxes in either order).</summary>
    public static void Dedup(List<BattleHitPair> list)
    {
        for (int i = 0; i < list.Count; i++)
            for (int j = list.Count - 1; j > i; j--)
            {
                var p = list[i]; var q = list[j];
                if ((ReferenceEquals(p.A, q.A) && ReferenceEquals(p.B, q.B)) || (ReferenceEquals(p.A, q.B) && ReferenceEquals(p.B, q.A)))
                    list.RemoveAt(j);
            }
    }

    /// <summary>FUN_02080C70 (list +0x60, effect 0x21000E) and FUN_02080E5C (list +0x68, effect 0x21000D): de-duplicate,
    /// then an effect at a random point of each pair's overlap and SE 0x7A/0x2A.</summary>
    public void ResolveClashes(Lists lists)
    {
        Clash(lists.Trade, 0x21000E);
        Clash(lists.Clash, 0x21000D);
    }

    private void Clash(List<BattleHitPair> list, uint effect)
    {
        Dedup(list);
        foreach (var p in list)
        {
            var (x, y) = HitPoint(p.BoxA, p.A.Owner.PixelX, p.A.Owner.PixelY, p.BoxB, p.B.Owner.PixelX, p.B.Owner.PixelY);
            Events?.SpawnEffect(effect, x, y);
            Events?.PlaySe(0x7A, 0x2A);
        }
    }

    /// <summary>FUN_020801FC (list +0x50): A, moving towards B, is slowed: owner +0x40 |= 0x1000000; when A's vx points
    /// at B, v = vx·0xC0 &gt;&gt; 8 (once more when |dx| &lt; 0x800) is taken off A's +0x30. Ended contacts (pair bit 0x20) skip.</summary>
    public static void BodySlow(IEnumerable<BattleHitPair> pairs)
    {
        foreach (var p in pairs)
        {
            if ((p.Flags & 0x20) != 0) continue;
            var a = p.A.Owner; var mb = p.B.Owner.Move; var ma = a.Move;
            a.Flags40 |= 0x1000000;
            int vx = ma.Vx, d;
            bool toward;
            if (mb.X < ma.X) { toward = vx < 0; d = ma.X - mb.X; }
            else { toward = vx > 0; d = mb.X - ma.X; }
            if (!toward) continue;
            int v = vx * 0xC0 >> 8;
            if (d < 0x800) v = v * 0xC0 >> 8;
            ma.Ax = (short)(ma.Ax + (short)((uint)(v * -0x10000) >> 16));
        }
    }

    /// <summary>FUN_02080510 (list +0xA8): two bodies push apart. Different positions: unless A's move +0x34 bit 0x200,
    /// A's +0x30 += −0x80 / 0x80 (A left / right of B) and +0x32 += −0x80 / 0x60 (A above / not above B). Same position:
    /// FUN_020804E8 puts A at x + 1 and B at x − 1 (previous position saved, +0x34 |= 0x100). Ended contacts skip.</summary>
    public static void BodyPush(IEnumerable<BattleHitPair> pairs)
    {
        foreach (var p in pairs)
        {
            if ((p.Flags & 0x20) != 0) continue;
            var ma = p.A.Owner.Move; var mb = p.B.Owner.Move;
            if (ma.X != mb.X || ma.Y != mb.Y)
            {
                if ((ma.Flags & 0x200) != 0) continue;
                ma.Ax = (short)(ma.Ax + (ma.X - mb.X < 0 ? -0x80 : 0x80));
                ma.Ay = (short)(ma.Ay + (ma.Y - mb.Y < 0 ? -0x80 : 0x60));
            }
            else
            {
                SetPosition(ma, ma.X + 1, ma.Y);
                SetPosition(mb, mb.X - 1, mb.Y);
            }
        }
    }

    /// <summary>FUN_020804E8(move, x, y).</summary>
    private static void SetPosition(BattleMoveObject m, int x, int y)
    {
        m.PrevX = m.X; m.PrevY = m.Y;
        m.X = x; m.Y = y;
        m.Flags |= 0x100;
    }

    /// <summary>
    /// The order of FUN_0207F480 after the reset: FUN_0207FBD0 (<paramref name="lists"/>, from <see cref="Dispatch"/>),
    /// FUN_02080C70, FUN_02080E5C, then FUN_02080C28: FUN_02080F14 (<see cref="Resolve"/>), FUN_02081B20, FUN_02081D68
    /// and FUN_02081DDC on <see cref="Lists.Guard"/> (<see cref="DirectContacts"/>). The sums (FUN_020821C4, <see cref="Sum"/>) and
    /// <see cref="BattleHitObject.EndFrame"/> stay with the caller.
    /// </summary>
    public void ResolveAll(Lists lists)
    {
        ResolveClashes(lists);
        BodySlow(lists.BodySlow);                                                    // FUN_020801FC
        BodyPush(lists.BodyPush);                                                    // FUN_02080510
        // FUN_020805E8 (list +0xD0) and FUN_020802D0 (list +0x80): the scene runs them (GimmicksBouncePass, StageObjectsLand)
        Resolve(lists.Damage);
        ResolveGuarded(lists.Guarded);
        ResolveGuardBreak(lists.GuardBreak);
        DirectContacts(lists.Guard, DirectGrab ?? (Joints is { } jm ? q => jm.Queue(q.A, q.B) : null));   // FUN_02081DDC (BattleDirectContact.cs)
    }

    /// <summary>An override of FUN_02081AB0 for the grab pairs of FUN_02081DDC; null = <see cref="BattleColJoints.Queue"/>
    /// on <see cref="Joints"/>.</summary>
    public Action<BattleHitPair>? DirectGrab { get; set; }
}

/// <summary>An <see cref="IBattleHitEvents"/> from delegates (the scene's sound and effect calls).</summary>
public sealed class BattleHitEventCallbacks(Action<int, int> se, Action<uint, int, int>? effect = null, BattleEffects? effects = null,
    BattleHitReport? report = null) : IBattleHitEvents
{
    public void PlaySe(int arc, int n) => se(arc, n);
    public void SpawnEffect(uint id, int x, int y) => SpawnEffect(id, x, y, false);
    /// <summary>FUN_0206C7FC(id, x, y, 0) on the scene's <see cref="BattleEffects"/>, then the drawable flip.</summary>
    public void SpawnEffect(uint id, int x, int y, bool flipped)
    {
        effect?.Invoke(id, x, y);
        if (effects?.Spawn(id, x, y) is { } e) e.Flipped = flipped;
    }
    public void HitReport(BattleHitObject attacker, int arg0, int arg1, int x, int y, bool facingLeft, byte e10, byte e11, int kind)
        => report?.Run(attacker.Works, arg0, arg1, x, y, facingLeft, e10, e11, kind);
}

/// <summary>What the guard state calls outside the character (deck gauge, effects, sound, attacks).</summary>
public interface IBattleGuardHooks
{
    /// <summary>FUN_02159D7C(chara, n).</summary>
    bool TryAttack(BattleCharacter c, int kind);
    /// <summary>FUN_0215DCAC.</summary>
    bool TryDropThrough(BattleCharacter c);
    /// <summary>FUN_020781E4(deck, delta): the koma gauge.</summary>
    void DeckGauge(int delta);
    /// <summary>FUN_020782AC(deck, delta): the gauge (with whole levels) covers −delta.</summary>
    bool DeckCanAfford(int delta);
    /// <summary>FUN_0215F6E4(chara, id, 1).</summary>
    void Effect(BattleCharacter c, uint id);
    /// <summary>FUN_0207342C(arc, n).</summary>
    void PlaySe(int arc, int n);
    /// <summary>FUN_0215D6A0(CharaData +4, code): the character's colour flash (0x10 auto-guard, 0x11 guard nearly
    /// crushed); code −1 = FUN_0215EED8's reset (+0x5C = 0, +0x54 = −1). Display only.</summary>
    void Flash(BattleCharacter c, int code);
    /// <summary>FUN_0206C650(**(chara +0x1A0)): the current koma's GN effects are destroyed.</summary>
    void ResetGenerators(BattleCharacter c) { }
}

/// <summary>
/// The guard (ov06): FUN_0215E9A0 (start, the <see cref="IBattleCharaHooks.TryGuard"/> of stand / walk), state 3
/// 0x0215EAEC and its exit 0x0215EED8, on the character work fields below. The guard gauge is chara +0x102
/// (<see cref="BattleCharacter.Counter102"/>; FUN_0215EF24 lowers it by 1 per frame outside state 3, FUN_0215EF48
/// zeroes it on a guard-break hit): blocked damage adds (+0x13C &gt;&gt; 6); at +0x104 (0x41, or 0x82 with ability bit
/// 0x400000) the guard is crushed (collision +0x40 bit 0x4000 for this frame's pass).
///
/// FUN_0215D82C(+0x1A4, 4) is counted (<see cref="BattleCharaInfo"/>); the ability object's guard gain
/// FUN_0215FCD8 (entry) / FUN_0215FF3C (each blocked hit) goes to <see cref="BattleCharacter.Ability"/>. Not translated (statistics / display): the
/// +0x1A4 +0x54 counter, FUN_0206C650 (node reset on exit), the CharaData colour state beyond
/// <see cref="IBattleGuardHooks.Flash"/>.
/// </summary>
public sealed class BattleGuard
{
    public const byte StateGuard = 3;

    private readonly BattleCharacter _c;
    private readonly BattleHitObject _col;
    private readonly IBattleGuardHooks _hooks;
    private readonly Action<BattleCharacter> _state, _exit;

    /// <summary>chara +0x11A: frames the guard holds before it may be left (6 on Down, 0xC on auto-guard; + data +6 per block).</summary>
    public sbyte Lag { get; set; }
    /// <summary>chara +0x1DC: frames in guard (capped at 0x20; reset on entry once above 0x1E). A block in the first 3
    /// frames with ability 0x20 is a "just guard".</summary>
    public short Frames { get; set; }
    /// <summary>chara +0x104: the gauge at which the guard is crushed.</summary>
    public short Max { get; set; }
    /// <summary>chara +0xF9: set up the ability flags on the next run.</summary>
    public bool Setup { get; set; }
    /// <summary>chara +0x1E8: frames since the parry button (input 0x40) was pressed (<see cref="BattleCharacter.Work1E7"/>; window
    /// 1–9, rearm after 12).</summary>
    public sbyte ParryTimer { get; set; }
    /// <summary>chara +0x1E9: flash counter while the gauge is above 0x1E.</summary>
    public byte FlashTimer { get; set; }
    /// <summary>chara +0xDE: FUN_0215E9A0 does not start a guard while bit 8 is set (the writers and the meaning of
    /// the byte are not known).</summary>
    public byte Flags0DE { get; set; }

    public BattleGuard(BattleCharacter chara, BattleHitObject col, IBattleGuardHooks hooks)
    {
        _c = chara;
        _col = col;
        _hooks = hooks;
        _state = Run;
        _exit = Exit;
    }

    private bool Blocked => (_col.Flags40 & 0x1000) != 0;                                // FUN_0215EAD4

    /// <summary>FUN_0215E9A0: Down (input bit 2) → guard with lag 6. With ability bit 0x10 (auto-guard): a hit blocked
    /// this frame → guard with lag 0xC, gauge −0x3200, flash 0x10, effect 0x230017, SE 0x7A/0x55; otherwise, when the
    /// gauge covers 0x3200, arm the auto-guard for the next collision pass (collision +0x44 bit 4).</summary>
    public bool TryStart()
    {
        if (_c.Slot.Id == StateGuard || (Flags0DE & 8) != 0 || _c.Status1 == 0x1B) return false;   // FUN_021599B0
        if ((_c.Bits & 2) != 0)
        {
            Lag = 6;
            _c.Request(StateGuard, _state, _exit, 0);
            return true;
        }
        if ((_c.AbilityBits & 0x10) == 0) return false;
        if (Blocked)
        {
            Lag = 0xC;
            _hooks.DeckGauge(-0x3200);
            _hooks.Flash(_c, 0x10);
            _c.Request(StateGuard, _state, _exit, 0);
            _hooks.Effect(_c, 0x230017);
            _hooks.PlaySe(0x7A, 0x55);
            return true;
        }
        if (_hooks.DeckCanAfford(-0x3200)) _col.Flags44 |= 4;
        return false;
    }

    /// <summary>State 3, 0x0215EAEC (checked against the assembly).</summary>
    private void Run(BattleCharacter c)
    {
        if (c.Slot.FirstFrame())
        {
            c.SetMotion(3);
            ParryTimer = 0;
            c.Work1E7 = 0;
            FlashTimer = 0;
            if (Frames > 0x1E) Frames = 0;
            c.Info?.Count(4);                                                             // FUN_0215D82C(+0x1A4, 4)
            c.Ability.ArmGuard();                                                         // FUN_0215FCD8(+0x130)
            _col.Flags78 |= 0x4000000;                                                  // FUN_0215E900(obj, 1)
            c.InLag = 0;                                                                  // +0x1EC, the landing lag's byte
            _hooks.Flash(c, -1);                                                          // only when a flash is on (FUN_0215D6C0)
            Setup = true;
        }
        if (Setup)
        {
            Setup = false;
            if ((c.AbilityBits & 0x40) != 0) _col.Flags78 |= 0x200000;                  // FUN_0215EEBC
            else _col.Flags78 &= ~0x200000u;
            Max = (c.AbilityBits & 0x400000) == 0 ? (short)0x41 : (short)0x82;
        }
        if (Blocked)
        {
            _col.Move.Ax = (short)(_col.Move.Ax + _col.KnockX);
            _col.Move.Ay = (short)(_col.Move.Ay + _col.KnockY);
            Lag = (sbyte)(Lag + _col.GuardLag170);
            c.Counter102 = (short)(c.Counter102 + (short)(_col.GuardDamage13C >> 6));
            c.Ability.PayGuard();                                                         // FUN_0215FF3C(+0x130)
            if ((c.AbilityBits & 0x20) != 0)
            {
                bool directOnly = (_col.Flags44 & 0x100000) != 0 && (_col.Flags44 & 0x200000) == 0;
                if (!directOnly && Frames < 3)                                              // just guard
                {
                    _hooks.DeckGauge(0x1400);
                    _hooks.Effect(c, 0x230017);
                    _hooks.PlaySe(0x7A, 0x55);
                }
            }
        }
        if (Frames < 0x20) Frames++;
        if (Max <= c.Counter102)
        {
            c.Counter102 = Max;
            _col.Flags40 |= 0x4000;                                                       // crushed
        }
        if (c.Counter102 > 0x1E)
        {
            byte t = FlashTimer++;
            if (((Max - c.Counter102) >> 6) + 0x10 < t)
            {
                FlashTimer = 0;
                _hooks.Flash(c, 0x11);
            }
            else _hooks.Flash(c, -1);
        }
        if (c.CheckFall()) return;                                                       // FUN_0215DEC8
        if (Lag != 0)
        {
            Lag--;
            c.InLag = 1;
            return;
        }
        c.InLag = 0;
        if (_hooks.TryAttack(c, 2)) return;
        if (_hooks.TryDropThrough(c)) return;
        if ((c.Bits & 2) == 0 || c.Status1 == 0x1B)
        {
            c.LandStep = 3;
            c.Land();                                                                     // FUN_0215D2E4
            return;
        }
        if (c.Work1E7 == 0 && (c.Bits & 0x40) != 0) c.Work1E7 = 1;
        if (c.Work1E7 == 0) return;
        ParryTimer++;
        if (ParryTimer > 9)
        {
            if (ParryTimer > 12) { ParryTimer = 0; c.Work1E7 = 0; }
            return;
        }
        _col.Flags40 |= 0x8000;                                                           // parry window
        if (Blocked) c.Info?.Inc16(0x54);                                                 // 0x0215EAEC: FUN_0215EAD4 → info +0x54
    }

    /// <summary>The exit 0x0215EED8.</summary>
    private void Exit(BattleCharacter c)
    {
        _hooks.ResetGenerators(c);                                                 // FUN_0206C650(**(chara +0x1A0))
        _col.Flags78 &= ~0x200000u;
        _col.Flags78 &= ~0x4000000u;
        _hooks.Flash(c, -1);
    }
}
