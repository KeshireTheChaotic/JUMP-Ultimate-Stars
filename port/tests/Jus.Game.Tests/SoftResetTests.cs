using Jus.Game;
using Jus.Game.Scenes;

namespace Jus.Game.Tests;

public sealed class SoftResetTests
{
    [Fact]
    public void SoftResetRebootsWithFreshGlobalsAndReloadsTheSave()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        game.Start();
        for (int i = 0; i < 5; i++) game.Frame();
        var oldSession = game.Globals.Session;
        game.Globals.Session.Unk00 = 5;
        game.Globals.Director.MenuCursor = 3;
        game.Globals.SoftResetEnabled = false;
        int loads = p.Logs.Count(l => l.StartsWith("save:"));

        game.RequestSoftReset();
        game.Frame();

        Assert.Equal(1, p.SoundLog.StopAlls);                              // FUN_02073410
        Assert.NotSame(oldSession, game.Globals.Session);                  // .bss cleared by the reboot
        Assert.Equal(0, game.Globals.Session.Unk00);
        Assert.Equal(0, game.Globals.Director.MenuCursor);
        Assert.Equal(loads + 1, p.Logs.Count(l => l.StartsWith("save:"))); // boot path ran again (RecordLoad)
        Assert.Equal(0, game.Globals.Director.SceneId);
        Assert.IsType<Scenes.Ov00.CopyrightScene>(game.Director.Current);
    }
}
