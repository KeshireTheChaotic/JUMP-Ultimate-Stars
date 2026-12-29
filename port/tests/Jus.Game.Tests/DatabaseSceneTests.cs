using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov02;
namespace Jus.Game.Tests;

public sealed class DatabaseSceneTests
{
    private static (FakePlatform, JusGame) Setup()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        return (p, g);
    }

    private static DatabaseScene Start(FakePlatform p, JusGame g, int arg = 0)
    {
        g.Director.RequestScene(true, 32, 3, -1, arg);
        g.Frame();
        var db = Assert.IsType<DatabaseScene>(g.Director.Current);
        Settle(g, db);
        return db;
    }

    private static void Settle(JusGame g, DatabaseScene db)
    {
        for (int i = 0; i < 200 && !db.Ready && !db.Finished; i++) g.Frame();
    }

    private static void Key(FakePlatform p, JusGame g, PadButtons key)
    {
        p.Input = InputState.Next(default, key, false, 0, 0);
        g.Frame();
        p.Input = default;
        g.Frame();
        if (g.Director.Current is DatabaseScene db) Settle(g, db);
    }

    [Fact]
    public void DataTablesHaveTheRomCounts()
    {
        var (p, _) = Setup();
        Assert.Equal(41, new DatabaseTable(p.Assets, "bin/piece.bin", 0x60).Count);
        Assert.Equal(52, new DatabaseTable(p.Assets, "bin/bgm.bin", 0x18).Count);
        Assert.Equal(50, new DatabaseTable(p.Assets, "bin/demo.bin", 0x14).Count);
        Assert.Equal(91, new DatabaseTable(p.Assets, "bin/location.bin", 8).Count);
    }

    [Fact]
    public void FaderStepsLikeFun02073840()
    {
        var f = new LayerFade();
        f.Start(7, 0, 0x3F);
        Assert.Equal((0x3F, 0), f.Main);
        for (int i = 1; i <= 3; i++) { Assert.False(f.Step()); Assert.Equal(-4 * i, f.Main.Value); }
        Assert.False(f.Step());                                  // level 16: done, but this call returns false
        Assert.Equal(-16, f.Main.Value);
        Assert.True(f.Step());
        f.Start(9, 0, 0x37);
        for (int i = 0; i < 5; i++) f.Step();
        Assert.Equal((0x37, -8), f.Main);
    }

    [Fact]
    public void MenuOpensWithTheFirstItemAndClosedItems()
    {
        var (p, g) = Setup();
        var db = Start(p, g);
        Assert.Equal(DatabaseScene.Page.Menu, db.CurrentPage);
        var menu = db.Menu!;
        Assert.Equal(0, menu.Cursor);
        Assert.False(menu.Open(2));
        Assert.Equal(0, menu.TopBgX);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count() > 16);
        // a closed item only buzzes (FUN_021684C0: SE 2)
        Key(p, g, PadButtons.Down);
        Assert.Equal(2, menu.Cursor);
        p.SoundLog.Effects.Clear();
        Key(p, g, PadButtons.A);
        Assert.Equal(DatabaseScene.Page.Menu, db.CurrentPage);
        Assert.Contains((0x78, 2), p.SoundLog.Effects);
    }

    [Fact]
    public void DemoSelectionLeavesForTheDemoScene()
    {
        var (p, g) = Setup();
        g.Globals.Save.SetProgressFlags(0x800, true);
        var s = g.Globals.Save.Image.Data;
        s[0xA24] = 2; s[0xA2C] = 2;
        var db = Start(p, g);
        Key(p, g, PadButtons.Up);
        Assert.Equal(4, db.Menu!.Cursor);
        Key(p, g, PadButtons.A);
        Assert.Equal(DatabaseScene.Page.List, db.CurrentPage);
        Assert.Equal(2, db.List!.Kind);
        Assert.Single(db.List.Box.Rows);
        Assert.Equal(1, db.List.RowValue(0));
        Key(p, g, PadButtons.A);
        for (int i = 0; i < 90 && g.Director.Current is not DemoScene; i++) g.Frame();
        Assert.IsType<DemoScene>(g.Director.Current);
        Assert.Equal(0, s[0xA2C] & 2);
    }

    [Fact]
    public void BgmPreviewPlaysAfter51FramesAndCloses()
    {
        var (p, g) = Setup();
        g.Globals.Save.SetProgressFlags(0x100, true);
        var s = g.Globals.Save.Image.Data;
        s[0xA40] = 2; s[0xA4C] = 2;
        var db = Start(p, g);
        Key(p, g, PadButtons.Right);
        Key(p, g, PadButtons.Down);
        Assert.Equal(3, db.Menu!.Cursor);
        Key(p, g, PadButtons.A);
        var list = db.List!;
        Assert.Equal(1, list.Kind);
        p.SoundLog.AudioCalls.Clear();
        Key(p, g, PadButtons.A);
        Assert.Equal(1, list.PlayingId);
        Assert.True(list.PlayingVisible);
        Assert.Equal(0, list.PlayingX);
        Assert.Equal(0, s[0xA4C] & 2);                            // FUN_020715F4
        for (int i = 0; i < 60; i++) g.Frame();
        Assert.False(list.MusicPending);
        Assert.Contains(p.SoundLog.AudioCalls, c => c.Kind == "music");
        Key(p, g, PadButtons.A);                                  // record 1's key A closes the panel
        Assert.False(list.PlayingVisible);
        Assert.Contains(("music", 6, 0), p.SoundLog.AudioCalls);
        Key(p, g, PadButtons.B);
        Assert.Equal(DatabaseScene.Page.Menu, db.CurrentPage);
    }

    private static void Tap(FakePlatform p, JusGame g, int x, int y)
    {
        p.Input = InputState.Next(default, 0, true, x, y);
        g.Frame();
        p.Input = default;
        g.Frame();
    }

    [Fact]
    public void ListsScrollByTheirBars()
    {
        var (p, g) = Setup();
        g.Globals.Save.SetProgressFlags(0x100, true);
        var s = g.Globals.Save.Image.Data;
        s.AsSpan(0xA40, 4).Fill(0xFF);
        s.AsSpan(DatabaseSaveBits.SeriesAvailable, 5).Fill(0xFF);
        var db = Start(p, g);
        Key(p, g, PadButtons.Right);
        Key(p, g, PadButtons.Down);
        Key(p, g, PadButtons.A);
        var list = db.List!.Box;
        for (int i = 0; i < 4; i++) g.Frame();
        CommuFriendPagesTests.Snapshot(p, "db_bgm");
        Assert.True(list.Bar.Visible);
        Tap(p, g, list.Bar.X, list.Bar.Y + list.Bar.Length - 4);                 // the lower arrow
        Assert.Equal((1, 2), (list.ScrollRow, list.Cursor));
        Tap(p, g, list.Bar.X, list.Bar.Y + list.Bar.Length - 0x12); // below the thumb
        int last = list.Rows.Count - list.VisibleRows;
        Assert.Equal(Math.Min(8, last), list.ScrollRow);
        Tap(p, g, list.Bar.X, list.Bar.Y + 4);
        Assert.Equal(Math.Min(8, last) - 1, list.ScrollRow);
        CommuFriendPagesTests.Snapshot(p, "db_bgm1");
        Key(p, g, PadButtons.B);
        Key(p, g, PadButtons.B);

        p.Input = default;
        (p, g) = Setup();
        g.Globals.Save.Image.Data.AsSpan(DatabaseSaveBits.SeriesAvailable, 5).Fill(0xFF);
        db = Start(p, g);
        Key(p, g, PadButtons.A);
        Key(p, g, PadButtons.Down);
        Key(p, g, PadButtons.Down);
        Key(p, g, PadButtons.A);
        var loc = db.LocationList!.Box;
        for (int i = 0; i < 4; i++) g.Frame();
        CommuFriendPagesTests.Snapshot(p, "db_loc");
        Assert.True(loc.Bar.Visible);
        Tap(p, g, loc.Bar.X, loc.Bar.Y + 4);                      // the upper arrow goes round
        Assert.Equal(loc.Rows.Count - loc.VisibleRows, loc.ScrollRow);
        CommuFriendPagesTests.Snapshot(p, "db_loc1");
    }

    [Fact]
    public void LocationChoiceIsSavedOnExit()
    {
        var (p, g) = Setup();
        var db = Start(p, g);
        Key(p, g, PadButtons.A);
        Assert.Equal(DatabaseScene.Page.Personal, db.CurrentPage);
        Assert.Equal(0, db.Personal!.FocusId);
        Key(p, g, PadButtons.Down);
        Key(p, g, PadButtons.Down);
        Assert.Equal(2, db.Personal.FocusId);
        Key(p, g, PadButtons.A);
        Assert.Equal(DatabaseScene.Page.Location, db.CurrentPage);
        var loc = db.LocationList!;
        Assert.NotEmpty(loc.Box.Rows);
        int row = loc.Box.Rows.Count > 1 ? 1 : 0;
        if (row == 1) Key(p, g, PadButtons.Down);
        int chosen = loc.RowValue(row);
        Key(p, g, PadButtons.A);
        Assert.Equal(DatabaseScene.Page.Personal, db.CurrentPage);
        Assert.Equal(chosen, db.Location);
        Key(p, g, PadButtons.B);
        Assert.Equal(DatabaseScene.Page.Menu, db.CurrentPage);
        Key(p, g, PadButtons.B);
        for (int i = 0; i < 60 && !db.Finished; i++) g.Frame();
        Assert.True(db.Finished);
        Assert.Equal(chosen, g.Globals.Save.Image.Data[0xAB8 + 0x35]);
    }

    [Fact]
    public void ExitSavesIntroductionAndLocationOnly()
    {
        var (p, g) = Setup();
        var s = g.Globals.Save.Image.Data;
        s[0xAB8] = 0x41;
        var db = Start(p, g);
        g.Globals.PlayerRecords.Of(0)[0] = 0x42;
        g.Globals.PlayerRecords.Of(0)[0x14] = 0x43;
        Key(p, g, PadButtons.B);
        for (int i = 0; i < 60 && !db.Finished; i++) g.Frame();
        Assert.True(db.Finished);
        Assert.Equal(0x41, s[0xAB8]);
        Assert.Equal(0x43, s[0xACC]);
    }

    [Fact]
    public void AMangaOpensItsPage()
    {
        var (p, g) = Setup();
        g.Globals.Save.SetProgressFlags(0x400, true);
        g.Globals.Save.Image.Data.AsSpan(DatabaseSaveBits.PieceOwned, 5).Fill(0xFF);
        var db = Start(p, g);
        Key(p, g, PadButtons.Down);
        Assert.True(db.Menu!.Open(db.Menu.Cursor));
        Key(p, g, PadButtons.A);
        for (int i = 0; i < 30 && db.CurrentPage != DatabaseScene.Page.List; i++) g.Frame();
        Assert.Equal((DatabaseScene.Page.List, 0), (db.CurrentPage, db.ListKind));
        for (int i = 0; i < 30; i++) g.Frame();
        Key(p, g, PadButtons.A);
        for (int i = 0; i < 30 && db.CurrentPage != DatabaseScene.Page.Piece; i++) g.Frame();
        Assert.Equal(DatabaseScene.Page.Piece, db.CurrentPage);
        for (int i = 0; i < 40; i++) g.Frame();
        CommuFriendPagesTests.Snapshot(p, "db_piece");
    }

    [Fact]
    public void ReturnFromNameInputOpensThePersonalPage()
    {
        var (p, g) = Setup();
        var db = Start(p, g, 3);
        Assert.Equal(DatabaseScene.Page.Personal, db.CurrentPage);
        Assert.Equal(3, db.Personal!.FocusId);
        // the name is UTF-16 in the save (vfunc 0x6C), drawn in black (vfunc 0x100)
        Assert.Equal(g.Globals.Save.Image.Data.AsSpan(0xAB8, 0x14).ToArray(), db.Personal.TextBytes(0));
        for (int i = 0; i < 30; i++) g.Frame();
        CommuFriendPagesTests.Snapshot(p, "db_personal");
    }
}
