using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov11;

/// <summary>The AI-object fields (0x10C-byte object) of the movement-side action states that <see cref="BattleAiPlayer"/>
/// does not carry. Where the original keeps a pointer in a field that BattleAi.cs clears as an int (+0x88 by
/// FUN_0217F890, +0xA4 by FUN_02180BE4), the int is the "set" marker and the object is kept here.</summary>
public sealed class AiActionFields
{
    public AiFieldObject? Obj88;            // +0x88 (valid while BattleAiPlayer.F88 != 0)
    public int F8C, F90;                    // +0x8C / +0x90
    public BattleAiPlayer? ObjA4;           // +0xA4 (valid while BattleAiPlayer.FA4 != 0)
    public byte FC8, FC9;                   // +0xC8 / +0xC9 (state 10)
    public AiFieldObject? ObjCC;            // +0xCC (state 11)
    public byte FD2, FD3;                   // +0xD2 / +0xD3 (state 11)
    public byte F7E, F7F;                   // +0x7E / +0x7F (task 0x96000)
    public sbyte F7A;                       // +0x7A (task 0x96000 target)
}

/// <summary>
/// The movement-side action states of the per-player task (table 0x021816C8) and the navigation hooks of the attack
/// state:
/// <list type="bullet">
/// <item>5 = 0x0217F7D4 (go to a field object; sub-states 0x021814E4: 0x0217F904 pick, 0x0217F9A8 approach,
/// 0x0217FBA0 wait);</item>
/// <item>7 = 0x02180BC8 (go to the support koma; sub-states 0x02181608: 0x02180BF8, 0x02180C10, 0x02180CD0,
/// 0x02180D9C, 0x02181028);</item>
/// <item>8 = 0x0217DF88 (change the battle koma by touching its cell);</item>
/// <item>9 = 0x021805F0 (charge; sub-states 0x021815FC: 0x02180690, 0x02180774, 0x021807B4);</item>
/// <item>10 = 0x02180814 (shake free: alternate left/right while status 0x0215922C holds);</item>
/// <item>11 = 0x021808F4 (go to a gimmick; sub-states 0x021815F4: 0x02180938, 0x02180A98).</item>
/// </list>
/// </summary>
public sealed class BattleAiActions : IBattleAiMoveHooks
{
    private readonly BattleAi _ai;
    private readonly IBattleAiWorld _w;
    private readonly BattleAiTables _t;
    private readonly Mt19937 _rng;
    private readonly Action<string>? _log;
    private readonly HashSet<string> _logged = [];
    private readonly AiActionFields[] _f;

    /// <summary>The attack half (command node FUN_0217D8D0 for state 9); null leaves that call out.</summary>
    public BattleAiAttack? Attack { get; set; }
    /// <summary>The probe collision object's +0x34 / +0x36: the followed node's position in px (20.12 / 0x1000 rounded
    /// toward zero) latched by the collision task FUN_0207B414 (priority 0x9D000, i.e. the previous frame's when the AI
    /// reads it). The battle collision manager now stores these coordinates and BattleAi supplies them; null means
    /// "no probe position" and states 7 / 2 / 4 end as with a missing probe.</summary>
    public Func<AiProbe, (short X, short Y)>? ProbeLatchedPosition { get; set; }

    public BattleAiActions(BattleAi ai, IBattleAiWorld world, BattleAiTables tables, Mt19937 rng, Action<string>? log = null)
    {
        _ai = ai; _w = world; _t = tables; _rng = rng; _log = log;
        _f = new AiActionFields[ai.Players.Length];
        for (int i = 0; i < _f.Length; i++) _f[i] = new AiActionFields();
    }

    public AiActionFields Fields(BattleAiPlayer o) => _f[o.Index];

    private void Untranslated(string what)
    {
        if (_logged.Add(what)) _log?.Invoke($"BattleAI: untranslated {what}");
    }

    /// <summary>FUN_0217F7C0 / FUN_0217325C / FUN_02180A84 / FUN_02180CBC / FUN_0217EC78: the current koma record's move
    /// object (record +8), or null.</summary>
    public static BattleAiMove? MoveOf(BattleAiPlayer o) => o.Deck?.Current?.Move;

    // ---------------------------------------------------------------- IBattleAiMoveHooks (for BattleAiAttack)

    public bool HasMove(BattleAiPlayer o) => MoveOf(o) is not null;
    public uint Flags180(BattleAiPlayer o) => MoveOf(o)?.Flags ?? 0;
    public void ClearFlags180(BattleAiPlayer o, uint bits) { if (MoveOf(o) is { } m) m.Flags &= ~bits; }
    public byte State18B(BattleAiPlayer o) => (byte)(MoveOf(o)?.Mode ?? 0);
    public void Reset(BattleAiPlayer o) => MoveOf(o)?.Reset();
    public void GoTo(BattleAiPlayer o, int x, int y, int floorRecord) => MoveOf(o)?.SetTarget(x, y, floorRecord);
    public void Approach(BattleAiPlayer o, int x, int y) => MoveOf(o)?.MoveToPoint(x, y);

    // ---------------------------------------------------------------- dispatch

    /// <summary>Runs action state <c>o.Action</c> when it is one of 5, 7, 8, 9, 10, 11; false otherwise.</summary>
    public bool Run(BattleAiPlayer o)
    {
        switch (o.Action)
        {
            case 5: State5(o); return true;
            case 7: State7(o); return true;
            case 8: State8(o); return true;
            case 9: State9(o); return true;
            case 10: State10(o); return true;
            case 11: State11(o); return true;
            default: return false;
        }
    }

    /// <summary>FUN_0217E438: +0x7C ≠ 0 or +0x7F ≠ 0.</summary>
    public bool Reacting(BattleAiPlayer o) => o.F7C != 0 || Fields(o).F7F != 0;

    // ---------------------------------------------------------------- state 5 = 0x0217F7D4

    /// <summary>FUN_0217F890.</summary>
    private void Clear5(BattleAiPlayer o)
    {
        o.F88 = 0; o.F95 = 0; o.F94 = 0;
        Fields(o).Obj88 = null;
    }

    private void State5(BattleAiPlayer o)
    {
        var f = Fields(o);
        var obj = o.F88 != 0 ? f.Obj88 : null;
        if (obj is not null)
        {
            bool gone = (obj.Flags2C & 8) != 0 || !_ai.FieldList.Exists(e => ReferenceEquals(e.Object, obj));
            if (gone)
            {
                MoveOf(o)?.Reset();
                Clear5(o);
                o.Action = 1;
                return;
            }
        }
        switch (o.F94)                                                    // table 0x021814E4
        {
            case 0: Pick5(o); break;
            case 1: Approach5(o); break;
            case 2: Wait5(o); break;
        }
    }

    /// <summary>0x0217F904: the field object this player wants most (interest &gt; 0).</summary>
    private void Pick5(BattleAiPlayer o)
    {
        AiFieldInterest? best = null;
        short top = 0;
        foreach (var e in _ai.FieldList)
        {
            short v = e.Interest[o.Index];
            if (top < v) { best = e; top = v; }
        }
        if (best is null) { Clear5(o); o.Action = 1; return; }
        Fields(o).Obj88 = best.Object;
        o.F88 = 1;
        o.F94 = 1;
        o.F95 = 0;
    }

    /// <summary>0x0217F9A8.</summary>
    private void Approach5(BattleAiPlayer o)
    {
        Pick5(o);
        if (o.F94 != 1) return;
        var f = Fields(o);
        var mv = MoveOf(o);
        if (mv is null || (mv.Flags & 4) != 0)
        {
            if (mv is not null) mv.Flags &= ~4u;
            mv?.MoveToPoint(f.F8C, f.F90);                                // FUN_02177010(move, +0x8C)
            var cur = o.Deck?.Current;
            if ((o.FlagsD4 & 2) != 0 && (cur?.Contact7C0 ?? 0) == 0 && (cur?.Contact7C1 ?? 0) == 0)   // FUN_0217F784
                Clear5(o);
            return;
        }
        var obj = f.Obj88!;
        uint c78 = obj.Col78;
        if ((c78 & 2) == 0 || (c78 & 0x400000) != 0) return;
        var entry = _ai.FieldList.Find(e => ReferenceEquals(e.Object, obj));
        if (entry is null) { Clear5(o); o.Action = 1; return; }
        int px = _w.PosX(o.Index);                                       // root +0x98 + 4p
        int ox = obj.X, oy = obj.Y, tx, ty;
        if (entry.Category == 1) { tx = ox; ty = oy; }
        else
        {
            tx = ox + (px - ox < 1 ? -0x3000 : 0x3000);
            ty = oy;
            if (_w.NavRecordAt(ox, oy) != _w.NavRecordAt(tx, ty)) { tx = ox; ty = oy; }   // FUN_020837B0
        }
        f.F8C = ox;
        f.F90 = oy;
        if (mv.SetTarget(tx, ty, -1) != 0) mv.SetTarget(ox, oy, -1);
    }

    /// <summary>0x0217FBA0.</summary>
    private void Wait5(BattleAiPlayer o)
    {
        byte b = o.F95++;
        if (b < 0x78) return;
        Clear5(o);
        o.Action = 1;
    }

    // ---------------------------------------------------------------- state 7 = 0x02180BC8

    /// <summary>FUN_02180BE4.</summary>
    private void Clear7(BattleAiPlayer o)
    {
        o.FA4 = 0; o.FA9 = 0; o.FA8 = 0;
        Fields(o).ObjA4 = null;
    }

    private (int X, int Y)? SupportProbe(BattleAiPlayer? owner)
    {
        if (owner?.Deck?.CurrentSupport is not { } s || s.Probe.Current is not { } probe) return null;
        if (ProbeLatchedPosition is not { } get) return null;
        var (x, y) = get(probe);
        return (x << 8, y << 8);
    }

    private void State7(BattleAiPlayer o)
    {
        var f = Fields(o);
        var a4 = o.FA4 != 0 ? f.ObjA4 : null;
        switch (o.FA8)                                                    // table 0x02181608
        {
            case 0: o.FA8 = (byte)(a4 is null ? 3 : 1); break;            // 0x02180BF8
            case 1:                                                       // 0x02180C10
                if (SupportProbe(a4) is not { } p1) { o.Action = 1; Clear7(o); return; }
                MoveOf(o)?.SetTarget(p1.X, p1.Y, -1);
                o.FA8 = 2;
                break;
            case 2:                                                       // 0x02180CD0
            {
                var s = a4?.Deck?.CurrentSupport;
                if (s is not null && s.Probe.Current is not null && (s.FlagsA8 & 0x10) == 0)
                {
                    var mv = MoveOf(o);
                    if (mv is null || (mv.Flags & 4) != 0)
                    {
                        if (SupportProbe(a4) is { } p2) mv?.SetTarget(p2.X, p2.Y, -1);
                        else { o.Action = 1; Clear7(o); }
                    }
                    return;
                }
                o.Action = 1;
                Clear7(o);
                break;
            }
            case 3:                                                       // 0x02180D9C
                Sub7Switch(o);
                break;
            case 4:                                                       // 0x02181028
                if (o.FA9 == 0) { o.FA9 = 1; break; }
                if (SupportProbe(o) is { } p4)
                {
                    MoveOf(o)?.SetTarget(p4.X, p4.Y, -1);
                    o.FA8 = 2;
                    o.FA4 = 1;
                    f.ObjA4 = o;
                }
                else if (o.Deck?.CurrentSupport?.Probe.Current is not null && ProbeLatchedPosition is null)
                    Untranslated("state 7 support probe position (col obj +0x34, ProbeLatchedPosition not set)");
                break;
        }
    }

    /// <summary>
    /// 0x02180D9C (from the assembly). Deck +0x28 without bits 0x1000 / 0x2000 → action 1 (FUN_02180BE4). Otherwise every
    /// support record (deck +0x1C) is scanned: with record +0x68 bit 0x1000 or 0x2000, its attack record [cell size − 1]
    /// (raw offset table index) gives r6 = −Σ negative entry +0xC and r7 = −Σ negative entry +0x10; the record with the
    /// largest r6 &gt; 0 is candidate 0 (sp+8), the largest r7 &gt; 0 candidate 1 (sp+4); a record of cell size 1 with +0x68
    /// bit 0x40000 or size 2 with 0x80000 becomes candidate 2 (r5) when r5 is empty, or when r6 / r7 (as left by the last
    /// scanned record) are not both 0. Then three s16 scores: sp+0xC += current koma +0xBC · 0x80 &gt;&gt; 8, sp+0xE +=
    /// (min(deck +0x37, 0x10) − deck +0x36) · 0x60 &gt;&gt; 4, sp+0x10 += table 0x0218161C[chara +0xA0]; the index of the
    /// largest score &gt; 0 picks candidate 0 / 1 / 2 (sp+8 = it); the chosen candidate's cell (+0xC2 / +0xC3) is touched
    /// for 4 frames, +0xA8 = 4, +0xA9 = 0; none → action 1.
    ///
    /// The original never initialises the score slots sp+0xC / +0xE / +0x10 (only sp+0x12), nor r6 / r7 before the
    /// first 0x1000 / 0x2000 record, nor the chosen index r8. Logged in melonDS (2026-12-16, GDB stub, breakpoint
    /// 0x02180F18 before the adds; JUS.nds and the out.nds savestate, 14 hits in 2 battles: 13 in one JUS.nds battle, 1 in the slot-1 savestate battle) these hold the caller
    /// chain's saved registers, every time: sp+0xC / +0xE = low / high half of the per-player task 0x02173C54's r4
    /// (the object [[[work +0x20] +0x1A8] +0x10] +0x5C; 0x0220C3E8 and 0x0220C288 in the logged battles),
    /// sp+0x10 = low half of its r5 = the AI work (sl; 0x02181B08 + 0x10C·p, BattleAI_Create 0x02172A60), r6 on
    /// entry = the task's r6 ([work +0x20] +0x1A8, never 0), r7 = 0 and r8 = 0 (from the frame loop). The port
    /// emulates exactly that stack: with these values score 2 (≈ 0x1B08..0x1E2C + table) always wins over score 1
    /// (0x0220 + at most 0x60) and score 0 (a negative halfword + at most 0x80).
    /// </summary>
    private void Sub7Switch(BattleAiPlayer o)
    {
        var deck = o.Deck!;
        if ((deck.Flags28 & 0x1000) == 0 && (deck.Flags28 & 0x2000) == 0) { o.Action = 1; Clear7(o); return; }
        BattleAiKoma? c0 = null, c1 = null, c2 = null;
        int best0 = 0, best1 = 0;
        bool r6r7Zero = false;                                                          // entry r6 = task r6 ≠ 0
        foreach (var r in deck.Support)
        {
            if ((r.Flags68 & 0x1000) != 0 || (r.Flags68 & 0x2000) != 0)
            {
                int idx = (sbyte)(r.Node.CellSize - 1);
                int rec = idx < 0 || r.File is null ? -1 : r.File.RecordOffset(idx);
                if (rec < 0)
                {
                    // 0x02180E20 / 0x02180E34 leave r0 = 0, then ldrb r1,[r0,#0xc] reads 0xC: no MPU region covers it
                    // (crt0 0x02000A6C), so the original takes a data abort and stops.
                    _w.Abort($"CPU state 7 sub-state 3 (0x02180D9C): attack record of cell size {r.Node.CellSize} missing, read at 0xC");
                    return;
                }
                int s6 = 0, s7 = 0;
                for (int e = 0; e < r.File!.EntryCount(rec); e++)
                {
                    int en = BattleAiAttackFile.Entry(rec, e);
                    int a = r.File.S32(en + 0xC), b = r.File.S32(en + 0x10);
                    if (a < 0) s6 += a;
                    if (b < 0) s7 += b;
                }
                int r6 = -s6, r7 = -s7;
                r6r7Zero = r6 == 0 && r7 == 0;
                if (r6 > best0) { c0 = r; best0 = r6; }
                if (r7 > best1) { c1 = r; best1 = r7; }
            }
            int size = r.Node.CellSize;
            if ((size == 1 && (r.Flags68 & 0x40000) != 0) || (size == 2 && (r.Flags68 & 0x80000) != 0))
            {
                if (c2 is null) c2 = r;
                else if (!r6r7Zero) c2 = r;
            }
        }
        int r8 = Sub7Index(StackTaskR4, o.Index, deck.Current is { } cur ? cur.HpRatio : 0, deck.Deck5CD, deck.Deck5CC,
            _t.StatusScore(_w.StatusB(o.Index)));                                       // 0x0218161C[chara +0xA0]
        BattleAiKoma? pick = r8 switch { 1 => c1, 2 => c2, _ => c0 };
        if (pick is null) { o.Action = 1; Clear7(o); return; }                        // FUN_02180BE4
        o.Pointer.Touch(pick.CellX, pick.CellY, 4);                                     // +0x18: +0xC/+0xE, +0x10 = 1, +0x11 = 4
        o.FA8 = 4;
        o.FA9 = 0;
    }

    /// <summary>0x02180F0C..0x02180FA4 on the emulated stack: sp+0xC / +0xE = low / high half of the task's r4,
    /// sp+0x10 = low half of player p's AI work; the adds with their strh / ldrsh; r1 = 0; r8 = the frame loop's 0.
    /// Returns the chosen index (0 → sp+8, 1 → sp+4, 2 → r5).</summary>
    public static int Sub7Index(uint taskR4, int player, int hpRatio, byte deck36, byte deck37, short statusScore)
    {
        uint work = AiWorkBase + AiWorkStride * (uint)player;
        Span<short> score = stackalloc short[3];
        score[0] = (short)((short)taskR4 + ((hpRatio << 7) >> 8));                      // [deck +0] +0xBC
        score[1] = (short)((short)(taskR4 >> 16) + (((Math.Min((int)deck37, 0x10) - deck36) * 0x60) >> 4));
        score[2] = (short)((short)work + statusScore);
        int r8 = 0, r1 = 0;
        for (int i = 0; i < 3; i++)
            if (r1 < score[i]) { r8 = i; r1 = score[i]; }
        return r8;
    }

    /// <summary>The per-player task's r4 as logged in melonDS at 0x02180F18 (see Sub7Switch). The port has no heap
    /// addresses; every logged value (0x0220C3E8, 0x0220C288, 0x0220C248) gives the same pick for every input (BattleAiSub7Tests).</summary>
    public const uint StackTaskR4 = 0x0220C3E8;
    /// <summary>The per-player AI works: 0x02181B08 + 0x10C·p in overlay 11's .bss (BattleAI_Create 0x02172A60).</summary>
    private const uint AiWorkBase = 0x02181B08, AiWorkStride = 0x10C;

    // ---------------------------------------------------------------- state 8 = 0x0217DF88

    private void State8(BattleAiPlayer o)
    {
        var deck = o.Deck!;
        if (o.F81 != 0)
        {
            if ((deck.Flags24 & 2) != 0 || o.F81 > 7)
            {
                o.Action = 1; o.F81 = 0; o.F82 = 0;
                return;
            }
            o.F81++;
            return;
        }
        if (deck.BattleCount < 2) { o.Action = 1; o.F81 = 0; return; }   // deck +0x38
        int how = o.F82;
        var cur = deck.Current;
        if (how == 0)
        {
            int max = cur?.MaxHp ?? -1, hp = cur?.Hp ?? -1;
            if (hp < max >> 1 && o.State!.CheckD()) how = 1;
            else if (o.State!.Check10()) how = 2;
            else how = o.State.Try(0x22) && (deck.Flags28 & 0x800000) != 0 ? 3 : 0;
        }
        BattleAiKoma? pick = null;
        switch (how)
        {
            case 0:
                // the original loops until a random bit picks a record (current excluded, HP ≥ 1); with no such
                // record it never ends. The port stops after a pass that finds no candidate at all.
                while (pick is null)
                {
                    bool any = false;
                    foreach (var r in deck.Battle)
                    {
                        if (r == cur || r.Hp < 1) continue;
                        any = true;
                        if ((_rng.Next() & 1) != 0) { pick = r; break; }
                    }
                    if (!any) break;
                }
                break;
            case 1:
            {
                int best = 0;
                foreach (var r in deck.Battle)
                {
                    if (r == cur || r.Hp < best) continue;
                    if (best == r.Hp && pick is not null && pick.MaxHp - best > r.MaxHp - best) continue;
                    best = r.Hp;
                    pick = r;
                }
                break;
            }
            case 2:
            {
                int best = -0x80;
                foreach (var r in deck.Battle)
                {
                    if (r == cur || r.Hp <= 0) continue;
                    if (r.TypeScore > best) { best = r.TypeScore; pick = r; }
                }
                if (best < 0) pick = null;
                break;
            }
            case 3:
                pick = deck.Battle.Find(r => r != cur && r.Hp >= 0 && (r.Flags68 & 0x800000) != 0);
                break;
        }
        if (pick is null) { o.Action = 1; o.F81 = 0; return; }
        o.Pointer.Touch(pick.CellX, pick.CellY, 4);
        o.F81++;
    }

    // ---------------------------------------------------------------- state 9 = 0x021805F0

    private void State9(BattleAiPlayer o)
    {
        var deck = o.Deck!;
        bool done;
        if ((deck.Flags28 & 0x80) != 0) done = (deck.Current?.HpRatio ?? 0) == 0x100;
        else if ((deck.Flags28 & 0x100) != 0) done = deck.Deck5CD == deck.Deck5CC;
        else done = true;
        if (done) { o.FAD = 0; o.FAC = 0; o.Action = 1; return; }
        switch (o.FAC)                                                    // table 0x021815FC
        {
            case 0: Charge0(o); break;                                    // 0x02180690
            case 1:                                                       // 0x02180774
                if (o.FAD < 5) { o.FAD++; return; }
                if (_w.State(o.Index) == 0xC) return;
                o.FAD = 0; o.FAC = 0; o.Action = 1;
                break;
            case 2:                                                       // 0x021807B4
                if (!Reacting(o) && o.Dist[o.Nearest] > 0x7FFF) { o.Pad.Pulse = 0x4000; return; }
                o.FAD = 0; o.FAC = 0; o.Action = 1;
                break;
        }
    }

    private void Charge0(BattleAiPlayer o)
    {
        if (o.FAD == 0)
        {
            if (!Free(o.Index)) return;                                   // FUN_0217335C(obj, 0) == 0 (0x02180758)
            if ((o.FlagsD4 & 2) != 0) o.FAD++;
            return;
        }
        var file = o.Deck?.Current?.File;
        int rec = -1;
        if (file is not null)
        {
            int idx = _t.S8(BattleAiTables.AttackRecordIndex + 0xB);     // FUN_021733B4(0xB)
            if (idx >= 0) rec = file.RecordOffset(idx);
        }
        if (rec < 0) { o.FAD = 0; o.FAC = 0; o.Action = 1; return; }
        if (file!.S32(rec) == 1) o.FAC = 2;
        else
        {
            o.FAC = 1;
            if (Attack is not null) Attack.Command(o, 0xB);                // FUN_0217D8D0(obj, 0xB)
            else Untranslated("FUN_0217D8D0 (command node) without BattleAiAttack");
        }
        o.FAD = 0;
    }

    /// <summary>FUN_0217335C(obj, 0): 1 when the state is NOT in the list 0x021810EC (0x02173370 at the list end), 0 on a match.</summary>
    private bool Free(int p)
    {
        for (uint i = 0; ; i++)
        {
            sbyte s = _t.S8(BattleAiTables.HurtStates + i);
            if (s < 0) return true;
            if (s == _w.State(p)) return false;
        }
    }

    // ---------------------------------------------------------------- state 10 = 0x02180814

    private void State10(BattleAiPlayer o)
    {
        var f = Fields(o);
        int v = Math.Min((int)o.State!.P16(0xA), 0x1000);
        int n = (0x1000 - v) * 0x400 >> 16;
        if (n < 1) n = 1;
        if (n > 0x3F) n = 0x40;
        if ((o.FlagsD4 & 2) != 0) o.Pad.Held |= 2;
        byte b = f.FC8++;
        if (n <= b)
        {
            o.Pad.Pulse |= f.FC9 == 0 ? 4u : 8u;
            f.FC9 = (byte)(1 - f.FC9);
            f.FC8 = 0;
        }
        bool reacting = Reacting(o);
        if (!_w.Status0215922C(o.Index) || reacting)
        {
            f.FC9 = 0; f.FC8 = 0;
            o.Action = 1;
            o.Pad.Held &= ~2u;
        }
    }

    // ---------------------------------------------------------------- state 11 = 0x021808F4

    private void State11(BattleAiPlayer o)
    {
        var f = Fields(o);
        if (f.FD2 == 0) Seek11(o);                                        // 0x02180938
        else if (f.FD2 == 1) Go11(o);                                     // 0x02180A98
    }

    private void Seek11(BattleAiPlayer o)
    {
        var f = Fields(o);
        int px = _w.PosX(o.Index), py = _w.PosY(o.Index);
        int best = 0x7FFFFFFF, tx = 0, ty = 0;
        AiFieldObject? sel = null;
        foreach (var obj in _ai.Tracked)                                  // root +0x14 list
        {
            if (obj.Kind39 != 2 && obj.Kind39 != 8 && obj.Kind39 != 9) continue;
            int d = Math.Abs(obj.X - px) + Math.Abs(obj.Y - py);
            if (d < best)
            {
                tx = obj.X + (obj.X < px ? 0x1000 : -0x1000);
                ty = obj.Y;
                sel = obj;
                best = d;
            }
        }
        if (sel is null) { o.Action = 1; return; }
        f.ObjCC = sel;
        f.FD2 = 1;
        f.FD3 = 0;
        MoveOf(o)?.SetTarget(tx, ty, -1);
    }

    private void Go11(BattleAiPlayer o)
    {
        var f = Fields(o);
        var mv = MoveOf(o);
        switch (f.FD3)
        {
            case 0:
                if (mv is null || (mv.Flags & 4) != 0) { f.FD3++; return; }
                if (mv.Mode == 0) { f.ObjCC = null; f.FD2 = 0; f.FD3 = 0; o.Action = 1; }
                return;
            case 1:
                if (f.ObjCC is { } obj) mv?.MoveToPoint(obj.X, obj.Y);    // FUN_02177010(move, object position)
                f.FD3++;
                return;
            case 2:
                if ((mv?.Mode ?? 0) == 0) f.FD3++;
                return;
            case 3:
                f.ObjCC = null; f.FD2 = 0; f.FD3 = 0;
                o.D0 = (short)(_rng.Next() % 0x5A + 0x10E);               // FUN_0200D338 remainder
                o.F39 = 2;                                                // FUN_0217AB84(obj, 1)
                o.F3E = 0;
                o.F3A = (o.DisabledAttacks & 2) != 0 ? (byte)0 : (byte)1;
                o.Action = 2;
                o.FlagsD4 |= 0x400;
                return;
        }
    }

    // ---------------------------------------------------------------- the result rating 0x021793A8

    /// <summary>
    /// 0x021793A8(stats, ai_param.bin), called by ov06 0x0216002C through 0x02172FEC(ai, stats) after a battle; the
    /// result goes to FUN_0207263C(FUN_02071F08(), rating, 0). For each of the first 0x51 personality records k: the
    /// record qualifies when its +0x2E ≤ stats +0x2E and (its s8 +0x2F &lt; 0 or save +0xA14 bit [+0x2F] is set).
    /// For every bit i (0..0x27) of the record's mask (+0/+4): odd i &lt; 4 skipped; values are u16 at +8 + i (i &lt; 4) or
    /// u8 at +8 + i, record vs stats; a positive limit 0x02181224[i] replaces the record's value; for i in 12..14 and k
    /// in [t, t + 3] for an entry t of 0x021811D8 the record's value is 0x60 and the comparison is reversed, as it is for
    /// i = 5 / 8 when 12 &lt; k &lt; 17. Normally the record fails when stats &lt; value; reversed when value &lt; stats.
    /// A failing record gets −1, a passing one (matched bits − 1) (the counts start at 0xFF). The result is the last k
    /// with a count ≥ 0, except that k = 0x4D..0x50 does not replace an earlier pick 1..0x4C whose count is 0; 0 when
    /// none.
    /// </summary>
    public static int Rate(ReadOnlySpan<byte> stats, byte[] aiParam, BattleAiTables t, Func<int, bool> saveFlagA14)
    {
        var count = new sbyte[0x51];
        Array.Fill(count, (sbyte)-1);
        for (int k = 0; k < 0x51; k++)
        {
            int r = k * 0x30;
            if (r + 0x30 > aiParam.Length) break;
            var rec = aiParam.AsSpan(r, 0x30);
            if (rec[0x2E] > stats[0x2E]) continue;
            sbyte flag = (sbyte)rec[0x2F];
            if (flag >= 0 && !saveFlagA14(flag)) continue;
            bool ok = true;
            for (int i = 0; i < 0x28; i++)
            {
                uint mask = (uint)(rec[(i >> 5) * 4] | rec[(i >> 5) * 4 + 1] << 8 | rec[(i >> 5) * 4 + 2] << 16 | rec[(i >> 5) * 4 + 3] << 24);
                if ((mask & 1u << (i & 31)) == 0) continue;
                int v, s;
                if (i < 4)
                {
                    if ((i & 1) != 0) continue;
                    v = rec[8 + i] | rec[9 + i] << 8;
                    s = stats[8 + i] | stats[9 + i] << 8;
                }
                else { v = rec[8 + i]; s = stats[8 + i]; }
                bool normal = true;
                uint limit = (uint)(t.U8(0x02181224u + (uint)i * 4) | t.U8(0x02181225u + (uint)i * 4) << 8
                    | t.U8(0x02181226u + (uint)i * 4) << 16 | t.U8(0x02181227u + (uint)i * 4) << 24);
                if ((int)limit > 0) v = (int)limit;
                if ((uint)(i - 0xC) < 3)
                    for (uint e = 0; ; e++)
                    {
                        int tk = t.S8(0x021811D8 + e);
                        if (tk < 0) break;
                        if (tk <= k && k <= tk + 3) { v = 0x60; normal = false; break; }
                    }
                if ((i == 5 || i == 8) && k > 0xC && k < 0x11) normal = false;
                if (normal ? s < v : v < s) { ok = false; break; }
                count[k]++;
            }
            if (!ok) count[k] = -1;
        }
        int pick = -1;
        sbyte pc = -1;
        for (int k = 0; k < 0x51; k++)
        {
            if (count[k] < 0) continue;
            if (pc == 0 && pick != 0 && pick < 0x4D && k > 0x4C) continue;
            pick = k;
            pc = count[k];
        }
        return pick < 0 ? 0 : pick;
    }
}
