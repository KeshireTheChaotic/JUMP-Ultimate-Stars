using System.Buffers.Binary;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Assets;
namespace Jus.Game.Tests;
public sealed class JPowerSceneTests
{
    private static (FakePlatform,JusGame) Setup()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        g.Globals.Save.Image.Data[0x8F4]|=1;
        return(p,g);
    }
    private static void SetBalances(JusGame g,int value)
    {
        var image=g.Globals.Save.Image;
        int off=SaveImage.RecordsOffset+image.Record*SaveImage.RecordSize+8;
        for(int i=0;i<6;i++)BinaryPrimitives.WriteInt32LittleEndian(image.Data.AsSpan(off+4*i),value);
    }

    /// <summary>JPowerData read as is (FUN_02165398 / FUN_021653AC); FUN_02164458's check stops at the first slot short
    /// and then reports shortages; FUN_02072870 clamps to 0..99999.</summary>
    [Fact]
    public void TreeDataReadsTheFileAsTheOriginalDoes()
    {
        var(p,g)=Setup();var data=new JPowerTreeData(g);
        Assert.Equal(311,data.TreeCount);
        Assert.Equal(312,data.SearchCount);                                  // FUN_0214E690: koma.bin kind-2 records
        Assert.Equal(0,data.RootKoma(0));
        var raw=p.Assets.Read("bin/jpower.bin");
        var n=data.NodeAt(3,2,1)!;
        int o=3*0x130+4+2*0x3C+1*0x14;
        Assert.Equal((raw[o],raw[o+1],raw[o+2],BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(o+4))),(n.Link,n.RequiredAbility,n.Kind,n.Target));
        SetBalances(g,5);
        var cost=new JPowerTreeData.Node(0,0,0,0,0,1,0,[3,9,0,0,7,0]);
        var r=new int[6];
        Assert.False(data.CostCheck(cost,r));
        Assert.Equal(new[]{0,4,0,0,2,0},r);
        SetBalances(g,10);
        Assert.True(data.CostCheck(cost,r));
        Assert.Equal(new[]{7,1,10,10,3,10},r);
        data.AddBalance(0,-50);Assert.Equal(0,data.Balance(0));
        data.AddBalance(1,200000);Assert.Equal(99999,data.Balance(1));
    }

    /// <summary>komatxt.bin +8 is used unchecked (FUN_0214E084 → JPower_Add +0x104): koma 874's 472 is past the 311
    /// trees, so the port halts where the original reads past jpower.bin.</summary>
    [Fact]
    public void TreeIndexPastTheFileHalts()
    {
        var(p,g)=Setup();var names=KomaText.Load(p.Assets);
        Assert.Equal(472,names.Value8(874));
        var data=new JPowerTreeData(g);
        Assert.False(g.Halted);
        Assert.False(data.HasNew(472));
        Assert.True(g.Halted);
    }

    /// <summary>FUN_021646F4's save setters and message ids; FUN_02075F98 sets owned/new and the series bit.</summary>
    [Fact]
    public void SetOwnedMarksTheSaveLikeFUN_021646F4()
    {
        var(p,g)=Setup();var data=new JPowerTreeData(g);var image=g.Globals.Save.Image;
        var koma=KomaTable.Load(p.Assets).Get(5)!.Value;
        Assert.Equal(0,data.SetOwned(new JPowerTreeData.Node(0,0,0,0,0,1,5,new int[6])));
        Assert.True(g.Globals.Save.KomaOwned(5));
        Assert.NotEqual(0,image.Data[0x968]&(1<<5));
        Assert.NotEqual(0u,BinaryPrimitives.ReadUInt32LittleEndian(image.Data.AsSpan(0x8E4+(koma.Series>>5)*4))&(1u<<(koma.Series&31)));
        Assert.Equal(10,data.SetOwned(new JPowerTreeData.Node(0,0,0,0,0,5,2,new int[6])));
        Assert.NotEqual(0,image.Data[0x8EC]&(1<<3));                         // target + 1
        g.Globals.Save.ProgressFlags=0;
        Assert.Equal(8,data.SetOwned(new JPowerTreeData.Node(0,0,0,0,0,8,1,new int[6])));
        Assert.Equal(0x800u,g.Globals.Save.ProgressFlags&0x800);
        Assert.Null(data.SetOwned(new JPowerTreeData.Node(0,0,0,0,0,0,0,new int[6])));
    }

    /// <summary>The static initializers 0x0216E864 / 0x0216E9D8 leave the node grid origin (0x44, 0x16) and the
    /// top-screen positions in .bss; the exporter runs them.</summary>
    [Fact]
    public void ExportedStaticInitVectors()
    {
        var(_,g)=Setup();var t=g.Tables!;
        int V(uint a,int i)=>BinaryPrimitives.ReadInt32LittleEndian(t.ReadOv05(a,12)!.AsSpan(i*4));
        Assert.Equal((0x44000,0x16000),(V(0x02171230,0),V(0x02171230,1)));
        Assert.Equal((0x100000,0xC0000),(V(0x02171218,0),V(0x02171218,1)));
        Assert.Equal((0x80000,0),(V(0x02171430,0),V(0x02171430,1)));
        Assert.Equal(new byte[]{0xF4,0xFF,0xF4,0xFF,0x0C,0x00,0x0C,0x00},t.ReadOv05(0x021711F8,8));
        Assert.Equal(new[]{0,1,2,1,0,2,2,1,0},Enumerable.Range(0,9).Select(i=>BinaryPrimitives.ReadInt32LittleEndian(t.ReadOv05(0x0216D73C,36)!.AsSpan(i*4))));
    }

    private static JPowerScene Open(FakePlatform p,JusGame g,int tree=0)
    {
        g.Director.RequestScene(true,30,29,-1,tree);
        for(int i=0;i<60;i++)g.Frame();
        var s=Assert.IsType<JPowerScene>(g.Director.Current);
        Assert.True(s.Ready);
        return s;
    }

    /// <summary>FUN_021634D0 / FUN_02163784 / FUN_02163804 / FUN_021644E8 links, followed by FUN_021B74BC.</summary>
    [Fact]
    public void LinksFollowTheOriginalSearch()
    {
        var(p,g)=Setup();var s=Open(p,g);
        Assert.Equal(15,s.Focus);                                            // task 0x02163200 focuses the root widget
        int[] order=[1,0,2];
        int expected=15;
        for(int c=0;c<5&&expected==15;c++)foreach(int r in order)if(!s.Disabled(c,r)){expected=c*3+r;break;}
        Assert.Equal(expected,s.LinkOf(15,4));
        Key(p,g,PadButtons.Right);
        Assert.Equal(expected,s.Focus);
        for(int c=0;c<5;c++)for(int r=0;r<3;r++)
        {
            int row=r==2?0:r+1,best=5,idx=-1;
            for(int k=0;k<5;k++)if(!s.Disabled(k,row)&&Math.Abs(c-k)<best){best=Math.Abs(c-k);idx=k;}
            int down=idx>=0?idx*3+row:row==1?15:c*3+row;
            Assert.Equal(down,s.LinkOf(c*3+r,2));
        }
    }

    [Fact]
    public void Scene29And30UseRealAssetsAndReturnToList()
    {
        var(p,g)=Setup();g.Director.RequestScene(true,29,3,-1,0);
        for(int i=0;i<60;i++)g.Frame();
        var list=Assert.IsType<JPowerKomaListScene>(g.Director.Current);Assert.True(list.Ready);
        Assert.All(list.List.Entries,k=>Assert.Equal(2,k.Kind));
        Assert.NotEmpty(list.List.Entries);
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);g.Frame();p.Input=default;
        for(int i=0;i<90&&g.Director.Current is not JPowerScene;i++)g.Frame();
        var scene=Assert.IsType<JPowerScene>(g.Director.Current);Assert.Equal(0,scene.TreeIndex);
        for(int i=0;i<60;i++)g.Frame();
        Assert.True(scene.Ready);Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>16);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>16);
        p.Input=InputState.Next(default,PadButtons.B,false,0,0);g.Frame();p.Input=default;
        for(int i=0;i<90&&g.Director.Current is not JPowerKomaListScene;i++)g.Frame();
        Assert.IsType<JPowerKomaListScene>(g.Director.Current);
    }

    /// <summary>FUN_02164EBC: window 0x5C, yes → fades, FUN_021646F4, debit FUN_02072870, unlock effect, then
    /// FUN_02164A58(…, 0) (message 0 for koma, preview); pressing the owned node again runs 0x0216524C (no charge).</summary>
    [Fact]
    public void ConfirmedPurchaseChargesOnceAndAnnounces()
    {
        var(p,g)=Setup();SetBalances(g,1000);var s=Open(p,g);
        Key(p,g,PadButtons.Right);
        int f=s.Focus!.Value;var n=s.Node(f/3,f%3);
        Assert.False(s.Data.Owned(n));
        Key(p,g,PadButtons.A);
        for(int i=0;i<40&&!s.Window.Waiting;i++)g.Frame();
        Assert.True(s.Window.Waiting);Assert.Equal(0x5C,s.Window.MessageId);
        Key(p,g,PadButtons.Left);Key(p,g,PadButtons.A);
        int msg=JPowerTreeData.MessageId(n.Kind)!.Value;
        for(int i=0;i<300&&!(s.Window.Waiting&&s.Window.MessageId==msg);i++)g.Frame();
        Assert.True(s.Data.Owned(n));Assert.Equal(n.Cost.Select(c=>1000-c),s.Data.Balances);
        Assert.True(s.Window.Waiting);Assert.Equal(msg,s.Window.MessageId);
        if(n.Kind==1){for(int i=0;i<15;i++)g.Frame();Assert.Equal(n.Target,s.PreviewKomaId);Assert.Equal(0,s.PreviewOffset);}
        Key(p,g,PadButtons.A);for(int i=0;i<60&&!s.Ready;i++)g.Frame();
        Assert.True(s.Ready);
        Key(p,g,PadButtons.A);
        for(int i=0;i<40&&!s.Window.Waiting;i++)g.Frame();
        Assert.Equal(msg,s.Window.MessageId);Assert.Equal(n.Cost.Select(c=>1000-c),s.Data.Balances);
    }

    /// <summary>FUN_02164E18: an unaffordable node shows window 0x5D and changes nothing.</summary>
    [Fact]
    public void UnaffordableNodeShowsTheShortageMessage()
    {
        var(p,g)=Setup();SetBalances(g,0);var s=Open(p,g);
        Key(p,g,PadButtons.Right);
        int f=s.Focus!.Value;var n=s.Node(f/3,f%3);
        Assert.Contains(n.Cost,c=>c>0);
        var before=g.Globals.Save.Image.Data.ToArray();
        Key(p,g,PadButtons.A);
        for(int i=0;i<40&&!s.Window.Waiting;i++)g.Frame();
        Assert.Equal(0x5D,s.Window.MessageId);
        Assert.Equal(before,g.Globals.Save.Image.Data);
    }

    private static void Key(FakePlatform p,JusGame g,PadButtons key)
    {p.Input=InputState.Next(default,key,false,0,0);g.Frame();p.Input=default;g.Frame();
        if(g.Director.Current is JPowerKomaListScene list)for(int i=0;i<8&&list.Panels.TransitionActive;i++)g.Frame();}
    [Fact]
    public void ListPanelsApplyAndPreserveFilters()
    {
        var(p,g)=Setup();g.Director.RequestScene(true,29,3,-1,0);
        for(int i=0;i<60;i++)g.Frame();
        var s=Assert.IsType<JPowerKomaListScene>(g.Director.Current);
        Assert.Equal(new[]{0,1,6},s.Panels.AvailableTabs);
        Assert.Equal(new[]{0,1,5},s.Panels.AvailableSorts);
        Key(p,g,PadButtons.L);Assert.Equal(1,s.Panels.Mode);
        Key(p,g,PadButtons.Right);Assert.Equal(1,s.Panels.Cursor);
        Key(p,g,PadButtons.Right);Assert.Equal(6,s.Panels.Cursor);
        Key(p,g,PadButtons.Right);Assert.Equal(0,s.Panels.Cursor);
        Key(p,g,PadButtons.A);Assert.Equal(3,s.Panels.Mode);
        Key(p,g,PadButtons.A);Assert.True(s.List.FilterActive(0));Assert.Equal(1,s.Panels.Mode);
        Key(p,g,PadButtons.Down);Assert.Equal(0,s.Panels.Mode);                                  // FUN_0215201C
        Key(p,g,PadButtons.R);Assert.Equal(2,s.Panels.Mode);
        Key(p,g,PadButtons.Down);Key(p,g,PadButtons.A);
        Assert.Equal(1,s.List.Sort);
        Key(p,g,PadButtons.A);
        for(int i=0;i<90&&g.Director.Current is not JPowerScene;i++)g.Frame();
        Assert.IsType<JPowerScene>(g.Director.Current);
        for(int i=0;i<60;i++)g.Frame();Key(p,g,PadButtons.B);
        for(int i=0;i<90&&g.Director.Current is not JPowerKomaListScene;i++)g.Frame();
        s=Assert.IsType<JPowerKomaListScene>(g.Director.Current);
        Assert.True(s.List.FilterActive(0));Assert.Equal(1,s.List.Sort);
    }
    [Fact]
    public void CommonWindowTouchFocusThenConfirm()
    {
        var(p,g)=Setup();
        var w=new Ov05MessageWindow(g,CommWinMessages.Load(p.Assets),AlftFont.Load(p.Assets,"font/jskfont.aft"));
        w.Show(0x5C);
        for(int i=0;i<30;i++){w.Update();w.Draw(p.BottomScreen);}
        Assert.True(w.Waiting);Assert.Equal(1,w.Focus);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>2);
        p.Input=InputState.Next(default,default,true,60,104);w.Update();w.Draw(p.BottomScreen);
        Assert.True(w.Waiting);Assert.Equal(0,w.Focus);
        p.Input=default;w.Update();
        p.Input=InputState.Next(default,default,true,60,104);w.Update();p.Input=default;
        for(int i=0;i<30;i++){w.Update();w.Draw(p.BottomScreen);}
        Assert.True(w.Closed);Assert.Equal(0,w.Answer);
    }
    [Fact]
    public void NativeSubstitutionPreservesPairsAndEllipsis()
    {
        byte[] template=[0x81,0x93,0x81,0x42];
        byte[] parameter=[0x82,0x60,0x82,0x61,0x82,0x62,0x82,0x63];
        Assert.Equal(new byte[]{0x82,0x60,0x82,0x61,0x82,0x62,0x82,0x63,0x81,0x42},NativeMessageText.Substitute(template,parameter,8));
        Assert.Equal(new byte[]{0x82,0x60,0x81,0x63,0x81,0x42},NativeMessageText.Substitute(template,parameter,4));
        Assert.Equal(new byte[]{65,66,67,68,0x81,0x42},NativeMessageText.Substitute(template,new byte[]{65,66,67,68},4));
    }

    [Fact]
    public void FilterAndSortNativeEffectLockDoesNotReplayHeldInput()
    {
        var(p,g)=Setup();g.Director.RequestScene(true,29,3,-1,0);
        for(int i=0;i<60;i++)g.Frame();
        var s=Assert.IsType<JPowerKomaListScene>(g.Director.Current);
        p.Input=InputState.Next(default,PadButtons.R,false,0,0);g.Frame();p.Input=default;
        Assert.Equal(2,s.Panels.Mode);Assert.True(s.Panels.TransitionActive);
        Assert.True(Jus.Game.Engine.AlWidgetState.InputLockAll);Assert.Equal(64,s.Panels.SlideOffset);
        for(int i=1;i<=4;i++)
        {
            p.Input=InputState.Next(default,PadButtons.A,false,0,0);g.Frame();
            Assert.True(s.Panels.TransitionActive);Assert.Equal(i*2,s.Panels.DimAmount);
            Assert.Equal(64-i*16,s.Panels.SlideOffset);
        }
        p.Input=default;g.Frame();Assert.False(s.Panels.TransitionActive);
        Assert.False(Jus.Game.Engine.AlWidgetState.InputLockAll);Assert.Equal(2,s.Panels.Mode);
        p.Input=InputState.Next(default,PadButtons.B,false,0,0);g.Frame();p.Input=default;
        Assert.True(s.Panels.TransitionActive);Assert.Equal(8,s.Panels.DimAmount);
        for(int i=1;i<=4;i++){g.Frame();Assert.Equal(8-i*2,s.Panels.DimAmount);Assert.Equal(16*i,s.Panels.SlideOffset);}
        g.Frame();Assert.Equal(0,s.Panels.Mode);Assert.False(s.Panels.TransitionActive);
    }
}
