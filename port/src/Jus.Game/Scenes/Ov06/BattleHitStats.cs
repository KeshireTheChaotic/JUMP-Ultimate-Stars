namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The collision manager's per-pair hit statistics, manager +0x154 (the manager pointer is <c>*(0x0214BE10)</c>):
/// 4 × 4 records of 0x30 bytes, record (attacker a, victim v) at +0x154 + 0xC0·a + 0x30·v, twelve s32 each.
///
/// Writer: FUN_02080F14 (application part, after the damage slots), only when the hurt box's +0x14 has none of the
/// bits 0x37F0. v = FUN_02081A58(hurt +0x14 &amp; 0xF, 0) (the hurt box's team bit), and by the attack box:
/// <list type="bullet">
/// <item>attack +0x18 bit 0x100 → [4] damage / [10] gauge, a = FUN_02081A58((attack +0x14 &amp; 0xF0) &gt;&gt; 4, 0);</item>
/// <item>else attack +0x18 &amp; 0xC0 → [3] / [9], a = FUN_02081A58(attack +0x14 &amp; 0xF, 0);</item>
/// <item>else attack +0x14 &amp; 0xF0 → [2] / [8], a from the high nibble;</item>
/// <item>else attack +0x14 &amp; 0xF → a from the low nibble; [1] / [7] when the attack box +0x14 has bits 0x1700, else [0] / [6].</item>
/// </list>
/// The damage is FUN_020823E4's result, the gauge the data +5 byte · 0x100 (the same values as the victim's slots).
/// FUN_020821C4 (after its object loop) sets [5] = [0]+…+[4] and [11] = [6]+…+[10] for all 16 records.
/// FUN_0207F480 clears only the first 0xC0 bytes (attacker 0's four records) at every pass, before FUN_0207FBD0
/// (<c>FUN_020517FC(mgr + 0x154, 0, 0xC0)</c>, checked in the assembly 0x0207FA50); the other rows keep accumulating
/// from the manager's creation (FUN_0207C4C0 zeroes all 0xFB54 bytes) to the end of the battle.
///
/// Readers: the note-branch query 0x47 (FUN_02157A44: any opponent i ≠ me with record (me, i) [1] or [7] ≠ 0,
/// offsets +0x158 / +0x170) and the training rule FUN_02150E74 (record (0, 1): [0]+[1]+[3]+[4], or [2]).
///
/// Out-of-range indices (2026-11-30). FUN_02081A58 of a nibble with no bit returns 0x11, of several bits the word of
/// 0x0209FF34 at that index (−1 for 3/5/6/7; 9–15 read past the 9-entry table into the string "Battle_MoveManCreate":
/// 0x74746142, 0x4D5F656C, 0x4D65766F, 0x72436E61, 0x65746165, 0 (nibble 14 = team 0), 0x74746142). The write address is
/// manager + 0x154 + 0xC0·a + 0x30·v + 4·word (32-bit, <c>mla</c> at 0x0208133C…0x02081424); the manager layout from
/// Battle_ColPrmManCreate 0x0207C4C0 (0xFB54 bytes): +0x08…+0xDF list heads (+0x08 free collision objects, +0x18 free
/// records, +0x20 free 0x10 entries, +0x28…+0xD7 the pair lists, +0xD8 free pairs), +0xE0 / +0xE4 / +0xE8 the three
/// tasks, +0xEC / +0xF0 the create arguments, +0xF4 the joint manager, +0xF8 the map (FUN_02161BBC), +0xFC…+0x14B the
/// callbacks, +0x14C / +0x14D bytes, +0x154…+0x453 this matrix, +0x454 + 0x188·k the 0x80 collision objects, +0xC854
/// the 0x2C-byte records, +0xDE54 the 0x10-byte entries, +0xE354 the 0xC-byte pairs. So:
/// <list type="bullet">
/// <item>v = 0x11: +0x484 + 0xC0·a: pool object 0 +0x30… (a = 0: its +0x34 / +0x38 / +0x3C / +0x40 flag words) or
/// +0xF0… (a = 1: its gauge slots +0xEC), object 1 +0x28… (a = 2) / +0xE8… (a = 3).</item>
/// <item>v = −1: +0x124 + 0xC0·a: a = 0 the callbacks +0x124…+0x14B; a = 1..3 record (a − 1, 3) of this matrix.</item>
/// <item>a = 0x11: +0xE14 + 0x30·v: pool object 6 +0x90…+0x14B (its floor records +0x90…+0x9C, damage slots, …).</item>
/// <item>a = −1: +0x94 + 0x30·v: the list heads, task pointers, joint manager, map pointer or callbacks.</item>
/// <item>a or v from nibbles 9–13 / 15: addresses outside the manager.</item>
/// </list>
/// <see cref="RecordStats"/> reproduces the writes that land inside the matrix (the only manager field the port models
/// at its original layout); the others hit fields the port has no raw memory for (pointers, pool slots by allocation
/// order) and are counted in <see cref="StatWritesOutside"/>. They never happen with the ROM's data (survey 2026-11-30):
/// <list type="bullet">
/// <item>v: only boxes without +0x14 &amp; 0x37F0 are recorded; of the creators (FUN_02083624 / FUN_020834D4 /
/// FUN_0207C988 callers) only the characters (p34 = 1 &lt;&lt; chara +0x1E0, Battle_CharaCreate 0x02156A38), the
/// trampoline (0x80000, 0x021638A4) and the grips (0x10000, BattleMapGripLoad 0x02166B48) have no 0x37F0 bit, and the
/// trampoline / grip motions use only the built-in types 0xB / 7 / 8, which are not hurt boxes (0x0209FB84). Collision
/// +0x34's low byte is written only by FUN_0207C988 and FUN_0207D064 / FUN_0207D0BC (items only; FUN_0207CF18 /
/// FUN_0207CF78 get 0 for +0x34 at both callers 0x02157114 / 0x021574CC); a +0x18 bit 0x1000 box is turned into 0x100
/// (FUN_0207D440). So v is one character's bit.</item>
/// <item>a: +0x18 bit 0x100 comes only from the object's +0x38 (0 for FUN_02083624 objects, 0x800 supports,
/// 0x4000 / 0x8000 items; the per-bit table 0x0209FDC4 has no 0x100); bits 0xC0 only from record +8 bits 10 / 11
/// (0x0209FDC4[10/11]), which occur only in the battle characters' chr/col/*_b_*.bin (none in the 207 support files or
/// item.bin), i.e. on boxes with the low nibble 1 &lt;&lt; player. Characters and their shots carry one low bit, support
/// koma and their shots one high bit (owner bit &lt;&lt; 4, FUN_02168CF4); a knocked item (FUN_02165ECC) gets the bits of
/// collision +0x150, which FUN_02080F14 leaves holding at most the last guard-breaking attack box's flags (an item has
/// +0x14 &amp; 0x700) or nothing; with no nibble bit the writer returns without a write (0x02081400).</item>
/// </list>
/// </summary>
public sealed partial class BattleHitResolver
{
    /// <summary>Records per row / words per record.</summary>
    public const int StatTeams = 4, StatWords = 12;

    private readonly int[] _stats = new int[StatTeams * StatTeams * StatWords];

    /// <summary>Word <paramref name="word"/> (0..11) of record (attacker, victim) = manager +0x154 + 0xC0·attacker +
    /// 0x30·victim + 4·word.</summary>
    public int Stat(int attacker, int victim, int word) => _stats[(attacker * StatTeams + victim) * StatWords + word];

    /// <summary>FUN_0207F480: <c>FUN_020517FC(mgr + 0x154, 0, 0xC0)</c> before FUN_0207FBD0 — attacker 0's records only.</summary>
    public void ClearStatsRow0() => Array.Clear(_stats, 0, StatTeams * StatWords);

    /// <summary>Writes of <see cref="RecordStats"/> whose address falls outside the matrix (see the class remarks).</summary>
    public int StatWritesOutside { get; private set; }

    /// <summary>The statistics part of FUN_02080F14 for one applied pair (0x02081310…0x02081464).</summary>
    private void RecordStats(uint hurtFlags, uint attackFlags, uint attackFlags18, int damage, int gauge)
    {
        if ((hurtFlags & 0x37F0) != 0) return;
        int v = Slot(hurtFlags & 0xF, 0);
        int a, word;
        if ((attackFlags18 & 0x100) != 0) { a = Slot((attackFlags & 0xF0) >> 4, 0); word = 4; }
        else if ((attackFlags18 & 0xC0) != 0) { a = Slot(attackFlags & 0xF, 0); word = 3; }
        else if ((attackFlags & 0xF0) != 0) { a = Slot((attackFlags & 0xF0) >> 4, 0); word = 2; }
        else if ((attackFlags & 0xF) != 0) { a = Slot(attackFlags & 0xF, 0); word = (attackFlags & 0x1700) == 0 ? 0 : 1; }
        else return;
        uint rec = unchecked(0x154u + 0xC0u * (uint)a + 0x30u * (uint)v);       // mla r1,r0,0xC0,mgr+0x154; mla r2,r11,0x30,r1
        AddAt(rec + 4u * (uint)word, damage);
        AddAt(rec + 4u * (uint)word + 0x18, gauge);
    }

    /// <summary>Adds to the manager word at <paramref name="offset"/> when it is inside the matrix (+0x154…+0x453).</summary>
    private void AddAt(uint offset, int value)
    {
        uint i = unchecked(offset - 0x154u);
        if (i < (uint)(_stats.Length * 4)) _stats[i / 4] += value;
        else StatWritesOutside++;
    }

    /// <summary>FUN_020821C4's tail (after the object loop): [5] and [11] of every record.</summary>
    public void EndSum()
    {
        for (int r = 0; r < _stats.Length; r += StatWords)
        {
            _stats[r + 5] = _stats[r + 4] + _stats[r + 3] + _stats[r + 2] + _stats[r] + _stats[r + 1];
            _stats[r + 11] = _stats[r + 10] + _stats[r + 9] + _stats[r + 8] + _stats[r + 6] + _stats[r + 7];
        }
    }

    /// <summary>FUN_02157A44 query 0x47: for i &lt; <paramref name="players"/> (battle work +0x158), i ≠
    /// <paramref name="me"/> (chara +0x1E0): record (me, i) +4 or +0x1C ≠ 0.</summary>
    public bool HitOpponentWith1700(int me, int players)
    {
        if ((uint)me >= StatTeams) return false;
        for (int i = 0; i < players && i < StatTeams; i++)
            if (i != me && (Stat(me, i, 1) != 0 || Stat(me, i, 7) != 0)) return true;
        return false;
    }

    /// <summary>FUN_02150E74's read: <c>*(0x0214BE10)</c> +0x184 + 0x188 + 0x190 + 0x194 (record (0, 1) words 0, 1,
    /// 3, 4) for <paramref name="which"/> 0, +0x18C (word 2) for 1.</summary>
    public int TrainingDamage(int which) => which == 0
        ? Stat(0, 1, 0) + Stat(0, 1, 1) + Stat(0, 1, 3) + Stat(0, 1, 4)
        : Stat(0, 1, 2);
}
