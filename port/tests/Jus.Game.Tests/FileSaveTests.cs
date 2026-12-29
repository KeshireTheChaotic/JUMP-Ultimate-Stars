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

    /// <summary>A file the game cannot use is kept before the game writes over it; good and empty files are not.</summary>
    [Theory]
    [InlineData("damaged", 1)]
    [InlineData("one copy", 0)]
    [InlineData("good", 0)]
    [InlineData("empty", 0)]
    public void ADamagedFileIsKept(string what, int copies)
    {
        var folder = Directory.CreateTempSubdirectory("jus-test-");
        try
        {
            string path = Path.Combine(folder.FullName, "JUS.sav");
            var data = what == "empty" ? new byte[0x10000] : SaveTests.RealSave();
            if (what is "damaged" or "one copy") data[0x100] ^= 0xFF;
            if (what == "damaged") data[0x8100] ^= 0xFF;
            File.WriteAllBytes(path, data);
            var save = new FileSave(path, seed: null);
            for (int i = 0; i < 2; i++)
            {
                save.Write(0, [1, 2, 3]);
                save.Flush();
            }
            var kept = folder.GetFiles("JUS.sav.damaged-*");
            Assert.Equal(copies, kept.Length);
            Assert.All(kept, k => Assert.Equal(data, File.ReadAllBytes(k.FullName)));
            Assert.Equal([1, 2, 3], File.ReadAllBytes(path)[..3]);
        }
        finally { folder.Delete(true); }
    }

    /// <summary>A file that is locked reads as a backup error, and nothing is written.</summary>
    [Fact]
    public void AnUnreadableFileIsAReadError()
    {
        var folder = Directory.CreateTempSubdirectory("jus-test-");
        try
        {
            string path = Path.Combine(folder.FullName, "JUS.sav");
            var data = SaveTests.RealSave();
            File.WriteAllBytes(path, data);
            FileSave save;
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) save = new FileSave(path, seed: null);
            Assert.Equal(SaveLoadResult.ReadError, new SaveImage().Load(save));
            save.Flush();
            Assert.Equal(data, File.ReadAllBytes(path));
        }
        finally { folder.Delete(true); }
    }
}
