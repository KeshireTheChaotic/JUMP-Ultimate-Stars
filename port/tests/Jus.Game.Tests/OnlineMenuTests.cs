using System.Diagnostics;
using System.Net;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov07;
using Jus.Net.Tests;
using Jus.Net.Wfc;

namespace Jus.Game.Tests;

/// <summary>Complete games that go online from the communication menu, against the test server.</summary>
public abstract class OnlineGames : IDisposable
{
    private const int Speed = 4;
    private readonly TestWfcServer _server;
    private readonly FakeCommHub _hub = new();
    private protected readonly List<WirelessMachine> _all = [];

    protected OnlineGames()
    {
        var names = new JusGame(new FakePlatform(), new TestExternals()).Tables!.WiFi!;
        _server = new() { GameName = names.Service.Name, GameKey = names.Service.Key };
    }

    public void Dispose()
    {
        foreach (var m in _all.Concat(_gone)) (m.Game.Comm.WiFi as IDisposable)?.Dispose();
        _server.Dispose();
    }

    private protected WirelessMachine Add(string name, int deck = 0)
    {
        var m = new WirelessMachine(_hub.Machine(), name, deck);
        m.Game.WfcService = () => new WfcService(_server.Settings, () => Environment.TickCount64 * Speed, IPAddress.Loopback);
        _all.Add(m);
        return m;
    }

    private readonly List<WirelessMachine> _gone = [];

    private protected void StopTheServer() => _server.Dispose();

    /// <summary>A machine that stops answering, as when it is switched off.</summary>
    private protected void SwitchOff(WirelessMachine m)
    {
        _all.Remove(m);
        _gone.Add(m);
    }

    private protected static WiFiGame? WiFi(WirelessMachine m) => m.Game.Comm.WiFi as WiFiGame;
    private protected static T? Page<T>(WirelessMachine m) where T : class => m.Page as T;

    private protected void Frame(Func<WirelessMachine, PadButtons>? pad = null)
    {
        foreach (var m in _all) m.Frame(pad?.Invoke(m) ?? 0);
        Thread.Sleep(1);
    }

    private protected void Frames(int n) { while (n-- > 0) Frame(); }

    private protected void Press(PadButtons key, params WirelessMachine[] who)
    {
        Frame(m => who.Contains(m) ? key : 0);
        Frame();
    }

    /// <summary>Until <paramref name="done"/>; meanwhile each question is answered with Yes (it starts on No,
    /// FUN_021BAD90), some frames after it came up.</summary>
    private protected void Until(Func<bool> done, string what, int ms = 30000, Func<WirelessMachine, PadButtons>? pad = null)
    {
        for (var t = Stopwatch.StartNew(); !done();)
        {
            Frame(pad ?? Answer);
            if (t.ElapsedMilliseconds < ms) continue;
            lock (_server.Errors) Assert.Fail($"timed out: {what}\n{string.Join("\n", _server.Errors)}\n{string.Join("\n", _all.Select(m => $"{m} message {Message(m):X} {WiFi(m)?.Stage} {WiFi(m)?.Error} {string.Join(" / ", m.Platform.Logs.TakeLast(6))}"))}");
        }
        lock (_server.Errors) Assert.Empty(_server.Errors);
    }

    private readonly Dictionary<WirelessMachine, (int? Id, int Frames)> _asked = [];

    /// <summary>Left, then A, once the window has been there long enough to be read.</summary>
    private PadButtons Answer(WirelessMachine m)
    {
        var id = Message(m);
        var (last, n) = _asked.GetValueOrDefault(m);
        _asked[m] = (id, n = id is not null && id == last ? n + 1 : 0);
        return (n % 40) switch { 24 => PadButtons.Left, 32 => PadButtons.A, _ => 0 };
    }

    private protected static int? Message(WirelessMachine m) => (m.Page as CommuMenuTopPage)?.Message ?? m.Message;

    /// <summary>From the start of the menu to page 14.</summary>
    private protected void GoOnline(params WirelessMachine[] who)
    {
        Until(() => who.All(m => Page<CommuMenuTopPage>(m) is { Focus: 4, Message: null }), "the menu");
        Frames(40);
        Press(PadButtons.Down, who);
        Press(PadButtons.A, who);
        Assert.All(who, m => Assert.Equal(13, Page<CommuMenuTopPage>(m)!.Focus));
        Press(PadButtons.A, who);
        Until(() => who.All(m => Page<CommuWiFiMenuPage>(m) is { AcceptsInput: true }), "the Wi-Fi menu");
    }

    /// <summary>A key again and again until <paramref name="there"/>.</summary>
    private protected void Move(WirelessMachine m, PadButtons key, Func<bool> there)
    {
        for (int i = 0; !there(); i++)
        {
            Assert.True(i < 40, $"{key} leads nowhere: {m}");
            Press(key, m);
        }
    }

    /// <summary>Everybody befriends everybody, as with codes told in person, and opens the friends' list (page 16).</summary>
    private protected void OpenFriends(params WirelessMachine[] who)
    {
        GoOnline(who);
        foreach (var m in who)
            foreach (var o in who)
                if (m != o) Assert.Equal(WiFiFriendResult.Added, WiFiGame.AddFriendCode(m.Game, WiFiGame.OwnCode(o.Game)));
        Press(PadButtons.Right, who);
        Press(PadButtons.A, who);
        Until(() => who.All(m => Page<CommuFriendsPage>(m) is { AcceptsInput: true }), "the friends' list");
    }

    private protected void Host(WirelessMachine m)
    {
        Until(() => Page<CommuFriendsPage>(m) is { AcceptsInput: true }, "the list for the host");
        Frames(3);
        Move(m, PadButtons.Down, () => Page<CommuFriendsPage>(m) is { } p && p.Selected >= p.HostRowIndex);
        Press(PadButtons.A, m);
        Until(() => Page<CommuFriendGroupPage>(m) is { AcceptsInput: true }, "the host's page");
    }

    private protected void Join(WirelessMachine m, WirelessMachine host)
    {
        Until(() => Page<CommuFriendsPage>(m) is { AcceptsInput: true } p && p.RowName(0) == host.Name && p.CanJoin(0), "the host on the list");
        CommuFriendPagesTests.Snapshot(m.Game.Platform, "p16");
        Move(m, PadButtons.Up, () => Page<CommuFriendsPage>(m) is { Selected: 0 });
        Press(PadButtons.A, m);
        Until(() => Page<CommuFriendGroupPage>(m) is { AcceptsInput: true }, "the guest's page");
    }
}

/// <summary>The Wi-Fi menu and a group of strangers.</summary>
public sealed class OnlineMenuTests : OnlineGames
{
    [Fact]
    public void TheMenuGoesOnlineAndBack()
    {
        var a = Add("Anna");
        GoOnline(a);
        var menu = Page<CommuWiFiMenuPage>(a)!;
        Assert.Equal((4, 0x69, false), (menu.Focus, menu.InfoMessage, menu.Voice));
        Assert.Equal(WiFiStage.Idle, WiFi(a)!.Stage);
        Assert.True(a.Globals.Save.Image.Data.AsSpan(0xAB8 + 0x40, 12).ContainsAnyExcept((byte)0));   // the own record carries the friend data

        Press(PadButtons.X, a);                                                        // nothing to choose with strangers
        Press(PadButtons.Right, a);
        Assert.Equal((5, 0x6A, false), (menu.Focus, menu.InfoMessage, menu.Voice));
        Press(PadButtons.X, a);
        Assert.True(menu.Voice && WiFi(a)!.Own.Voice);
        Press(PadButtons.Left, a);
        Assert.Equal(4, menu.Focus);

        Press(PadButtons.B, a);
        Until(() => Page<CommuMenuTopPage>(a) is { Focus: 13 }, "the end of the connection");
        Assert.Null(WiFi(a));
    }

    [Fact]
    public void FourStrangersMeetAndGoToTheDecks()
    {
        WirelessMachine[] all = [Add("Anna"), Add("Bert", 1), Add("Cleo", 2), Add("Dora", 3)];
        GoOnline(all);
        Press(PadButtons.A, all);
        Until(() => all.All(m => Page<CommuStrangersPage>(m) is not null), "the search");
        var pages = all.Select(m => Page<CommuStrangersPage>(m)!).ToArray();
        Until(() => pages.All(p => p.Together && p.RowShown(3)), "the group", 50000);
        Assert.Equal([0, 1, 2, 3], all.Select(m => WiFi(m)!.LocalSlot).Order());
        foreach (var p in pages)
            Assert.Equal(all.OrderBy(m => WiFi(m)!.LocalSlot).Select(m => m.Name), Enumerable.Range(0, 4).Select(p.RowName));
        Until(() => all.All(m => m.Scene != 35), "the next scene");
        Assert.Single(all.Select(m => m.Scene).Distinct());
        Assert.All(all, m => Assert.Equal(WiFiStage.Group, WiFi(m)!.Stage));
    }
}

/// <summary>Groups of friends (pages 16 to 18).</summary>
public sealed class OnlineFriendTests : OnlineGames
{
    [Fact]
    public void FriendsFormAGroupAndGoToTheDecks()
    {
        WirelessMachine a = Add("Anna"), b = Add("Bert", 1), c = Add("Cleo", 2);
        OpenFriends(a, b, c);
        Host(a);
        var host = Page<CommuFriendGroupPage>(a)!;
        Assert.False(host.OkShown);
        Assert.Equal("Anna", host.MemberName(0));
        foreach (var (g, n) in new[] { (b, 2), (c, 3) })
        {
            Join(g, a);
            Until(() => _all.Take(n).All(m => Page<CommuFriendGroupPage>(m) is { } p && p.MemberCount == n && p.OnTheWay == 0), $"{n} in the group");
        }
        Assert.Equal(["Anna", "Bert", "Cleo"], Enumerable.Range(0, 3).Select(host.MemberName));
        Until(() => host.OkShown, "OK");
        CommuFriendPagesTests.Snapshot(a.Game.Platform, "p17");
        CommuFriendPagesTests.Snapshot(b.Game.Platform, "p18");
        Assert.All(new[] { b, c }, m => Assert.False(Page<CommuFriendGroupPage>(m)!.OkShown));
        Press(PadButtons.Start, a);
        Until(() => _all.All(m => m.Scene != 35), "the next scene");
        Assert.Single(_all.Select(m => m.Scene).Distinct());
        Assert.All(_all, m => Assert.Equal((WiFiStage.Group, 3), (WiFi(m)!.Stage, WiFi(m)!.MemberCount)));
    }

    [Fact]
    public void AGuestIsToldWhenTheFriendCloses()
    {
        WirelessMachine a = Add("Anna"), b = Add("Bert", 1);
        OpenFriends(a, b);
        Host(a);
        Join(b, a);
        Until(() => Page<CommuFriendGroupPage>(b) is { MemberCount: 2 }, "two in the group");
        Press(PadButtons.B, a);
        bool told = false;
        Until(() => { told |= Message(b) == 0x51; return Page<CommuFriendsPage>(b) is { AcceptsInput: true } && Page<CommuFriendsPage>(a) is { AcceptsInput: true }; }, "both back at the list");
        Assert.True(told);
        Assert.All(_all, m => Assert.Equal(WiFiStage.Idle, WiFi(m)!.Stage));
    }
}
