using Jus.Game;
using Jus.Game.Scenes.Ov03;

namespace Jus.Game.Tests;

public sealed class JArenaTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public JArenaTests() => _game = new JusGame(_p, new TestExternals());

    private int Run(JArenaScene s, Func<int, PadButtons>? input = null, int limit = 600, (int X, int Y)? touchAt = null, int touchFrame = -1)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, input?.Invoke(n) ?? 0, n == touchFrame, touchAt?.X ?? 0, touchAt?.Y ?? 0);
            _p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    private JArenaTopMenu Menu(JArenaScene s) => Assert.IsType<JArenaTopMenu>(s.CurrentJob);

    [Fact]
    public void JobSwitchRules()
    {
        Assert.True(JArenaScene.LeavesScene(0x20));
        Assert.False(JArenaScene.LeavesScene(1));
        Assert.Equal(0x34, JArenaScene.JobMusic(0));
        Assert.Equal(-1, JArenaScene.JobMusic(5));
    }

    [Fact]
    public void BothScreensAreDrawn()
    {
        var s = new JArenaScene(_game, 0);
        Run(s, limit: 40);
        var bottom = _p.BottomScreen.Pixels.ToArray();
        var top = _p.TopScreen.Pixels.ToArray();
        Assert.True(bottom.Distinct().Count() > 8);
        Assert.True(top.Distinct().Count() > 8);
    }
}
