using Jus.Game;

namespace Jus.Host;

/// <summary>Host controls overlay, not an original JUS scene. No game state or save edits.</summary>
internal sealed class ControlsPanel(string path, Action<string> log)
{
    public InputBindings Bindings { get; private set; } = InputBindings.Load(path, log);
    public bool Open { get; private set; }
    private int _row, _column;
    private bool _capture, _armed;
    private string _status = "";
    private HashSet<ControllerButton> _previous = [];
    private DisplayPanel? _display;
    public void ToggleDisplay(DisplaySettings current, Action<DisplaySettings> apply)
    {
        if (_display is not null) { Toggle(); return; }
        if (!Open) Toggle();
        _capture = false;
        _display = new DisplayPanel(current, apply, Toggle);
    }

    public void Toggle()
    {
        _display = null;
        Open = !Open;
        _capture = false; _armed = false; _status = "";
    }
    public bool Key(int vk)
    {
        if (!Open) return false;
        if (_display is not null) { _display.Key(vk); return true; }
        if (vk == 0x1B) { if (_capture) _capture = false; else Toggle(); return true; }
        if (vk == 0x71) { Commit(InputBindings.Defaults()); _capture = false; return true; }
        if (_capture)
        {
            if (_column == 0 && InputBindings.ValidKey(vk))
            {
                var next = Bindings.Copy(); next.BindKey(InputBindings.Buttons[_row], vk);
                Commit(next); _capture = false;
            }
            return true;
        }
        switch (vk)
        {
            case 0x26: Move(-1); break;
            case 0x28: Move(1); break;
            case 0x25: _column = 0; break;
            case 0x27: _column = 1; break;
            case 0x09: _column ^= 1; break;
            case 0x0D: BeginCapture(); break;
        }
        return true;
    }
    private void Move(int d) => _row = (_row + d + InputBindings.Buttons.Length) % InputBindings.Buttons.Length;
    private void BeginCapture() { _capture = true; _armed = false; _status = ""; }
    public void Click(int x, int y)
    {
        if (!Open) return;
        if (_display is not null) { _display.Click(x, y); return; }
        if (y >= 176) { if (x < 128) { Commit(InputBindings.Defaults()); _capture = false; } else Toggle(); return; }
        int row = (y - 8) / 14;
        if (y < 8 || row >= InputBindings.Buttons.Length || x < 64) return;
        _row = row; _column = x < 151 ? 0 : 1; BeginCapture();
    }
    public void Poll(HashSet<ControllerButton> held)
    {
        var pressed = held.Where(c => !_previous.Contains(c)).ToArray();
        _previous = held;
        if (!Open) return;
        if (_display is { } display)
        {
            if (pressed.Contains(ControllerButton.B)) display.Key(0x1B);
            else if (pressed.Contains(ControllerButton.A)) display.Key(0x0D);
            else if (pressed.Contains(ControllerButton.Up)) display.Key(0x26);
            else if (pressed.Contains(ControllerButton.Down)) display.Key(0x28);
            else if (pressed.Contains(ControllerButton.Left)) display.Key(0x25);
            else if (pressed.Contains(ControllerButton.Right)) display.Key(0x27);
            return;
        }
        if (_capture)
        {
            if (_column != 1) return;
            if (!_armed) { if (held.Count == 0) _armed = true; return; }
            if (pressed.Length == 1)
            {
                var next = Bindings.Copy(); next.BindController(InputBindings.Buttons[_row], pressed[0]);
                Commit(next); _capture = false;
            }
            return;
        }
        if (pressed.Contains(ControllerButton.Up)) Move(-1);
        if (pressed.Contains(ControllerButton.Down)) Move(1);
        if (pressed.Contains(ControllerButton.Left)) _column = 0;
        if (pressed.Contains(ControllerButton.Right)) _column = 1;
        if (pressed.Contains(ControllerButton.A)) BeginCapture();
        if (pressed.Contains(ControllerButton.B)) Toggle();
    }
    private void Commit(InputBindings next)
    {
        try { next.Save(path); Bindings = next; _status = "Saved"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { _status = "Save failed; bindings unchanged"; log("Input bindings: " + ex.Message); }
    }
    public LayoutFamily Family { get; set; } = LayoutFamily.Xbox;
    public string PlayStatus { get; set; } = "";
    public void Draw(IScreen top, IScreen bottom, bool connected)
    {
        top.Brightness = bottom.Brightness = 0;
        top.Clear(0xFF172232); bottom.Clear(0xFF172232);
        if (_display is not null) { _display.Draw(top, bottom); return; }
        ControllerLayouts.Draw(top, Family, 136, 8);
        top.DrawText(8, 8, "CONTROLS   F7 Display", 0xFF8AD5FF);
        top.DrawText(8, 27, connected ? Family.ToString() : $"{Family} preview");
        top.DrawText(8, 45, "F2   Reset bindings");
        top.DrawText(8, 62, "F3   Button artwork");
        top.DrawText(8, 87, "F4   Deck     F5   Players     F6   Camera", 0xFF8AD5FF);
        top.DrawText(8, 104, PlayStatus);
        top.DrawText(8, 121, $"Deck editor   Hold {ControllerLayouts.Label(Family, Bindings.Controller[PadButtons.L])} for shortcuts");
        top.DrawText(8, 138, "Battle   L3 deck, right stick + R3 tap");
        top.DrawText(8, 155, $"Enter / {ControllerLayouts.Label(Family, ControllerButton.A)} edits     Esc / F1 closes");
        top.DrawText(8, 172, _capture ? (_column == 0 ? "Press new keyboard key..." : "Release pad, then press input...") :
            _status == "" ? "Game              Keyboard         Controller" : _status, 0xFFFFD580);
        for (int i = 0; i < InputBindings.Buttons.Length; i++)
        {
            var b = InputBindings.Buttons[i]; int y = 8 + i * 14;
            if (i == _row)
                for (int j = y; j < y + 14; j++)
                    bottom.Pixels.Slice(j * IScreen.Width + (_column == 0 ? 64 : 151), _column == 0 ? 87 : 105).Fill(0xFF345779);
            bottom.DrawText(5, y, b.ToString());
            bottom.DrawText(66, y, KeyName(Bindings.Keyboard[b]));
            bottom.DrawText(153, y, ControllerLayouts.Label(Family, Bindings.Controller[b]));
        }
        bottom.DrawText(5, 176, "Restore defaults", 0xFF8AD5FF);
        bottom.DrawText(154, 176, "Close", 0xFF8AD5FF);
    }
    private static string KeyName(int vk)
    {
        if (vk is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A) return ((char)vk).ToString();
        return vk switch { 8 => "Backspace", 9 => "Tab", 13 => "Enter", 32 => "Space",
            37 => "Left", 38 => "Up", 39 => "Right", 40 => "Down",
            16 => "Shift", 17 => "Ctrl", 0xA0 => "LShift", 0xA1 => "RShift",
            0xA2 => "LCtrl", 0xA3 => "RCtrl",
            >= 0x60 and <= 0x69 => "Num " + (vk - 0x60),
            >= 0x70 and <= 0x87 => "F" + (vk - 0x6F), _ => $"VK {vk:X2}" };
    }
}
