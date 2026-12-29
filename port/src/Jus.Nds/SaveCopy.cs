using System.Text.Json;

namespace Jus.Nds;

/// <summary><c>jus extract</c> also brings the save beside the ROM to where the port keeps its own
/// (%LOCALAPPDATA%\JUS\JUS.sav, or the file named by Save in jus.json there). A save the port already has stays, unless the
/// caller asks for the ROM's; the old one is then kept as a backup. The ROM's save is only read.</summary>
public static class SaveCopy
{
    public enum Outcome
    {
        /// <summary>There is no save beside the ROM.</summary>
        NoSource,
        /// <summary>The file beside the ROM holds no save of this game (an erased or foreign one).</summary>
        NotASave,
        Copied,
        /// <summary>Both are the same already.</summary>
        Same,
        /// <summary>The port has another save, which was left alone.</summary>
        Kept,
        /// <summary>The port's save was replaced; the old one is in the backup.</summary>
        Replaced,
    }

    public readonly record struct Result(Outcome Outcome, string? Source, string Target, string? Backup = null);

    public static string PortFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JUS");

    /// <summary>Where the app looks for its save: jus.json's Save, else JUS.sav in the same folder.</summary>
    public static string PortSave(string folder)
    {
        try
        {
            string config = Path.Combine(folder, "jus.json");
            if (File.Exists(config))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(config));
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("Save", out var p) &&
                    p.ValueKind == JsonValueKind.String && p.GetString() is { } s && !string.IsNullOrWhiteSpace(s))
                    return Path.GetFullPath(Environment.ExpandEnvironmentVariables(s));
            }
        }
        catch (JsonException) { }                                             // the app falls back to its defaults as well
        return Path.Combine(folder, "JUS.sav");
    }

    /// <summary>The save beside the ROM: the ROM's name with .sav, else JUS.sav.</summary>
    public static string? BesideRom(string rom)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(rom))!;
        foreach (string name in (string[])[Path.GetFileNameWithoutExtension(rom) + ".sav", "JUS.sav"])
            if (File.Exists(Path.Combine(dir, name))) return Path.Combine(dir, name);
        return null;
    }

    /// <summary>One of the backup's two copies (0x0000 / 0x8000) starts with "JSSG".</summary>
    public static bool IsSave(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && data[..4].SequenceEqual("JSSG"u8) ||
        data.Length >= 0x8004 && data.Slice(0x8000, 4).SequenceEqual("JSSG"u8);

    public static Result Run(string rom, string target, bool replace)
    {
        target = Path.GetFullPath(target);
        if (BesideRom(rom) is not { } source) return new(Outcome.NoSource, null, target);
        if (string.Equals(Path.GetFullPath(source), target, StringComparison.OrdinalIgnoreCase)) return new(Outcome.Same, source, target);
        byte[] data = File.ReadAllBytes(source);
        if (!IsSave(data)) return new(Outcome.NotASave, source, target);
        string? backup = null;
        if (File.Exists(target))
        {
            if (File.ReadAllBytes(target).AsSpan().SequenceEqual(data)) return new(Outcome.Same, source, target);
            if (!replace) return new(Outcome.Kept, source, target);
            string name = $"{target}.bak-{DateTime.Now:yyyyMMdd-HHmmss}";
            backup = name;
            for (int n = 2; File.Exists(backup); n++) backup = $"{name}-{n}";
            File.Copy(target, backup);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string tmp = target + ".tmp";
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, target, overwrite: true);
        return new(backup is null ? Outcome.Copied : Outcome.Replaced, source, target, backup);
    }
}
