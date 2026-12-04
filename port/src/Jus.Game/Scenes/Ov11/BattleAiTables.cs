using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov11;

/// <summary>
/// The overlay-11 (BattleAI.cpp, loaded at slot 2 0x02172A60) data tables the CPU code reads. They are JUS game data,
/// exported by <c>JusTablesExport</c> as the raw ranges "021810A8" (0x578 bytes), "0218190C" (0x20) and "02181970"
/// (0x10) and read back through <see cref="JusTables.ReadRange"/>. Each accessor names its reader.
/// </summary>
public sealed class BattleAiTables
{
    private readonly byte[] _a;      // 0x021810A8..0x02181620
    private readonly byte[] _rand;   // 0x0218190C
    private readonly byte[] _lvl;    // 0x02181970
    private const uint BaseA = 0x021810A8;

    public BattleAiTables(Func<uint, int, byte[]> read)
    {
        _a = read(BaseA, 0x578);
        _rand = read(0x0218190C, 0x20);
        _lvl = read(0x02181970, 0x10);
        try { _moveNames = read(0x02181834, 0x30); } catch (KeyNotFoundException) { _moveNames = null; }   // older data
        try { _statusScore = read(0x0218161C, 0x80); } catch (KeyNotFoundException) { _statusScore = null; }
    }

    private readonly byte[]? _statusScore;   // 0x0218161C
    /// <summary>0x0218161C: s16 by status slot-1 id (chara +0xA0), state 7 sub-state 3 0x02180D9C (0 in older data or
    /// past the exported 0x40 entries).</summary>
    public short StatusScore(int id) => _statusScore is { } b && id >= 0 && id * 2 + 2 <= b.Length
        ? BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(id * 2)) : (short)0;

    private readonly byte[]? _moveNames;   // 0x02181834..0x02181863

    /// <summary>0x021811C8 / 0x021811D0: 8 × u8 class index for the move-file letters (FUN_02177060).</summary>
    public const uint MoveSpeedClass = 0x021811C8, MoveHeightClass = 0x021811D0;

    /// <summary>The letter string 0x02181858[i] ("f"/"n"/"s") / 0x0218184C[i] ("h"/"m"/"l"); null when not exported.</summary>
    public string? MoveLetterA(int i) => MoveLetter(0x02181858, i);
    public string? MoveLetterB(int i) => MoveLetter(0x0218184C, i);

    private string? MoveLetter(uint table, int i)
    {
        if (_moveNames is null || i < 0 || i > 2) return null;
        uint p = BinaryPrimitives.ReadUInt32LittleEndian(_moveNames.AsSpan((int)(table - 0x02181834 + i * 4)));
        if (p < 0x02181834 || p >= 0x02181864) return null;
        int o = (int)(p - 0x02181834), e = Array.IndexOf(_moveNames, (byte)0, o);
        return System.Text.Encoding.ASCII.GetString(_moveNames, o, (e < 0 ? _moveNames.Length : e) - o);
    }

    public static BattleAiTables From(JusTables tables) => new(tables.ReadRange);

    public sbyte S8(uint address) => (sbyte)_a[address - BaseA];
    public byte U8(uint address) => _a[address - BaseA];
    public short S16(uint address) => BinaryPrimitives.ReadInt16LittleEndian(_a.AsSpan((int)(address - BaseA)));

    /// <summary>0x0218190C: 8 × u32 thresholds compared with the state's random byte (FUN_0217B078, FUN_0217E3F4,
    /// FUN_0217FE00, FUN_02179130, FUN_021792A0, FUN_021792FC).</summary>
    public uint RandomThreshold(int i) => BinaryPrimitives.ReadUInt32LittleEndian(_rand.AsSpan(i * 4));

    /// <summary>0x02181970: 8 × s16 by difficulty (+0x104), think weight for status +0x88 (FUN_021796E0).</summary>
    public short LevelWeight(int level) => BinaryPrimitives.ReadInt16LittleEndian(_lvl.AsSpan(level * 2));

    /// <summary>0x021810A8: s8 list (−1 ends) of character states in which FUN_02173318 reports "busy".</summary>
    public const uint BusyStates = 0x021810A8;
    /// <summary>0x021810EC: s8 list (−1 ends) scanned by FUN_0217335C (states 9/10/11 skipped when asked).</summary>
    public const uint HurtStates = 0x021810EC;
    /// <summary>0x021810C0: s32 list (−1 ends) of battle rule ids (battle work +8) that use the rank table +0x4C.</summary>
    public const uint RankedRules = 0x021810C0;
    /// <summary>0x021810B0: s8 [koma type][3] weights for the opponent-type count (FUN_02173410).</summary>
    public const uint TypeWeights = 0x021810B0;
    /// <summary>0x02181100: s8 attack number → attack record index in chr/ai/&lt;name&gt;.bin (FUN_021733B4).</summary>
    public const uint AttackRecordIndex = 0x02181100;
    /// <summary>0x021811DC / 0x021811EC / 0x021811F4 / 0x02181204: {u8 threshold, u8 value} pairs (FUN_021792A0 /
    /// FUN_021792FC / FUN_02179228 / FUN_02179358).</summary>
    public const uint PairsD = 0x021811DC, PairsF10 = 0x021811EC, PairsF = 0x021811F4, PairsC = 0x02181204;
    /// <summary>0x02181214: 8 × s16 thresholds on param +8 (FUN_021791A4).</summary>
    public const uint Param8Steps = 0x02181214;
    /// <summary>0x021812C4: 8 × u8 random limits (FUN_021791A4).</summary>
    public const uint Param8Limits = 0x021812C4;
    /// <summary>0x021812CC: 8 × u8 HP-ratio limits by difficulty (FUN_021796E0).</summary>
    public const uint HpLimitByLevel = 0x021812CC;
    /// <summary>0x021812D4: s8 list (−1 ends) read with stride 1 by FUN_021796E0 (value at +2 from the match).</summary>
    public const uint ItemList1 = 0x021812D4;
    /// <summary>0x021812E0: {s8 type, s8 weight} pairs (−1 ends), FUN_021796E0.</summary>
    public const uint ItemList2 = 0x021812E0;
    /// <summary>0x02181324: s16 per status id (chara +0x88), FUN_021796E0.</summary>
    public const uint StatusWeightA = 0x02181324;
    /// <summary>0x02181378: s16 per status id (chara +0x88 / +0xA0) of opponents, FUN_021796E0.</summary>
    public const uint StatusWeightB = 0x02181378;
    /// <summary>0x0218140C / 0x02181422: s8 lists (−1 ends): attack number / state flag bit (FUN_0217AAD4).</summary>
    public const uint DisabledAttack = 0x0218140C, DisabledAttackFlag = 0x02181422;
    /// <summary>0x021814D8: s8 list (−1 ends) of field-object categories (FUN_0217F244).</summary>
    public const uint FieldCategories = 0x021814D8;
    /// <summary>0x021814DC: s16 per type for category 2; 0x02181540: {s16 type, s16 weight} (−1 ends), FUN_0217F8A4.</summary>
    public const uint FieldWeight2 = 0x021814DC, FieldWeights = 0x02181540;
    /// <summary>0x021814F0: 8 rows × 10 s8 (−1 ends each row) of field-object types (FUN_0217F244).</summary>
    public const uint FieldTypeRows = 0x021814F0;
}
