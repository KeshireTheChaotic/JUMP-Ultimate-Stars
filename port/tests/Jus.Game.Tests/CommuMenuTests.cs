using Jus.Game;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

public sealed class CommuMenuTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private readonly NoCommLink _comm = new();

    public CommuMenuTests() => _game = new JusGame(_p, new TestExternals());

    private int Run(ISceneTask s, Func<int, PadButtons>? input = null, int limit = 600, (int X, int Y)? touchAt = null, int touchFrame = -1)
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

    private CommuMenuTopPage Top(CommuMenuScene s)
    {
        Run(s, limit: 1);
        return Assert.IsType<CommuMenuTopPage>(s.CurrentPage);
    }

    [Fact]
    public void FreshEntryOpensTheTopPageWithTheFirstPanel()
    {
        var s = CommuMenuScene.Create35(_game, _comm);
        var top = Top(s);
        Assert.Equal(1, _comm.MemoryManagerUsers);
        Run(s, limit: 40);
        Assert.Equal(4, top.Focus);
        Assert.True(top.PanelVisible(3));
        Assert.False(top.PanelVisible(4));
        Assert.Empty(_p.SoundLog.Effects);                 // no move sound while starting up
        // the bottom screen is drawn (BG + sprites), not left black
        Assert.True(_p.BottomScreen.Pixels.ToArray().Distinct().Count() > 16);
    }

    [Fact]
    public void BackLeavesWithExitCode0()
    {
        var s = CommuMenuScene.Create35(_game, _comm);
        Run(s, limit: 40);
        int n = Run(s, n => n == 2 ? PadButtons.B : 0);
        Assert.True(n > 0);
        Assert.Equal(0, _game.Globals.Director.ExitCode);
        Assert.Contains((0x78, 1), _p.SoundLog.Effects);
        Assert.Equal(0, _comm.MemoryManagerUsers);         // released (code not 9/14/15)
    }

    [Fact]
    public void DownMovesToThePanel2ItemAndThirdItemEndsWithCode1()
    {
        var s = CommuMenuScene.Create35(_game, _comm);
        var top = Top(s);
        Run(s, limit: 40);
        Run(s, n => n == 2 ? PadButtons.Down : 0, limit: 40);
        Assert.Equal(5, top.Focus);
        Assert.True(top.PanelVisible(4));
        Assert.False(top.PanelVisible(3));
        Assert.Contains((0x78, 3), _p.SoundLog.Effects);
        Run(s, n => n == 2 ? PadButtons.Down : 0, limit: 3);
        Assert.Equal(6, top.Focus);
        Assert.True(Run(s, n => n == 2 ? PadButtons.A : 0) > 0);
        Assert.Equal(1, _game.Globals.Director.ExitCode);
    }

    [Fact]
    public void DownloadPageFindsNobodyAndReturnsToTheItem()
    {
        var s = CommuMenuScene.Create35(_game, _comm);
        var top = Top(s);
        Run(s, limit: 40);
        Run(s, n => n switch { 2 => PadButtons.A, 4 => PadButtons.Down, 6 => PadButtons.Down, 8 => PadButtons.A, _ => 0 }, limit: 60);
        var stub = Assert.IsType<CommuStubPage>(s.CurrentPage);
        Assert.Equal(6, stub.PageIndex);                   // CommuMenuDwldMemberEnt
        Assert.Equal(3, s.Arg14);
        Run(s, n => n == 30 ? PadButtons.B : 0, limit: 80);
        var back = Assert.IsType<CommuMenuTopPage>(s.CurrentPage);
        Run(s, limit: 40);
        Assert.Equal(10, back.Focus);                       // +0x14 = 3 → item id 10
        Assert.False(s.Finished);
    }

    [Fact]
    public void Scene35EntryCodes()
    {
        Assert.Equal((1, 0, 0, 0), CommuMenuScene.Scene35Entry(0));
        Assert.Equal((2, 1, 0, 0), CommuMenuScene.Scene35Entry(3));
        Assert.Equal((0x13, 7, 4, 0), CommuMenuScene.Scene35Entry(11));
        Assert.Equal((0xE, 6, 0, 2), CommuMenuScene.Scene35Entry(15));
    }
}
