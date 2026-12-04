using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The KO pop-ups FUN_0215F744(chara, kind) (ov06): a score sprite over the character of the player the camera follows.
/// <list type="bullet">
/// <item>Only when chara +0x1E0 (the player) equals camera +0x30 (the followed player, DAT_02172968).</item>
/// <item>The widget: FUN_020329EC(0x500000) under display 0x0203B404's root (DAT_020A0DD0 pushed / popped), i.e. a
/// 3D-layer 'SP01' node with bank 0x500000 — the marker archive <c>battle/marker_b.aar</c> (<c>marker_t.aar</c> in team
/// battles) that Battle_MarkerCreate 0x02167F20 mounts; DrawPrio 0x4C000 (drawable +0x64 vfunc 0x10), update group
/// 1 &lt;&lt; player (vfunc 0x94), re-parented to chara +0x1BC (FUN_021544C8) = camera node A (Battle_Add passes
/// DAT_02172968 +4 as Battle_CharaCreate's argument word 1), so its position is in world pixels; +0x58 = −1
/// (vfunc 0xDC: destroyed at the motion end, FUN_0201BDEC → FUN_0201BF90).</item>
/// <item>Placement from the move object (chara +0x1A8 → +0x10 → +0x5C, +0xC / +0x10 &gt;&gt; 8): three slots, chara +0x1E2 /
/// +0x1E3 / +0x1E4, taken in that order at (x, y − 16), (x − 0x18, y − 16), (x + 0x18, y − 16) (FUN_021519D0 → node
/// +0x50 +0xC / +0x10). A taken slot gets the task callback FUN_0215FA80, the motion-end event 1 FUN_0215FA6C (clears
/// the byte stored with vfunc 0x24 = the slot) and the slot byte = 1. With all three taken the pop-up goes to
/// (x, y − 16) with no callbacks.</item>
/// <item>Motion 0x500044 + kind (FUN_02023894), its ended flag cleared (+0x68 vfunc 0x6C), shown (vfunc 0xD8(1)).</item>
/// </list>
/// Callers (all only while battle work +0xC8 and +0xCB are set, <see cref="BattleRules.KoPopupsShown"/>): the KO handler
/// FUN_0215CE28 — kind = the attacker's bonus (0 / 1) on each attacker, then kind 2 on the KO'd character; the KO wait
/// 0x0215CA44 — kind 2 with koma left, 6 without (FUN_02078660(deck, 0, 1)); note command 0xC of FUN_02157A44 — kind 0.
/// FUN_0215FA80 destroys the widget only while DAT_02172980 ≠ 0, which is written only by FUN_0215FAA8(0) (from
/// FUN_0214DADC), so it never acts and is not modelled. The update group's effect (hit-stop / pause sleeping) is not
/// modelled, as for every effect (see <see cref="BattleHitStop"/>).
/// </summary>
public sealed class BattleKoPopups
{
    /// <summary>The bank FUN_020329EC binds, the first pop-up motion, the drawable value.</summary>
    public const int Resource = 0x500000, MotionBase = 0x500044, DrawPrio = 0x4C000;

    private readonly BattleEffects _effects;
    private readonly DstxBank _bank;
    private readonly AlmtMotionSet _motions;
    private readonly bool[,] _slots = new bool[4, 3];

    public BattleKoPopups(BattleEffects effects, DstxBank bank, AlmtMotionSet motions)
    {
        _effects = effects;
        _bank = bank;
        _motions = motions;
    }

    /// <summary>Chara +0x1E2 + <paramref name="slot"/> of <paramref name="player"/>: a pop-up holds that place.</summary>
    public bool SlotTaken(int player, int slot) => _slots[player, slot];

    /// <summary>FUN_0215F744(chara of <paramref name="player"/>, <paramref name="kind"/>), the character's move object at
    /// (<paramref name="x"/>, <paramref name="y"/>) in 24.8 px; <paramref name="followed"/> = camera +0x30. Returns the
    /// pop-up, or null when the player is not followed (or the motion is missing from the marker archive).</summary>
    public BattleEffect? Show(int player, int followed, int x, int y, int kind)
    {
        if (player != followed || (uint)player >= 4) return null;
        var e = _effects.CreateWidget(_bank, _motions, (uint)(MotionBase + kind));
        if (e is null) return null;
        e.DrawPrio = DrawPrio;                                                     // drawable vfunc 0x10(0x4C000)
        e.EndAction = -1;                                                          // vfunc 0xDC(−1)
        int px = x >> 8, py = (y >> 8) - 0x10;
        int slot = !_slots[player, 0] ? 0 : !_slots[player, 1] ? 1 : !_slots[player, 2] ? 2 : -1;
        if (slot >= 0)
        {
            _slots[player, slot] = true;
            int p = player, s = slot;
            e.Task = w => { if (w.Ended) _slots[p, s] = false; };                  // event 1 → FUN_0215FA6C
            px += slot == 1 ? -0x18 : slot == 2 ? 0x18 : 0;
        }
        e.X = px;                                                                  // FUN_021519D0
        e.Y = py;
        e.Visible = true;                                                          // vfunc 0xD8(1)
        return e;
    }
}
