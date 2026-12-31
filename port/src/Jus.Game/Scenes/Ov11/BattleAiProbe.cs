using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov11;

/// <summary>
/// The per-koma probe fields of a BattleAIDeck record (0xCC bytes) that BattleAI_Deck.cpp's probe code uses, plus the
/// sleep state of the record's koma task (+0x30, priority 0x92000, created asleep in BattleAIDeck_Create 0x02174330).
/// </summary>
public sealed class AiKomaProbes
{
    /// <summary>The koma task +0x30 is awake (FUN_02028330 wakes, FUN_020282F4 sleeps).</summary>
    public bool Awake;
    /// <summary>+0x14 / +0x18: the two attack probes placed by FUN_02174EBC (slot 0/1).</summary>
    public readonly AiProbe?[] Attack = new AiProbe?[2];
    /// <summary>+0x1C / +0x20: the air-attack probes of attack numbers 9 and 10 (FUN_02174FBC).</summary>
    public readonly AiProbe?[] Air = new AiProbe?[2];
    /// <summary>+0x24: the probe of the attack the character is doing (FUN_02175AD0) or of a support's attack.</summary>
    public AiProbe? Current;
    /// <summary>+0x28 / +0x2C: the item probes of the attack numbers at 0x0218112C (FUN_02174F7C).</summary>
    public readonly AiProbe?[] Item = new AiProbe?[2];
    /// <summary>+0xC0 / +0xC1: the attack number of each attack probe. The record starts zeroed (0x02174330), and only removing
    /// a probe writes 0xFF (FUN_02175144): a slot that never had one stands for attack 0, which FUN_0217B534 picks when an
    /// air box (the same contact words) touches as the character lands.</summary>
    public readonly sbyte[] AttackNo = new sbyte[2];
    /// <summary>+0xBE: frames since the current probe's attack started (FUN_02175AD0).</summary>
    public ushort Frame;
    /// <summary>+0x34 + 4·record index: the support display node a support probe follows (FUN_021751CC): its
    /// position (20.12) and flip. Only the position/flip matter to the AI; the node's display is not modelled.</summary>
    public readonly Dictionary<int, (int X, int Y, bool Facing)> SupportNodes = [];
}

/// <summary>The 0x24-byte work record BattleAIDeck_CallBackCobjWorkCreate 0x02176300 makes for each probe work:
/// +0 koma record, +4 the work, +8.. up to 5 entry pointers (file offsets here), +0x20 flags (bit 0 touched, bit 2
/// support), +0x21 the followed node's flip, +0x22 entry count.</summary>
public sealed class AiProbeWork
{
    public required BattleAiKoma Koma { get; init; }
    public BattleColNode Node = null!;
    public readonly int[] Entries = new int[5];
    public byte Flags20;
    public bool Facing21;
    public byte Count22;
}

/// <summary>A probe: a battle collision object (Battle_ColObjCreate 0x0207AEDC) whose works carry the hit boxes of one
/// AI-file attack record. It never hits anything (the battle's hit pass only reads the fighters' objects); its
/// contact list tells the AI which hurt boxes the attack would reach.</summary>
public sealed class AiProbe
{
    public required BattleColManager Manager { get; init; }
    public required BattleColObj Obj { get; init; }
    public required Func<bool> Facing { get; init; }
    public required BattleAiAttackFile File { get; init; }
    public readonly List<AiProbeWork> Works = [];
    public bool Alive = true;
}

/// <summary>
/// The probe collision objects of BattleAI_Deck.cpp and the koma task:
/// <list type="bullet">
/// <item>FUN_021751CC (create; FUN_021751D0 / 02175200 / 02175254 / 021752F0 are false splits of it) with the work
/// callback BattleAIDeck_CallBackCobjWorkCreate 0x02176300 and the per-work flip task FUN_02176460 (0x8F000);</item>
/// <item>FUN_02174EBC (place an attack probe), FUN_02175144 (remove one), FUN_02174F24 (remove both),
/// FUN_02174F7C (item probes), FUN_02174FBC (air probes), FUN_021760A4 (remove the current probe), FUN_0207B310 (on/off)
/// and FUN_0207B000 (destroy);</item>
/// <item>FUN_021760E4 (contact read into the record's words +0x6C / +0x78 / +0x7C);</item>
/// <item>the koma task FUN_02175AD0 (0x92000).</item>
/// </list>
/// Not modelled: the support display node's own drawing/task (FUN_020329D4 / FUN_02175648 / vfunc 0xD8); only its
/// position and flip are kept, which is all the probe uses.
/// </summary>
public sealed class BattleAiProbes(IBattleAiWorld world, BattleAiTables tables)
{
    private readonly List<AiProbeWork> _works = [];   // flip tasks 0x8F000, creation order

    private static uint Bit(long n) => n is >= 0 and < 32 ? 1u << (int)n : 0;   // ARM lsl by register

    /// <summary>FUN_021733B4: attack number → record index (0x02181100, read with a signed index).</summary>
    private int RecordIndex(int attack) => tables.S8((uint)(BattleAiTables.AttackRecordIndex + attack));

    // ---- contact words of a record ----
    public static uint Contact6C(BattleAiKoma r, int slot) => slot == 0 ? r.Contact6C0 : r.Contact6C1;
    public static uint Contact7C(BattleAiKoma r, int slot) => slot == 0 ? r.Contact7C0 : r.Contact7C1;

    /// <summary>FUN_021751CC(record, attack, items): a probe for <paramref name="attack"/> following player
    /// <paramref name="player"/>'s character (or, for a support record, its support node), or null (no AI file,
    /// no record, no collision manager).</summary>
    public AiProbe? Create(int player, BattleAiKoma r, int attack, bool items)
    {
        int idx = RecordIndex((sbyte)attack);
        var f = r.File;
        var man = world.Collision;
        if (f is null || man is null) return null;
        int off = f.S32(8 + idx * 4);
        if (off < 0) return null;
        Func<(int, int)> pos;
        Func<bool> facing;
        if (r.IsSupport)
        {
            // support node: placed at the character + the support offset, mirrored by the character's flip, and
            // mirrored back when either side 8 px away is blocked (FUN_020836B4) while facing right.
            bool face = world.FacingFlag(player);
            var (ox, oy) = world.SupportOffset(r.Node);
            int x0 = world.PosX(player), y0 = world.PosY(player);
            int dx = face ? ox * -0x100 : ox * 0x100;
            int y18 = y0 + oy * 0x100;
            int x = x0 + dx;
            if ((!world.StageTest(x + 0x800, y18 - 0x400) || !world.StageTest(x - 0x800, y18 - 0x400)) && !face) dx = -dx;
            int nx = ((x0 + dx) >> 8) << 12, ny = ((y0 + oy * 0x100) >> 8) << 12;
            r.Probe.SupportNodes[idx] = (nx, ny, face);
            var nodes = r.Probe.SupportNodes;                                           // record +0x34 + 4·index: one node for every probe of this
            pos = () => (nodes[idx].X, nodes[idx].Y);                                   // attack, so an older probe moves with a new one
            facing = () => nodes[idx].Facing;
        }
        else
        {
            (pos, facing) = world.CharacterNode(player);
        }
        var obj = new BattleColObj { Owner = new BattleHitObject(), Position = pos };   // Battle_ColObjCreate
        man.Objects.Add(obj);
        var probe = new AiProbe { Manager = man, Obj = obj, Facing = facing, File = f };
        uint pbit = 1u << player;
        int n = Math.Min((int)f.U8(off + 0xC), 4);
        uint seen = 0;
        for (int i = 0; i < n; i++)
        {
            int ei = BattleAiAttackFile.Entry(off, i);
            uint gi = f.U32(ei + 8);
            if ((seen & Bit(gi & 0xFF)) != 0) continue;
            seen |= Bit(gi & 0xFF);
            var w = new AiProbeWork { Koma = r };
            // Battle_ColObjAddColWork 0x0207B11C → 0x02176300: work +0x10 |= p bit | 0x10200000, +0x14 |= p bit |
            // p bit << 4 | 0x10200800; record +0x21 = the node's flip; flip task 0x8F000 (FUN_02176460)
            var node = man.AddWork(obj, (short)idx, nd =>
            {
                w.Node = nd;
                return new BattleHitBox { Owner = obj.Owner, Flags14 = pbit | 0x10200000, Flags1C = pbit | pbit << 4 | 0x10200800 };
            });
            w.Facing21 = facing();
            node.Mask14 |= items ? 0xDFFFF8FFu : 0x700u;
            if (r.IsSupport) w.Flags20 |= 4;
            w.Count22 = 0;
            for (int j = i; j < n; j++)
            {
                int ej = BattleAiAttackFile.Entry(off, j);
                uint gj = f.U32(ej + 8);
                if ((gj & 0xFFF) != (gi & 0xFFF) || (uint)(j - i) != (gj & 0xF000) >> 12) break;
                w.Entries[w.Count22] = ej;
                node.Count = (ushort)(w.Count22 + 1);                       // FUN_0207B25C
                man.SetOn(node, true);                                      // FUN_0207B2D0
                node.Rects[w.Count22] = Rect(f, ej, w.Facing21);            // FUN_0207B22C
                w.Count22++;
            }
            probe.Works.Add(w);
            _works.Add(w);
        }
        return probe;
    }

    private static BattleBox Rect(BattleAiAttackFile f, int e, bool facing) =>
        new((short)(f.S16(e) * (facing ? -1 : 1)), f.S16(e + 2), f.S16(e + 4), f.S16(e + 6));

    /// <summary>FUN_0207B000 (with the probe's callbacks FUN_02176438 / FUN_02176404): every work off (its contacts
    /// freed), the works and their flip tasks removed, the object removed from the manager.</summary>
    public void Destroy(AiProbe? p)
    {
        if (p is null || !p.Alive) return;
        foreach (var w in p.Works) { p.Manager.SetOn(w.Node, false); _works.Remove(w); }
        p.Works.Clear();
        p.Obj.Works.Clear();
        p.Manager.Objects.Remove(p.Obj);
        p.Alive = false;
    }

    /// <summary>FUN_0207B310(obj, on).</summary>
    public static void SetOn(AiProbe? p, bool on)
    {
        if (p is null) return;
        foreach (var w in p.Works) p.Manager.SetOn(w.Node, on);
    }

    /// <summary>The flip tasks FUN_02176460 (priority 0x8F000; newest first, before the per-player tasks): when the
    /// followed node's flip changed, every rect is rewritten with x mirrored.</summary>
    public void RunFlipTasks()
    {
        for (int i = _works.Count - 1; i >= 0; i--)
        {
            var w = _works[i];
            var probe = w.Koma.Probe;
            bool face = FindProbe(w)?.Facing() ?? w.Facing21;
            if (w.Facing21 == face) continue;
            w.Facing21 = face;
            var f = w.Koma.File!;
            for (int k = 0; k < w.Count22; k++) w.Node.Rects[k] = Rect(f, w.Entries[k], face);
        }
    }

    private static AiProbe? FindProbe(AiProbeWork w)
    {
        var s = w.Koma.Probe;
        foreach (var p in s.Attack) if (p is not null && p.Works.Contains(w)) return p;
        foreach (var p in s.Air) if (p is not null && p.Works.Contains(w)) return p;
        foreach (var p in s.Item) if (p is not null && p.Works.Contains(w)) return p;
        if (s.Current is { } c && c.Works.Contains(w)) return c;
        return null;
    }

    // ---- placement ----

    /// <summary>FUN_02175144(record, slot).</summary>
    public void Remove(BattleAiKoma? r, int slot)
    {
        if (r is null) return;
        var s = r.Probe;
        if (s.Attack[slot] is null) return;
        Destroy(s.Attack[slot]);
        s.Attack[slot] = null;
        s.AttackNo[slot] = -1;
        if (slot == 0) r.Contact6C0 = 0; else r.Contact6C1 = 0;
        // support: the node at +0x34 + 4·slot is put to sleep and hidden (display only, not modelled)
    }

    /// <summary>FUN_02174F24: both attack probes removed.</summary>
    public void RemoveAll(BattleAiKoma? r)
    {
        for (int i = 0; i < 2; i++) Remove(r, i);
    }

    /// <summary>FUN_02174EBC(record, attack, slot): attack numbers 0xD/0xE shift by (cell size − 3)·2.</summary>
    public bool Place(int player, BattleAiKoma? r, int attack, int slot)
    {
        if (r is null) return false;
        Remove(r, slot);
        if (attack > 0xC && (uint)(attack - 0xD) < 2) attack += (r.Node.CellSize - 3) * 2;
        var p = Create(player, r, attack, false);
        if (p is not null)
        {
            r.Probe.Attack[slot] = p;
            r.Probe.AttackNo[slot] = (sbyte)attack;
        }
        return p is not null;
    }

    /// <summary>FUN_02174F7C: the item probes of the attack numbers 0x0218112C (s32 × 2).</summary>
    public void CreateItemProbes(int player, BattleAiKoma r)
    {
        for (int i = 0; i < 2; i++)
            r.Probe.Item[i] = Create(player, r, tables.S8(0x0218112C + (uint)i * 4), true);
    }

    /// <summary>FUN_02174FBC: the air probes of attack numbers 9 and 10, created off.</summary>
    public void CreateAirProbes(int player, BattleAiKoma r)
    {
        for (int i = 0; i < 2; i++)
        {
            var p = Create(player, r, i + 9, false);
            r.Probe.Air[i] = p;
            SetOn(p, false);
        }
    }

    /// <summary>The old current koma's part of FUN_0217569C: item probes destroyed (+0x7C words cleared), air
    /// probes destroyed.</summary>
    public void DropCurrent(BattleAiKoma r)
    {
        for (int i = 0; i < 2; i++)
            if (r.Probe.Item[i] is { } p)
            {
                Destroy(p);
                r.Probe.Item[i] = null;
                if (i == 0) r.Contact7C0 = 0; else r.Contact7C1 = 0;
            }
        for (int i = 0; i < 2; i++)
            if (r.Probe.Air[i] is { } p) { Destroy(p); r.Probe.Air[i] = null; }
    }

    /// <summary>FUN_021760A4: the +0x24 probe destroyed; +0x10 = 0, +0xC4 = 0xFF, +0xBE = 0, +0xA8 &amp;= ~0x18.</summary>
    public void RemoveCurrent(BattleAiKoma r)
    {
        Destroy(r.Probe.Current);
        r.Probe.Current = null;
        r.SupportRecord = -1;
        r.SupportAttack = -1;
        r.Probe.Frame = 0;
        r.FlagsA8 &= ~0x18u;
    }

    // ---- contact read FUN_021760E4 ----

    /// <summary>FUN_021760E4(record, slot, kind): kind 0 the attack probe, 1 the air probe, 2 the +0x24 probe, 3 the
    /// item probe. Every rect contact (pair flags without bit 4) whose other box is a hurt box (+0x10 bit
    /// 0x20000000) adds that box's low byte (kind 3: bits 0x700, only for a field object of the root list +4 that
    /// is not a category-1 object this player is interested in) to +0x6C / +0x78 / +0x7C, and marks the work
    /// record +0x20 bit 0. Kind 2 skips boxes whose own entry is a ready support hit (+0xC/+0x10 &lt; 1, +0x1A ≥ 0,
    /// +0x1B ≠ 0).</summary>
    public void Read(BattleAiKoma r, int slot, int kind, int player, IReadOnlyList<AiFieldInterest> fieldList)
    {
        AiProbe? p = kind switch
        {
            0 => r.Probe.Attack[slot],
            1 => r.Probe.Air[slot],
            2 => r.Probe.Current,
            3 => r.Probe.Item[slot],
            _ => null,
        };
        if (p is null) return;
        foreach (var w in p.Works) w.Flags20 &= 0xFE;
        uint mask = 0;
        foreach (var c in p.Obj.Contacts)
        {
            if ((c.Flags & 4) != 0) continue;
            uint f = c.B.Mask10;
            if ((f & 0x20000000) == 0) continue;
            var w = p.Works.Find(x => x.Node == c.A);
            if (kind == 3)
            {
                bool found = false;
                foreach (var e in fieldList)
                    if ((e.Category != 1 || e.Interest[player] < 1) && e.Object.Col is { } col && c.B.Record?.Owner == col)
                    { found = true; break; }
                if (!found) continue;
                mask |= f & 0x700;
            }
            else if (kind == 2)
            {
                bool skip = false;
                if (w is not null)
                    for (int k = 0; k < 5; k++)
                    {
                        if (k >= w.Count22) break;   // unused pointer slots are 0
                        int e = w.Entries[k];
                        int v = p.File.S32(e + 0xC);
                        if (v < 1) v = p.File.S32(e + 0x10);
                        if (v < 1 && p.File.S8(e + 0x1A) >= 0 && p.File.U8(e + 0x1B) != 0) skip = true;
                    }
                if (skip) continue;
                mask |= f & 0xFF;
            }
            else mask |= f & 0xFF;
            if (w is not null) w.Flags20 |= 1;
        }
        if (kind == 2) r.Contact78 |= mask;
        else if (kind == 3) { if (slot == 0) r.Contact7C0 |= mask; else r.Contact7C1 |= mask; }
        else { if (slot == 0) r.Contact6C0 |= mask; else r.Contact6C1 |= mask; }
    }

    // ---- koma task FUN_02175AD0 ----

    /// <summary>FUN_02175AD0 (priority 0x92000): one awake koma record of player <paramref name="o"/>.</summary>
    /// <param name="attacking">FUN_0217BFE0: the character's state is in the attack list 0x021813CC.</param>
    /// <param name="free">FUN_0217335C(ai, 0) ≠ 0: the character's state is not in the list 0x021810EC.</param>
    public void KomaTask(BattleAiPlayer o, BattleAiKoma r, bool attacking, bool free, IReadOnlyList<AiFieldInterest> fieldList)
    {
        int p = o.Index;
        var s = r.Probe;
        r.Contact6C0 = 0; r.Contact6C1 = 0;
        if ((o.FlagsD4 & 2) == 0 && (r.FlagsA8 & 0x40) == 0)
        {
            if ((r.FlagsA8 & 4) == 0)
            {
                for (int i = 0; i < 2; i++) SetOn(s.Air[i], true);
                for (int i = 0; i < 2; i++) SetOn(s.Attack[i], false);
                r.FlagsA8 = r.FlagsA8 & ~2u | 4;
            }
            else if (!attacking)
            {
                for (int i = 0; i < 2; i++)
                    if (s.Air[i] is not null) { SetOn(s.Air[i], true); Read(r, i, 1, p, fieldList); }
            }
            else
                for (int i = 0; i < 2; i++) SetOn(s.Air[i], false);
        }
        else if ((r.FlagsA8 & 2) == 0)
        {
            for (int i = 0; i < 2; i++) SetOn(s.Attack[i], true);
            for (int i = 0; i < 2; i++) SetOn(s.Air[i], false);
            r.FlagsA8 = r.FlagsA8 & ~4u | 2;
        }
        else
            for (int i = 0; i < 2; i++)
                if (s.Attack[i] is not null) Read(r, i, 0, p, fieldList);

        if (r.IsSupport)
        {
            if (s.Current is not null) Read(r, 0, 2, p, fieldList);
            if (r.SupportRecord >= 0 && r.File is { } sf) FrameWindow(r, sf, false);
            s.Frame++;
            return;
        }
        r.Contact78 = 0;
        if (!attacking)
        {
            if (s.Current is not null)
            {
                RemoveCurrent(r);
                r.FlagsA8 &= 0xFFFFFE7F;
            }
        }
        else
        {
            sbyte ca = world.AttackNumber(p);                                     // chara +0xCA
            if (s.Current is null)
            {
                r.SupportAttack = Adjust(ca, r);
                s.Current = Create(p, r, r.SupportAttack, false);
                r.SupportRecord = r.File is { } f0 ? Record(f0, RecordIndex(r.SupportAttack)) : -1;   // FUN_02174F58
            }
            else if (r.SupportAttack == ca) Read(r, 0, 2, p, fieldList);
            else
            {
                Destroy(s.Current);
                r.SupportAttack = Adjust(ca, r);
                s.Current = Create(p, r, r.SupportAttack, false);
                s.Frame = 0;                                                      // (+0x10 is not refreshed here)
            }
            r.FlagsA8 &= 0xFFFFFFF7;
            if (r.SupportRecord >= 0 && r.File is { } f1) FrameWindow(r, f1, true);
            s.Frame++;
        }
        r.Contact7C0 = 0; r.Contact7C1 = 0;
        if (!free || (o.FlagsD4 & 2) == 0)
        {
            if ((r.FlagsA8 & 0x20) != 0)
            {
                for (int i = 0; i < 2; i++) SetOn(s.Item[i], false);
                r.FlagsA8 &= 0xFFFFFFDF;
            }
        }
        else
        {
            if ((r.FlagsA8 & 0x20) == 0)
            {
                for (int i = 0; i < 2; i++) SetOn(s.Item[i], true);
                r.FlagsA8 |= 0x20;
            }
            for (int i = 0; i < 2; i++) Read(r, i, 3, p, fieldList);
        }
        r.HpRatio = (ushort)BattleDiv.Div(r.Hp << 8, r.MaxHp);                  // FUN_0200D12C
    }

    /// <summary>+0xC4 = chara +0xCA, + (cell size − 3)·2 when above 0xC (FUN_02175AD0's own adjustment).</summary>
    private static sbyte Adjust(sbyte ca, BattleAiKoma r) => ca > 0xC ? (sbyte)(ca + (r.Node.CellSize - 3) * 2) : ca;

    /// <summary>FUN_02174F58(file, index): the record offset, or −1 for "0".</summary>
    private static int Record(BattleAiAttackFile f, int index) => index < 0 ? -1 : f.RecordOffset(index);

    /// <summary>The entry scan of FUN_02175AD0: +0xA8 bit 8 while +0xBE is inside an entry's frame window
    /// [+0x14, +0x16], bit 0x10 when it is before none of them and inside none; for the current koma also bit
    /// 0x80 / 0x100 for entries with +0x1B (by +0x18 &lt; 4).</summary>
    private static void FrameWindow(BattleAiKoma r, BattleAiAttackFile f, bool hitFlags)
    {
        int rec = r.SupportRecord;
        bool allPast = true;
        int frame = r.Probe.Frame;
        int n = f.EntryCount(rec);
        for (int i = 0; i < n; i++)
        {
            int e = BattleAiAttackFile.Entry(rec, i);
            if (hitFlags && f.U8(e + 0x1B) != 0) r.FlagsA8 |= f.U8(e + 0x18) < 4 ? 0x80u : 0x100u;
            if (f.S16(e + 0x14) <= frame && frame <= f.S16(e + 0x16)) { r.FlagsA8 |= 8; break; }
            if (frame < f.S16(e + 0x14)) allPast = false;
        }
        if ((r.FlagsA8 & 8) == 0 && allPast) r.FlagsA8 |= 0x10;
        else r.FlagsA8 &= 0xFFFFFFEF;
    }

    // ---- the deck task's probe part (FUN_0217569C) ----

    /// <summary>FUN_0217569C, the current koma unchanged: its task is woken and missing air / item probes are created.</summary>
    public void KeepCurrent(int player, BattleAiKoma r)
    {
        r.Probe.Awake = true;
        if (r.Probe.Air[0] is null) CreateAirProbes(player, r);
        if (r.Probe.Item[0] is null) CreateItemProbes(player, r);
    }

    /// <summary>FUN_0217569C, a new current koma: the old one's task sleeps and its item / air probes go; in AI mode 1
    /// the new one's task wakes and gets item and air probes (the navigation part, FUN_02175AA4 / FUN_02176D14, is
    /// BattleAI_Move.cpp).</summary>
    public void ChangeCurrent(int player, BattleAiKoma? old, BattleAiKoma now, int aiMode)
    {
        if (old is not null)
        {
            old.Probe.Awake = false;
            DropCurrent(old);
        }
        if (aiMode == 1)
        {
            now.Probe.Awake = true;
            CreateItemProbes(player, now);
            CreateAirProbes(player, now);
        }
    }

    /// <summary>FUN_0217569C, a support koma appears: its task wakes, +0x78 = 0, and with an AI file the +0x24 probe
    /// of attack number = cell size (record [1] +8) is created (r2 = 0 at 0x0217594C).</summary>
    public void SupportAppeared(int player, BattleAiKoma r)
    {
        r.Probe.Awake = true;
        if (r.File is null) return;
        r.Probe.Current = Create(player, r, (sbyte)r.Node.CellSize, false);
    }

    /// <summary>FUN_0217569C, the support koma left: FUN_021760A4 and the task sleeps.</summary>
    public void SupportLeft(BattleAiKoma r)
    {
        RemoveCurrent(r);
        r.Probe.Awake = false;
    }
}
