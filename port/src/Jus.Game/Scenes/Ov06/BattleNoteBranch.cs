using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>What the type-0 note conditions read from the note track's owner (BattleNoteTrack.cpp, ov06). Offsets are
/// the original ones: the track's +0x78 controller, +0x7C object (its +0x10 collision object, +8 sprite widget) and the
/// +0x70 / +0x74 note callback.</summary>
public interface IBattleNoteBranchWorld
{
    /// <summary>Track +0x78: the input controller (chara +0x1C, set by Battle_CharaCreate 0x02156A38), or null (the
    /// support / shot tracks have none).</summary>
    BattleInputController? Controller { get; }
    /// <summary>FUN_02155C80(track +0x7C) = FUN_02155C9C: the object's sprite drawable +0x48 (h-flip); 0 without a
    /// sprite.</summary>
    bool Flipped { get; }
    /// <summary>Collision object +0x78 (stage contact bits: 1 ceiling, 2 grounded, 4 / 8 walls).</summary>
    uint Contact78 { get; }
    /// <summary>Collision object +0x40.</summary>
    uint Flags40 { get; }
    /// <summary>Collision object +0x158 / +0x15C / +0x164 (the hurt-box flags this object hit; +0x164 on the owner).</summary>
    uint Dealt158 { get; }
    uint Dealt15C { get; }
    uint OwnerDealt164 { get; }
    /// <summary>Collision object +0x28: the head of its joint list (grab joints FUN_0207BF50 / FUN_0207C414).</summary>
    bool HasJoints { get; }
    /// <summary>FUN_020838C4(object, distance): the stage edge distance test on collision +0x88 / +0x8C (written by the
    /// +0x100 callback 0x0207F050, <see cref="BattleStageEdge"/>). Null when the object has no collision object to read.</summary>
    bool? EdgeWithin(uint distance);
    /// <summary>Track +0x70 is set (the character's FUN_02157A44, the support's FUN_02158034; shots have none).</summary>
    bool HasCallback { get; }
    /// <summary>Track +0x70(track, +0x74, code, arg, 0, 0, 0, 0, 0): the query codes 0x40–0x49.</summary>
    bool Callback(int code, int arg);
    /// <summary>FUN_02031070(*(*0x020A0DA8 + 4)): the engine's global MT19937.</summary>
    uint Random();
}

/// <summary>
/// Note type 0, the motion-branch notes of BattleNoteTrack.cpp (ov06): the type table 0x0217200C entry 0 FUN_02156188
/// dispatches by subtype through the 30 handlers at 0x02172084; each arms one of the 7 slots at track +0x00 (0x10 bytes
/// each) with FUN_021565A4(track, kind, target): slot = 0x021710A8[kind], slot +0 = kind, +1 = target (s8, −1 = empty).
/// Every note-track update (FUN_02155688) clears +0xA1, tests the armed slots in order through the 17 condition
/// functions at 0x02172040 (by slot +0 kind); the first that returns non-zero gives its +1 target (and is disarmed);
/// slot 6 (+0x61) is disarmed after the loop in any case; the target goes to the motion controller's vfunc 0xEC
/// (0x0201BFA0 → vfunc 0xF0 = 0x0201F93C: the motion time jumps to the key of the "Marker" track whose value is the
/// target, see <see cref="MarkerJump"/>).
///
/// <para>Subtypes (note bytes: +0 subtype, +1 type 0, then arguments):</para>
/// <list type="bullet">
/// <item>0 0x02155A04: with a controller, +0xA1 |= 1; unless the counter (s8 +3, <see cref="Counter"/>) is reached, when
/// FUN_021613C4(press mask[u8 +4], u8 +5 frames) ≥ u8 +6: +0xA1 |= 2, kind 0 → u8 +2.</item>
/// <item>18 0x02155A84: with a controller, +0xA1 |= 1; the same count &lt; u8 +6 → kind 0 → u8 +2, else +0xA1 |= 2,
/// kind 0 → u8 +3.</item>
/// <item>1 0x02155B04: with a controller, +0xA1 |= 4; kind 1 → (u16 +4) &amp; 0xFF, slot +2 = u8 +2 (mask), +3 = u8 +3,
/// +4/+5/+6 = (u8) u16 +6 / +0xA / +0xE (targets), +0xA/+0xC/+0xE = u16 +8 / +0xC / +0x10 (frame thresholds), +8 =
/// their maximum.</item>
/// <item>2 0x021559C0: unless the counter (s8 +3) is reached, kind 0 → u8 +2. 6 0x021559F0: kind 0 → u8 +2.</item>
/// <item>3 / 4 / 5 / 9 / 10 / 12 / 17 / 26 / 28 (0x02155CAC / D00 / D3C / DB8 / D14 / DCC / D50 / D64 / D28): kind 2 / 4
/// / 6 / 9 / 5 / 0xA / 7 / 0xF / 0x10 → s8 +2.</item>
/// <item>7 0x02155CE0: kind 3 → s8 +2, slot u16 +2 = u8 +3. 8 0x02155D78 / 25 0x02155D98: kind 8 / 0xE → s8 +2, slot +2
/// = s8 +3. 22 0x02155CC0: kind 0xD → s8 +2, slot +2 = u8 +3. 11 0x02155DE0 / 21 0x02155E08: kind 0xB / 0xC → s8 +2,
/// slot u16 +4 = s16 +4, slot +2 = s8 +3.</item>
/// <item>13 / 15 / 27 (0x02155E30 / 0x02155FF0 / 0x02156050): callback 0x41 / 0x43 / 0x48 (arg 0) → kind 0 → s8 +2.
/// 24 0x02156124: callback 0x45 (s8 +3) → kind 0 → u8 +2. 14 / 29 (0x02155E90 / 0x02155F40): callback 0x42 / 0x49 with
/// s8 +4 → kind 0 → u8 +5, else with s8 +2 → kind 0 → u8 +3. All need track +0x70.</item>
/// <item>16 0x021560B0: random bit 0 set → kind 0 → s8 +2. 19 0x021560EC: +0xA3 = s8 +2. 20 0x021560F8: +0xA3 ≠ −1 →
/// kind 0 → +0xA3, +0xA3 = −1.</item>
/// <item>23 0x02155BA0: with a controller and direction bits (+0x50 &amp; 0xF; Left/Right swapped when the object is
/// flipped): index 0 for 8, 1 for 9, 2 for 1, 3 for 5, 4 for 4, 5 for 6, 6 for 2, 7 for 0xA (0 for others); byte +3 +
/// index ≠ 0 → kind 0 → that byte; otherwise kind 0 → u8 +2.</item>
/// </list>
/// <para>Conditions 0x02172040 by kind: 0 0x021561DC true; 1 0x021561E4 hold / release (below); 2 0x021562D8 grounded
/// (collision +0x78 bit 2); 3 0x02156340 FUN_020838C4(object, u16 slot +2 &lt;&lt; 8); 4 0x02156358 not grounded; 5
/// 0x02156374 wall (+0x78 bit 4 or 8); 6 0x021563B4 +0x158 &amp; 0xF; 7 0x021563D0 track +0x90 &amp; 7 and +0x40 bit
/// 0x10; 8 0x02156434 +0x158 &amp; 0xF, then unless +0x15C or +0x164 has bit 0x20 the target becomes slot +2; 9
/// 0x021564E8 +0x40 bit 0x20000; 10 0x02156504 collision +0x28 ≠ 0; 11 / 12 0x02156584 / 0x02156594 → 0x02156520:
/// slot u16 +4 −= 1, then callback 0x40 / 0x44 (arg 0) — true without a callback; 13 0x02156300 controller +0x50 &amp;
/// press mask[slot +2], else grounded; 14 0x02156480 +0x158 &amp; 0xF: callback 0x46 = 0 → target = slot +2, true; 15
/// 0x021563FC callback 0x47 (called without a null test); 16 0x02156398 ceiling (+0x78 bit 1).</para>
/// <para>Kind 1 (0x021561E4): true without a controller. Otherwise FUN_02161440(held mask[slot +2], &amp;frames): while
/// held, wait (false) if slot +3 is 0 or frames ≤ slot u16 +8. Then (released, or held past every threshold) the target
/// becomes slot +6 / +5 / +4 for the first of frames &gt; u16 +0xE / +0xC / +0xA (each skipped when 0) with +0xA1 |= 8,
/// and the condition is true.</para>
/// <para>+0xA1 (<see cref="InputFlags"/>) is read by the attack state 0x02159EF8 for the BattleCharaInfo counters
/// +0x48…+0x4E (not wired in the port's attack state).</para>
/// </summary>
public sealed class BattleNoteBranch
{
    /// <summary>The range exported to the JUS tables: masks 0x02171098, kind → slot 0x021710A8, code 0x45 ids 0x021710E0.</summary>
    public const uint TableAddress = 0x02171098;
    public const int TableLength = 0x4C;

    private readonly ushort[] _press = new ushort[4], _held = new ushort[4];
    private readonly sbyte[] _kindSlot = new sbyte[17];
    private readonly byte[] _slots = new byte[0x70];          // track +0x00: 7 × 0x10

    /// <summary>From the exported range 0x02171098 (<see cref="TableAddress"/>, <see cref="TableLength"/> bytes).</summary>
    public BattleNoteBranch(byte[] table)
    {
        for (int i = 0; i < 4; i++)
        {
            _press[i] = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(4 * i));
            _held[i] = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(4 * i + 2));
        }
        for (int i = 0; i < 17; i++) _kindSlot[i] = (sbyte)table[0x10 + i];
        Reset();
        Stored = -1;                                           // Battle_NoteTrackCreate: +0xA3 = 0xFF
    }

    /// <summary>+0xA1: 1 = a press-count note ran, 2 = it matched, 4 = a hold note was armed, 8 = a hold threshold was
    /// passed. Cleared at the start of every update.</summary>
    public byte InputFlags { get; private set; }
    /// <summary>+0xA2: the note counter of FUN_021561A8.</summary>
    public sbyte Counter { get; private set; }
    /// <summary>+0xA3: the target stored by subtype 19 (−1 = none); not reset on a motion change.</summary>
    public sbyte Stored { get; private set; }

    /// <summary>Slot i's kind and target (−1 = empty), for tests.</summary>
    public (int Kind, int Target) Slot(int i) => (_slots[i * 0x10], (sbyte)_slots[i * 0x10 + 1]);

    /// <summary>FUN_021554E0's part: every slot +1 = −1, +0xA2 = 0, +0xA1 = 0.</summary>
    public void Reset()
    {
        for (int i = 0; i < 7; i++) _slots[i * 0x10 + 1] = 0xFF;
        Counter = 0;
        InputFlags = 0;
    }

    /// <summary>
    /// The slot pass of FUN_02155688: +0xA1 = 0, the first armed slot whose condition holds gives its target (and is
    /// disarmed), slot 6 is disarmed. Returns the target or −1.
    /// </summary>
    public int Evaluate(uint trackFlags90, IBattleNoteBranchWorld w)
    {
        InputFlags = 0;
        int target = -1;
        for (int i = 0; i < 7; i++)
        {
            int s = i * 0x10;
            if ((sbyte)_slots[s + 1] == -1) continue;
            if (!Condition(_slots[s], s, trackFlags90, w)) continue;
            target = (sbyte)_slots[s + 1];
            _slots[s + 1] = 0xFF;
            break;
        }
        _slots[0x61] = 0xFF;                                    // pcVar7[0x61] = −1
        return target;
    }

    /// <summary>FUN_02156188: one type-0 note through 0x02172084[subtype].</summary>
    public void Arm(BattleNote n, IBattleNoteBranchWorld w)
    {
        var ctrl = w.Controller;
        int s;
        switch (n.Subtype)
        {
            case 0:                                                                  // 0x02155A04
                if (ctrl is null) return;
                InputFlags |= 1;
                if (CounterReached(n.S8(3))) return;
                if (ctrl.CountRecent(_press[n.U8(4)], n.U8(5)) < n.U8(6)) return;
                InputFlags |= 2;
                Set(0, n.U8(2));
                return;
            case 1:                                                                  // 0x02155B04
                if (ctrl is null) return;
                InputFlags |= 4;
                s = Set(1, (byte)n.S16(4));
                _slots[s + 2] = n.U8(2);
                _slots[s + 3] = n.U8(3);
                _slots[s + 4] = (byte)n.S16(6);
                _slots[s + 5] = (byte)n.S16(0xA);
                _slots[s + 6] = (byte)n.S16(0xE);
                SetU16(s + 0xA, (ushort)n.S16(8));
                SetU16(s + 0xC, (ushort)n.S16(0xC));
                SetU16(s + 0xE, (ushort)n.S16(0x10));
                ushort max = Math.Max(U16(s + 0xA), U16(s + 0xC));
                SetU16(s + 8, Math.Max(U16(s + 0xE), max));
                return;
            case 2:                                                                  // 0x021559C0
                if (!CounterReached(n.S8(3))) Set(0, n.U8(2));
                return;
            case 3: Set(2, n.U8(2)); return;                                        // 0x02155CAC
            case 4: Set(4, n.U8(2)); return;                                        // 0x02155D00
            case 5: Set(6, n.U8(2)); return;                                        // 0x02155D3C
            case 6: Set(0, n.U8(2)); return;                                        // 0x021559F0
            case 7:                                                                  // 0x02155CE0
                s = Set(3, n.U8(2));
                SetU16(s + 2, n.U8(3));
                return;
            case 8: s = Set(8, n.U8(2)); _slots[s + 2] = n.U8(3); return;           // 0x02155D78
            case 9: Set(9, n.U8(2)); return;                                        // 0x02155DB8
            case 10: Set(5, n.U8(2)); return;                                       // 0x02155D14
            case 11:                                                                 // 0x02155DE0
            case 21:                                                                 // 0x02155E08
                s = Set(n.Subtype == 11 ? 0xB : 0xC, n.U8(2));
                SetU16(s + 4, (ushort)n.S16(4));
                _slots[s + 2] = n.U8(3);
                return;
            case 12: Set(0xA, n.U8(2)); return;                                     // 0x02155DCC
            case 13: CallbackArm(w, 0x41, 0, n.U8(2)); return;                      // 0x02155E30
            case 14: CallbackTwo(w, 0x42, n); return;                               // 0x02155E90
            case 15: CallbackArm(w, 0x43, 0, n.U8(2)); return;                      // 0x02155FF0
            case 16:                                                                 // 0x021560B0
                if ((w.Random() & 1) != 0) Set(0, n.U8(2));
                return;
            case 17: Set(7, n.U8(2)); return;                                       // 0x02155D50
            case 18:                                                                 // 0x02155A84
                if (ctrl is null) return;
                InputFlags |= 1;
                if (ctrl.CountRecent(_press[n.U8(4)], n.U8(5)) < n.U8(6)) { Set(0, n.U8(2)); return; }
                InputFlags |= 2;
                Set(0, n.U8(3));
                return;
            case 19: Stored = n.S8(2); return;                                      // 0x021560EC
            case 20:                                                                 // 0x021560F8
                if (Stored == -1) return;
                Set(0, (byte)Stored);
                Stored = -1;
                return;
            case 22: s = Set(0xD, n.U8(2)); _slots[s + 2] = n.U8(3); return;        // 0x02155CC0
            case 23: Direction(n, w); return;                                       // 0x02155BA0
            case 24: CallbackArm(w, 0x45, n.S8(3), n.U8(2)); return;                // 0x02156124
            case 25: s = Set(0xE, n.U8(2)); _slots[s + 2] = n.U8(3); return;        // 0x02155D98
            case 26: Set(0xF, n.U8(2)); return;                                     // 0x02155D64
            case 27: CallbackArm(w, 0x48, 0, n.U8(2)); return;                      // 0x02156050
            case 28: Set(0x10, n.U8(2)); return;                                    // 0x02155D28
            case 29: CallbackTwo(w, 0x49, n); return;                               // 0x02155F40
        }
    }

    private bool Condition(int kind, int s, uint flags90, IBattleNoteBranchWorld w)
    {
        switch (kind)
        {
            case 0: return true;                                                     // 0x021561DC
            case 1: return Hold(s, w);                                              // 0x021561E4
            case 2: return (w.Contact78 & 2) != 0;                                  // 0x021562D8 → FUN_021562E8
            case 3:                                                                  // 0x02156340
                return w.EdgeWithin((uint)U16(s + 2) << 8) ?? false;
            case 4: return (w.Contact78 & 2) == 0;                                  // 0x02156358
            case 5: return (w.Contact78 & 0xC) != 0;                                // 0x02156374
            case 6: return (w.Dealt158 & 0xF) != 0;                                 // 0x021563B4
            case 7: return (flags90 & 7) != 0 && (w.Flags40 & 0x10) != 0;           // 0x021563D0
            case 8:                                                                  // 0x02156434
                if ((w.Dealt158 & 0xF) == 0) return false;
                if ((w.Dealt15C & 0x20) == 0 && (w.OwnerDealt164 & 0x20) == 0) _slots[s + 1] = _slots[s + 2];
                return true;
            case 9: return (w.Flags40 & 0x20000) != 0;                              // 0x021564E8
            case 10: return w.HasJoints;                                            // 0x02156504
            case 11: return Countdown(s, 0x40, w);                                  // 0x02156584 → 0x02156520
            case 12: return Countdown(s, 0x44, w);                                  // 0x02156594 → 0x02156520
            case 13:                                                                 // 0x02156300
                if (w.Controller is { } c && (c.Bits & _press[_slots[s + 2]]) != 0) return true;
                return (w.Contact78 & 2) != 0;
            case 14:                                                                 // 0x02156480
                if ((w.Dealt158 & 0xF) == 0) return false;
                if (!w.Callback(0x46, 0)) _slots[s + 1] = _slots[s + 2];
                return true;
            case 15: return w.Callback(0x47, 0);                                    // 0x021563FC
            case 16: return (w.Contact78 & 1) != 0;                                 // 0x02156398
        }
        return false;                                                                // (no kind above 16 is armed)
    }

    /// <summary>0x021561E4.</summary>
    private bool Hold(int s, IBattleNoteBranchWorld w)
    {
        if (w.Controller is not { } c) return true;
        bool released = c.NotHeld(_held[_slots[s + 2]], out int frames);
        if (!released)
        {
            if (_slots[s + 3] == 0) return false;
            if (frames <= U16(s + 8)) return false;
        }
        if (U16(s + 0xE) != 0 && frames > U16(s + 0xE)) { InputFlags |= 8; _slots[s + 1] = _slots[s + 6]; }
        else if (U16(s + 0xC) != 0 && frames > U16(s + 0xC)) { InputFlags |= 8; _slots[s + 1] = _slots[s + 5]; }
        else if (U16(s + 0xA) != 0 && frames > U16(s + 0xA)) { InputFlags |= 8; _slots[s + 1] = _slots[s + 4]; }
        return true;
    }

    /// <summary>0x02156520: slot u16 +4 −= 1, then the callback's answer (true when the track has none).</summary>
    private bool Countdown(int s, int code, IBattleNoteBranchWorld w)
    {
        SetU16(s + 4, (ushort)(U16(s + 4) - 1));
        if (!w.HasCallback) return true;
        return w.Callback(code, 0);
    }

    /// <summary>0x02155BA0.</summary>
    private void Direction(BattleNote n, IBattleNoteBranchWorld w)
    {
        if (w.Controller is not { } c) return;
        uint bits = c.Bits & 0xF;
        if (bits != 0)
        {
            uint d = bits;
            if (w.Flipped)
            {
                d = bits & 3;
                if ((bits & 4) != 0) d |= 8;
                if ((bits & 8) != 0) d |= 4;
            }
            int index = d switch { 8 => 0, 9 => 1, 1 => 2, 5 => 3, 4 => 4, 6 => 5, 2 => 6, 0xA => 7, _ => 0 };
            byte t = n.U8(3 + index);
            if (t != 0) { Set(0, t); return; }
        }
        Set(0, n.U8(2));
    }

    /// <summary>The single-callback arms (0x02155E30 …): with a callback that answers true, kind 0 → target.</summary>
    private void CallbackArm(IBattleNoteBranchWorld w, int code, int arg, byte target)
    {
        if (!w.HasCallback) return;
        if (w.Callback(code, arg)) Set(0, target);
    }

    /// <summary>0x02155E90 / 0x02155F40: the code with s8 +4 → kind 0 → u8 +5, else with s8 +2 → kind 0 → u8 +3.</summary>
    private void CallbackTwo(IBattleNoteBranchWorld w, int code, BattleNote n)
    {
        if (!w.HasCallback) return;
        if (w.Callback(code, n.S8(4))) { Set(0, n.U8(5)); return; }
        if (w.Callback(code, n.S8(2))) Set(0, n.U8(3));
    }

    /// <summary>FUN_021561A8(track, limit): −1 never; otherwise the counter +0xA2 counts up and, once its old value
    /// reaches the limit, is reset and the answer is true.</summary>
    private bool CounterReached(sbyte limit)
    {
        if (limit == -1) return false;
        sbyte old = Counter;
        Counter = (sbyte)(old + 1);
        if (old < limit) return false;
        Counter = 0;
        return true;
    }

    /// <summary>FUN_021565A4(track, kind, target): returns the slot's offset.</summary>
    private int Set(int kind, byte target)
    {
        int s = _kindSlot[kind] * 0x10;
        _slots[s] = (byte)kind;
        _slots[s + 1] = target;
        return s;
    }

    private ushort U16(int o) => BinaryPrimitives.ReadUInt16LittleEndian(_slots.AsSpan(o));
    private void SetU16(int o, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(_slots.AsSpan(o), v);

    /// <summary>
    /// The motion controller's vfunc 0xEC (0x0201BFA0 → vfunc 0xF0 = 0x0201F93C) for a motion: +0x54 is the keyed data
    /// of the motion's "Marker" track (set by the binder 0x0201F11C only for a keyed track; keys {u16 frame, u16 value},
    /// ended by 0xFFFF). The first key whose value is (u16) target sets the time to its frame &lt;&lt; 12 through vfunc
    /// 0xB8 (0x0201F9B8: current and previous time both) and answers true; no such key → no change. Without a keyed
    /// Marker track FUN_0201BFC0 runs: target 0 → vfunc 0xBC (0x0201BFF0: only the current time = 0), else nothing.
    /// </summary>
    public static BattleMotionJump? MarkerJump(AlmtMotionSet set, int motionId, int target)
    {
        int prop = set.PropertyIndex("Marker");
        if (prop >= 0)
            foreach (var (_, t) in set.MotionTracks(motionId))
            {
                if (!t.Keyed || t.Property != prop) continue;
                var d = set.Data;
                for (int p = t.Offset; ; p += 4)
                {
                    int frame = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p));
                    if (frame == 0xFFFF) return null;
                    if (BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p + 2)) == (ushort)target) return new(frame, false);
                }
            }
        return target == 0 ? new(0, true) : null;
    }
}

/// <summary>A motion-time jump of <see cref="BattleNoteBranch.MarkerJump"/>: the new frame, and whether only the
/// current time moved (FUN_0201BFC0's vfunc 0xBC; the previous time is kept).</summary>
public readonly record struct BattleMotionJump(int Frame, bool CurrentOnly);
