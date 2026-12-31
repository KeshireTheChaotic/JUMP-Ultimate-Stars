using System.Text.Json;
using Jus.Game;

namespace Jus.Host;

/// <summary>Host settings file, %LOCALAPPDATA%\JUS\jus.json. Host-only (window, renderer, paths, audio),
/// not game state; the key bindings stay in controls.json (F1 panel). Command-line options override it.
/// Missing or invalid entries fall back to the built-in defaults.</summary>
internal sealed class HostConfig
{
    /// <summary>vulkan, d3d12 or gdi.</summary>
    public string Renderer { get; set; } = "vulkan";
    /// <summary>Where the pictures are made: gpu (the graphics card, with vulkan and d3d12) or cpu (the processor).</summary>
    public string Draw { get; set; } = "gpu";
    /// <summary>Initial window size as a multiple of the 256x384 screen pair (1..8).</summary>
    public int Scale { get; set; } = 2;
    public string? Resolution { get; set; }
    public string Screens { get; set; } = "Auto";
    public string Upscaler { get; set; } = "Integer";
    public bool WideBattle { get; set; } = true;
    public bool PlayerOutlines { get; set; } = true;
    public bool SupportIndicators { get; set; } = true;
    public bool DamageTrail { get; set; } = true;
    public int HudScale { get; set; } = 100;
    public int HudMargin { get; set; } = 2;
    /// <summary>Start in borderless fullscreen (F11 / Alt+Enter toggles).</summary>
    public bool Fullscreen { get; set; }
    public bool Mute { get; set; }
    public bool HideDeck { get; set; }
    public bool SharedCamera { get; set; } = true;
    public int LocalPlayers { get; set; } = 1;
    public string ControllerLayout { get; set; } = "auto";
    public string? BluetoothDeck { get; set; }
    /// <summary>Extracted game data directory; null = Data beside JUS.exe, then JUS_DATA_ROOT.</summary>
    public string? Data { get; set; }
    /// <summary>A ROM to read instead of extracted data (exclusive with <see cref="Data"/>).</summary>
    public string? Rom { get; set; }
    /// <summary>Cartridge backup file; null = %LOCALAPPDATA%\JUS\JUS.sav.</summary>
    public string? Save { get; set; }
    /// <summary>Seeds the save on first run only; never written.</summary>
    public string? SaveSeed { get; set; }

    /// <summary>The player's name (the DS takes it from its own settings), up to 10 characters; other players see it. It
    /// replaces the name in the save at every start; null = keep the save's name (a new game then has none).</summary>
    public string? PlayerName { get; set; }

    /// <summary>The Wi-Fi server in place of Nintendo WFC: empty = WiiLink WFC, "dns:1.2.3.4" = another DNS server that
    /// answers the game's host names, anything else = one address for everything.</summary>
    public string? WifiServer { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static HostConfig Load(string path, bool createIfMissing, Action<string> log)
    {
        try
        {
            if (File.Exists(path))
            {
                var c = JsonSerializer.Deserialize<HostConfig>(File.ReadAllText(path), JsonOptions) ?? new HostConfig();
                c.Normalise(log);
                return c;
            }
            var d = new HostConfig();
            if (createIfMissing) d.Write(path);
            return d;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log($"Could not read {path}: {ex.Message}; using defaults.");
            return new HostConfig();
        }
    }

    public void Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }

    private void Normalise(Action<string> log)
    {
        string r = (Renderer ?? "vulkan").ToLowerInvariant();
        if (r is not ("vulkan" or "d3d12" or "gdi")) { log($"jus.json: unknown renderer '{Renderer}', using vulkan."); r = "vulkan"; }
        Renderer = r;
        Draw = (Draw ?? "gpu").ToLowerInvariant();
        if (Draw is not ("gpu" or "cpu")) { log($"jus.json: unknown draw '{Draw}', using gpu."); Draw = "gpu"; }
        if (Scale is < 1 or > 8) { log($"jus.json: scale {Scale} out of range 1..8, using 2."); Scale = 2; }
        if (Resolution is not null && !Jus.Host.Resolution.TryParse(Resolution, out _))
        {
            log($"jus.json: invalid resolution '{Resolution}', using Scale.");
            Resolution = null;
        }
        try { Screens = Jus.Host.Resolution.ParseMode<ScreenArrangement>(Screens ?? "").ToString(); }
        catch (ArgumentException e) { log("jus.json: " + e.Message); Screens = "Auto"; }
        try { Upscaler = Jus.Host.Resolution.ParseMode<Jus.Host.Upscaler>(Upscaler ?? "").ToString(); }
        catch (ArgumentException e) { log("jus.json: " + e.Message); Upscaler = "Integer"; }
        WifiServer = Blank(WifiServer);
        PlayerName = string.IsNullOrWhiteSpace(PlayerName) ? null : PlayerName.Trim();
        if (PlayerName?.Length > 10) log("jus.json: PlayerName is longer than 10 characters; the rest is left out.");
        Data = Blank(Data); Rom = Blank(Rom); Save = Blank(Save); SaveSeed = Blank(SaveSeed);
        if (Data is not null && Rom is not null) { log("jus.json: both data and rom are set; using data."); Rom = null; }
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : Environment.ExpandEnvironmentVariables(s);

    /// <summary>Command-line options win over the file. --data/--rom replace each other's file value.</summary>
    public Options Apply(Options cli) => cli with
    {
        Renderer = cli.Renderer ?? Renderer,
        Draw = cli.Draw ?? Draw,
        Mute = cli.Mute || Mute,
        Data = cli.Data ?? (cli.Rom is null ? Data : null),
        Rom = cli.Rom ?? (cli.Data is null ? Rom : null),
        SavePath = cli.SavePath ?? Save,
        SaveSeed = cli.SaveSeed ?? SaveSeed,
        Scale = cli.Scale ?? Scale,
        WindowSize = cli.WindowSize ?? (cli.Scale is null && Jus.Host.Resolution.TryParse(Resolution, out var size) ? size : null),
        Screens = cli.Screens ?? Enum.Parse<ScreenArrangement>(Screens),
        Scaling = cli.Scaling ?? Enum.Parse<Jus.Host.Upscaler>(Upscaler),
        WideBattle = cli.WideBattle ?? WideBattle,
        Hud = cli.Hud ?? new BattleHudSettings(PlayerOutlines, SupportIndicators, DamageTrail, HudScale, HudMargin).Normalized(),
        Fullscreen = cli.Fullscreen ?? Fullscreen,
        WifiServer = cli.WifiServer ?? WifiServer,
        PlayerName = cli.PlayerName ?? PlayerName,
        HideDeck = cli.HideDeck ?? HideDeck,
        SharedCamera = cli.SharedCamera ?? SharedCamera,
        LocalPlayers = cli.LocalPlayers ?? Math.Clamp(LocalPlayers, 1, 4),
        Layout = cli.Layout ?? (Enum.TryParse<LayoutFamily>(ControllerLayout, true, out var f) && Enum.IsDefined(f) ? f : LayoutFamily.Auto),
        BluetoothDeck = cli.BluetoothDeck ?? Blank(BluetoothDeck),
    };
}
