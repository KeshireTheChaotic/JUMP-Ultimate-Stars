using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Tests;

/// <summary>The ov05 KomaList (KomaList_Create 0x0214F598, list widget 0x021D149C) driven with real input.</summary>
public sealed class KomaListTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _g;
    private readonly ComicDeck _deck;
    private readonly List<(int Ev, int Arg, int? Id)> _events = [];
    private InputState _input;
    private bool _answer = true;

    public KomaListTests()
    {
        _g = new JusGame(_p, new TestExternals());
        Assert.Equal(SaveLoadResult.Ok, _g.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));
        _deck = new ComicDeck(KomaTable.Load(_p.Assets), KomaShapes.Load(_p.Assets));
        _deck.Load(DeckSaveData.Deck(_g.Globals.Save.Image.Data, 0));
        _g.Globals.Session.ResetSlots();
        // own every koma (save +0x8F4 bits) so the list is long enough to scroll
        for (int i = 0; i < 0x74; i++) _g.Globals.Save.Image.Data[0x8F4 + i] = 0xFF;
    }

    private KomaList Create(int mode = 0)
    {
        var res = new ResourceManager(_p.Assets);
        foreach (var a in new[] { "deckmake/deckmake.aar", "Common/title_icon_2d.aar", "Common/button.aar", "deckmake/list_obj.aar", "deckmake/list_koma1.aar" })
            res.Mount(a);
        var list = new KomaList(_g, mode == 2 ? new ComicDeck(_deck.Komas, _deck.Shapes) : _deck, KomaText.Load(_p.Assets),
            AlftFont.Load(_p.Assets, "font/jskfont.aft"), mode, 0, mode == 2 ? null : _g.Globals.Session, res);
        list.SetCallback((ev, arg, e) => { _events.Add((ev, arg, e?.Id)); return _answer; });
        return list;
    }

    private void Frame(KomaList list, PadButtons keys = 0)
    {
        _input = InputState.Next(_input, keys, false, 0, 0);
        _p.Input = _input;
        list.Update();
    }

    private void Touch(KomaList list, int x, int y)
    {
        _input = InputState.Next(_input, 0, true, x, y);
        _p.Input = _input;
        list.Update();
        _input = InputState.Next(_input, 0, false, x, y);
    }

    private KomaList Ready(int mode = 0)
    {
        var list = Create(mode);
        Frame(list);                                   // FUN_0214FF54 unlocks
        list.Enable();                                 // the owner's FUN_0214FE78
        _events.Clear();
        _p.SoundLog.Effects.Clear();
        return list;
    }

    [Fact]
    public void EntriesAreTheOwnedKomaSortedBySeriesRank()
    {
        var list = Create();
        var sort = _g.Tables!.SeriesSort;
        var expected = _deck.Komas.Records.Where(k => _g.Globals.Save.KomaOwned(k.Id))
            .OrderBy(k => k.Id + sort[k.Series] * 0x400).Select(k => k.Id).ToList();
        Assert.Equal(expected, list.Entries.Select(k => k.Id).ToList());
        Assert.Equal(0, list.Cursor);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6], list.ButtonKinds);
        Assert.Equal([0, 2, 5, 6], Create(2).ButtonKinds);
    }

    [Fact]
    public void NoInputUntilEnabledAndUnlocked()
    {
        var list = Create();
        Frame(list, PadButtons.Down);
        Assert.Equal(0, list.Cursor);                  // locked, then disabled (FUN_0214FE54)
        Frame(list);
        Frame(list, PadButtons.Down);
        Assert.Equal(0, list.Cursor);
        list.Enable();
        Frame(list);
        Frame(list, PadButtons.Down);
        Assert.Equal(1, list.Cursor);
    }

    [Fact]
    public void UpDownWrapAndReportTheCursor()
    {
        var list = Ready();
        int n = list.Entries.Count;
        Assert.True(n > KomaList.VisibleRows + 2);
        Frame(list, PadButtons.Up);
        Assert.Equal(n - 1, list.Cursor);
        Assert.Equal((n - KomaList.VisibleRows) * KomaList.RowHeight, list.Scroll);
        Assert.Equal((1, n - 1, (int?)null), _events[^1]);
        Frame(list);
        Frame(list, PadButtons.Down);
        Assert.Equal(0, list.Cursor);
        Assert.Equal(0, list.Scroll);
        Assert.All(_p.SoundLog.Effects, e => Assert.Equal((0x78, 3), e));   // the skin's FUN_02150724, once per row
    }

    [Fact]
    public void TheViewKeepsOneRowBelowTheCursor()
    {
        var list = Ready();
        for (int i = 0; i < 7; i++) { Frame(list, PadButtons.Down); Frame(list); }
        Assert.Equal(7, list.Cursor);
        Assert.Equal(0, list.Scroll);
        Frame(list, PadButtons.Down);
        Assert.Equal(8, list.Cursor);
        Assert.Equal(KomaList.RowHeight, list.Scroll); // (8 + 1) rows reach past the 9-row view
    }

    [Fact]
    public void HoldingDownRepeatsAfter15FramesThenEvery4()
    {
        var list = Ready();
        for (int i = 0; i < 16; i++) Frame(list, PadButtons.Down);
        Assert.Equal(2, list.Cursor);                  // the trigger and the first repeat (frame 16)
        for (int i = 0; i < 4; i++) Frame(list, PadButtons.Down);
        Assert.Equal(3, list.Cursor);
    }

    [Fact]
    public void RightAndLeftPage()
    {
        var list = Ready();
        Frame(list, PadButtons.Right);
        Assert.Equal(KomaList.VisibleRows, list.Cursor);
        // FUN_021ADB60: scroll row 9 (the cursor follows to 10), then cursor 9 scrolls back one row for the margin
        Assert.Equal((KomaList.VisibleRows - 1) * KomaList.RowHeight, list.Scroll);
        Frame(list);
        Frame(list, PadButtons.Left);
        Assert.Equal(0, list.Cursor);
        Frame(list);
        Frame(list, PadButtons.Left);                 // at 0: wraps to the end
        Assert.Equal(list.Entries.Count - 1, list.Cursor);
    }

    [Fact]
    public void AOnAKomaInTheDeckBuzzes()
    {
        var list = Ready();
        int i = list.Entries.ToList().FindIndex(k => _deck.Placed.Any(p => p.Koma.Id == k.Id));
        Assert.True(i >= 0);
        Assert.False(list.Available(list.Entries[i]));
        while (list.Cursor != i) { Frame(list, PadButtons.Down); Frame(list); }
        _p.SoundLog.Effects.Clear();
        _events.Clear();
        Frame(list, PadButtons.A);
        Assert.Equal([(0x78, 2)], _p.SoundLog.Effects);
        Assert.DoesNotContain(_events, e => e.Ev == 2);
        Assert.False(AlWidgetState.InputLockAll);      // FUN_021516B4 unlocks
    }

    [Fact]
    public void AOnAFreeKomaReportsItAndClearsItsNewBit()
    {
        var list = Ready();
        int i = list.Entries.ToList().FindIndex(list.Available);
        while (list.Cursor != i) { Frame(list, PadButtons.Down); Frame(list); }
        _p.SoundLog.Effects.Clear();
        var k = list.Entries[i];
        var save = _g.Globals.Save.Image.Data;
        save[0x968 + (k.Id >> 5) * 4 + ((k.Id & 31) >> 3)] |= (byte)(1 << (k.Id & 7));
        Frame(list, PadButtons.A);
        Assert.Equal((2, i, (int?)k.Id), _events[^1]);
        Assert.Equal([(0x78, 0)], _p.SoundLog.Effects);
        Assert.Equal(0, save[0x968 + (k.Id >> 5) * 4 + ((k.Id & 31) >> 3)] & (1 << (k.Id & 7)));
        Assert.True(AlWidgetState.InputLockAll);       // the press keeps the lock (+0xB1)
    }

    [Fact]
    public void TouchMovesTheCursorThenChooses()
    {
        var list = Ready();
        Touch(list, 40, KomaList.ListY + 2 * KomaList.RowHeight + 3);
        Assert.Equal(2, list.Cursor);
        Assert.DoesNotContain(_events, e => e.Ev == 2);
        Frame(list);
        _answer = false;                               // the owner refuses: the press just ends
        Touch(list, 40, KomaList.ListY + 2 * KomaList.RowHeight + 3);
        if (list.Available(list.Entries[2])) Assert.Equal((2, 2, (int?)list.Entries[2].Id), _events[^1]);
        else Assert.Equal([(0x78, 2)], _p.SoundLog.Effects);
        Assert.False(AlWidgetState.InputLockAll);
    }

    [Fact]
    public void BAndStartReportTheirButtonAfterThePressMotion()
    {
        var list = Ready();
        Frame(list, PadButtons.B);
        int n = 0;
        while (!_events.Any(e => e.Ev == 0) && n++ < 60) Frame(list);
        Assert.Equal((0, 0, (int?)null), _events.First(e => e.Ev == 0));
        Assert.False(list.Enabled);                    // FUN_0214FE54
        Assert.Single(_p.SoundLog.Effects);
        Assert.Contains(_p.SoundLog.Effects[0], new[] { (0x78, 1), (0x78, 2) });
    }

    [Fact]
    public void YUnlocksAndReportsKind2()
    {
        var list = Ready(2);
        Frame(list, PadButtons.Y);
        int n = 0;
        while (!_events.Any(e => e.Ev == 0) && n++ < 60) Frame(list);
        Assert.Equal((0, 2, (int?)null), _events.First(e => e.Ev == 0));
        Assert.True(list.Enabled);
        Assert.False(AlWidgetState.InputLockAll);
    }
    /// <summary>The J Power list (mode 1): dark names on the white rows, and the back button in front of the frame map.</summary>
    [Fact]
    public void TheJPowerListShowsNamesAndTheBackButton()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        g.Start();
        g.Globals.Save.Image.Data.AsSpan(0x8F4, 0x74).Fill(0xFF);                       // every koma is owned
        var scene = new JPowerKomaListScene(g, 0);
        for (int i = 0; i < 40; i++) scene.Update();
        int Dark(int x0, int y0, int x1, int y1)
        {
            int n = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    if ((p.BottomScreen.Pixels[y * 256 + x] & 0xFF) < 0x40) n++;
            return n;
        }
        Assert.InRange(Dark(26, 42, 100, 54), 20, 500);                                 // the second row's name
        Assert.InRange(Dark(208, 176, 256, 192), 100, 740);                             // B: neither empty nor all black
        Assert.DoesNotContain(p.Logs, l => l.Contains("unavailable"));
    }
    private static (JPowerKomaListScene Scene, Action<PadButtons> Key, Action<int, int> Touch) Panels(FakePlatform p)
    {
        var g = new JusGame(p, new TestExternals());
        g.Start();
        g.Globals.Save.Image.Data.AsSpan(0x8F4, 0x74).Fill(0xFF);
        var scene = new JPowerKomaListScene(g, 0);
        void Run() { do { p.Input = default; scene.Update(); } while (scene.Panels.TransitionActive); }
        for (int i = 0; i < 40; i++) scene.Update();
        p.SoundLog.Effects.Clear();
        return (scene, k => { p.Input = InputState.Next(default, k, false, 0, 0); scene.Update(); Run(); },
            (x, y) => { p.Input = InputState.Next(default, default, true, x, y); scene.Update(); Run(); });
    }

    /// <summary>FUN_02152C7C / FUN_02153070 / FUN_02153120: B goes to the close button and from there closes without a
    /// change; A on it clears the filter.</summary>
    [Fact]
    public void TheCloseButtonKeepsOrClearsTheFilter()
    {
        var p = new FakePlatform();
        var (s, key, _) = Panels(p);
        int all = s.List.Entries.Count;
        key(PadButtons.L);
        Assert.Equal((1, 0), (s.Panels.Mode, s.Panels.Cursor));
        Assert.Equal([(0x78, 3)], p.SoundLog.Effects);
        p.SoundLog.Effects.Clear();
        key(PadButtons.A);                                             // the series panel
        Assert.Equal([(0x78, 4)], p.SoundLog.Effects);                 // its first focus is silent: input is locked
        key(PadButtons.Right); key(PadButtons.A);
        Assert.Equal(1, s.Panels.Mode);
        int filtered = s.List.Entries.Count;
        Assert.InRange(filtered, 1, all - 1);
        key(PadButtons.A);
        Assert.Equal((3, 1), (s.Panels.Mode, s.Panels.Cursor));        // the remembered cell
        key(PadButtons.B);
        Assert.True(s.Panels.OnClose);
        key(PadButtons.Up);
        Assert.False(s.Panels.OnClose);
        key(PadButtons.B); key(PadButtons.B);
        Assert.Equal((1, filtered), (s.Panels.Mode, s.List.Entries.Count));
        key(PadButtons.A); key(PadButtons.B); key(PadButtons.A);
        Assert.Equal((1, all), (s.Panels.Mode, s.List.Entries.Count));
        key(PadButtons.A);
        Assert.Equal(0, s.Panels.Cursor);
    }

    /// <summary>FUN_021520C8, tab 6: every filter goes, the focus stays on the tab.</summary>
    [Fact]
    public void TheLastTabClearsEveryFilter()
    {
        var p = new FakePlatform();
        var (s, key, _) = Panels(p);
        int all = s.List.Entries.Count;
        key(PadButtons.L); key(PadButtons.A); key(PadButtons.A);
        Assert.NotEqual(all, s.List.Entries.Count);
        key(PadButtons.Left); key(PadButtons.A);
        Assert.Equal((1, 6, all), (s.Panels.Mode, s.Panels.Cursor, s.List.Entries.Count));
    }

    /// <summary>The boxes of the static initializer 0x0216D828: a tab opens at once, a cell and a sort button take the focus
    /// first, a bottom button is pressed at once.</summary>
    [Fact]
    public void ThePanelsAndButtonsTakeTouches()
    {
        var p = new FakePlatform();
        var (s, _, touch) = Panels(p);
        touch(80, 20);                                                 // tab 1: x 24–136, y 0–24
        Assert.Equal((3, 0), (s.Panels.Mode, s.Panels.Cursor));
        touch(0xCC + 0x90 / 2 - 0x90, 0);                              // outside: nothing
        Assert.Equal(3, s.Panels.Mode);
        touch(240, 10);                                                // the R tab is blocked by the panel
        Assert.Equal(3, s.Panels.Mode);
        var p2 = new FakePlatform();
        var (s2, _, touch2) = Panels(p2);
        touch2(240, 10);                                               // R: (232, 0), 24 × 26
        Assert.Equal((2, 0), (s2.Panels.Mode, s2.Panels.Cursor));
        touch2(228, 44 + 19);
        Assert.Equal((2, 1), (s2.Panels.Mode, s2.Panels.Cursor));
        touch2(228, 44 + 19);
        Assert.Equal((0, 1), (s2.Panels.Mode, s2.List.Sort));
        p2.SoundLog.Effects.Clear();
        touch2(230, 184);                                              // B: (256, 192), box (−48, −16, 0, 10)
        for (int i = 0; i < 10; i++) s2.Update();
        Assert.Contains((0x78, 1), p2.SoundLog.Effects);
    }
}
