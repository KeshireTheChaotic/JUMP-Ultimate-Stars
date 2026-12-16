using Jus.Game;
using Jus.Game.Scenes.Ov00;
using Jus.Nds;

namespace Jus.Game.Tests;

public sealed class OptionTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public OptionTests() => _game = new JusGame(_p, new TestExternals());

    private int Run(OptionScene s, Func<int, PadButtons>? input = null, int limit = 600, (int X, int Y)? touchAt = null, int touchFrame = -1)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            bool touch = n == touchFrame;
            prev = InputState.Next(prev, input?.Invoke(n) ?? 0, touch, touchAt?.X ?? 0, touchAt?.Y ?? 0);
            _p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    [Fact]
    public void VolumeLevelsMatchTheTableInOverlay0()
    {
        var rom = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds"));
        var ov = rom.Arm9Overlays[0];
        var bytes = rom.ReadOverlay(ov);
        int o = (int)(0x021600FC - ov.RamAddress);
        for (int i = 0; i < 7; i++)
        {
            Assert.Equal(bytes[o + i], OptionScene.Volume(i));
            Assert.Equal(i, OptionScene.Level(bytes[o + i]));
        }
    }

    [Fact]
    public void FadesInShowsTheSoundHelpAndBackLeavesWithCode0()
    {
        var s = new OptionScene(_game);
        Run(s, limit: 20);
        Assert.Equal(0, s.Focus);
        Assert.Equal(0x18, s.Info.Message);
        Assert.False(s.Info.SlidingIn);
        Assert.NotEqual("", s.Info.LineText(0));                     // "Select your audio mode …" from bin/info/jump.bin
        int n = Run(s, n => n == 2 ? PadButtons.B : 0);
        Assert.True(n > 0);
        Assert.Equal(0, _game.Globals.Director.ExitCode);
        Assert.Contains((0x78, 1), _p.SoundLog.Effects);
        Assert.DoesNotContain(_game.Globals.Save.Dirty, d => d.Offset is 0x8D8 or 0x8DC or 0x8DD or 0x8DE);   // nothing changed
    }

    [Fact]
    public void RowsChangeTheSettingsAndLeavingStoresThem()
    {
        var s = new OptionScene(_game);                               // fresh save: stereo, volume levels 0
        var keys = new Dictionary<int, PadButtons>
        {
            [20] = PadButtons.Right,                                  // row 0: mono
            [22] = PadButtons.Down,                                   // row 1
            [24] = PadButtons.Right, [26] = PadButtons.Right,         // music 2
            [28] = PadButtons.Down,                                   // row 2
            [30] = PadButtons.Right, [32] = PadButtons.Left, [34] = PadButtons.Right, [36] = PadButtons.Right,  // effects 2
        };
        Run(s, n => keys.GetValueOrDefault(n), limit: 40);
        Assert.True(s.Mono);
        Assert.Equal(2, s.MusicLevel);
        Assert.Equal(2, s.EffectLevel);
        Assert.Equal(2, s.Focus);
        Assert.Equal(0x1A, s.Info.Message);
        Assert.True(Run(s, n => n == 2 ? PadButtons.B : 0) > 0);
        var save = _game.Globals.Save;
        Assert.Equal(0x100000u, save.ProgressFlags & 0x100000);
        Assert.Equal(0x2B, save.Image.Data[0x8DC]);
        Assert.Equal(0x2B, save.Image.Data[0x8DD]);
        Assert.True(save.AutoSaveRequested);
    }

    [Fact]
    public void UpWrapsAndTouchingAnArrowFocusesItsRow()
    {
        var s = new OptionScene(_game);
        Run(s, n => n == 20 ? PadButtons.Up : 0, limit: 21);
        Assert.Equal(4, s.Focus);
        Assert.Equal(0x1C, s.Info.Message);
        Run(s, touchAt: (0xC4 + 4, 0x46), touchFrame: 2, limit: 3);  // music "+" at (196, 70)
        Assert.Equal(1, s.Focus);
        Assert.Equal(1, s.MusicLevel);
    }

    [Fact]
    public void EraseDataOnAFreshSaveOnlyOffersTheLastRowsAndAsksTwice()
    {
        var s = new OptionScene(_game);
        Run(s, n => n switch { 20 => PadButtons.Up, 22 => PadButtons.A, _ => 0 }, limit: 50);
        var sub = Assert.IsType<SaveDeleteScreen>(s.SubScreen);
        Assert.False(sub.IsEnabled(0));
        Assert.False(sub.IsEnabled(3));
        Assert.Equal(4, sub.Selected);                                // first enabled row
        Assert.Equal(0x21, s.Info.Message);
        Run(s, n => n == 2 ? PadButtons.A : 0, limit: 3);
        Assert.Equal(0x79, sub.ConfirmMessage);
        Run(s, _ => 0, limit: 12);
        Run(s, n => n switch { 1 => PadButtons.Left, 3 => PadButtons.A, _ => 0 }, limit: 20);
        int n = Run(s, n => n switch { 14 => PadButtons.Left, 16 => PadButtons.A, _ => 0 });
        Assert.True(n > 0);
        Assert.Equal(5, _game.Globals.Director.ExitCode);             // erase everything
    }

    [Fact]
    public void EraseDataBackReturnsToTheMenu()
    {
        var s = new OptionScene(_game);
        Run(s, n => n switch { 20 => PadButtons.Up, 22 => PadButtons.A, 50 => PadButtons.B, _ => 0 }, limit: 80);
        Assert.Null(s.SubScreen);
        Assert.Equal(4, s.Focus);
        Assert.Equal(0x1C, s.Info.Message);
        Assert.Equal(0, s.DimLevel);
    }

    [Fact]
    public void HelperListWithNoHelpersHoldsJumpAndClose()
    {
        var s = new OptionScene(_game);
        var keys = new Dictionary<int, PadButtons> { [20] = PadButtons.Down, [22] = PadButtons.Down, [24] = PadButtons.Down, [26] = PadButtons.A };
        Run(s, n => keys.GetValueOrDefault(n), limit: 50);
        var sub = Assert.IsType<InfoCharaScreen>(s.SubScreen);
        Assert.Equal([0], sub.Entries);
        Assert.Equal(0x24, s.Info.Message);
        Run(s, n => n == 2 ? PadButtons.A : 0, limit: 40);           // choose Jump
        Assert.Null(s.SubScreen);
        Assert.Equal(0, s.Helper);
        Assert.Equal(0x1B, s.Info.Message);
    }

    [Fact]
    public void RunsWithThePlayersSave()
    {
        var p = new FakePlatformWithSave(new BytesSave(SaveTests.RealSave()));
        var game = new JusGame(p, new TestExternals());
        game.Start();
        var s = new OptionScene(game);
        var prev = default(InputState);
        for (int n = 0; n < 30; n++) { p.Input = prev = InputState.Next(prev, 0, false, 0, 0); s.Update(); }
        Assert.Equal(game.Globals.Save.Image.Data[0x8DE], (byte)s.Helper);
        Assert.Contains(p.BottomScreen.Pixels.ToArray(), c => c != 0xFF000000);
        Assert.Contains(p.TopScreen.Pixels.ToArray(), c => c != 0xFF000000);
    }
}
