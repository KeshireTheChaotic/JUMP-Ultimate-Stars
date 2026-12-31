using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Tests;

/// <summary>What the comparison with the original in melonDS (2026-12-29) settled: placement of 3D pictures, the two kinds of
/// text, the drawing order of widgets, and the screens' colours.</summary>
public sealed class OriginalComparisonTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _g;

    public OriginalComparisonTests()
    {
        _g = new JusGame(_p, new TestExternals());
        Assert.Equal(SaveLoadResult.Ok, _g.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));
    }

    // ---- 3D pictures (FlatPolygon) ----

    [Fact]
    public void OnlyACornerAtLineOneMovesUp()
    {
        for (int y = 0; y <= 192; y++)
        {
            Assert.Equal(y == 1 ? 0 : y, FlatPolygon.Line(0, y));
            Assert.Equal(y == 1 ? 0 : y, FlatPolygon.Line(y, 0));
            Assert.Equal(y == 1 ? 0 : y, FlatPolygon.Line(100, y - 100));
            Assert.Equal(y, FlatPolygon.Bottom(y - 8, y - 8, 8));                  // one line left on the screen is still drawn
        }
        Assert.Equal(140, FlatPolygon.Column(100, 40));
        Assert.Equal(120, FlatPolygon.Column(100, 40, 0x800));
    }

    [Fact]
    public void APixelShowsTheTextureAtItsStartNotItsMiddle()
    {
        static short[] T(int first, int n, int size, int from, int to) { var t = new short[n]; FlatPolygon.Texels(t, first, size, from, to); return t; }
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7], T(0, 8, 8, 0, 8 * 16));
        Assert.Equal([0, 0, 1, 1, 2, 2, 3, 3], T(0, 8, 8, 0, 4 * 16));          // twice as large
        Assert.Equal([0, 2, 4, 6], T(0, 4, 4, 0, 8 * 16));                      // half as large
        Assert.Equal([7, 6, 5, 4, 3, 2, 1, 0], T(0, 8, 8, 8 * 16 - 8, -8));     // flipped: end − ½ to start − ½
        Assert.Equal([3, 4, 5], T(3, 3, 8, 0, 8 * 16));                         // cut on the left
    }

    // ---- text ----

    [Fact]
    public void ASpaceIsHalfACellOnBackgroundTextsAndAFullCellOnSprites()
    {
        var f = AlftFont.Load(_p.Assets, "font/jskfont.aft");
        Assert.False(f.IsHalfWidth(0x20));
        TextCanvas C(bool tiles) { var c = new TextCanvas(f, 61, 16, tiles); c.Print("A B"); return c; }
        Assert.Equal(2 * f.CellWidth + (f.CellWidth >> 1), C(true).CursorX);
        Assert.Equal(3 * f.CellWidth, C(false).CursorX);
    }

    // ---- drawing order ----

    [Fact]
    public void WidgetsAreInFrontOfPlainSpritesAndGroupsKeepTheirOrder()
    {
        var res = new ResourceManager(_p.Assets);
        res.Mount("Common/button.aar");
        var bank = new DstxBank(res.Read(0x510000, (byte)'@'), x => res.Read(x, (byte)'B'));
        var motions = new AlmtMotionSet(res.Read(0x510000, (byte)'A'));
        SpriteWidget Sprite(int prio, int group = 0) => new(bank, motions, 0x510000) { DrawPrio = prio, DrawGroup = group };
        var stage = new Stage();
        var button = stage.Add(Sprite(0x21000));
        button.State.SetIdleMotion(0x510000);                                   // an ALWidget
        var title = stage.Add(Sprite(0x20000));                                 // a plain sprite, nearer by its DrawPrio
        var late = stage.Add(Sprite(0x40000, group: 2));
        Assert.True(button.IsObj);
        Assert.Equal([title, button, late], stage.DrawOrder(0));
    }

    // ---- main menu ----

    [Fact]
    public void TheMainMenuKeepsRunningAfterB()
    {
        var s = new TopMenuScene(_g, 6);
        var prev = default(InputState);
        for (int n = 1; n <= 60 && !s.Finished; n++)
        {
            prev = InputState.Next(prev, n == 30 ? PadButtons.B : 0, false, 0, 0);
            _p.Input = prev;
            s.Update();                                                        // the cursor is 8 = back: not one of the eight buttons
        }
        Assert.True(s.Finished);
        Assert.Equal(8, _g.Globals.Director.ExitCode);
    }

    // ---- stage select ----

    private VsStageSelectScene StageSelect(int mode, out Action<int, PadButtons> frames)
    {
        var s = new VsStageSelectScene(_g, mode);
        frames = (n, k) => { for (int i = 0; i < n; i++) { _p.Input = InputState.Next(_p.Input, k, false, 0, 0); s.Update(); } };
        frames(40, 0);
        return s;
    }

    [Fact]
    public void OnlyStartLeavesTheStagePreview()
    {
        var s = StageSelect(0, out var frames);
        frames(1, PadButtons.Start); frames(60, 0);
        Assert.True(s.PreviewOnBottom);
        frames(1, PadButtons.B); frames(60, 0);
        Assert.True(s.PreviewOnBottom);                                         // as in the original
        Assert.False(s.Finished);
        frames(1, PadButtons.Start); frames(60, 0);
        Assert.False(s.PreviewOnBottom);
        frames(1, PadButtons.B); frames(60, 0);
        Assert.True(s.Finished);
    }

    [Fact]
    public void AStageSelectButtonActsWhenItsPressedMotionHasEnded()
    {
        var s = StageSelect(0, out var frames);
        frames(1, PadButtons.Y);
        Assert.False(s.SmallMap);                                               // 0x021B6760: the handler runs after the motion
        frames(30, 0);
        Assert.True(s.SmallMap);
    }

    // ---- deck editor ----

    [Fact]
    public void TheHelpPageHidesTheListsFrameUntilTheListHasTheFocusAgain()
    {
        var s = new DeckMakeScene(_g, 1);
        void Frames(int n, PadButtons k = 0) { for (int i = 0; i < n; i++) { _p.Input = InputState.Next(_p.Input, k, false, 0, 0); s.Update(); } }
        Frames(60);
        Assert.False(s.List!.FocusLost);
        Frames(1, PadButtons.Select); Frames(80);
        Assert.NotNull(s.Help);
        Assert.True(s.List.FocusLost);
        Frames(1, PadButtons.B); Frames(80);
        Assert.Null(s.Help);
        Assert.False(s.List.FocusLost);
        Frames(1, PadButtons.B); Frames(30);                                    // "do you want to save?"
        Assert.True(s.Window.TakesFocus);
        Assert.True(s.List.FocusLost);
    }
}
