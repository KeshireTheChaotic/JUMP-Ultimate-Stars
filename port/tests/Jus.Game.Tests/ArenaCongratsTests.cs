using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov03;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class ArenaCongratsTests
{
    private static (FakePlatform,JusGame) Setup(int group)
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        BattleSetup.FillCopy(g,0,1,0);
        BattleDeckCopies.Of(g.Globals)[0]!.CopyTo(g.Globals.Save.Image.Data,0xB04);
        g.Globals.Save.Image.Data[0xAB4]=1;
        g.Globals.Save.Image.Data[0x9DC+13/8]|=1<<(13%8);
        g.BattleRandom.Seed(42);ArenaTournamentSetup.Prepare(g,group);
        g.Globals.Stage.Raw[0x34]=0;
        g.Globals.Stage.Raw[0x12]=12;
        return(p,g);
    }
    [Theory]
    [InlineData(0,0)]
    [InlineData(1,10)]
    [InlineData(2,5)]
    [InlineData(3,15)]
    public void AllFourCongratulationsVariantsRenderAndExit(int group,int first)
    {
        var(p,g)=Setup(group);
        var save=g.Globals.Save.Image.Data;
        BinaryPrimitives.WriteUInt32LittleEndian(save.AsSpan(ArenaChallenge.UnlockOffset,4),0xFFFFF);
        var host=new JArenaScene(g,0x1B+group);
        host.Update();var job=Assert.IsType<JArenaCongratsJob>(host.CurrentJob);
        Assert.Equal(group,job.Group);Assert.Equal(first,ArenaChallenge.ForGroup(g,group)[0].Deck);Assert.False(job.HasChallenge);
        Assert.Equal(0xFF,g.Globals.Stage.Raw[0x48]);
        for(int i=0;i<60;i++)host.Update();
        Assert.Equal(1,job.Phase);Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>16);Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>16);
        for(int i=0;i<600&&!host.Finished;i++)host.Update();
        Assert.True(host.Finished);Assert.Equal(0x1F0000|0x1B+group,g.Globals.Director.ExitCode);
    }
    [Theory]
    [InlineData(0,0)]
    [InlineData(1,10)]
    [InlineData(2,5)]
    [InlineData(3,15)]
    public void ChallengeUsesFirstEligibleUnbeatenDeckAndExactBattleSetup(int group,int id)
    {
        var(p,g)=Setup(group);var save=g.Globals.Save.Image.Data;int o=ArenaTournamentSetup.Base(group);
        save[o+0xC98]=20;
        Assert.Equal(id,ArenaChallenge.Select(g,group));
        Assert.Equal(id,ArenaChallenge.Prepare(g,group));
        var b=g.Globals.Battle;
        Assert.Equal(2,b.I32(0));Assert.Equal(0x11,b.I32(0xC));Assert.Equal(0x224F,b.I32(0x1C));
        Assert.Equal(2,b.Raw[0x32]);Assert.Equal(7,b.Raw[0x35]);Assert.Equal(id,g.Globals.Stage.Raw[0x48]);Assert.Equal(1,g.Globals.Stage.Raw[0x4A]);
        Assert.Equal(save.AsSpan(o+0x500+save[o+0xC95]*0x5C,0x5C).ToArray(),BattleDeckCopies.Of(g.Globals)[0]);
        var deck=new ComicDeck(KomaTable.Load(p.Assets),KomaShapes.Load(p.Assets));
        deck.Load(BattleDeckCopies.Of(g.Globals)[1]!);Assert.Contains(deck.Placed,x=>x.Kind==0&&(x.Flags&16)!=0);
        ArenaChallenge.MarkWon(g.Globals.Save,id);
        Assert.NotEqual(id,ArenaChallenge.Select(g,group));
        Assert.Equal(1u<<id,BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(ArenaChallenge.UnlockOffset,4)));
        Assert.Equal(1u<<id,BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(ArenaChallenge.NewOffset,4)));
    }
    /// <summary>Table 0x0215D595: the second of the late sprites depends on the arena, the first does not (0x0215A8CC..A8F4);
    /// they come when 0x881007 has ended (0x0215B380). The flash (0x0215B3B0) is colour 0xC2 of congra_top00.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void TheLateSpritesFollowTheIntroAndTheTopFlashes(int group)
    {
        var(p,g)=Setup(group);
        var host=new JArenaScene(g,0x1B+group);
        host.Update();var job=Assert.IsType<JArenaCongratsJob>(host.CurrentJob);
        Assert.Equal([0x881008,0x881004+group,0x88100C,0x88100D],job.LateMotions);
        Assert.False(job.LateShown);
        var colors=new HashSet<ushort>();
        for(int i=0;i<60;i++){host.Update();colors.Add(job.FlashColor);}
        Assert.True(job.LateShown);
        Assert.Superset(new HashSet<ushort>{0x5E00,0x6E60,0x4D80},colors);
        CommuFriendPagesTests.Snapshot(p,$"arena_congrats{group}");
    }

    /// <summary>0x0215AE24 / 0x0215B04C: both displays darken by 8/16; window 0 of the bottom screen stays bright.</summary>
    [Fact]
    public void TheChallengeDarkensEverythingButAMovingWindow()
    {
        var(p,g)=Setup(0);g.Globals.Save.Image.Data[ArenaTournamentSetup.Base(0)+0xC98]=20;
        var host=new JArenaScene(g,0x1B);
        host.Update();var job=Assert.IsType<JArenaCongratsJob>(host.CurrentJob);
        for(int i=0;i<620&&job.Phase<2;i++)host.Update();
        uint Max(IScreen s,int x0,int x1,int y0,int y1)
        {
            uint m=0;
            for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++){uint c=s.Pixels[y*256+x];m=Math.Max(m,Math.Max(c&255,Math.Max(c>>8&255,c>>16&255)));}
            return m;
        }
        Assert.Equal(2,job.Phase);
        for(int i=0;i<60;i++)host.Update();
        Assert.Equal(128,job.WindowCenter);
        Assert.Equal((128-48,128+48),job.WindowAt(16));Assert.Equal((128-58,128+58),job.WindowAt(26));
        Assert.Equal((128-58,128+58),job.WindowAt(146));Assert.Equal((128-57,128+57),job.WindowAt(147));
        Assert.Equal((128-48,128+48),job.WindowAt(155));Assert.Equal((0,0),job.WindowAt(156));Assert.Equal((0,0),job.WindowAt(15));
        Assert.True(Max(p.TopScreen,0,256,0,192)<=0x84);
        Assert.True(Max(p.BottomScreen,0,64,0,192)<=0x84);
        Assert.True(Max(p.BottomScreen,90,166,30,140)>0xE0);
        CommuFriendPagesTests.Snapshot(p,"arena_challenge");
    }

    [Fact]
    public void ChallengePresentationRoutesToVsCallThenTwoFightersAndVictoryUnlock()
    {
        var(p,g)=Setup(0);var save=g.Globals.Save.Image.Data;
        save[ArenaTournamentSetup.Base(0)+0xC98]=15;
        g.Globals.Director.BattleKind=1;
        g.Director.RequestScene(true,27,21,-1,0);
        for(int i=0;i<660;i++)g.Frame();
        var host=Assert.IsType<JArenaScene>(g.Director.Current);var job=Assert.IsType<JArenaCongratsJob>(host.CurrentJob);
        Assert.Equal(0,job.ChallengeId);Assert.Equal(2,job.Phase);Assert.Equal(128,job.WindowCenter);
        for(int i=0;i<400&&g.Director.Current is not VsCallScene;i++)g.Frame();
        Assert.IsType<VsCallScene>(g.Director.Current);
        for(int i=0;i<250&&g.Director.Current is not BattleScene;i++)g.Frame();
        var battle=Assert.IsType<BattleScene>(g.Director.Current);Assert.Equal(2,battle.Fighters.Count);Assert.All(battle.Fighters,f=>Assert.NotNull(f?.Chara));
        // exercise actual scene-12 victory bookkeeping, rather than an external stub
        g.Globals.Stage.Raw[0xA]=0;g.Director.Exits.Run(12,0);
        Assert.Equal(1u,BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(ArenaChallenge.UnlockOffset,4))&1);
        Assert.Equal(1u,BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(ArenaChallenge.NewOffset,4))&1);
    }
    [Fact]
    public void NonChampionDoesNotEnterChallenge()
    {
        var(p,g)=Setup(0);g.Globals.Save.Image.Data[ArenaTournamentSetup.Base(0)+0xC98]=20;
        g.Globals.Stage.Raw[0x34]=1;
        Assert.Equal(-1,ArenaChallenge.Prepare(g,0));Assert.Equal(0,g.Globals.Stage.Raw[0x4A]);
        Assert.Equal(0xFF,g.Globals.Stage.Raw[0x48]);
    }
}

