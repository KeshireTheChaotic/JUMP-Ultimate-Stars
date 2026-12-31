using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// MissionData.cpp (main): <c>MissionData::MissionData_Create(kind)</c> 0x02075298 (0x10-byte object): +0xC kind,
/// kind 0 loads <c>jgalaxy/mission.bin</c>, kind 1 <c>jgalaxy/battle.bin</c> (FUN_02070B30, from the mounted
/// archives); +8 = the u32 record count at file +0, +4 = the records at file +4 (0xA4 bytes each). Destroyed by
/// FUN_0207535C. Users: JGalaxyStageInfo (ov01 0x0214D3D4) and JArena's JAMissionTry (ov01 0x02152680, MissionData at
/// work +0x140), both through <see cref="BattleMission.Apply"/> (FUN_0207538C).
///
/// Record fields read by FUN_0207538C (the others, +0x00..+0x6F and +0x7B/+0x7D..+0x7F, are not read there):
/// +0x70 u32 rule argument (→ 0x020AFEA8), +0x75 stage id, +0x76 rule selector (0x020AFEA0, row of bin/rulemess.bin),
/// +0x77 s8 player deck (Deck.aar folder 3; −1 = the player's own), +0x78 s8 (0x020AFEA4: item symbol number for
/// BattleMapLoadItem 0x021644C4, marker argument, tutorial), +0x79 CPU count, +0x7A u16 time, +0x7C flags (1 items
/// 0x020AFEBB, 2 gimmicks 0x020AFEBC, 4 teams 0x020AFEBD), +0x80 three 12-byte CPU entries
/// {u16 deck index (low byte used), u16 personality (low byte → player record +0x34), u32 AI mode, s8 present (−1 =
/// none), u8 team}.
/// </summary>
public sealed class MissionDataFile
{
    public const int RecordSize = 0xA4;
    private readonly byte[] _data;

    public MissionDataFile(int kind, byte[] file)
    {
        Kind = kind;
        _data = file;
        Count = BinaryPrimitives.ReadInt32LittleEndian(file);
    }

    /// <summary>MissionData_Create(kind) with the archive that holds jgalaxy/*.bin mounted on <paramref name="res"/>.</summary>
    public static MissionDataFile Load(ResourceManager res, int kind) =>
        new(kind, res.Read(kind == 0 ? "jgalaxy/mission.bin" : "jgalaxy/battle.bin"));

    /// <summary>+0xC.</summary>
    public int Kind { get; }
    /// <summary>+8.</summary>
    public int Count { get; }

    /// <summary>+4 + index·0xA4 (FUN_0207538C does not check the index).</summary>
    public ReadOnlySpan<byte> Record(int index)
    {
        int o = 4 + index * RecordSize;
        if (index < 0 || o + RecordSize > _data.Length) throw new InvalidDataException($"mission-data record {index} outside the file");
        return _data.AsSpan(o, RecordSize);
    }
}

/// <summary>RuleData.cpp (ov01): <c>RuleData::RuleData_Create</c> 0x021643A4 loads <c>bin/rulemess.bin</c>
/// (FUN_02033410); 0x10-byte rows indexed by the rule selector 0x020AFEA0 (three message offsets, then a u32 time
/// kind). FUN_0216446C(data, rule) = row +0xC. Freed by FUN_0216442C.</summary>
public sealed class RuleMessData(byte[] file)
{
    public static RuleMessData Load(ResourceManager res) => new(res.Read("bin/rulemess.bin"));

    /// <summary>FUN_0216446C: the time kind of rule row <paramref name="rule"/> (1 = the mission time is in seconds).</summary>
    public int TimeKind(int rule) => BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(rule * 0x10 + 0xC));
}

/// <summary>The story/mission battle setup.</summary>
public static class BattleMission
{
    /// <summary>
    /// FUN_0207538C(missionData, index) (read from the assembly): fills the battle setup block 0x020AFE90 and stage work
    /// from mission-data record <paramref name="index"/>.
    /// <list type="bullet">
    /// <item>0x020AFEDC (stage +0) = index for kind 0 (mission.bin), else 0xFF.</item>
    /// <item>+0xC stage = u8 +0x75; +0x10 rule selector = u8 +0x76; +0x18 = u32 +0x70; +0x14 = s8 +0x78.</item>
    /// <item>+0x1C time: rulemess row (+0x76) time kind 1 → u16 +0x7A · 0x3C, else (u16 +0x7A + 1) · 0x90 − 1.</item>
    /// <item>+0x2B/+0x2C/+0x2D = flags +0x7C bits 1/2/4; +0x2E = 0; +0 count = +0x79 + 1; +8 local = 0.</item>
    /// <item>s8 +0x77 ≠ −1: +0x20[0] = 3, stage +2 = it, +0x24[local] = it and FUN_020708E4(local, 3, it) (the battle
    /// deck copy from Deck.aar folder 3); else +0x20[0] = 0, stage +2 = −1, +0x24[local] = 0. (The source byte is
    /// written at +0x20 + 0, the index at +0x24 + local, as in the original.)</item>
    /// <item>+0x33 = +0x79; for each CPU i = 1..+0x79 whose entry (+0x80 + (i−1)·0xC) +8 ≠ −1: +0x34 + i (0x020AFEC4)
    /// = 3, +0x32 |= 1 &lt;&lt; i, +0x20 + i = 4 (Deck.aar folder 4), +0x24 + i = entry +0 low byte, +0x3C + 4i
    /// (0x020AFECC) = entry u32 +4, +0x2E + i (team) = entry +9, player record i (FUN_02070CDC) +0x34 = entry +2 low byte.
    /// The CPU decks themselves are copied later by the scene 12 create wrapper (0x0207069C).</item>
    /// </list>
    /// </summary>
    public static void Apply(JusGame game, MissionDataFile data, int index, RuleMessData rules)
    {
        var r = data.Record(index);
        var g = game.Globals;
        var b = g.Battle.Raw;
        var st = g.Stage.Raw;
        st[0] = data.Kind == 0 ? (byte)index : (byte)0xFF;
        I32(b, 0x0C, r[0x75]);
        I32(b, 0x10, r[0x76]);
        I32(b, 0x18, BinaryPrimitives.ReadInt32LittleEndian(r[0x70..]));
        I32(b, 0x14, (sbyte)r[0x78]);
        int t = BinaryPrimitives.ReadUInt16LittleEndian(r[0x7A..]);
        I32(b, 0x1C, rules.TimeKind(r[0x76]) == 1 ? t * 0x3C : (t + 1) * 0x90 - 1);
        b[0x2B] = (byte)((r[0x7C] & 1) != 0 ? 1 : 0);
        b[0x2C] = (byte)((r[0x7C] & 2) != 0 ? 1 : 0);
        b[0x2D] = (byte)((r[0x7C] & 4) != 0 ? 1 : 0);
        b[0x2E] = 0;
        I32(b, 0x00, r[0x79] + 1);
        I32(b, 0x08, 0);
        int deck = (sbyte)r[0x77];
        int local = g.Battle.I32(8);
        if (deck != -1)
        {
            b[0x20] = 3;
            st[2] = (byte)deck;
            b[0x24 + local] = (byte)deck;
            BattleSetup.FillCopy(game, local, 3, deck);
        }
        else
        {
            b[0x20] = 0;
            st[2] = 0xFF;
            b[0x24 + local] = 0;
        }
        b[0x33] = r[0x79];
        for (int i = 1; i < r[0x79] + 1; i++)
        {
            var e = r.Slice(0x80 + (i - 1) * 0xC, 0xC);
            if ((sbyte)e[8] == -1) continue;
            b[0x34 + i] = 3;
            b[0x32] |= (byte)(1 << i);
            b[0x20 + i] = 4;
            b[0x24 + i] = e[0];
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x3C + 4 * i), BinaryPrimitives.ReadUInt32LittleEndian(e[4..]));
            b[0x2E + i] = e[9];
            g.PlayerRecords.Of(i)[0x34] = e[2];
        }
    }

    /// <summary>The stage-work part of JGalaxyStageInfo's confirm (ov01 0x0214D3D4) after FUN_0207538C(data, mission +8),
    /// for the J Galaxy mission record <paramref name="m"/> (0x88 bytes of jgalaxy.bin): stage +5 (0x020AFEE1) = s8 +7
    /// unless −1 or progress flag 0x20 (0x020B0B90) is set; stage +6 = 1 when +0xC bit 0; stage +0x4B (0x020AFF27) = +0xB;
    /// stage +0x4D + i (0x020AFF29) = low byte of u16 +0x10 + i·0x14 for every i &lt; +0xB; when the mission is not cleared
    /// (save +0x3DCC bit 0): stage +3 = s8 +5 and stage +4 = s8 +6 unless −1. Returns +0xC bit 3 (scene work +0x3C,
    /// the exit-code choice). Not here: SE 0x78/0, 0x021B65CC and the fade 0x0214D318.</summary>
    public static bool ApplyJGalaxyConfirm(GameGlobals g, ReadOnlySpan<byte> m, int missionId)
    {
        var st = g.Stage.Raw;
        if ((sbyte)m[7] != -1 && (g.Save.ProgressFlags & 0x20) == 0) st[5] = m[7];
        if ((m[0x0C] & 1) != 0) st[6] = 1;
        st[0x4B] = m[0x0B];
        for (int i = 0; i < m[0x0B]; i++) st[0x4D + i] = m[0x10 + i * 0x14];
        if (!g.Save.MissionCleared(missionId))
        {
            if ((sbyte)m[5] != -1) st[3] = m[5];
            if ((sbyte)m[6] != -1) st[4] = m[6];
        }
        return (m[0x0C] & 8) != 0;
    }

    /// <summary>Scene 12's exit bookkeeping FUN_020727C8 (Thumb, not a function in the export; read from the bytes): the
    /// current save record (FUN_02072A60) +6 u16 battle count + 1 while below 0x270F (above it is set back to 0x270F),
    /// then 0x020B02AC = 1 and FUN_02073114(0x740E + record·0x28, 2).</summary>
    public static void CountBattle(SaveWork save) => CountInRecord(save, 6);

    /// <summary>0x020726D8 (Thumb, not a function in the export; read from the bytes): group battles played, the current save
    /// record's +2, counted like <see cref="CountBattle"/>; the new value also goes to the own player record +0x38
    /// (0x020B0DA8), which the other machines get. That copy is not marked dirty by itself.</summary>
    public static void CountGroupBattle(SaveWork save) => CountInRecord(save, 2, 0xAB8 + 0x38);

    /// <summary>0x02072750 (Thumb, as above): group battles won, the current save record's +4, copied to the own player
    /// record +0x3A (0x020B0DAA).</summary>
    public static void CountGroupWin(SaveWork save) => CountInRecord(save, 4, 0xAB8 + 0x3A);

    private static void CountInRecord(SaveWork save, int field, int copyAt = -1)
    {
        var d = save.Image.Data;
        int o = SaveImage.RecordsOffset + save.Image.Record * SaveImage.RecordSize + field;
        int v = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o));
        if (v < 0x270F)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(o), (ushort)(v + 1));
            if (copyAt >= 0) BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(copyAt), (ushort)(v + 1));
            save.AutoSaveRequested = true;
            save.Dirty.Add((o, 2));
        }
        else if (v > 0x270F) BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(o), 0x270F);
    }

    /// <summary>0x02071324 (Thumb, as above): the stage is no longer "new" (image +0x9E4).</summary>
    public static void ClearNewStage(SaveWork save, int stage) => save.ClearBit(stage, 0x9E4);

    /// <summary>The deck used is no longer "new", by its kind: 1 = 0x02071958 (image +0x9F8), 7 = 0x02071A94 (+0xA0C, only
    /// indices below 0x32), 8 = 0x020719F4 (+0xA18, only indices below 0x14). Other kinds have no mark.</summary>
    public static void ClearNewDeck(SaveWork save, int kind, int index)
    {
        switch (kind)
        {
            case 1: save.ClearBit(index, 0x9F8); break;
            case 7: if (index < 0x32) save.ClearBit(index, 0xA0C); break;
            case 8: if (index < 0x14) save.ClearBit(index, 0xA18); break;
        }
    }

    /// <summary>Scene 12's exit bookkeeping FUN_02071818(n) (Thumb, read from the bytes), called with stage +0 when a
    /// mission.bin mission was cleared (stage +8 ≠ 0): unless already set, sets bit n of save +0xA80 (0x020B0D38) and of
    /// +0xA88 (0x020B0D40), 0x020B02AC = 1, dirty (+0xA80 + (n &gt;&gt; 5)·4, 4) and (+0xA88 + (n &gt;&gt; 5)·4, 4).</summary>
    public static void MarkMissionDataCleared(SaveWork save, int n)
    {
        var d = save.Image.Data;
        int w = (n >> 5) * 4;
        uint bit = 1u << (n & 0x1F);
        uint a = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(0xA80 + w));
        if ((a & bit) != 0) return;
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0xA80 + w), a | bit);
        uint c = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(0xA88 + w));
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0xA88 + w), c | bit);
        save.AutoSaveRequested = true;
        save.Dirty.Add((0xA80 + w, 4));
        save.Dirty.Add((0xA88 + w, 4));
    }

    private static void I32(byte[] b, int o, int v) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(o), v);
}

/// <summary>One koma of player 0's deck list (deck object +0x558), as the clear conditions read it.</summary>
/// <param name="Kind">+0x40: 0 battle, 1 support, 2 help.</param>
/// <param name="Hp">+0x18 (s16).</param>
/// <param name="MaxHp">+0x16 (s16).</param>
/// <param name="Class">+0x13.</param>
/// <param name="Type">The koma data (+0x34) +8 (s8).</param>
public readonly record struct MissionKoma(int Kind, int Hp, int MaxHp, int Class, int Type);

/// <summary>What the clear conditions read from the battle besides the rule work (<see cref="BattleRules"/>).</summary>
public interface IMissionClearWorld
{
    /// <summary>Chara 0 +0x1A4 (BattleCharaInfo, Battle_CharaInfoCreate 0x0215FFE0) ≠ 0; FUN_02160A48 does nothing
    /// without it.</summary>
    bool HasCharaInfo { get; }
    /// <summary>BattleCharaInfo +0x6E + 2·id (u16), counted up (saturating at 0xFFFF) by FUN_0215D82C / FUN_0215AED0 /
    /// FUN_02157908 / FUN_0215A660 with the ids: 1 walk (0x0215D760), 2 (0x0215DBA4), 3 (0x0215E2DC), 4 (0x0215EAEC),
    /// 5 (0x0215AF34), 6 (0x0215C488), 7 self-KO (0x0215CA44), 0xB/0x16/0x17 (0x02159EF8), 0xD–0x10 (KO handler
    /// 0x0215CE28), 0x18 (0x02157958), 0x19/0x1A (0x0215A978), 0x1B/0x1C (0x021574CC).</summary>
    int CharaInfoCounter(int id);
    /// <summary>Port flag: the counters above are kept (true in the battle since BattleCharaInfo.cs; a test world may
    /// clear it).</summary>
    bool CharaInfoCountersKept { get; }
    /// <summary>Player 0's deck (battle work +0x118) current koma +0x56C: (+0x18 HP, +0x16 max HP), s16.</summary>
    (int Hp, int MaxHp) CurrentKomaHp { get; }
    /// <summary>Player 0's deck list +0x558, in list order.</summary>
    IReadOnlyList<MissionKoma> DeckKoma { get; }
    /// <summary>Deck +0x5DD / +0x5E0 / +0x5E1 / +0x5E2 (s8), set by FUN_02077610: entries in the list, and battle /
    /// support / help koma among them.</summary>
    int DeckCount { get; }
    int DeckBattleCount { get; }
    int DeckSupportCount { get; }
    int DeckHelpCount { get; }
    /// <summary>Deck +0x5CC (level limit, FUN_02077610) and +0x5CD (gauge level).</summary>
    int GaugeLevelMax { get; }
    int GaugeLevel { get; }
}

/// <summary>
/// The mission objective check FUN_02160A48(charaInfo) (ov06), called by FUN_0215041C when a mission rule clears
/// (<see cref="BattleRules"/>, <c>IBattleRuleWorld.MissionClearCheck</c>): <c>bin/clear.bin</c> (FUN_02033410) holds
/// 4-byte conditions {u8 kind, u8 param, u16 value}; stage +0x4C (0x020AFF28) = 0, then for each objective i &lt; stage
/// +0x4B (s8) not yet cleared in save +0x3DCC + current mission (0x020B4114) bit i, condition clear.bin[stage +0x4D + i]
/// is tested with handler table ov06 0x02172290[kind] and a pass sets bit i of +0x4C (which JGalaxyResult 0x0214E380
/// reads). The file is loaded once here instead of per call (same contents).
/// </summary>
public sealed class MissionClearCheck(byte[] clearBin)
{
    public static MissionClearCheck Load(ResourceManager res) => new(res.Read("bin/clear.bin"));

    /// <summary>FUN_02160A48. <paramref name="playerCount"/> = battle work +0x158.</summary>
    public void Run(GameGlobals g, BattleRules rules, int playerCount, IMissionClearWorld world)
    {
        if (!world.HasCharaInfo) return;
        var st = g.Stage.Raw;
        st[0x4C] = 0;
        int count = (sbyte)st[0x4B];
        byte done = g.Save.Image.Data[0x3DCC + g.Save.CurrentMission];
        for (int i = 0; i < count; i++)
        {
            if ((done & (1 << i)) != 0) continue;
            int o = st[0x4D + i] * 4;
            if (Test(clearBin[o], clearBin[o + 1], BinaryPrimitives.ReadUInt16LittleEndian(clearBin.AsSpan(o + 2)), rules, playerCount, world))
                st[0x4C] |= (byte)(1 << i);
        }
    }

    /// <summary>One condition through the table 0x02172290 (32 handlers).</summary>
    public static bool Test(int kind, int param, int v, BattleRules r, int n, IMissionClearWorld w)
    {
        switch (kind)
        {
            case 0: return true;                                                        // 0x02160B38
            // kinds 1–3 read the BattleCharaInfo counters (BattleCharaInfo.cs); a world that does not keep them
            // (CharaInfoCountersKept false) leaves the objective uncleared
            case 1: return w.CharaInfoCountersKept && v <= (ushort)w.CharaInfoCounter(param);   // 0x02160B40
            case 2: return w.CharaInfoCountersKept && (ushort)w.CharaInfoCounter(param) <= v;   // 0x02160B60
            case 3: return w.CharaInfoCountersKept && (short)w.CharaInfoCounter(param) == 0;    // 0x02160B80
            case 4: return v <= HpPercent(w.CurrentKomaHp);                             // 0x02160B9C
            case 5: return HpPercent(w.CurrentKomaHp) <= v;                             // 0x02160BE0
            case 6: return AllKomaHp(w, v, true);                                       // 0x02160C24 → FUN_02078B24(deck, v, 1)
            case 7: return AllKomaHp(w, v, false);                                      // 0x02160C48 → FUN_02078B24(deck, v, 0)
            case 8: return r.ElapsedUnits <= v;                                         // 0x02160C6C (FUN_0214F8C4)
            case 9:                                                                     // 0x02160D00 → FUN_02078BA8
                {
                    if (w.DeckKoma.Count == 0) return false;
                    foreach (var k in w.DeckKoma) if (k.Kind == 0 && k.Class != v) return false;
                    return true;
                }
            case 10:                                                                    // 0x02160D20 → FUN_02078BEC
                {
                    if (w.DeckKoma.Count == 0) return false;
                    foreach (var k in w.DeckKoma) if (k.Kind == 0 && k.Type + 1 == v) return false;
                    return true;
                }
            case 11: return v <= w.DeckCount;                                           // 0x02160D40
            case 12: return w.DeckCount <= v;                                           // 0x02160D6C
            case 13: return v == w.DeckBattleCount;                                     // 0x02160D98
            case 14: return v == w.DeckSupportCount;                                    // 0x02160DC4
            case 15: return v == w.DeckHelpCount;                                       // 0x02160DF0
            case 16: return v <= r.Score[0] - MaxOtherScore(r, n);                      // 0x02160E1C
            case 17: return MaxOtherScore(r, n) < v;                                    // 0x02160E78
            case 18: return v <= r.Score[0];                                            // 0x02160ECC
            case 19:                                                                    // 0x02160EF0
                for (int i = 1; i < n; i++) if (r.Stat6C[i] != 0) return false;
                return true;
            case 20:                                                                    // 0x02160F34
                {
                    int s = 0;
                    for (int i = 1; i < n; i++) s += r.Stat9C[i];
                    return v <= s;
                }
            case 21:                                                                    // 0x02160F80
                for (int i = 1; i < n; i++) if (r.Stat9C[i] < v) return false;
                return true;
            case 22: return v <= r.Stat9C[1];                                           // 0x02160FC8 (+0xA0)
            case 23: return v <= r.Stat9C[2];                                           // 0x02160FEC (+0xA4)
            case 24: return v <= r.Stat9C[3];                                           // 0x02161010 (+0xA8)
            case 25: return w.GaugeLevelMax == w.GaugeLevel;                            // 0x02161034
            case 26: return -r.ScoreB[0] <= v;                                          // 0x02161060 (asm: rsb, cmp, movle)
            case 27: return (byte)r.Target <= r.Score[0];                               // 0x02161088
            case 28: return r.LostTop[0] == 0;                                          // 0x021610AC
            case 29: return r.ElapsedFrames <= v * 0x3C;                                // 0x02160C98 (FUN_0214F8F8)
            case 30: return v * 0x3C <= r.ElapsedFrames;                                // 0x02160CCC
            case 31: return true;                                                       // 0x021610CC
        }
        throw new InvalidDataException($"clear.bin condition kind {kind} is outside the handler table 0x02172290");
    }

    /// <summary>(HP·100) / max HP with the signed divide FUN_0200D12C (toward zero).</summary>
    private static int HpPercent((int Hp, int MaxHp) h) => h.Hp * 100 / h.MaxHp;

    /// <summary>FUN_02078B24(deck, v, atLeast): false for an empty list; every battle koma's HP percentage must be ≥ v
    /// (atLeast) or ≤ v.</summary>
    private static bool AllKomaHp(IMissionClearWorld w, int v, bool atLeast)
    {
        if (w.DeckKoma.Count == 0) return false;
        foreach (var k in w.DeckKoma)
        {
            if (k.Kind != 0) continue;
            int p = k.Hp * 100 / k.MaxHp;
            if (atLeast ? p < v : v < p) return false;
        }
        return true;
    }

    /// <summary>The maximum of rule +0x1C over players 1..n−1, starting at −9999 (0x02160E1C / 0x02160E78).</summary>
    private static int MaxOtherScore(BattleRules r, int n)
    {
        int m = -9999;
        for (int i = 1; i < n; i++) if (m <= r.Score[i]) m = r.Score[i];
        return m;
    }
}
