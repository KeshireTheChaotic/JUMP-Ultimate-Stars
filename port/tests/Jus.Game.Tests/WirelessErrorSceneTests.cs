using Jus.Game;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

public sealed class WirelessErrorSceneTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WirelessErrorShowsOriginalArtAndWaitsForAcknowledgement(bool touch)
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var scene = new WirelessErrorScene(game);
        game.Globals.Director.ExitCode = 99;
        for (int i = 0; i < 30; i++) scene.Update();
        Assert.False(scene.Finished);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count() > 1);
        Assert.Contains((0x78, 0xB), p.SoundLog.Effects);
        p.Input = InputState.Next(default, PadButtons.B, false, 0, 0);
        for (int i = 0; i < 30; i++) scene.Update();
        Assert.False(scene.Finished);
        Assert.Equal(99, game.Globals.Director.ExitCode);
        p.Input = InputState.Next(default, touch ? 0 : PadButtons.A, touch, 128, 96);
        scene.Update();
        p.Input = default;
        for (int i = 0; i < 30; i++) scene.Update();
        Assert.True(scene.Finished);
        Assert.Equal(0, game.Globals.Director.ExitCode);
    }
}
