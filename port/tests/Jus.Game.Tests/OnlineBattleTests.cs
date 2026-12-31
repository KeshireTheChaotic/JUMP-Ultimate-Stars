using Jus.Game.Engine;
using Jus.Game.Net;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov03;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

/// <summary>Complete Wi-Fi games from the menu through deck, stage and rule select, the battle and the result.</summary>
public sealed class OnlineBattleTests(Xunit.Abstractions.ITestOutputHelper output) : OnlineGames
{
    /// <summary>Two friends in the deck select.</summary>
    private (WirelessMachine Host, WirelessMachine Guest) Pair()
    {
        WirelessMachine a = Add("Anna"), b = Add("Bert", 1);
        OpenFriends(a, b);
        Host(a);
        Join(b, a);
        Until(() => Page<CommuFriendGroupPage>(a) is { OkShown: true }, "OK");
        Press(PadButtons.Start, a);
        ToDecks(a, b);
        return (a, b);
    }

    private void ToDecks(params WirelessMachine[] who)
    {
        Until(() => who.All(m => m.Task is DeckSelectScene), "the deck select");
        Frames(40);
    }

    private static PadButtons None(WirelessMachine m) => 0;

    /// <summary>A stage with an edge a character falls off soon.</summary>
    private const int Stage = 5;

    private void Battle(WirelessMachine host, int time, params WirelessMachine[] all)
    {
        Until(() => host.Task is VsRuleSelectScene { InputEnabled: true }, "the rule select", pad: None);
        BitConverter.TryWriteBytes(host.Globals.Battle.Raw.AsSpan(0x1C), time);
        host.Game.Comm.Wrappers.SendSetting1C(time);
        BitConverter.TryWriteBytes(host.Globals.Battle.Raw.AsSpan(0xC), Stage);
        host.Game.Comm.Wrappers.SendStage(Stage);
        if (((VsRuleSelectScene)host.Task!).Bar!.Counting) Press(PadButtons.Start, host);
        Until(() => all.All(m => m.Task is VsCallScene), "the VS call", pad: None);
        Assert.All(all, m => Assert.Equal(all.Length, m.Globals.Battle.I32(4)));
        Assert.Single(all.Select(m => m.Game.Comm.Wrappers.WiFiMode).Distinct());
        Until(() => all.All(m => m.Task is NetBattle { Session.Running: true }), "the battle", pad: None);
        Assert.All(all, m => Assert.Equal(Stage, m.Globals.Battle.I32(0xC)));
        int t = 0;                                                                    // the host runs off the stage: a draw would go on with sudden death
        Until(() => all.All(m => m.Task is ResultScene), "the result", 60000, m => m != host ? 0 : t++ / 16 % 3 == 0 ? PadButtons.Left | PadButtons.A : PadButtons.Left);
        Assert.Single(all.Select(m => Convert.ToHexString(m.Globals.Stage.Raw)).Distinct());
        Until(() => ((ResultScene)host.Task!).NextEnabled, "the result's button", pad: None);
        Press(PadButtons.A, host);
        ToDecks(all);
    }

    [Fact]
    public void FriendsPlayABattleAndChooseAgain()
    {
        var (a, b) = Pair();
        // A presentation choice stays local even when the guest is the second seat.
        b.Game.LocalPlay.Hud = BattleHudSettings.Modern with { Scale = 85, Margin = 7 };
        var decks = (DeckSelectScene)a.Task!;
        Assert.InRange(decks.Mode, 2, 3);
        Assert.True(decks.Bar!.Counting && ((DeckSelectScene)b.Task!).Bar!.Counting);
        Assert.Equal(29, decks.Bar.Shown.Seconds);
        Assert.InRange(((DeckSelectScene)b.Task!).Bar!.Shown.Seconds, 88, 89);
        Press(PadButtons.Start, b);
        Until(() => b.Message == 0x4B, "the guest waits", pad: None);
        Assert.False(((DeckSelectScene)b.Task!).Bar!.Counting);
        Press(PadButtons.A, a);
        Until(() => a.Task is VsStageSelectScene { InputEnabled: true }, "the stage select", pad: None);
        Press(PadButtons.B, a);                                                        // there is no way back
        Frames(30);
        Assert.True(a.Task is VsStageSelectScene { InputEnabled: true, Bar.Counting: true });
        Press(PadButtons.A, a);
        Battle(a, 600, a, b);
    }

    /// <summary>To the VS call by the quickest way.</summary>
    private void ToVsCall(WirelessMachine host, WirelessMachine guest, int time = 300)
    {
        Press(PadButtons.Start, guest);
        Press(PadButtons.A, host);
        Until(() => host.Task is VsStageSelectScene { InputEnabled: true }, "the stage select", pad: None);
        Press(PadButtons.A, host);
        Until(() => host.Task is VsRuleSelectScene { InputEnabled: true }, "the rule select", pad: None);
        BitConverter.TryWriteBytes(host.Globals.Battle.Raw.AsSpan(0x1C), time);
        host.Game.Comm.Wrappers.SendSetting1C(time);
        Press(PadButtons.Start, host);
        Until(() => host.Task is VsCallScene && guest.Task is VsCallScene, "the VS call", pad: None);
    }

    /// <summary>Scene 42 when only the group's exchange has failed: everybody chooses a deck again.</summary>
    [Fact]
    public void AfterAFailedExchangeTheGroupChoosesAgain()
    {
        var (a, b) = Pair();
        ToVsCall(a, b);
        foreach (var m in _all) WiFi(m)!.SyncFailed("test");
        Until(() => _all.All(m => m.Task is WiFiErrorScene || m.Task is DeckSelectScene), "scene 42", pad: None);
        ToDecks(a, b);
        Assert.All(_all, m => Assert.Equal((3, false, WiFiStage.Group), (((DeckSelectScene)m.Task!).Mode, m.Game.Comm.Wrappers.HasError, WiFi(m)!.Stage)));
    }

    /// <summary>Battle_PauseWiFiCreate 0x0214F524: a battle that waits for another machine shows the loading icon after 0x3C
    /// frames (task 0x0214F740) and hides it when it goes on.</summary>
    [Fact]
    public void AWaitingBattleShowsTheLoadingIcon()
    {
        var (a, b) = Pair();
        ToVsCall(a, b);
        var icon = a.Game.Comm.Wrappers.Loading;
        Until(() => a.Task is BattleLoading, "the loading", pad: None);
        Assert.True(icon is { Visible: true, Position: (0xE7, 0xB7), Motion: 0xC00301 });   // beside the signal icon
        Until(() => _all.All(m => m.Task is NetBattle { Session.Running: true }), "the battle", pad: None);
        Frames(30);
        Assert.False(icon.Visible);
        int waited = 0;
        while (!icon.Visible && waited < 200)
        {
            a.Frame();
            if (a.Task is NetBattle { Session.Waiting: true }) waited++;
        }
        Assert.True(waited == 0x3D, $"{waited} frames; {string.Join(" | ", _all)}; {string.Join(" / ", _all.Select(m => $"{WiFi(m)?.Stage} {m.Game.Comm.Wrappers.HasError}"))}");
        Assert.Equal(0xC00300, icon.Motion);
        Assert.Contains(Corner(a), p => p != 0xFF000000);
        Until(() => !icon.Visible, "the battle goes on", pad: None);
        Assert.IsType<NetBattle>(a.Task);
    }

    private static uint[] Corner(WirelessMachine m)
    {
        var px = m.Platform.TopScreen.Pixels.ToArray();
        return [.. Enumerable.Range(0, 256).Select(i => px[(0xAF + i / 16) * IScreen.Width + 0xDF + i % 16])];
    }

    /// <summary>The service is lost in a battle: the battle ends, scene 42 tells everybody, and the menu starts again.</summary>
    [Fact]
    public void WithoutTheServiceEverybodyIsBackInTheMenu()
    {
        var (a, b) = Pair();
        ToVsCall(a, b);
        Until(() => _all.All(m => m.Task is NetBattle { Session.Running: true }), "the battle", pad: None);
        StopTheServer();
        var told = new Dictionary<WirelessMachine, int>();
        Until(() =>
        {
            foreach (var m in _all) if (m.Task is WiFiErrorScene { Page: CommuWiFiErrorPage { Message: { } id } }) told[m] = id;
            return _all.All(m => Page<CommuMenuTopPage>(m) is not null);
        }, "the menu");
        Assert.Equal(2, told.Count);
        Assert.All(_all, m => Assert.Null(WiFi(m)));
    }

    /// <summary>The host is switched off in the deck select: the guest is told there and is back in the Wi-Fi menu.</summary>
    [Fact]
    public void WithoutTheHostTheGuestReturnsToTheWiFiMenu()
    {
        var (a, b) = Pair();
        SwitchOff(a);
        int? told = null;
        Until(() =>
        {
            told ??= Message(b);
            return b.Scene == 35 && b.Page is CommuPage { AcceptsInput: true } or CommuMenuTopPage;
        }, "the menu");
        output.WriteLine($"message {told:X}, {b.Page}, {WiFi(b)?.Stage}");
        Assert.NotNull(told);
        Assert.IsType<CommuWiFiMenuPage>(b.Page);
        Assert.Equal(WiFiStage.Idle, WiFi(b)!.Stage);
    }

    /// <summary>A third friend joins while the others choose their decks; the deck select announces them.</summary>
    [Fact]
    public void AFriendJoinsInTheDeckSelect()
    {
        WirelessMachine a = Add("Anna"), b = Add("Bert", 1), c = Add("Cleo", 2);
        OpenFriends(a, b, c);
        Host(a);
        Join(b, a);
        Until(() => Page<CommuFriendGroupPage>(a) is { OkShown: true }, "OK");
        Press(PadButtons.Start, a);
        ToDecks(a, b);
        Until(() => Page<CommuFriendsPage>(c) is { AcceptsInput: true } p && p.RowName(0) == "Anna" && p.CanJoin(0), "the open group", pad: None);
        Move(c, PadButtons.Up, () => Page<CommuFriendsPage>(c) is { Selected: 0 });
        Press(PadButtons.A, c);
        string? shown = null;
        Until(() =>
        {
            if (a.Task is DeckSelectScene { NewComer.ShownName: { Length: > 0 } n })
            {
                if (shown is null) CommuFriendPagesTests.Snapshot(a.Game.Platform, "wnew");
                shown = n;
            }
            return c.Task is DeckSelectScene && shown is not null && a.Task is DeckSelectScene { NewComer.Busy: false };
        }, "the newcomer", pad: None);
        Assert.Equal("Cleo", shown);
        Assert.All(_all, m => Assert.Equal(3, m.Globals.Battle.I32(4)));
    }

    /// <summary>Nobody presses anything: the time limits choose deck, stage and rules, and the battle starts.</summary>
    [Fact]
    public void TheTimeLimitsStartTheBattle()
    {
        var (a, b) = Pair();
        const int Faster = 4;                                                          // the clock, to keep the test short
        var start = a.Platform.Clock;
        var seen = new Dictionary<Type, double>();
        Until(() =>
        {
            foreach (var m in _all) m.Platform.Clock += TimeSpan.FromSeconds((Faster - 1) / 60.0);
            seen.TryAdd(a.Task!.GetType(), (a.Platform.Clock - start).TotalSeconds);
            if (a.Task is VsStageSelectScene { Bar.Shown.Seconds: 25 }) CommuFriendPagesTests.Snapshot(a.Game.Platform, "wstage");
            if (a.Task is VsRuleSelectScene { Bar.Shown.Seconds: 7 }) CommuFriendPagesTests.Snapshot(a.Game.Platform, "wrule");
            if (b.Task is DeckSelectScene { Bar.Shown.Seconds: 65 }) CommuFriendPagesTests.Snapshot(b.Game.Platform, "wdeck");
            return _all.All(m => m.Task is VsCallScene);
        }, "the VS call", 60000, None);
        double stage = seen[typeof(VsStageSelectScene)], rules = seen[typeof(VsRuleSelectScene)], call = seen[typeof(VsCallScene)];
        Assert.InRange(stage, 28, 40);
        Assert.InRange(rules - stage, 30, 42);
        Assert.InRange(call - rules, 30, 60);
    }
}
