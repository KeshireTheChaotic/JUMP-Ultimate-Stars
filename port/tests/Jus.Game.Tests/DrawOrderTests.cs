using Jus.Game.Engine;

namespace Jus.Game.Tests;

/// <summary>The display draw order: FUN_02031EAC walks the sorted draw list from the tail, and the OBJ writer fills
/// OAM top-down (0x0203F5C8 / FUN_02041164), so a higher DrawPrio is further back and, among equal keys, the
/// drawable inserted last (FUN_0201CCA0, re-inserted by FUN_02014DC4 / FUN_02014AE0) is in front.</summary>
public sealed class DrawOrderTests
{
    [Fact]
    public void HigherPriorityIsFurtherBackAndTheNewestEqualOneIsInFront()
    {
        var stage = new Stage();
        var back = stage.Add(new Widget { DrawPrio = 0x20000 });
        var a = stage.Add(new Widget { DrawPrio = 0x10000 });
        var b = stage.Add(new Widget { DrawPrio = 0x10000 });
        Assert.Equal([back, a, b], stage.DrawOrder(0));                 // drawn back to front
        Assert.Same(b, Front(stage));
    }

    [Fact]
    public void ChangingPriorityOrShowingAgainReinserts()
    {
        var stage = new Stage();
        var a = stage.Add(new Widget { DrawPrio = 0x10000 });
        var b = stage.Add(new Widget { DrawPrio = 0x10000 });
        a.DrawPrio = 0x10010;                                           // same key (>> 4 differs by one step only)…
        a.DrawPrio = 0x10000;                                           // …and back: re-inserted twice
        Assert.Equal([b, a], stage.DrawOrder(0));
        b.Visible = false;
        b.Visible = true;                                               // FUN_02014AE0 re-inserts
        Assert.Equal([a, b], stage.DrawOrder(0));
        b.DrawPrio = 0x10000;                                           // unchanged: FUN_02014DC4 returns
        Assert.Equal([a, b], stage.DrawOrder(0));
    }

    private static Widget Front(Stage s) => s.DrawOrder(0)[^1];
}
