using Jus.Game.Scenes.Ov03;

namespace Jus.Game.Tests;

/// <summary>The J Arena top menu has empty touch boxes (0x0215DB50 / 0x0215DB58), so touching it does nothing.</summary>
public sealed class JArenaMenuTouchTests
{
    private static int Run(JArenaScene s, FakePlatform p, Func<int, PadButtons> keys, (int X, int Y)? touch = null, int touchFrame = -1, int limit = 120)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, keys(n), touch is not null && n == touchFrame, touch?.X ?? 0, touch?.Y ?? 0);
            p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    [Fact]
    public void TouchOnTheMenuDoesNothing()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        var s = new JArenaScene(g, 0);
        Assert.Equal(-1, Run(s, p, _ => 0, (JArenaTopMenu.ItemX, JArenaTopMenu.ItemYOf(3)), 18));
        Assert.Equal(-1, Run(s, p, _ => 0, (240, 184), 5));
        Assert.Empty(p.SoundLog.Effects);
    }

}
