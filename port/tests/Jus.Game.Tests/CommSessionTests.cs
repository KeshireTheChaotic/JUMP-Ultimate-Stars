using System.Reflection;
using System.Text;
using Jus.Game.Net;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>The wireless session (CommGame.cpp) on several machines in one process.</summary>
public sealed class CommSessionTests
{
    private const int Kind = 1;

    private sealed class Console : ICommWindow
    {
        public readonly FakeCommNetwork Net;
        public readonly JusGame Game;
        public readonly List<CommMessage> Messages = [];
        public Action<CommMessage>? Answer;

        public Console(FakeCommHub hub, string name)
        {
            Game = new JusGame(new FakePlatform(), new TestExternals());
            Net = hub.Machine();
            Comm.Network = Net;
            Encoding.Unicode.GetBytes(name).CopyTo(Game.Globals.Save.Image.Data, 0xAB8);
            Assert.True(Wrap.Open());
        }

        public CommSession Comm => Game.Comm;
        public CommWrappers Wrap => Game.Comm.Wrappers;
        public byte[] Setup => Game.Globals.Battle.Raw;
        public byte[] Records => Game.Globals.PlayerRecords.Raw;
        public byte[]? Deck(int slot) => BattleDeckCopies.Of(Game.Globals)[slot];
        public string Name(int slot) => new CommInfo(Game.Globals.PlayerRecords.Of(slot)[..0x14]).Name;
        public int[] Slots => [.. Enumerable.Range(0, 8).Select(Comm.SlotOfAid)];

        public void OnCommMessage(CommMessage message)
        {
            Messages.Add(message);
            Answer?.Invoke(message);
        }

        public int Count(CommMessageId id) => Messages.Count(m => m.Id == id);
        public int Count(CommCode code, int value) => Messages.Count(m => m.Id == CommMessageId.Data && m.Code == (int)code && m.Value == value);
    }

    private readonly FakeCommHub _hub = new();
    private readonly List<Console> _all = [];

    private Console Add(string name)
    {
        var c = new Console(_hub, name);
        _all.Add(c);
        return c;
    }

    private void Frames(int n = 6)
    {
        for (int i = 0; i < n; i++)
            foreach (var c in _all) c.Comm.Update();
    }

    private Console AddHost(string name = "Host", int maxPlayers = 4)
    {
        var c = Add(name);
        c.Comm.MaxPlayers = maxPlayers;
        c.Comm.Host(c, Kind);
        return c;
    }

    private Console AddGuest(string name, bool watcher = false)
    {
        var c = Add(name);
        c.Comm.Search(c, Kind);
        Frames(2);
        Assert.True(c.Comm.Join(Assert.Single(c.Comm.Partners), watcher));
        Frames();
        return c;
    }

    private Console[] Group(int players, int watchers = 0)
    {
        AddHost();
        for (int i = 1; i < players; i++) AddGuest("P" + i);
        for (int i = 0; i < watchers; i++) AddGuest("W" + i, true);
        return [.. _all];
    }

    private static byte[] Bytes(int seed, int n)
    {
        var b = new byte[n];
        new Random(seed).NextBytes(b);
        return b;
    }

    // ---- opening ----

    [Fact]
    public void WithoutANetworkNothingOpens()
    {
        var game = new JusGame(new FakePlatform(), new TestExternals());
        Assert.False(game.Comm.Wrappers.Open());
        Assert.False(game.Comm.IsOpen);
        Assert.False(game.Comm.Wrappers.IsActive);
        Assert.False(game.Comm.Wrappers.HasError);
        Assert.Equal(CommRole.None, game.Comm.Wrappers.Role);
        Assert.Equal(0, game.Comm.Wrappers.WiFiMode);
        Assert.True(game.Comm.Wrappers.SleepAllowed);
        game.Comm.Host(null, 0);
        game.Comm.Search(null, 0);
        game.Comm.Update();
        game.Comm.Close();
    }

    [Fact]
    public void OpeningAndClosingSetsTheActiveByte()
    {
        var c = Add("A");
        Assert.True(c.Wrap.IsActive);
        Assert.Equal(1, c.Setup[0x28]);
        Assert.False(c.Wrap.SleepAllowed);
        c.Wrap.Close();
        Assert.False(c.Comm.IsOpen);
        Assert.Equal(0, c.Setup[0x28]);
        Assert.Equal(CommNetState.Closed, c.Net.State);
    }

    [Fact]
    public void ASoftResetEndsTheSession()
    {
        var g = Group(2);
        g[0].Game.Start();
        g[0].Game.RequestSoftReset();
        g[0].Game.Frame();
        Assert.False(g[0].Comm.IsOpen);
        Frames();
        Assert.Equal(1, g[1].Count(CommMessageId.Disconnected));
    }

    // ---- finding hosts ----

    [Fact]
    public void OnlyHostsOfTheSameKindAreFound()
    {
        AddHost("Ann");
        var other = Add("Bob");
        other.Comm.Host(other, 2);
        var c = Add("C");
        c.Comm.Search(c, Kind);
        Frames(1);
        var p = Assert.Single(c.Comm.Partners);
        Assert.Equal("Ann", p.Info.Name);
        Assert.Equal((3, 1, 1), (p.Info.NameLength, p.Info.Machines, p.Info.Players));
        Assert.Same(p, Assert.Single(c.Messages).Partner);
        AddGuest("D");
        Assert.Equal((2, 2), (p.Info.Machines, p.Info.Players));                      // FUN_0208A5F8
    }

    [Fact]
    public void AHostNotHeardForF0FramesIsLost()
    {
        var host = AddHost();
        var c = Add("C");
        c.Comm.Search(c, Kind);
        Frames(1);
        host.Comm.CloseEntry();
        Frames(0xEE);
        Assert.Equal(0, c.Count(CommMessageId.PartnerLost));
        Frames(1);
        Assert.Equal(1, c.Count(CommMessageId.PartnerLost));
        Assert.Empty(c.Comm.Partners);
    }

    // ---- joining ----

    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 0)]
    [InlineData(4, 0)]
    [InlineData(2, 1)]
    [InlineData(4, 4)]
    public void EveryMachineKnowsAllSlotsAndNames(int players, int watchers)
    {
        var g = Group(players, watchers);
        for (int i = 0; i < g.Length; i++)
        {
            int slot = i < players ? i : 4 + i - players;
            Assert.Equal(slot, g[i].Wrap.LocalSlot);
            Assert.Equal(g[0].Slots, g[i].Slots);
            Assert.Equal((players + watchers, players), (g[i].Wrap.MemberCount, g[i].Wrap.PlayerCount));
            Assert.Equal((1 << players) - 1, g[i].Wrap.PlayerMask);
            Assert.Equal(i == 0, g[i].Wrap.IsHost);
            Assert.Equal(i == 0 ? CommRole.None : slot < 4 ? CommRole.Player : CommRole.Watcher, g[i].Wrap.Role);
            Assert.Equal((int)g[i].Wrap.Role, CommState.Fun02087724(g[i].Comm));
            // the host sends the names when a player comes, not when a watcher does (0x0208B38A): the watchers, who came
            // last, know the host's only, until the records are exchanged
            for (int p = 0; p < (slot < 4 ? players : 1); p++) Assert.Equal(p == 0 ? "Host" : "P" + p, g[i].Name(p));
            if (i > 0) Assert.Equal(CommJoinState.Joined, g[i].Comm.JoinState);
        }
        Assert.Equal(players + watchers - 1, g[0].Count(CommMessageId.GuestJoined));
        Assert.Contains(g[1].Messages, m => m.Code == (int)CommCode.Counts && m.Value == (watchers | players << 8));
        g[0].Comm.CountPlayers();
        Assert.Equal(players + watchers, g[0].Game.Globals.Battle.I32(0));
    }

    [Fact]
    public void AFullGroupTurnsPlayersAwayButNotWatchers()
    {
        AddHost(maxPlayers: 2);
        AddGuest("P1");
        var late = AddGuest("P2");
        Assert.Equal(CommJoinState.Failed, late.Comm.JoinState);
        Assert.Equal(CommNetState.Closed, late.Net.State);
        Assert.Equal(1, late.Count(CommMessageId.Disconnected));
        Assert.False(late.Wrap.HasError);
        Assert.Equal(2, _all[0].Wrap.PlayerCount);
        Assert.Equal(4, AddGuest("W", true).Wrap.LocalSlot);
        Assert.Equal([0, 1, 4], _all[1].Slots.Where(s => s >= 0).Order());
    }

    [Fact]
    public void AFifthWatcherIsTurnedAway()
    {
        Group(1, 4);
        Assert.Equal(CommJoinState.Failed, AddGuest("W4", true).Comm.JoinState);
    }

    [Fact]
    public void JoiningNeedsARunningSearch()
    {
        var g = Group(2);
        Assert.False(g[1].Comm.Join(g[1].Comm.Partners[0], false));
        Assert.Equal(CommJoinState.Failed, g[1].Comm.JoinState);
    }

    [Fact]
    public void AClosedEntryIsANetworkError()
    {
        var host = AddHost();
        var c = Add("C");
        c.Comm.Search(c, Kind);
        Frames(1);
        host.Comm.CloseEntry();
        c.Comm.Join(c.Comm.Partners[0], false);
        Frames(2);
        Assert.Equal(CommJoinState.Failed, c.Comm.JoinState);
        Assert.True(c.Wrap.HasError);
        Assert.Equal(1, c.Count(CommMessageId.Error));
    }

    [Fact]
    public void NoNetworkIsAnError()
    {
        var c = Add("C");
        c.Net.Broken = true;
        c.Comm.Search(c, Kind);
        Frames(3);
        Assert.True(c.Wrap.HasError);
        Assert.Equal(1, c.Count(CommMessageId.Error));
        c.Wrap.Close();
        Assert.False(c.Wrap.HasError);
    }

    // ---- transfers ----

    [Fact]
    public void SettingsReachEveryone()
    {
        var g = Group(3, 1);
        foreach (var c in g) BitConverter.TryWriteBytes(c.Setup.AsSpan(4), 3);        // 0x020AFE94, set by the menu
        var h = g[0].Wrap;
        h.SendStage(0x1234);
        h.SendRule(5);
        h.SendSetting1C(0x116F);
        h.SendSetting2B(3);
        h.SendSetting2C(4);
        h.SendTeamFlag(1);
        for (int i = 0; i < 4; i++) h.SendTeam(i, i & 1);
        h.SendCpuCount(1);
        h.SendCpuLevel(3, 2);
        g[1].Wrap.SendStage(9);                                                       // only slot 0 may
        Frames();
        foreach (var c in g[1..])
        {
            var b = c.Game.Globals.Battle;
            Assert.Equal((0x1234, 5, 0x116F), (b.I32(0xC), b.I32(0x10), b.I32(0x1C)));
            Assert.Equal([3, 4, 1, 0, 1, 0, 1], b.Raw[0x2B..0x32]);
            Assert.Equal((1, 4, 2), (b.Raw[0x33], b.I32(0), b.Raw[0x37]));
            Assert.Equal(1, c.Count(CommCode.Stage, 0));
        }
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(4, 1)]
    public void RecordsAndDecksArriveByteForByte(int players, int watchers)
    {
        var g = Group(players, watchers);
        for (int i = 0; i < g.Length; i++)
        {
            var c = g[i];
            byte[] record = Bytes(100 + i, 0x4C), deck = Bytes(200 + i, 0x5C);
            c.Answer = m => c.Wrap.AnswerExchange(m, record, deck);
        }
        g[0].Wrap.BeginExchange(Bytes(100, 0x4C));
        Assert.False(g[0].Wrap.ExchangeDone);
        Frames();
        Assert.True(g[0].Wrap.ExchangeDone);
        g[0].Wrap.SendDeck(Bytes(200, 0x5C), 0);
        Frames();
        foreach (var c in g)
            for (int p = 0; p < players; p++)
            {
                Assert.Equal(Bytes(100 + p, 0x4C), c.Game.Globals.PlayerRecords.Of(p).ToArray());
                Assert.Equal(Bytes(200 + p, 0x5C), c.Deck(p));
            }
        Assert.Equal(1, g[1].Count(CommCode.DeckDone, 0));
        Assert.Equal(1, g[1].Count(CommCode.RecordDone, 0));
    }

    [Fact]
    public void TheSeedReachesEveryone()
    {
        var g = Group(3);
        g[0].Wrap.SendSeed(0xCAFE1234);
        Frames();
        uint first = new Mt19937(0xCAFE1234).Next();
        foreach (var c in g)
        {
            Assert.Equal(0xCAFE1234, c.Comm.Seed);
            Assert.Equal(first, c.Game.BattleRandom.Next());
        }
    }

    [Fact]
    public void CpuPlayersAreSentWithDeckNameAndLevel()
    {
        var g = Group(2);
        foreach (var c in g) BitConverter.TryWriteBytes(c.Setup.AsSpan(4), 2);
        var h = g[0];
        Bytes(7, 0x5C).CopyTo(h.Game.Globals.Save.Image.Data, 0xB04 + 3 * 0x5C);
        Bytes(8, 0x38).CopyTo(h.Game.Globals.Save.Image.Data, 0xAB8 + 0x14);
        h.Setup[0x20 + 2] = 0; h.Setup[0x24 + 2] = 3;                                 // the save's deck 3
        h.Setup[0x20 + 3] = 1; h.Setup[0x24 + 3] = 1;                                 // deck/<folder 1>/001.bin
        h.Setup[0x33] = 2;
        h.Setup[0x36] = 4; h.Setup[0x37] = 5;
        h.Wrap.SendCpuPlayers();
        Frames();
        Assert.Equal(Bytes(7, 0x5C), g[1].Deck(2));
        Assert.Equal(h.Deck(3), g[1].Deck(3));
        Assert.Equal(h.Records[0x98..], g[1].Records[0x98..]);
        Assert.Equal(Bytes(8, 0x38), g[1].Records[(0x98 + 0x14)..(0x98 + 0x4C)]);
        var name = h.Game.Tables!.CpuPlayerName!;
        for (int slot = 2; slot < 4; slot++)
        {
            var expected = (byte[])name.Clone();
            expected[8] += (byte)slot;
            Assert.Equal(expected, g[1].Game.Globals.PlayerRecords.Of(slot)[..0x14].ToArray());
        }
        Assert.Equal((4, 5), (g[1].Setup[0x36], g[1].Setup[0x37]));
    }

    [Fact]
    public void CustomMessagesOfAGuestReachTheHostOnly()
    {
        var g = Group(3);
        g[1].Wrap.SendCustom(0x123, [1, 0]);
        g[0].Wrap.SendCustom(0x124, []);
        Frames();
        var m = Assert.Single(g[0].Messages, x => x.Id == CommMessageId.Custom);
        Assert.Equal(0x123, m.Code);
        Assert.Equal([1, 0], m.Data);
        foreach (var c in g[1..])
            Assert.Equal((0x124, 0), Assert.Single(c.Messages, x => x.Id == CommMessageId.Custom) is var x ? (x.Code, x.Data.Length) : default);
    }

    // ---- going on together ----

    [Fact]
    public void ReadyAndProceed()
    {
        var g = Group(3);
        g[2].Wrap.SendReady(2);
        Frames();
        Assert.All(g, c => Assert.True(c.Comm.IsReady(2)));                           // the host sends it on, to the sender too
        Assert.False(g[0].Comm.IsReady(1));
        g[0].Wrap.SendProceed();
        g[1].Wrap.SendProceed();
        Frames();
        Assert.All(g[1..], c => Assert.True(c.Comm.MayProceed));
        Assert.False(g[0].Comm.MayProceed);
        g[1].Comm.ClearProceed();
        g[1].Comm.ClearReady();
        Assert.False(g[1].Comm.MayProceed || g[1].Comm.IsReady(2));
    }

    [Fact]
    public void AGuestCanAskTheHostToEnd()
    {
        var g = Group(3);
        g[1].Wrap.SendEndRequest();
        Frames();
        Assert.True(g[0].Comm.IsEndRequested);
        Assert.False(g[2].Comm.IsEndRequested);
        g[0].Wrap.SendEnding();
        Frames(2);
        g[0].Wrap.Disconnect();
        Frames();
        Assert.All(g, c => Assert.True(c.Comm.IsEnding));
        Assert.All(g[1..], c => Assert.True(c.Comm.IsDisconnected));
        Assert.All(g, c => Assert.False(c.Wrap.HasError));
        Assert.Equal(2, g[0].Count(CommMessageId.GuestLeft));
        Assert.Equal(1, g[0].Wrap.MemberCount);
        Assert.Equal(0, g[1].Wrap.MemberCount);
    }

    // ---- leaving and errors ----

    [Fact]
    public void WhenAGuestLeavesTheOthersMoveUp()
    {
        var g = Group(4, 1);
        g[1].Comm.Close();
        Frames();
        Assert.Equal([0, 1, 2, 4], new[] { g[0], g[2], g[3], g[4] }.Select(c => c.Wrap.LocalSlot));
        foreach (var c in new[] { g[0], g[2], g[3], g[4] })
        {
            Assert.Equal(g[0].Slots, c.Slots);
            Assert.Equal(["Host", "P2", "P3"], Enumerable.Range(0, 3).Select(c.Name));
            Assert.False(c.Wrap.HasError);
        }
        Assert.Equal("P1", Assert.Single(g[0].Messages, m => m.Id == CommMessageId.GuestLeft).Guest!.Info.Name);
        Assert.Equal(3, AddGuest("P4").Wrap.LocalSlot);
        Assert.Equal(g[0].Slots, g[3].Slots);
    }

    [Fact]
    public void APlayerLeavingAfterTheStartIsAnError()
    {
        var g = Group(3);
        g[0].Comm.CloseEntry();
        g[0].Comm.Start();
        Frames();
        Assert.All(g[1..], c => Assert.True(c.Comm.IsStarted));
        g[2].Comm.Close();
        Frames(3);
        Assert.True(g[0].Wrap.HasError);
        Assert.Equal(1, g[0].Count(CommMessageId.Error));
        Assert.Equal(0, g[0].Count(CommMessageId.GuestLeft));
    }

    [Fact]
    public void AWatcherMayLeaveAfterTheStart()
    {
        var g = Group(2, 2);
        g[0].Comm.Start();
        Frames();
        g[2].Comm.Close();
        Frames();
        Assert.False(g[0].Wrap.HasError);
        Assert.Equal(4, g[3].Wrap.LocalSlot);
        Assert.Equal(g[0].Slots, g[1].Slots);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LosingTheHostIsAnErrorOnlyWhileSynchronised(bool synchronised)
    {
        var g = Group(3);
        if (synchronised) g[0].Wrap.StartSync();
        Frames();
        g[0].Net.Close();
        Frames(3);
        foreach (var c in g[1..])
        {
            Assert.Equal(1, c.Count(CommMessageId.Disconnected));
            Assert.True(c.Comm.IsDisconnected);
            Assert.False(c.Wrap.IsHost);
            Assert.Equal(-1, c.Wrap.LocalSlot);
            Assert.Equal(synchronised, c.Wrap.HasError);
            Assert.Equal(synchronised ? 1 : 0, c.Count(CommMessageId.Error));
        }
    }

    [Fact]
    public void AClosedWindowGetsNothingMore()
    {
        var g = Group(2);
        g[1].Messages.Clear();
        g[0].Wrap.SendStage(1);
        g[1].Answer = _ => g[1].Comm.WindowClosed(g[1]);
        g[0].Wrap.SendRule(1);
        Frames();
        Assert.Single(g[1].Messages);
        Assert.Equal(1, g[1].Game.Globals.Battle.I32(0x10));                          // still handled
    }

    [Fact]
    public void MalformedMessagesAreIgnored()
    {
        var g = Group(2);
        foreach (int id in new[] { 0x0006, 0x0712, 0x0713, 0x051A, 0x7F00, 0x7F55, 0x00FF })
            g[1].Net.SendReliable(1, [(byte)id, (byte)(id >> 8)]);
        g[1].Net.SendReliable(1, [5]);
        Frames();
        Assert.False(g[0].Wrap.HasError);
        Assert.Equal(2, g[0].Wrap.PlayerCount);
    }

    // ---- synchronised input ----

    [Fact]
    public void SyncStartsAndStopsOnEveryMachine()
    {
        var g = Group(2, 1);
        var log = new List<string>();
        for (int i = 0; i < g.Length; i++)
        {
            int n = i;
            g[i].Comm.SyncStarted += () => log.Add("start" + n);
            g[i].Comm.SyncStopped += () => log.Add("stop" + n);
        }
        g[1].Wrap.StartSync();                                                        // only slot 0 may
        Assert.Empty(log);
        g[0].Wrap.StartSync();
        Frames();
        Assert.Equal(["start0", "start1", "start2"], log.Order());
        Assert.All(g, c => Assert.Equal(CommSyncState.Waiting, c.Comm.Sync));
        g[1].Comm.SetSyncRunning();
        Assert.Equal(CommSyncState.Running, g[1].Comm.Sync);
        log.Clear();
        g[0].Wrap.StopSync();
        Frames();
        Assert.Equal(["stop0", "stop1", "stop2"], log.Order());
        Assert.All(g, c => Assert.False(c.Comm.IsSyncOn));
        g[1].Comm.SetSyncRunning();
        Assert.False(g[1].Comm.IsSyncOn);
    }

    // ---- small state ----

    [Fact]
    public void TheSlotQueueHoldsTwo()
    {
        var c = Add("A").Comm;
        c.ClearSlotQueue();
        Assert.Equal(-1, c.TakeQueuedSlot());
        c.QueueSlot(2);
        c.QueueSlot(2);
        Assert.True(c.HasQueuedSlot);
        Assert.Equal(2, c.TakeQueuedSlot());
        Assert.False(c.HasQueuedSlot);
    }

    [Fact]
    public void TheOrderIsDrawnOnceAndThenMovesOn()
    {
        var c = Add("A").Comm;
        c.Reshuffle();
        c.NextOrder();
        int[] order = [.. Enumerable.Range(0, 4).Select(c.Order)];
        Assert.Equal([0, 1, 2, 3], order.Order());
        c.NextOrder();
        Assert.Equal([order[1], order[2], order[3], order[0]], Enumerable.Range(0, 4).Select(c.Order));
    }

    // ---- the scene flow ----

    [Fact]
    public void TheBattleSetupKnowsTheSession()
    {
        var g = Group(2, 1);
        Assert.Equal([(true, false, false), (true, false, false), (true, false, true)],
            g.Select(c => BattleSetup.FromGlobals(c.Game, 6)).Select(s => (s.Net, s.WiFi, s.Watching)));
        var alone = BattleSetup.FromGlobals(new JusGame(new FakePlatform(), new TestExternals()), 6);
        Assert.Equal((false, false, false), (alone.Net, alone.WiFi, alone.Watching));
    }

    /// <summary>FUN_0207003C with the table 0x02092440: kind 0 = {0, 1, 0, 1}.</summary>
    [Fact]
    public void TheCommunicationMenuStartsTheBattleScenes()
    {
        var g = Group(2, 1);
        foreach (var c in g) c.Game.Director.Exits.Run(35, 2);
        Assert.Equal([4, 4, 0x24], g.Select(c => c.Game.Globals.Director.SceneId));
        Assert.Equal([6, 0xF, 0xF], g.Select(c => (int)c.Game.Globals.Director.Params[c.Game.Globals.Director.SceneId].Next));
        var h = g[0].Game.Globals.Director;
        Assert.Equal((0, 1, 0, 1), (h.Params[4].Arg, h.Params[6].Arg, h.Params[7].Arg, h.Params[13].Arg));
        Assert.Equal((7, 0xF, 0xC, 0xD, 4), ((int)h.Params[6].Next, (int)h.Params[7].Next, (int)h.Params[15].Next, (int)h.Params[12].Next, (int)h.Params[13].Next));
        Assert.Equal((2, 6), (h.Params[15].Arg, h.Params[12].Arg));
        Assert.Equal(0x24, g[2].Game.Globals.Director.Params[13].Next);
    }

    // ---- Wi-Fi ----

    /// <summary>Answers from a table and writes down every other call.</summary>
    public class WiFiProxy : DispatchProxy
    {
        public readonly Dictionary<string, Func<object?[], object?>> Answers = [];
        public readonly List<string> Calls = [];

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (Answers.TryGetValue(method!.Name, out var f)) return f(args!);
            if (method.ReturnType == typeof(void)) Calls.Add($"{method.Name}({string.Join(",", args!)})");
            return method.ReturnType == typeof(void) ? null : Activator.CreateInstance(method.ReturnType);
        }
    }

    private static (JusGame Game, WiFiProxy Proxy) WiFiGame()
    {
        var game = new JusGame(new FakePlatform(), new TestExternals());
        var wifi = DispatchProxy.Create<IWiFiGame, WiFiProxy>();
        game.Comm.WiFi = wifi;
        game.Comm.ResetWiFiFlags();
        return (game, (WiFiProxy)(object)wifi);
    }

    [Fact]
    public void AWiFiSessionGetsTheCalls()
    {
        var (game, p) = WiFiGame();
        var w = game.Comm.Wrappers;
        Assert.True(w.IsActive && w.IsWiFi);
        w.SendStage(3);
        Assert.Empty(p.Calls);                                                        // not the leader
        p.Answers["get_IsLeader"] = _ => true;
        w.SendStage(3);
        w.SendReady(1);
        Assert.Equal(["SendStage(3)", "SendReady(1)"], p.Calls);
        p.Answers["get_Mode"] = _ => 1;
        Assert.Equal(1, w.WiFiMode);
        p.Answers["get_HasError"] = _ => true;
        Assert.True(w.HasError);
        game.Comm.WiFiErrorsCount = false;                                            // FUN_0208C5D0
        Assert.False(w.HasError);
    }

    [Fact]
    public void TheBarrierHoldsEveryoneAtTheLatestFrame()
    {
        var (game, p) = WiFiGame();
        var w = game.Comm.Wrappers;
        int state = 0;
        bool frames = false, held = false, done = false;
        p.Answers["get_SyncState"] = _ => state;
        p.Answers["get_SyncFrame"] = _ => 40;
        p.Answers["get_BarrierFrame"] = _ => 43;
        p.Answers["get_BarrierFramesArrived"] = _ => frames;
        p.Answers["get_SyncHeld"] = _ => held;
        p.Answers["get_BarrierDone"] = _ => done;
        Assert.True(w.StepBarrier());
        w.BeginBarrier();
        Assert.False(w.StepBarrier());
        state = 5;
        Assert.False(w.StepBarrier());
        Assert.Equal(["HoldSync(True,-1)"], p.Calls);
        Assert.False(w.StepBarrier());
        frames = true;
        Assert.False(w.StepBarrier());
        held = true;
        Assert.False(w.StepBarrier());
        done = true;
        Assert.True(w.StepBarrier());
        Assert.Equal(["HoldSync(True,-1)", "BarrierSendFrame(41)", "HoldSync(True,43)", "BarrierSendDone()", "BarrierClear()", "HoldSync(False,-1)"], p.Calls);
        w.BeginBarrier();
        state = 0;
        p.Answers["get_IsClosed"] = _ => true;
        Assert.True(w.StepBarrier());                                                 // an error ends it
    }

    [Theory]
    [InlineData(false, "CountFriendBattle(1,True,2,0);CountFriendBattle(3,False,-1,0)")]
    [InlineData(true, "CountFriendBattle(3,True,1,0)")]
    public void FriendBattlesAreCounted(bool teams, string expected)
    {
        var (game, p) = WiFiGame();
        p.Answers["get_Mode"] = _ => 2;
        p.Answers["FriendOf"] = a => (int)a[0]! == 2 ? -1 : a[0];
        var b = game.Globals.Battle.Raw;
        b[4] = 4;
        b[0x2D] = teams ? (byte)1 : (byte)0;
        new byte[] { 0, 0, 1, 1 }.CopyTo(b, 0x2E);
        new byte[] { 0, 2, 5, 0xFF }.CopyTo(game.Globals.Stage.Raw, 0xA);
        new byte[] { 0, 0, 1, 1 }.CopyTo(game.Globals.Stage.Raw, 0xE);
        game.Comm.Wrappers.CountFriendBattles();
        Assert.Equal(expected.Split(';'), p.Calls);
    }
}
