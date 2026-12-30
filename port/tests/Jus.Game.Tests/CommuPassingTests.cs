using System.Text;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

/// <summary>The communication menu's "passing by" (scene 38, page 10).</summary>
public sealed class CommuPassingTests
{
    private readonly WirelessGroup _group = new();

    private static CommuPassingPage Page(WirelessMachine m) => Assert.IsType<CommuPassingPage>(m.Page);

    /// <summary>The menu's second item, a deck, then the page.</summary>
    private void Open(WirelessMachine m)
    {
        _group.Until(() => m.Page is CommuMenuTopPage);
        _group.Frames(40);
        _group.Press(m, PadButtons.A);
        _group.Press(m, PadButtons.Down);
        _group.Press(m, PadButtons.A);
        _group.Until(() => m.Task is DeckSelectScene);
        _group.Frames(90);
        for (int i = 0; i < 6 && m.Scene == 4; i++)
        {
            _group.Press(m, PadButtons.A);
            _group.Frames(60);
        }
        _group.Until(() => m.Page is CommuPassingPage { AcceptsInput: true });
        Assert.Equal(0x26, m.Scene);
    }

    /// <summary>The three texts before the exchange.</summary>
    private void Read(WirelessMachine m)
    {
        for (int text = 0x3E; text <= 0x40; text++)
        {
            Assert.Equal(text, Page(m).Text);
            Assert.False(Page(m).Exchanging);
            _group.Press(m, PadButtons.A);
            _group.Until(() => Page(m).Text == text + 1);
            _group.Frames(8);
        }
    }

    private static string NameAt(WirelessMachine m, int i) =>
        Encoding.Unicode.GetString(m.Globals.Save.Image.Data, 0x1CFC + i * 0x4C, 0x14).TrimEnd('\0');

    [Fact]
    public void TwoWaitingPlayersSwapTheirDecks()
    {
        var a = _group.Add("Anna");
        var b = _group.Add("Bert", 1);
        a.Globals.Save.Image.Data[0xAB8 + 0x14] = 0x41;                                 // a comment is not given away
        Open(a);
        CommuFriendPagesTests.Snapshot(a.Platform, "p10_text");
        Read(a);
        CommuFriendPagesTests.Snapshot(a.Platform, "p10_wait");
        Assert.True(Page(a).Exchanging);
        Assert.Equal((1, false), (a.Globals.Battle.Raw[0x28], a.Game.Comm.Wrappers.SleepAllowed));
        Open(b);
        Read(b);
        _group.Until(() => Page(a).Text == 0x42 && Page(b).Text == 0x42, 6000);
        foreach (var (m, other, name) in new[] { (a, b, "Bert"), (b, a, "Anna") })
        {
            Assert.Equal(1, ReceivedDecks.Count(m.Game));
            Assert.Equal(name, NameAt(m, 0));
            var record = ReceivedDecks.Record(m.Game, 0);
            Assert.Equal((0, 5), (record[0x14], record[0x36]));
            Assert.Equal(other.Globals.Save.Image.Data.AsSpan(0xB04, 0x5C).ToArray(), ReceivedDecks.Deck(m.Game, 0).ToArray());
            Assert.Equal((2, 0, 0), (m.Globals.Battle.Raw[0x20], m.Globals.Battle.Raw[0x24], m.Globals.Battle.Raw[0x28]));
            Assert.True(m.Game.Comm.Wrappers.SleepAllowed);
            Assert.True(m.Platform.SaveFile.Flushes > 0);
        }
        _group.Frames(8);
        _group.Press(a, PadButtons.A);
        _group.Until(() => a.Scene != 0x26);
    }

    [Fact]
    public void AStoppedExchangeCanGoOnOrEnd()
    {
        var a = _group.Add("Anna");
        Open(a);
        Read(a);
        _group.Frames(200);
        Assert.True(Page(a).Exchanging);
        _group.Frame(a, 0, (10, 180));                                                  // anywhere on the screen
        _group.Until(() => Page(a).Text == 0x43);
        _group.Frames(8);
        CommuFriendPagesTests.Snapshot(a.Platform, "p10_ask");
        Assert.Equal((0, false), (Page(a).Choice, Page(a).Exchanging));
        Assert.Equal(0, a.Globals.Battle.Raw[0x28]);
        _group.Press(a, PadButtons.A);                                                  // again
        _group.Until(() => Page(a).Text == 0x41 && Page(a).Exchanging);
        _group.Frames(8);
        _group.Press(a, PadButtons.A);
        _group.Until(() => Page(a).Text == 0x43);
        _group.Frames(8);
        _group.Frame(a, 0, (0x90, 0x50));                                               // a touch goes to the other answer first
        _group.Frame();
        Assert.Equal(1, Page(a).Choice);
        _group.Press(a, PadButtons.Left);
        Assert.Equal(0, Page(a).Choice);
        _group.Press(a, PadButtons.Right);
        _group.Press(a, PadButtons.A);
        _group.Until(() => a.Scene != 0x26);
        Assert.Equal(0, ReceivedDecks.Count(a.Game));
    }

    [Fact]
    public void TheOwnRecordDoesNotCount()
    {
        var a = _group.Add("Anna");
        var b = _group.Add("Anna");
        foreach (var m in _group.All) { Open(m); Read(m); }
        _group.Frames(2500);
        foreach (var m in _group.All)
        {
            if (!Page(m).Exchanging) _group.Frame();                                    // one frame between two rounds, whose lengths are random
            Assert.Equal((0x41, true), (Page(m).Text, Page(m).Exchanging));
            Assert.Equal(0, ReceivedDecks.Count(m.Game));
        }
    }
}
