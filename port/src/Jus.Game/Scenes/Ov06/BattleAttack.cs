using System.Buffers.Binary;

namespace Jus.Game.Scenes.Ov06;

/// <summary>One row of the attack table ov06 0x021712B8 (12 bytes): +0 motion (FUN_02157450), +4 the attacks this
/// one may not be cancelled into (bit n = attack n; ORed into chara +0xC4), +8 the state id passed to
/// FUN_02157494, +9 / +0xA the result-statistics counters bumped on start / on hit (−1 = none).</summary>
public readonly record struct BattleAttackRow(uint Motion, uint CancelMask, sbyte StateId, sbyte StartCounter, sbyte HitCounter);

/// <summary>The attack table (ov06 0x021712B8, 18 rows; JUS data, supplied by the tables export).
/// Attacks 1–10 are the normal moves, 11 the guard-type input (0x1000), 12 the special (needs chara +0xD1),
/// 13/14 the help koma (need FUN_0207834C), rows 13… also the special's rows by help type.</summary>
public sealed class BattleAttackTable(IReadOnlyList<BattleAttackRow> rows)
{
    public const uint Address = 0x021712B8;
    public const int RowCount = 18, RowSize = 12;
    public IReadOnlyList<BattleAttackRow> Rows { get; } = rows;
    public BattleAttackRow this[int i] => Rows[i];

    public static BattleAttackTable Parse(ReadOnlySpan<byte> raw)
    {
        var rows = new BattleAttackRow[raw.Length / RowSize];
        for (int i = 0; i < rows.Length; i++)
        {
            var r = raw.Slice(i * RowSize, RowSize);
            rows[i] = new BattleAttackRow(BinaryPrimitives.ReadUInt32LittleEndian(r), BinaryPrimitives.ReadUInt32LittleEndian(r[4..]),
                (sbyte)r[8], (sbyte)r[9], (sbyte)r[10]);
        }
        return new BattleAttackTable(rows);
    }
}

/// <summary>The chara work (Battle_CharaCreate ov06 0x02156A38, 0x1F0 bytes) fields the attack and damage code
/// reads and writes. Offsets are the original ones; the lead's chara class can hold one of these.</summary>
public sealed class BattleFighterCombat
{
    public required BattleHitObject Col;        // chara +0x1A8 → +0x10 (its +0x5C is the move object)
    public byte StateId;                        // +0x18 (the state slot's current id)
    public uint Input;                          // +0x6C: input bits from the controller (0x80/0x100 attack buttons,
                                                //        1 up (0x0215C090: escape upwards with input vy 0xF500), 2 down (FUN_0215E0CC:
                                                //        0x12 = Down + A), 4 left / 8 right (FUN_0215EFC0, FUN_0215A824), 0x40 help, 0x1000 guard)
    public short Status88, StatusA0;            // +0x88 / +0xA0: status ids
    public uint BlockedAttacks;                 // +0xC0: attacks this character can't use
    public uint CancelMask;                     // +0xC4: attacks the current chain can't cancel into
    public byte Buffered;                       // +0xC8: the next attack requested during the current one
    public byte Combo;                          // +0xC9: chained attacks
    public sbyte Attack;                        // +0xCA: the attack being started
    public byte Row;                            // +0xCB: its row in the attack table
    public short Walk;                          // +0xCC: the walking speed during the attack, 0 = none (command note 0x16)
    public short Invincible;                    // +0xCE: invincibility frames (blinking)
    public byte Blink;                          // +0xD0
    public bool SpecialReady;                   // +0xD1: a battle koma was touched (deck callback code 4), for one frame
    public bool SpecialFlag;                    // +0xD2
    public byte SpecialCount;                   // +0xD3
    public byte Hits0D7;                        // +0xD7: hits taken in a row while in damage
    /// <summary>The movement character of the same chara work; null in tests that run the attack system alone.</summary>
    public BattleCharacter? Chara;
    private byte _airActions, _airCount;
    /// <summary>+0xD9 / +0xDA: the character's own counters (<see cref="BattleCharacter.AirActions"/>). An air attack raises both
    /// (0x02159EF8), so it also uses up the air jump (0x0215E1D0).</summary>
    public byte AirActions { get => Chara?.AirActions ?? _airActions; set { if (Chara is { } o) o.AirActions = value; else _airActions = value; } }
    public byte AirCount { get => Chara?.AirCount ?? _airCount; set { if (Chara is { } o) o.AirCount = value; else _airCount = value; } }
    /// <summary>+0xF3 / +0xF4: the cancel-window bytes (note commands 1 / 0x15 write 1, 0x02159EF8 reads ≠ 0). They are also
    /// the shot counters of attacks 15 / 16 (chara +0xE4 + attack, FUN_02158470), so they can count above 1.</summary>
    public sbyte F3, F4;
    public bool GroundCancel { get => F3 != 0; set => F3 = (sbyte)(value ? 1 : 0); }
    public bool AirCancel { get => F4 != 0; set => F4 = (sbyte)(value ? 1 : 0); }
    public bool Enabled = true;                 // +0xF5: the player can act (FUN_0214DA44)
    public bool WalkTurns, WalkNeedsInput;      // +0xF6: may turn round / +0xF7: only while left or right is held
    public ushort Reaction;                     // +0x100: reaction kind (from collision +0x16C)
    public ushort Received106;                  // +0x106
    public short GuardGauge;                    // +0x102: the guard gauge (BattleCharacter.Counter102; FUN_0215EF48 zeroes it on a guard break)
    public short KnockVx, KnockVy;              // +0x10A / +0x10C: knockback velocity (accel adders 0x0215B6A0…)
    public short DamageGauge;                   // +0x10E: accumulates damage (≥ 600 → heavier reaction), −2 per frame
    public short DownTimer;                     // +0x110: clamp(stun + 0x14, 0x18, 0xB4)
    public ushort Shake112;                     // +0x112: (damage &gt;&gt; 6) &amp; 0xFF
    public sbyte StunTimer;                     // +0x115: clamp(stun + 0x14 + 0x02171488[state], 0x10, 0x3C)
    public sbyte Mash116;                       // +0x116
    public bool Mashed117;                      // +0x117
    public byte Counter118;                     // +0x118
    public sbyte Held11B = -1;                  // +0x11B
    public byte Held11C;                        // +0x11C
    public byte Flags11D;                       // +0x11D: bit 0 can't be KO'd, 1 held, 2 recovering
    public byte Element11E;                     // +0x11E: element effect of the hit (0–3, table 0x02172190)
    public bool Pierce11F;                      // +0x11F
    public int Koma1CC, SpecialKoma1D0;         // +0x1CC the battle koma touched or switched to last, +0x1D0 the one the special 0xC began with
    public short OthersGauge0E2;                // +0xE2: gauge every other player gets per attack frame (note command 0x11)
    public byte Phase1E9;                       // +0x1E9
    public BattleCharaInfo? Info;               // +0x1A4: the statistics (local player only; BattleCharacter.Info)
    public BattleAbilityObject? Ability;        // +0x130: the type-1 ability object (gauge gains; BattleCharacter.Ability)
    public ushort Rate0BE;                      // +0xBE: attack-rate bonus of a help attack (0x02159EF8; 0 on exit 0x0215A6AC)
    /// <summary>+0xFC: the damage sub-handler (returns true when the reaction is over).</summary>
    public Func<BattleFighterCombat, bool>? Reactor;

    public BattleMoveObject Move => Col.Move;
}

/// <summary>What the attack/damage code calls outside its data (the chara's other subsystems).</summary>
public interface IBattleFighterHooks
{
    /// <summary>FUN_02157494(chara, id, state, exit, 0x10).</summary>
    void RequestState(BattleFighterCombat c, byte id, BattleFighterState state);
    /// <summary>Chara +0x14 = 0: the current state runs its first frame again.</summary>
    void RestartState(BattleFighterCombat c);
    /// <summary>FUN_021585B8(chara): the note track's shot slots get the end request (FUN_0215857C).</summary>
    void ClearShotSlots(BattleFighterCombat c) { }
    /// <summary>FUN_0206C650(**(chara +0x1A0)) = the current koma's SP01 node (the chara-data block's +0 = CharaData +8,
    /// FUN_0215F578): every live effect linked to its GN01…GN09 nodes is destroyed (<see cref="BattleGenerators.RemoveAll"/>).</summary>
    void ResetGenerators(BattleFighterCombat c) { }
    /// <summary>True on the first run of the current state (FUN_0215D4E0 / FUN_0215B158).</summary>
    bool FirstFrame(BattleFighterCombat c);
    /// <summary>FUN_02157450(chara, motion).</summary>
    void SetMotion(BattleFighterCombat c, uint motion);
    /// <summary>FUN_02155620: the note track's motion-end flag (+0x90 bit 0x10000000).</summary>
    bool MotionEnded(BattleFighterCombat c);
    /// <summary>FUN_0215BC10: the character's motion is still playing.</summary>
    bool MotionPlaying(BattleFighterCombat c);
    /// <summary>The note track's +0xA1 (chara +0x1A8 → +0x18 → +0xA1, <see cref="BattleNoteBranch.InputFlags"/>).</summary>
    byte NoteInputFlags(BattleFighterCombat c) => 0;
    /// <summary>FUN_0215DEC8: not grounded → fall state (returns true when it switched).</summary>
    bool TryFall(BattleFighterCombat c);
    /// <summary>FUN_0215D2E4: back to stand.</summary>
    void Stand(BattleFighterCombat c);
    /// <summary>FUN_0215EFC0(chara, speed, …): walk during an attack.</summary>
    void Walk(BattleFighterCombat c);
    /// <summary>FUN_02083950(object, left): set the facing; <paramref name="left"/> is the original's argument (node
    /// +0x48, 1 = facing left / flipped: FUN_0215EFC0 passes 1 when Right is not held and moves with −speed).</summary>
    void SetFacing(BattleFighterCombat c, bool left);
    /// <summary>FUN_0215A864 / FUN_0215B62C: node +0x48, the facing (1 = left, also 1 without a node).</summary>
    int Facing(BattleFighterCombat c);
    /// <summary>FUN_0215F3C0(CharaData, n): CharaData +0x1C1 = n and the character is shown (1) or hidden (0)
    /// (FUN_0215F364); while +0x1C1 is 0, <see cref="SetVisible"/> keeps it hidden (FUN_0215F334).</summary>
    void SetShown(BattleFighterCombat c, bool shown) { }
    /// <summary>FUN_0207CE7C / FUN_0207CEC8(collision object, bits): set / clear collision object +0x3C bits.</summary>
    void SetObjectFlags(BattleFighterCombat c, uint bits, bool on) { }
    /// <summary>FUN_0215B204(obj, on): the node's vertical flip (vfunc 0x60) and the boxes mirrored with it (FUN_0207AA20).</summary>
    void SetUpsideDown(BattleFighterCombat c, bool on) { }
    /// <summary>chara +0x1E6, the landing motion FUN_0215D2E4 plays (<see cref="BattleCharacter.LandStep"/>).</summary>
    void SetLandStep(BattleFighterCombat c, sbyte step) { }
    /// <summary>FUN_0215F334(charaData, visible).</summary>
    void SetVisible(BattleFighterCombat c, bool visible);
    /// <summary>The help type: CharaData +0x174 → +0x8C (attacks ≥ 13 use row attack + (type − 3)·2).</summary>
    int HelpType(BattleFighterCombat c);
    /// <summary>FUN_0207834C(deck, 1): a help koma can be used (false also notifies the deck: event 0xB).</summary>
    bool DeckCanUseHelp(BattleFighterCombat c);
    /// <summary>FUN_020783B8(deck, damage): subtracts HP through deck +0x56C; false when the HP is gone.</summary>
    bool DeckDamage(BattleFighterCombat c, int damage);
    /// <summary>FUN_020781E4(deck, delta): the koma gauge (+0x5C8, 0x6400 per level).</summary>
    void DeckGauge(BattleFighterCombat c, int delta);
    /// <summary>FUN_020783CC(deck, delta) → FUN_02078488(deck +0x56C, delta): the current koma's HP +0x18 + delta, clamped
    /// to 0..+0x16.</summary>
    void DeckHeal(BattleFighterCombat c, int delta) { }
    /// <summary>The current koma's +0x3C |= <paramref name="flag"/>: 0x10 other koma can be lined up (FUN_02077E70), 0x20 switch
    /// to the one lined up (FUN_02076510).</summary>
    void DeckMark(BattleFighterCombat c, int flag) { }
    /// <summary>FUN_02078A70(deck): both flags off, nothing lined up.</summary>
    void DeckCancelPending(BattleFighterCombat c) { }
    /// <summary>FUN_02078660(chara +0x1B4, 1, 1): the next battle koma that is not down comes in at once.</summary>
    void DeckNextKoma(BattleFighterCombat c) { }
    /// <summary>FUN_02158668: FUN_020781E4 on the deck of every other player.</summary>
    void OthersGauge(BattleFighterCombat c, int delta) { }
    /// <summary>FUN_0215DA64: the dash detector starts over.</summary>
    void ResetDash(BattleFighterCombat c) { }
    /// <summary>0x0215A978: the effect of a hit on an armed character (note command 9): the character's own effect record
    /// <paramref name="index"/> (PrmData +0x14, 8 bytes each) at its position, with its facing.</summary>
    void ArmedEffect(BattleFighterCombat c, sbyte index) { }
    /// <summary>FUN_0207342C(arc, n).</summary>
    void PlaySe(int arc, int n);
    /// <summary>FUN_0215F6E4(chara, id, 1): a character effect.</summary>
    void Effect(BattleFighterCombat c, uint id);
    /// <summary>FUN_0215F6E4(chara, id, flag): 1 = attached to the character node (the attack effects of 0x02159EF8),
    /// 0 = at its position (the landing 0x230001 of 0x0215B910 / 0x0215BAB8). Defaults to the two-argument form.</summary>
    void Effect(BattleFighterCombat c, uint id, bool attached) => Effect(c, id);
    /// <summary>FUN_021520DC(frames, x, y): the camera shakes.</summary>
    void Quake(BattleFighterCombat c, short frames, byte ax, byte ay) { }
    /// <summary>FUN_0215B348(chara, id): an effect at the character's position plus the reaction's random offset row.</summary>
    void RandomEffect(BattleFighterCombat c, uint id) { }
    /// <summary>FUN_0215B2B0(CharaData entry +4 work, code): the colour code (<see cref="BattleCharaColour.Set"/>).</summary>
    void SetColour(BattleFighterCombat c, int code) { }
    /// <summary>The work's +0x5C = 0, +0x54 = −1 (<see cref="BattleCharaColour.Clear"/>).</summary>
    void ClearColour(BattleFighterCombat c) { }
}

/// <summary>The states the attack/damage code requests (id, ov06 state function / exit).</summary>
public enum BattleFighterState
{
    /// <summary>Attack: 0x02159EF8 / 0x0215A6AC, ids 9–0xC from the attack table.</summary>
    Attack,
    /// <summary>8: damage 0x0215AF34 / 0x0215B174.</summary>
    Damage,
    /// <summary>0x11: 0x0215BDF0 / 0x0215BE20 (status 0x12 after damage).</summary>
    Status12,
    /// <summary>0x12: 0x0215BE34 / 0x0215BE64 (status 0x20 after damage).</summary>
    Status20,
    /// <summary>0x14: 0x0215C090 / 0x0215C23C (hit while held).</summary>
    HeldHit,
    /// <summary>0x15: 0x0215C2F8 / 0x0215C35C (FUN_0215C278).</summary>
    State15,
    /// <summary>0x17: 0x0215C5D4 (or 0x0215C488 while the battle runs) / 0x0215C664 (fell into a pit, FUN_0215C360).</summary>
    Pit,
    /// <summary>0x18: 0x0215C704 (HP gone, FUN_0215C690).</summary>
    Ko,
}

/// <summary>
/// Attack selection and the attack state (ov06): FUN_02159D7C (start), the input selectors at 0x02172178
/// (FUN_0215A720 ground, FUN_0215A8C0 air, FUN_0215A8F8 dash), FUN_0215A824 (forward), state 0x02159EF8 and its
/// exit 0x0215A6AC.
///
/// The statistics counters (chara +0x1A4, <see cref="BattleCharaInfo"/>): row +9 / 0xB on start, row +0xA and 0x16 / 0x17
/// on a hit. The ability-object calls FUN_0215FC78 (events 4, 6, 10, 14, 15) / FCB8 / FCE4 / FD48 / FD58 go to
/// <see cref="BattleFighterCombat.Ability"/>. The inline +0x1A4 fields below +0x6E are counted too
/// (<see cref="BattleCharaInfo"/>).
/// <para>The special 0xC (2026-12-29): touching the battle koma in play (deck callback code 4 → +0xD1) starts it and sets the koma's
/// +0x3C bit 0x10. Touching other battle koma then lines one up (FUN_02077E70: +0xD1 again); in the cancel window bit 0x20 lets the
/// deck switch to it (FUN_02076510) and the new character goes on with 0xC. Touching the first koma again instead spends a gauge
/// level on 0xD / 0xE. The exit drops what is lined up.</para>
/// </summary>
public sealed class BattleAttack(BattleAttackTable table, IBattleFighterHooks hooks)
{
    /// <summary>FUN_02159990: status 0x1A blocks the normal attacks.</summary>
    private static bool Blocked(BattleFighterCombat c) => c.StatusA0 == 0x1A;

    /// <summary>FUN_0215A824: the stick points forward (FUN_0215A864 == 1, facing left → Left (4), else Right (8)).</summary>
    public bool Forward(BattleFighterCombat c) => hooks.Facing(c) == 1 ? (c.Input & 4) != 0 : (c.Input & 8) != 0;

    /// <summary>FUN_0215A880: the stick points backward (facing left → Right (8), else Left (4)).</summary>
    public bool Backward(BattleFighterCombat c) => hooks.Facing(c) == 1 ? (c.Input & 8) != 0 : (c.Input & 4) != 0;

    /// <summary>The selector table 0x02172178: n = 0 FUN_0215A720, 1 FUN_0215A8C0, 2 FUN_0215A8F8.</summary>
    public int Select(BattleFighterCombat c, int n) => n switch { 0 => SelectGround(c), 1 => SelectAir(c), _ => SelectDash(c) };

    /// <summary>FUN_0215A720 (ground): special 0xC (+0xD1), forward + 0x80/0x100 → 3/4, 0x81/0x101 → 5/6, 0x80/0x100
    /// → 1/2; then 0x1000 → 0xB; 0x41 → 0xE, 0x40 → 0xD.</summary>
    public int SelectGround(BattleFighterCombat c)
    {
        uint i = c.Input;
        if (!Blocked(c))
        {
            if (c.SpecialReady) return 0xC;
            if (!Forward(c))
            {
                if ((i & 0x81) == 0x81) return 5;
                if ((i & 0x101) == 0x101) return 6;
                if ((i & 0x80) != 0) return 1;
                if ((i & 0x100) != 0) return 2;
            }
            else
            {
                if ((i & 0x80) != 0) return 3;
                if ((i & 0x100) != 0) return 4;
            }
        }
        if ((i & 0x1000) != 0) return 0xB;
        if (!Blocked(c))
        {
            if ((i & 0x41) == 0x41) return 0xE;
            if ((i & 0x40) != 0) return 0xD;
        }
        return 0;
    }

    /// <summary>FUN_0215A8C0 (air): 0x80 → 9, 0x100 → 10.</summary>
    public static int SelectAir(BattleFighterCombat c)
    {
        if (Blocked(c)) return 0;
        if ((c.Input & 0x80) != 0) return 9;
        if ((c.Input & 0x100) != 0) return 10;
        return 0;
    }

    /// <summary>FUN_0215A8F8: 0x1000 → 0xB, 0x82 → 7, 0x102 → 8.</summary>
    public static int SelectDash(BattleFighterCombat c)
    {
        if ((c.Input & 0x1000) != 0) return 0xB;
        if (Blocked(c)) return 0;
        if ((c.Input & 0x82) == 0x82) return 7;
        if ((c.Input & 0x102) == 0x102) return 8;
        return 0;
    }

    /// <summary>FUN_02159D7C(chara, n): start an attack from a movement state. True when one started.</summary>
    public bool TryStart(BattleFighterCombat c, int n)
    {
        if (!c.Enabled) return false;
        int a = Select(c, n);
        if ((c.BlockedAttacks & (1u << a)) != 0) a = 0;
        c.CancelMask = 0;
        if (a == 0) return false;
        if (a == 0xD || a == 0xE)
        {
            if (!hooks.DeckCanUseHelp(c)) return false;
            c.CancelMask = 0xFFFFFFFF;
        }
        c.Attack = (sbyte)a;
        c.CancelMask |= table[a].CancelMask;
        c.Combo = 0;
        c.Move.Vx = c.Move.Vy = 0;
        c.Col.Flags78 |= 0x4000000;                                     // FUN_02159EDC(obj, 1)
        hooks.ResetDash(c);
        hooks.RequestState(c, (byte)table[a].StateId, BattleFighterState.Attack);
        if (a == 0xC)
        {
            c.CancelMask = 0xFFFFFFFF;
            c.SpecialKoma1D0 = c.Koma1CC;
            hooks.DeckMark(c, BattleDeckKoma.FlagPendingReady);
            c.SpecialFlag = true;
            c.SpecialCount = 0;
        }
        else c.SpecialFlag = false;
        return true;
    }

    /// <summary>The attack state 0x02159EF8.</summary>
    public void Run(BattleFighterCombat c)
    {
        if (hooks.FirstFrame(c)) { Enter(c); return; }
        if (hooks.MotionEnded(c))
        {
            if (!hooks.TryFall(c)) hooks.Stand(c);
            c.Info?.AttackEnded(c.Combo);                               // 0x0215A174…0x0215A1B4: +0x42 += 1, +0x40 += chara +0xC9
            return;
        }
        c.Info?.NoteInput(hooks.NoteInputFlags(c));                     // 0x0215A1B8…0x0215A274: +0xA1 bits 1/2/4/8 → +0x4E/+0x4C/+0x4A/+0x48
        var col = c.Col;
        if ((col.Flags40 & 0x2000) != 0)                                // hit back: the collision's knockback as acceleration
        {
            c.Move.Vx = c.Move.Vy = 0;
            c.Move.Ax += col.KnockX;
            c.Move.Ay += col.KnockY;
        }
        else if (c.Walk != 0 && (!c.WalkNeedsInput || (c.Input & 0xC) != 0)) hooks.Walk(c);
        // 0x0215A300…0x0215A334: what this attack took from its victims (data flags 0x8000 / 0x10000, FUN_02080F14):
        // collision +0x140 heals the current koma (FUN_020783CC), +0x144 fills the gauge (FUN_020781E4)
        if (col.Gained140 != 0) hooks.DeckHeal(c, col.Gained140);
        if (col.Gained144 != 0) hooks.DeckGauge(c, col.Gained144);
        if ((col.Flags40 & 0x100000) != 0)                              // 0x0215A344: this attack was blocked (FUN_02081B20)
        {
            c.Ability?.PayBlocked();                                    // FUN_0215FD58
            if ((col.Flags40 & 0x200000) != 0) c.Ability?.Fire(0xE);    // FUN_0215A694 → FUN_0215FC78(+0x130, 0xE)
        }
        if (((col.Dealt158 | col.OwnerDealt160) & 0xF) != 0)            // 0x0215A370: this attack hit something
        {
            sbyte hit = table[c.Row].HitCounter;                        // 0x021712C2 + row·0xC
            if (hit != -1) c.Info?.Count(hit);                          // FUN_0215A660(+0x1A4, row +0xA)
            c.Ability?.PayHit();                                        // FUN_0215FD48
            bool strong = (col.Flags40 & 0x200000) != 0;                // FUN_0215A694
            if (strong) c.Ability?.Fire(0xE);                           // FUN_0215FC78(+0x130, 0xE)
            c.Info?.Count(strong ? 0x16 : 0x17);                        // FUN_0215A660(+0x1A4, 0x16 / 0x17)
        }
        if ((col.Flags44 & 8) != 0) c.Info?.Inc16(0x66);                // collision +0x44 bit 8 (guard broken) → info +0x66
        if (c.OthersGauge0E2 != 0) hooks.OthersGauge(c, c.OthersGauge0E2);   // 0x0215A42C: FUN_02158668
        int next = 0;
        bool window;
        bool grounded = (col.Flags78 & 2) != 0;                         // FUN_0215A708
        if (!grounded)
        {
            if (c.Buffered != 9 && c.Buffered != 10) c.Buffered = 0;
            window = false;
            if (c.AirCount < 2) { next = SelectAir(c); window = c.AirCancel; }
        }
        else
        {
            if (c.Buffered is 9 or 10) c.Buffered = 0;
            next = SelectGround(c);
            window = c.GroundCancel;
        }
        if (next != 0)
        {
            uint mask = c.BlockedAttacks;
            if (next != 0xC) mask |= c.CancelMask;
            if ((mask & (1u << next)) == 0) c.Buffered = (byte)next;
        }
        int chosen = 0;
        if (window && c.Buffered != 0)
        {
            switch (c.Buffered)
            {
                case 0xB:
                    break;
                case 0xC:
                    if (grounded)
                    {
                        int s = 0xC;
                        if (c.Koma1CC == c.SpecialKoma1D0)
                        {
                            if (!hooks.DeckCanUseHelp(c)) break;
                            s = (c.Input & 1) == 0 ? 0xD : 0xE;
                        }
                        hooks.DeckMark(c, BattleDeckKoma.FlagPendingGo);
                        c.SpecialFlag = true;
                        c.SpecialCount++;
                        chosen = s;
                    }
                    else
                    {
                        c.Buffered = 0;
                        hooks.DeckCancelPending(c);
                    }
                    break;
                case 0xD:
                case 0xE:
                    if (grounded && hooks.DeckCanUseHelp(c))
                    {
                        c.Info?.Inc16(0x44);                            // 0x0215A50C: info +0x44
                        chosen = Chain(c);
                    }
                    break;
                default:
                    chosen = Chain(c);
                    break;
            }
        }
        if (chosen != 0)
        {
            hooks.ResetDash(c);
            c.Attack = (sbyte)chosen;
            hooks.RestartState(c);
        }
    }

    private int Chain(BattleFighterCombat c)
    {
        if ((c.CancelMask & (1u << c.Buffered)) != 0) return 0;
        c.CancelMask |= table[c.Buffered].CancelMask;
        c.Combo++;
        return c.Buffered;
    }

    /// <summary>The first frame of 0x02159EF8.</summary>
    private void Enter(BattleFighterCombat c)
    {
        int i = c.Attack;
        hooks.ResetGenerators(c);                                       // FUN_0206C650(**(chara +0x1A0)) (0x02159EF8)
        c.Col.Flags78 &= ~0x4000000u;                                   // FUN_02159EDC(obj, 0)
        if (i < 0xD)
        {
            hooks.SetMotion(c, table[i].Motion);
            if (i is 9 or 10)
            {
                c.AirActions++;
                c.AirCount++;
                hooks.SetLandStep(c, 1);                                // 0x02159F84: an air attack that ends on the ground lands with motion 7
            }
            c.Info?.AttackStarted(i);                                   // 0x02159F88: +0x1A4 +2·row += 1 (row < 0xF, not at −1)
        }
        else
        {
            i += (hooks.HelpType(c) - 3) * 2;
            hooks.SetMotion(c, table[i].Motion);
            hooks.Effect(c, 0x220009, true);
            hooks.PlaySe(0x7A, 0x32);
            c.Ability?.Fire(0xF);                                       // FUN_0215FC78(+0x130, 0xF) (0x0215A00C)
            if (c.SpecialCount >= 4) c.Rate0BE = 0x80;                  // 0x0215A010: +0xD3 ≥ 4 → +0xBE = 0x80
            else if (c.SpecialCount >= 3) c.Rate0BE = 0x33;             //            ≥ 3 → 0x33
        }
        c.AirCancel = c.GroundCancel = false;
        c.Buffered = 0;
        c.Ability?.Fire(6);                                             // 0x0215A048: FUN_0215FC78(+0x130, 6)
        c.Ability?.Fire(10);                                            //             FUN_0215FC78(+0x130, 10)
        if (c.SpecialFlag) c.Ability?.Fire(4);                          //             +0xD2 → FUN_0215FC78(+0x130, 4)
        c.Ability?.ArmAttack();                                         // FUN_0215FCB8
        c.Ability?.ArmExtra(0xE);                                       // FUN_0215FCE4(+0x130, 0xE)
        c.Row = (byte)i;
        if (c.SpecialFlag)
        {
            c.SpecialFlag = false;
            hooks.Effect(c, 0x22000A, true);
            hooks.PlaySe(0x7A, i < 0xD ? c.SpecialCount + 0x2D : 0x31);
            c.Info?.Count(0xB);                                         // FUN_0215A660(+0x1A4, 0xB) (0x0215A0D8)
        }
        else if (table[i].StartCounter != -1) c.Info?.Count(table[i].StartCounter);   // FUN_0215A660(+0x1A4, row +9) (0x0215A0F8)
        if (i == 7) hooks.Effect(c, 0x22000B, true);
        else if (i == 8) hooks.Effect(c, 0x22000F, true);
        c.Walk = 0;
        c.WalkTurns = true;
        c.WalkNeedsInput = false;
    }

    /// <summary>The exit 0x0215A6AC: gravity back on (move +0x34 bit 2 cleared), +0x78 bit 0x4000000 cleared.</summary>
    public static void Exit(BattleFighterCombat c)
    {
        c.SpecialFlag = false;
        c.SpecialCount = 0;
        c.Rate0BE = 0;                                                  // +0xBE = 0
        c.Move.Flags &= ~BattleMoveObject.FlagNoGravity;
        c.Col.Flags78 &= ~0x4000000u;
        c.OthersGauge0E2 = 0;                                           // FUN_021586C4
    }
}
