using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The status data: <c>bin/state.bin</c> (Battle_CharaParamCreate ov06 0x021614B0: DAT_02172984[0] = the file, [1] = its
/// data, read from offset 0 like exadd.bin) — 8 bytes per status id (FUN_02158ED0 indexes data + id·8): +0 u16 flags
/// (0x10 = slot 1, else slot 0, FUN_02158ED0; 0x20 = the input shortens it, FUN_02158B20 / 0x0215922C), +2 u16 duration
/// in frames (0 = applied once), +4 s16 value (the heal / gauge handlers), +6 not read by the status code.
/// And the ov06 tables (JUS tables): the row table 0x02171168 (8 bytes per id: +0 handler, +4 s8 SE 0x7A/n, +5 s8
/// icon motion 0x2FD000 + n, +6 s8 effect index into 0x02171128 (u32 effect ids), −1 = none) and the note-command
/// map 0x0217215C (FUN_02157A44 command 10: status = byte[arg]).
/// </summary>
public sealed class BattleStatusTables
{
    public const uint EffectIdsAddress = 0x02171128, RowsAddress = 0x02171168, NoteMapAddress = 0x0217215C;
    public const int RowCount = 0x2A, NoteMapLength = 0x1C;

    private readonly byte[] _state, _rows, _noteMap;
    private readonly uint[] _effects;

    public BattleStatusTables(byte[] stateBin, byte[] effectIds, byte[] rows, byte[] noteMap)
    {
        _state = stateBin;
        _effects = [.. Enumerable.Range(0, effectIds.Length / 4).Select(i => BinaryPrimitives.ReadUInt32LittleEndian(effectIds.AsSpan(i * 4)))];
        _rows = rows;
        _noteMap = noteMap;
    }

    /// <summary>state.bin from the assets and the ov06 rows from the JUS tables (null when either is missing).</summary>
    public static BattleStatusTables? Load(IAssetSource assets, JusTables? tables)
    {
        if (tables is null) return null;
        try
        {
            return new BattleStatusTables(assets.Read("bin/state.bin"), tables.ReadRange(EffectIdsAddress, 0x40),
                tables.ReadRange(RowsAddress, RowCount * 8), tables.ReadRange(NoteMapAddress, NoteMapLength));
        }
        catch (Exception e) when (e is FileNotFoundException or KeyNotFoundException) { return null; }
    }

    public int Count => _state.Length / 8;
    public ushort Flags(int id) => BinaryPrimitives.ReadUInt16LittleEndian(_state.AsSpan(id * 8));
    public ushort Duration(int id) => BinaryPrimitives.ReadUInt16LittleEndian(_state.AsSpan(id * 8 + 2));
    public short Value(int id) => BinaryPrimitives.ReadInt16LittleEndian(_state.AsSpan(id * 8 + 4));

    /// <summary>0x02171168 + id·8: the handler's address (the port dispatches on it).</summary>
    public uint Handler(int id) => BinaryPrimitives.ReadUInt32LittleEndian(_rows.AsSpan(id * 8));
    public sbyte Se(int id) => (sbyte)_rows[id * 8 + 4];
    public sbyte IconMotion(int id) => (sbyte)_rows[id * 8 + 5];
    public sbyte EffectIndex(int id) => (sbyte)_rows[id * 8 + 6];
    public uint EffectId(int index) => _effects[index];
    /// <summary>0x0217215C[arg] (FUN_02157A44 command 10 / the support callback 0x0215807C).</summary>
    public int NoteStatus(int arg) => (uint)arg < (uint)_noteMap.Length ? _noteMap[arg] : 0;
}

/// <summary>One status slot (chara +0x7C + slot·0x18): +0 handler (0x02159258 = nothing), +4 the status data (state.bin
/// entry, kept as its id), +8 the icon widget (not ported), +0xC id, +0xE timer, +0x10 handler counter, +0x12 the
/// doom attacker (0xFFFF from FUN_021586D0), +0x14 "first run", +0x15 "accepted".</summary>
public sealed class BattleStatusSlot
{
    public const uint NoHandler = 0x02159258;
    public uint Handler = NoHandler;
    public int Data = -1;
    public int IconMotion { get; internal set; } = -1;
    public int IconGeneration { get; internal set; }
    /// <summary>How often the slot was cleared (0x0215911C hides the icon, which takes it out of the draw list).</summary>
    public int IconClears { get; internal set; }
    public short Id;
    public ushort Timer;
    public short Counter10;
    public short Attacker12 = -1;
    public bool First14, Accepted15;
}

/// <summary>What the status code reaches in the battle work (battle 0x02172960).</summary>
public interface IBattleStatusWorld
{
    /// <summary>Battle work +0x16D: set by the hit-stop start FUN_0214E22C, cleared when the hit-stop ends.</summary>
    bool HitStopPending { get; }
    /// <summary>FUN_0214E22C(frames, player).</summary>
    void StartHitStop(int frames, int player);
    /// <summary>Battle work +0x4C + 4·player = rules +0x4C, the player's rank (0 = first).</summary>
    int Rank(int player);
    /// <summary>The local player's character (battle work +0xDC + 4·(+0x15C)).</summary>
    BattleCharacter? LocalChara { get; }
    /// <summary>FUN_02087724() == 2: this machine only watches a group's battle.</summary>
    bool Watching => false;
    /// <summary>FUN_02031070 on the battle generator.</summary>
    uint Random();
    /// <summary>FUN_0206C7FC(id, x, y, 0).</summary>
    void Effect(uint id, int x, int y);
    /// <summary>FUN_0214E2BC / FUN_0214E2D8 / FUN_0214E2F4: battle work +0x14C |= bits, &amp;= ~bits, +0x150 = value; then
    /// FUN_0214E284 writes (+0x14C &amp; +0x150) | 0x800 into both displays' +0x4C (the drawn object groups).</summary>
    void ObjectGroups(uint or14C, uint clear14C, uint? set150);
    /// <summary>FUN_0214E330(top display, mask, level) (the brightness blend; FUN_0214E35C passes mask 0xE).</summary>
    void DisplayBrightness(int mask, int level);
    /// <summary>FUN_0214DA28(top display, first, second) (the alpha blend).</summary>
    void DisplayAlpha(int first, int second);
    /// <summary>Battle work +0x158: the player count.</summary>
    int PlayerCount => 0;
    /// <summary>Player <paramref name="player"/>'s chara +0xB4 (battle work +0xDC + 4·player; see
    /// <see cref="BattleFighterLink.Value0B4"/>).</summary>
    uint Chara0B4(int player) => 0;
    /// <summary>The chara +0xB0 widget of FUN_021586D0: an 'SP01' widget (FUN_02159A30 → FUN_020329D4) under the top
    /// display's root (display 0x0203B404 +0x88 +4, no re-parent), node position (0x80000, 0x60000) = screen (128, 96)
    /// with FUN_0214F1CC(+0x50, 1), DrawPrio 0x80000 (FUN_021512BC), group 0x800, hidden and paused; bound here to motion
    /// <paramref name="id"/> from the mounted motion sets (FUN_02023894). Null when no known set has the id.</summary>
    BattleEffect? StatusPicture(uint id) => null;
}
