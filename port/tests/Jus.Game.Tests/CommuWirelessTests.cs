using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

/// <summary>The wireless pages of the communication menu (overlay 7): finding hosts, the member list, watching, leaving.</summary>
public sealed class CommuWirelessTests
{
    private readonly WirelessGroup _group = new();

    private static T Page<T>(WirelessMachine m) where T : CommuPage => Assert.IsType<T>(m.Page ?? m.Task);

    [Fact]
    public void ThreeMachinesFormAGroupAndStart()
    {
        var a = _group.Add("Anna");
        var b = _group.Add("Bert", 1);
        var c = _group.Add("Cleo", 2);
        _group.OpenList(a);
        var list = Page<CommuLeaderSelPage>(a);
        Assert.Equal((0, 4, 5), (list.HostRowIndex, list.RowCell(0), list.RowCell(1)));  // nobody: "become the host", then empty rows
        _group.Press(a, PadButtons.A);
        _group.Until(() => a.Page is CommuMemberEntPage { AcceptsInput: true });
        var host = Page<CommuMemberEntPage>(a);
        Assert.Equal((true, 1, "Anna", false, 100), (host.IsHost, host.MemberCount, host.MemberName(0), host.OkShown, host.InfoMessage));

        _group.OpenList(b);
        list = Page<CommuLeaderSelPage>(b);
        _group.Until(() => list.HostRowIndex == 1);
        Assert.Equal(("Anna", 0, 4), (list.RowName(0), list.RowCell(0), list.RowCell(1)));
        _group.Press(b, PadButtons.Up);
        Assert.Equal((0, false), (list.Selected, list.WatchFocused));
        _group.Press(b, PadButtons.A);
        _group.Until(() => b.Page is CommuMemberEntPage { AcceptsInput: true });
        _group.OpenList(c);
        _group.Until(() => Page<CommuLeaderSelPage>(c).RowName(0) == "Anna");
        _group.Press(c, PadButtons.Up);
        _group.Press(c, PadButtons.A);
        _group.Until(() => c.Page is CommuMemberEntPage { AcceptsInput: true });
        _group.Frames(5);

        foreach (var m in _group.All)
        {
            var p = Page<CommuMemberEntPage>(m);
            Assert.Equal((3, "Anna", "Bert", "Cleo"), (p.MemberCount, p.MemberName(0), p.MemberName(1), p.MemberName(2)));
            Assert.Equal((m == a, m == a ? 0x65 : 0x67), (p.OkShown, p.InfoMessage));
        }
        _group.Press(a, PadButtons.Start);
        _group.Until(() => _group.All.All(m => m.Task is DeckSelectScene));                // exit code 2: FUN_0207003C(0)
        Assert.Equal([0, 1, 2], _group.All.Select(m => m.Globals.Battle.I32(8)));
        Assert.All(_group.All, m => Assert.Equal((3, 3), (m.Globals.Battle.I32(0), m.Globals.Battle.I32(4))));
        Assert.All(_group.All, m => Assert.False(m.Game.Comm.MayProceed));
    }

    [Fact]
    public void AWatcherWaitsAndSeesTheSettings()
    {
        var a = _group.Add("Anna");
        var b = _group.Add("Bert", 1);
        var w = _group.Add("Wanda");
        _group.Form(watchers: 1);
        Assert.Equal((2, 1), (Page<CommuMemberEntPage>(a).MemberCount, Page<CommuMemberEntPage>(a).Watchers));
        Assert.Equal((2, 1), (Page<CommuMemberEntPage>(b).MemberCount, Page<CommuMemberEntPage>(b).Watchers));
        Assert.Equal(36, w.Scene);
        _group.Press(a, PadButtons.Start);
        _group.Until(() => a.Task is DeckSelectScene && b.Task is DeckSelectScene);
        Assert.Equal((2, 2, 0), (w.Globals.Battle.I32(0), w.Globals.Battle.I32(4), w.Globals.Battle.I32(8)));
        Assert.Equal(2, Page<CommuWatchWait>(w).Board.Plates);
        a.Game.Comm.Wrappers.SendStage(7);
        _group.Frames(3);
        Assert.Equal(7, Page<CommuWatchWait>(w).Board.Stage);

        _group.Press(w, PadButtons.B);
        _group.Until(() => w.Page is CommuLeaderSelPage { AcceptsInput: true });        // its Back; the menu was left with code 3 (0x0214DC8C)
    }

    [Fact]
    public void BackLeavesTheGroupAndTheListOpensAgain()
    {
        var a = _group.Add("Anna");
        var b = _group.Add("Bert", 1);
        _group.Form();
        _group.Press(b, PadButtons.B);
        _group.Until(() => b.Page is CommuLeaderSelPage);
        _group.Until(() => Page<CommuMemberEntPage>(a).MemberCount == 1);
        Assert.Equal((false, 100), (Page<CommuMemberEntPage>(a).OkShown, Page<CommuMemberEntPage>(a).InfoMessage));
        _group.Until(() => b.Page is CommuLeaderSelPage { AcceptsInput: true });
        _group.Press(b, PadButtons.B);
        _group.Until(() => b.Page is CommuMenuTopPage);
        Assert.False(b.Game.Comm.Wrappers.IsActive);
    }

    [Fact]
    public void AGuestIsToldWhenTheHostLeaves()
    {
        var a = _group.Add("Anna");
        var b = _group.Add("Bert", 1);
        _group.Form();
        _group.Press(a, PadButtons.B);
        _group.Until(() => Page<CommuMemberEntPage>(b).Message == 0x51);
        _group.Frames(20);
        _group.Press(b, PadButtons.A);
        _group.Until(() => b.Page is CommuLeaderSelPage && a.Page is CommuLeaderSelPage);
    }
}
