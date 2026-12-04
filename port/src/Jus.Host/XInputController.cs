using System.Runtime.InteropServices;

namespace Jus.Host;

internal sealed class XInputController
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Gamepad
    {
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LX, LY, RX, RY;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct State { public uint Packet; public Gamepad Pad; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint GetState(uint index, out State state);

    private int _slot = -1;
    private bool _unavailable;
    public bool Connected => _slot >= 0;
    public HashSet<ControllerButton> Poll()
    {
        if (_unavailable) return [];
        try
        {
            if (_slot >= 0 && GetState((uint)_slot, out var current) == 0) return Decode(current.Pad);
            _slot = -1;
            for (uint i = 0; i < 4; i++)
                if (GetState(i, out var state) == 0) { _slot = (int)i; return Decode(state.Pad); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        { _unavailable = true; _slot = -1; }
        return [];
    }
    internal static HashSet<ControllerButton> Decode(Gamepad pad)
    {
        var held = new HashSet<ControllerButton>();
        void Add(int mask, ControllerButton b) { if ((pad.Buttons & mask) != 0) held.Add(b); }
        Add(0x0001, ControllerButton.Up); Add(0x0002, ControllerButton.Down);
        Add(0x0004, ControllerButton.Left); Add(0x0008, ControllerButton.Right);
        Add(0x0010, ControllerButton.Start); Add(0x0020, ControllerButton.Back);
        Add(0x0040, ControllerButton.LeftStick); Add(0x0080, ControllerButton.RightStick);
        Add(0x0100, ControllerButton.LeftShoulder); Add(0x0200, ControllerButton.RightShoulder);
        Add(0x1000, ControllerButton.A); Add(0x2000, ControllerButton.B);
        Add(0x4000, ControllerButton.X); Add(0x8000, ControllerButton.Y);
        const int deadzone = 16000;
        if (pad.LX >= deadzone) held.Add(ControllerButton.StickRight);
        if (pad.LX <= -deadzone) held.Add(ControllerButton.StickLeft);
        if (pad.LY >= deadzone) held.Add(ControllerButton.StickUp);
        if (pad.LY <= -deadzone) held.Add(ControllerButton.StickDown);
        if (pad.LeftTrigger >= 128) held.Add(ControllerButton.LeftTrigger);
        if (pad.RightTrigger >= 128) held.Add(ControllerButton.RightTrigger);
        return held;
    }
}
