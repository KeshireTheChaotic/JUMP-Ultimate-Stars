using Jus.Game;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Tests;

public sealed class TopMenuCharaTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public TopMenuCharaTests() => _game = new JusGame(_p, new TestExternals());

    private void LoadRealSave() =>
        Assert.Equal(SaveLoadResult.Ok, _game.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));

    private InputState _prev;

    private void Step(TopMenuScene s, int frames = 1, (int X, int Y)? touch = null)
    {
        for (int i = 0; i < frames; i++)
        {
            _prev = InputState.Next(_prev, 0, touch is not null, touch?.X ?? 0, touch?.Y ?? 0);
            _p.Input = _prev;
            s.Update();
        }
    }

    [Fact]
    public void AFreshSaveHasNoCharacters()
    {
        var s = new TopMenuScene(_game, 0);
        Step(s, 30);
        Assert.Equal(0, s.Chara.UsableDecks);
        Assert.Equal(0, s.Chara.Count);
        Assert.False(s.Chara.Changing);
    }

    [Fact]
    public void TheDecksCharactersRunInToTheirSlots()
    {
        LoadRealSave();
        var s = new TopMenuScene(_game, 0);
        var c = s.Chara;
        Assert.True(c.UsableDecks > 0);
        Step(s, 1);
        Assert.InRange(c.Count, 1, 4);
        // slot x (1/8 px) = clamp(0x80 + i·(0x90 / {0,2,2,2,3}[count])·8, 0x80, 0x500), start −0x100 − x
        int step = 0x90 / new[] { 0, 2, 2, 2, 3 }[c.Count];
        for (int i = 0; i < c.Count; i++)
            Assert.Equal(Math.Clamp(0x80 + i * step * 8, 0x80, 0x500), c.Slots[i].Target);
        Step(s, 120);
        for (int i = 0; i < c.Count; i++)
        {
            Assert.True(c.Slots[i].Active);
            Assert.Equal(c.Slots[i].Target, c.Slots[i].X);
            Assert.Equal("Idle", c.Slots[i].StateName);
            Assert.NotNull(c.Slots[i].Node);
        }
        // the deck name slid in from the left to x = 0 and was printed
        Assert.Equal(0, c.NameWidget.X);
        Assert.Contains(Enumerable.Range(0, c.NameWidget.Canvas.Width), x => c.NameWidget.Canvas.PixelAt(x, 4) != 0);
    }

    [Fact]
    public void TopJpChangesTheDeck()
    {
        LoadRealSave();
        var s = new TopMenuScene(_game, 0);
        var c = s.Chara;
        Step(s, 150);
        int first = c.CurrentDeck;
        Step(s, 1, (TopMenuScene.TopJpX, TopMenuScene.TopJpY));
        Assert.Contains((0x78, 0), _p.SoundLog.Effects);
        Assert.True(c.Changing);
        Step(s, 2);
        Assert.Equal("Leave", c.Slots[0].StateName);
        Step(s, 200);
        Assert.False(c.Changing);
        if (c.UsableDecks > 1) Assert.NotEqual(first, c.CurrentDeck);
        Assert.True(c.Slots[0].Active);
    }

    [Fact]
    public void DraggingACharacterWalksItAndAnUpwardDragJumps()
    {
        LoadRealSave();
        var s = new TopMenuScene(_game, 0);
        var c = s.Chara;
        Step(s, 150);
        var sl = c.Slots[0];
        int px = sl.X >> 3;
        // inside the box (x − 16 .. x + 16, feet − 48 .. feet), 30 px to the right of the feet → walk right
        Step(s, 1, (px + 12, TopMenuChara.FeetY - 10));
        Step(s, 1, (px + 40, TopMenuChara.FeetY - 10));
        Step(s, 1, (px + 40, TopMenuChara.FeetY - 10));
        Assert.Equal("Walk", sl.StateName);
        Assert.True(sl.X > px * 8);
        Assert.Equal(0, c.Ranks[0]);
        Step(s, 60);                                       // release: it stops
        Assert.Equal("Idle", sl.StateName);
        int nx = sl.X >> 3;
        Step(s, 1, (nx, TopMenuChara.FeetY - 20));         // grab
        Step(s, 2, (nx, TopMenuChara.FeetY - 80));         // dy = −80 < −40 → jump, vy = −80/3 − 16 = −42
        Assert.Equal("Jump", sl.StateName);                // set by idle this frame; it runs from the next
        Step(s, 1);
        Assert.True(sl.Airborne);
        Assert.True(sl.Y < 0);
        Step(s, 60);
        Assert.False(sl.Airborne);
        Assert.Equal(0, sl.Y);
    }

    [Fact]
    public void TheGalaxyAnnouncementFollowsTheSecretTable()
    {
        var save = _game.Globals.Save;
        save.ProgressFlags |= 8;
        int rec = SaveImage.RecordsOffset + save.Image.Record * SaveImage.RecordSize;
        BitConverter.TryWriteBytes(save.Image.Data.AsSpan(rec + 6), (ushort)300);   // secret entry 6: kind 1, 300 → galaxy 1
        var s = new TopMenuScene(_game, 0);
        Assert.True((BitConverter.ToUInt32(save.Image.Data, 0xA70) & 2) != 0);       // FUN_02071750(1)
        Assert.True(save.AutoSaveRequested);
        Assert.True(s.Announce);                                                     // a fresh save owns none of its koma
        Assert.NotEmpty(s.AnnouncedName!);
        Step(s, 9);                                                                  // the fade
        Step(s, 1);
        Assert.Contains((0x78, 9), _p.SoundLog.Effects);
        // the menu takes no input while the message is up
        for (int i = 0; i < 20; i++) { _prev = InputState.Next(_prev, PadButtons.Right, false, 0, 0); _p.Input = _prev; s.Update(); _prev = InputState.Next(_prev, 0, false, 0, 0); _p.Input = _prev; s.Update(); }
        Assert.Equal(0, s.Cursor);
        _prev = InputState.Next(_prev, PadButtons.A, false, 0, 0); _p.Input = _prev; s.Update();
        Step(s, 12);
        _prev = InputState.Next(_prev, PadButtons.Right, false, 0, 0); _p.Input = _prev; s.Update();
        Assert.Equal(1, s.Cursor);

        // a second visit: the bit is set, nothing to announce
        var t = new TopMenuScene(_game, 0);
        Assert.False(t.Announce);
    }

    [Fact]
    public void TheMessageParameterReplacesThePercentSign()
    {
        var w = new Jus.Game.Scenes.Ov05.Ov05MessageWindow(_game, Jus.Game.Assets.CommWinMessages.Load(_p.Assets),
            Jus.Game.Assets.AlftFont.Load(_p.Assets, "font/jskfont.aft"));
        w.Show(0xC, [0x41, 0x42]);
        var raw = Jus.Game.Assets.CommWinMessages.Load(_p.Assets).Line(0xC, 1);
        int pct = Enumerable.Range(0, raw.Length - 1).First(i => raw[i] == 0x81 && raw[i + 1] == 0x93);
        var line = w.LineText(1);
        Assert.Equal(raw.Take(pct).Concat(new byte[] { 0x41, 0x42 }).Concat(raw.Skip(pct + 2).TakeWhile(b => b != 0)), line);
    }
}
