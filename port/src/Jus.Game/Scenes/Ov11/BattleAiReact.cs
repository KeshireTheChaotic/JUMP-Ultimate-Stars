namespace Jus.Game.Scenes.Ov11;

/// <summary>
/// The CPU's reaction task, priority 0x96000: FUN_0217EE38, created per AI object by FUN_0217E2D8 (BattleAI_Create; +0x54
/// = the task, +0x7C = +0x7D = 0), with the handler table 0x02181A30 indexed by AI object +0x7C:
/// 0 FUN_0217E454 (Down hold timer), 1 FUN_0217E4A0 (read the opponents' attacks and pick a reaction), 2 FUN_0217EA00
/// (guard while an attack is coming), 3 FUN_0217EB88 (counter-attack the attacker), 4 FUN_0217EC8C (wait out the
/// target's support attack), 5 FUN_0217ED9C (Down + A sequence).
///
/// AI object fields used here: +0x58..+0x7B three threat records of 0xC bytes {u32 flags, s16 Σ entry +0xC, s16 Σ entry
/// +0x10, s16 frames to the first hit, u8 player} (+0x58 nearest hit, +0x64 any attack, +0x70 an attack with an entry
/// +0x1C), +0x7C handler, +0x7D its counter, +0x7E cooldown, +0x7F "touched a field object this frame".
/// The AI deck records read: current / support koma (deck +0 / +4), their contact word +0x78, attack record +0x10,
/// attack number +0xC4, frame +0xBE and first attack +0xC5 (BattleAiDeck.cs / BattleAiProbe.cs names).
///
/// Quirk kept from the original: +0x7E is set to 0x1E by FUN_0217E3B0 and nothing in ov11 counts it down (only
/// BattleAI_Create's memset clears it), so once that chance fails the reaction to an incoming attack stays off.
/// </summary>
public sealed class BattleAiReact(IBattleAiWorld w, BattleAiTables t, BattleAi ai)
{
    private sealed class Threat
    {
        public uint Flags; public short SumC, Sum10, First; public sbyte Player = -1;
    }

    private sealed class Fields
    {
        public readonly Threat Near = new(), Any = new(), Marked = new();    // +0x58 / +0x64 / +0x70
    }

    private readonly Dictionary<BattleAiPlayer, Fields> _f = [];
    private Fields F(BattleAiPlayer o) => _f.TryGetValue(o, out var f) ? f : _f[o] = new Fields();
    private AiActionFields X(BattleAiPlayer o) => ai.Actions.Fields(o);

    private static uint Bit(int n) => n is >= 0 and < 32 ? 1u << n : 0;

    /// <summary>FUN_021733B4 + FUN_0217E9A0: the attack record (file offset) of attack number <paramref name="n"/>, or −1
    /// (record index &lt; 0 or offset &lt; 0). The index table is read with a signed index, as the original does.</summary>
    private int Record(BattleAiAttackFile? f, int n)
    {
        if (f is null) return -1;
        int idx = t.S8(BattleAiTables.AttackRecordIndex + (uint)n);
        return idx < 0 ? -1 : f.RecordOffset(idx);
    }

    private BattleAiPlayer? Obj(int p) => p >= 0 && p < ai.Players.Length ? ai.Players[p] : null;
    private static uint Contact(BattleAiKoma? r) => r?.Contact78 ?? 0;                  // FUN_0217E9C4 / FUN_0217E9D8
    private bool Untouchable(int p) => (w.Col3C(p) & 0x10000000) != 0 || (w.Col40(p) & 0x18000000) != 0;   // FUN_021733DC
    private static void ClearReact(BattleAiPlayer o) { o.F7C = 0; o.F7D = 0; }           // FUN_0217E3A0
    private static void MoveReset(BattleAiPlayer o) => BattleAiActions.MoveOf(o)?.Reset(); // FUN_0217EC78 + FUN_02176D14

    /// <summary>FUN_0217E3B0: +0x7E ≠ 0 → false; else the chance at difficulty + 1, a refusal sets +0x7E = 0x1E.</summary>
    private bool ReactChance(BattleAiPlayer o)
    {
        var x = X(o);
        if (x.F7E != 0) return false;
        bool ok = o.State!.Chance((byte)(o.Level + 1));                                // FUN_0217E3F4
        if (!ok) x.F7E = 0x1E;
        return ok;
    }

    /// <summary>FUN_0217EE38 for one AI object.</summary>
    public void Task(BattleAiPlayer o)
    {
        if ((o.FlagsD4 & 1) == 0 || o.A0 != 0) return;                                 // CPU only; FUN_0217FE50
        int me = o.Index;
        var x = X(o);
        x.F7F = 0;
        bool active = o.Mode == 1 && (o.FlagsD4 & 0x100) == 0 && (o.Action == 9 || !ai.Attack.Attacking(me));
        if (active && !ai.Attack.Busy(me) && w.AiBodyBox(me) is { } box)
        {
            // touching a field object of category 0 (FUN_0208369C(0)): stop, drop the attack, press Down once
            int px = w.PosX(me), py = w.PosY(me);
            uint my34 = w.Col34(me);
            foreach (var obj in w.FieldObjects(0))
            {
                if ((obj.Flags2C & 1) != 0 || (my34 & obj.Col3C) != 0 || obj.Box is not { } ob) continue;
                int dx = Math.Abs(px + box.X * 0x100 - (obj.X + ob[0] * 0x100));
                if (dx > (ob[2] + 0x18) * 0x100 + box.HalfWidth * 0x100) continue;
                int dy = Math.Abs(py + box.Y * 0x100 - (obj.Y + ob[1] * 0x100));
                if (dy > (ob[3] + 0x18) * 0x100 + box.HalfHeight * 0x100) continue;
                MoveReset(o);
                ai.Attack.Reset(o);                                                     // FUN_0217AA58
                o.Pad.Pulse = 2;                                                        // pad +0xE8 = 2
                x.F7F = 1;
                return;
            }
        }
        if (active && !ai.Attack.Busy(me) && o.F7C == 0)
        {
            o.F7C = 0;
            uint incoming = 0;
            if ((o.State!.DisableBits & 0x2000) == 0)                                 // state +0x34 bit 13
                for (int j = 0; j < ai.Players.Length; j++)
                    if (j != me && ai.Players[j].Deck is { } d)
                        incoming |= Contact(d.Current) | Contact(d.CurrentSupport);
            if ((incoming & Bit(me)) == 0 || !ReactChance(o))
            {
                if (o.Target >= 0 && Obj(o.Target) is { } tg && ai.Attack.Attacking(tg.Index))
                {
                    bool guarded = tg.Deck?.Current is { } tc && (tc.FlagsA8 & 0x10) != 0;
                    if (!guarded && !BattleAiAttack.InStep6Or7(o) && !ai.Attack.Attacking(me) && o.F7C != 4)
                    {
                        bool b8 = tg.Deck?.Current is { } tc2 && (tc2.FlagsA8 & 8) != 0;
                        if (!b8 && (o.FlagsD4 & 0x1000) == 0 && o.State.Chance((byte)(o.Level + 1)))
                        {
                            // 0x0217F1AC…0x0217F218 (the decompiler drops this): the third argument of FUN_0217AB4C is the
                            // horizontal gap to the target, d = (target x − own x) >> 8: |d| > 0xA0 → 2,
                            // 0x50 < |d| < 0xA0 → 1, else 0
                            int dd = (w.PosX(tg.Index) - w.PosX(me)) >> 8;
                            int ad = Math.Abs(dd);
                            byte arg = ad > 0xA0 ? (byte)2 : ad > 0x50 && ad < 0xA0 ? (byte)1 : (byte)0;
                            ai.Attack.StartStep6(o, o.Target, arg);
                            o.FlagsD4 |= 0x1000;
                        }
                    }
                }
            }
            else
            {
                MoveReset(o);
                ai.Attack.Reset(o);
                o.F7C = 1;
                o.F7D = 0;
            }
        }
        switch (o.F7C)                                                                  // table 0x02181A30
        {
            case 0: HoldTimer(o); break;
            case 1: Read(o); break;
            case 2: Guard(o); break;
            case 3: Counter(o); break;
            case 4: WaitSupport(o); break;
            case 5: DownA(o); break;
        }
    }

    /// <summary>0x0217E454: in mode 1, while Down is held (pad +0xE4 bit 2) count +0x7D; after 0x11 frames release Down.</summary>
    private static void HoldTimer(BattleAiPlayer o)
    {
        if (o.Mode != 1) return;
        if ((o.Pad.Held & 2) == 0) { o.F7D = 0; return; }
        byte b = o.F7D;
        o.F7D = (byte)(b + 1);
        if (b > 0x10) o.Pad.Held &= ~2u;
    }

    /// <summary>0x0217E4A0: unless +0xD4 bit 8, rebuild the three threat records from every other player's current and
    /// support koma that is touching someone (contact word +0x78), then choose the reaction.</summary>
    private void Read(BattleAiPlayer o)
    {
        if ((o.FlagsD4 & 0x100) != 0) return;
        var f = F(o);
        foreach (var th in new[] { f.Near, f.Any, f.Marked }) { th.Flags = 0; th.SumC = th.Sum10 = th.First = 0; th.Player = -1; }
        int me = o.Index;
        for (int j = 0; j < ai.Players.Length; j++)
        {
            if (j == me || ai.Players[j].Deck is not { } d) continue;
            if (Contact(d.Current) == 0 && Contact(d.CurrentSupport) == 0) continue;
            for (int src = 0; src < 2; src++)
            {
                BattleAiKoma? k = src == 0 ? d.Current : d.CurrentSupport;
                if (Contact(k) == 0 || k is null) continue;
                int rec = Record(k.File, k.SupportAttack);                            // own file +0xC, +0xC4 → FUN_021733B4 → FUN_0217E9A0
                if (rec < 0 || k.File is not { } file) continue;                      // (a null record would be read at 0)
                int first = 0x7FFF, sumC = 0, sum10 = 0;
                bool marked = false;
                uint flags = 0;
                for (int e = 0; e < file.EntryCount(rec); e++)
                {
                    int en = BattleAiAttackFile.Entry(rec, e);
                    int fr = (short)(file.S16(en + 0x14) - k.Probe.Frame);
                    if (fr < first) first = fr;
                    sumC = (short)(sumC + (short)file.S32(en + 0xC));
                    sum10 = (short)(sum10 + (short)file.S32(en + 0x10));
                    if (file.U8(en + 0x1C) != 0) { marked = true; flags |= 1; }
                    byte kind = file.U8(en + 0x18);
                    if (file.U8(en + 0x1B) != 0) flags |= 0x10;
                    if (kind == 2 || kind == 4) flags |= 2;
                    if ((byte)(kind - 4) < 2) flags |= 8;
                }
                void Set(Threat th) { th.Player = (sbyte)j; th.First = (short)first; th.SumC = (short)sumC; th.Sum10 = (short)sum10; th.Flags = flags; }
                if (-0x8000 < sumC) Set(f.Any);
                if (first < 0x7FFF) Set(f.Near);
                if (marked) Set(f.Marked);
            }
        }
        if ((o.FlagsD4 & 2) == 0 && o.State!.Try(0x21)) { o.F7C = 5; return; }      // FUN_02179130(state, 0x21)
        o.F7C = 2;
        if (f.Near.Player >= 0 && (f.Near.Flags & 1) != 0) o.F7C = 3;
        var deck = o.Deck!;
        if ((deck.Flags28 & 0x30840) == 0 || (f.Near.Flags & 2) != 0 || !o.State!.Chance(o.Level)) return;
        if (deck.Current is not { } c) return;
        // an attack that comes out before the threat: attack 0xB (record +0x68 bit 0x800, threat without flag 8)
        if ((c.Flags68 & 0x800) != 0 && (f.Near.Flags & 8) == 0)
        {
            int r = Record(c.File, 0xB);
            if (r >= 0 && c.File!.EntryCount(r) != 0 && c.File.S16(r + 0xB0) < f.Near.First)
            {
                ClearReact(o);
                BattleAi.StartAttack(o, 0xB);                                          // FUN_0217AB84
                o.FlagsD4 |= 0x100;
                return;
            }
        }
        if (deck.Deck5CD == 0) return;                                                  // deck +0x36
        if ((deck.Flags28 & 0x10000) != 0 || (deck.Flags28 & 0x20000) != 0)
            foreach (var s in deck.Support)
            {
                int kind = 0;
                if ((s.Flags68 & 0x10000) != 0 && s.Node.CellSize == 1) kind = 1;     // FUN_02174F4C
                if ((s.Flags68 & 0x20000) != 0 && s.Node.CellSize == 2) kind = 2;
                if (kind == 0) continue;
                int r = Record(c.File, kind);                                            // (the current koma's file, as read)
                if (r >= 0 && c.File!.EntryCount(r) != 0 && c.File.S16(r + 0xB0) < f.Near.First)
                {
                    o.Pointer.Touch(s.CellX, s.CellY, 4);                              // +0x18: +0xC/+0xE cell, +0x10 = 1, +0x11 = 4
                    return;
                }
            }
        if ((c.Flags68 & 0x40) != 0)
        {
            int size = c.Node.CellSize;
            for (int i = 0; i < 2; i++)
            {
                int n = (((size - 3) * 2 + 0xD) & 0xFF) + i;
                int r = Record(c.File, (sbyte)n);
                if (r >= 0 && c.File!.EntryCount(r) != 0 && c.File.S16(r + 0xB0) < f.Near.First)
                {
                    ClearReact(o);
                    BattleAi.StartAttack(o, (byte)n);
                    o.FlagsD4 |= 0x100;
                    return;
                }
            }
        }
    }

    /// <summary>0x0217EA00: while another player's current or support koma is attacking someone (contact +0x78) with a
    /// record that has entries, hold Down; with behaviour 0x23 in the guard state 3 also X when the nearest hit is under
    /// 10 frames away and chara +0x1E7 is 0. Nothing coming → action 1 and the pad released.</summary>
    private void Guard(BattleAiPlayer o)
    {
        int me = o.Index;
        bool any = false;
        int best = 0x100;
        for (int j = 0; j < ai.Players.Length; j++)
        {
            if (j == me || ai.Players[j].Deck is not { } d) continue;
            bool checkSupport = true;
            if (Contact(d.Current) != 0)
            {
                var k = d.Current!;
                checkSupport = false;
                if (k.SupportRecord >= 0 && k.File is { } fk && fk.EntryCount(k.SupportRecord) != 0)
                {
                    any = true;
                    int dd = fk.S16(k.SupportRecord + 0xB0) - k.Probe.Frame;
                    if (dd >= 0) { if (dd < best) best = dd; checkSupport = true; }
                }
            }
            if (!checkSupport || Contact(d.CurrentSupport) == 0) continue;
            var s = d.CurrentSupport!;
            if (s.SupportRecord >= 0 && s.File is { } fs && fs.EntryCount(s.SupportRecord) != 0)
            {
                any = true;
                int dd = fs.S16(s.SupportRecord + 0xB0) - s.Probe.Frame;
                if (dd >= 0 && dd < best) best = dd;
            }
        }
        if (!any)
        {
            o.Action = 1;
            ClearReact(o);
            o.Pad.Held = 0;
            return;
        }
        if (Untouchable(me)) return;
        o.Pad.Held = 2;
        o.Pad.Pulse = 0;
        if (!o.State!.Try(0x23)) return;
        if (w.State(me) != 3) return;
        byte fall = w.Chara1E7(me);
        if (best < 10 && fall == 0) o.Pad.Held |= 0x40;
        if (fall != 0) o.Pad.Held &= ~0x40u;
    }

    /// <summary>0x0217EB88: counter-attack the marked attacker (+0x7A): attack 1, or the current koma's first attack (+0xC5)
    /// when it is more than 0x4F px away; then walk to it (FUN_02177010) and enter action 2.</summary>
    private void Counter(BattleAiPlayer o)
    {
        var f = F(o);
        int t = f.Marked.Player;
        if (t < 0) { o.F7C = 1; return; }
        byte arg = 1;
        int d = Math.Abs((w.PosX(t) - w.PosX(o.Index)) >> 8);
        sbyte first = o.Deck?.Current?.FirstAttack ?? -1;                                // FUN_0217EC64
        if (d > 0x4F && first >= 0) arg = (byte)first;
        if (!ai.Attack.StartWith(o, (sbyte)t, arg)) { o.F7C = 1; return; }               // FUN_0217AA8C
        BattleAiActions.MoveOf(o)?.MoveToPoint(w.PosX(t), w.PosY(t));                   // FUN_02177010(move, root +0x98[t])
        o.FlagsD4 |= 0x100;
        ClearReact(o);
        o.Action = 2;
    }

    /// <summary>0x0217EC8C: the target's current koma support attack (+0xC4 &gt; 0 with a record): first frame stop moving,
    /// then wait until no entry's last frame (+0x16) is still ahead of its frame +0xBE; then action 1.</summary>
    private void WaitSupport(BattleAiPlayer o)
    {
        var tk = Obj(o.Target)?.Deck?.Current;                                           // (+0x38 &lt; 0 would read garbage)
        int rec = -1;
        if (tk is not null && tk.SupportAttack > 0) rec = Record(tk.File, tk.SupportAttack);
        if (tk is null || rec < 0) { o.Action = 1; ClearReact(o); return; }
        if (o.F7D == 0) { MoveReset(o); o.F7D++; return; }
        if (o.F7D != 1) return;
        var file = tk.File!;
        for (int e = 0; e < file.EntryCount(rec); e++)
            if ((short)(file.S16(BattleAiAttackFile.Entry(rec, e) + 0x16) - tk.Probe.Frame) > 0) return;
        o.Action = 1;
        ClearReact(o);
    }

    /// <summary>0x0217ED9C: Down, then A, then release both when the character lands (+0xD4 bit 8 / bit 2).</summary>
    private static void DownA(BattleAiPlayer o)
    {
        switch (o.F7D)
        {
            case 0: o.Pad.Held |= 2; o.F7D++; return;
            case 1: o.Pad.Held |= 0x10; o.F7D++; return;
            case 2:
                if ((o.FlagsD4 & 8) != 0) o.Pad.Held &= ~0x12u;
                if ((o.FlagsD4 & 2) == 0) return;
                o.Pad.Held &= ~0x12u;
                ClearReact(o);
                return;
        }
    }
}
