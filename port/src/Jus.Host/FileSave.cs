using System.Text.Json;
using Jus.Game;
using Jus.Game.Scenes.Ov05;

namespace Jus.Host;

/// <summary>The 64 KB cartridge backup as a file under %LOCALAPPDATA%\JUS. On first run it is
/// seeded from a JUS.sav next to the ROM if there is one, otherwise filled with 0xFF (erased EEPROM).
/// <para>A file that cannot be read makes <see cref="Size"/> 0: the game then shows its own read error and never writes.
/// A file the game cannot use (damaged) is copied beside itself before the game writes over it, which it does right after
/// its warning; that copy is the port's own precaution.</para></summary>
internal sealed class FileSave : ISaveStorage
{
    private readonly byte[] _data = new byte[0x10000];
    private readonly string _path;
    private readonly Action<string>? _log;
    private readonly bool _unreadable;
    private bool _dirty, _keepCopy;

    public FileSave(string path, string? seed, Action<string>? log = null)
    {
        _path = Path.GetFullPath(path);
        _log = log;
        Array.Fill(_data, (byte)0xFF);
        try
        {
            if (File.Exists(_path)) _keepCopy = Load(_path);
            else if (seed is not null && File.Exists(seed)) Load(seed);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _unreadable = true;
            log?.Invoke($"save: {_path} cannot be read ({e.Message})");
        }
    }

    /// <summary>True when the file holds something, but neither of its two copies is good.</summary>
    private bool Load(string file)
    {
        var bytes = File.ReadAllBytes(file);
        bytes.AsSpan(0, Math.Min(bytes.Length, _data.Length)).CopyTo(_data);
        return bytes.Any(b => b is not (0 or 0xFF)) && new SaveImage().Load(this) is not (SaveLoadResult.Ok or SaveLoadResult.OneCopyBad);
    }

    public int Size => _unreadable ? 0 : _data.Length;
    public void Read(int offset, Span<byte> destination) => _data.AsSpan(offset, destination.Length).CopyTo(destination);

    public void Write(int offset, ReadOnlySpan<byte> source)
    {
        source.CopyTo(_data.AsSpan(offset));
        _dirty = true;
    }

    private KomaSealBook? _seals;
    private string SealPath => _path + ".shortcuts.json";

    public void AttachSeals(KomaSealBook book)
    {
        if (_unreadable) return;
        _seals = book;
        try
        {
            if (File.Exists(_path) && File.Exists(SealPath))
                book.Load(JsonSerializer.Deserialize<KomaSealBook.Entry?[]>(File.ReadAllText(SealPath)) ?? []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        { _log?.Invoke($"Could not load koma shortcuts ({e.Message})"); }
    }

    private void SaveSeals()
    {
        if (_seals is not { Dirty: true }) return;
        try
        {
            File.WriteAllText(SealPath + ".tmp", JsonSerializer.Serialize(_seals.Saved));
            File.Move(SealPath + ".tmp", SealPath, overwrite: true);
            _seals.MarkSaved();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { _log?.Invoke($"Could not save koma shortcuts ({e.Message})"); }
    }

    public void Flush()
    {
        if (_unreadable || !_dirty && File.Exists(_path)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        if (_keepCopy)
        {
            string copy = $"{_path}.damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(_path, copy);
            _log?.Invoke($"save: the damaged file is kept as {copy}");
            _keepCopy = false;
        }
        string tmp = _path + ".tmp";
        File.WriteAllBytes(tmp, _data);
        File.Move(tmp, _path, overwrite: true);
        _dirty = false;
        SaveSeals();
    }
}
