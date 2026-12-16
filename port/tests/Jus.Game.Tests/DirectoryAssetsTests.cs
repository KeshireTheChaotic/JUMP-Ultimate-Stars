using Jus.Game.Assets;
using Jus.Game.Scenes.Ov00;
using Jus.Host;
using Jus.Nds;

namespace Jus.Game.Tests;

public sealed class DirectoryAssetsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jus-assets-" + Guid.NewGuid());

    public DirectoryAssetsTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void ReadsExternalEditsAndReportsMissingFiles()
    {
        Directory.CreateDirectory(Path.Combine(_root, "title"));
        string file = Path.Combine(_root, "title", "test.bin");
        File.WriteAllBytes(file, [1, 2, 3]);
        var assets = new DirectoryAssets(_root);
        Assert.Equal(new byte[] { 1, 2, 3 }, assets.Read("title/test.bin"));
        File.WriteAllBytes(file, [4, 5]);
        Assert.Equal(new byte[] { 4, 5 }, assets.Read(@"title\test.bin"));
        var ex = Assert.Throws<FileNotFoundException>(() => assets.Read("missing/file.bin"));
        Assert.Contains(_root, ex.Message);
        Assert.Contains("missing/file.bin", ex.Message);
    }

    [Theory]
    [InlineData("../outside.bin")]
    [InlineData(@"title\..\outside.bin")]
    [InlineData("/absolute.bin")]
    [InlineData(@"C:\absolute.bin")]
    [InlineData("title/file:stream")]
    [InlineData("")]
    public void RejectsHostPaths(string path) =>
        Assert.Throws<ArgumentException>(() => new DirectoryAssets(_root).Read(path));

    [Fact]
    public void SelectionUsesExplicitThenAdjacentThenEnvironmentDataWithoutRomFallback()
    {
        string adjacent = Path.Combine(_root, "Data");
        Directory.CreateDirectory(adjacent);
        // Data beside the executable wins over JUS_DATA_ROOT
        Assert.Equal(adjacent, Assert.IsType<DirectoryAssets>(AssetSelection.Open(null, null,
            Path.Combine(_root, "elsewhere"), _root, _ => { })).Root);
        Assert.Equal(_root, Assert.IsType<DirectoryAssets>(AssetSelection.Open(_root, null,
            "missing-environment", "missing-base", _ => { })).Root);
        Assert.Equal(_root, Assert.IsType<DirectoryAssets>(AssetSelection.Open(null, null,
            _root, "missing-base", _ => { })).Root);
        Assert.Equal(adjacent, Assert.IsType<DirectoryAssets>(AssetSelection.Open(null, null,
            null, _root, _ => { })).Root);
        Assert.Throws<DirectoryNotFoundException>(() => AssetSelection.Open(
            Path.Combine(_root, "missing"), null, _root, _root, _ => { }));
        Assert.Throws<ArgumentException>(() => AssetSelection.Open(_root, "JUS.nds", null, _root, _ => { }));
    }

    [Fact]
    public void ExtractedFilesMatchRomAndRenderCopyrightWithoutRomProvider()
    {
        var rom = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds"));
        foreach (var (path, id) in rom.FileSystem.Files)
        {
            string file = Path.Combine(_root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, rom.ReadFile(id));
        }
        var assets = new DirectoryAssets(_root);
        foreach (var (path, id) in rom.FileSystem.Files)
            Assert.Equal(rom.ReadFile(id), assets.Read(path));

        var disk = new FakePlatform { Assets = assets };
        var original = new FakePlatform();
        var a = new CopyrightScene(new JusGame(disk, new TestExternals()));
        var b = new CopyrightScene(new JusGame(original, new TestExternals()));
        for (int i = 0; i < 20; i++) { a.Update(); b.Update(); }
        Assert.Equal(original.TopScreen.Pixels.ToArray(), disk.TopScreen.Pixels.ToArray());
        Assert.Equal(original.BottomScreen.Pixels.ToArray(), disk.BottomScreen.Pixels.ToArray());
        Assert.Contains(disk.TopScreen.Pixels.ToArray(), p => p != 0);
    }
}
