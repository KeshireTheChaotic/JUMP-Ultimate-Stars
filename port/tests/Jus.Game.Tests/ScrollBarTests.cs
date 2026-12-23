using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Tests;

/// <summary>The engine's scroll bar (ov12 0x021AF358 / 0x021AF494) and the list rules it drives.</summary>
public sealed class ScrollBarTests
{
    private InputState _input;

    private static ScrollBar Bar(int count, int shown = 6)
    {
        var bar = new ScrollBar(0x90, 0xC, 0x20) { X = 100, Y = 20, Box = (-15, 0, 0, 0x90), ThumbBox = (-15, 0, 0, 0x20) };
        bar.Place(0, count, shown);
        return bar;
    }

    private (bool Hit, ScrollCommand Command, int Value) Touch(ScrollBar bar, int y, bool touching = true, int x = 90)
    {
        _input = InputState.Next(_input, 0, touching, x, y);
        return bar.Touch(_input, false);
    }

    [Fact]
    public void TheThumbStandsWhereTheRowIs()
    {
        var bar = Bar(16);
        Assert.Equal(0xC, bar.Thumb);
        bar.Place(5, 16, 6);
        Assert.Equal(0xC + 0x58 / 2, bar.Thumb);                       // the track is 0x90 - 2 * 0xC - 0x20
        bar.Place(10, 16, 6);
        Assert.Equal(0x90 - 0xC - 0x20, bar.Thumb);
        Assert.False(Bar(6).Visible);
        Assert.True(Bar(7).Visible);
    }

    [Fact]
    public void TapsScrollByRowsAndPagesAndRepeat()
    {
        var bar = Bar(16);
        bar.Place(5, 16, 6);
        Assert.Equal((true, ScrollCommand.Row, -1), Touch(bar, 20 + 0xC));
        for (int i = 0; i < 0xE; i++) Assert.Equal((true, ScrollCommand.None, 0), Touch(bar, 20 + 0xC));
        Assert.Contains(Enumerable.Range(0, 4).Select(_ => Touch(bar, 20 + 0xC).Command), c => c == ScrollCommand.Row);
        Touch(bar, 0, false);
        Assert.Equal((true, ScrollCommand.Row, 1), Touch(bar, 20 + 0x90 - 0xC));
        Touch(bar, 0, false);
        Assert.Equal((true, ScrollCommand.Page, -1), Touch(bar, 20 + 0x20));
        Touch(bar, 0, false);
        Assert.Equal((true, ScrollCommand.Page, 1), Touch(bar, 20 + 0x70));
        Touch(bar, 0, false);
        Assert.False(Touch(bar, 20 + 0x70, x: 100).Hit);              // the box ends before its right edge
    }

    [Fact]
    public void TheThumbFollowsTheStylus()
    {
        var bar = Bar(16);
        Assert.Equal((true, ScrollCommand.None, 0), Touch(bar, 40));
        for (int d = 4; d < 0x2C; d += 4) Assert.Equal(ScrollCommand.To, Touch(bar, 40 + d).Command);
        Assert.Equal((true, ScrollCommand.To, 5), Touch(bar, 40 + 0x2C));
        Assert.Equal(0xC + 0x2C, bar.Thumb);
        for (int d = 0x30; d <= 0x68; d += 8) Touch(bar, 40 + d);
        Assert.Equal(0xC + 0x58, bar.Thumb);                          // the end of the track
        Assert.Equal((true, ScrollCommand.To, 10), Touch(bar, 40 + 0x68));
        // a jump off the thumb lets go of it: this is a tap on the bar
        Assert.Equal(ScrollCommand.None, Touch(bar, 60).Command);
        Assert.Equal(0xC + 0x58, bar.Thumb);
    }

    [Fact]
    public void ABarWithoutThumbOnlyHasItsArrows()
    {
        var bar = new ScrollBar(0x7F, 0x10, 0) { X = 100, Y = 20, Box = (-20, 0, 20, 0x7F) };
        bar.Place(0, 9, 4);
        Assert.Equal((true, ScrollCommand.Row, -1), Touch(bar, 25));
        Touch(bar, 0, false);
        Assert.Equal((true, ScrollCommand.None, 0), Touch(bar, 80));
        Touch(bar, 0, false);
        Assert.Equal((true, ScrollCommand.Row, 1), Touch(bar, 20 + 0x70));
    }

    [Fact]
    public void TheListKeepsItsCursorOneRowInsideTheView()
    {
        int sounds = 0;
        var list = new ListCursor(6) { Count = 20, KeySound = () => sounds++ };
        list.Start(10);
        Assert.Equal((10, 9), (list.Row, list.Top));                   // first row 10, then the cursor on it
        list.Keys((uint)PadButtons.Right);
        Assert.Equal((16, 14), (list.Row, list.Top));
        list.Keys((uint)PadButtons.Right);
        Assert.Equal((19, 14), (list.Row, list.Top));
        list.Keys((uint)PadButtons.Right);
        Assert.Equal((0, 0), (list.Row, list.Top));
        list.Keys((uint)PadButtons.Up);
        Assert.Equal((19, 14), (list.Row, list.Top));
        Assert.Equal(4, sounds);
        list.Scrolled(ScrollCommand.To, 3);
        Assert.Equal((7, 3), (list.Row, list.Top));
        list.Scrolled(ScrollCommand.To, 3);
        Assert.Equal(5, sounds);                                       // the same row again is silent
        list.Scrolled(ScrollCommand.To, 0);
        list.Scrolled(ScrollCommand.Row, -1);
        Assert.Equal((15, 14), (list.Row, list.Top));                  // the arrow goes round
    }

    private static (FakePlatform, JusGame) RealGame()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        Assert.Equal(SaveLoadResult.Ok, g.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));
        return (p, g);
    }

    private static void Frames(FakePlatform p, Action update, int n, bool touch = false, int x = 0, int y = 0, PadButtons key = 0)
    {
        for (int i = 0; i < n; i++)
        {
            p.Input = InputState.Next(p.Input, key, touch, x, y);
            update();
        }
    }

    [Fact]
    public void StageSelectScrollsByItsBar()
    {
        var (p, g) = RealGame();
        for (int i = 0; i < 5; i++) g.Globals.Save.Image.Data[0x9DC + i] = 0xFF;
        g.Globals.Battle.Raw.AsSpan(0xC, 4).Clear();
        var s = new VsStageSelectScene(g);
        Frames(p, s.Update, 40);
        Assert.True(s.InputEnabled);
        Assert.Equal(0, s.ScrollRow);
        CommuFriendPagesTests.Snapshot(p, "stage_0");
        Frames(p, s.Update, 1, true, 250, 24 + 4 + 0x88);              // the lower arrow
        Assert.Equal(1, s.ScrollRow);
        Assert.Equal(2, s.SelectedStage);
        Frames(p, s.Update, 1);
        int thumb = s.ListBar.ThumbY + 4;
        for (int d = 0; d <= 40; d += 8) Frames(p, s.Update, 1, true, 250, thumb + d);
        Assert.InRange(s.ScrollRow, 12, 18);
        CommuFriendPagesTests.Snapshot(p, "stage_1");
        Frames(p, s.Update, 2);
        Frames(p, s.Update, 1, true, 60, 24 + 5);                      // the first row in the view
        Assert.Equal(s.Unlocked[s.ScrollRow + 1], s.SelectedStage);
    }

    [Fact]
    public void ArenaListsScrollByTheirBars()
    {
        var (p, g) = RealGame();
        g.Globals.Save.Image.Data.AsSpan(0xA80, 3).Fill(0xFF);
        var tryScene = new JArenaMissionTryScene(g, 0);
        Frames(p, tryScene.Update, 60);
        CommuFriendPagesTests.Snapshot(p, "try_0");
        Frames(p, tryScene.Update, 1, true, 245, 0x21 + 0x87 - 4);
        Assert.Equal((1, 2), (tryScene.ScrollRow, tryScene.Cursor));
        Frames(p, tryScene.Update, 1);
        Frames(p, tryScene.Update, 1, true, 245, 0x21 + 0x87 - 14);    // below the thumb: a page less one row
        Assert.Equal(6, tryScene.ScrollRow);
        CommuFriendPagesTests.Snapshot(p, "try_1");

        p.Input = default;
        g.Globals.Save.ProgressFlags |= 0xF0040;
        var ranking = new JArenaRankingListScene(g, 0);
        Frames(p, ranking.Update, 40);
        CommuFriendPagesTests.Snapshot(p, "rank_0");
        Frames(p, ranking.Update, 1, true, 245, 0x29 + 0x7F - 4);
        Assert.Equal((1, 2), (ranking.ScrollRow, ranking.Row));
        Frames(p, ranking.Update, 1);
        Frames(p, ranking.Update, 1, true, 100, 0x2C + 0x20 + 4);
        Assert.Equal(2, ranking.Row);
        Frames(p, ranking.Update, 1);
        Frames(p, ranking.Update, 1, true, 130, 0x1E);                 // the third tab
        Assert.Equal(2, ranking.Group);
        CommuFriendPagesTests.Snapshot(p, "rank_1");
    }
}
