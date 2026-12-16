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
    [Fact]
    public void NativeTreesAndAtomicPurchase()
    {
        var(p,g)=Setup();var data=new JPowerTreeData(g);
        Assert.Equal(311,data.Trees.Count);
        var tree=data.Trees[0];Assert.Equal(0,tree.RootKoma);Assert.Equal(15,tree.Nodes.Length);
        var n=tree.Nodes.First(n=>n.Kind==1&&data.Accessible(tree,n)&&!data.Owned(n));
        var image=g.Globals.Save.Image;var before=image.Data.ToArray();
        Assert.False(data.Purchase(tree,n));Assert.Equal(before,image.Data);
        int off=SaveImage.RecordsOffset+image.Record*SaveImage.RecordSize+8;
        for(int i=0;i<6;i++)BinaryPrimitives.WriteInt32LittleEndian(image.Data.AsSpan(off+4*i),1000);
        Assert.True(data.Purchase(tree,n));Assert.True(data.Owned(n));
        Assert.Equal(n.Cost.Select(x=>1000-x),data.Balances);
        Assert.False(data.Purchase(tree,n));Assert.Equal(n.Cost.Select(x=>1000-x),data.Balances);
        Assert.NotEqual(0,image.Data[0x968+n.Target/8]&(1<<(n.Target%8)));
    }
    [Fact]
    public void TreeRootResolvesInconsistentTextIndices()
    {
        var(p,g)=Setup();var data=new JPowerTreeData(g);var names=KomaText.Load(p.Assets);
        Assert.Equal(6,data.Trees.Count(t=>names.Value8(t.RootKoma)!=t.Index));
        foreach(var t in data.Trees)Assert.Equal(t.Index,data.ResolveIndex(t.RootKoma,names.Value8(t.RootKoma)));
        Assert.Equal(309,data.ResolveIndex(874,472));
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
        var scene=Assert.IsType<JPowerScene>(g.Director.Current);Assert.Equal(0,scene.Tree.Index);
        for(int i=0;i<60;i++)g.Frame();
        Assert.True(scene.Ready);Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>16);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>16);
        p.Input=InputState.Next(default,PadButtons.B,false,0,0);g.Frame();p.Input=default;
        for(int i=0;i<90&&g.Director.Current is not JPowerKomaListScene;i++)g.Frame();
        Assert.IsType<JPowerKomaListScene>(g.Director.Current);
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
        Key(p,g,PadButtons.A);Assert.True(s.List.FilterActive(0));
        Key(p,g,PadButtons.B);Assert.Equal(0,s.Panels.Mode);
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
    public void ConfirmedPurchaseShowsItemAndNeverChargesTwice()
    {
        var(p,g)=Setup();var image=g.Globals.Save.Image;
        int off=SaveImage.RecordsOffset+image.Record*SaveImage.RecordSize+8;
        for(int i=0;i<6;i++)BinaryPrimitives.WriteInt32LittleEndian(image.Data.AsSpan(off+4*i),1000);
        g.Director.RequestScene(true,30,29,-1,0);
        for(int i=0;i<60;i++)g.Frame();
        var s=Assert.IsType<JPowerScene>(g.Director.Current);
        var n=s.Tree.Nodes.First(n=>n.Kind==1&&s.Data.Accessible(s.Tree,n)&&!s.Data.Owned(n));
        Assert.True(s.SelectNode(n.Column,n.Row));Key(p,g,PadButtons.A);
        for(int i=0;i<40&&!s.Window.Waiting;i++)g.Frame();
        Assert.True(s.Window.Waiting);Assert.Equal(0x5C,s.Window.MessageId);
        Key(p,g,PadButtons.Left);Key(p,g,PadButtons.A);
        for(int i=0;i<240&&!(s.Window.Waiting&&s.Window.MessageId==0);i++)g.Frame();
        Assert.True(s.Data.Owned(n));Assert.Equal(n.Cost.Select(c=>1000-c),s.Data.Balances);
        Assert.True(s.Window.Waiting);Assert.Equal(0,s.Window.MessageId);
        Assert.True(s.Window.LineCount>0);
        Assert.True(s.PreviewVisible);Assert.Equal(n.Target,s.PreviewKomaId);
        for(int i=0;i<15;i++)g.Frame();Assert.Equal(0,s.PreviewOffset);
        Key(p,g,PadButtons.A);for(int i=0;i<60&&!s.Ready;i++)g.Frame();
        Assert.True(s.Ready);Assert.False(s.PreviewVisible);Key(p,g,PadButtons.A);
        for(int i=0;i<40&&!s.Window.Waiting;i++)g.Frame();
        Assert.Equal(0,s.Window.MessageId);Assert.Equal(n.Cost.Select(c=>1000-c),s.Data.Balances);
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
