using System.Buffers.Binary;
using Jus.Game.Scenes.Ov03;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Assets;

namespace Jus.Game.Tests;

public sealed class ArenaTournamentSetupTests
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
    public void NewTournamentInitializesRosterAndFourRealBattleDecks(int group)
    {
        var(p,g)=Setup();var save=g.Globals.Save.Image.Data;
        var chosen=ArenaTournamentSetup.Prepare(g,group);
        int o=ArenaTournamentSetup.Base(group),m=ArenaTournamentSetup.MetaOffset(group);
        Assert.Equal(19,chosen[0]);Assert.Equal(4,chosen.Distinct().Count());
        Assert.Equal(19,save[m+1]);Assert.Equal(19,save[m+2]);
        Assert.True((g.Globals.Save.ProgressFlags&(0x10000u<<group))!=0);
        Assert.Equal(4,g.Globals.Battle.I32(0));Assert.Equal(13,g.Globals.Battle.I32(0xC));
        Assert.Equal(14,g.Globals.Battle.Raw[0x32]);Assert.Equal(0x224F,g.Globals.Battle.I32(0x1C));
        Assert.All(g.Globals.Stage.Raw.Skip(0x34).Take(4),r=>Assert.Equal(19,r));
        var deck=new ComicDeck(KomaTable.Load(p.Assets),KomaShapes.Load(p.Assets));
        for(int i=0;i<4;i++)
        {
            var b=BattleDeckCopies.Of(g.Globals)[i]!;
            Assert.Equal(save.AsSpan(o+0x500+0x5C*chosen[i],0x5C).ToArray(),b);
            deck.Load(b);Assert.Contains(deck.Placed,x=>x.Kind==0&&(x.Flags&16)!=0);
            uint f=BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(o+0xC30+4*chosen[i]));
            Assert.NotEqual(0u,f&ArenaTournamentSetup.UsedBit);
            foreach(int j in chosen.Where(j=>j!=chosen[i]))Assert.NotEqual(0u,f&(1u<<j));
        }
    }
    [Fact]
    public void ResumedFinalRoundPreservesRosterAndSelectsTopRankedOpponents()
    {
        var(p,g)=Setup();var save=g.Globals.Save.Image.Data;
        ArenaTournamentSetup.Prepare(g,0);
        int o=ArenaTournamentSetup.Base(0);
        var original=save.AsSpan(o,0xC30).ToArray();
        for(int i=0;i<20;i++)save[o+0xC80+i]=(byte)i;
        g.Globals.ArenaTournamentStatus[0]=19;
        var chosen=ArenaTournamentSetup.Prepare(g,0);
        Assert.Equal(new[]{19,18,17,16},chosen);
        Assert.Equal(new byte[]{0,1,2,3},g.Globals.Stage.Raw.AsSpan(0x34,4).ToArray());
        Assert.Equal(1,g.Globals.Stage.Raw[0x49]);
        Assert.Equal(original,save.AsSpan(o,0xC30).ToArray());
    }
    [Fact]
    public void Scene23RoundScreenFlowsThroughVsCallIntoRealBattle()
    {
        var(p,g)=Setup();
        g.Globals.Director.BattleKind=1;
        g.Director.RequestScene(true,23,15,-1,0);
        g.Director.RequestScene(false,15,12,-1,1);
        g.Director.RequestScene(false,12,-1,-1,1);
        for(int i=0;i<60;i++)g.Frame();
        var host=Assert.IsType<JArenaScene>(g.Director.Current);
        var before=Assert.IsType<JArenaRankBeforeJob>(host.CurrentJob);
        Assert.True(before.Ready);Assert.Equal(1,before.Round);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>16);
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);g.Frame();p.Input=default;
        for(int i=0;i<60&&g.Director.Current is not VsCallScene;i++)g.Frame();
        Assert.IsType<VsCallScene>(g.Director.Current);
        for(int i=0;i<250&&g.Director.Current is not BattleScene;i++)g.Frame();
        var battle=Assert.IsType<BattleScene>(g.Director.Current);
        Assert.Equal(4,battle.Fighters.Count);Assert.All(battle.Fighters,f=>Assert.NotNull(f?.Chara));
    }
}
