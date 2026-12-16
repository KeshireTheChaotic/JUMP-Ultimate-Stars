using Jus.Game;
using Jus.Host;

namespace Jus.Game.Tests;

public sealed class HostInputTests
{
    [Fact]
    public void DefaultsPreserveKeyboardAndNintendoFacePositions()
    {
        var b = InputBindings.Defaults();
        Assert.True(InputBindings.IsValid(b));
        Assert.Equal(PadButtons.A | PadButtons.Left | PadButtons.Start, b.Map(new HashSet<int> {'X', 0x25, 13}, new HashSet<ControllerButton>()));
        Assert.Equal(PadButtons.A | PadButtons.B | PadButtons.X | PadButtons.Y,
            b.Map(new HashSet<int>(), new HashSet<ControllerButton> { ControllerButton.B, ControllerButton.A, ControllerButton.Y, ControllerButton.X }));
    }
    [Fact]
    public void DevicesCombineAndReleaseIndependently()
    {
        var b = InputBindings.Defaults();
        var state = InputState.Next(default, b.Map(new HashSet<int>{'X'}, new HashSet<ControllerButton>{ControllerButton.B}), false, 0, 0);
        Assert.Equal(PadButtons.A, state.Trigger);
        state = InputState.Next(state, b.Map(new HashSet<int>(), new HashSet<ControllerButton>{ControllerButton.B}), false, 0, 0);
        Assert.Equal(PadButtons.A, state.Held);
        Assert.Equal(PadButtons.None, state.Release | state.Trigger);
        state = InputState.Next(state, b.Map(new HashSet<int>(), new HashSet<ControllerButton>()), false, 0, 0);
        Assert.Equal(PadButtons.A, state.Release);
    }
    [Fact]
    public void RebindSwapsAndExplicitStickBindingOverridesAlias()
    {
        var b = InputBindings.Defaults();
        b.BindKey(PadButtons.A, 'Z');
        Assert.Equal((int)'X', b.Keyboard[PadButtons.B]);
        b.BindController(PadButtons.A, ControllerButton.A);
        Assert.Equal(ControllerButton.B, b.Controller[PadButtons.B]);
        Assert.Equal(PadButtons.Left, b.Map(new HashSet<int>(), new HashSet<ControllerButton>{ControllerButton.StickLeft}));
        b.BindController(PadButtons.A, ControllerButton.StickLeft);
        Assert.Equal(PadButtons.A, b.Map(new HashSet<int>(), new HashSet<ControllerButton>{ControllerButton.StickLeft}));
        Assert.True(InputBindings.IsValid(b));
        Assert.Throws<ArgumentException>(() => b.BindKey(PadButtons.A, 0x70));
    }
    [Fact]
    public void ControllerDecodesDigitalAndAnalogInputs()
    {
        var pad = new XInputController.Gamepad { Buttons = 0x1102, LX = -16000, LY = 15999, LeftTrigger = 127, RightTrigger = 128 };
        var actual = XInputController.Decode(pad);
        Assert.True(actual.SetEquals(new[] { ControllerButton.A, ControllerButton.LeftShoulder, ControllerButton.Down, ControllerButton.StickLeft, ControllerButton.RightTrigger }));
        Assert.Empty(XInputController.Decode(default));
    }
    [Fact]
    public void BindingsPersistAndInvalidFileFallsBack()
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        string path = Path.Combine(dir, "controls.json");
        try
        {
            var b = InputBindings.Defaults();
            b.BindKey(PadButtons.A, 'C'); b.BindController(PadButtons.R, ControllerButton.RightTrigger);
            b.Save(path);
            var loaded = InputBindings.Load(path, _ => {});
            Assert.Equal((int)'C', loaded.Keyboard[PadButtons.A]);
            Assert.Equal(ControllerButton.RightTrigger, loaded.Controller[PadButtons.R]);
            File.WriteAllText(path, "{ broken");
            Assert.Equal((int)'X', InputBindings.Load(path, _ => {}).Keyboard[PadButtons.A]);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
    [Fact]
    public void PanelCapturesAfterNeutralAndPersists()
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        string path = Path.Combine(dir, "controls.json");
        try
        {
            var panel = new ControlsPanel(path, _ => {});
            panel.Toggle();
            panel.Click(80, 8 + 4*14); // DS A keyboard
            panel.Key('C');
            Assert.Equal((int)'C', panel.Bindings.Keyboard[PadButtons.A]);
            panel.Click(160, 8 + 4*14);
            panel.Poll(new() { ControllerButton.A }); // held before capture; ignored
            Assert.Equal(ControllerButton.B, panel.Bindings.Controller[PadButtons.A]);
            panel.Poll(new()); panel.Poll(new() { ControllerButton.RightTrigger });
            Assert.Equal(ControllerButton.RightTrigger, panel.Bindings.Controller[PadButtons.A]);
            panel.Click(80, 8 + 4*14);
            panel.Key(0x1B); // cancel capture only
            Assert.True(panel.Open);
            panel.Key(0x71); // restore defaults
            Assert.Equal((int)'X', InputBindings.Load(path, _ => {}).Keyboard[PadButtons.A]);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
