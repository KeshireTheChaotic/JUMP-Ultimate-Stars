using System.Buffers.Binary;
using Jus.Game;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Tests;

public sealed class ArenaRankingListTests
{
    private static (FakePlatform,JusGame) Setup()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        Assert.Equal(SaveLoadResult.Ok,g.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));
        return(p,g);
    }
    [Fact]
    public void NativeScoresRanksAndFlagsUseParticipantSlots()
    {
        var(p,g)=Setup();var save=g.Globals.Save.Image.Data;
        for(int i=0;i<20;i++)
        {
            save[0x4AE0+i]=0;
            save[ArenaRankingData.PersonalOffset(0,i)+0x36]=2;
        }
        save[ArenaRankingData.PersonalOffset(0,7)+0x36]=0;
        save[0x4AE0+7]=200;save[0x4AE0+2]=200;save[0x4AE0+4]=100;
        g.Globals.Save.ProgressFlags|=0x10000;
        var d=new ArenaRankingData(g.Globals);var rows=d.Entries(0);
        Assert.Equal(new[]{7,2,4},rows.Take(3).Select(x=>x.Participant).ToArray());
        Assert.Equal(new[]{0,0,2,3},rows.Take(4).Select(x=>x.Rank).ToArray());
        Assert.Equal(new[]{200,200,100,0},rows.Take(4).Select(x=>x.Score).ToArray());
        Assert.False(d.CanToggle(0,7));
        Assert.False(d.CanToggle(1,2));
        int o=ArenaRankingData.FlagOffset(0,2);
        uint before=BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(o));
        Assert.True(d.Toggle(0,2));
        Assert.Equal(before,BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(o)));
        d.Commit();
        Assert.Equal(before^0x02000000u,BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(o)));
        d.Commit();
        Assert.Equal(before^0x02000000u,BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(o)));
    }
    [Fact]
    public void RankingSceneRendersNativeArtAndReturnsPackedSelection()
    {
        var(p,g)=Setup();
        g.Globals.Save.ProgressFlags|=0xF0040;
        var s=new JArenaRankingListScene(g,0x0102);
        for(int i=0;i<30;i++)s.Update();
        Assert.True(s.Ready);
        Assert.Equal(2,s.Row);Assert.Equal(1,s.Group);
        var prev=default(InputState);
        void Press(PadButtons key)
        {
            prev=InputState.Next(prev,key,false,0,0);p.Input=prev;s.Update();
            prev=InputState.Next(prev,0,false,0,0);p.Input=prev;s.Update();
        }
        Press(PadButtons.Down);Press(PadButtons.R);
        Assert.Equal(3,s.Row);Assert.Equal(2,s.Group);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>32);
        Press(PadButtons.Y);Assert.True(s.PersonalView);
        Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>16);
        Press(PadButtons.Y);Assert.False(s.PersonalView);
        Press(PadButtons.B);
        for(int i=0;i<60&&!s.Finished;i++)s.Update();
        Assert.True(s.Finished);Assert.Equal(0x0203,g.Globals.Director.ExitCode);
    }
}
