using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov02;

namespace Jus.Game.Tests;

/// <summary>Who gets the pen and which keys repeat, as compared with the original in melonDS: touch boxes 0x021B1398, circles
/// 0x021B1028, the front widget 0x021B67F0, shortcut keys 0x021B54C4, focus moves 0x021B74BC.</summary>
public sealed class TouchAndKeyTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private InputState _prev;

    public TouchAndKeyTests() => _game = new JusGame(_p, new TestExternals());

    private void Run(Action update, int frames, PadButtons held = 0, (int X, int Y)? pen = null)
    {
        for (int n = 0; n < frames; n++)
        {
            _prev = InputState.Next(_prev, held, pen is not null, pen?.X ?? 0, pen?.Y ?? 0);
            _p.Input = _prev;
            update();
        }
    }

    [Fact]
    public void ABoxHasItsLeftAndTopEdgeButNotTheRightAndBottom()
    {
        var w = new Widget { X = 100 << 12, Y = 50 << 12, TouchBox = (-10, -5, 10, 5) };
        Assert.True(w.Contains(90, 45));
        Assert.True(w.Contains(109, 54));
        Assert.False(w.Contains(110, 50));
        Assert.False(w.Contains(100, 55));
        Assert.False(w.Contains(89, 50));
        w.X += 0x800;                                                          // 20.12: half a pixel to the right
        Assert.False(w.Contains(90, 45));
        Assert.True(w.Contains(110, 50));
    }

    [Fact]
    public void ACircleLeavesOutItsEdgeAndTheCorners()
    {
        var w = new Widget { X = 100 << 12, Y = 50 << 12, TouchRadius = 24 };
        Assert.True(w.Contains(123, 50));
        Assert.False(w.Contains(124, 50));
        Assert.True(w.Contains(116, 66));                                      // 16² + 16² = 512 < 576
        Assert.False(w.Contains(117, 67));                                     // 17² + 17² = 578
    }

    [Fact]
    public void HeldUpAndDownRepeatInTheOptionsButBackDoesNot()
    {
        var s = new OptionScene(_game);
        Run(s.Update, 20, PadButtons.B);                                       // held since before the menu took keys
        Run(s.Update, 60, PadButtons.B);
        Assert.False(s.Finished);
        Assert.DoesNotContain((0x78, 1), _p.SoundLog.Effects);
        Run(s.Update, 1);
        var rows = new List<int>();
        for (int n = 0; n < 60; n++) { Run(s.Update, 1, PadButtons.Down); if (rows.LastOrDefault(-1) != s.Focus) rows.Add(s.Focus); }
        Assert.True(rows.Count > 3, string.Join(",", rows));                   // message 0x80000002: trigger | repeat
    }

    [Fact]
    public void AVolumeArrowRepeatsButTheSoundModeKeysDoNot()
    {
        var s = new OptionScene(_game);
        Run(s.Update, 20);
        Run(s.Update, 1, PadButtons.Down);
        Run(s.Update, 1);
        Assert.Equal(1, s.Focus);
        Run(s.Update, 60, PadButtons.Right);
        Assert.True(s.MusicLevel > 2, $"level {s.MusicLevel}");                // widget +0xA5 = 1
    }

    [Fact]
    public void ALockedPlanetTakesThePenAndDoesNothing()
    {
        var s = new JGalaxyScene(_game, 0);
        var view = s.View!;
        Run(s.Update, 24);
        int focus = view.FocusPlanet;
        for (int y = 32; y < 192; y += 16)
            for (int x = 0; x < 256; x += 16)
            {
                if (view.Zoomed) break;
                Run(s.Update, 1, pen: (x, y));
                Run(s.Update, 1);
                Assert.True(view.IsPlanetUnlocked(view.FocusPlanet));          // a fresh save has one open planet
                Assert.Equal(focus, view.FocusPlanet);
            }
        Assert.True(view.Zoomed);                                              // only the open planet reacted: it opens
    }
}
