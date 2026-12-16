using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class ArenaMissionResultTests
{
    [Theory]
    [InlineData(0,false)]
    [InlineData(1,true)]
    [InlineData(2,true)]
    public void ArenaResultReadsRecordsRendersAndLeaves(int displayKind,bool cleared)
    {
        var p=new FakePlatform();
        var g=new JusGame(p,new TestExternals());
        var r=new ResourceManager(p.Assets);
        var rules=RuleMessData.Load(r);
        int rule=Enumerable.Range(0,31).First(i=>rules.TimeKind(i)==displayKind);
        var stage=g.Globals.Stage.Raw;
        stage[0]=2;
        stage[8]=(byte)(cleared?1:0);
        stage[0x12]=0;
        g.Globals.Stage.SetI32(0x30,3723);
        BinaryPrimitives.WriteInt32LittleEndian(g.Globals.Battle.Raw.AsSpan(0x10),rule);
        int o=0x70F0+2*12;
        var save=g.Globals.Save.Image.Data;
        BinaryPrimitives.WriteUInt32LittleEndian(save.AsSpan(o),0xC0000000|3723u);
        BinaryPrimitives.WriteUInt32LittleEndian(save.AsSpan(o+4),0x40000000|4500u);
        BinaryPrimitives.WriteUInt32LittleEndian(save.AsSpan(o+8),0);
        var scene=new JArenaMissionResultScene(g);
        Assert.Equal(2,scene.MissionId);
        Assert.Equal(new JArenaMissionResultScene.Record(3723,true),scene.Records[0]);
        Assert.Equal(new JArenaMissionResultScene.Record(4500,false),scene.Records[1]);
        Assert.Equal(new JArenaMissionResultScene.Record(-1,false),scene.Records[2]);
        for(int i=0;i<20;i++)scene.Update();
        Assert.False(scene.NextEnabled);
        p.Clock+=ResultMissionPanel.BannerDelay+TimeSpan.FromMilliseconds(1);
        for(int i=0;i<20;i++)scene.Update();
        Assert.True(scene.NextEnabled);
        Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>2);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>2);
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);
        scene.Update();
        p.Input=InputState.Next(p.Input,0,false,0,0);
        for(int i=0;i<40;i++)scene.Update();
        Assert.True(scene.Finished);
        Assert.Equal(0xC0000000|3723u,BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(o)));
    }
}
