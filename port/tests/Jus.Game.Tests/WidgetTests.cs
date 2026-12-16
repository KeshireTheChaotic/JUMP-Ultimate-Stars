using Jus.Game.Engine;

namespace Jus.Game.Tests;

public sealed class WidgetTests
{
    private static List<int> Times(Tween t, int steps)
    {
        var list = new List<int>();
        for (int i = 0; i < steps; i++) { t.Step(); list.Add(t.Time); }
        return list;
    }

    private static Tween Make(int frames, int flags, bool repeat) => new(LinearInterpolator.Linear, [0], [0x1000], frames, flags, repeat, _ => { });

    [Fact]
    public void RepeatingPingPongTurnsRoundAtBothEnds()
    {
        // TopMenu's focus pulse: 30 frames, flags 0 → halved to 15
        var t = Make(30, 0, repeat: true);
        Assert.Equal(15, t.Duration);
        Assert.Equal([.. Enumerable.Range(1, 15), .. Enumerable.Range(0, 15).Reverse(), 1, 2], Times(t, 32));
        Assert.True(t.Running);
    }

    [Fact]
    public void OneShotWithWrapFinishesAtTheEndAndDestroys()
    {
        // Title's effect "Scale" tween: 4 frames, flags 0xB (wrap + destroy, no halving)
        var w = new Widget { Scale = 0x1333 };
        var t = w.Attach(Tween.Scale(w, 0x1000, 4, 0xB, repeat: false));
        var stage = new Stage();
        stage.Add(w);
        var scales = new List<int>();
        for (int i = 0; i < 5; i++) { stage.Update(); scales.Add(w.Scale); }
        Assert.Equal(0x1000, scales[3]);
        Assert.Equal(0x1000, scales[4]);
        Assert.True(t.Destroyed);
        Assert.Empty(w.Controllers);
    }

    [Fact]
    public void NonRepeatingPingPongGoesThereAndBackOnce()
    {
        var t = Make(8, 0, repeat: false);                          // D = 4
        Assert.Equal([1, 2, 3, 4, 3, 2, 1, 0, 0], Times(t, 9));
        Assert.False(t.Running);
        var r = Make(8, Tween.FlagReverse, repeat: false);          // starts at the end, going back
        Assert.Equal(4, r.Time);
        Assert.Equal([3, 2, 1, 0, 1, 2, 3, 4, 4], Times(r, 9));
        Assert.False(r.Running);
    }

    [Fact]
    public void RepeatingWrapStartsAgain()
    {
        var t = Make(3, Tween.FlagWrap, repeat: true);
        Assert.Equal([1, 2, 0, 1, 2, 0], Times(t, 6));
    }

    [Fact]
    public void ChildrenFollowTheirParentAndItsScale()
    {
        var stage = new Stage();
        var parent = stage.Add(new Widget { X = 100 << 12, Y = 50 << 12, Scale = 0x2000 });
        var child = parent.Add(new Widget { X = 10 << 12, Y = -4 << 12, Scale = 0x800 });
        Assert.Equal((120 << 12, 42 << 12), child.WorldPosition);
        Assert.Equal(0x1000, child.WorldScale);
        parent.Visible = false;
        Assert.False(child.WorldVisible);
    }

    [Fact]
    public void HigherDrawPrioIsFurtherBackAndTouchFindsTheFrontWidget()
    {
        var stage = new Stage();
        var back = stage.Add(new Widget { DrawPrio = 0xE0000, TouchBox = (-10, -10, 10, 10) });
        var front = stage.Add(new Widget { TouchBox = (-10, -10, 10, 10) });
        var later = stage.Add(new Widget { DrawPrio = 0xE0000 });
        Assert.Equal([back, later, front], stage.DrawOrder(0));
        Assert.Same(front, stage.HitTest(5, 5));
        front.Visible = false;
        Assert.Same(back, stage.HitTest(5, 5));
        Assert.Null(stage.HitTest(11, 0));
    }

    [Fact]
    public void UpdateCallbacksRunAndDestroyedWidgetsAreDropped()
    {
        var stage = new Stage();
        int calls = 0;
        var w = stage.Add(new Widget { OnUpdate = _ => calls++ });
        stage.Update();
        stage.Update();
        Assert.Equal(2, calls);
        w.Destroy();
        stage.Update();
        Assert.Empty(stage.Root.Children);
        Assert.Equal(2, calls);
    }
}
