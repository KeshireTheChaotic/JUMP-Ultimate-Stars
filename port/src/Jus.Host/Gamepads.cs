using System.Runtime.InteropServices;

namespace Jus.Host;

internal enum LayoutFamily { Auto, Xbox, Nintendo, PlayStation }

internal sealed class PadSample
{
    public LayoutFamily Family;
    public HashSet<ControllerButton> Held = [];
    public int DX, DY;
    public bool Connected;
    public bool Neutral => Held.Count == 0 && DX == 0 && DY == 0;
}

/// <summary>SDL gamepad positions are south/east/west/north across controller families.
/// Use the XInput position names already persisted in controls.json. Keep slots on unplug.</summary>
internal sealed class Gamepads : IDisposable
{
    private readonly nint[] _handles = new nint[4];
    private readonly uint[] _ids = new uint[4];
    private readonly bool _sdl;
    private readonly bool[] _armed = new bool[4];
    private int _refresh;
    public PadSample[] Pads { get; } = [new(), new(), new(), new()];
    public int Count => Pads.Count(p => p.Connected);
    public int First => Math.Max(0, Array.FindIndex(Pads, p => p.Connected));

    public Gamepads(bool enabled, Action<string> log)
    {
        if (!enabled) return;
        try { _sdl = SDL_InitSubSystem(GamepadSubsystem); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { log(ex.Message); }
        log(_sdl ? "Input: SDL3 gamepads" : "Input: XInput fallback");
    }

    public static LayoutFamily Family(int type, ushort vendor) => type switch
    {
        4 or 5 or 6 => LayoutFamily.PlayStation,
        >= 7 and <= 11 or >= 13 and <= 16 => LayoutFamily.Nintendo,
        _ when vendor == 0x054C => LayoutFamily.PlayStation,
        _ when vendor == 0x057E => LayoutFamily.Nintendo,
        _ => LayoutFamily.Xbox
    };

    public void Poll(bool focused)
    {
        if (_sdl)
        {
            SDL_PumpEvents();
            SDL_FlushEvents(0, 0xFFFF);
            if (_refresh-- <= 0) { Scan(); _refresh = 29; }
        }
        for (int i = 0; i < 4; i++)
        {
            var p = Pads[i];
            var h = _handles[i];
            if (h != 0 && !SDL_GamepadConnected(h))
            {
                SDL_CloseGamepad(h);
                _handles[i] = 0; _ids[i] = 0; h = 0;
            }
            XInputController.Gamepad? raw = _sdl ? h == 0 ? null : Read(h) : XInputController.Read(i);
            p.Connected = raw.HasValue;
            if (h == 0) p.Family = LayoutFamily.Xbox;
            p.Held = XInputController.Decode(raw ?? default);
            p.DX = Axis(raw?.RX ?? 0);
            p.DY = -Axis(raw?.RY ?? 0);
            if (!p.Connected || !focused) _armed[i] = false;
            else if (p.Neutral) _armed[i] = true;
            if (!_armed[i]) { p.Held.Clear(); p.DX = p.DY = 0; }
        }
        static int Axis(int n) => n > 16000 ? 1 : n < -16000 ? -1 : 0;
    }

    private void Scan()
    {
        nint ids = SDL_GetGamepads(out int n);
        if (ids == 0) return;
        try
        {
            for (int j = 0; j < n; j++)
            {
                int slot = Array.IndexOf(_handles, nint.Zero);
                if (slot < 0) break;
                uint id = (uint)Marshal.ReadInt32(ids, j * 4);
                if (_ids.Contains(id)) continue;
                nint h = SDL_OpenGamepad(id);
                if (h == 0) continue;
                _ids[slot] = id; _handles[slot] = h;
                Pads[slot].Family = Family(SDL_GetGamepadType(h), SDL_GetGamepadVendor(h));
            }
        }
        finally { SDL_free(ids); }
    }

    private static XInputController.Gamepad Read(nint h)
    {
        ReadOnlySpan<ushort> masks = [0x1000,0x2000,0x4000,0x8000,0x20,0,0x10,0x40,0x80,0x100,0x200,1,2,4,8];
        ushort buttons = 0;
        for (int i = 0; i < masks.Length; i++) if (SDL_GetGamepadButton(h, i)) buttons |= masks[i];
        return new()
        {
            Buttons = buttons, LX = SDL_GetGamepadAxis(h, 0), LY = Invert(1),
            RX = SDL_GetGamepadAxis(h, 2), RY = Invert(3),
            LeftTrigger = (byte)(SDL_GetGamepadAxis(h, 4) >> 7), RightTrigger = (byte)(SDL_GetGamepadAxis(h, 5) >> 7)
        };
        short Invert(int i) => (short)Math.Min(short.MaxValue, -SDL_GetGamepadAxis(h, i));
    }

    public void Dispose()
    {
        if (!_sdl) return;
        foreach (var h in _handles) if (h != 0) SDL_CloseGamepad(h);
        SDL_QuitSubSystem(GamepadSubsystem);
    }

    private const uint GamepadSubsystem = 0x2000;
    [DllImport("SDL3")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool SDL_InitSubSystem(uint flags);
    [DllImport("SDL3")] private static extern void SDL_QuitSubSystem(uint flags);
    [DllImport("SDL3")] private static extern void SDL_PumpEvents();
    [DllImport("SDL3")] private static extern void SDL_FlushEvents(uint first, uint last);
    [DllImport("SDL3")] private static extern nint SDL_GetGamepads(out int count);
    [DllImport("SDL3")] private static extern void SDL_free(nint ptr);
    [DllImport("SDL3")] private static extern nint SDL_OpenGamepad(uint id);
    [DllImport("SDL3")] private static extern void SDL_CloseGamepad(nint h);
    [DllImport("SDL3")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool SDL_GamepadConnected(nint h);
    [DllImport("SDL3")] private static extern int SDL_GetGamepadType(nint h);
    [DllImport("SDL3")] private static extern ushort SDL_GetGamepadVendor(nint h);
    [DllImport("SDL3")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool SDL_GetGamepadButton(nint h, int button);
    [DllImport("SDL3")] private static extern short SDL_GetGamepadAxis(nint h, int axis);
}
