using System.Buffers.Binary;
using Jus.Game;

namespace Jus.Game.Tests;

/// <summary>Record::RecordSave 0x02072AB4 (<see cref="SaveImage.Save"/>), on in-memory copies only — the player's
/// JUS.sav is read, never written.</summary>
public sealed class RecordSaveTests
{
    [Fact]
    public void AChangedByteIsWrittenToBothCopiesAndTheRecordRotates()
    {
        var raw = SaveTests.RealSave();
        var storage = new BytesSave(raw);
        var img = new SaveImage();
        Assert.Equal(SaveLoadResult.Ok, img.Load(storage));
        int cur = img.Record;
        ushort counter = BinaryPrimitives.ReadUInt16LittleEndian(img.Data.AsSpan(SaveImage.RecordsOffset + cur * SaveImage.RecordSize));
        img.Data[0x3E5C] ^= 1;                                         // one byte inside [0, 0x7408)
        var (ok, frames) = img.Save(storage);
        Assert.True(ok);
        Assert.Equal(2, frames);                                       // one differing chunk per copy, a frame after each
        for (int c = 0; c < 2; c++) Assert.Equal(img.Data[0x3E5C], raw[c * 0x8000 + 8 + 0x3E5C]);
        // both copies load back with the change and a valid CRC
        var back = new SaveImage();
        Assert.Equal(SaveLoadResult.Ok, back.Load(storage));
        Assert.Equal(img.Data[0x3E5C], back.Data[0x3E5C]);
        // the record rotated in memory: next = cur + 1 with counter + 1
        int next = (cur + 1) & 7;
        Assert.Equal(next, img.Record);
        Assert.Equal((ushort)(counter + 1), BinaryPrimitives.ReadUInt16LittleEndian(img.Data.AsSpan(SaveImage.RecordsOffset + next * SaveImage.RecordSize)));
    }

    [Fact]
    public void AnEmptyBackupGetsBothCopiesWhole()
    {
        var real = new SaveImage();
        Assert.Equal(SaveLoadResult.Ok, real.Load(new BytesSave(SaveTests.RealSave())));
        var blank = new byte[0x10000];
        var storage = new BytesSave(blank);
        var (ok, frames) = real.Save(storage);
        Assert.True(ok);
        Assert.Equal(2 * 0x20, frames);                               // RecordLoad fails: full write, 0x20 chunks per copy
        Assert.Equal(0x4753534Au, BinaryPrimitives.ReadUInt32LittleEndian(blank));
        Assert.Equal(0x4753534Au, BinaryPrimitives.ReadUInt32LittleEndian(blank.AsSpan(0x8000)));
        var back = new SaveImage();
        Assert.Equal(SaveLoadResult.Ok, back.Load(storage));
    }

    [Fact]
    public void NothingChangedWritesOnlyTheRecordAndCrc()
    {
        var raw = SaveTests.RealSave();
        var storage = new BytesSave(raw);
        var img = new SaveImage();
        img.Load(storage);
        var (ok, frames) = img.Save(storage);
        Assert.True(ok);
        Assert.Equal(0, frames);
    }
}
