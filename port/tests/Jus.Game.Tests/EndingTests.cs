using Jus.Game;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Tests;

public sealed class EndingTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public EndingTests() => _game = new JusGame(_p, new TestExternals());

    private int Run(EndingScene s, Func<int, PadButtons>? input = null, int limit = 6000)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, input?.Invoke(n) ?? 0, false, 0, 0);
            _p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    [Fact]
    public void StartSkipsToTheCopyrightOnlyAfterTheEndingWasSeen()
    {
        var s = new EndingScene(_game);
        Run(s, n => n == 20 ? PadButtons.Start : 0, limit: 60);
        Assert.Equal(0, s.Part);                                     // flag 8 clear: no skip

        _game.Globals.Save.ProgressFlags |= 8;
        var t = new EndingScene(_game);
        Run(t, n => n == 20 ? PadButtons.Start : 0, limit: 60);
        Assert.Equal(2, t.Part);
        Assert.NotNull(t.Copyright);
    }

    [Fact]
    public void CopyrightStripsScrollUpAndTheSceneEnds()
    {
        _game.Globals.Save.ProgressFlags |= 8;
        var s = new EndingScene(_game);
        Run(s, n => n == 20 ? PadButtons.Start : 0, limit: 60);      // part 2 started (fade-in done after 17 frames)
        var c = s.Copyright!;
        int y0 = c.StripY(0);
        Run(s, limit: 2);
        Assert.Equal(y0 - 0x1000, c.StripY(0));                       // 0.5 px per frame
        Assert.True(c.StripVisible(0));
        Assert.False(c.StripVisible(4));
        Assert.Contains(_p.BottomScreen.Pixels.ToArray(), px => px != 0xFF000000);
        int n = Run(s);
        // the last strip starts at y = 1216 and is hidden below −256: 2944 frames, then the fade out
        Assert.InRange(n, 2900, 3000);
    }
}
