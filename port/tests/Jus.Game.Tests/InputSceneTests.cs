using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Tests;

/// <summary>Scene 8 Input (Input_Add 0x0215F41C) and the deck password (ov01 FUN_0215F1FC / ov05 FUN_02161D6C).</summary>
public sealed class InputSceneTests
{
    /// <summary>A widget's shortcut keys (ALWidgetBaseImp::vfunc_24 0x021B54C4) answer a new press only, unless the widget's +0xA5 is 1:
    /// holding L moves the caret once.</summary>
    [Fact]
    public void HoldingAShortcutMovesOnce()
    {
        var (p, g) = Setup();
        var s = new InputScene(g, 4);
        var d = new Driver(p, s);
        d.Settle();
        for (int i = 0; i < 8; i++) d.Tap(PadButtons.A);
        d.Settle();
        Assert.Equal(8, s.Caret);
        for (int i = 0; i < 15; i++) d.Frame(PadButtons.L);
        Assert.Equal(7, s.Caret);
        for (int i = 0; i < 12; i++) d.Frame(PadButtons.L);
        Assert.Equal(7, s.Caret);
    }

    private sealed class Driver(FakePlatform p, InputScene s)
    {
        private InputState _prev;
        public void Frame(PadButtons keys = 0, bool touch = false, int x = 0, int y = 0)
        {
            _prev = InputState.Next(_prev, keys, touch, x, y);
            p.Input = _prev;
            s.Update();
        }
        /// <summary>One frame with the key, then idle frames until input is accepted again.</summary>
        public void Tap(PadButtons keys)
        {
            Frame(keys);
            Frame();
            for (int i = 0; i < 60 && !s.Ready && !s.Finished; i++) Frame();
        }
        public void Touch(int x, int y)
        {
            Frame(0, true, x, y);
            Frame();
            for (int i = 0; i < 60 && !s.Ready && !s.Finished; i++) Frame();
        }
        public void Settle()
        {
            for (int i = 0; i < 30; i++) Frame();
        }
    }

    private static (FakePlatform P, JusGame G) Setup()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        Assert.Equal(SaveLoadResult.Ok, g.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));
        return (p, g);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void LoadsArtAndBecomesReady(int mode)
    {
        var (p, g) = Setup();
        var s = new InputScene(g, mode);
        new Driver(p, s).Settle();
        Assert.False(g.Halted);
        Assert.True(s.Ready);
        Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count() > 16);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count() > 16);
        CommuFriendPagesTests.Snapshot(p, $"input{mode}");
    }

    [Fact]
    public void ModePastTheRecordsHalts()
    {
        var (_, g) = Setup();
        _ = new InputScene(g, 5);
        Assert.True(g.Halted);
    }

    [Fact]
    public void FocusFollowsLinksAndCallbacks()
    {
        var (p, g) = Setup();
        var s = new InputScene(g, 0);
        var d = new Driver(p, s);
        d.Settle();
        Assert.Equal(0, s.FocusedKey);
        for (int i = 0; i < 4; i++) d.Tap(PadButtons.Right);
        Assert.Equal(4, s.FocusedKey);
        d.Tap(PadButtons.Up);                    // FUN_02160FD8: control 0x0216D6A8[4] = 3
        Assert.Equal(3, s.FocusedControl);
        d.Tap(PadButtons.Right);
        Assert.Equal(4, s.FocusedControl);
        d.Tap(PadButtons.Down);                  // FUN_02160CEC: key 0x0216D6A0[4] = 6
        Assert.Equal(6, s.FocusedKey);
        d.Tap(PadButtons.Left);
        Assert.Equal(5, s.FocusedKey);
        for (int i = 0; i < 10; i++) d.Tap(PadButtons.Down);
        Assert.Equal(75, s.FocusedKey);          // no link below row 7
    }

    [Fact]
    public void ModeThreeStartsOnTheDigitsAndRegistersAFriendCode()
    {
        var (p, g) = Setup();
        var s = new InputScene(g, 3);
        var d = new Driver(p, s);
        d.Settle();
        Assert.Equal(2, s.Page);
        Assert.Equal(7, s.FocusedKey);
        Assert.True(s.KeyLocked(0));
        Assert.False(s.KeyLocked(28));
        d.Tap(PadButtons.Left);                  // the Left link of key 7 was removed
        Assert.Equal(7, s.FocusedKey);
        d.Tap(PadButtons.A);
        Assert.Equal(1, s.Length);
        d.Tap(PadButtons.Start);                 // control 11: submit; one digit is no friend code
        Assert.Equal(0x34, s.Message);
        Assert.False(g.Halted);
    }

    [Fact]
    public void KeysEnterGlyphsFromTheTablesAndTheNameIsCommitted()
    {
        var (p, g) = Setup();
        var s = new InputScene(g, 0);
        var d = new Driver(p, s);
        d.Settle();
        d.Tap(PadButtons.A);
        var (x, y) = s.KeyPosition(1);
        d.Touch(x, y);                           // keys have the box of 0x02170A10 (-11, -8, 12, 8)
        var rows = g.Tables!.InputKeyRows!;
        Assert.Equal(rows[0].AsSpan(0, 2).ToArray().Concat(rows[0].AsSpan(2, 2).ToArray()), s.ValueBytes);
        Assert.Equal(2, s.Caret);
        d.Tap(PadButtons.L);                     // control 9: caret left
        Assert.Equal(1, s.Caret);
        d.Tap(PadButtons.B);                     // control 8: backspace before the end writes 0x8140
        Assert.Equal(0, s.Caret);
        Assert.Equal(2, s.Length);
        Assert.Equal(new byte[] { 0x81, 0x40 }, s.ValueBytes.AsSpan(0, 2).ToArray());
        var name = s.ValueBytes;
        d.Frame(PadButtons.Start);               // control 11: submit, window 0x6C
        for (int i = 0; i < 200 && !s.Finished; i++)
            d.Frame(s.Window.Waiting ? (s.Window.Focus != 0 ? PadButtons.Left : (i % 2 == 0 ? PadButtons.A : 0)) : 0);
        Assert.True(s.Finished);
        Assert.Equal(0, g.Globals.Director.ExitCode);
        Assert.Equal(name, DeckSaveData.TempDeck(g.Globals).AsSpan(0x40, name.Length).ToArray());
    }

    [Fact]
    public void BackspaceOnAnEmptyNameAsksToLeave()
    {
        var (p, g) = Setup();
        var s = new InputScene(g, 0);
        var d = new Driver(p, s);
        d.Settle();
        d.Frame(PadButtons.B);
        for (int i = 0; i < 40 && s.Window.MessageId != 0x6D; i++) d.Frame();
        Assert.Equal(0x6D, s.Window.MessageId);
        for (int i = 0; i < 30; i++) d.Frame();
        CommuFriendPagesTests.Snapshot(p, "input_window");
    }

    [Fact]
    public void PasswordRowsScrollTheText()
    {
        var (p, g) = Setup();
        var s = new InputScene(g, 4);
        var d = new Driver(p, s);
        d.Settle();
        Assert.True(s.DownArrowVisible);
        for (int i = 0; i < 0x80; i++) d.Tap(PadButtons.A);
        Assert.Equal(0x80, s.Length);
        d.Tap(PadButtons.A);
        Assert.Equal(0x80, s.Length);
        d.Settle();
        Assert.Equal(3, s.ScrollRows);
        Assert.Equal(8 - 3 * 0x18, s.TextY);
        Assert.True(s.UpArrowVisible);
        Assert.False(s.DownArrowVisible);
        for (int i = 0; i < 0x80; i++) d.Tap(PadButtons.L);
        d.Settle();
        Assert.Equal(0, s.Caret);
        Assert.Equal(0, s.ScrollRows);
        Assert.Equal(8, s.TextY);
    }

    [Fact]
    public void PasswordRoundTripsAndImports()
    {
        var (p, g) = Setup();
        var save = g.Globals.Save;
        var payload = new byte[0x80];
        var deck = new ComicDeck(KomaTable.Load(p.Assets), KomaShapes.Load(p.Assets));
        bool found = false;
        for (int i = 0; i < DeckSaveData.DeckCount(save.Image.Data); i++)
        {
            var record = DeckSaveData.Deck(save.Image.Data, i);
            deck.Load(record);
            if ((deck.Validity() & 0x1F) != 0 || !deck.CheckRecord(record)) continue;
            record[..0x40].CopyTo(payload.AsSpan(0x40));
            found = true;
            break;
        }
        Assert.True(found, "the save must hold a valid deck");
        payload[0x34] = 1;
        var text = DeckPassword.Encode(payload);
        Assert.Equal(0x100, text.Length);
        var back = DeckPassword.Unpack(text.ToArray(), out bool undefined);
        Assert.False(undefined);
        Assert.Equal(payload, back);
        Assert.True(DeckPassword.Check(g, text.ToArray(), out var player, out var imported));
        Assert.Equal(6, player[0x36]);
        int count = save.Image.Data[0xAB5];
        Assert.Equal(count, DeckPassword.Store(g, player, imported));
        Assert.Equal(count + 1, save.Image.Data[0xAB5]);
        Assert.Equal(6, save.Image.Data[0x1CFC + count * 0x4C + 0x36]);
        Assert.Null(DeckPassword.Unpack(text.AsSpan(0, 0xFE).ToArray(), out _));
    }
}
