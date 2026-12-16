using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov02;
namespace Jus.Game.Tests;
public sealed class DatabaseSceneTests
{
    private static (FakePlatform,JusGame) Setup()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());return(p,g);
    }
    private static void Key(FakePlatform p,JusGame g,PadButtons key)
    {
        p.Input=InputState.Next(default,key,false,0,0);g.Frame();p.Input=default;g.Frame();
        if(g.Director.Current is DatabaseScene db)for(int i=0;i<30&&(db.PageTransitionActive||db.PageSwapActive||db.PlayingTransitionActive);i++)g.Frame();
    }
    [Fact]
    public void NativeRecordsAndReadFlags()
    {
        var(p,g)=Setup();var d=new DatabaseRecords(g);var s=g.Globals.Save.Image.Data;
        Assert.Equal(41,d.Count(DatabaseRecords.Category.Manga));Assert.Equal(52,d.Count(DatabaseRecords.Category.Bgm));Assert.Equal(50,d.Count(DatabaseRecords.Category.Demo));
        s[0xA58]=1;s[0xA60]=1;s[0xA40]=2;s[0xA24]=2;
        Assert.Equal(new[]{0},d.Unlocked(DatabaseRecords.Category.Manga));
        Assert.NotEmpty(d.Name(DatabaseRecords.Category.Manga,0));Assert.NotEmpty(d.StoryLine(0,4));
        Assert.Equal(0x43,d.PlaybackId(DatabaseRecords.Category.Bgm,1));Assert.Equal(0x15,d.PlaybackId(DatabaseRecords.Category.Demo,1));
        d.MarkRead(DatabaseRecords.Category.Manga,0);Assert.False(d.IsNew(DatabaseRecords.Category.Manga,0));Assert.True(d.Owned(DatabaseRecords.Category.Manga,0));
    }
    [Fact]
    public void DatabaseDemoSelectionAndNativePackedExit()
    {
        var(p,g)=Setup();g.Globals.Save.SetProgressFlags(0x800,true);var s=g.Globals.Save.Image.Data;s[0xA24]=2;s[0xA2C]=2;
        g.Director.RequestScene(true,32,3,-1,0);for(int i=0;i<60;i++)g.Frame();
        var db=Assert.IsType<DatabaseScene>(g.Director.Current);Assert.True(db.Ready);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>16);Assert.False(db.Enabled(2));
        Key(p,g,PadButtons.Up);Assert.Equal(4,db.Cursor);Key(p,g,PadButtons.A);Assert.Equal(DatabaseScene.Page.Demo,db.CurrentPage);
        Assert.Equal(new[]{1},db.Entries);Key(p,g,PadButtons.A);
        for(int i=0;i<90&&g.Director.Current is not DemoScene;i++)g.Frame();
        Assert.IsType<DemoScene>(g.Director.Current);Assert.Equal(0,s[0xA2C]&2);
    }
    [Fact]
    public void ProfileExitPersistsOnlyIntroductionAndLocation()
    {
        var(p,g)=Setup();var s=g.Globals.Save.Image.Data;s[0xAB8]=0x41;
        g.Director.RequestScene(true,32,3,-1,0);for(int i=0;i<60;i++)g.Frame();
        var db=Assert.IsType<DatabaseScene>(g.Director.Current);
        g.Globals.PlayerRecords.Of(0)[0]=0x42;
        g.Globals.PlayerRecords.Of(0)[0x14]=0x43;
        g.Globals.PlayerRecords.Of(0)[0x35]=7;
        Key(p,g,PadButtons.B);
        Assert.Equal(0x41,s[0xAB8]);Assert.Equal(0x43,s[0xACC]);Assert.Equal(7,s[0xAED]);
    }
    [Fact]
    public void DatabaseBgmAndMangaUseOwnedEntries()
    {
        var(p,g)=Setup();g.Globals.Save.SetProgressFlags(0x500,true);var s=g.Globals.Save.Image.Data;s[0xA40]=2;s[0xA58]=1;
        g.Director.RequestScene(true,32,3,-1,0);for(int i=0;i<60;i++)g.Frame();
        var db=Assert.IsType<DatabaseScene>(g.Director.Current);
        Key(p,g,PadButtons.Right);Key(p,g,PadButtons.Down);Key(p,g,PadButtons.A);
        Assert.Equal(DatabaseScene.Page.Bgm,db.CurrentPage);Key(p,g,PadButtons.A);Assert.Equal(1,db.PlayingId);
        Key(p,g,PadButtons.B);Assert.Equal(-1,db.PlayingId);Key(p,g,PadButtons.B);
        Assert.Equal(DatabaseScene.Page.Menu,db.CurrentPage);Key(p,g,PadButtons.Left);Key(p,g,PadButtons.A);
        Assert.Equal(DatabaseScene.Page.Manga,db.CurrentPage);Key(p,g,PadButtons.A);
        Assert.Equal(DatabaseScene.Page.Story,db.CurrentPage);Key(p,g,PadButtons.Right);Key(p,g,PadButtons.B);
        Assert.Equal(DatabaseScene.Page.Manga,db.CurrentPage);
    }

    [Fact]
    public void PersonalLocationSelectionPersistsOnExit()
    {
        var(p,g)=Setup();g.Director.RequestScene(true,32,3,-1,0);
        for(int i=0;i<60;i++)g.Frame();
        var db=Assert.IsType<DatabaseScene>(g.Director.Current);
        Key(p,g,PadButtons.A);Assert.Equal(DatabaseScene.Page.Personal,db.CurrentPage);
        Key(p,g,PadButtons.Down);Key(p,g,PadButtons.Down);
        Assert.Equal(2,db.PersonalFocus);Key(p,g,PadButtons.A);
        Assert.Equal(DatabaseScene.Page.Location,db.CurrentPage);Assert.Equal(91,db.LocationCount);
        Key(p,g,PadButtons.Down);int chosen=db.LocationFocus;
        Assert.NotEmpty(db.LocationName(chosen));Key(p,g,PadButtons.A);
        Assert.Equal(DatabaseScene.Page.Personal,db.CurrentPage);
        Key(p,g,PadButtons.B);Key(p,g,PadButtons.B);
        Assert.Equal(chosen,g.Globals.Save.Image.Data[0xAED]);
    }
    [Fact]
    public void NativeListViewportGeometry()
    {
        Assert.Equal(7,DatabaseScene.VisibleRows);
        Assert.Equal(48,DatabaseScene.ListY);
        Assert.Equal(56,DatabaseScene.LocationY);
        Assert.Equal(16,DatabaseScene.RowHeight);
    }

    [Fact]
    public void PersonalEntranceUsesEightFrameNativePositionMotion()
    {
        var(p,g)=Setup();g.Director.RequestScene(true,32,3,-1,0);
        for(int i=0;i<60;i++)g.Frame();
        var db=Assert.IsType<DatabaseScene>(g.Director.Current);
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);g.Frame();p.Input=default;
        Assert.Equal(DatabaseScene.Page.Menu,db.CurrentPage);Assert.True(db.PageSwapActive);
        Assert.Equal(4,db.PageFade);
        for(int frame=2;frame<=6;frame++)
        {g.Frame();Assert.Equal(DatabaseScene.Page.Menu,db.CurrentPage);Assert.Equal(Math.Min(16,frame*4),db.PageFade);}
        g.Frame();Assert.Equal(DatabaseScene.Page.Personal,db.CurrentPage);
        Assert.Equal(192,db.PageOffset);
        for(int frame=1;frame<=8;frame++)
        {
            g.Frame();Assert.Equal(192-frame*24,db.PageOffset);
        }
        Assert.False(db.PageTransitionActive);
    }
}
