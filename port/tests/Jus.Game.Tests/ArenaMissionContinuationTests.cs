using System.Buffers.Binary;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov03;

namespace Jus.Game.Tests;

public sealed class ArenaMissionContinuationTests
{
    [Theory]
    [InlineData(0,100,120,110,120,110,100)]
    [InlineData(1,100,120,110,100,110,120)]
    public void RankingInsertionUsesRuleDirectionAndNativeFlags(int rule,int a,int b,int c,int first,int second,int third)
    {
        var g=new GameGlobals();
        const int id=2;
        Array.Clear(g.Save.Image.Data,ArenaMissionRecords.Offset(id,0),12);
        g.Stage.Set8(0,id);g.Stage.Set8(8,1);
        BinaryPrimitives.WriteInt32LittleEndian(g.Battle.Raw.AsSpan(0x10),rule);
        g.Save.Image.Data[0xA88]=1<<id;
        foreach(int v in new[]{a,b,c})
        {
            g.Stage.SetI32(0x30,v);
            ArenaMissionRecords.BeforeResult(g);
        }
        var data=g.Save.Image.Data;
        Assert.Equal(first,JArenaMissionResultScene.ReadRecord(data,id,0).Value);
        Assert.Equal(second,JArenaMissionResultScene.ReadRecord(data,id,1).Value);
        Assert.Equal(third,JArenaMissionResultScene.ReadRecord(data,id,2).Value);
        Assert.True(JArenaMissionResultScene.ReadRecord(data,id,1).New);
        Assert.Equal(0,data[0xA88]&(1<<id));
        Assert.True(g.Save.AutoSaveRequested);
        g.Stage.Set8(8,0);
        ArenaMissionRecords.BeforeResult(g);
        Assert.All(Enumerable.Range(0,3),i=>Assert.False(JArenaMissionResultScene.ReadRecord(data,id,i).New));
    }

    [Fact]
    public void ScoreFallbackAndNegativeValueFollowNativeWrapper()
    {
        var g=new GameGlobals();
        int id=1;
        g.Stage.Set8(0,id);g.Stage.Set8(8,1);g.Stage.SetI32(0x30,-1);
        BinaryPrimitives.WriteInt32LittleEndian(g.Battle.Raw.AsSpan(0x10),0);
        Array.Clear(g.Save.Image.Data,ArenaMissionRecords.Offset(id,0),12);
        BinaryPrimitives.WriteInt16LittleEndian(g.Stage.Raw.AsSpan(0x16),23);
        ArenaMissionRecords.BeforeResult(g);
        Assert.Equal(23,JArenaMissionResultScene.ReadRecord(g.Save.Image.Data,id,0).Value);
        BinaryPrimitives.WriteInt16LittleEndian(g.Stage.Raw.AsSpan(0x16),-1);
        ArenaMissionRecords.BeforeResult(g);
        Assert.Equal(-1,JArenaMissionResultScene.ReadRecord(g.Save.Image.Data,id,1).Value);
        Assert.True(JArenaMissionResultScene.ReadRecord(g.Save.Image.Data,id,0).New);
    }

    [Theory]
    [InlineData(0x11,0,1)]
    [InlineData(0x11,1,4)]
    [InlineData(0x12,0,1)]
    [InlineData(0x12,1,4)]
    [InlineData(0x13,0,1)]
    [InlineData(0x13,1,2)]
    [InlineData(0x13,2,3)]
    public void AfterBattleChoicesWriteNativeExitByte(int job,int slot,int direct)
    {
        var p=new FakePlatform();
        var g=new JusGame(p,new TestExternals());
        var scene=new JArenaScene(g,job);
        void Frames(int n,PadButtons key=0)
        {
            for(int i=0;i<n;i++)
            {
                p.Input=InputState.Next(p.Input,key,false,0,0);
                scene.Update();
            }
        }
        Frames(60);
        var menu=Assert.IsType<JArenaAfterSelectJob>(scene.CurrentJob);
        Assert.True(menu.InputEnabled);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>2);
        for(int i=0;i<slot;i++){Frames(1,PadButtons.Down);Frames(1);}
        Assert.Equal(slot,menu.Cursor);
        Frames(1,PadButtons.A);Frames(60);
        Assert.True(scene.Finished);
        Assert.Equal(direct<<24|job,g.Globals.Director.ExitCode);
    }

    [Fact]
    public void DirectorResultToReturnPersistsRecordAndResetsStage()
    {
        var p=new FakePlatform();
        var game=new JusGame(p,new TestExternals());
        var g=game.Globals;
        var save=g.Save.Image.Data;
        Array.Clear(save,0xA80,16);
        save[0xA80]=5; save[0xA88]=4;
        Array.Clear(save,ArenaMissionRecords.Offset(2,0),12);
        game.Director.RequestScene(true,25,26,-1,0);
        game.Director.RequestScene(false,26,22,21,0x12);
        game.Director.RequestScene(false,22,4,21,0x101);
        g.Stage.Set8(0,2); g.Stage.Set8(8,1); g.Stage.Set8(0x12,0);g.Stage.SetI32(0x30,500);
        BinaryPrimitives.WriteInt32LittleEndian(g.Battle.Raw.AsSpan(0x10),0);
        void Frames(int n,PadButtons key=0)
        {
            for(int i=0;i<n;i++)
            {
                p.Clock+=TimeSpan.FromMilliseconds(1000.0/60);
                p.Input=InputState.Next(p.Input,key,false,0,0);
                game.Frame();
            }
        }
        Frames(1);
        var result=Assert.IsType<JArenaMissionResultScene>(game.Director.Current);
        Assert.Equal(new JArenaMissionResultScene.Record(500,true),result.Records[0]);
        p.Clock+=ResultMissionPanel.BannerDelay;
        Frames(40);
        Assert.True(result.NextEnabled);
        Frames(1,PadButtons.A);Frames(80);
        var host=Assert.IsType<JArenaScene>(game.Director.Current);
        Assert.IsType<JArenaAfterSelectJob>(host.CurrentJob);
        Frames(1,PadButtons.Down);Frames(1);Frames(1,PadButtons.A);
        Frames(180);
        var mission=Assert.IsType<JArenaMissionTryScene>(game.Director.Current);
        Assert.Equal(2,mission.SelectedMission);
        Assert.False(mission.IsNew(2));
        Assert.Equal(-1,g.Stage.I32(0x30));
        Assert.True(p.SaveFile.Flushes>0);
        Assert.Equal(500,JArenaMissionResultScene.ReadRecord(save,2,0).Value);
    }
}

