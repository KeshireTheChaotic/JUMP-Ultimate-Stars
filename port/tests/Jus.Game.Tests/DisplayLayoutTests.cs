using Jus.Host;

namespace Jus.Game.Tests;

public sealed class DisplayLayoutTests
{
    [Theory]
    [InlineData(512, 768, 2, false)]
    [InlineData(1280, 720, 2, true)]
    [InlineData(1920, 1080, 3, true)]
    [InlineData(3440, 1440, 6, true)]
    [InlineData(3840, 2160, 7, true)]
    [InlineData(5120, 2160, 10, true)]
    [InlineData(7680, 2160, 11, true)]
    public void NativePixelsAreSquareAndDeckCoordinatesRoundTrip(int width, int height, int scale, bool across)
    {
        var layout = DisplayLayout.Create(width, height, ScreenArrangement.Auto, Upscaler.Integer, false);
        var deck = layout.Deck;
        Assert.Equal(2, layout.Count);
        Assert.Equal((256 * scale, 192 * scale), (deck.W, deck.H));
        Assert.Equal(across ? layout.Top.Right : layout.Top.X, deck.X);
        Assert.Equal(across ? layout.Top.Y : layout.Top.Bottom, deck.Y);
        Assert.False(deck.MapTouch(layout.Top.X, layout.Top.Y, out _, out _));
        Assert.False(deck.MapTouch(deck.Right, deck.Bottom - 1, out _, out _));
        Assert.False(deck.MapTouch(deck.X - 1, deck.Y, out _, out _));
        foreach (int px in new[] { 0, 1, 47, 128, 255 })
            foreach (int py in new[] { 0, 1, 48, 96, 191 })
            {
                Assert.True(deck.MapTouch(deck.X + px * scale + scale - 1, deck.Y + py * scale, out int x, out int y));
                Assert.Equal((px, py), (x, y));
            }
    }

    [Fact]
    public void EveryPresetFitsWithoutCroppingOrOverlappingTheTwoScreens()
    {
        foreach (var size in Resolution.Presets)
        {
            Assert.True(Resolution.TryParse(size.ToString(), out var parsed));
            Assert.Equal(size, parsed);
            foreach (var mode in Enum.GetValues<ScreenArrangement>())
                foreach (int detail in new[] { 1, 2 })
                {
                    var layout = DisplayLayout.Create(size.Width, size.Height, mode, Upscaler.Integer, false, detail);
                    Assert.True(layout.Top.Right <= layout.Deck.X || layout.Top.Bottom <= layout.Deck.Y);
                    Assert.True(layout.Top.X >= 0 && layout.Top.Y >= 0);
                    Assert.True(layout.Deck.Right <= size.Width && layout.Deck.Bottom <= size.Height);
                    Assert.Equal(layout.Top.W, layout.Deck.W);
                    Assert.Equal(192 * detail, layout.Deck.SourceY);
                }
        }
    }

    [Theory]
    [InlineData(3840, 2160, 1, 11)]
    [InlineData(3840, 2160, 2, 5)]
    [InlineData(5120, 2160, 2, 5)]
    [InlineData(7680, 2160, 2, 5)]
    public void SharedStageExtendsAtTheSameScaleAsTheCentre(int w, int h, int detail, int scale)
    {
        var p = DisplayLayout.Create(w, h, ScreenArrangement.Auto, Upscaler.Integer, true, detail, true);
        Assert.Equal(3, p.Count);
        Assert.Equal(p.Top.X, p.Left.Right);
        Assert.Equal(p.Top.Right, p.Right.X);
        Assert.Equal(p.Top.SourceW, p.Left.SourceX + p.Left.SourceW);
        Assert.Equal(0, p.Right.SourceX);
        Assert.Equal(192 * detail * 2, p.Right.SourceY);
        Assert.False(p.Deck.MapTouch(w / 2, h / 2, out _, out _));
        for (int i = 0; i < p.Count; i++)
        {
            Assert.Equal(p[i].W, p[i].SourceW * scale);
            Assert.Equal(p[i].H, p[i].SourceH * scale);
        }
        Assert.True(p.Left.X >= 0 && p.Right.Right <= w);
        Assert.Equal(1, DisplayLayout.Create(w, h, ScreenArrangement.Auto, Upscaler.Integer, true, detail).Count);
    }

    [Fact]
    public void FitAndUndersizedWindowsKeepBothPictures()
    {
        var fit = DisplayLayout.Create(1920, 1080, ScreenArrangement.Stacked, Upscaler.Fit, false);
        Assert.Equal((720, 540), (fit.Top.W, fit.Top.H));
        var small = DisplayLayout.Create(320, 240, ScreenArrangement.SideBySide, Upscaler.Integer, false);
        Assert.Equal((160, 120), (small.Top.W, small.Top.H));
        Assert.Equal(ScreenArrangement.SideBySide, Resolution.ParseMode<ScreenArrangement>("side-by-side"));
        Assert.False(Resolution.TryParse("3840x0", out _));
        Assert.False(Resolution.TryParse("99999x2160", out _));
    }

    [Fact]
    public void BattlePageKeepsDraftAcrossTabsAndCanCancel()
    {
        var original = new DisplaySettings(new(3840, 2160), ScreenArrangement.Auto, Upscaler.Integer, true);
        DisplaySettings? result = null;
        var editor = new DisplayPanel(original, value => result = value, () => { });
        editor.Key(9);
        editor.Key(0x27);
        editor.Key(0x1B);
        Assert.Null(result);
        editor = new DisplayPanel(original, value => result = value, () => { });
        editor.Click(30, 130);
        editor.Click(220, 10);
        editor.Click(220, 34);
        editor.Click(220, 58);
        editor.Click(220, 82);
        editor.Click(220, 106);
        editor.Key(9);
        editor.Key(0x0D);
        Assert.Equal(new BattleHudSettings(false, false, false, 105, 3), result!.Value.Hud);
    }

    [Fact]
    public void DisplayEditorAppliesOnlyConfirmedChanges()
    {
        var original = new DisplaySettings(new(3840, 2160), ScreenArrangement.Auto, Upscaler.Integer, true);
        DisplaySettings? result = null;
        int closed = 0;
        var editor = new DisplayPanel(original, value => result = value, () => closed++);
        editor.Key(0x27);
        editor.Key(0x1B);
        Assert.Null(result);
        editor = new DisplayPanel(original, value => result = value, () => closed++);
        editor.Click(230, 45);
        editor.Click(230, 78);
        editor.Click(230, 110);
        editor.Key(0x0D);
        Assert.Equal(original with { Screens = ScreenArrangement.Stacked, Scaling = Upscaler.Fit, Wide = false }, result);
        Assert.Equal(2, closed);
    }
}
