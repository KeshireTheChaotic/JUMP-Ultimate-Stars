namespace Jus.Game.Scenes.Ov06;

public sealed partial class BattleHitResolver
{
    /// <summary>
    /// FUN_02081DDC on the collision manager's list +0x48 (<see cref="Lists.Guard"/>: a hurt box A touched by a box B with
    /// +0x14 bit 0x100 — the items' pick-up records), run by FUN_02080C28 after the guard passes and before the sums.
    /// <list type="number">
    /// <item>Pairs with the same B node: per such pair one random choice (FUN_02031070 bit 4 set: the outer pair is dropped
    /// and the search moves on; clear: the other one is dropped), so one picker wins.</item>
    /// <item>Per pair: both owners +0x40 |= 0x800; A's owner +0xE8 += (data +4 · 0x100) &gt;&gt; 2 and +0x130 += data +5 · 0x100,
    /// ×1.5 when A's owner has +0x44 bit 0x200 (B's owner +0x38 bit 0x4000) / 0x100 (0x8000), −0.5 for +0x44 bits 0x20000 /
    /// 0x10000; +0x150 / +0x154 |= B +0x14 &amp; 0x3FFFFFF / +0x18; B's owner +0x158 / +0x15C |= A +0x14 &amp; 0xFFFFFF / +0x18;
    /// data +3 → A's owner +0x172 / +0x173 with slot +0x168 / +0x16A = B +0x14 &amp; 0xFF (smallest wins; the status starts of
    /// FUN_02158ED0); data +0xE ≠ 0 → the hit report func_0x02153CE8 at a random point of the pair's rects (FUN_02080D28);
    /// B +0x18 bit 0 → B node +0x18 |= 2; +0x16C keeps the larger data +1 (+0x40 |= 0x10 when it rose to non-zero); +0x40
    /// bit 0x20 = B's node is not flipped.</item>
    /// </list>
    /// The grab path (B +0x14 &amp; 0x3000000, A +0x14 &amp; 0x37F0 clear, A's owner +0x40 bit 0x4000000 clear → FUN_02081AB0)
    /// goes to <paramref name="grab"/> (grabs are not translated here).
    /// </summary>
    public void DirectContacts(List<BattleHitPair> list, Action<BattleHitPair>? grab = null)
    {
        static bool SameB(BattleHitPair x, BattleHitPair y) =>
            x.B.Node is { } n ? ReferenceEquals(n, y.B.Node) : ReferenceEquals(x.B, y.B);
        int i = 0;
        while (i < list.Count)
        {
            var outer = list[i];
            bool dropped = false;
            for (int j = 0; j < list.Count;)
            {
                var other = list[j];
                if (!ReferenceEquals(outer, other) && SameB(outer, other))
                {
                    if (((Rng.Next() >> 4) & 1) != 0) { list.RemoveAt(i); dropped = true; break; }
                    list.RemoveAt(j);
                    if (j < i) i--;
                    continue;
                }
                j++;
            }
            if (!dropped) i++;
        }

        foreach (var p in list)
        {
            var a = p.A; var b = p.B;
            var ao = a.Owner; var bo = b.Owner;
            var d = b.Data;
            ao.Flags40 |= 0x800;
            bo.Flags40 |= 0x800;
            int v4 = d.Damage, v5 = d.Gauge;
            int heal = v4 * 0x100, gauge = v5 * 0x100;
            uint f44 = ao.Flags44, b38 = bo.Flags38;
            if ((f44 & 0x200) != 0 && (b38 & 0x4000) != 0) heal = v4 * 0x180;
            if ((f44 & 0x100) != 0 && (b38 & 0x8000) != 0) gauge = v5 * 0x180;
            if ((f44 & 0x20000) != 0 && (b38 & 0x4000) != 0) heal += v4 * -0x80;
            if ((f44 & 0x10000) != 0 && (b38 & 0x8000) != 0) gauge += v5 * -0x80;
            ao.Direct0E8 += heal >> 2;
            ao.Direct130 += gauge;
            ao.Received150 |= b.Flags14 & 0x3FFFFFF;
            ao.Received154 |= b.Flags18;
            bo.Dealt158 |= a.Flags14 & 0xFFFFFF;
            bo.Dealt15C |= a.Flags18;
            if (d.Down != 0)
            {
                if (d.Down < 0)
                {
                    if (ao.DownNegative == 0 || d.Down < ao.DownNegative) { ao.DownNegative = d.Down; ao.DownSlot16A = (ushort)(b.Flags14 & 0xFF); }
                }
                else if (ao.DownPositive == 0 || d.Down < ao.DownPositive) { ao.DownPositive = d.Down; ao.DownSlot168 = (ushort)(b.Flags14 & 0xFF); }
            }
            if ((b.Flags14 & 0x3000000) != 0 && (a.Flags14 & 0x37F0) == 0 && (ao.Flags40 & 0x4000000) == 0) grab?.Invoke(p);
            if (d.Element != 0)
            {
                var (hx, hy) = HitPoint(p.BoxA, ao.PixelX, ao.PixelY, p.BoxB, bo.PixelX, bo.PixelY);
                Events?.HitReport(bo, d.Element, d.EffectArg, hx, hy, bo.FacingLeft, d.Extra10, d.Extra11, 0);
            }
            if ((b.Flags18 & 1) != 0 && b.Node is { } bn) bn.Flags18 |= 2;
            if (ao.Reaction < d.Reaction)
            {
                ao.Reaction = d.Reaction;
                if (ao.Reaction != 0) ao.Flags40 |= 0x10;
            }
            if (!bo.FacingLeft) ao.Flags40 |= 0x20;
            else ao.Flags40 &= 0xFFFFFFDF;
        }
    }
}
