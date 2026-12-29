using System.Buffers.Binary;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov03;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class ArenaTournamentResultTests
{
    private static (FakePlatform,JusGame) Setup()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        BattleSetup.FillCopy(g,0,1,0);
        BattleDeckCopies.Of(g.Globals)[0]!.CopyTo(g.Globals.Save.Image.Data,0xB04);
        g.Globals.Save.Image.Data[0xAB4]=1;
        g.Globals.Save.Image.Data[0x9DC+13/8]|=1<<(13%8);
        g.BattleRandom.Seed(42);return(p,g);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RoundScoresAllParticipantsAndClearsUsedFlags(int group)
    {
        var(p,g)=Setup();var ids=ArenaTournamentSetup.Prepare(g,group);
        byte[] ranks=[0,1,2,3];ranks.CopyTo(g.Globals.Stage.Raw,0xA);
        var result=ArenaTournamentResult.Apply(g,group);
        Assert.Equal(1,result.Round);Assert.Equal(ArenaTournamentResult.Outcome.Continue,result.Status);
        Assert.Equal(4,result.SimulatedMatches);
        Assert.Equal(new[]{4,2,1,0},ids.Select(i=>result.Scores[i]).ToArray());
        int o=ArenaTournamentSetup.Base(group),m=ArenaTournamentSetup.MetaOffset(group);
        Assert.Equal(1,g.Globals.ArenaTournamentStatus[group]);Assert.Equal(1,g.Globals.Save.Image.Data[m+4]);
        for(int i=0;i<20;i++)Assert.Equal(0u,BinaryPrimitives.ReadUInt32LittleEndian(g.Globals.Save.Image.Data.AsSpan(o+0xC30+i*4))&ArenaTournamentSetup.UsedBit);
        Assert.Equal(20,result.Order.Distinct().Count());
        var next=ArenaTournamentSetup.Prepare(g,group);
        Assert.Equal(4,next.Distinct().Count());Assert.Equal(ids[0],next[0]);
        Assert.Empty(ids.Skip(1).Intersect(next.Skip(1)));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FinalUsesRealMatchOnlyAndClosesRun(bool win)
    {
        var(p,g)=Setup();ArenaTournamentSetup.Prepare(g,0);
        int o=ArenaTournamentSetup.Base(0),m=ArenaTournamentSetup.MetaOffset(0);
        var save=g.Globals.Save.Image.Data;
        for(int i=0;i<20;i++)save[o+0xC80+i]=(byte)(i*3);
        g.Globals.ArenaTournamentStatus[0]=19;
        var ids=ArenaTournamentSetup.Prepare(g,0);
        if(!win)save[o+0xC80+ids[1]]=60;
        byte[] ranks=win?[0,1,2,3]:[3,0,1,2];ranks.CopyTo(g.Globals.Stage.Raw,0xA);
        var before=save.AsSpan(o+0xC80,20).ToArray();
        g.Globals.Save.ProgressFlags|=0x6000;
        var result=ArenaTournamentResult.Apply(g,0);
        Assert.Equal(20,result.Round);Assert.Equal(0,result.SimulatedMatches);
        Assert.Equal(win?ArenaTournamentResult.Outcome.Champion:ArenaTournamentResult.Outcome.Eliminated,result.Status);
        Assert.Equal(0,save[m]);Assert.Equal(0,g.Globals.ArenaTournamentStatus[0]);
        Assert.Equal(win,(g.Globals.Save.ProgressFlags&0x1000)!=0);
        Assert.Equal(win,(g.Globals.Save.ProgressFlags&0x40)!=0);
        for(int i=0;i<20;i++)
        {
            int b=Array.IndexOf(ids,i);
            Assert.Equal(before[i]+(b<0?0:ArenaTournamentResult.Rewards[ranks[b]]),result.Scores[i]);
        }
    }
    [Fact]
    public void ResultInterstitialAdvancesAndAppliesPointsExactlyOnce()
    {
        var(p,g)=Setup();ArenaTournamentSetup.Prepare(g,1);
        new byte[]{0,1,2,3}.CopyTo(g.Globals.Stage.Raw,0xA);
        var host=new JArenaScene(g,10);
        for(int i=0;i<60;i++)host.Update();
        var after=Assert.IsType<JArenaRankAfterJob>(host.CurrentJob);
        Assert.True(after.Ready);Assert.Equal(0,g.Globals.ArenaTournamentStatus[1]);
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);host.Update();p.Input=default;
        for(int i=0;i<60&&host.CurrentJob is not JArenaRankResultsJob;i++)host.Update();
        var job=Assert.IsType<JArenaRankResultsJob>(host.CurrentJob);
        Assert.Equal(1,g.Globals.ArenaTournamentStatus[1]);Assert.Equal(1,job.Group);
        while(!job.Ready)host.Update();
        Assert.Equal((0,0x20,0),(job.Scroll,job.WindowEdges.Top,job.WindowEdges.Bottom));     // both windows are still closed
        CommuFriendPagesTests.Snapshot(p,"rankall0");
        for(int i=0;i<40;i++)host.Update();
        Assert.Equal((240,0xC0,80),(job.Scroll,job.WindowEdges.Top,job.WindowEdges.Bottom));  // 6 pixels a frame
        CommuFriendPagesTests.Snapshot(p,"rankall40");
        for(int i=0;i<60;i++)host.Update();
        Assert.Equal((0xC0,0xA0),job.WindowEdges);
        CommuFriendPagesTests.Snapshot(p,"rankall");
        Assert.True(job.Ready);Assert.True(job.Scroll>0);
        Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>16);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>16);
        Assert.Equal(1,g.Globals.ArenaTournamentStatus[1]);
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);host.Update();p.Input=default;
        for(int i=0;i<40;i++)host.Update();
        Assert.Equal(0xE,host.Job);Assert.Equal(1,g.Globals.ArenaTournamentStatus[1]);
        var personal=Assert.IsType<JArenaPersonalResultsJob>(host.CurrentJob);
        Assert.True(personal.Ready);
        int initial=personal.Row;
        p.Input=InputState.Next(default,initial==19?PadButtons.Up:PadButtons.Down,false,0,0);host.Update();p.Input=default;
        Assert.NotEqual(initial,personal.Row);
        CommuFriendPagesTests.Snapshot(p,"personal");
        int top=personal.ScrollRow,to=top==0?15:top-1;             // the upper arrow, which goes round
        p.Input=InputState.Next(default,0,true,personal.ListBar.X+8,personal.ListBar.Y+4);host.Update();p.Input=default;host.Update();
        Assert.Equal(to,personal.ScrollRow);
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);host.Update();p.Input=default;
        for(int i=0;i<60&&!host.Finished;i++)host.Update();
        Assert.True(host.Finished);Assert.Equal(0x10000E,g.Globals.Director.ExitCode);
        Assert.Equal(1,g.Globals.ArenaTournamentStatus[1]);
    }
    /// <summary>0x02154B78: 640 pixels up, 40 frames of rest, then back until the player's row is in sight.</summary>
    [Theory]
    [InlineData(19,320)]
    [InlineData(8,544)]
    [InlineData(3,640)]
    public void TheRankingScrollsToTheTopAndBackToThePlayer(int place,int end)
    {
        var(p,g)=Setup();ArenaTournamentSetup.Prepare(g,1);
        new byte[]{0,1,2,3}.CopyTo(g.Globals.Stage.Raw,0xA);
        int o=ArenaTournamentSetup.Base(1),player=g.Globals.Save.Image.Data[ArenaTournamentSetup.MetaOffset(1)+1];
        var result=ArenaTournamentResult.Apply(g,1);
        for(int i=0,s=100;i<20;i++)if(i!=player){g.Globals.Save.Image.Data[o+0xC80+i]=(byte)s;s-=2;}
        g.Globals.Save.Image.Data[o+0xC80+player]=(byte)(101-place*2);
        var host=new JArenaScene(g,10);
        void Set(string name,object value)=>typeof(JArenaScene).GetProperty(name)!.SetValue(host,value);
        Set(nameof(JArenaScene.TournamentGroup),1);Set(nameof(JArenaScene.TournamentResult),result with{PlayerRank=place});
        var job=new JArenaRankResultsJob(host);
        Assert.Equal(place,job.PlayerRow);
        int frames=0,highest=0;
        while(!job.ScrollComplete&&frames++<600){job.Update();highest=Math.Max(highest,job.Scroll);}
        Assert.Equal(640,highest);Assert.Equal(end,job.Scroll);
        CommuFriendPagesTests.Snapshot(p,"rankend"+place);
        AlWidgetState.InputLockAll=false;
    }
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void FinalRewardFlowCreditsExactlyOnceAndExits(int group,bool champion)
    {
        var(p,g)=Setup();ArenaTournamentSetup.Prepare(g,group);
        int o=ArenaTournamentSetup.Base(group);
        var save=g.Globals.Save.Image.Data;
        for(int i=0;i<20;i++)save[o+0xC80+i]=(byte)(i*3);
        g.Globals.ArenaTournamentStatus[group]=19;
        var ids=ArenaTournamentSetup.Prepare(g,group);
        for(int i=0;i<20;i++)save[o+0xC80+i]=0;
        save[o+0xC80+ids[0]]=70;
        for(int i=1;i<4;i++)save[o+0xC80+ids[i]]=(byte)(70-i);
        byte[] ranks=champion?[0,1,2,3]:[3,0,1,2];ranks.CopyTo(g.Globals.Stage.Raw,0xA);
        int balance=SaveImage.RecordsOffset+g.Globals.Save.Image.Record*SaveImage.RecordSize+8;
        for(int i=0;i<6;i++)BinaryPrimitives.WriteInt32LittleEndian(save.AsSpan(balance+4*i),i==0?99990:17);
        var before=Enumerable.Range(0,6).Select(i=>BinaryPrimitives.ReadInt32LittleEndian(save.AsSpan(balance+4*i))).ToArray();
        var host=new JArenaScene(g,9+group);
        void Wait(Func<bool> ready)
        {for(int i=0;i<100&&!ready();i++)host.Update();Assert.True(ready());}
        void A(){p.Input=InputState.Next(default,PadButtons.A,false,0,0);host.Update();p.Input=default;}
        Wait(()=>host.CurrentJob is JArenaRankAfterJob {Ready:true});A();
        Wait(()=>host.CurrentJob is JArenaRankResultsJob {Ready:true});A();
        Wait(()=>host.CurrentJob is JArenaPersonalResultsJob {Ready:true});A();
        Wait(()=>host.CurrentJob is JArenaJPowerJob {Ready:true});
        var reward=Assert.IsType<JArenaJPowerJob>(host.CurrentJob);
        Assert.Equal(champion?0:1,reward.Result.PlayerRank);
        Assert.Equal(JArenaJPowerJob.Reward(g,group,reward.Result.PlayerRank),reward.Rewards);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>8);
        for(int i=0;i<6;i++)Assert.Equal(Math.Min(99999,before[i]+reward.Rewards[i]),BinaryPrimitives.ReadInt32LittleEndian(save.AsSpan(balance+i*4)));
        for(int i=0;i<20;i++)host.Update();A();Wait(()=>host.Finished);
        // The original reward callback reports self E, regardless of the active job F.
        Assert.Equal(0x10000E|((champion?2:1)<<8),g.Globals.Director.ExitCode);
        for(int i=0;i<6;i++)Assert.Equal(Math.Min(99999,before[i]+reward.Rewards[i]),BinaryPrimitives.ReadInt32LittleEndian(save.AsSpan(balance+i*4)));
        Assert.Equal(0,g.Globals.ArenaTournamentStatus[group]);
    }
    [Theory]
    [InlineData(19,0,ArenaTournamentResult.Outcome.Finals,false,0)]
    [InlineData(19,4,ArenaTournamentResult.Outcome.Eliminated,false,1)]
    [InlineData(20,0,ArenaTournamentResult.Outcome.Champion,true,2)]
    [InlineData(20,3,ArenaTournamentResult.Outcome.Eliminated,true,1)]
    public void NativePersonalResultRouting(int round,int rank,ArenaTournamentResult.Outcome outcome,bool award,int cursor)
    {
        var result=new ArenaTournamentResult.RoundResult(0,round,outcome,rank,[],[],0);
        Assert.Equal(award,JArenaPersonalResultsJob.HasReward(result));Assert.Equal(cursor,JArenaPersonalResultsJob.ExitCursor(result));
    }

    [Fact]
    public void RepeatedRoundsPreserveFourDistinctOpponentsAndQualifyOrEliminate()
    {
        var(p,g)=Setup();
        for(int round=1;round<=19;round++)
        {
            var ids=ArenaTournamentSetup.Prepare(g,0);
            Assert.Equal(4,ids.Distinct().Count());
            new byte[]{0,1,2,3}.CopyTo(g.Globals.Stage.Raw,0xA);
            var result=ArenaTournamentResult.Apply(g,0);
            Assert.Equal(round,result.Round);
            if(round<19)Assert.Equal(ArenaTournamentResult.Outcome.Continue,result.Status);
            else Assert.Equal(ArenaTournamentResult.Outcome.Finals,result.Status);
        }
        Assert.Equal(19,g.Globals.ArenaTournamentStatus[0]);
    }
}
