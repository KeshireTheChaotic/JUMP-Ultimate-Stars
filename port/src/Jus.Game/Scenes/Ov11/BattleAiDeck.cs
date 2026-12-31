using System.Buffers.Binary;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov11;

/// <summary>
/// A koma's AI attack file <c>chr/ai/&lt;name&gt;.bin</c> ("AIPM"): +8 s32 record offsets (−1 = none), indexed by the
/// attack record index (FUN_021733B4 maps attack numbers through 0x02181100; FUN_02174F58 reads the offset).
/// A record: +0xC u8 entry count, +0x7C s32, +0x85/+0x86/+0x87/+0x8F s8, +0x90/+0x92 s16, +0x94 u8, then entries of
/// 0x20 bytes at +0x9C: {s16 x, s16 y, s16 half-w, s16 half-h, u32 group (+8), s32 (+0xC), s32 (+0x10), s16 first
/// frame (+0x14), s16 last frame (+0x16), u8 (+0x18), u8, s8 (+0x1A), u8 (+0x1B), …}.
/// </summary>
public sealed class BattleAiAttackFile
{
    private readonly byte[] _d;
    public BattleAiAttackFile(byte[] data) => _d = data;

    /// <summary>FUN_02174F58: the record offset for a record index, or −1.</summary>
    public int RecordOffset(int index)
    {
        if (index < 0) return -1;
        int off = BinaryPrimitives.ReadInt32LittleEndian(_d.AsSpan(8 + index * 4));
        return off < 0 ? -1 : off;
    }
    /// <summary>The direct offset read (no &lt; 0 check), as the group pass at 0x02174A5C does.</summary>
    public int RawRecordOffset(int index) => BinaryPrimitives.ReadInt32LittleEndian(_d.AsSpan(8 + index * 4));

    public byte U8(int o) => _d[o];
    public sbyte S8(int o) => (sbyte)_d[o];
    public short S16(int o) => BinaryPrimitives.ReadInt16LittleEndian(_d.AsSpan(o));
    public int S32(int o) => BinaryPrimitives.ReadInt32LittleEndian(_d.AsSpan(o));
    public uint U32(int o) => BinaryPrimitives.ReadUInt32LittleEndian(_d.AsSpan(o));
    public int EntryCount(int rec) => _d[rec + 0xC];
    public static int Entry(int rec, int i) => rec + 0x9C + i * 0x20;
}

/// <summary>One koma record of the AI deck (0xCC bytes in the original).</summary>
public sealed class BattleAiKoma
{
    public required AiKomaNode Node { get; init; }                 // [0]
    public BattleAiAttackFile? File { get; init; }                  // [3]
    public int Hp;               // +0x64 (node +0x18, refreshed by FUN_0217569C)
    public int MaxHp;            // +0x60 (node +0x16)
    public uint Flags68;         // +0x68
    public uint Contact6C0, Contact6C1;   // +0x6C/+0x70 (probe contacts, BattleAiProbes)
    public uint Disabled74;      // +0x74 disabled attack numbers
    public uint Contact78;       // +0x78
    public uint Contact7C0, Contact7C1;   // +0x7C/+0x80
    public readonly uint[] RangeX = new uint[3], RangeTop = new uint[3], RangeBottom = new uint[3];  // +0x84 / +0x90 / +0x9C
    public uint FlagsA8;         // +0xA8 (0x200 support, 0x800 alive, 0x100 …)
    public readonly ushort[] LinkMaskSorted = new ushort[4];   // +0xAC
    public readonly ushort[] LinkValueSorted = new ushort[4];  // +0xB4
    public ushort HpRatio;       // +0xBC (FUN_02175AD0 tail: HP·256 / max HP)
    public byte CellX, CellY;    // +0xC2 / +0xC3 (cell centre, pixels)
    public sbyte SupportAttack;        // +0xC4 (the records start zeroed: FUN_020517FC in 0x02174330)
    public sbyte FirstAttack;          // +0xC5
    public int SupportRecord = -1;     // [4] (record offset of the support attack)
    public sbyte TypeScore;            // +0xC6 (FUN_02173410: opponent koma types × 0x021810B0)
    /// <summary>Groups words 0x10..: {mask, sum +0xC, sum +0x10} and the two s16 scores at +0x4C/+0x4E.</summary>
    public readonly uint[] GroupMask = new uint[10];
    public readonly int[] GroupSum0 = new int[10], GroupSum1 = new int[10];
    public readonly short[] GroupScoreA = new short[10], GroupScoreB = new short[10];
    public bool IsSupport => (FlagsA8 & 0x200) != 0;
    /// <summary>The probe fields and the koma task's sleep state (BattleAiProbe.cs).</summary>
    public AiKomaProbes Probe { get; } = new();
    /// <summary>[2]: the move object (BattleAIMove_Create 0x0217693C, battle komas only; BattleAiMove.cs).</summary>
    public BattleAiMove? Move;
}

/// <summary>
/// BattleAIDeck (BattleAI_Deck.cpp, 0x40 bytes): BattleAIDeck_Create 0x02174330 and the deck task FUN_0217569C
/// (priority 0x91000). Translated: the koma records and the attack-file analysis of the create, the current/support
/// tracking, alive count and HP ratio of the task. Elsewhere: the probe collision objects
/// (FUN_021751CC / FUN_02174FBC / FUN_02174F7C / FUN_021760E4 and the per-koma task FUN_02175AD0 that drives them,
/// which fill the contact words +0x6C/+0x78/+0x7C) in BattleAiProbes, and BattleAIMove_Create (record [2], the
/// stage navigation) in BattleAiMove.
/// </summary>
public sealed class BattleAiDeck
{
    private readonly IBattleAiWorld _w;
    private readonly BattleAiTables _t;
    private readonly int _player;
    public List<BattleAiKoma> Battle { get; } = [];     // +0x14
    public List<BattleAiKoma> Support { get; } = [];    // +0x1C
    public BattleAiKoma? Current;                        // +0x00
    public BattleAiKoma? CurrentSupport;                 // +0x04
    public uint Flags24;          // +0x24 (1 CPU, 2 koma changed this frame, 4 support ready)
    public uint Flags28;          // +0x28 (OR of the records' +0x68)
    public uint FramesSinceChange;  // +0x2C
    public int Deck5C8;           // +0x30
    public short HpRatio34;       // +0x34
    public byte Deck5CD, Deck5CC; // +0x36 / +0x37
    public byte BattleCount, SupportCount;   // +0x38 / +0x39
    public byte Alive;            // +0x3C

    private static uint Bit(int n) => (uint)n < 32 ? 1u << n : 0;   // ARM lsl by register: ≥ 32 gives 0

    /// <summary>BattleAIDeck_Create 0x02174330 (the parts listed in the class summary).</summary>
    public BattleAiDeck(IBattleAiWorld world, BattleAiTables tables, int player)
    {
        _w = world;
        _t = tables;
        _player = player;
        BattleCount = world.BattleKomaCount(player);
        SupportCount = world.SupportKomaCount(player);
        foreach (var node in world.Komas(player) ?? [])
        {
            if (node.Kind >= 2) continue;
            byte[]? bytes = world.AttackFile(node);
            var r = new BattleAiKoma { Node = node, File = bytes is null ? null : new BattleAiAttackFile(bytes) };
            if (node.Kind == 0) Battle.Add(r);
            else { Support.Add(r); r.FlagsA8 |= 0x200; }
            _all.Add(r);
            r.CellX = (byte)((node.X43 + (node.NibblesE & 0xF)) * 0x30 + 0x18);
            r.CellY = (byte)((node.Y44 + ((node.NibblesE & 0xF0) >> 4)) * 0x30 + 0x18);
            r.Hp = node.Hp();
            r.MaxHp = node.MaxHp();
            var f = r.File;
            if (node.Kind == 0)
            {
                int s = (node.CellSize - 3) * 2;
                r.Disabled74 |= ~(Bit(s + 0xE) | Bit(s + 0xD)) & 0x7FE000u;
                for (int i = 0; i < 4; i++)
                {
                    uint m = node.LinkMask[i];
                    for (int j = 0; j < 0xE; j++)
                        if (_t.S8(0x0218114A + (uint)j) >= 0 && (m & Bit(_t.U8(0x02181158 + (uint)j))) != 0)
                            r.LinkMaskSorted[i] |= (ushort)Bit(_t.U8(0x02181158 + (uint)j));
                    r.LinkValueSorted[i] = node.LinkValue[i];
                }
                // The descending sort at 0x02174750 writes both swapped values back into the first slot
                // (asm 0x02174768..0x02174778), so it leaves the arrays unchanged; nothing to do.
                // BattleAIMove_Create(...) for record [2]: BattleAi.CreateMoves.
                if (f is not null)
                {
                    for (int u = 1; u < 0x18; u++)
                    {
                        if ((r.Disabled74 & Bit(u)) != 0) continue;
                        int rec = f.RecordOffset(AttackIndex(u));
                        if (rec < 0) continue;
                        for (int e = 0; e < f.EntryCount(rec); e++)
                        {
                            int o = BattleAiAttackFile.Entry(rec, e);
                            short x = f.S16(o), y = f.S16(o + 2), hw = f.S16(o + 4), hh = f.S16(o + 6);
                            Classify(r.RangeX, x + hw, u);
                            Classify(r.RangeTop, y - hh, u);
                            Classify(r.RangeBottom, y + hh, u);
                        }
                    }
                    int best = -1;
                    short bestFrame = 0x7FFF;
                    for (int u = 1; u < 0xD; u++)
                    {
                        if (u == 9 || u == 10 || (r.Disabled74 & Bit(u)) != 0) continue;
                        int rec = f.RecordOffset(AttackIndex(u));
                        if (rec < 0) continue;
                        short first = 0x7FFF;
                        for (int e = 0; e < f.EntryCount(rec); e++)
                        {
                            int o = BattleAiAttackFile.Entry(rec, e);
                            if (0x4F < f.S16(o) + f.S16(o + 4) && f.S16(o + 0x14) < first) first = f.S16(o + 0x14);
                        }
                        if (first < bestFrame) { best = u; bestFrame = first; }
                    }
                    r.FirstAttack = (sbyte)best;
                }
                if ((node.FlagsF & 0x10) != 0) r.Flags68 |= 0x17;       // overwritten below, as in the original
            }
            if (f is not null) Groups(r, f, node);
            r.Flags68 = 0;
            if (f is not null) Flags(r, f);
            Flags28 |= r.Flags68;
        }
        Deck5C8 = world.Deck5C8(player);
        Deck5CD = world.Deck5CD(player);
        Deck5CC = world.Deck5CC(player);
    }

    private int AttackIndex(int attack) => _t.S8(BattleAiTables.AttackRecordIndex + (uint)attack);

    private static void Classify(uint[] masks, int v, int u)
    {
        if (v >= 0xA0) masks[2] |= Bit(u);
        else if (v < 0x50) masks[0] |= Bit(u);
        else masks[1] |= Bit(u);
    }

    /// <summary>0x02174A00..: the attack groups and their two scores.</summary>
    private void Groups(BattleAiKoma r, BattleAiAttackFile f, AiKomaNode node)
    {
        bool battle = node.Kind == 0;
        short weight = (short)(battle ? 4 : 5);
        int g = 0;
        for (int i = 0; ; i++)
        {
            int idx;
            if (battle)
            {
                sbyte atk = _t.S8(0x02181134 + (uint)i);
                if (atk < 0) break;
                if ((r.Disabled74 & Bit((byte)atk)) != 0) continue;
                idx = _t.S8(0x0218113F + (uint)i);
            }
            else idx = node.CellSize == 1 ? 0 : 1;
            int rec = f.RawRecordOffset(idx);
            r.GroupMask[g] = 0; r.GroupSum0[g] = 0; r.GroupSum1[g] = 0;
            for (int e = 0; e < f.EntryCount(rec); e++)
            {
                int o = BattleAiAttackFile.Entry(rec, e);
                r.GroupSum0[g] += f.S32(o + 0xC);
                r.GroupSum1[g] += f.S32(o + 0x10);
                r.GroupMask[g] |= Bit(Math.Abs((int)f.S8(o + 0x1A)));
            }
            r.GroupScoreB[g] = (short)(r.GroupSum1[g] + r.GroupSum0[g] * 2);
            r.GroupScoreA[g] = r.GroupScoreB[g];
            for (int u = 0; u < 0x2A; u++)
                if ((r.GroupMask[g] & Bit(u)) != 0)
                {
                    r.GroupScoreA[g] += (short)(weight * _t.S8(0x02181166 + (uint)u * 2));
                    r.GroupScoreB[g] += (short)(weight * _t.S8(0x02181167 + (uint)u * 2));
                }
            if (!battle) break;
            g++;
        }
    }

    /// <summary>0x02174B90..: the record's behaviour flags +0x68.</summary>
    private void Flags(BattleAiKoma r, BattleAiAttackFile f)
    {
        uint k = 0;
        for (int u = 1; u < 0x18; u++)
        {
            if ((r.Disabled74 & Bit(u)) != 0) continue;
            int rec = f.RecordOffset(AttackIndex(u));
            if (rec < 0) continue;
            if (!r.IsSupport)
            {
                if (u == 0xB) k = 0;
                else if (u > 0xC) k = 1;
                if (f.S16(rec + 0x90) != 0) r.Flags68 |= Bit(_t.U8(0x02181124 + k));
                if (f.S16(rec + 0x92) != 0) r.Flags68 |= Bit(_t.U8(0x02181118 + k));
            }
            else k = (uint)(u + 1) & 0xFF;
            if (f.S8(rec + 0x85) != 0 || f.S8(rec + 0x86) != 0 || f.S8(rec + 0x87) != 0) r.Flags68 |= Bit(_t.U8(0x02181124 + k));
            if (f.S8(rec + 0x8F) > 0) r.Flags68 |= Bit(_t.U8(0x02181128 + k));
            for (int i = 0; _t.S8(0x021811BC + (uint)i) != -1; i++)
                if (f.S32(rec + 0x7C) == _t.S8(0x021811BC + (uint)i)) { r.Flags68 |= Bit(_t.U8(0x02181128 + k)); break; }
            for (int e = 0; e < f.EntryCount(rec); e++)
            {
                int o = BattleAiAttackFile.Entry(rec, e);
                if (f.U8(o + 0x1B) != 0) r.Flags68 |= Bit(_t.U8(0x02181120 + k));
                if (f.S32(o + 0xC) < 0) r.Flags68 |= Bit(_t.U8(0x02181124 + k));
                if (f.S8(o + 0x1A) == 6) r.Flags68 |= Bit(_t.U8(0x0218111C + k));
            }
        }
    }

    /// <summary>FUN_0217569C (task 0x91000), without its probe / task / navigation calls.</summary>
    /// <param name="aiMode">The AI object's +0x108 (FUN_0217569C wakes the new koma's work only in mode 1).</param>
    public void Update(int aiMode)
    {
        Flags24 &= ~2u;
        Alive = 0;
        var cur = _w.CurrentKoma(_player);
        foreach (var r in Battle)
        {
            short hp = r.Node.Hp();
            r.Hp = hp;
            if (hp < 1 || (r.Node.Flags3C() & 0x1000) != 0) r.FlagsA8 &= ~0x800u;
            else { Alive++; r.FlagsA8 |= 0x800; }
            if (ReferenceEquals(cur, r.Node) && ReferenceEquals(Current, r))
                Probes?.KeepCurrent(_player, r);                // task woken, missing air/item probes created
            if (ReferenceEquals(cur, r.Node) && !ReferenceEquals(Current, r))
            {
                // old koma: task sleep + item/air probes removed; new koma (aiMode == 1): task wake + probes
                // FUN_02174F7C / FUN_02174FBC (BattleAiProbe.cs). FUN_02175AA4 / FUN_02176D14: navigation (BattleAI_Move.cpp)
                Probes?.ChangeCurrent(_player, Current, r, aiMode);
                if (Current?.Move is { } om) { om.Awake = false; om.Reset(); }        // FUN_02175AA4(old, 0), FUN_02176D14
                if (aiMode == 1 && r.Move is { } nm) { nm.Awake = true; nm.Reset(); } // FUN_02175AA4(new, 1), FUN_02176D14
                Current = r;
                Flags24 |= 2;
                FramesSinceChange = 0;
            }
        }
        var sup = _w.CurrentSupport(_player);
        if (sup is null)
        {
            if (CurrentSupport is not null)
            {
                Flags24 &= ~4u;
                CurrentSupport.FlagsA8 &= ~0x100u;
                // FUN_021760A4: probe removed, then its fields reset; its task sleeps
                if (Probes is not null) Probes.SupportLeft(CurrentSupport);
                else
                {
                    CurrentSupport.SupportRecord = -1;
                    CurrentSupport.SupportAttack = -1;
                    CurrentSupport.FlagsA8 &= ~0x18u;
                }
            }
            CurrentSupport = null;
        }
        else if (CurrentSupport is null)
        {
            foreach (var r in Support)
            {
                if (!ReferenceEquals(sup, r.Node)) continue;
                CurrentSupport = r;
                r.Contact78 = 0;
                Probes?.SupportAppeared(_player, r);            // task wake + the +0x24 probe (FUN_021751CC)
                if (r.File is { } f)
                {
                    sbyte atk = (sbyte)r.Node.CellSize;          // record [1] +8 (asm 0x02175944)
                    r.SupportAttack = atk;                       // (its probe FUN_021751CC: Probes.SupportAppeared)
                    int rec = f.RecordOffset(AttackIndex(atk));
                    if (rec >= 0)
                    {
                        r.SupportRecord = rec;
                        bool ready = false;
                        for (int e = 0; e < f.EntryCount(rec); e++)
                        {
                            int o = BattleAiAttackFile.Entry(rec, e);
                            if (f.U8(o + 0x1B) != 0) r.FlagsA8 |= 0x100;
                            if (f.S8(o + 0x1A) >= 0 && f.U8(o + 0x18) == 1)
                            {
                                int v = f.S32(o + 0x10);
                                if (v < 1) v = f.S32(o + 0xC);
                                if (v < 1) { ready = true; break; }
                            }
                        }
                        if (ready) Flags24 |= 4;
                    }
                }
                break;
            }
        }
        Deck5C8 = _w.Deck5C8(_player);
        Deck5CD = _w.Deck5CD(_player);
        HpRatio34 = (short)BattleDiv.Div(Deck5CD << 8, Deck5CC);
        FramesSinceChange++;
        // FUN_02175AD0 tail (the koma task 0x92000): +0xBC = HP · 256 / max HP. Only the current koma's task is woken
        // (FUN_0217569C wakes it when it becomes current with AI mode 1); the probe work before it is in BattleAiProbes.
        // With probes the koma task runs separately (BattleAiProbes.KomaTask, after every deck task).
        if (Probes is null && Current is { } c && aiMode == 1) c.HpRatio = (ushort)BattleDiv.Div(c.Hp << 8, c.MaxHp);
    }

    /// <summary>Every koma record in BattleAIDeck_Create's node order (the order their tasks were created).</summary>
    public IEnumerable<BattleAiKoma> AllRecords => _all;
    private readonly List<BattleAiKoma> _all = [];
    /// <summary>The probe code (BattleAiProbe.cs); null in a deck built without it.</summary>
    public BattleAiProbes? Probes;
    public int Player => _player;
}
