using Jus.Nds;

namespace Jus.Nds.Tests;

/// <summary>The save part of <c>jus extract</c>, on made-up files in a temporary folder.</summary>
public sealed class SaveCopyTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("jus-save-").FullName;
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string File_(string name, byte[] data)
    {
        string p = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, data);
        return p;
    }

    private static byte[] Save(byte fill, int at = 0)
    {
        var b = new byte[0x10000];
        Array.Fill(b, fill);
        "JSSG"u8.CopyTo(b.AsSpan(at));
        return b;
    }

    [Fact]
    public void TheSaveBesideTheRomGoesToThePort()
    {
        string rom = File_("roms/My Game.nds", []);
        string target = Path.Combine(_dir, "port", "JUS.sav");
        Assert.Equal(SaveCopy.Outcome.NoSource, SaveCopy.Run(rom, target, false).Outcome);
        Assert.False(File.Exists(target));

        string sav = File_("roms/My Game.sav", Save(1, 0x8000));
        Assert.Equal(SaveCopy.Outcome.Copied, SaveCopy.Run(rom, target, false).Outcome);
        Assert.Equal(Save(1, 0x8000), File.ReadAllBytes(target));
        Assert.Equal(Save(1, 0x8000), File.ReadAllBytes(sav));                 // the ROM's save is only read
        Assert.Equal(SaveCopy.Outcome.Same, SaveCopy.Run(rom, target, true).Outcome);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(target)!));
    }

    [Fact]
    public void AnExistingSaveStaysUnlessItMayBeReplaced()
    {
        string rom = File_("roms/JUS.nds", []);
        File_("roms/JUS.sav", Save(1));
        string target = File_("port/JUS.sav", Save(2));
        var r = SaveCopy.Run(rom, target, false);
        Assert.Equal((SaveCopy.Outcome.Kept, null), (r.Outcome, r.Backup));
        Assert.Equal(Save(2), File.ReadAllBytes(target));

        r = SaveCopy.Run(rom, target, true);
        Assert.Equal(SaveCopy.Outcome.Replaced, r.Outcome);
        Assert.Equal(Save(1), File.ReadAllBytes(target));
        Assert.Equal(Save(2), File.ReadAllBytes(r.Backup!));
    }

    [Fact]
    public void AnErasedSaveIsNotCopied()
    {
        string rom = File_("roms/JUS.nds", []);
        var erased = new byte[0x10000];
        Array.Fill(erased, (byte)0xFF);
        File_("roms/JUS.sav", erased);
        string target = Path.Combine(_dir, "port", "JUS.sav");
        Assert.Equal(SaveCopy.Outcome.NotASave, SaveCopy.Run(rom, target, true).Outcome);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void TheTargetFollowsTheSettingsFile()
    {
        Assert.Equal(Path.Combine(_dir, "JUS.sav"), SaveCopy.PortSave(_dir));
        string other = Path.Combine(_dir, "elsewhere", "mine.sav");
        File_("jus.json", System.Text.Encoding.UTF8.GetBytes($"{{ \"Scale\": 3, \"Save\": {System.Text.Json.JsonSerializer.Serialize(other)} }}"));
        Assert.Equal(other, SaveCopy.PortSave(_dir));
        File_("jus.json", "not json"u8.ToArray());
        Assert.Equal(Path.Combine(_dir, "JUS.sav"), SaveCopy.PortSave(_dir));
    }
}
