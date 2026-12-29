using Jus.Game.Scenes.Ov03;
using Jus.Game.Scenes.Ov06;
using System.Buffers.Binary;

namespace Jus.Game.Tests;

public sealed class ArenaRankMenuTests
{
    [Theory]
    [InlineData(0,false,0x14)]
    [InlineData(1,false,0x15)]
    [InlineData(2,false,0x16)]
    [InlineData(3,true,0x17)]
    [InlineData(4,false,0x18)]
    public void RankingMenuUsesNativeJobRoutes(int cursor,bool unlocked,int next)
    {
        var p=new FakePlatform();
        var g=new JusGame(p,new TestExternals());
        for(int i=0;i<4;i++)g.Globals.Save.Image.Data[ArenaTournamentWork.Offset(i)]=0;
        if(unlocked)g.Globals.Save.Image.Data[SaveImage.ProgressFlagsOffset]|=0x40;
        var s=new JArenaScene(g,1|(cursor<<8));
        void Frames(int n,PadButtons key=0)
        {
            for(int i=0;i<n;i++){p.Input=InputState.Next(p.Input,key,false,0,0);s.Update();}
        }
        Frames(60);
        var m=Assert.IsType<JArenaRankMenuJob>(s.CurrentJob);
        Assert.Equal(cursor,m.Cursor);
        Assert.Equal(unlocked,m.FourthEnabled);
        Assert.True(m.InputEnabled);
        Frames(1,PadButtons.A);Frames(60);
        Assert.True(s.Finished);
        Assert.Equal(next<<16|cursor<<8|1,g.Globals.Director.ExitCode);
    }

    [Fact]
    public void LockedTournamentCannotBeSelected()
    {
        var p=new FakePlatform();
        var g=new JusGame(p,new TestExternals());
        g.Globals.Save.Image.Data[SaveImage.ProgressFlagsOffset]&=0xBF;
        var s=new JArenaScene(g,1|(3<<8));
        for(int i=0;i<60;i++)s.Update();
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);s.Update();
        Assert.False(s.Finished);
        Assert.True(Assert.IsType<JArenaRankMenuJob>(s.CurrentJob).InputEnabled);
        Assert.Contains((0x78,2),p.SoundLog.Effects);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExistingTournamentCanBeResumedOrRestarted(bool resume)
    {
        var p=new FakePlatform();
        var game=new JusGame(p,new TestExternals());
        var g=game.Globals;
        // A real resumed run needs its saved roster and an unlocked stage, not
        // just the status byte used by the old placeholder-only flow test.
        BattleSetup.FillCopy(game,0,1,0);
        BattleDeckCopies.Of(g)[0]!.CopyTo(g.Save.Image.Data,0xB04);
        g.Save.Image.Data[0xAB4]=1;
        g.Save.Image.Data[0x9DC+13/8]|=1<<(13%8);
        game.BattleRandom.Seed(42);
        ArenaTournamentSetup.Prepare(game,1);
        int o=ArenaTournamentWork.Offset(1);
        // Previous round has ended: clear the round-used bit before resuming.
        for(int i=0;i<20;i++)
        {
            var f=g.Save.Image.Data.AsSpan(ArenaTournamentSetup.Base(1)+0xC30+4*i,4);
            BinaryPrimitives.WriteUInt32LittleEndian(f,BinaryPrimitives.ReadUInt32LittleEndian(f)&~ArenaTournamentSetup.UsedBit);
        }
        g.Save.Image.Data[o]=1;
        g.Save.ProgressFlags=0x20000;
        game.Director.RequestScene(true,21,-1,-1,1|(1<<8));
        void Frames(int n,PadButtons key=0)
        {
            for(int i=0;i<n;i++){p.Input=InputState.Next(p.Input,key,false,0,0);game.Frame();}
        }
        void Press(PadButtons key,int settle=1){Frames(1,key);Frames(settle);}
        Frames(60);
        var host=Assert.IsType<JArenaScene>(game.Director.Current);
        var menu=Assert.IsType<JArenaRankMenuJob>(host.CurrentJob);
        Press(PadButtons.A,30);
        Assert.True(menu.Window.Waiting);
        Assert.Equal(0x60,menu.Window.MessageId);
        if(resume){Press(PadButtons.Left);Press(PadButtons.Left);Press(PadButtons.A,40);}
        else
        {
            Press(PadButtons.Left);Press(PadButtons.A,30);
            Assert.Equal(0x61,menu.Window.MessageId);
            Frames(20);Assert.True(menu.Window.Waiting);
            Press(PadButtons.Left);Press(PadButtons.A,40);
        }
        // Scene 21 exits to group 1, not group 0. Fresh games go to DeckSelect,
        // resumed games proceed directly to scene 23 and initialize the next round.
        Frames(150);
        Assert.Equal(1,g.Director.Unk11);
        Assert.Equal(resume?23:4,g.Director.SceneId);
        Assert.Equal(1,g.Director.Params[23].Arg);
        // Resume first consumes the saved-active byte, then JArena_ParamInit
        // writes the cached round back into the tournament block.
        Assert.Equal(resume?1:0,g.Save.Image.Data[o]);
        if(resume)
        {
            var before=Assert.IsType<JArenaRankBeforeJob>(Assert.IsType<JArenaScene>(game.Director.Current).CurrentJob);
            Assert.Equal(2,before.Round);Assert.Equal(4,before.Participants.Distinct().Count());
        }
        Assert.Equal(resume?1:0,ArenaTournamentWork.Status(g,1));
        Assert.Equal(resume?0x20000u:0u,g.Save.ProgressFlags&0x20000);
    }

    /// <summary>0x0214FD04: after a won challenge (stage +0x4A = 1, +0xA = 0) message 0x62 and SE 0x78/0xB; none after a lost one.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void AWonChallengeIsAnnounced(byte result, bool shown)
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        g.Globals.Stage.Raw[0x4A] = 1;
        g.Globals.Stage.Raw[0xA] = result;
        var s = new JArenaScene(g, 1);
        void Frames(int n, PadButtons key = 0)
        {
            for (int i = 0; i < n; i++) { p.Input = InputState.Next(p.Input, key, false, 0, 0); s.Update(); }
        }
        Frames(60);
        var m = Assert.IsType<JArenaRankMenuJob>(s.CurrentJob);
        Assert.Equal(shown, m.Window.Open);
        Assert.Equal(!shown, m.InputEnabled);
        if (!shown) return;
        Assert.Equal(0x62, m.Window.MessageId);
        Frames(1, PadButtons.A);
        Frames(60);
        Assert.False(m.Window.Open);
        Assert.True(m.InputEnabled);
        Assert.Equal(0, g.Globals.Stage.Raw[0x4A]);
        Assert.Contains((0x78, 0xB), p.SoundLog.Effects);
    }

    /// <summary>0x0214FEA4 → FUN_02150100(8): eight frames lie between the answer to message 0x60 and message 0x61.</summary>
    [Fact]
    public void StartingOverAsksAgainAfterEightFrames()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        g.Globals.Save.Image.Data[ArenaTournamentWork.Offset(0)] = 1;
        var s = new JArenaScene(g, 1);
        void Frames(int n, PadButtons key = 0)
        {
            for (int i = 0; i < n; i++) { p.Input = InputState.Next(p.Input, key, false, 0, 0); s.Update(); }
        }
        Frames(60);
        var m = Assert.IsType<JArenaRankMenuJob>(s.CurrentJob);
        Assert.Equal(0x810003, m.SkinMotion);                                 // 0x021501D0
        Frames(1, PadButtons.A);
        Frames(30);
        Assert.Equal(0x60, m.Window.MessageId);
        Frames(1, PadButtons.Left);
        Frames(1);
        Frames(1, PadButtons.A);
        int closed = 0;
        for (int i = 0; i < 60 && !m.Window.Closed; i++) Frames(1);
        while (m.Window.MessageId == 0x60 && closed < 30) { Frames(1); closed++; }
        Assert.Equal(0x61, m.Window.MessageId);
        Assert.Equal(8, closed);
    }
}
