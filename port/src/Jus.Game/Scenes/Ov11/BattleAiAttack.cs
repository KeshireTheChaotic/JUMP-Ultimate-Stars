using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov11;

/// <summary>
/// The navigation calls the attack state makes (BattleAI_Move.cpp, translated elsewhere). Each mirrors the original's
/// behaviour with no move object (FUN_0217B4F0 returning 0): every call returns at once. The navigation code
/// implements this and is set on <see cref="BattleAiAttack.Move"/>.
/// </summary>
public interface IBattleAiMoveHooks
{
    /// <summary>FUN_0217B4F0(deck) ≠ 0: the current koma record's move object (+8) exists.</summary>
    bool HasMove(BattleAiPlayer o);
    /// <summary>move +0x180 (bit 4 read by the attack command 1) and its clear (&amp;= ~4).</summary>
    uint Flags180(BattleAiPlayer o);
    void ClearFlags180(BattleAiPlayer o, uint bits);
    /// <summary>move +0x18B (read by the attack command 11).</summary>
    byte State18B(BattleAiPlayer o);
    /// <summary>FUN_02176D14(move).</summary>
    void Reset(BattleAiPlayer o);
    /// <summary>FUN_02176D64(move, {x, y}, floor record).</summary>
    void GoTo(BattleAiPlayer o, int x, int y, int floorRecord);
    /// <summary>FUN_02177010(move, {x, y}).</summary>
    void Approach(BattleAiPlayer o, int x, int y);
}

/// <summary>No move object: what FUN_02176D14 / FUN_02176D64 / FUN_02177010 do with a null move.</summary>
public sealed class NoMoveHooks : IBattleAiMoveHooks
{
    public static readonly NoMoveHooks Instance = new();
    public bool HasMove(BattleAiPlayer o) => false;
    public uint Flags180(BattleAiPlayer o) => 0;
    public void ClearFlags180(BattleAiPlayer o, uint bits) { }
    public byte State18B(BattleAiPlayer o) => 0;
    public void Reset(BattleAiPlayer o) { }
    public void GoTo(BattleAiPlayer o, int x, int y, int floorRecord) { }
    public void Approach(BattleAiPlayer o, int x, int y) { }
}

/// <summary>The attack-state fields of an AI object (offsets in the 0x10C-byte object) that the base class does not
/// carry, plus its command node (+0x30) and branch node (+0x34).</summary>
public sealed class AiAttackFields
{
    public byte F3B, F3F, F40, F41, F42, F43, F47, F50, F51;   // +0x3B, +0x3F..+0x43, +0x47, +0x50, +0x51
    public ushort F44;                                          // +0x44
    public uint F48;                                            // +0x48
    public uint F9C;                                            // +0x9C (jump sub-state buttons)
    public readonly AiCommandNode Command = new();
    public readonly AiBranchNode Branch = new();
}

/// <summary>BattleAIObj_CreateCommandNode 0x0217D798 (0x10 bytes, task 0x95000): +0 pad, +4 pointer, +8 command,
/// +0xC counter; <see cref="Handler"/> = the task's function (0x0217D92C = idle).</summary>
public sealed class AiCommandNode
{
    public uint Handler = 0x0217D92C;
    public int Cmd;
    public byte Counter;
}

/// <summary>BattleAIObj_CreateBranchNode 0x0217CED0 (0x14 bytes, task 0x94000, created asleep): +0 the AI-file record
/// (offset, −1 = none), +0xC u16 counter, +0xE attack number (0xFF), +0xF phase, +0x10 / +0x11 / +0x13 counters,
/// +0x12 busy; <see cref="Handler"/> = record type 1..3 (table 0x021819B0) or 0 = the watcher FUN_0217D0B4.</summary>
public sealed class AiBranchNode
{
    public bool Awake;
    public int Handler;
    public int Rec = -1;
    public BattleAiAttackFile? File;
    public ushort C;
    public sbyte E = -1, F;
    public byte B10, B11, B12, B13;
    public uint Dir8;   // +8 (handler 3's direction)
}

/// <summary>
/// The CPU's attack half (BattleAI.cpp attack state, BattleAI_JobAtkCmd.cpp, BattleAI_JobAtkBrh.cpp):
/// <list type="bullet">
/// <item>action state 2 = 0x0217A608: the step +0x39 through the table 0x02181980 (12 entries, 0x0217ABBC …
/// 0x0217CDBC), then the support/koma-switch machine +0x40, then the switch to step 9/10;</item>
/// <item>the command node task 0x95000 (handlers by attack number, table 0x02181478) and the branch node task 0x94000
/// (watcher FUN_0217D0B4, handlers by record type, table 0x021819B0): the button presses;</item>
/// <item>the jump sub-states +0xA0 (table 0x021815E0, entries 1–4; only 1–4 are ever set, by FUN_0217FBCC).</item>
/// </list>
/// What is not translated is listed in <see cref="Untranslated"/> calls and the report.
/// </summary>
public sealed class BattleAiAttack
{
    private readonly BattleAi _ai;
    private readonly IBattleAiWorld _w;
    private readonly BattleAiTables _t;
    private readonly Mt19937 _rng;
    private readonly Action<string>? _log;
    private readonly HashSet<string> _logged = [];
    private readonly AiAttackFields[] _f;
    public BattleAiProbes Probes { get; }
    /// <summary>The navigation (BattleAI_Move.cpp); the default has no move object.</summary>
    public IBattleAiMoveHooks Move { get; set; } = NoMoveHooks.Instance;

    public BattleAiAttack(BattleAi ai, IBattleAiWorld world, BattleAiTables tables, Mt19937 rng, BattleAiProbes probes,
        int players, Action<string>? log = null)
    {
        _ai = ai; _w = world; _t = tables; _rng = rng; Probes = probes; _log = log;
        _f = new AiAttackFields[players];
        for (int i = 0; i < players; i++) _f[i] = new AiAttackFields();
    }

    public AiAttackFields Fields(BattleAiPlayer o) => _f[o.Index];

    private void Untranslated(string what)
    {
        if (_logged.Add(what)) _log?.Invoke($"BattleAI: untranslated {what}");
    }

    // ---------------------------------------------------------------- helpers

    private static uint Bit(long n) => n is >= 0 and < 32 ? 1u << (int)n : 0;
    private uint U32(uint a) => (uint)(_t.U8(a) | _t.U8(a + 1) << 8 | _t.U8(a + 2) << 16 | _t.U8(a + 3) << 24);
    private uint Rand(uint n) => _rng.Next() % n;                       // FUN_02031070 + FUN_0200D338 remainder
    private int RecordIndex(int attack) => _t.S8((uint)(BattleAiTables.AttackRecordIndex + attack));   // FUN_021733B4

    /// <summary>FUN_0217B7CC(file, FUN_021733B4(attack)): the record offset, −1 = 0.</summary>
    private int RecordOf(BattleAiAttackFile? f, int attack)
    {
        if (f is null) return -1;
        int idx = RecordIndex(attack);
        return idx < 0 ? -1 : f.RecordOffset(idx);
    }

    private BattleAiPlayer? Obj(int p) => p >= 0 && p < _ai.Players.Length ? _ai.Players[p] : null;
    private bool Usable(int p) => Obj(p)?.HasChara == true;

    /// <summary>FUN_0217BFE0: the character's state is in the list 0x021813CC.</summary>
    public bool Attacking(int p)
    {
        for (uint i = 0; ; i++)
        {
            sbyte s = _t.S8(0x021813CC + i);
            if (s < 0) return false;
            if (s == _w.State(p)) return true;
        }
    }

    /// <summary>FUN_0217335C(obj, skip): 1 when the state is NOT in the list 0x021810EC (asm 0x02173370 returns 1 at
    /// the list end, 0x0217339C returns 0 on a match; entries 9/10/11 are skipped when asked).</summary>
    public bool Free(int p, bool skip)
    {
        for (uint i = 0; ; i++)
        {
            sbyte s = _t.S8(BattleAiTables.HurtStates + i);
            if (s < 0) return true;
            if ((!skip || (s != 9 && s != 10 && s != 11)) && s == _w.State(p)) return false;
        }
    }

    /// <summary>FUN_02173318: the state is in the list 0x021810A8.</summary>
    public bool Busy(int p)
    {
        for (uint i = 0; ; i++)
        {
            sbyte s = _t.S8(BattleAiTables.BusyStates + i);
            if (s < 0) return false;
            if (s == _w.State(p)) return true;
        }
    }

    private bool Untouchable(int p) => (_w.Col3C(p) & 0x10000000) != 0 || (_w.Col40(p) & 0x18000000) != 0;   // FUN_021733DC

    /// <summary>FUN_0217AA58: probes of the current koma removed, +0xD4 &amp;= ~0x1100, +0x39/+0x3E/+0x3A = 0.</summary>
    public void Reset(BattleAiPlayer o)
    {
        Probes.RemoveAll(o.Deck?.Current);
        o.FlagsD4 &= 0xFFFFEEFF;
        o.F39 = 0; o.F3E = 0; o.F3A = 0;
    }

    private void Quit(BattleAiPlayer o)
    {
        Reset(o);
        o.Action = 1;
    }

    /// <summary>FUN_0217AA8C(obj, target, attack, arg): step 1 with this attack, unless it is disabled (+0x4C).</summary>
    public bool StartWith(BattleAiPlayer o, sbyte target, byte attack)
    {
        if ((o.DisabledAttacks & Bit(attack)) != 0) return false;
        o.F39 = 1; o.F3E = 0; o.Target = target; o.F3A = attack;
        Place(o, o.Deck?.Current, attack, 0);
        return true;
    }

    /// <summary>FUN_0217AB4C(obj, target, +0x43): step 6.</summary>
    public void StartStep6(BattleAiPlayer o, sbyte target, byte f43)
    {
        o.F39 = 6; o.F3E = 0; o.Target = target; Fields(o).F43 = f43;
    }

    /// <summary>FUN_0217AB68: step 6 or 7.</summary>
    public static bool InStep6Or7(BattleAiPlayer o) => (byte)(o.F39 - 6) < 2;

    private bool Place(BattleAiPlayer o, BattleAiKoma? r, int attack, int slot) => Probes.Place(o.Index, r, attack, slot);

    private static int Size(BattleAiKoma? r) => r?.Node.CellSize ?? 0;   // FUN_02174F4C (record [1] +8)

    // ---------------------------------------------------------------- action state 2 = 0x0217A608

    public void Run(BattleAiPlayer o)
    {
        var f = Fields(o);
        switch (o.F39)                                                        // table 0x02181980
        {
            case 0: Choose(o); break;          // 0x0217ABBC
            case 1: Approach(o); break;        // 0x0217B0F0
            case 2: Wait(o); break;            // 0x0217B7F0
            case 3: Execute(o); break;         // 0x0217B8F8
            case 4: WaitEnd(o); break;         // 0x0217BB58
            case 5: Combo(o); break;           // 0x0217BBAC
            case 6: Step6(o); break;           // 0x0217C16C
            case 7: Step7(o); break;           // 0x0217C2C0
            case 8: KomaCombo(o); break;       // 0x0217C508
            case 9: Steer(o); break;           // 0x0217CAB4
            case 10: Aim(o); break;            // 0x0217CCF8
            case 11: Touch(o); break;          // 0x0217CDBC
            default: Untranslated($"attack step {o.F39} (beyond the 12-entry table 0x02181980)"); break;
        }
        var deck = o.Deck!;
        switch (f.F40)
        {
            case 1:
                if (o.F39 != 5 || !o.State!.Try(0x1D) || deck.Deck5CD == 0) { f.F40 = 0; break; }
                if (o.State.Try(0x1A)) { f.F40 = 0; break; }
                if (!o.State.Disabled(0x12))
                {
                    var list = new List<BattleAiKoma>();
                    var sizes = new List<int>();
                    foreach (var r in deck.Support)
                    {
                        int cs = Size(r);
                        if ((r.Flags68 & (Bit((byte)(cs + 0xD)) | Bit((byte)(cs + 0xB)) | Bit((byte)(cs + 0xF)))) == 0)
                        { list.Add(r); sizes.Add(cs); }
                    }
                    if (list.Count != 0)
                    {
                        int k = (int)Rand((uint)list.Count);
                        list[k].Probe.Awake = true;                                  // FUN_02028330
                        Place(o, list[k], (sbyte)sizes[k], 0);
                    }
                }
                f.F40++;
                break;
            case 2: case 3: case 4:
            {
                if (o.Target < 0) o.Target = (sbyte)o.Nearest;
                var hits = new List<BattleAiKoma>();
                foreach (var r in deck.Support)
                    if ((r.Contact6C0 & Bit(o.Target)) != 0) hits.Add(r);
                BattleAiKoma? pick = hits.Count == 0 ? null : hits[(int)(o.State!.Random % (uint)hits.Count)];
                if (pick is null) f.F40++;
                else
                {
                    o.Pointer.Touch(pick.CellX, pick.CellY, 4);
                    o.Frames3C = 0;
                    f.F40 = 5;
                }
                break;
            }
            case 5:
                foreach (var r in deck.Support)
                {
                    r.Probe.Awake = false;                                            // FUN_020282F4
                    Probes.RemoveAll(r);
                }
                f.F40 = 0;
                break;
            case 0x10:
                f.F40 = deck.Deck5CD == 0 ? (byte)0 : (byte)(f.F40 + 1);
                break;
            case 0x11:
            {
                uint k = deck.SupportCount == 0 ? 0 : o.State!.Random % deck.SupportCount;
                // the asm (0x0217A914) never counts k down: only the first support is taken, when k == 0
                BattleAiKoma? pick = k == 0 && deck.Support.Count > 0 ? deck.Support[0] : null;
                if (pick is not null)
                {
                    o.Pointer.Touch(pick.CellX, pick.CellY, 4);
                    o.Frames3C = 0;
                }
                f.F40 = 0;
                break;
            }
        }
        if (Attacking(o.Index))
        {
            var cur = deck.Current;
            int a = (sbyte)o.F3A;
            if (a > 0xC && (byte)(a - 0xD) < 2) a = (sbyte)(a + (Size(cur) - 3) * 2);
            bool ok = false;
            if (a >= 1 && a <= 0x17)
            {
                int rec = RecordOf(cur?.File, a);
                ok = rec >= 0 && cur!.File!.U8(rec + 0x94) != 0;
            }
            if (ok && o.F39 != 9) { o.F39 = 9; o.F3E = 0; }
            else if (_w.CharaCC(o.Index) != 0 && o.F39 != 10) { o.F39 = 10; o.F3E = 0; }
        }
    }

    // ---- step 0: choose (0x0217ABBC) ----
    private void Choose(BattleAiPlayer o)
    {
        if (o.Target < 0) { Quit(o); return; }
        var deck = o.Deck!;
        var st = o.State!;
        var cur = deck.Current;
        o.F3A = 0;
        if (!Free(o.Index, false)) return;
        int t = o.Target;
        if (Untouchable(t)) { Quit(o); return; }
        bool dis6 = st.Disabled(6);
        if (!dis6 && _w.State(t) == 3 && o.Dist[t] <= 0x50 && st.Chance(o.Level))
        {
            o.F3A = 8;
            Place(o, cur, 8, 0);
            o.F39++;
            return;
        }
        if (!st.Disabled(8) && deck.Alive > 1 && deck.Deck5CD != 0)
        {
            int lv = (sbyte)(o.Level - 5);
            if (lv < 0) lv = 0;
            if (st.Chance(lv & 0xFF))
            {
                foreach (var r in deck.Battle) r.FlagsA8 &= 0xFFFFFBFF;
                o.F3A = 0xC;
                Place(o, cur, 0xC, 0);
                o.F39++;
                return;
            }
        }
        uint rnd = st.Random;
        var f = Fields(o);
        if ((rnd & 3) == 0)
        {
            uint Ranges(int k) => cur is null ? 0 : cur.RangeX[k] | cur.RangeTop[k] | cur.RangeBottom[k];   // FUN_0217B0A8/C0/D8
            int k = o.Param10A < 0xA1 ? (o.Param10A < 0x51 ? 0 : 1) : 2;
            f.F48 = Ranges(k) & 0x7E;
            if (f.F48 == 0)
            {
                uint u = (uint)k;
                do
                {
                    u--;
                    if (u > 0x7FFFFFFF) break;
                    f.F48 = (f.F48 | Ranges((int)u)) & 0x7E;
                } while (f.F48 == 0);
                if (f.F48 == 0) { Quit(o); return; }
            }
            if (st.Disabled(0)) f.F48 &= 0xFFFFFFD5;
            if (st.Disabled(1)) f.F48 &= 0xFFFFFFAB;
            if (f.F48 == 0) { Quit(o); return; }
            var list = new List<int>();
            for (int u = 0; u < 0x18; u++) if ((f.F48 & Bit(u)) != 0) list.Add(u);
            if (list.Count != 0) Place(o, cur, list[(int)Rand((uint)list.Count)], 0);
        }
        else
        {
            uint sum = 0;
            for (uint i = 0; _t.S8(0x02181438 + i * 3) >= 0; i++)
            {
                sum += st.P(_t.S8(0x0218143A + i * 3) + 8);
                if (!st.Disabled(_t.S8(0x02181439 + i * 3)) && ((rnd >> 1) & 0xFF) <= sum)
                {
                    byte atk = _t.U8(0x02181438 + i * 3);
                    if (atk == 0x7F) { f.F40 = 0x10; o.F3A = 0; }
                    else o.F3A = atk;
                    break;
                }
            }
            if (o.F3A != 0) Place(o, cur, (sbyte)o.F3A, 0);
        }
        o.F39++;
        o.F3E = 0;
    }

    // ---- step 1: approach / time (0x0217B0F0) ----
    private void Approach(BattleAiPlayer o)
    {
        var deck = o.Deck!;
        var cur = deck.Current;
        int p = o.Index, t = o.Target;
        var tgt = Obj(t);
        if (o.F3A == 8 && _w.State(t) != 3) { o.F39 = 0; o.F3E = 0; return; }
        int res;
        if ((o.FlagsD4 & 2) == 0)
        {
            Turn(o);
            bool found = false;
            for (int i = 0; i < 2; i++)
            {
                if (o.State!.Disabled(i + 2)) continue;
                if (i != 0 && ((o.FlagsD4 & 0x2000000) != 0 || _w.MoveVy(p) < 0)) continue;
                if (cur is not null && (BattleAiProbes.Contact6C(cur, i) & Bit(t)) != 0) { found = true; o.F3A = (byte)(i + 9); break; }
            }
            if (found)
            {
                Move.Reset(o);
                o.F39 = 3; o.F3E = 0;
                return;
            }
            res = 0;
        }
        else
        {
            bool b1 = false, b2 = false;
            uint any = 0;
            var c = new uint[2];
            var cand = new sbyte[4];
            for (int i = 0; i < 2; i++)
            {
                c[i] = cur is null ? 0 : BattleAiProbes.Contact6C(cur, i);                     // FUN_0217B504
                any |= c[i];
                uint m = Bit(t);
                sbyte no = cur is null ? (sbyte)-1 : cur.Probe.AttackNo[i];                   // FUN_0217B51C
                if ((c[i] & (m | m << 4)) == 0) cand[i] = -1; else { b1 = true; cand[i] = no; }
                if ((c[i] & 0xFF) == 0) cand[i + 2] = -1; else { b2 = true; cand[i + 2] = no; }
            }
            if (any == 0) res = -1;
            else
            {
                int pick = -1;
                if (b1) pick = Pick(o, cand[0], cand[1], c);
                else if (b2) pick = Pick(o, cand[2], cand[3], c);
                if (pick >= 0)
                {
                    Move.Reset(o);
                    o.F3A = (byte)pick;
                    o.F3E = 0;
                    o.F39++;
                    return;
                }
                res = 0;
            }
        }
        _ = res;   // res 0 and −1 both continue below (0x0217B328)
        bool noMove = !Move.HasMove(o) || (Move.Flags180(o) & 4) != 0;
        if (noMove)
        {
            if (Turn(o))
            {
                if ((o.FlagsD4 & 2) != 0 && cur is not null)
                    for (int i = 0; i < 2; i++)
                        if ((BattleAiProbes.Contact6C(cur, i) & Bit(t)) != 0)
                        {
                            o.F39 = o.F3A == 0 ? (byte)7 : (byte)(o.F39 + 1);
                            o.F3E = 0;
                            if (Move.HasMove(o)) Move.ClearFlags180(o, 4);
                            return;
                        }
                if (Move.HasMove(o)) Move.ClearFlags180(o, 4);
                Quit(o);
            }
        }
        else if (_w.State(t) != 0x17 && tgt is not null)
        {
            if (o.Dist[t] < 0x2800 && o.FloorRecord == tgt.FloorRecord && o.F3E > 2)
            {
                o.F39 = 0; o.F3E = 0;
                Move.Reset(o);
            }
            else
            {
                if (o.F3E != 0xFF) o.F3E++;
                if ((tgt.FlagsD4 & 2) == 0)
                {
                    if (!_w.FloorKindUsable(tgt.FloorKind)) { o.F39 = 0; o.F3E = 0; }
                    else Move.GoTo(o, _w.PosX(t), tgt.FloorY, tgt.FloorRecord);
                }
                else Move.GoTo(o, _w.PosX(t), _w.PosY(t), -1);
            }
        }
    }

    /// <summary>FUN_0217B534(obj, candidates, contacts): which candidate attack to use.</summary>
    private int Pick(BattleAiPlayer o, sbyte c0, sbyte c1, uint[] contacts)
    {
        var cur = o.Deck!.Current;
        var file = cur?.File;
        uint guarded = 0;
        if (o.State!.Chance(o.Level))
            for (int j = 0; j < 4; j++)
            {
                var other = Obj(j);
                if (other is null || other == o || other.Deck is not { } d) continue;
                uint a8 = d.Current?.FlagsA8 ?? 0;
                if ((a8 & 0x80) != 0 || (a8 & 0x100) != 0) guarded |= Bit(j) & 0xFF;
                if (d.CurrentSupport is { } s && (s.FlagsA8 & 0x100) != 0) guarded |= (Bit(j) << 4) & 0xFF;
            }
        var buf = new sbyte[2];      // the static DAT_021AC1B8
        int n = 0;
        bool guardedHit = false;
        sbyte[] cand = [c0, c1];
        for (int k = 0; k < 2; k++)
        {
            sbyte a = cand[k];
            buf[k] = -1;
            if (a < 0 || a >= 0x18 || (o.DisabledAttacks & Bit(a)) != 0) continue;
            if ((guarded & contacts[k]) == 0) { buf[n++] = a; continue; }
            guardedHit = true;
            int rec = RecordOf(file, a);
            if (rec < 0) continue;
            bool counter = false;
            for (int e = 0; e < file!.EntryCount(rec); e++)
            {
                byte kind = file.U8(BattleAiAttackFile.Entry(rec, e) + 0x18);
                if (kind == 2 || kind == 4) counter = true;
            }
            if (counter) buf[n++] = a;
        }
        if (n == 1) return buf[0];
        if (n > 1) return buf[(int)Rand((uint)n)];
        int res = -1;
        if (guardedHit && !o.State.Disabled(4) && o.Deck.Deck5CD != 0 && file is not null)
        {
            int best = 0x100;
            // r10 is not initialised before this loop in the original (0x0217B740); a record without a type-4 entry
            // keeps the previous value. The port starts it at 0x100 (never below best).
            int v = 0x100;
            int size = Size(cur);
            for (int i = 0; i < 2; i++)
            {
                int a = (sbyte)(i + (sbyte)((size - 3) * 2 + 0xD));
                int rec = RecordOf(file, a);
                if (rec >= 0)
                    for (int e = 0; e < file.EntryCount(rec); e++)
                    {
                        int en = BattleAiAttackFile.Entry(rec, e);
                        if (file.U8(en + 0x18) == 4) { v = file.S16(en + 0x14); break; }
                    }
                if (v < best) { res = a; best = v; }
            }
        }
        return res;
    }

    /// <summary>FUN_0217C01C: turn to face the target (bit 0x80 = facing left); true once facing it.</summary>
    private bool Turn(BattleAiPlayer o)
    {
        var pad = o.Pad;
        int dx = _w.PosX(o.Index) - _w.PosX(o.Target);
        switch (o.F3E)
        {
            case 0:
                if (dx < 0) { if ((o.FlagsD4 & 0x80) == 0) return true; }
                else if ((o.FlagsD4 & 0x80) != 0) return true;
                if ((o.FlagsD4 & 2) == 0) o.F3E += 2;
                else { Move.Reset(o); o.F3E++; }
                break;
            case 1:
            {
                uint m;
                if (dx < 0) { m = 4; pad.Held = 4; }
                else m = 8;
                if (!pad.Recent(m, 0xF)) o.F3E++;
                break;
            }
            case 2:
                pad.Held = dx < 0 ? 4u : 8u;
                o.F3E++;
                break;
            case 3: case 4:
                o.F3E++;
                break;
            case 5:
                pad.Held &= 0xFFFFFFF3;
                o.F3E = 0;
                return true;
        }
        return false;
    }

    // ---- step 2 (0x0217B7F0) ----
    private void Wait(BattleAiPlayer o)
    {
        bool b1 = (byte)(o.F3A - 3) < 2, b2 = (byte)(o.F3A - 7) < 2;
        if ((o.FlagsD4 & 2) != 0 && (b1 || b2))
        {
            if (b1 && o.Pad.Recent((o.FlagsD4 & 0x80) != 0 ? 0x100u : 0x200u, 0xD)) return;
            if (b2 && o.Pad.Recent(2, 10)) return;
        }
        o.F39 = 3;
        Fields(o).F3F = 0;
        o.F3E = 0;
    }

    // ---- step 3: execute (0x0217B8F8) ----
    private void Execute(BattleAiPlayer o)
    {
        int p = o.Index;
        var f = Fields(o);
        if (!Free(p, true)) return;
        if (_w.Chara1EC(p) != 0) return;
        if ((o.FlagsD4 & 2) != 0 && _w.CharaDB(p) != 0) return;
        if (o.F3E == 0)
        {
            if (o.F3A == 0) o.F39 = 4;
            else Command(o, o.F3A);
        }
        else if (o.F3E > 3)
        {
            var cur = o.Deck!.Current;
            uint a = o.F3A;
            bool found = false;
            if ((Bit(a) & 0x7F9980) == 0)
            {
                for (int i = 0; i < 4; i++)
                    if (((cur?.LinkMaskSorted[i] ?? 0) & Bit(a)) != 0) { found = true; break; }   // FUN_0217BFC8
                if (found)
                {
                    if (a == 1) f.F41 = 0;
                    else
                    {
                        found = false;
                        for (int row = 2; row >= 0 && !found; row--)
                            for (uint k = 0; k <= 4; k++)
                            {
                                sbyte v = _t.S8(0x021813E4 + (uint)(row * 10) + k * 2);
                                if (v < 0) break;
                                if (a == (uint)v) { found = true; f.F41 = (byte)(row + 1); break; }
                            }
                    }
                }
            }
            if (!found || (o.FlagsD4 & 0x400) != 0)
            {
                if (o.F3A == 0xC)
                {
                    int idx = 0;
                    foreach (var r in o.Deck.Battle)
                    {
                        if (ReferenceEquals(o.Deck.Current, r)) { f.F51 = (byte)idx; break; }
                        idx = (sbyte)(idx + 1);
                    }
                    o.F39 = 8;
                }
                else o.F39 = 4;
                o.FlagsD4 &= 0xFFFFFBFF;
            }
            else if (!o.State!.Disabled(7) && o.State.P(0xE) != 0)
            {
                o.F39 = 5;
                if (cur is not null) cur.FlagsA8 |= 0x40;                                      // FUN_0217BB30(deck, 1)
                f.F50 = 0xFF;
            }
            else o.F39 = 4;
            o.F3E = 0;
            return;
        }
        o.F3E++;
    }

    // ---- step 4 (0x0217BB58) ----
    private void WaitEnd(BattleAiPlayer o)
    {
        if (Attacking(o.Index)) return;
        var cur = o.Deck!.Current;
        Probes.RemoveAll(cur);
        if (cur is not null) cur.FlagsA8 &= 0xFFFFFFBF;                                       // FUN_0217BB30(deck, 0)
        o.F3A = 0; o.F3E = 0; o.F39 = 0;
        o.Action = 1;
        o.FlagsD4 &= 0xFFFFEEFF;
    }

    // ---- step 5: combo (0x0217BBAC) ----
    private void Combo(BattleAiPlayer o)
    {
        int p = o.Index;
        var f = Fields(o);
        var deck = o.Deck!;
        var cur = deck.Current;
        bool fail = false;
        switch (o.F3E)
        {
            case 0:
            {
                uint m = _w.CharaC4(p);
                var list = new List<int>();
                for (int u = 1; u < 0x18; u++) if (((m | 0x7F9980) & Bit(u)) == 0) list.Add(u);
                if (list.Count == 0) fail = true;
                else
                {
                    bool ok = Place(o, cur, list[(int)Rand((uint)list.Count)], 0);
                    fail = !ok;
                    if (ok)
                    {
                        f.F44 = 0;
                        o.F3E++;
                        if (f.F41 != 0) f.F40 = 1;
                    }
                }
                break;
            }
            case 1:
            {
                byte c = (o.FlagsD4 & 2) == 0 ? _w.CharaF4(p) : _w.CharaF3(p);
                if (c == 0 || BranchBusy(o))
                {
                    if (!Attacking(p)) { o.F39 = 4; o.F3E = 0; }
                    break;
                }
                uint mask = 0;
                for (int i = 0; i < 2; i++)
                {
                    uint ct = cur is null ? 0 : BattleAiProbes.Contact6C(cur, i);
                    if ((ct & Bit(o.Target)) == 0) continue;
                    int a = cur is null ? -1 : cur.Probe.AttackNo[i];
                    if (1 < (byte)(a - 9) || (o.FlagsD4 & 2) == 0)
                    {
                        mask |= Bit((byte)a);
                        if (a > 0xC && a != 0xD && a != 0xE) mask |= Bit((byte)(a + (Size(cur) - 3) * -2));
                    }
                }
                bool success;
                if (mask == 0) success = false;
                else
                {
                    var row = new byte[10];
                    for (uint k = 0; k < 10; k++) row[k] = _t.U8(0x021813E4 + (uint)f.F41 * 10 + k);
                    int best = -1, sel = 0;
                    uint acc = 0;
                    uint r100 = o.State!.Random % 100;
                    for (int i = 0; i < 4; i++)
                    {
                        bool hit = false;
                        ushort link = cur?.LinkMaskSorted[i] ?? 0;
                        for (int k = 0; k < 5; k++)
                        {
                            sbyte b = (sbyte)row[k * 2];
                            if (b >= 0 && (b > 0xC || (link & Bit(b)) != 0) && (mask & Bit(b)) != 0) { hit = true; sel = k; break; }
                        }
                        if (!hit) continue;
                        acc = (acc + (cur is null ? 0u : cur.LinkValueSorted[i])) & 0xFFFF;
                        if ((r100 & 0xFFFF) < acc) { f.F50 = (byte)i; best = sel; }
                    }
                    if (best < 0) success = false;
                    else
                    {
                        sbyte b = (sbyte)row[best * 2];
                        f.F3B = (byte)b;
                        if (b < 0xD) success = true;
                        else if (deck.Deck5CD == 0) success = false;
                        else if (o.State.Try(0x1C))
                        {
                            f.F3B = (byte)(f.F3B + (Size(cur) - 3) * 2);
                            success = true;
                        }
                        else success = false;
                    }
                }
                fail = !success;
                if (!fail)
                {
                    Probes.RemoveAll(cur);
                    f.F3F = 0;
                    o.F3E++;
                }
                break;
            }
            case 2:
                Command(o, (sbyte)f.F3B);
                f.F41++;
                o.F3A = f.F3B;
                o.F3E++;
                break;
            case 3:
                if (f.F41 < o.State!.P(0xE) && f.F41 < 4) o.F3E = 0;
                else { o.F39 = 4; o.F3E = 0; }
                break;
        }
        f.F44 |= (ushort)_w.Col158(p);
        if (fail || (_w.Col40(p) & 0x100000) != 0) { o.F39 = 4; o.F3E = 0; }
    }

    // ---- step 6 (0x0217C16C) ----
    private void Step6(BattleAiPlayer o)
    {
        var f = Fields(o);
        var cur = o.Deck!.Current;
        byte s = o.F3E;
        if (s != 0)
        {
            o.F3E = (byte)(s + 1);
            if (s > 2) { o.F3A = 0; o.F3E = 0; o.F39 = 7; }
            return;
        }
        uint X(int k) => cur?.RangeX[k] ?? 0;                                                  // FUN_0217B0A8
        uint m = f.F43 switch { 0 => X(0) | X(1) | X(2), 1 => X(1) | X(2), 2 => X(2), _ => 0 };
        if ((m & 2) != 0) m &= 0xFFFFFFD7;
        var list = new List<int>();
        for (int u = 1; u < 0x18; u++) if ((m & 0xFFFFF9FF & Bit(u)) != 0) list.Add(u);
        if (list.Count != 0) Place(o, cur, list[(int)Rand((uint)list.Count)], 0);
        o.F3E++;
    }

    // ---- step 7 (0x0217C2C0) ----
    private void Step7(BattleAiPlayer o)
    {
        var cur = o.Deck!.Current;
        var file = cur?.File;
        int t = o.Target;
        int bestSum = -0x8000, sumAtk = -1, sumFirst = 0;
        int earliest = 0x7FFF, earlyAtk = -1;
        for (int i = 0; i < 2; i++)
        {
            uint c = cur is null ? 0 : BattleAiProbes.Contact6C(cur, i);
            uint z = c == 0 ? 1u : 0u;                       // asm 0x0217C2FC..0x0217C310: tst (c == 0), 1 << target
            if ((z & Bit(t)) != 0) continue;
            int a = cur is null ? -1 : cur.Probe.AttackNo[i];
            if (a <= 0) continue;
            int rec = RecordOf(file, a);
            int sum = 0, first = 0x7FFF;
            if (rec >= 0)
                for (int e = 0; e < file!.EntryCount(rec); e++)
                {
                    int en = BattleAiAttackFile.Entry(rec, e);
                    sum = (short)(sum + file.S32(en + 0xC));
                    if (file.S16(en + 0x14) < first) first = file.S16(en + 0x14);
                }
            if (bestSum < sum) { sumAtk = a; bestSum = sum; sumFirst = first; }
            if (first < earliest) { earlyAtk = a; earliest = first; }
        }
        Probes.RemoveAll(cur);
        if (sumAtk < 0 && earlyAtk < 0) { o.Action = 1; Reset(o); return; }
        var tcur = Obj(t)?.Deck?.Current;
        sbyte c4 = tcur?.SupportAttack ?? -1;
        if (c4 < 0) { o.F3A = (byte)sumAtk; o.F39 = 2; o.F3E = 0; return; }
        if (sumAtk > 0 && tcur!.File is { } tf)
        {
            int rec = RecordOf(tf, c4);
            if (rec >= 0)
            {
                if (tf.U8(rec + 0xC) == 0) { o.F3A = (byte)sumAtk; o.F39 = 2; o.F3E = 0; return; }
                int v = (short)(tf.S16(rec + 0xB0) - tcur.Probe.Frame);
                if (sumFirst < v) { o.F3A = (byte)sumAtk; o.F39 = 2; o.F3E = 0; return; }
                if (earliest < v && earlyAtk >= 0) { o.F3A = (byte)earlyAtk; o.F39 = 2; o.F3E = 0; return; }
            }
        }
        o.F3E = 0;
        o.F39 = 1;
    }

    // ---- step 8: koma-switch combo (0x0217C508) ----
    private void KomaCombo(BattleAiPlayer o)
    {
        var f = Fields(o);
        var deck = o.Deck!;
        int p = o.Index;
        BattleAiKoma? At(int i) => i >= 0 && i < deck.Battle.Count ? deck.Battle[i] : null;
        switch (o.F3E)
        {
            case 0:
                if (f.F42 < o.State!.P(0xE))
                {
                    if (deck.Current is { } c) c.FlagsA8 |= 0x400;
                    f.F47 = 0;
                    var list = new List<BattleAiKoma>();
                    foreach (var r in deck.Battle)
                        if ((r.FlagsA8 & 0x400) == 0 && (r.FlagsA8 & 0x800) != 0) list.Add(r);
                    if (list.Count != 0)
                    {
                        uint k = Rand((uint)list.Count) & 0xFF;
                        var r = list[(int)k];
                        if (Place(o, r, 0xC, 0))
                        {
                            r.Probe.Awake = true;
                            f.F47 |= (byte)Bit(k);
                        }
                    }
                    o.F3E = f.F47 == 0 ? (byte)10 : (byte)(o.F3E + 1);
                }
                else Quit(o);
                break;
            case 1: case 2:
                for (int i = 0; i < deck.Battle.Count; i++)
                    if ((f.F47 & Bit(i)) != 0 && (deck.Battle[i].Contact6C0 & Bit(o.Target)) != 0) f.F47 |= (byte)(Bit(i) << 4);
                o.F3E++;
                break;
            case 3:
                for (int i = 0; i < deck.Battle.Count; i++)
                    if ((f.F47 & Bit(i)) != 0)
                    {
                        Probes.RemoveAll(deck.Battle[i]);
                        deck.Battle[i].Probe.Awake = false;
                    }
                if ((f.F47 & 0xF0) == 0) Quit(o);
                else o.F3E++;
                break;
            case 4:
                if (_w.CharaF3(p) != 0)
                {
                    uint k = o.State!.Random & 3;
                    while ((f.F47 & (Bit(k) << 4)) == 0)
                    {
                        k = (k + 1) & 0xFF;
                        if (k > 3) k = (k - 4) & 0xFF;
                    }
                    if (At((int)k) is { } r) o.Pointer.Touch(r.CellX, r.CellY, 4);
                    f.F42++;
                    o.F3E++;
                }
                break;
            case 5: case 6: case 7:
                o.F3E++;
                break;
            case 8:
                o.F3E = 0;
                break;
            case 9:
                break;
            case 10:
            {
                var r = At(f.F51);
                if (r is not null)
                {
                    r.Probe.Awake = true;
                    int size = Size(r);
                    for (int i = 0; i < 2; i++)
                    {
                        int v = r.GroupSum0[i];                                   // record +0x44 + 0x10·i
                        if (v < 1) v = r.GroupSum1[i];                            // +0x48
                        if (v > 0) Place(o, r, (size - 3) * 2 + 0xD + i, i);
                    }
                }
                o.F3E++;
                break;
            }
            case 11: case 12:
            {
                if (At(f.F51) is { } r)
                    for (int i = 0; i < 2; i++)
                        if ((BattleAiProbes.Contact6C(r, i) & Bit(o.Target)) != 0) f.F47 |= (byte)(Bit(i) << 4);
                o.F3E++;
                break;
            }
            case 13:
                if ((f.F47 & 0xF0) == 0) Quit(o);
                else
                {
                    if (At(f.F51) is { } r) { Probes.RemoveAll(r); r.Probe.Awake = false; }
                    o.F3E++;
                }
                break;
            case 14:
                if (_w.CharaF3(p) != 0)
                {
                    uint k = o.State!.Random & 1;
                    while ((f.F47 & (Bit(k) << 4)) == 0)
                    {
                        k = (k + 1) & 0xFF;
                        if (k > 1) k = (k - 2) & 0xFF;
                    }
                    if (k != 0) o.Pad.Held |= 1;
                    if (At(f.F51) is { } r) o.Pointer.Touch(r.CellX, r.CellY, 4);
                    o.F3E++;
                }
                break;
            case 15: case 16:
                o.Pad.Held &= 0xFFFFFFFE;
                o.F3E++;
                break;
            case 17:
                Quit(o);
                break;
        }
    }

    private int AdjustedAttack(int a, BattleAiPlayer o)
    {
        if (a > 0xC && (byte)(a - 0xD) < 2) a = (sbyte)(a + (Size(o.Deck?.Current) - 3) * 2);
        return a;
    }

    // ---- step 9: steer the character's objects (0x0217CAB4) ----
    private void Steer(BattleAiPlayer o)
    {
        int p = o.Index;
        if (!Attacking(p)) { Quit(o); return; }
        int a = AdjustedAttack(_w.AttackNumber(p), o);
        int b = AdjustedAttack((sbyte)o.F3A, o);
        if (a != b) { o.F3E = 0; o.F39 = 4; return; }
        if (o.Target < 0) o.Target = (sbyte)o.Nearest;
        var pad = o.Pad;
        for (int i = 0; i < 2; i++)
        {
            if (_w.Shot(p, i) is not { } s) continue;
            if (s.Kind == 5)
            {
                byte k = o.F3E;
                bool left = (o.FlagsD4 & 0x80) != 0;
                if (k > 3)
                {
                    if (k < 0x12) pad.Pulse |= 1;
                    else if (k < 0x24) pad.Pulse |= left ? 4u : 8u;
                    else if (k < 0x34) pad.Pulse |= 2;
                    else if (k < 0x3E) pad.Pulse |= left ? 8u : 4u;
                }
                o.F3E++;
            }
            if (s.Kind == 0x11)
            {
                int tx = _w.PosX(o.Target), ty = _w.PosY(o.Target) - 0x1800;
                if (tx != s.X)
                {
                    if (tx - s.X > 0) pad.Pulse |= 4;
                    if (tx - s.X < 1) pad.Pulse |= 8;
                }
                if (ty != s.Y) pad.Pulse |= ty - s.Y < 1 ? 1u : 2u;
            }
        }
    }

    // ---- step 10: aim at the target (0x0217CCF8) ----
    private void Aim(BattleAiPlayer o)
    {
        int p = o.Index;
        if (!Attacking(p)) { Quit(o); return; }
        if (o.Target < 0) o.Target = (sbyte)o.Nearest;
        int dx = _w.PosX(o.Target) - _w.PosX(p), dy = _w.PosY(o.Target) - _w.PosY(p);
        if (dx != 0) o.Pad.Pulse |= dx > 0 ? 4u : 8u;
        if (dy != 0) o.Pad.Pulse |= dy > 0 ? 2u : 1u;
    }

    // ---- step 11: move to the target, then touch (0x0217CDBC) ----
    private void Touch(BattleAiPlayer o)
    {
        if (o.Target < 0) o.Target = (sbyte)o.Nearest;
        int t = o.Target;
        switch (o.F3E)
        {
            case 0:
                Move.Approach(o, _w.PosX(t), _w.PosY(t));
                o.F3E++;
                break;
            case 1:
                // FUN_0217B4F0 + move +0x18B; without a move object the original reads address 0x18B (undefined),
                // the port treats it as 0
                if (Move.State18B(o) == 0) o.F3E++;
                break;
            case 2:
                // touch at deck +0x3A / +0x3B: no ov11 code writes those bytes, so they keep the 0 of the deck's
                // memset in BattleAIDeck_Create 0x02174330 (FUN_020517FC(deck, 0, 0x40))
                o.Pointer.Touch(0, 0, 4);
                o.F3E++;
                o.F52 = (byte)(Rand(0x78) + 0x78);
                break;
            case 3:
                if (Attacking(o.Index)) { o.F3E = 0; o.F39 = 4; }
                break;
        }
    }

    // ---------------------------------------------------------------- command node (0x95000)

    /// <summary>FUN_0217D8D0(obj, n): the handler for attack number n from 0x02181478 (null keeps the current one),
    /// branch node attack reset (FUN_0217D094), pad +0xE4 = 0; counter = 0.</summary>
    public void Command(BattleAiPlayer o, int n)
    {
        var f = Fields(o);
        var c = f.Command;
        uint fn = (uint)n < 24 ? U32(0x02181478 + (uint)n * 4) : 0;
        if (fn != 0)
        {
            f.Branch.E = -1;
            o.Pad.Held = 0;
            c.Handler = fn;
            c.Cmd = n;
        }
        c.Counter = 0;
    }

    /// <summary>The command node task (priority 0x95000): runs the current handler.</summary>
    public void CommandTask(BattleAiPlayer o)
    {
        var c = Fields(o).Command;
        var pad = o.Pad;
        uint dir = (o.FlagsD4 & 0x80) != 0 ? 8u : 4u;
        void Idle() { c.Handler = 0x0217D92C; c.Cmd = 0; }
        void Steps(uint first, uint second, int secondAt, int endAt, uint endMask)
        {
            if (c.Counter == 0) pad.Held |= first;
            else if (c.Counter == secondAt) pad.Held |= second;
            else if (c.Counter == endAt) { pad.Held &= ~endMask; Idle(); }
            c.Counter++;
        }
        switch (c.Handler)
        {
            case 0x0217D92C: break;                                               // idle
            case 0x0217D930: Steps(0x20, 0, -1, 4, 0x20); break;
            case 0x0217D9A0: Steps(0x80, 0, -1, 4, 0x80); break;
            case 0x0217DA10: Steps(dir, 0x20, 1, 5, dir | 0x20); break;
            case 0x0217DAC4: Steps(dir, 0x80, 1, 5, dir | 0x80); break;
            case 0x0217DB78: Steps(1, 0x20, 1, 5, 0x21); break;
            case 0x0217DC04: Steps(1, 0x80, 1, 5, 0x81); break;
            case 0x0217DC90: Steps(2, 0x20, 10, 14, 0x22); break;
            case 0x0217DD1C: Steps(2, 0x80, 10, 14, 0x82); break;
            case 0x0217DE1C: Steps(0x40, 0, -1, 4, 0x40); break;
            case 0x0217DE8C: Steps(1, 0x40, 1, 5, 0x41); break;
            case 0x0217DF18: Steps(0x4000, 0, -1, 4, 0x4000); break;
            case 0x0217DDA8:
                if (!o.Pointer.Touching && o.Deck?.Current is { } r)
                {
                    o.Pointer.Touch(r.CellX, r.CellY, 4);
                    Idle();
                }
                break;
            default: Untranslated($"command node handler 0x{c.Handler:X8}"); break;
        }
    }

    // ---------------------------------------------------------------- branch node (0x94000)

    /// <summary>0x02173024's FUN_0217D008 (CPU: reset and wake) / FUN_0217D04C (not CPU: sleep).</summary>
    public void OnBind(BattleAiPlayer o, bool isCpu)
    {
        var b = Fields(o).Branch;
        if (isCpu)
        {
            b.E = -1; b.F = 0; b.C = 0; b.B11 = 0; b.B10 = 0;
            b.Awake = true;
        }
        else b.Awake = false;
    }

    /// <summary>FUN_0217D068: the branch node is busy (+0x12).</summary>
    public bool BranchBusy(BattleAiPlayer o) => Fields(o).Branch.B12 != 0;

    private uint Mask(int i) => U32(0x02181468 + (uint)(i * 4));

    /// <summary>FUN_0217D750(node, i): pad +0xE4 &amp;= ~mask[i] (0x02181468), +0x12 = 0, back to the watcher.</summary>
    private void End(BattleAiPlayer o, int i)
    {
        var b = Fields(o).Branch;
        o.Pad.Held &= ~Mask(i);
        b.B12 = 0;
        b.Handler = 0;
    }

    /// <summary>The branch node task (priority 0x94000).</summary>
    public void BranchTask(BattleAiPlayer o)
    {
        var b = Fields(o).Branch;
        if (!b.Awake) return;
        switch (b.Handler)
        {
            case 0: Watch(o, b); break;            // FUN_0217D0B4
            case 1: Hold(o, b); break;             // 0x0217D1E4
            case 2: Mash(o, b); break;             // 0x0217D350
            case 3: Point(o, b); break;            // 0x0217D558
            default: Untranslated($"branch node record type {b.Handler}"); break;
        }
    }

    /// <summary>The attack number of the character's motion, + (cell size − 3)·2 above 0xC.</summary>
    private int MotionAttack(BattleAiPlayer o)
    {
        int a = _w.AttackNumber(o.Index);
        if (a > 0xC) a = (sbyte)(a + (Size(o.Deck?.Current) - 3) * 2);
        return a;
    }

    private void Watch(BattleAiPlayer o, AiBranchNode b)
    {
        if (!Attacking(o.Index)) return;
        if (o.Deck?.Current is not { } cur) return;
        int a = MotionAttack(o);
        if (b.E == a) return;
        b.E = (sbyte)a;
        int idx = RecordIndex(a);
        var file = cur.File;
        b.File = file;
        b.Rec = idx < 0 || file is null ? -1 : file.RecordOffset(idx);
        if (b.Rec < 0) return;
        b.C = 0; b.F = 0; b.B11 = 0; b.B10 = 0;
        int type = file!.S32(b.Rec);
        if (type == 0) return;
        b.Handler = type;
        b.B12 = 1;
        if (type != 1 || file.S16(b.Rec + 0x16) < 1) return;
        if (file.S16(b.Rec + 0x1A) > 0) b.F = 2;
        else b.F = file.S16(b.Rec + 0x18) < 1 ? (sbyte)0 : (sbyte)1;
    }

    private void Hold(BattleAiPlayer o, AiBranchNode b)
    {
        var f = b.File!;
        int rec = b.Rec;
        int a = MotionAttack(o);
        int mi = f.S32(rec + 0x10);
        int nearDist = o.Dist[o.Nearest];                                       // +0xDC + 4·(u8 +0x107), 0x0217D258
        if (!Attacking(o.Index) || b.E != a || b.E == 0xB || nearDist < 0x6000) { End(o, mi); return; }
        if (f.S16(rec + 0x16) < 1) o.Pad.Held |= Mask(mi);
        else
        {
            if (b.C == 0)
            {
                if (!o.State!.Try(0x1F)) { b.B13 = 0; End(o, mi); return; }
                b.B13 = 1;
            }
            if (b.B13 != 0) o.Pad.Held |= Mask(mi);
            if (f.S16(rec + 0x14) + f.S16(rec + 0x16 + b.F * 2) <= b.C) { End(o, mi); return; }
        }
        b.C++;
    }

    private void Mash(BattleAiPlayer o, AiBranchNode b)
    {
        var f = b.File!;
        int rec = b.Rec;
        int a = MotionAttack(o);
        if (!Attacking(o.Index) || b.E != a)
        {
            End(o, b.F < 0 ? 0 : f.S32(rec + 0x1C + b.F * 0xC));
            return;
        }
        int e = rec + 0x1C + b.F * 0xC;
        int mi = f.S32(e);
        uint c = b.C;
        uint start = (uint)(f.S16(e + 4) - f.S16(e + 6) - 2);
        if (c == start)
        {
            uint lv = (uint)(o.Level + 1) & 0xFF;
            bool ok = lv >= 8 || (o.State!.Random & 0xFF) <= _t.RandomThreshold((int)lv);
            if (!ok) { End(o, mi); return; }
        }
        bool fin = false;
        if ((int)start <= (int)c)
        {
            if (b.B10 == 0) o.Pad.Held |= Mask(mi);
            else if (b.B10 > 1)
            {
                o.Pad.Held &= ~Mask(mi);
                if (b.B10 == 3) { b.B10 = 0; b.B11++; }
            }
            b.B10++;
            if (f.S16(e + 0xA) <= b.B11)
            {
                b.B11 = 0; b.B10 = 0;
                b.F++;
                if (f.U8(rec + 0xD) <= b.F) fin = true;
            }
            if (f.S16(e + 4) < b.C) fin = true;
        }
        if (fin) { End(o, mi); return; }
        b.C++;
    }

    private void Point(BattleAiPlayer o, AiBranchNode b)
    {
        var f = b.File!;
        int rec = b.Rec;
        int a = MotionAttack(o);
        if (!Attacking(o.Index) || b.E != a) { End(o, f.S32(rec + 0x10)); return; }
        short dur = f.S16(rec + 0x14);
        if (dur < 4 ? b.C == 2 : b.C == (uint)(dur - 4)) b.F = 1;
        if (b.F == 1)
        {
            if (o.Target < 0) o.Target = (sbyte)o.Nearest;
            int dx = _w.PosX(o.Target) - _w.PosX(o.Index);
            int dy = _w.PosY(o.Target) - _w.PosY(o.Index);
            b.Dir8 = 0;
            if (Math.Abs(dy) < Math.Abs(dx))
            {
                b.Dir8 |= dx < 1 ? 8u : 4u;
                if (Math.Abs(dx) < Math.Abs(dy * 2)) b.Dir8 |= dy < 1 ? 1u : 2u;
            }
            else
            {
                b.Dir8 |= dy < 1 ? 1u : 2u;
                if (Math.Abs(dy) < Math.Abs(dx * 2)) b.Dir8 |= dx < 1 ? 8u : 4u;
            }
            b.F = 2;
        }
        if (b.Dir8 != 0) o.Pad.Held |= b.Dir8;
        if (dur < b.C) { End(o, 0xF); return; }
        b.C++;
    }

    // ---------------------------------------------------------------- jump sub-states +0xA0 (0x021815E0)

    /// <summary>The handler of the jump sub-state +0xA0 (FUN_0217FBCC's dispatch through 0x021815E0).</summary>
    public void JumpState(BattleAiPlayer o)
    {
        switch (o.A0)
        {
            case 1: Knocked(o); break;          // 0x0217FE64
            case 2: Recover(o); break;          // 0x0218011C
            case 3: State10(o); break;          // 0x0217FFAC
            case 4: PitJump(o); break;          // 0x021803A4
            default: Untranslated($"jump sub-state {o.A0}"); break;
        }
    }

    private void Knocked(BattleAiPlayer o)
    {
        int p = o.Index;
        var f = Fields(o);
        var pad = o.Pad;
        if (_w.Chara115(p) < 0) { o.A0 = 0; o.A1 = 0; return; }
        if ((o.FlagsD4 & 2) != 0 && o.A1 != 2) { o.A0 = 2; o.A1 = 0; return; }
        switch (o.A1)
        {
            case 0:
                if ((o.FlagsD4 & 8) == 0) return;
                f.F9C = 0;
                o.A1++;
                if (!o.State!.Try(0x24)) return;
                f.F9C = 0x20;
                pad.Held |= 0x20;
                return;
            case 1:
                if ((_w.Chara11D(p) & 4) != 0) { o.A1 = 2; return; }
                pad.Held |= f.F9C;
                if (!Busy(p)) { pad.Held &= ~f.F9C; o.A0 = 0; o.A1 = 0; }
                return;
            case 2:
                if (!Busy(p)) { pad.Held &= ~f.F9C; o.A0 = 0; o.A1 = 0; }
                return;
        }
    }

    private void Recover(BattleAiPlayer o)
    {
        int p = o.Index;
        var f = Fields(o);
        var pad = o.Pad;
        if ((_w.Chara11D(p) & 4) != 0 && o.A1 != 3) o.A1 = 3;
        if (!Busy(p)) { pad.Held &= 0xFFFFFFF3; o.A0 = 0; o.A1 = 0; return; }
        switch (o.A1)
        {
            case 0:
                if (_w.Chara110(p) > 7) return;
                f.F9C = 0;
                if (o.State!.Disabled(14)) { o.A1 = 2; return; }                   // state +0x34 bit 0x4000
                o.A1 = o.State.Try(0x25) ? (byte)(o.A1 + 1) : (byte)2;
                return;
            case 1:
            {
                int a = _w.Col88(p) >> 8, b = _w.Col8C(p) >> 8;
                int m = a < 0x80 ? b : a;
                if (m < 0x80) f.F9C = 0;
                else if (a < 0x80) f.F9C = 4;
                else if (b < 0x80) f.F9C = 8;
                else
                {
                    int best = 0x9000, near = -1;
                    uint self = o.FlagsD4 >> 28;
                    for (int j = 0; j < 4; j++)
                        if (j != self && o.Dist[j] >= 0 && o.Dist[j] < best) { near = j; best = o.Dist[j]; }
                    if (near >= 0) f.F9C = _w.PosX(near) - _w.PosX((int)self) < 1 ? 4u : 8u;
                }
                o.A1++;
                return;
            }
            case 2:
                pad.Held |= f.F9C;
                if (!Busy(p)) { pad.Held &= 0xFFFFFFF3; o.A0 = 0; o.A1 = 0; }
                return;
            case 3:
                if (!Busy(p)) { pad.Held &= 0xFFFFFFF3; o.A0 = 0; o.A1 = 0; }
                return;
        }
    }

    private void State10(BattleAiPlayer o)
    {
        int p = o.Index;
        var pad = o.Pad;
        byte s = o.A1;
        switch (s)
        {
            case 0: case 1: case 2: case 3:
                o.A1 = (byte)(s + 1);
                return;
            case 4:
            {
                bool near = false;
                uint self = o.FlagsD4 >> 28;
                for (int j = 0; j < 4; j++)
                    if (j != self && o.Dist[j] >= 0 && o.Dist[j] < 0x9000) { near = true; break; }
                o.A1 = near && o.State!.Chance(o.Level) ? (byte)5 : (byte)6;
                return;
            }
            case 5:
                pad.Held |= (_w.Col40(p) & 4) == 0 ? 4u : 8u;
                o.A1 = 7;
                return;
            case 6:
                pad.Held |= 1;
                o.A1 = 7;
                return;
            case 13:
                pad.Held &= 0xFFFFFFF2;
                o.A1++;
                return;
            case 14:
                if (_w.State(p) != 0x10) { o.A0 = 0; o.A1 = 0; }
                return;
            case >= 7 and <= 12:
                o.A1 = (byte)(s + 1);
                return;
        }
    }

    private void PitJump(BattleAiPlayer o)
    {
        int p = o.Index;
        var pad = o.Pad;
        if ((_w.Col78(p) & 0x400000) != 0) { pad.Held &= 0xFFFFFFE3; o.A0 = 0; o.A1 = 0; return; }
        if (_w.State(p) == 0x10) { pad.Held &= 0xFFFFFFE3; o.A0 = 3; o.A1 = 0; return; }
        if ((o.FlagsD4 & 0xF000000) == 0) { pad.Held &= 0xFFFFFFE3; o.A0 = 0; o.A1 = 0; return; }
        if ((o.A3 & 1) != 0) pad.Held |= 4;
        if ((o.A3 & 1) != 0) pad.Held |= 8;
        switch (o.A1)
        {
            case 0:
                // the nearest category-8 field object distance it computes (FUN_0208369C(8)) is never used
                o.A3 |= 1;
                o.A1 = _w.CharaD9(p) < _w.CharaD8(p) ? (byte)2 : (byte)1;
                return;
            case 1:
                return;
            case 2:
            {
                if (Attacking(p)) return;
                uint d4 = o.FlagsD4;
                bool g = (d4 & 2) != 0;
                if ((!g || (d4 & 0x4000000) == 0) && (g || (d4 & 0x1000000) == 0)) { o.A1 = 1; return; }
                if (!Busy(p)) { pad.Held |= 0x10; o.A1++; }
                return;
            }
            case 3: case 4: case 5:
                o.A1++;
                return;
            case 6:
                pad.Held &= 0xFFFFFFEF;
                if (_w.MoveVy(p) >= 0) o.A1 = 2;
                return;
        }
    }

    // ---------------------------------------------------------------- think: the partner-support pull

    /// <summary>FUN_021796E0 (inside the HP-ratio block, after the 0x12 part): for each other AI object whose deck has
    /// a ready support (+0x24 bit 4) with a +0x24 probe, the distance from this player to that probe object's pixel
    /// position (+0x34 / +0x36); the nearest one adds (0x100 − min(d &gt;&gt; 8, 0x100))·100 &gt;&gt; 8 to score 7 (+0xFA)
    /// and is kept at +0xA4 (returned; −1 = none).</summary>
    public int PartnerSupportPull(BattleAiPlayer o)
    {
        int best = 0x7FFFFFFF, who = -1;
        int sx = _w.PosX(o.Index), sy = _w.PosY(o.Index);
        for (int j = 0; j < 4; j++)
        {
            var other = Obj(j);
            if (other is null || other == o || other.Deck is not { } d) continue;
            if ((d.Flags24 & 4) == 0 || d.CurrentSupport?.Probe.Current is not { } probe) continue;
            var (wx, wy) = probe.Obj.Position();
            int px = (short)(wx / 0x1000), py = (short)(wy / 0x1000);                // obj +0x34 / +0x36 (FUN_0207AEDC)
            int dist = Math.Abs(px * 0x100 - sx) + Math.Abs(py * 0x100 - sy);
            if (dist < best) { best = dist; who = j; }
        }
        if (best == 0x7FFFFFFF) return -1;
        int v = Math.Min(best >> 8, 0x100);
        o.Scores[7] += (short)(((uint)((0x100 - v) * 100)) >> 8);
        return who;
    }
}
