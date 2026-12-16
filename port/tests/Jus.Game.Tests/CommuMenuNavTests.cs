using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

/// <summary>CommuMenuTop navigation and decks as read from ov07 (0x02150344, 0x021503B0, FUN_02150BDC,
/// FUN_021517F4) and the CommuMenuWiFiError page (0x02164EE8 / 0x02165100).</summary>
public sealed class CommuMenuNavTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private readonly NoCommLink _comm = new();

    public CommuMenuNavTests() => _game = new JusGame(_p, new TestExternals());

    private void LoadRealSave() =>
        Assert.Equal(SaveLoadResult.Ok, _game.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));

    private int Run(ISceneTask s, Func<int, PadButtons>? input = null, int limit = 600)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, input?.Invoke(n) ?? 0, false, 0, 0);
            _p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    private (CommuMenuScene S, CommuMenuTopPage Top) Open()
    {
        var s = CommuMenuScene.Create35(_game, _comm);
        Run(s, limit: 1);
        var top = Assert.IsType<CommuMenuTopPage>(s.CurrentPage);
        Run(s, limit: 40);
        return (s, top);
    }

    [Fact]
    public void UsableDeckFollowsTheDeckValidation()
    {
        var deck = new ComicDeck(KomaTable.Load(_p.Assets), KomaShapes.Load(_p.Assets));
        Assert.False(CommuMenuTopPage.HasUsableDeck(_game.Globals.Save.Image.Data, deck));   // no decks
        // one deck holding only a leader-sealed battle koma is not usable (no support / help koma)
        var image = (byte[])_game.Globals.Save.Image.Data.Clone();
        image[DeckSaveData.CountOffset] = 1;
        var rec = DeckSaveData.Deck(image, 0);
        ComicDeck.ClearRecord(rec);
        rec[3] = 0x10;
        rec[0] = 0; rec[1] = 0;
        Assert.False(CommuMenuTopPage.HasUsableDeck(image, deck));
        LoadRealSave();
        Assert.True(CommuMenuTopPage.HasUsableDeck(_game.Globals.Save.Image.Data, deck));     // the player's decks
    }

    [Fact]
    public void LeftReturnsToTheLeftItemAndRightGoesBackToTheRetainedItem()
    {
        var (s, top) = Open();
        Run(s, n => n == 2 ? PadButtons.A : 0, limit: 3);        // into panel 1 (first item)
        Assert.Equal(8, top.Focus);
        Run(s, n => n == 2 ? PadButtons.Down : 0, limit: 3);
        Assert.Equal(9, top.Focus);
        Run(s, n => n == 2 ? PadButtons.Left : 0, limit: 3);     // 0x021503B0
        Assert.Equal(4, top.Focus);
        Run(s, n => n == 2 ? PadButtons.Right : 0, limit: 3);    // 0x02150344
        Assert.Equal(9, top.Focus);
    }

    [Fact]
    public void RightFromAFreshEntryGoesToThePanelsFirstItem()
    {
        // AddChild 0x021B7A58 gives each panel's first item +0x90 bit 0; 0x02150344 returns it
        var (s, top) = Open();
        Run(s, n => n == 2 ? PadButtons.Right : 0, limit: 3);
        Assert.Equal(8, top.Focus);
    }

    [Fact]
    public void HeldDownRepeatsAfterFifteenFramesThenEveryFour()
    {
        // FUN_02028F98: repeat once held for more than 0xF frames, then every 4 (links react to 0x80000002)
        var (s, top) = Open();
        Run(s, n => n == 2 ? PadButtons.A : 0, limit: 3);        // panel 1, item 8
        Assert.Equal(8, top.Focus);
        var seen = new List<int>();
        Run(s, n => { if (n > 1) seen.Add(top.Focus); return PadButtons.Down; }, limit: 20);
        seen.Add(top.Focus);
        // seen[k] = focus after held frame k + 1
        Assert.Equal(9, seen[0]);                                // trigger
        Assert.Equal(9, seen[14]);                               // frame 15: no repeat yet
        Assert.Equal(10, seen[15]);                              // frame 16: first repeat
        Assert.Equal(10, seen[17]);                              // frame 18
        Assert.Equal(11, seen[18]);                              // frame 19 = 0xF + 4
    }

    [Fact]
    public void TouchFocusesFirstAndPressesWhenFocused()
    {
        var (s, top) = Open();
        // left item 5 at (0x25, 0x6A), box (-34..33, -25..25)
        TouchAt(s, 0x25, 0x6A);
        Assert.Equal(5, top.Focus);
        Assert.False(s.Finished);
        TouchAt(s, 0x24, 0xA0);                                  // left item 6: focus only
        Assert.Equal(6, top.Focus);
        Assert.Equal(0, _game.Globals.Director.ExitCode);
        TouchAt(s, 0x24, 0xA0);                                  // focused: pressed → exit code 1
        Assert.True(Run(s) > 0);
        Assert.Equal(1, _game.Globals.Director.ExitCode);
    }

    [Fact]
    public void NoDeckMessageClosesWithAAfterItHasOpened()
    {
        var (s, top) = Open();
        Run(s, n => n == 2 ? PadButtons.A : 0, limit: 3);        // into panel 1
        Run(s, n => n == 2 ? PadButtons.A : 0, limit: 3);        // item 8 without a deck
        Assert.Contains((0x78, 2), _p.SoundLog.Effects);
        Assert.Equal(0x50, top.Message);
        Run(s, n => n == 2 ? PadButtons.A : 0, limit: 3);        // still sliding in: ignored
        Assert.Equal(0x50, top.Message);
        Run(s, limit: 10);
        Run(s, n => n == 1 ? PadButtons.A : 0, limit: 12);       // kind 3: A closes (SE 0x78/0), slide out
        Assert.Null(top.Message);
        Assert.Contains((0x78, 0), _p.SoundLog.Effects);
    }

    private void TouchAt(ISceneTask s, int x, int y)
    {
        _p.Input = InputState.Next(default, 0, true, x, y);
        s.Update();
        _p.Input = InputState.Next(_p.Input, 0, false, x, y);
        s.Update();
    }

    [Fact]
    public void BInAPanelIsTheBackButton()
    {
        var (s, top) = Open();
        Run(s, n => n == 2 ? PadButtons.A : 0, limit: 3);
        Assert.Equal(8, top.Focus);
        Assert.True(Run(s, n => n == 2 ? PadButtons.B : 0) > 0);
        Assert.Contains((0x78, 1), _p.SoundLog.Effects);
        Assert.Equal(0, _game.Globals.Director.ExitCode);
    }

    [Fact]
    public void WfcErrorPageReturnsToTheTopWithoutInput()
    {
        LoadRealSave();
        var (s, top) = Open();
        // left 5 → A into panel 2 (item 13 = Nintendo WFC) → A: the native link fails → page 0x18
        bool sawError = false;
        Run(s, n =>
        {
            sawError |= s.CurrentPage is CommuWiFiErrorPage;
            return n switch { 2 => PadButtons.Down, 4 => PadButtons.A, 6 => PadButtons.A, _ => 0 };
        }, limit: 120);
        Assert.True(sawError);
        var back = Assert.IsType<CommuMenuTopPage>(s.CurrentPage);
        Assert.NotSame(top, back);
        Assert.False(_comm.WiFiErrorPending);
        Assert.False(s.Finished);
    }
}
