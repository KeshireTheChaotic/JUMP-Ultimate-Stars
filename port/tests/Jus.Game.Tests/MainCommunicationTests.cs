using Jus.Game.Engine;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

/// <summary>Scene 43 without other machines (Main_CommunicationAdd 0x02167FCC).</summary>
public sealed class MainCommunicationTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public MainCommunicationTests() => _game = new JusGame(_p, new TestExternals());

    private void Run(MainCommunicationScene s, Func<int, PadButtons> keys, int frames)
    {
        for (int n = 1; n <= frames && !s.Finished; n++)
        {
            _p.Input = InputState.Next(_p.Input, keys(n), false, 0, 0);
            s.Update();
        }
    }

    private static int Lit(IScreen screen) => screen.Pixels.ToArray().Count(c => (c & 0xFFFFFF) != 0);

    /// <summary>"Yes" has the focus (func_0x021BAD18). Without other players the host goes on at once.</summary>
    [Fact]
    public void YesWaitsForTheOthers()
    {
        var s = new MainCommunicationScene(_game);
        Run(s, _ => 0, 30);
        Assert.Equal((0x53, false), (s.Message, s.Waiting));
        Assert.Equal(0, Lit(_p.TopScreen));
        Run(s, n => n == 1 ? PadButtons.A : 0, 15);
        Assert.True(s.Waiting);
        int text = Lit(_p.TopScreen);
        Assert.True(text > 100);
        Run(s, _ => 0, 25);
        Assert.True(Lit(_p.TopScreen) > text);                          // the first dot
        Run(s, _ => 0, 200);
        Assert.True(s.Finished);
        Assert.Equal(0, _game.Globals.Director.ExitCode);
    }

    [Fact]
    public void NoEndsTheCommunication()
    {
        var s = new MainCommunicationScene(_game);
        Run(s, _ => 0, 30);
        Run(s, n => n switch { 1 => PadButtons.Right, 3 => PadButtons.A, _ => 0 }, 70);
        Assert.Equal((0x52, false), (s.Message, s.Waiting));
        Run(s, n => n == 1 ? PadButtons.A : 0, 100);
        Assert.True(s.Finished);
        Assert.Equal(1, _game.Globals.Director.ExitCode);
        Assert.False(_game.Comm.IsOpen);
    }
}
