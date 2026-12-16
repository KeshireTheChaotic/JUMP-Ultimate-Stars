using Jus.Host;

namespace Jus.Game.Tests;

public sealed class FileSaveTests
{
    [Fact]
    public void BareRelativeFilenameCanBeFlushedAndReopened()
    {
        string filename = $"jus-test-{Guid.NewGuid():N}.sav";
        try
        {
            var save = new FileSave(filename, seed: null);
            save.Flush();

            Assert.Equal(0x10000, new FileInfo(filename).Length);
            Assert.Equal(0xFF, File.ReadAllBytes(filename)[0]);

            save.Write(0, [0x4A, 0x53]);
            save.Flush();
            var reopened = new FileSave(filename, seed: null);
            Span<byte> header = stackalloc byte[2];
            reopened.Read(0, header);
            Assert.True(header.SequenceEqual(new byte[] { 0x4A, 0x53 }));
        }
        finally
        {
            File.Delete(filename);
            File.Delete(filename + ".tmp");
        }
    }
}
