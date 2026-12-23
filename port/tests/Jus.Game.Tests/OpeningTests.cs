using Jus.Game;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Tests;

public sealed class OpeningTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public OpeningTests() => _game = new JusGame(_p, new TestExternals());

    private int Run(OpeningScene s, Func<int, PadButtons>? input = null, int limit = 4000, Func<int, bool>? stop = null)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, input?.Invoke(n) ?? 0, false, 0, 0);
            _p.Input = prev;
            s.Update();
            if (s.Finished || (stop?.Invoke(n) ?? false)) return n;
        }
        return -1;
    }

    [Fact]
    public void PlaysTheWholeMovieThenFadesOutAndMarksItSeen()
    {
        var s = new OpeningScene(_game);
        int n = Run(s);
        Assert.Equal(1715, s.MovieFrame);
        // 1715 frames at 30 fps on a 59.8261 Hz display, plus the 9-step fade
        Assert.InRange(n, 3395, 3415);
        Assert.Equal(0, _game.Globals.Director.ExitCode);
        Assert.Equal(1u, _game.Globals.Save.ProgressFlags & 1);
        Assert.Equal(-16, _p.TopScreen.Brightness);
    }

    [Fact]
    public void StartsDarkAndRampsUp()
    {
        var s = new OpeningScene(_game);
        Run(s, limit: 1);
        Assert.Equal(-16, _p.TopScreen.Brightness);          // first vblank applies the starting level
        Run(s, limit: 8);
        Assert.Equal(0, _p.TopScreen.Brightness);
        Assert.Equal(0, _p.BottomScreen.Brightness);
    }

    [Fact]
    public void LogoGivesWayToSpaceAfterAbout76MovieFrames()
    {
        var s = new OpeningScene(_game);
        Run(s, stop: _ => s.SkipEnabled);
        Assert.InRange(s.MovieFrame, 82, 96);
        Assert.Equal(-16, _p.BottomScreen.Brightness);       // bottom ramped to black meanwhile
        Assert.Equal(0, _p.TopScreen.Brightness);            // the movie stays visible
    }

    [Fact]
    public void SkipOnlyAfterTheOpeningWasSeen()
    {
        var first = new OpeningScene(_game);
        Run(first, n => n % 50 == 0 ? PadButtons.A : 0, stop: n => n == 600);
        Assert.False(first.Finished);                        // flag clear: A does nothing

        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        game.Globals.Save.SetProgressFlags(1, false);
        var again = new OpeningScene(game);
        var prev = default(InputState);
        int n = 0;
        while (!again.Finished && n < 600)
        {
            n++;
            prev = InputState.Next(prev, n == 300 ? PadButtons.Start : 0, false, 0, 0);
            p.Input = prev;
            again.Update();
        }
        Assert.True(again.Finished);
        Assert.InRange(n, 300, 300 + 12);                    // next movie frame + 9-step fade
        Assert.True(again.MovieFrame < 200);
    }

    [Fact]
    public void StylusDrawsOnTheBottomScreenWithThePenColours()
    {
        var s = new OpeningScene(_game);
        Run(s, stop: _ => s.MovieFrame >= 110);
        var prev = _p.Input;
        void Step(PadButtons b, bool touch, int x, int y)
        {
            prev = InputState.Next(prev, b, touch, x, y);
            _p.Input = prev;
            s.Update();
        }
        // drag from (50,60) to (90,60), then lift; movie frames come every ~2 display frames
        for (int x = 50; x <= 90; x += 4) { Step(0, true, x, 60); Step(0, true, x, 60); }
        Step(0, false, 0, 0); Step(0, false, 0, 0);
        Assert.Equal(0xB1, s.BitmapAt(70, 60));
        Assert.Equal(0xB1, s.BitmapAt(70, 59));                // 2x2 brush
        Assert.Equal(0, s.BitmapAt(70, 70));
        // hold L for 4 display frames (≥ one movie frame), release, press again
        for (int i = 0; i < 4; i++) Step(PadButtons.L, false, 0, 0);
        for (int i = 0; i < 4; i++) Step(0, false, 0, 0);
        Assert.Equal(0xB2, s.Pen);                              // L: next colour
        for (int i = 0; i < 4; i++) Step(PadButtons.R, false, 0, 0);
        for (int i = 0; i < 4; i++) Step(0, false, 0, 0);
        for (int i = 0; i < 4; i++) Step(PadButtons.R, false, 0, 0);
        Assert.Equal(0xB9, s.Pen);                              // R twice: previous colour, wrapping
    }

    /// <summary>The stylus path along a stored figure: 4 pixels per sample.</summary>
    private static List<(short X, short Y)> Path(PassMark pass, StrokeRecognizer.Entry figure, int dx = 0, int dy = 0)
    {
        var path = new List<(short, short)>();
        var corners = pass.Points.AsSpan(figure.FirstPoint, figure.PointCount - 1);
        for (int i = 1; i < corners.Length; i++)
        {
            var (a, b) = (corners[i - 1], corners[i]);
            int n = Math.Max(1, (int)(Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) / 4));
            for (int k = i == 1 ? 0 : 1; k <= n; k++)
                path.Add(((short)(a.X + (b.X - a.X) * k / n + dx), (short)(a.Y + (b.Y - a.Y) * k / n + dy)));
        }
        return path;
    }

    [Fact]
    public void AngleTableIsTheArctangent()
    {
        Assert.Equal(0, StrokeRecognizer.Fx.AtanEntry(0));
        Assert.Equal(81, StrokeRecognizer.Fx.AtanEntry(1));
        Assert.Equal(8192, StrokeRecognizer.Fx.AtanEntry(128));
        Assert.Equal(0x2000, StrokeRecognizer.Fx.Atan2(5, 5));
        Assert.Equal(0xA000, StrokeRecognizer.Fx.Atan2(-5, -5));
        Assert.InRange(StrokeRecognizer.Fx.Atan2(0x1A82, 0x4000), 0x0FC0, 0x1040);
        Assert.Equal(5 << 12, StrokeRecognizer.Fx.Sqrt(25 << 12));
        Assert.Equal(0x1000 / 3, StrokeRecognizer.Fx.Div(1, 3));
    }

    [Fact]
    public void EveryStoredFigureIsRecognisedWhenDrawnInItsPlace()
    {
        var pass = new PassMark(_p.Assets);
        Assert.Equal(6, pass.Figures.Count);
        var results = new List<int>();
        pass.Recognized += results.Add;
        foreach (var figure in pass.Figures)
            foreach (var (dx, dy) in new[] { (0, 0), (3, -2) })                      // a little beside it, too
            {
                results.Clear();
                pass.Reset();
                foreach (var (x, y) in Path(pass, figure, dx, dy)) pass.Feed(x, y, true);
                Assert.Empty(results);                                              // only when the stylus is lifted
                pass.Feed(0, 0, false);
                Assert.Equal([pass.ResultOf(figure.Code)], results);
            }
        Assert.Equal([0, 1, 2, 3, 4, 5], pass.Figures.Select(f => pass.ResultOf(f.Code)).Order());
    }

    [Fact]
    public void OtherDrawingsAreNoPasswordAndBlockTheNextUntilTheReset()
    {
        var pass = new PassMark(_p.Assets);
        int hits = 0;
        pass.Recognized += _ => hits++;
        for (int i = 0; i < 40; i++) pass.Feed(20 + i, 20 + i % 3, true);
        pass.Feed(0, 0, false);
        Assert.Equal(0, hits);
        foreach (var (x, y) in Path(pass, pass.Figures[0])) pass.Feed(x, y, true);
        pass.Feed(0, 0, false);
        Assert.Equal(0, hits);                                                      // still blocked
        pass.Reset();
        pass.Feed(100, 100, true);                                                  // a dot has no line
        pass.Feed(0, 0, false);
        Assert.Equal(0, hits);
        pass.Reset();
        foreach (var (x, y) in Path(pass, pass.Figures[0])) pass.Feed(x, y, true);
        pass.Feed(0, 0, false);
        Assert.Equal(1, hits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADrawnPasswordGivesItsKomaOnce(bool owned)
    {
        var save = _game.Globals.Save;
        var figure = new PassMark(_p.Assets).Figures[0];
        int koma = BitConverter.ToUInt16(_p.Assets.Read("bin/secret.bin"), new PassMark(_p.Assets).ResultOf(figure.Code) * 8 + 4);
        int series = _p.Assets.Read("bin/koma.bin")[koma * 0xC + 4];
        if (owned) save.SetBits(koma, 0x8F4, 0x968);
        save.AutoSaveRequested = false;
        var s = new OpeningScene(_game);
        Run(s, stop: _ => s.MovieFrame >= 125);
        var prev = _p.Input;
        int Steps(int limit, bool touch, int x, int y, Func<bool>? until = null)
        {
            for (int i = 1; i <= limit; i++)
            {
                prev = InputState.Next(prev, 0, touch, x, y);
                _p.Input = prev;
                s.Update();
                if (until?.Invoke() ?? false) return i;
            }
            return limit;
        }
        foreach (var (x, y) in Path(s.Password, figure))
        {
            int frame = s.MovieFrame;
            Steps(6, true, x, y, () => s.MovieFrame > frame);
        }
        Steps(4, false, 0, 0);
        Assert.Equal(!owned, s.Window.Open);
        Assert.True(save.KomaOwned(koma));
        Assert.Equal(!owned, save.AutoSaveRequested);
        if (owned)
        {
            int frame = s.MovieFrame;
            Steps(10, false, 0, 0);
            Assert.True(s.MovieFrame > frame);                                      // the movie goes on
            return;
        }
        Assert.Contains((0x78, 9), _p.SoundLog.Effects);
        Assert.NotEqual(0, BitConverter.ToInt32(save.Image.Data, 0x8E4 + (series >> 5) * 4) & (1 << (series & 31)));
        int stopped = s.MovieFrame;
        Steps(60, false, 0, 0);
        Assert.Equal(stopped, s.MovieFrame);
        Assert.False(s.Finished);
        CommuFriendPagesTests.Snapshot(_p, "opening_password");
        for (int n = 0; n < 120 && !s.Finished; n++)                                 // A closes the window, then the scene ends
        {
            prev = InputState.Next(prev, n % 10 == 0 ? PadButtons.A : 0, false, 0, 0);
            _p.Input = prev;
            s.Update();
        }
        Assert.True(s.Finished);
        Assert.Equal(1, _game.Globals.Director.ExitCode);
    }

    [Fact]
    public void LRSelectStartRequestsASoftReset()
    {
        var logs = _p.Logs;
        _game.Start();
        _game.Globals.Director.SceneId = 1;
        var prev = default(InputState);
        for (int n = 1; n < 60; n++)
        {
            var held = n >= 30 ? (PadButtons)0xC300 : 0;
            prev = InputState.Next(prev, held, false, 0, 0);
            _p.Input = prev;
            _game.Frame();
        }
        Assert.Contains(logs, l => l.StartsWith("soft reset"));
    }
}
