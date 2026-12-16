using Jus.Game.Assets;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class ArenaMissionTryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissionListUsesSaveFlagsAndReturnsOriginalExitCode(bool confirm)
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var save = game.Globals.Save.Image.Data;
        Array.Clear(save,0xA80,16);
        save[0xA80] = 0x05;
        save[0xA88] = 0x04;
        var scene = new JArenaMissionTryScene(game,0);
        Assert.Equal(new[] {0,2},scene.MissionIds);
        Assert.False(scene.IsNew(0));
        Assert.True(scene.IsNew(2));
        void Frames(int n,PadButtons key=0)
        {
            for(int i=0;i<n;i++)
            {
                p.Input=InputState.Next(p.Input,key,false,0,0);
                scene.Update();
            }
        }
        Frames(40);
        Assert.True(scene.InputEnabled);
        Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>2);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>2);
        Frames(1,PadButtons.Down); Frames(1);
        Assert.Equal(2,scene.SelectedMission);
        Frames(1,confirm?PadButtons.A:PadButtons.B);
        Frames(40);
        Assert.True(scene.Finished);
        Assert.Equal(confirm?0x101:1,game.Globals.Director.ExitCode);
        if(confirm)
        {
            var res=new ResourceManager(p.Assets);
            res.Mount("jgalaxy/jgalaxy.aar");
            var r=MissionDataFile.Load(res,0).Record(2);
            Assert.Equal(2,game.Globals.Stage.Raw[0]);
            Assert.Equal(r[0x75],game.Globals.Battle.I32(0xC));
            Assert.Equal(r[0x76],game.Globals.Battle.I32(0x10));
        }
    }

    [Fact]
    public void EmptyListCanBeCancelledWithoutApplyingMission()
    {
        var p = new FakePlatform();
        var game = new JusGame(p,new TestExternals());
        Array.Clear(game.Globals.Save.Image.Data,0xA80,16);
        var scene=new JArenaMissionTryScene(game,0);
        for(int i=0;i<40;i++) scene.Update();
        Assert.Equal(-1,scene.SelectedMission);
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);
        scene.Update();
        Assert.False(scene.Finished);
        p.Input=InputState.Next(p.Input,PadButtons.B,false,0,0);
        scene.Update();
        for(int i=0;i<40;i++) scene.Update();
        Assert.True(scene.Finished);
        Assert.Equal(0,game.Globals.Director.ExitCode);
    }
}
