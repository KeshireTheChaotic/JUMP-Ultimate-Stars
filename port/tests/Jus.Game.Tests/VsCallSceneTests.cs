using Jus.Game.Scenes.Ov03;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Tests;

public sealed class VsCallSceneTests
{
    private static (FakePlatform,JusGame) Setup(int count)
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        g.Globals.Battle.Raw[0]=(byte)count;
        for(int i=0;i<count;i++)BattleSetup.FillCopy(g,i,1,i);
        return(p,g);
    }
    [Theory]
    [InlineData(2,0)]
    [InlineData(3,1)]
    [InlineData(4,1)]
    [InlineData(4,2)]
    public void RendersOriginalPortraitsAndPanelSequence(int count,int mode)
    {
        var(p,g)=Setup(count);
        for(int i=0;i<count;i++)g.Globals.Stage.Raw[0x34+i]=(byte)(i==0?255:i*4);
        var scene=new VsCallScene(g,mode);
        Assert.Equal(count,scene.PlayerCount);
        var deck=new ComicDeck(KomaTable.Load(p.Assets),KomaShapes.Load(p.Assets));
        for(int i=0;i<count;i++)
        {
            deck.Load(BattleDeckCopies.Of(g.Globals)[i]!);
            Assert.Equal(deck.Placed.FirstOrDefault(x=>x.Kind==0&&(x.Flags&16)!=0)?.Koma.Character??0,scene.LeaderIds[i]);
        }
        if(mode==1)Assert.Equal(-1,scene.RankOrTeam[0]);
        for(int i=0;i<80&&!scene.Ready;i++)scene.Update();
        Assert.True(scene.Ready);
        Assert.All(scene.Revealed.Take(count),x=>Assert.True(x));
        Assert.All(scene.Revealed.Skip(count),x=>Assert.False(x));
        for(int i=0;i<count;i++)Assert.Equal((i&1)==0?0:256,scene.PanelX[i]);
        // an empty place is grey (0x0215D7FE), a taken one is not
        var grey=g.Tables!.ReadRange(0x0215D7FE,24).Chunk(2).Select(c=>DsigImage.Bgr555(BitConverter.ToUInt16(c))).Distinct().ToArray();
        for(int i=0;i<4;i++)
        {
            var pixels=(i<2?p.TopScreen:p.BottomScreen).Pixels.ToArray();
            int n=0;for(int y=80;y<100;y++)for(int x=0;x<60;x++)if(grey.Contains(pixels[y*256+x+(i&1)*140+20]))n++;
            Assert.Equal(i>=count,n>1000);
        }
        Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>40);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>8);
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);
        scene.Update();p.Input=default;
        for(int i=0;i<20&&!scene.Finished;i++)scene.Update();
        Assert.True(scene.Finished);Assert.Equal(("fade",8,0),p.SoundLog.AudioCalls.Last());
    }
    [Fact]
    public void NativeHoldAndDirectorAdvanceToBattle()
    {
        var(p,g)=Setup(2);
        g.Globals.Battle.Raw[0xC]=13;
        g.Globals.Director.BattleKind=1;
        g.Director.RequestScene(true,15,12,-1,1);
        g.Director.RequestScene(false,12,-1,-1,1);
        for(int i=0;i<100&&g.Director.Current is not VsCallScene{Ready:true};i++)g.Frame();
        var scene=Assert.IsType<VsCallScene>(g.Director.Current);
        Assert.True(scene.Ready);
        for(int i=0;i<133;i++)g.Frame();
        Assert.True(scene.Ready);Assert.Equal(133,scene.HoldFrames);
        g.Frame();Assert.False(scene.Ready);Assert.Equal(134,scene.HoldFrames);
        for(int i=0;i<30&&g.Director.Current is not BattleScene;i++)g.Frame();
        Assert.IsType<BattleScene>(g.Director.Current);
    }
    [Fact]
    public void TournamentHostOrdinalsFollowSlotOrderNotSortedRank()
    {
        var(p,g)=Setup(2);
        byte[] values=[10,30,10,20,30,5,5,4,3,2,1,0,0,0,0,0,0,0,0,0];
        values.CopyTo(g.Globals.Save.Image.Data,0x4AE0+0xCA4);
        var host=new JArenaScene(g,6);
        Assert.Equal(new byte[]{0,0,0,3,4,5,5,7,8,9,10,11,11,11,11,11,11,11,11,11},host.SlotOrdinals[1]);
        Assert.Contains(("fade",8,0),p.SoundLog.AudioCalls);
    }
    [Fact]
    public void NativeRankGlyphsAndFinitePalettePulse()
    {
        Assert.Empty(VsCallScene.RankMotions(-1));
        Assert.Equal(new[]{0x17},VsCallScene.RankMotions(0));
        Assert.Equal(new[]{0x19},VsCallScene.RankMotions(2));
        Assert.Equal(new[]{0x11},VsCallScene.RankMotions(3));
        Assert.Equal(new[]{0x0E,0x0D},VsCallScene.RankMotions(9));
        var(p,g)=Setup(2);
        var r=new ResourceManager(p.Assets);r.Mount("vscall/vscall.aar");r.Mount("vscall/obj_a.aar");
        var bank=new DstxBank(r.Read(0x800000,(byte)'@'));
        ushort initial=bank.Texture.Palette555[0x61];
        var a=new PaletteAnimation(bank.Texture,0x61,2,6){P16=0x7FFF,P18=10,P1B=1};
        for(int i=0;i<11;i++)a.Update();
        Assert.Equal(0x7FFF,bank.Texture.Palette555[0x61]);
        for(int i=0;i<10;i++)a.Update();
        Assert.True(a.Stopped);Assert.Equal(initial,bank.Texture.Palette555[0x61]);
    }
}
