using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Tests;

public sealed class EndingStaffRollTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public EndingStaffRollTests() => _game = new JusGame(_p, new TestExternals());

    private EndingStaffRoll? Create()
    {
        if (EndingStaffRoll.ReadTables(_game.Tables) is not { } t) return null;
        var res = new ResourceManager(_p.Assets);
        res.Mount("ending/ending.aar");
        return new EndingStaffRoll(res, _p.Assets, t.LineY, t.Backs);
    }

    [Fact]
    public void TheTablesComeFromOverlay0()
    {
        var t = EndingStaffRoll.ReadTables(_game.Tables);
        if (t is null) return;                                        // data predates the export
        var (y, backs) = t.Value;
        Assert.Equal(88, y[0]);                                       // one line: y 88
        Assert.Equal([52, 88, 124], y[14..17]);                       // three lines
        Assert.Equal(("ending/staff_back00.atm", "ending/staff_back00.dig"), backs[0]);
        Assert.Equal(("ending/staff_back03.atm", "ending/staff_back02.dig"), backs[3]);
    }

    [Fact]
    public void BackgroundsSlideInThenAPageShowsFor180Frames()
    {
        var s = Create();
        if (s is null) return;
        Assert.Equal(unchecked((int)0xFFF00000), s.BackTopX);
        Assert.Equal(0x100000, s.BackBottomX);
        s.Start();
        for (int i = 0; i < 30; i++) s.Update();
        Assert.Equal(0, s.BackTopX);                                  // 'D2', 30 frames
        Assert.NotEqual(0, s.BackBottomX);                            // DelayStart: 10 frames later
        Assert.False(s.GroupShown);
        for (int i = 0; i < 10; i++) s.Update();
        Assert.Equal(0, s.BackBottomX);
        Assert.False(s.GroupShown);                                   // the task ran before the controllers (0x80000 / 0xA0000)
        s.Update();
        Assert.True(s.GroupShown);                                    // pages filled when both have stopped
        Assert.True(s.TopLineShown(0));
        Assert.Equal(88, s.TopLineY(0));                              // the header is the page's only line
        Assert.Equal("ShowPage", s.TaskName);
        for (int i = 0; i < 181; i++) s.Update();
        Assert.Equal("WaitSlideOut", s.TaskName);                     // record (2, 0): +0x69 = 1 → slide out
    }

    /// <summary>The controllers run after the task that makes them, still in the same frame.</summary>
    [Fact]
    public void ASlideTakesItsFirstStepInTheFrameThatStartsIt()
    {
        var s = Create();
        if (s is null) return;
        s.Start();
        int start = s.BackTopX;
        s.StepControllers();                                          // what EndingScene does at the end of that frame
        Assert.NotEqual(start, s.BackTopX);
    }

    [Fact]
    public void TheRollEndsWithARequestForTheCopyright()
    {
        var s = Create();
        if (s is null) return;
        s.Start();
        int n = 0;
        while (!s.RequestCopyright && n < 200_000) { s.Update(); n++; }
        Assert.True(s.RequestCopyright);
    }
}
