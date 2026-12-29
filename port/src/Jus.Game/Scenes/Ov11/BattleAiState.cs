using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov11;

/// <summary>
/// <c>chr/ai/ai_param.bin</c> (inside chr/ChrBin.aar; BattleAI_Create 0x02172A60 loads it into AI root +0x24):
/// 0x30-byte personality records, indexed by the player's deck data byte +0x34 (FUN_02070CDC(i) +0x34; 0 in battle
/// kind 5). The ROM file has 89 records.
/// Fields read by the CPU code (record offset): +8 s16 (FUN_021791A4), +0xC/+0xD/+0xF/+0x10 u8 (FUN_02179358 /
/// FUN_021792A0 / FUN_02179228 / FUN_021792FC), +0x11 u8 (FUN_0217920C), +0x12 u8 (FUN_02179278), +0x13 u8 (think:
/// field-object weight), +0x14/+0x15/+0x16 u8 (per-player +0x10A by HP), +0x1C.. u8 per behaviour (FUN_02179130),
/// +0x2E u8 starting difficulty (0x02173024, capped at 7), +0x2F s8 (the result rating 0x021793A8, BattleAiActions).
/// </summary>
public sealed class BattleAiParamFile
{
    public const string Path = "chr/ai/ai_param.bin";
    public const int RecordSize = 0x30;
    private readonly byte[] _data;

    public BattleAiParamFile(byte[] data) => _data = data;

    /// <summary>The whole file (root +0x24), as 0x021793A8 reads it.</summary>
    public byte[] Data => _data;

    public int Count => _data.Length / RecordSize;

    public byte[] Record(int index) => _data.AsSpan(index * RecordSize, RecordSize).ToArray();
}

/// <summary>
/// BattleAIState (BattleAI_State.cpp, 0x68 bytes): BattleAIState_Create 0x02178FF8 copies the personality record
/// (FUN_02179648) to +0..+0x2F and draws the first random word; its task (priority 0x90000, FUN_02179694) counts the
/// 13 cooldowns at +0x3C down and draws a new random word into +0x38 every frame (MT19937, FUN_02031070).
/// +0x34/+0x38.. (the decompiler's +0x34 word array) hold behaviour-disable bits set by FUN_0217329C.
/// </summary>
public sealed class BattleAiState
{
    private readonly byte[] _p;                       // +0x00..+0x2F
    private readonly short[] _cooldown = new short[13];  // +0x3C
    private readonly Mt19937 _rng;
    private readonly BattleAiTables _t;

    /// <summary>+0x34: behaviour-disable bits 0..0x15 (FUN_0217329C; tested by FUN_0217A56C / FUN_0217AB28 /
    /// FUN_02177C00).</summary>
    public uint DisableBits { get; set; }
    /// <summary>+0x38: this frame's random word.</summary>
    public uint Random { get; private set; }

    /// <summary>BattleAIState_Create 0x02178FF8 (FUN_02179648 copy, then one draw).</summary>
    public BattleAiState(byte[] record, Mt19937 rng, BattleAiTables tables)
    {
        _p = record;
        _rng = rng;
        _t = tables;
        Random = rng.Next();
    }

    public byte P(int offset) => _p[offset];
    public short P16(int offset) => (short)(_p[offset] | _p[offset + 1] << 8);
    /// <summary>+0x2E: the starting difficulty (0x02173024 caps it at 7).</summary>
    public byte StartLevel => _p[0x2E];

    /// <summary>FUN_02179694 (task 0x90000).</summary>
    public void Update()
    {
        for (int i = 0; i < 13; i++)
            if (_cooldown[i] != 0) _cooldown[i]--;
        Random = _rng.Next();
    }

    /// <summary>FUN_0217A56C / FUN_0217AB28 / FUN_02177C00: disable bit <paramref name="n"/> set.</summary>
    public bool Disabled(int n) => (DisableBits & (1u << n)) != 0;

    /// <summary>FUN_0217B078 / FUN_0217E3F4 / FUN_0217FE00: random byte ≤ threshold[level] (always true from 8).</summary>
    public bool Chance(int level) => (uint)level >= 8 || (Random & 0xFF) <= _t.RandomThreshold(level);

    /// <summary>FUN_02179130(state, n): behaviour n (≥ 0x1C) is allowed when its cooldown is 0 and the random byte is
    /// ≤ threshold[param +n] (param ≥ 8: always); a refusal starts a 30-frame cooldown.</summary>
    public bool Try(int n)
    {
        if (n < 0x1C) return false;
        if (_cooldown[n - 0x1B] != 0) return false;
        byte k = _p[n];
        bool ok = k >= 8 || (Random & 0xFF) <= _t.RandomThreshold(k);
        if (!ok) _cooldown[n - 0x1B] = 0x1E;
        return ok;
    }

    /// <summary>FUN_021791A4: the highest step (0x02181214, from 7 down) not above param +8 picks a random limit
    /// (0x021812C4); index 0 when none is reached.</summary>
    public bool Check8()
    {
        int idx = 0;
        for (int u = 0; u < 8; u++)
            if (_t.S16(BattleAiTables.Param8Steps + (uint)(7 - u) * 2) <= P16(8)) { idx = 7 - u; break; }
        return (Random & 0xFF) <= _t.U8(BattleAiTables.Param8Limits + (uint)idx);
    }

    /// <summary>FUN_0217920C: (random &amp; 0x3F) &lt; param +0x11.</summary>
    public bool Check11() => (Random & 0x3F) < _p[0x11];

    /// <summary>FUN_02179228: pairs 0x021811F4 from 7 down while param +0xF &lt; threshold; (random &gt;&gt; 1) &amp; 0xFF ≤ value.
    /// (The original has no lower bound; every ROM record is ≥ the first threshold.)</summary>
    public bool CheckF() => ((Random >> 1) & 0xFF) <= _t.U8(Pair(BattleAiTables.PairsF, 7, _p[0xF]) + 1);

    /// <summary>FUN_02179278: min(param +0x12, 0x1F) &lt; (random &gt;&gt; 3) &amp; 0x1F.</summary>
    public bool Check12() => Math.Min((uint)_p[0x12], 0x1Fu) < ((Random >> 3) & 0x1F);

    /// <summary>FUN_021792A0: pairs 0x021811DC (3 down) on param +0xD → threshold index.</summary>
    public bool CheckD() => ((Random >> 1) & 0xFF) <= _t.RandomThreshold(_t.U8(Pair(BattleAiTables.PairsD, 3, _p[0xD]) + 1));

    /// <summary>FUN_021792FC: pairs 0x021811EC (3 down) on param +0x10 → threshold index, random &gt;&gt; 2.</summary>
    public bool Check10() => ((Random >> 2) & 0xFF) <= _t.RandomThreshold(_t.U8(Pair(BattleAiTables.PairsF10, 3, _p[0x10]) + 1));

    /// <summary>FUN_02179358: pairs 0x02181204 (7 down) on param +0xC.</summary>
    public bool CheckC() => ((Random >> 1) & 0xFF) <= _t.U8(Pair(BattleAiTables.PairsC, 7, _p[0xC]) + 1);

    private uint Pair(uint table, int top, byte v)
    {
        int u = top;
        while (u > 0 && v < _t.U8(table + (uint)u * 2)) u--;
        return table + (uint)u * 2;
    }
}
