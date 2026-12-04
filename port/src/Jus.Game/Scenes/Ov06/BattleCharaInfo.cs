using System.Buffers.Binary;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// BattleCharaInfo (ov06, BattleCharaInfo.cpp): the local player's battle statistics, chara +0x1A4.
/// Battle_CharaInfoCreate 0x0215FFE0 allocates 0xAC bytes, zeroes them and sets +0x6C = 1; Battle_CharaCreate
/// 0x02156A38 calls it only when its argument +0x1E is set (Battle_Add 0x0214CD20: player == battle work +0x15C, the
/// local player). Freed with the character (FUN_02156D74).
///
/// Fields (the work is kept as its original bytes, <see cref="Raw"/>; writers in brackets):
/// <list type="bullet">
/// <item>+0x00 + 2·row (u16, rows &lt; 0xD): attack starts (0x02159EF8 first frame);</item>
/// <item>+0x20 / +0x24 / +0x28 (u32): distance averages, +0x60 (s32) disadvantaged matchups, +0x6B frame counter,
/// +0x6C first-pass flag, +0x64 (u16) frames with collision +0x158/+0x160 bit 0x2000 (FUN_021607FC);</item>
/// <item>+0x2C (s32): frames (FUN_02156DDC); +0x30 (s32): stand frames (FUN_0215D3B4);</item>
/// <item>+0x34 (u16): status frames (FUN_02158ED0, the status start — not translated in the port, see
/// <see cref="AddStatusFrames"/>); +0x36 (u16, FUN_02158B20); +0x38 (u32) / +0x6A (FUN_021607C0);</item>
/// <item>+0x3C dash (FUN_0215D91C), +0x3E / +0x52 koma switches, +0x46 (FUN_021574CC), +0x40 / +0x42 combo sum /
/// attacks ended, +0x44, +0x48…+0x4E note inputs, +0x66 (0x02159EF8), +0x50 fast fall (FUN_0215E118), +0x54 guard
/// (FUN_0215EAEC), +0x56 / +0x58 (FUN_0215B910), +0x5A (FUN_0215BC8C), +0x5C (FUN_0215BC44), +0x68 (FUN_02158B20);</item>
/// <item>+0x6E + 2·id (u16, ids 0..0x1E): the counters FUN_0215D82C / FUN_0215AED0 / FUN_02157908 / FUN_0215A660
/// (four identical copies) and the inline id 0x1D of FUN_02156DDC. The mission objectives of <c>bin/clear.bin</c>
/// kinds 1–3 read them (FUN_02160A48).</item>
/// </list>
/// Every u16 counter adds one unless it is 0xFFFF (the original compares the s16 with −1), every s32 one unless −1.
/// The only reader of the fields below +0x6E is <see cref="PopularSet"/> (Battle_CharaInfoPopularSet 0x0216002C).
/// </summary>
public sealed class BattleCharaInfo
{
    public const int Size = 0xAC;

    /// <summary>The counters from +0x6E to the end of the 0xAC-byte work.</summary>
    public const int CounterCount = (Size - 0x6E) / 2;

    /// <summary>The work's bytes.</summary>
    public byte[] Raw { get; } = new byte[Size];

    public BattleCharaInfo() => Raw[0x6C] = 1;                                     // Battle_CharaInfoCreate

    /// <summary>+0x6C, set to 1 by Battle_CharaInfoCreate; FUN_021607FC clears it on its first averaging pass.</summary>
    public byte Flag6C => Raw[0x6C];

    public ushort U16(int o) => BinaryPrimitives.ReadUInt16LittleEndian(Raw.AsSpan(o));
    public int I32(int o) => BinaryPrimitives.ReadInt32LittleEndian(Raw.AsSpan(o));
    private void SetU16(int o, int v) => BinaryPrimitives.WriteUInt16LittleEndian(Raw.AsSpan(o), (ushort)v);
    private void SetI32(int o, int v) => BinaryPrimitives.WriteInt32LittleEndian(Raw.AsSpan(o), v);

    /// <summary>u16 at <paramref name="o"/> += 1 unless it is 0xFFFF.</summary>
    public void Inc16(int o) { if (U16(o) != 0xFFFF) SetU16(o, U16(o) + 1); }
    /// <summary>s32 at <paramref name="o"/> += 1 unless it is −1.</summary>
    public void Inc32(int o) { if (I32(o) != -1) SetI32(o, I32(o) + 1); }

    /// <summary>FUN_0215D82C(info, id) (= FUN_0215AED0 / FUN_02157908 / FUN_0215A660): +0x6E + 2·id.</summary>
    public void Count(int id) => Inc16(0x6E + 2 * id);

    /// <summary>+0x6E + 2·id (u16).</summary>
    public ushort Counter(int id) => U16(0x6E + 2 * id);

    /// <summary>0x02159EF8 first frame, rows &lt; 0xD: +2·row (the code also checks row &lt; 0xF).</summary>
    public void AttackStarted(int row) { if (row < 0xF) Inc16(row * 2); }

    /// <summary>0x02159EF8 at the motion end (after FUN_0215D2E4 / the fall): +0x42 += 1 unless it is above 0xFFFE
    /// (then nothing), then +0x40 = +0x40 + chara +0xC9 when that is below 0xFFFF.</summary>
    public void AttackEnded(byte combo)
    {
        if (U16(0x42) > 0xFFFE) return;
        SetU16(0x42, U16(0x42) + 1);
        int v = U16(0x40) + combo;
        if (v < 0xFFFF) SetU16(0x40, v);
    }

    /// <summary>0x02159EF8 every later frame: the note track's +0xA1 bits 1 / 2 / 4 / 8 count +0x4E / +0x4C / +0x4A /
    /// +0x48.</summary>
    public void NoteInput(byte a1)
    {
        if ((a1 & 1) != 0) Inc16(0x4E);
        if ((a1 & 2) != 0) Inc16(0x4C);
        if ((a1 & 4) != 0) Inc16(0x4A);
        if ((a1 & 8) != 0) Inc16(0x48);
    }

    /// <summary>FUN_021607C0(info, n): a new maximum of +0x6A counts +0x38 (u32, below 0xFFFF); any other change only
    /// stores it.</summary>
    public void ComboLevel(uint n)
    {
        if (Raw[0x6A] < n)
        {
            Raw[0x6A] = (byte)n;
            if ((uint)I32(0x38) < 0xFFFF) SetI32(0x38, I32(0x38) + 1);
            return;
        }
        if (Raw[0x6A] != n) Raw[0x6A] = (byte)n;
    }

    /// <summary>FUN_02158ED0 (status start, slot kind 1): +0x34 += the status's frames when the sum is below 0xFFFF.
    /// The status start itself is not translated in the port, so nothing calls this yet.</summary>
    public void AddStatusFrames(int frames)
    {
        int v = U16(0x34) + (ushort)frames;
        if (v < 0xFFFF) SetU16(0x34, v);
    }

    /// <summary>
    /// FUN_021607FC(chara, info), run by the character task FUN_02156DDC every frame. Every 32nd call (+0x6B counts
    /// 0..0x1F) and only while battle +0x12C (player 0's AI object) exists: the first time the three averages start at
    /// 0x4000; d = with the CPU loaded (battle +0x16E) the AI object's +0xDC[+0x107] (<see cref="IBattleCharaInfoWorld.AiNearestDistance"/>),
    /// else the minimum over the other players of |Δx| + |Δy| of FUN_02160A10 — which the original calls with this
    /// character's own object every time (both reads are chara +0x1A8, checked in the assembly 0x02160898), so the
    /// distance is 0 with two or more players and 0x7FFFFFFF with one. +0x20 = (+0x20 + d) &gt;&gt; 1 (unsigned); +0x24 the
    /// same while battle +0x4C (player 0's rank) is 0; +0x28 the same while FUN_020784E4(deck, 0x19) (HP ≤ 25 %). Then
    /// +0x60 counts the players 1.. whose deck +0x56C +0x13 is the class player 0's (deck 0, not this character's)
    /// loses to (0 → 2, 1 → 0, else → 1). Every frame: +0x64 counts while collision +0x158 | +0x160 has bit 0x2000.
    /// </summary>
    public void Frame(IBattleCharaInfoWorld w)
    {
        byte n = Raw[0x6B];
        Raw[0x6B] = (byte)(n + 1);
        if (n > 0x1E)
        {
            Raw[0x6B] = 0;
            if (!w.AiObjectBound) return;
            if (Raw[0x6C] != 0)
            {
                Raw[0x6C] = 0;
                SetI32(0x28, 0x4000); SetI32(0x24, 0x4000); SetI32(0x20, 0x4000);
            }
            int d;
            if (w.CpuLoaded) d = w.AiNearestDistance;
            else d = w.PlayerCount > 1 ? 0 : int.MaxValue;
            SetI32(0x20, (int)((uint)(I32(0x20) + d) >> 1));
            if (w.Player0Rank == 0) SetI32(0x24, (int)((uint)(I32(0x24) + d) >> 1));
            if (w.LowHp25) SetI32(0x28, (int)((uint)(I32(0x28) + d) >> 1));
            int c0 = w.DeckClass(0);
            for (int i = 1; i < w.PlayerCount; i++)
            {
                int ci = w.DeckClass(i);
                if (c0 == 0 ? ci == 2 : c0 == 1 ? ci == 0 : ci == 1) SetI32(0x60, I32(0x60) + 1);
            }
        }
        if ((w.ColDealt & 0x2000) != 0) Inc16(0x64);
    }

    /// <summary>
    /// Battle_CharaInfoPopularSet 0x0216002C (via FUN_02156DC4 from the battle cleanup 0x0214DFFC when battle work
    /// +0x164 is 0 or 4, on the local player's character): for battle kinds 0, 1, 2, 3 and 6 it folds this battle
    /// into the play-style profile in the save image (0x020B7660…0x020B76AE = image +0x73A8…+0x73F6) and builds the
    /// 0x30-byte stats record the CPU rates (ov11 0x02172FEC → 0x021793A8). Returns that record, or null for the
    /// other kinds. Arithmetic as in the assembly: FUN_0200D12C signed / FUN_0200D338 unsigned division, byte stores
    /// truncate. <paramref name="rows"/> = the 11 row indices at 0x021714C4; <paramref name="won"/> = stage work +0xA
    /// (0x020AFEE6, s8) ≠ 0.
    /// The record's +0..+7 stay 0. The 11 row counters of this work are incremented (when below 0xFFFF) as a side
    /// effect, as in the original.
    /// </summary>
    public byte[]? PopularSet(byte[] save, int kind, ReadOnlySpan<byte> rows, bool won)
    {
        if (kind is 4 or 5 or > 6 or < 0) return null;
        const int P = 0x73A8;                                                        // 0x020B7660 − 0x020B02B8
        int SU16(int o) => BinaryPrimitives.ReadUInt16LittleEndian(save.AsSpan(P + o));
        short SS16(int o) => BinaryPrimitives.ReadInt16LittleEndian(save.AsSpan(P + o));
        uint SU32(int o) => BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(P + o));
        void W16(int o, int v) => BinaryPrimitives.WriteUInt16LittleEndian(save.AsSpan(P + o), (ushort)v);
        void W32(int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(save.AsSpan(P + o), v);

        save[P + 0x4E] = (byte)(save[P + 0x4E] + 1);                                // 0x020B76AE: battles folded
        var rec = new byte[0x30];
        int total = 0;
        for (int k = 0; k < 0xB; k++)
        {
            int o = rows[k] * 2;
            if (U16(o) < 0xFFFF) SetU16(o, U16(o) + 1);
            total += U16(o);
        }
        int u20 = U16(0x82), u21 = U16(0xA6);
        if (u20 < 0xFFFF) u20 = (u20 + 1) & 0xFFFF;
        if (u21 < 0xFFFF) u21 = (u21 + 1) & 0xFFFF;
        total = (total + u20 + u21) * 100;
        var share = new byte[13];
        for (int k = 0; k < 0xB; k++) share[k] = (byte)(U16(rows[k] * 2) * 0x6400 / total);
        share[11] = (byte)(u20 * 0x6400 / total);
        share[12] = (byte)(u21 * 0x6400 / total);
        for (int k = 0; k < 13; k++) W16(0x1E + 2 * k, SU16(0x1E + 2 * k) + share[k]);   // 0x020B767E[13]
        int count = save[P + 0x4E];
        int sum = 0;
        for (int k = 0; k < 13; k++)
        {
            byte q = (byte)(SU16(0x1E + 2 * k) / count);
            if (q < 0xFF) q++;
            share[k] = q;
            sum += q;
        }
        for (int k = 0; k < 13; k++) rec[0x17 + k] = (byte)(share[k] * 0x6400 / (sum * 100));

        static byte Ratio(int a, int b) => b == 0 ? (byte)0 : (byte)(Math.Min(a, b) * 7 / b);   // FUN_02160A20
        int r72 = U16(0x72) + U16(0x74);
        Span<byte> ratio =
        [
            Ratio(U16(0x44), U16(0x42)),
            Ratio(U16(0x46), U16(0x82) + U16(0x7E) + U16(0x80)),
            Ratio(U16(0x12) + U16(0x14), r72),
            Ratio(U16(0x48), U16(0x4A)),
            Ratio(U16(0x4C), U16(0x4E)),
            Ratio(U16(0x50), r72),
            Ratio(U16(0x52), U16(0xA4)),
            Ratio(U16(0x54), U16(0x76)),
            Ratio(U16(0x56), U16(0x58)),
            Ratio(U16(0x5A), U16(0x5C)),
        ];
        for (int k = 0; k < 10; k++)
        {
            W16(0x38 + 2 * k, SU16(0x38 + 2 * k) + ratio[k]);                       // 0x020B7698[10]
            byte q = (byte)(SU16(0x38 + 2 * k) / save[P + 0x4E]);
            rec[0x24 + k] = q > 7 ? (byte)7 : q;
        }

        int win = SU16(0x4C) + (won ? -1 : 2);                                       // 0x020B76AC
        win = Math.Clamp(win, 0, 0xFF);
        W16(0x4C, win);
        rec[0x2E] = (byte)Math.Min(win >> 5, 7);

        count = save[P + 0x4E];
        W32(0x00, SU32(0x00) + (uint)I32(0x30));                                     // 0x020B7660 += stand frames
        BinaryPrimitives.WriteUInt16LittleEndian(rec.AsSpan(8), (ushort)Math.Min(SU32(0x00) / (uint)count, 0x400u));
        W32(0x04, SU32(0x04) + U16(0x36));                                           // 0x020B7664
        BinaryPrimitives.WriteUInt16LittleEndian(rec.AsSpan(0xA), (ushort)Math.Min(SU32(0x04) / (uint)count, 0x380u));
        // u16 sums divided signed (positive), capped with unsigned compares
        W16(0x08, SU16(0x08) + U16(0x3C)); rec[0x0C] = Cap(SU16(0x08) / count, 0x18);
        W16(0x0A, SU16(0x0A) + U16(0x3E)); rec[0x0D] = Cap(SU16(0x0A) / count, 8);
        // s16 sums (ldrsh), signed division, unsigned caps (a negative quotient takes the cap)
        W16(0x0C, SS16(0x0C) + U16(0x40)); rec[0x0E] = Cap(SS16(0x0C) / count, 8);
        W16(0x0E, SS16(0x0E) + I32(0x38)); rec[0x0F] = Cap((SS16(0x0E) >> 1) / count, 0xC0);
        W16(0x10, SS16(0x10) + I32(0x60)); rec[0x10] = Cap(SS16(0x10) / count, 8);
        W16(0x12, SS16(0x12) + U16(0x64)); rec[0x11] = Cap(SS16(0x12) / count, 0x20);
        W16(0x14, SS16(0x14) + U16(0x66)); rec[0x12] = Cap(SS16(0x14) / count, 0x20);
        W16(0x16, SS16(0x16) + U16(0x68)); rec[0x13] = Cap(SS16(0x16) / count, 0x20);
        W16(0x18, SU16(0x18) + (int)((uint)I32(0x20) >> 8)); rec[0x14] = Cap(SU16(0x18) / count, 0xFF);
        W16(0x1C, SU16(0x1C) + (int)((uint)I32(0x24) >> 8)); rec[0x16] = Cap(SU16(0x1C) / count, 0xFF);
        W16(0x1A, SU16(0x1A) + (int)((uint)I32(0x28) >> 8)); rec[0x15] = Cap(SU16(0x1A) / count, 0xFF);

        if (count >= 10)
        {
            uint c = (uint)count;
            for (int k = 0; k < 13; k++) W16(0x1E + 2 * k, (int)((uint)SU16(0x1E + 2 * k) / c));
            for (int k = 0; k < 10; k++) W16(0x38 + 2 * k, (int)((uint)SU16(0x38 + 2 * k) / c));
            W32(0x00, SU32(0x00) / c);
            W32(0x04, SU32(0x04) / c);
            W16(0x0A, (int)((uint)SU16(0x0A) / c));                                  // (+0x08 is not divided)
            for (int o = 0x0C; o <= 0x16; o += 2) W16(o, SS16(o) / count);
            W16(0x18, (int)((uint)SU16(0x18) / c));
            W16(0x1A, (int)((uint)SU16(0x1A) / c));
            W16(0x1C, (int)((uint)SU16(0x1C) / c));
            save[P + 0x4E] = 0;
        }
        return rec;

        static byte Cap(int q, uint cap) => (uint)q > cap ? (byte)cap : (byte)q;
    }

    /// <summary>FUN_0207263C(FUN_02071F08() = 0x020B0D70 = save image +0xAB8, rating, 0): byte +0x34 = the rating; the
    /// third argument 0 leaves the save-changed flag 0x020B02AC alone.</summary>
    public static void StoreRating(byte[] save, int rating) => save[0xAB8 + 0x34] = (byte)rating;
}

/// <summary>What FUN_021607FC reads outside the stats work.</summary>
public interface IBattleCharaInfoWorld
{
    /// <summary>Battle work +0x12C ≠ 0 (player 0's AI object).</summary>
    bool AiObjectBound { get; }
    /// <summary>Battle work +0x16E (the CPU overlay is in use).</summary>
    bool CpuLoaded { get; }
    /// <summary>Player 0's AI object +0xDC + 4·(+0x107).</summary>
    int AiNearestDistance { get; }
    /// <summary>Battle work +0x158.</summary>
    int PlayerCount { get; }
    /// <summary>Battle work +0x4C (the rule work's rank of player 0).</summary>
    int Player0Rank { get; }
    /// <summary>FUN_020784E4(chara +0x1B4, 0x19).</summary>
    bool LowHp25 { get; }
    /// <summary>Deck (battle +0x118 + 4p) +0x56C +0x13.</summary>
    int DeckClass(int player);
    /// <summary>The character's collision +0x158 | +0x160.</summary>
    uint ColDealt { get; }
}
