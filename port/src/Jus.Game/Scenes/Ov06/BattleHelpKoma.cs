namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// Help koma (deck kind 2) in battle. They have no CharaData (CharaData_Create's type-0 entry 0x02075068 only returns) and
/// so no object; what they do is the help attacks (BattleAttack rows 13 / 14, <see cref="BattleAttack"/>) and their
/// abilities, which the second loop of the deck's ability pass FUN_02077768 hands to the battle koma they point at:
/// <list type="bullet">
/// <item>FUN_020779CC(deck, help) = <see cref="Target"/>: the help's direction (+0xF low nibble 1–4) picks a neighbour
/// offset of 0x02092E34 ({s8 dx, s8 dy}); the page cell (+0xE nibbles + offset) must be on the 5 × 4 page; the koma
/// covering it is the target unless it is not a battle koma (+0x40 ≠ 0).</item>
/// <item>The ability is the help koma's character id (+0x41) as an index into bin/ability.bin (*(0x0214BD80 + 0x50)).
/// Type 0 / 1: FUN_02077A74(target, id) appends it to the target's list (+0x1A count, at most 0xF; id 0 is not added).
/// Type 2 subs 3 / 5 / 6 run their handler (0x0209F544) on the target: HP += param·0x40 (max 0x4000, FUN_02077974),
/// +0x4A / +0x4B = param (FUN_02077944 / FUN_02077954); other subs run on the help node itself: sub 4 deck +0x5CC + 1
/// (max 0x10, FUN_020779A4), sub 7 its +0x4C, 0–2 nothing.</item>
/// </list>
/// The port feeds the appended ids into the target's <see cref="BattleCharaParams"/> (ability bits / ability-object
/// events) and the HP adds into the target's HP. +0x4A / +0x4B / +0x4C and the sub-4 limit are collected but have no
/// reader in the port (the deck nodes' in-play regeneration and gauge fields are not filled from the abilities).
/// </summary>
public static class BattleHelpKoma
{
    /// <summary>FUN_020779CC.</summary>
    public static BattleDeckKoma? Target(BattleDeck deck, BattleDeckKoma help, ReadOnlySpan<byte> offsets)
    {
        int dir = help.Node.Flags & 0xF;
        if (dir == 0 || dir > 4) return null;
        int x = help.Node.X + (sbyte)offsets[(dir - 1) * 2], y = help.Node.Y + (sbyte)offsets[(dir - 1) * 2 + 1];
        if (x < 0 || y < 0 || x >= 5 || y >= 4) return null;
        var k = deck.At(x, y);
        if (k is null || k.Kind != 0) return null;
        return k;
    }

    /// <summary>The help part of FUN_02077768 for one deck.</summary>
    public static BattleHelpEffects Collect(BattleDeck deck, BattleAbilityTable abilities, ReadOnlySpan<byte> offsets)
    {
        var fx = new BattleHelpEffects();
        foreach (var h in deck.Nodes)
        {
            if (h.Kind != 2 || h.Character >= abilities.Count) continue;
            var (type, sub, param) = abilities[h.Character];
            if (type < 2)
            {
                if (Target(deck, h, offsets) is { } t && h.Character != 0) fx.Add(t, h.Character);
            }
            else if (type == 2)
            {
                if (sub is 3 or 5 or 6)
                {
                    if (Target(deck, h, offsets) is not { } t) continue;
                    if (sub == 3) fx.HpAdds.Add((t, param));
                    else if (sub == 5) fx.Entry4A[t] = (byte)param;
                    else fx.Entry4B[t] = (byte)param;
                }
                else if (sub == 4) fx.LimitAdds++;
                else if (sub == 7) fx.Entry4C[h] = (byte)param;
            }
        }
        return fx;
    }
}

/// <summary>What the help koma give their targets (see <see cref="BattleHelpKoma"/>).</summary>
public sealed class BattleHelpEffects
{
    private readonly Dictionary<BattleDeckKoma, List<int>> _abilities = [];
    /// <summary>The ids appended to a battle koma's ability list (in deck order).</summary>
    public IReadOnlyList<int> Abilities(BattleDeckKoma k) => _abilities.TryGetValue(k, out var l) ? l : [];
    internal void Add(BattleDeckKoma k, int id)
    {
        if (!_abilities.TryGetValue(k, out var l)) _abilities[k] = l = [];
        l.Add(id);
    }
    /// <summary>Type 2 sub 3 (FUN_02077974) on a target, in deck order.</summary>
    public List<(BattleDeckKoma Target, int Param)> HpAdds { get; } = [];
    public Dictionary<BattleDeckKoma, int> Entry4A { get; } = [];
    public Dictionary<BattleDeckKoma, int> Entry4B { get; } = [];
    public Dictionary<BattleDeckKoma, int> Entry4C { get; } = [];
    /// <summary>Sub 4 (FUN_020779A4) count.</summary>
    public int LimitAdds { get; set; }

    /// <summary>FUN_02077974 for each HP add: +0x16 = min((s16)(+0x16 + param·0x40), 0x4000), +0x18 = +0x16.</summary>
    public void ApplyHp()
    {
        foreach (var (k, p) in HpAdds)
        {
            k.MaxHp = Math.Min((int)(short)(k.MaxHp + p * 0x40), 0x4000);
            k.Hp = k.MaxHp;
        }
    }
}
