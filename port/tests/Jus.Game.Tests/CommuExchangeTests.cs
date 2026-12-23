using System.Text;
using Jus.Game.Engine;
using Jus.Game.Net;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

/// <summary>The communication menu's data exchange (pages 7 to 9) and the way into a wireless quiz (pages 11 to 13).</summary>
public sealed class CommuExchangeTests
{
    private readonly WirelessGroup _group = new();

    private static T Page<T>(WirelessMachine m) where T : CommuPage => Assert.IsType<T>(m.Page);

    /// <summary>From the menu to one of the items of the wireless panel, by pad.</summary>
    private void Item(WirelessMachine m, int down)
    {
        _group.Until(() => m.Page is CommuMenuTopPage);
        _group.Frames(40);
        _group.Press(m, PadButtons.A);
        for (int i = 0; i < down; i++) _group.Press(m, PadButtons.Down);
        _group.Press(m, PadButtons.A);
    }

    /// <summary>Exchange: the menu item, then the deck to give.</summary>
    private void OpenExchange(WirelessMachine m)
    {
        Item(m, 3);
        _group.Until(() => m.Task is DeckSelectScene);
        _group.Frames(90);
        for (int i = 0; i < 6 && m.Scene == 4; i++)
        {
            _group.Press(m, PadButtons.A);
            _group.Frames(60);
        }
        _group.Until(() => m.Page is CommuNearbyHostsPage { AcceptsInput: true });
    }

    private void Join(WirelessMachine m, string host)
    {
        _group.Until(() => Page<CommuNearbyHostsPage>(m).RowName(0) == host);
        _group.Frames(2);
        _group.Press(m, PadButtons.Up);
        _group.Press(m, PadButtons.A);
    }

    private static string NameAt(WirelessMachine m, int i) =>
        Encoding.Unicode.GetString(m.Globals.Save.Image.Data, 0x1CFC + i * 0x4C, 0x14).TrimEnd('\0');

    [Fact]
    public void TwoPlayersExchangeTheirDecks()
    {
        var a = _group.Add("Anna");
        var b = _group.Add("Bert", 1);
        OpenExchange(a);
        CommuFriendPagesTests.Snapshot(a.Platform, "p7");
        Assert.Equal(0x63, Page<CommuNearbyHostsPage>(a).InfoMessage);
        _group.Press(a, PadButtons.A);
        _group.Until(() => a.Page is CommuExchangePage { AcceptsInput: true });
        OpenExchange(b);
        Join(b, "Anna");
        _group.Until(() => b.Page is CommuExchangePage { AcceptsInput: true });
        _group.Until(() => Page<CommuExchangePage>(a) is { MemberCount: 2, OkShown: true });
        _group.Frames(5);
        CommuFriendPagesTests.Snapshot(a.Platform, "p8");
        CommuFriendPagesTests.Snapshot(b.Platform, "p9");
        Assert.Equal((0x66, 0x67), (Page<CommuExchangePage>(a).InfoMessage, Page<CommuExchangePage>(b).InfoMessage));
        Assert.Equal(("Anna", "Bert"), (Page<CommuExchangePage>(b).MemberName(0), Page<CommuExchangePage>(b).MemberName(1)));

        _group.Press(a, PadButtons.Start);
        _group.Until(() => a.Message == 0x4D && b.Message == 0x4D);
        foreach (var (m, other) in new[] { (a, b), (b, a) })
        {
            Assert.Equal(1, ReceivedDecks.Count(m.Game));
            Assert.Equal(other.Name, NameAt(m, 0));
            Assert.Equal(other.Globals.Save.Image.Data.AsSpan(0xB04, 0x5C), m.Globals.Save.Image.Data.AsSpan(0x2BD4, 0x5C));
            Assert.Equal(4, m.Globals.Save.Image.Data[0x1CFC + 0x36]);
            Assert.Equal((2, 0), (m.Globals.Battle.Raw[0x20], m.Globals.Battle.Raw[0x24]));
        }
        _group.Frames(30);
        _group.Press(a, PadButtons.A);
        _group.Press(b, PadButtons.A);
        _group.Until(() => a.Scene == 4 && b.Scene == 4);                              // the deck list again, by an autosave
    }

    [Fact]
    public void TheHostLeavesAndTheGuestIsTold()
    {
        var a = _group.Add("Anna");
        var b = _group.Add("Bert", 1);
        OpenExchange(a);
        _group.Press(a, PadButtons.A);
        _group.Until(() => a.Page is CommuExchangePage { AcceptsInput: true });
        OpenExchange(b);
        Join(b, "Anna");
        _group.Until(() => b.Page is CommuExchangePage { AcceptsInput: true });
        _group.Frames(5);
        _group.Press(a, PadButtons.B);
        _group.Until(() => b.Message == 0x51);
        _group.Until(() => a.Page is CommuNearbyHostsPage { AcceptsInput: true });
        _group.Frames(30);
        _group.Press(b, PadButtons.A);
        _group.Until(() => b.Page is CommuNearbyHostsPage { AcceptsInput: true });
        Assert.Equal((0, 0), (ReceivedDecks.Count(a.Game), ReceivedDecks.Count(b.Game)));
        _group.Press(a, PadButtons.B);
        _group.Until(() => a.Scene == 4);
    }

    [Fact]
    public void TheSamePlayerKeepsItsEntry()
    {
        var game = _group.Add("Anna").Game;
        byte[] record = new byte[0x4C], deck = new byte[0x5C];
        Encoding.Unicode.GetBytes("Bert").CopyTo(record, 0);
        BitConverter.TryWriteBytes(record.AsSpan(0x3C), 77);
        record[0x14] = 0x41;
        new Net.Wfc.WfcFriendData(record.AsMemory(0x40)).SetProfileId(1234);
        Assert.Equal(0, ReceivedDecks.Receive(game, record, deck, 4));
        // again, without friend data: the friend data and the comment stay
        record.AsSpan(0x40).Clear();
        record[0x14] = 0x42;
        deck[0] = 9;
        Assert.Equal(0, ReceivedDecks.Receive(game, record, deck, 3));
        var stored = game.Globals.Save.Image.Data.AsSpan(0x1CFC, 0x4C).ToArray();
        Assert.Equal((0x41, 3, 9), (stored[0x14], stored[0x36], game.Globals.Save.Image.Data[0x2BD4]));
        Assert.Equal(1234, new Net.Wfc.WfcFriendData(stored.AsMemory(0x40)).ProfileIdFor(default));
        // another player
        BitConverter.TryWriteBytes(record.AsSpan(0x3C), 78);
        Assert.Equal((1, 2), (ReceivedDecks.Receive(game, record, deck, 4), ReceivedDecks.Count(game)));
    }

    [Fact]
    public void AQuizGroupGoesToTheQuiz()
    {
        var all = new[] { _group.Add("Anna"), _group.Add("Bert", 1), _group.Add("Cleo", 2) };
        foreach (var m in all) m.Globals.Save.SetProgressFlags(0x20, true);            // the quiz was won before
        foreach (var m in all)
        {
            Item(m, 4);
            _group.Until(() => m.Page is CommuNearbyHostsPage { AcceptsInput: true });
            Assert.Equal(0x62, Page<CommuNearbyHostsPage>(m).InfoMessage);
            if (m == all[0]) _group.Press(m, PadButtons.A);
            else Join(m, "Anna");
            _group.Until(() => m.Page is CommuMemberEntPage { AcceptsInput: true });
        }
        _group.Until(() => all.All(m => Page<CommuMemberEntPage>(m).MemberCount == 3));
        _group.Press(all[0], PadButtons.Start);
        _group.Until(() => all.All(m => m.Scene == 40));                               // exit code 8
        Assert.Equal([0, 1, 2], all.Select(m => m.Globals.Battle.I32(8)));
    }
}
