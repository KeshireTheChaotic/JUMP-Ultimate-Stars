using System.Text.Json;
using System.Text.Json.Serialization;
using Jus.Game;

namespace Jus.Host;

// Host-only physical inputs. DS pad layout and frame edges remain in Jus.Game.
internal enum ControllerButton
{
    Up, Down, Left, Right, A, B, X, Y, LeftShoulder, RightShoulder,
    Back, Start, LeftStick, RightStick, LeftTrigger, RightTrigger,
    StickUp, StickDown, StickLeft, StickRight
}

internal sealed class InputBindings
{
    public static readonly PadButtons[] Buttons =
    [
        PadButtons.Up, PadButtons.Down, PadButtons.Left, PadButtons.Right,
        PadButtons.A, PadButtons.B, PadButtons.X, PadButtons.Y,
        PadButtons.L, PadButtons.R, PadButtons.Select, PadButtons.Start
    ];
    public Dictionary<PadButtons, int> Keyboard { get; set; } = new();
    public Dictionary<PadButtons, ControllerButton> Controller { get; set; } = new();
    // Left stick is an additional directional source while the corresponding D-pad
    // direction is bound; it can also be assigned explicitly.
    public static InputBindings Defaults() => new()
    {
        Keyboard = Buttons.Zip(new int[] { 0x26, 0x28, 0x25, 0x27, 'X', 'Z', 'S', 'A', 'Q', 'W', 0x08, 0x0D })
            .ToDictionary(p => p.First, p => p.Second),
        // Nintendo face-button positions rather than the printed Xbox letters.
        Controller = Buttons.Zip(new ControllerButton[] {
            ControllerButton.Up, ControllerButton.Down, ControllerButton.Left, ControllerButton.Right,
            ControllerButton.B, ControllerButton.A, ControllerButton.Y, ControllerButton.X,
            ControllerButton.LeftShoulder, ControllerButton.RightShoulder, ControllerButton.Back, ControllerButton.Start })
            .ToDictionary(p => p.First, p => p.Second)
    };

    public static bool ValidKey(int key) => key is >= 0x08 and <= 0xFE
        && key is not (0x1B or 0x70 or 0x71 or 0x72 or 0x73 or 0x74 or 0x75 or 0x5B or 0x5C or 0x12 or 0xA4 or 0xA5);
    public static bool IsValid(InputBindings? b) => b is not null &&
        b.Keyboard is not null && b.Controller is not null &&
        b.Keyboard.Count == Buttons.Length && b.Controller.Count == Buttons.Length &&
        Buttons.All(x => b.Keyboard.TryGetValue(x, out int k) && ValidKey(k) &&
                         b.Controller.TryGetValue(x, out var c) && Enum.IsDefined(c)) &&
        b.Keyboard.Values.Distinct().Count() == Buttons.Length &&
        b.Controller.Values.Distinct().Count() == Buttons.Length;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    public static InputBindings Load(string path, Action<string> log)
    {
        try
        {
            if (!File.Exists(path)) return Defaults();
            var b = JsonSerializer.Deserialize<InputBindings>(File.ReadAllText(path), JsonOptions);
            if (IsValid(b)) return b!;
            log("Invalid input bindings; using defaults.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { log("Could not load input bindings: " + ex.Message); }
        return Defaults();
    }
    public void Save(string path)
    {
        if (!IsValid(this)) throw new InvalidOperationException("Invalid input bindings");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }
    public InputBindings Copy() => new() { Keyboard = new(Keyboard), Controller = new(Controller) };
    public void BindKey(PadButtons button, int key)
    {
        if (!Keyboard.ContainsKey(button) || !ValidKey(key)) throw new ArgumentException("Invalid key");
        Swap(Keyboard, button, key);
    }
    public void BindController(PadButtons button, ControllerButton physical)
    {
        if (!Controller.ContainsKey(button) || !Enum.IsDefined(physical)) throw new ArgumentException("Invalid controller button");
        Swap(Controller, button, physical);
    }
    private static void Swap<T>(Dictionary<PadButtons,T> map, PadButtons button, T value) where T : struct
    {
        var other = map.FirstOrDefault(p => EqualityComparer<T>.Default.Equals(p.Value, value)).Key;
        if (other != PadButtons.None && other != button) map[other] = map[button];
        map[button] = value;
    }
    public PadButtons Map(IReadOnlySet<int> keys, IReadOnlySet<ControllerButton> controller)
    {
        PadButtons held = PadButtons.None;
        foreach (var b in Buttons)
        {
            var c = Controller[b];
            bool stick = c switch {
                ControllerButton.Up => StickAlias(ControllerButton.StickUp),
                ControllerButton.Down => StickAlias(ControllerButton.StickDown),
                ControllerButton.Left => StickAlias(ControllerButton.StickLeft),
                ControllerButton.Right => StickAlias(ControllerButton.StickRight),
                _ => false
            };
            if (keys.Contains(Keyboard[b]) || controller.Contains(c) || stick) held |= b;
        }
        return held;
        bool StickAlias(ControllerButton s) => !Controller.ContainsValue(s) && controller.Contains(s);
    }
}
