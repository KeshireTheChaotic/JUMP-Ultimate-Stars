using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// The data tables Database reads (all DSCP-packed, u32 entry count first; a string field is an s32 offset relative to
/// the field itself):
/// - PieceData (DatabasePiece, PieceData_Create 0x0216D284, <c>bin/piece.bin</c>): 0x60-byte records; count
///   FUN_0216D358, name +0 FUN_0216D360, string n at +4 + 4n FUN_0216D37C (n 0..3 the title lines, 4.. the story
///   lines), +0x5C s16 line count FUN_0216D3B4, +0x5E s16 series FUN_0216D3A0.
/// - DemoData (DemoData_Create 0x0216D3C8, <c>bin/demo.bin</c>): 0x14-byte records; count FUN_0216D49C, name +0
///   FUN_0216D4A4, string n at +4 + 4n FUN_0216D4C0, +0x10 s8 demo id FUN_0216D4F8, +0x11 s8 series FUN_0216D4E4.
/// - BgmData (main, <c>bin/bgm.bin</c>): 0x18-byte records; count FUN_02075870, name +0 FUN_02075878, string n at
///   +4 + 4n FUN_02075894, +0x10 u16 load id FUN_020758CC, +0x12 u16 sequence FUN_020758E0, +0x14 s8 series
///   FUN_020758B8.
/// - LocationData (main, <c>bin/location.bin</c>): 8-byte records; count FUN_02075670, name +0 FUN_02075678, +4 s16
///   ordinal FUN_0207569C, +6 s16 series FUN_0207568C.
/// - PopularNameData (main, <c>bin/pname.bin</c>): 4-byte records; count FUN_02075780, name FUN_02075788.
/// None of the getters checks its index; <see cref="Check"/> reports an index the original would read past the
/// table with, and the scene halts there.
/// </summary>
public sealed class DatabaseTable
{
    private readonly byte[] _data;
    private readonly int _stride;

    public DatabaseTable(IAssetSource assets, string path, int stride)
    {
        _data = Dscp.Unpack(assets.Read(path));
        _stride = stride;
    }

    public int Count => BinaryPrimitives.ReadInt32LittleEndian(_data);
    public bool Check(int index) => index >= 0 && 4 + (index + 1) * _stride <= _data.Length;
    private int Record(int index) => 4 + index * _stride;

    /// <summary>The string whose s32 offset (relative to itself) is at record +<paramref name="field"/>.</summary>
    public byte[] String(int index, int field)
    {
        int p = Record(index) + field;
        int o = p + BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(p));
        return VsSceneArt.CString(_data, o);
    }

    public int S8(int index, int field) => (sbyte)_data[Record(index) + field];
    public int S16(int index, int field) => BinaryPrimitives.ReadInt16LittleEndian(_data.AsSpan(Record(index) + field));
    public int U16(int index, int field) => BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(Record(index) + field));
}

/// <summary>Save bit arrays Database reads and the "new" clears FUN_020715F4 (BGM), FUN_020716D0 (piece) and
/// FUN_020714D4 (demo): only an owned entry (FUN_020715D4 / FUN_020716B0 / FUN_020714B4) has its new bit cleared,
/// which sets 0x020B02AC and marks the word (FUN_02073114).</summary>
public static class DatabaseSaveBits
{
    // owned / new: BGM 0x020B0CF8 / 0x020B0D04, piece 0x020B0D10 / 0x020B0D18, demo 0x020B0CDC / 0x020B0CE4
    public const int BgmOwned = 0xA40, BgmNew = 0xA4C, PieceOwned = 0xA58, PieceNew = 0xA60, DemoOwned = 0xA24, DemoNew = 0xA2C;
    /// <summary>0x020B0B9C: the series that are available (FUN_0216D108).</summary>
    public const int SeriesAvailable = 0x8E4;

    public static bool Bit(SaveWork save, int offset, int index)
        => (BinaryPrimitives.ReadUInt32LittleEndian(save.Image.Data.AsSpan(offset + (index >> 5) * 4)) & (1u << (index & 31))) != 0;

    public static void ClearNew(SaveWork save, int owned, int @new, int index)
    {
        if (!Bit(save, owned, index)) return;
        int word = @new + (index >> 5) * 4;
        uint v = BinaryPrimitives.ReadUInt32LittleEndian(save.Image.Data.AsSpan(word));
        BinaryPrimitives.WriteUInt32LittleEndian(save.Image.Data.AsSpan(word), v & ~(1u << (index & 31)));
        save.AutoSaveRequested = true;
        save.Dirty.Add((word, 4));
    }
}
