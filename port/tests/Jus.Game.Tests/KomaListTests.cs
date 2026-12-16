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
        Assert.Empty(_p.SoundLog.Effects);             // no key sound in ov05 (DAT_021D514C = 0)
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
}
