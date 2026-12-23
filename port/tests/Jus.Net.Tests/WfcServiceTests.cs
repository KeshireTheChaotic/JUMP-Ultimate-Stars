using System.Diagnostics;
using System.Net;
using System.Text;
using Jus.Game.Net.Wfc;
using Jus.Net.Wfc;

namespace Jus.Net.Tests;

/// <summary>The whole client against <see cref="TestWfcServer"/>, over loopback sockets. The clients' clock runs faster than
/// the real one, so that waiting times stay short.</summary>
public class WfcServiceTests
{
    private const int Speed = 4;
    private const uint GameCode = 0x4A554A41;
    private static readonly WfcGameId Game = new(0x2A2F, TestWfcServer.Game, TestWfcServer.Key, "AJUJ");

    private sealed class Player : IDisposable
    {
        public readonly WfcService Wfc;
        public readonly WfcUserData User = new(new byte[WfcUserData.Size]);
        public readonly byte[] Friends = new byte[WfcFriendData.Size * 8];
        public readonly List<string> Log = [], Events = [];
        public readonly List<(int Aid, byte[] Data)> Got = [];
        public readonly Dictionary<int, WfcFriendStatus> Status = [];
        public (int Error, int Profile)? LoggedIn;
        public (int Error, bool Cancelled)? Matched;

        public Player(WfcServer server)
        {
            User.Create(GameCode);
            Wfc = new(server, () => Environment.TickCount64 * Speed, IPAddress.Loopback) { Log = Log.Add };
            Open();
        }

        public void Open()
        {
            Wfc.Open(User, Friends, 8, Game);
            Wfc.Received = (aid, d) => Got.Add((aid, d.ToArray()));
            Wfc.Closed = (e, local, isHost, aid, friend) => Events.Add($"closed {aid} local={local} host={isHost} friend={friend}");
            Wfc.FriendAccepted = i => Events.Add($"accepted {i}");
            Wfc.ReceiveTimeout = aid => Events.Add($"silent {aid}");
            Wfc.Ponged = (ms, aid) => Events.Add($"pong {aid}");
        }

        public WfcFriendData Friend(int i) => new(Friends.AsMemory(i * WfcFriendData.Size, WfcFriendData.Size));
        public void Add(int i, Player p) => Friend(i).SetFriendCode(p.User.FriendCode);
        public bool Update() => Wfc.UpdateFriends((e, changed) => Events.Add($"updated {e} {changed}"), (i, s, _) => Status[i] = s, (a, b) => Events.Add($"removed {a} for {b}"));
        public void Joined(int error, bool cancelled, bool self, bool isHost, int friend) => Events.Add($"joined {error} cancelled={cancelled} self={self} host={isHost} friend={friend}");
        public void Dispose() => Wfc.Dispose();
    }

    private static void Until(TestWfcServer server, Player[] all, Func<bool> done, string what, int ms = 15000)
    {
        var t = Stopwatch.StartNew();
        while (!done())
        {
            foreach (var p in all) p.Wfc.Process();
            Thread.Sleep(1);
            if (t.ElapsedMilliseconds < ms) continue;
            var s = new StringBuilder($"timed out: {what}\n");
            lock (server.Errors) foreach (string e in server.Errors) s.Append("server: ").AppendLine(e);
            foreach (var p in all) s.AppendLine($"{p.User.ProfileId}: {p.Wfc.State} {p.Wfc.LastError} | {string.Join("; ", p.Log)} | {string.Join("; ", p.Events)}");
            Assert.Fail(s.ToString());
        }
        Assert.Empty(server.Errors);
    }

    private static void Run(Player[] all, int ms)
    {
        for (var t = Stopwatch.StartNew(); t.ElapsedMilliseconds < ms; Thread.Sleep(1)) foreach (var p in all) p.Wfc.Process();
    }

    private static void Login(TestWfcServer server, params Player[] all)
    {
        foreach (var p in all)
        {
            p.LoggedIn = null;
            Assert.True(p.Wfc.Login("NAME", (e, id) => p.LoggedIn = (e, id)));
        }
        Until(server, all, () => all.All(p => p.LoggedIn is not null), "login");
        Assert.All(all, p => Assert.Equal((0, p.User.ProfileId, WfcState.Online), (p.LoggedIn!.Value.Error, p.LoggedIn.Value.Profile, p.Wfc.State)));
    }

    private static Player[] Players(TestWfcServer server, int n) => [.. Enumerable.Range(0, n).Select(_ => new Player(server.Settings))];

    [Fact]
    public void TheFirstLoginMakesAnAccountAndTheNextUsesIt()
    {
        using var server = new TestWfcServer();
        using var p = new Player(server.Settings);
        Assert.Equal(0, p.Wfc.InternetState);
        p.Wfc.Connect();
        Until(server, [p], () => p.Wfc.InternetState == 4, "connection");
        Login(server, p);
        Assert.True(p.User.IsValid && p.User.HasProfile && p.User.Changed);
        Assert.True(WfcUserData.IsFriendCode(p.User.FriendCode, GameCode));
        Assert.Equal(["acctcreate", "login"], server.Requests);

        int profile = p.User.ProfileId;
        p.Wfc.Close();
        Assert.Equal(WfcState.Closed, p.Wfc.State);
        p.Open();
        Login(server, p);
        Assert.Equal(profile, p.User.ProfileId);
        Assert.Equal(["acctcreate", "login", "login"], server.Requests);
        Assert.Equal(1, p.Wfc.NameCheck);
        Assert.True(p.Wfc.Disconnect());
        Assert.Equal(0, p.Wfc.InternetState);
    }

    [Fact]
    public void AFriendCodeFromAnotherServerIsKept()
    {
        using var server = new TestWfcServer();
        using var p = new Player(server.Settings);
        p.User.SetAccount(4711, 99, 55667788);
        ulong code = p.User.FriendCode;
        Login(server, p);
        Assert.Equal((55667788, code), (p.User.ProfileId, p.User.FriendCode));
        Assert.Equal(["login"], server.Requests);
    }

    [Fact]
    public void ARefusedNameStillLogsIn()
    {
        using var server = new TestWfcServer { BadName = "NAME" };
        using var p = new Player(server.Settings);
        Login(server, p);
        Assert.Equal(2, p.Wfc.NameCheck);
    }

    [Fact]
    public void NoServerIsAnError()
    {
        WfcServer nobody;
        using (var gone = new TestWfcServer()) nobody = gone.Settings;
        using var server = new TestWfcServer();
        using var p = new Player(nobody);
        Assert.True(p.Wfc.Login("NAME", (e, id) => p.LoggedIn = (e, id)));
        Until(server, [p], () => p.LoggedIn is not null, "refusal");
        Assert.NotEqual(0, p.LoggedIn!.Value.Error);
        Assert.Equal((-20100, WfcErrorKind.CloseService, WfcState.Closed), (p.Wfc.LastError.Code, p.Wfc.LastError.Kind, p.Wfc.State));
        Assert.False(p.Wfc.Login("NAME", (_, _) => { }));
        p.Wfc.ClearError();
        Assert.False(p.Wfc.LastError.IsError);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(2, false)]
    [InlineData(4, true)]
    public void StrangersFindEachOther(int n, bool hidden)
    {
        using var server = new TestWfcServer { HideAddresses = hidden };
        var all = Players(server, n);
        Login(server, all);
        foreach (var p in all)
        {
            p.Wfc.SetMatchKey("ver", "one");
            Assert.True(p.Wfc.ConnectToAnybody(n - 1, "ver = 'one'", (e, c) => p.Matched = (e, c)));
        }
        Until(server, all, () => all.All(p => p.Matched is not null), "match", 40000);
        Assert.All(all, p => Assert.Equal((0, false), p.Matched));
        Assert.All(all, p => Assert.Equal((WfcState.Connected, n, (1 << n) - 1), (p.Wfc.State, p.Wfc.MemberCount, p.Wfc.MemberMask)));
        Assert.Equal(Enumerable.Range(0, n), all.Select(p => p.Wfc.SelfAid).Order());
        Assert.Single(all.Select(p => p.Wfc.GroupId).Distinct());

        // everybody to everybody: short, long and unreliable messages, and the rollback's own
        var big = new byte[5000];
        new Random(1).NextBytes(big);
        foreach (var p in all)
        {
            Assert.Equal(p.Wfc.MemberMask & ~(1 << p.Wfc.SelfAid), p.Wfc.SendReliable(0xFF, [1, (byte)p.Wfc.SelfAid]));
            p.Wfc.SendReliable(0xFF, big);
            p.Wfc.SendReliable(0xFF, []);
            for (int aid = 0; aid < n; aid++) p.Wfc.Send(aid, [42, (byte)p.Wfc.SelfAid]);
            Assert.False(p.Wfc.Ping(p.Wfc.SelfAid));
            Assert.True(p.Wfc.Ping(p.Wfc.SelfAid == 0 ? 1 : 0));
        }
        Until(server, all, () => all.All(p => p.Got.Count == 3 * (n - 1) && p.Events.Any(e => e.StartsWith("pong"))), "messages");
        foreach (var p in all)
        {
            foreach (var other in p.Got.GroupBy(g => g.Aid))
                Assert.Equal([[1, (byte)other.Key], big, []], other.Select(g => g.Data));
            for (int i = 0; i < n - 1; i++)
            {
                Assert.True(p.Wfc.TryReceive(out int peer, out var packet));
                Assert.Equal([42, (byte)peer], packet.ToArray());
            }
        }

        // one leaves, then the host
        var last = all.Single(p => p.Wfc.SelfAid == n - 1);
        var host = all.Single(p => p.Wfc.SelfAid == 0);
        if (n > 2)
        {
            Assert.Equal(0, last.Wfc.CloseAll());
            Until(server, all, () => all.All(p => p == last || p.Wfc.MemberCount == n - 1), "leaving");
            Assert.Contains($"closed {n - 1} local=False host=False friend=-1", host.Events);
        }
        Assert.Equal(0, host.Wfc.CloseAll());
        Until(server, all, () => all.All(p => p.Wfc.State == WfcState.Online), "the host leaving");
        Assert.All(all.Where(p => p != last && p != host), p => Assert.Contains("closed 0 local=False host=True friend=-1", p.Events));
        foreach (var p in all) p.Dispose();
    }

    [Fact]
    public void AMatchStartsEarlyWithFewerPlayers()
    {
        using var server = new TestWfcServer();
        var all = Players(server, 2);
        Login(server, all);
        foreach (var p in all)
        {
            p.Wfc.SetEarlyStart(true, 2, 20000);
            Assert.True(p.Wfc.ConnectToAnybody(3, "", (e, c) => p.Matched = (e, c)));
        }
        Until(server, all, () => all.All(p => p.Matched is not null), "early start", 40000);
        Assert.All(all, p => Assert.Equal(2, p.Wfc.MemberCount));
        Assert.Equal(1, all[0].Wfc.EarlyStart(out long ms));
        Assert.True(ms >= 20000);
        foreach (var p in all) p.Dispose();
    }

    [Fact]
    public void DifferentConditionsDoNotMeetAndAMatchCanBeCancelled()
    {
        using var server = new TestWfcServer();
        var all = Players(server, 2);
        Login(server, all);
        for (int i = 0; i < 2; i++)
        {
            var p = all[i];
            p.Wfc.SetMatchKey("ver", i.ToString());
            p.Wfc.ConnectToAnybody(1, $"ver = '{i}'", (e, c) => p.Matched = (e, c));
        }
        Run(all, 2500);
        Assert.All(all, p => Assert.Null(p.Matched));
        Assert.True(all[0].Wfc.CanCancel);
        Assert.True(all[0].Wfc.Cancel());
        Until(server, all, () => all[0].Matched is not null, "cancel");
        Assert.Equal((0, true), all[0].Matched);
        Assert.Equal((WfcState.Online, WfcState.Matching), (all[0].Wfc.State, all[1].Wfc.State));
        Assert.False(all[0].Wfc.CanCancel);
        foreach (var p in all) p.Dispose();
    }

    [Fact]
    public void FriendsMeetInAHostsGroup()
    {
        using var server = new TestWfcServer();
        var all = Players(server, 3);
        var (host, a, b) = (all[0], all[1], all[2]);
        Login(server, all);
        host.Add(2, a);
        host.Add(5, b);
        host.Add(6, a);                                                               // the same friend twice
        a.Add(0, host);
        b.Add(1, host);
        foreach (var p in all) Assert.True(p.Update());
        Assert.False(host.Update());
        Until(server, all, () => all.All(p => p.Wfc.FriendsIdle) && host.Friend(2).IsMutual && host.Friend(5).IsMutual && a.Friend(0).IsMutual && b.Friend(1).IsMutual, "friends");
        Assert.Contains("removed 6 for 2", host.Events);
        Assert.Equal(WfcFriendType.None, host.Friend(6).Type);
        Assert.Contains("updated 0 True", host.Events);

        Assert.True(host.Wfc.SetOwnData([1, 2, 3, 255]));
        Assert.False(host.Wfc.SetOwnData(new byte[0xC0]));
        Assert.False(a.Wfc.Join(3, a.Joined));                                  // nobody in that place
        Assert.True(host.Wfc.Host(2, host.Joined, f => host.Events.Add($"joining {f}")));
        byte[] shown = [];
        int most = 0, count = -1;
        Until(server, all, () => a.Wfc.GetFriend(a.Friend(0), out most, out count, out shown) == WfcFriendStatus.Hosting, "the host's status");
        Assert.Equal((2, 0), (most, count));
        Assert.Equal([1, 2, 3, 255], shown);

        Assert.True(a.Wfc.Join(0, a.Joined));
        Until(server, all, () => a.Wfc.State == WfcState.Connected && host.Wfc.MemberCount == 2, "the first guest");
        Assert.Contains("joining 2", host.Events);
        Assert.Contains("joined 0 cancelled=False self=False host=False friend=2", host.Events);
        Assert.Contains("joined 0 cancelled=False self=True host=False friend=-1", a.Events);
        Assert.Equal((1, 0), (a.Wfc.SelfAid, a.Wfc.FriendOf(0)));
        Until(server, all, () => b.Wfc.GetFriend(b.Friend(1), out _, out count, out _) == WfcFriendStatus.Hosting && count == 1, "the host's count");

        // a closed group lets nobody in; the friend can try again
        host.Wfc.SetEntryBlock(true);
        Assert.True(b.Wfc.Join(1, b.Joined));
        Until(server, all, () => b.Wfc.LastError.IsError, "refusal");
        Assert.Equal((-80430, WfcErrorKind.Light, WfcState.Online), (b.Wfc.LastError.Code, b.Wfc.LastError.Kind, b.Wfc.State));
        b.Wfc.ClearError();
        host.Wfc.SetEntryBlock(false);
        Assert.True(b.Wfc.Join(1, b.Joined));
        Until(server, all, () => all.All(p => p.Wfc.MemberCount == 3), "the second guest");
        Assert.Contains("joined 0 cancelled=False self=False host=False friend=-1", a.Events);

        a.Wfc.SendUnreliable(1 << b.Wfc.SelfAid, [9]);
        Until(server, all, () => b.Got.Count == 1, "guest to guest");
        Assert.Equal(a.Wfc.SelfAid, b.Got[0].Aid);

        // the host puts one out
        int aid = a.Wfc.SelfAid;
        Assert.Equal(-2, host.Wfc.CloseConnection(7));
        Assert.Equal(0, host.Wfc.CloseConnection(aid));
        Until(server, all, () => a.Wfc.State == WfcState.Online && host.Wfc.MemberCount == 2 && b.Wfc.MemberCount == 2, "putting one out");
        Assert.Contains($"closed {aid} local=True host=False friend=2", host.Events);
        Assert.Contains("closed 0 local=False host=True friend=0", a.Events);
        // and the place is free again
        Assert.True(a.Wfc.Join(0, a.Joined));
        Until(server, all, () => all.All(p => p.Wfc.MemberCount == 3), "coming back");

        host.Wfc.DeleteFriend(host.Friend(2));
        Assert.Equal(WfcFriendType.None, host.Friend(2).Type);
        foreach (var p in all) p.Dispose();
    }

    [Fact]
    public void SilenceIsReported()
    {
        using var server = new TestWfcServer();
        var all = Players(server, 2);
        Login(server, all);
        foreach (var p in all) p.Wfc.ConnectToAnybody(1, "", (e, c) => p.Matched = (e, c));
        Until(server, all, () => all.All(p => p.Matched is not null), "match", 40000);
        int other = 1 - all[0].Wfc.SelfAid;
        all[0].Wfc.SetReceiveTimeout(other, 2000);
        Until(server, all, () => all[0].Events.Contains($"silent {other}"), "silence");
        Assert.Equal(2, all[0].Wfc.MemberCount);                                      // it is up to the game what follows
        foreach (var p in all) p.Dispose();
    }

    [Fact]
    public void ALostServerEndsTheSession()
    {
        using var server = new TestWfcServer();
        var all = Players(server, 1);
        Login(server, all);
        all[0].Wfc.ConnectToAnybody(1, "", (e, c) => all[0].Matched = (e, c));
        Run(all, 200);
        server.Drop(all[0].User.ProfileId);
        Until(server, all, () => all[0].Wfc.LastError.IsError, "loss");
        Assert.Equal((-81010, WfcErrorKind.CloseService, WfcState.Closed), (all[0].Wfc.LastError.Code, all[0].Wfc.LastError.Kind, all[0].Wfc.State));
        Assert.NotEqual(0, all[0].Matched!.Value.Error);
        all[0].Dispose();
    }

    /// <summary>A DS shows no mark and sends messages without one: no way leads to it.</summary>
    [Fact]
    public void ADsIsLeftAlone()
    {
        using var server = new TestWfcServer();
        var all = Players(server, 2);
        Login(server, all);
        all[0].Add(0, all[1]);
        all[1].Add(0, all[0]);
        foreach (var p in all) p.Update();
        Until(server, all, () => all.All(p => p.Friend(0).IsMutual && p.Wfc.FriendsIdle), "friends");
        all[1].Wfc.SendAsDs("status", "6", ("statstring", "/SCM/3/SCN/0"), ("locstring", ""));
        Until(server, all, () => all[0].Status.GetValueOrDefault(0) == WfcFriendStatus.Playing, "a busy friend");
        Assert.Equal(WfcFriendStatus.Playing, all[0].Wfc.GetFriend(all[0].Friend(0), out _, out _, out _));
        foreach (var p in all) p.Dispose();
    }
}
