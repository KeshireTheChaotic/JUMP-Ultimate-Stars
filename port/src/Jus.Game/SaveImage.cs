using System.Buffers.Binary;

namespace Jus.Game;

/// <summary>Result codes of RecordLoad (0x020728D8).</summary>
public enum SaveLoadResult
{
    /// <summary>Both copies valid (copy 0 used).</summary>
    Ok = 0,
    /// <summary>One copy invalid, the other used.</summary>
    OneCopyBad = 1,
    /// <summary>No copy has the "JSSG" header (e.g. a new, erased backup).</summary>
    NoData = 2,
    /// <summary>Header present but the CRC does not match.</summary>
    BadChecksum = 3,
    /// <summary>The backup could not be read.</summary>
    ReadError = 4,
}

/// <summary>The game's save image (0x7558 bytes at 0x020B02B8) and its backup layout, translated from
/// Record.cpp RecordLoad 0x020728D8 and FUN_02072a60.
///
/// Backup (64 KB EEPROM): two copies at 0x0000 and 0x8000, each "JSSG", u32 0x7558, image.
/// The image ends with 8 rotating 0x28-byte records at +0x7408 ({u16 counter, …, u32 play frames
/// at +0x24}); the current one has the highest counter (with wrap: if a counter is 0xFFFF the
/// highest one below 0x8000 wins). Its CRC-16 (BIOS GetCRC16, initial 0, over +0..+0x7548) is at
/// +0x7548 + index*2.</summary>
public sealed class SaveImage
{
    public const int Size = 0x7558;
    public const int CopySize = 0x7560;
    public const int RecordsOffset = 0x7408, RecordSize = 0x28, CrcOffset = 0x7548;
    /// <summary>Save +0x8D8 (0x020B0B90): progress/event flags.</summary>
    public const int ProgressFlagsOffset = 0x8D8;

    public byte[] Data { get; } = new byte[Size];

    /// <summary>FUN_02072a60: index of the current record.</summary>
    public static int CurrentRecord(ReadOnlySpan<byte> image)
    {
        int best = -1, bestIndex = 0, below = -1, belowIndex = 0;
        for (int i = 0; i < 8; i++)
        {
            int v = BinaryPrimitives.ReadUInt16LittleEndian(image[(RecordsOffset + i * RecordSize)..]);
            if (best < v) { best = v; bestIndex = i; }
            if (v < 0x8000 && below < v) { below = v; belowIndex = i; }
        }
        return best == 0xFFFF && below != -1 ? belowIndex : bestIndex;
    }

    /// <summary>NDS BIOS GetCRC16 (SWI 0x0E): byte-wise, reflected polynomial 0xA001.</summary>
    public static ushort Crc16(ReadOnlySpan<byte> data, ushort crc = 0)
    {
        foreach (byte b in data)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (ushort)((crc & 1) != 0 ? (crc >> 1) ^ 0xA001 : crc >> 1);
        }
        return crc;
    }

    /// <summary>RecordLoad: read both copies, validate, copy the first good one into <see cref="Data"/>.</summary>
    public SaveLoadResult Load(ISaveStorage storage)
    {
        if (storage.Size < 0x8000 + CopySize) return SaveLoadResult.ReadError;
        var status = new SaveLoadResult[2];
        var copies = new byte[2][];
        for (int c = 0; c < 2; c++)
        {
            var buf = new byte[CopySize];
            storage.Read(c << 15, buf);
            copies[c] = buf;
            if (BinaryPrimitives.ReadUInt32LittleEndian(buf) != 0x4753534A || BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(4)) != Size)
            {
                status[c] = SaveLoadResult.NoData;
                continue;
            }
            var image = buf.AsSpan(8, Size);
            int idx = CurrentRecord(image);
            if (Crc16(image[..CrcOffset]) != BinaryPrimitives.ReadUInt16LittleEndian(image[(CrcOffset + idx * 2)..]))
                status[c] = SaveLoadResult.BadChecksum;
        }
        if (status[0] == SaveLoadResult.Ok) copies[0].AsSpan(8, Size).CopyTo(Data);
        else if (status[1] == SaveLoadResult.Ok) copies[1].AsSpan(8, Size).CopyTo(Data);
        if (status[0] == SaveLoadResult.Ok && status[1] == SaveLoadResult.Ok) return SaveLoadResult.Ok;
        if (status[0] == SaveLoadResult.Ok || status[1] == SaveLoadResult.Ok) return SaveLoadResult.OneCopyBad;
        if (status[0] == SaveLoadResult.ReadError || status[1] == SaveLoadResult.ReadError) return SaveLoadResult.ReadError;
        if (status[0] == SaveLoadResult.NoData || status[1] == SaveLoadResult.NoData) return SaveLoadResult.NoData;
        return SaveLoadResult.BadChecksum;
    }

    /// <summary>
    /// Record::RecordSave 0x02072AB4. Returns success and the number of engine frames the saving task waits: every
    /// chunk it writes is followed by <c>DAT_020A0E18</c> = FUN_02034C94, which runs one whole engine frame (other
    /// tasks go on) before the save continues.
    /// <list type="number">
    /// <item>If all 8 record counters are equal, record (i + 1) &amp; 7 gets counter i - 10 (i = 0..7).</item>
    /// <item>CRC-16 over +0..+0x7548 to +0x7548 + current record * 2.</item>
    /// <item>RecordLoad 0x020728D8 into a temporary buffer (the backup as it is now).</item>
    /// <item>Renumbered or that load failed: both copies get the header (arm9 0x0209244C: "JSSG", 0x7558) and the
    /// whole image, 0x20 chunks of 0x3AA (a frame after each) and the last 0x18 bytes. Otherwise only the range
    /// between the first and last byte that differs in [0, 0x7408] (start rounded down to even) is written in
    /// chunks of min(0x3AA, length), each only if it differs (a frame after each written chunk), then the remainder,
    /// then the current record (0x28 bytes) and its CRC, for each copy.</item>
    /// <item>The current record is copied to the next one ((i + 1) &amp; 7) with counter + 1 (FUN_02073114 marks it,
    /// then the dirty range DAT_020B02B4 / DAT_020B02B0 is reset).</item>
    /// </list>
    /// The card lock / identify / error checks (FUN_02051FA0, FUN_02061D9C, FUN_02062374, FUN_02061DD8) are the
    /// backup hardware, replaced by <see cref="ISaveStorage"/>: they fail only when the storage is too small.
    /// </summary>
    public (bool Ok, int Frames) Save(ISaveStorage storage)
    {
        if (storage.Size < 0x8000 + CopySize) return (false, 0);
        int frames = 0;
        ushort Counter(int i) => BinaryPrimitives.ReadUInt16LittleEndian(Data.AsSpan(RecordsOffset + i * RecordSize));
        bool same = true;
        for (int i = 1; i < 8; i++) if (Counter(0) != Counter(i)) same = false;
        if (same)
            for (int i = 0; i < 8; i++)
                BinaryPrimitives.WriteUInt16LittleEndian(Data.AsSpan(RecordsOffset + ((i + 1) & 7) * RecordSize), (ushort)(i - 10));
        int cur = CurrentRecord(Data);
        BinaryPrimitives.WriteUInt16LittleEndian(Data.AsSpan(CrcOffset + cur * 2), Crc16(Data.AsSpan(0, CrcOffset)));
        var old = new SaveImage();
        var loaded = old.Load(storage);
        if (same || loaded != SaveLoadResult.Ok)
        {
            Span<byte> header = stackalloc byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(header, 0x4753534A);
            BinaryPrimitives.WriteInt32LittleEndian(header[4..], Size);
            for (int c = 0; c < 2; c++)
            {
                int b = c * 0x8000;
                storage.Write(b, header);
                for (int k = 0; k < 0x20; k++) { storage.Write(b + 8 + k * 0x3AA, Data.AsSpan(k * 0x3AA, 0x3AA)); frames++; }
                storage.Write(b + 0x7548, Data.AsSpan(0x7540, 0x18));
            }
        }
        else
        {
            int first = 0, last = 0;
            for (int i = 0; i < RecordsOffset; i++) if (old.Data[i] != Data[i]) { first = i; break; }
            for (int i = RecordsOffset; i >= 0; i--) if (old.Data[i] != Data[i]) { last = i; break; }
            first &= ~1;
            int len = last + 1 - first;
            int chunk = Math.Min(0x3AA, len);
            int count = len / chunk, rem = len % chunk;
            for (int c = 0; c < 2; c++)
            {
                int b = c * 0x8000 + 8;
                for (int k = 0; k < count; k++)
                {
                    int off = first + k * chunk;
                    if (Data.AsSpan(off, chunk).SequenceEqual(old.Data.AsSpan(off, chunk))) continue;   // thunk_FUN_020024CC
                    storage.Write(b + off, Data.AsSpan(off, chunk));
                    frames++;
                }
                if (rem != 0) storage.Write(b + first + count * chunk, Data.AsSpan(first + count * chunk, rem));
                storage.Write(b + RecordsOffset + cur * RecordSize, Data.AsSpan(RecordsOffset + cur * RecordSize, RecordSize));
                storage.Write(b + CrcOffset + cur * 2, Data.AsSpan(CrcOffset + cur * 2, 2));
            }
        }
        storage.Flush();
        int next = (cur + 1) & 7;
        Data.AsSpan(RecordsOffset + cur * RecordSize, RecordSize).CopyTo(Data.AsSpan(RecordsOffset + next * RecordSize));
        BinaryPrimitives.WriteUInt16LittleEndian(Data.AsSpan(RecordsOffset + next * RecordSize), (ushort)(Counter(cur) + 1));
        return (true, frames);
    }

    public uint ProgressFlags => BinaryPrimitives.ReadUInt32LittleEndian(Data.AsSpan(ProgressFlagsOffset));
    public int Record => CurrentRecord(Data);
    public uint PlayFrames => BinaryPrimitives.ReadUInt32LittleEndian(Data.AsSpan(RecordsOffset + Record * RecordSize + 0x24));
}
