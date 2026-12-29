using System.Diagnostics;
using System.Net;
using System.Text;
using Jus.Game.Assets;
using Jus.Game.Net;
using Jus.Game.Net.Comm;
using Jus.Game.Net.Wfc;
using Jus.Game.Scenes.Ov06;
using Jus.Net.Tests;
using Jus.Net.Wfc;

namespace Jus.Game.Tests;

/// <summary>The game's Wi-Fi session (WiFiGame.cpp) on the port's client, over loopback sockets against
/// <see cref="TestWfcServer"/>. The client's clock runs faster than the real one.</summary>
public sealed class WiFiGameTests : IDisposable
{
    private const int Speed = 4;
    internal static readonly WiFiTables Names = new(new(0x2A2F, TestWfcServer.Game, TestWfcServer.Key, "AJUJ"),
        "test_ver", "ver.1", "%s = '%s'", Encoding.Unicode.GetBytes("Somebody\0\0"), Encoding.ASCII.GetBytes("Somebody\0"));

    private readonly TestWfcServer _server = new();
    private readonly List<Player> _all = [];

    public void Dispose()
    {
        foreach (var p in _all) (p.Game.Comm.WiFi as IDisposable)?.Dispose();
        _server.Dispose();
    }

    private sealed class Player : ICommWindow, IWiFiWindow
    {
        public readonly byte[] Card = new byte[0x10000];
        public readonly FakePlatformWithSave Platform;
        public readonly JusGame Game;
        public readonly WiFiGame WiFi;
        public readonly List<int> Windows = [];
        public readonly List<(int Id, int Number)> Shown = [];
        public readonly List<CommMessage> Messages = [];
        public bool Yes { get; set; } = true;
        public bool Frozen;
        private int _open;
        private bool _stays;

        public Player(TestWfcServer server, string name)
        {
            Platform = new(new BytesSave(Card));
            Game = new JusGame(Platform, new TestExternals());
            Encoding.Unicode.GetBytes(name).CopyTo(Save, 0xAB8);
            WiFi = Open(server.Settings);
        }

        public byte[] Save => Game.Globals.Save.Image.Data;
        public byte[] Setup => Game.Globals.Battle.Raw;
        public CommWrappers Wrap => Game.Comm.Wrappers;
        public CommSession Comm => Game.Comm;
        public string Name(int slot) => WiFiGame.TextOf(Game.Globals.PlayerRecords.Of(slot)[..0x14]);
        public int Players => BitConverter.ToInt32(Setup, 4);
        public int Slot => BitConverter.ToInt32(Setup, 8);

        public WiFiGame Open(WfcServer settings)
        {
            var wifi = new WiFiGame(Game, new WfcService(settings, () => Environment.TickCount64 * Speed, IPAddress.Loopback), Names);
            Game.Comm.WiFi = wifi;
            wifi.SetWindow(this);
            wifi.Window.Attach(this, 1, true);
            return wifi;
        }

        public void Frame()
        {
            if (Frozen) return;
            if (_open > 0 && !_stays) _open--;                                        // a window stays for a few frames
            Comm.Update();
        }

        public void OnCommMessage(CommMessage message) => Messages.Add(message);
        public int Count(CommCode code, int value) => Messages.Count(m => m.Id == CommMessageId.Data && m.Code == (int)code && m.Value == value);

        void IWiFiWindow.Show(int id, int number)
        {
            Assert.True(_open == 0, $"window {id:X} over {Windows.LastOrDefault():X}");
            Windows.Add(id);
            Shown.Add((id, number));
            _open = 3;
            _stays = id is 0x10 or 0x2C or 0x2F;
        }

        void IWiFiWindow.RequestClose() => _stays = false;
        bool IWiFiWindow.Closed => _open == 0;
        bool IWiFiWindow.Open => _open > 0;
        void IWiFiWindow.ShowBusy() { }

        public override string ToString() => $"{Name(0)}: {WiFi.Stage} slot {WiFi.LocalSlot} members {WiFi.MemberMask:X} coming {WiFi.Own.GuestsComing} error {WiFi.Error} windows {string.Join(',', Windows.Select(w => w.ToString("X")))} messages {string.Join(' ', Messages)} log {string.Join(" / ", Platform.Logs.TakeLast(12))}";
    }

    private Player Add(string name)
    {
        var p = new Player(_server, name);
        _all.Add(p);
        return p;
    }

    private void Until(Func<bool> done, string what, int ms = 20000) => Until(done, () => what, ms);

    private void Until(Func<bool> done, Func<string> what, int ms)
    {
        for (var t = Stopwatch.StartNew(); !done(); Thread.Sleep(1))
        {
            foreach (var p in _all) p.Frame();
            if (t.ElapsedMilliseconds < ms) continue;
            lock (_server.Errors) Assert.Fail($"timed out: {what()}\n{string.Join("\n", _server.Errors)}\n{string.Join("\n", _all)}");
        }
        lock (_server.Errors) Assert.Empty(_server.Errors);
    }

    private void Run(int frames)
    {
        while (frames-- > 0)
        {
            foreach (var p in _all) p.Frame();
            Thread.Sleep(1);
        }
    }

    private Player[] Online(params string[] names)
    {
        var all = names.Select(Add).ToArray();
        Until(() => all.All(p => p.WiFi.Stage == WiFiStage.Idle), "login");
        return all;
    }

    private Player[] Strangers(params string[] names)
    {
        var all = Online(names);
        foreach (var p in all) (p.WiFi.GroupSize, p.WiFi.Request) = (names.Length, 1);
        Until(() => all.All(p => p.WiFi.Stage == WiFiStage.Group), "a group of strangers", 40000);
        return [.. all.OrderBy(p => p.WiFi.LocalSlot)];
    }

    /// <summary>The first is the host; the others join one after the other.</summary>
    private Player[] Friends(params string[] names)
    {
        var all = Online(names);
        foreach (var g in all[1..])
        {
            Assert.Equal(WiFiFriendResult.Added, WiFiGame.AddFriendCode(g.Game, WiFiGame.OwnCode(all[0].Game)));
            Assert.Equal(WiFiFriendResult.Added, WiFiGame.AddFriendCode(all[0].Game, WiFiGame.OwnCode(g.Game)));
        }
        foreach (var p in all) p.WiFi.RefreshFriends = true;
        Until(() => all.All(p => !p.WiFi.RefreshFriends && p.WiFi.Stage == WiFiStage.Idle)
            && all[1..].All(g => new WfcFriendData(g.Save.AsMemory(0x40, 12)).IsMutual), "friends");
        (all[0].WiFi.GroupSize, all[0].WiFi.Request) = (4, 3);
        foreach (var g in all[1..])
        {
            (g.WiFi.GroupSize, g.WiFi.Request) = (4, 4);
            Until(() => g.WiFi.IsScanning && g.WiFi.FriendGroups[0].Friend == 0, "the host's group on the list");
            g.WiFi.FriendToJoin = 0;
            Until(() => g.WiFi.Stage == WiFiStage.Group && all[0].WiFi.Own.GuestsComing == 0, "joining");
        }
        Until(() => all.All(p => p.Players == names.Length && p.Name(names.Length - 1).Length > 0), "everybody's data");
        return all;
    }

    [Fact]
    public void TheFirstConnectionMakesAndSavesAnAccount()
    {
        var p = Add("Goku");
        Assert.Equal(0ul, WiFiGame.OwnCode(p.Game));
        Until(() => p.WiFi.Window.IsDecided, "connection");
        Assert.True(p.WiFi.Window.IsConnected);
        Assert.Equal([0x27, 0x2C, 0x10, 0x28], p.Windows);
        var icon = p.Comm.Wrappers.Antenna;
        icon.Update();
        Assert.True(icon is { Shown: true, IsWiFi: true, Level: 3 });
        Assert.NotEqual(0ul, WiFiGame.OwnCode(p.Game));
        Assert.False(p.WiFi.NeedsSave);
        Assert.Equal("JSSG"u8.ToArray(), p.Card[..4]);
        Assert.Equal(p.Save[..0x40], p.Card[8..0x48]);

        // the next time it is a plain question, and leaving asks too
        p.Windows.Clear();
        p.WiFi.AskToLeave();
        Until(() => p.WiFi.IsOver, "leaving");
        Assert.Equal([0x2E, 0x2F, 0x30], p.Windows);
        Assert.False(icon.Shown);                                                     // FUN_021669E8
        Assert.Null(p.Comm.WiFi);
        p.Windows.Clear();
        ulong code = WiFiGame.OwnCode(p.Game);
        var again = p.Open(_server.Settings);
        Until(() => again.Window.IsDecided, "the second connection");
        Assert.Equal([0x26, 0x2C], p.Windows);
        Assert.Equal(code, WiFiGame.OwnCode(p.Game));
    }

    [Fact]
    public void NobodyIsConnectedAgainstTheirWill()
    {
        var p = Add("Goku");
        p.Yes = false;
        Until(() => p.WiFi.IsOver, "giving up");
        Assert.True(p.WiFi.Window.GivenUp);
        Assert.Equal([0x27], p.Windows);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public void AnErrorIsExplainedAndEndsTheSession()
    {
        var p = Add("Goku");
        p.WiFi.End();
        p.Windows.Clear();
        var wifi = p.Open(_server.Settings with { AccountPort = 1 });
        Until(() => wifi.IsOver, "the error");
        Assert.Equal([0x27, 0x2C, 0x15], p.Windows);                                  // 20100: the server cannot be reached
        Assert.Equal((0x15, 20100), p.Shown[^1]);
        Assert.False(wifi.Window.IsConnected);
        Assert.True(wifi.Window.HasError);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void StrangersMeetAndShareTheSetup(int n)
    {
        var all = Strangers([.. Enumerable.Range(1, n).Select(i => "Player" + i)]);
        Until(() => all.All(p => p.Players == n), "the setup");
        for (int slot = 0; slot < n; slot++)
        {
            Assert.Equal((slot, 1, n), (all[slot].Slot, all[slot].WiFi.Mode, all[slot].WiFi.MemberCount));
            for (int other = 0; other < n; other++) Assert.Equal(WiFiGame.TextOf(all[slot].Save.AsSpan(0xAB8, 0x14)), all[other].Name(slot));
        }
        Assert.True(all[0].WiFi.IsLeader);
        Assert.False(all[1].WiFi.IsLeader);

        // the messages of the menus, through the same functions as for wireless play
        all[0].Wrap.SendStage(0x21);
        all[0].Wrap.SendRule(3);
        all[0].Wrap.SendSeed(0x1234567);
        byte[] deck = [.. Enumerable.Range(1, 0x5C).Select(i => (byte)i)];
        all[1].WiFi.SendDeck(deck, 1);
        byte[] record = all[1].Save[0xAB8..(0xAB8 + 0x4C)];
        record.AsSpan(0x14).Fill(7);
        all[1].WiFi.SendRecord(record, 1);
        foreach (var p in all) p.WiFi.SendReady(p.WiFi.LocalSlot);
        all[0].WiFi.SendProceed();
        Until(() => all.All(p => p.Comm.MayProceed && Enumerable.Range(0, n).All(p.Comm.IsReady) && p.Count(CommCode.RecordDone, 1) == 1), "the messages");
        foreach (var p in all)
        {
            Assert.Equal((0x21, 3), (BitConverter.ToInt32(p.Setup, 0xC), BitConverter.ToInt32(p.Setup, 0x10)));
            Assert.Equal(0x1234567u, p.WiFi.Seed);
            Assert.Equal(deck, BattleDeckCopies.Of(p.Game.Globals)[1]);
            var r = p.Game.Globals.PlayerRecords.Of(1);
            Assert.True(r.Slice(0x14, 0x20).IndexOfAnyExcept((byte)0) < 0);           // strangers do not see the comment
            Assert.Equal(new byte[] { 7, 7, 7, 7 }, r.Slice(0x3C, 4).ToArray());
            Assert.True(r.Slice(0x40, 12).IndexOfAnyExcept((byte)0) < 0);
        }

        // one leaves: a group of strangers ends for everybody
        all[^1].WiFi.LeaveStrangers();
        all[^1].WiFi.LeaveGroup();
        Until(() => all.All(p => p.WiFi.Stage == WiFiStage.Idle), "the end");
        Assert.All(all, p => Assert.Contains(p.Messages, m => m.Id == CommMessageId.Disconnected));
    }

    [Fact]
    public void FriendsJoinAHostAndLeave()
    {
        var all = Friends("Luffy", "Zoro", "Nami");
        var (host, a, b) = (all[0], all[1], all[2]);
        Assert.All(all, p => Assert.Equal(["Luffy", "Zoro", "Nami", ""], Enumerable.Range(0, 4).Select(p.Name)));
        Assert.Equal([0, 1, 2], all.Select(p => p.Slot));
        Assert.Equal(2, host.WiFi.Own.GuestCount);
        Assert.Equal(2, a.WiFi.Mode);
        Assert.True(host.WiFi.MatchingFlag);

        // the friend's record carries the name instead of the code, and a battle with them counts
        host.WiFi.DateFriend(1);
        Assert.Equal(0, host.WiFi.FriendOf(1));
        Assert.Equal(-1, a.WiFi.FriendOf(2));                                         // the guests do not know each other
        Assert.Equal("Zoro", WiFiGame.TextOf(host.WiFi.FriendRecord(0)[..0x14]));
        Assert.Equal(DateTime.Now.Day, host.WiFi.FriendRecord(0)[0x16]);
        host.WiFi.CountFriendBattle(0, true, 0, 0);
        Assert.Equal((1, 1), (host.WiFi.FriendRecord(0)[0x1C], host.WiFi.FriendRecord(0)[0x1E]));

        // one guest leaves, the group stays and the slots move up
        a.WiFi.LeaveAsGuest();
        Until(() => a.WiFi.Stage == WiFiStage.Idle && host.WiFi.MemberCount == 2 && b.Slot == 1, "a guest leaving");
        Assert.Equal((1, 2), (host.WiFi.Own.GuestCount, host.Players));
        Assert.Equal("Nami", host.Name(1));
        Assert.Equal((WiFiStage.Group, WiFiStage.Group), (host.WiFi.Stage, b.WiFi.Stage));

        // it can come back; without the host the group is over
        a.WiFi.Request = 4;
        Until(() => a.WiFi.IsScanning && a.WiFi.FriendGroups[0] is { Friend: 0, Members: 1, Open: true }, "the group on the list");
        a.WiFi.FriendToJoin = 0;
        Until(() => a.WiFi.Stage == WiFiStage.Group && all.All(p => p.Players == 3), "coming back");
        Assert.Equal(2, a.Slot);
        host.WiFi.LeaveAsHost();
        Until(() => all.All(p => p.WiFi.Stage == WiFiStage.Idle), "the host leaving");
    }

    [Fact]
    public void TheHostNoticesASilentGuestAndStartsWithoutThem()
    {
        var all = Friends("Luffy", "Zoro", "Nami");
        all[1].Frozen = true;
        Until(() => all[0].WiFi.MemberCount == 2 && all[2].WiFi.MemberCount == 2 && all[2].Slot == 1, "silence");
        Assert.False(all[0].WiFi.IsClosed);
        Assert.Equal(["Luffy", "Nami"], new[] { all[2].Name(0), all[2].Name(1) });
    }

    [Fact]
    public void TheBarrierBringsAllToTheLatestFrame()
    {
        var all = Friends("Luffy", "Zoro", "Nami");
        all[0].WiFi.StartSync();
        Until(() => all.All(p => p.WiFi.SyncState == 5), "the exchange");
        for (int i = 0; i < 12; i++) all[1].Frame();                                  // one is ahead
        foreach (var p in all) p.Wrap.BeginBarrier();
        var done = new bool[all.Length];
        int ahead = all.Max(p => p.WiFi.SyncFrame);
        Until(() =>
        {
            for (int i = 0; i < all.Length; i++) done[i] = done[i] || all[i].Wrap.StepBarrier();
            return done.All(d => d);
        }, "the barrier");
        Assert.All(all, p => Assert.True(p.WiFi.SyncFrame >= ahead));
        all[0].WiFi.StopSync();
        Until(() => all.All(p => p.WiFi.SyncState == 0), "the end of the exchange");
    }

    [Fact]
    public void ALostMachineDoesNotEndABattle()
    {
        var all = Friends("Luffy", "Zoro", "Nami");
        all[0].WiFi.StartSync();
        Until(() => all.All(p => p.WiFi.SyncState == 5), "the exchange");
        int left = 0b111 & ~(1 << all[0].WiFi.AidOfSlot(1));
        all[1].Frozen = true;
        Until(() => all[0].WiFi.MemberMask == left && all[2].WiFi.MemberMask == left, "silence");
        Run(20);
        Assert.Contains(all[0].Messages, m => m.Code == (int)CommCode.SlotLeft && m.Value == 1);
        Assert.Equal((WiFiStage.Group, WiFiStage.Group), (all[0].WiFi.Stage, all[2].WiFi.Stage));
        Assert.Equal((5, 5), (all[0].WiFi.SyncState, all[2].WiFi.SyncState));
    }

    /// <summary>A real battle between strangers: one of them falls silent, and the others play on in the same state.</summary>
    [Fact]
    public void StrangersPlayOnWithoutALostOne()
    {
        var all = Strangers("Luffy", "Zoro", "Nami");
        Until(() => all.All(p => p.Players == 3), "the setup");
        all[0].Wrap.SendSeed(0xABCD1234);
        all[0].Wrap.StartSync();
        Until(() => all.All(p => p.WiFi.SyncState == 5 && p.WiFi.Seed == 0xABCD1234), "the start");
        string[] decks = ["deck/jadv/001.bin", "deck/jadv/002.bin", "deck/jadv/008.bin"];
        var battles = all.Select(p =>
        {
            BitConverter.TryWriteBytes(p.Setup.AsSpan(0x1C), 240);
            for (int i = 0; i < 3; i++) BattleDeckCopies.Of(p.Game.Globals)[i] = BattleTests.CpuDeckStatic(decks[i]);
            return new NetBattle(p.Game, BattleSetup.FromGlobals(p.Game, 7), new Ov06JusTablesStageTable(p.Game.Tables!));
        }).ToArray();
        var left = new[] { 0, 2 };
        int n = 0;
        string state = "";
        Until(() =>
        {
            n++;
            all[1].Frozen = battles[1].Session!.Frame >= 120;
            for (int i = 0; i < 3; i++)
            {
                if (all[i].Frozen) continue;
                all[i].Platform.Input = InputState.Next(all[i].Platform.Input, ((n / 25 + i) % 3) switch { 0 => PadButtons.Right, 1 => PadButtons.Y, _ => PadButtons.Left }, false, 0, 0);
                battles[i].Update();
            }
            state = string.Join(" | ", battles.Select(b => $"frame {b.Session!.Frame} {b.Session.Error} lost {b.Session.LostMachines} rollbacks {b.Session.Rollbacks}/{b.Session.ReplayedFrames} ended {b.Scene.Finished}"));
            return left.All(i => battles[i].Session!.LastCheckedFrame >= 320);
        }, () => "the battle: " + state, 60000);
        Assert.All(left, i => Assert.Equal((RollbackError.None, 0b010, false), (battles[i].Session!.Error, battles[i].Session!.LostMachines, all[i].Wrap.HasError)));
        foreach (var b in battles) b.Dispose();
    }

    [Fact]
    public void FriendCodesAreChecked()
    {
        var all = Online("Luffy", "Zoro");
        var (a, b) = (all[0].Game, all[1].Game);
        ulong code = WiFiGame.OwnCode(b);
        Assert.Equal(WiFiFriendResult.OwnCode, WiFiGame.AddFriendCode(a, WiFiGame.OwnCode(a)));
        Assert.Equal(WiFiFriendResult.Invalid, WiFiGame.AddFriendCode(a, code ^ 1ul << 33));
        Assert.Equal(WiFiFriendResult.Added, WiFiGame.AddFriendCode(a, code));
        Assert.Equal(WiFiFriendResult.AlreadyThere, WiFiGame.AddFriendCode(a, code));
        Assert.True(all[0].WiFi.TakeNeedsSave());
        Assert.False(all[0].WiFi.TakeNeedsSave());
        Assert.Equal(0xFF, all[0].WiFi.FriendRecord(0)[0x15]);
        Assert.Equal(WiFiGame.CodeText(code), all[0].WiFi.FriendRecord(0)[..12].ToArray());

        // a record with the other's data belongs to the same friend
        byte[] record = new byte[0x4C];
        WiFiGame.ExportOwn(b, record.AsSpan(0x40));
        Encoding.Unicode.GetBytes("Zoro").CopyTo(record, 0);
        Assert.True(WiFiGame.HasFriendData(record));
        Assert.True(WiFiGame.IsOnList(a, record));
        Assert.Equal(WiFiFriendResult.AlreadyThere, WiFiGame.AddFriend(a, new(record.AsMemory(0x40)), record));
        Assert.Equal(WiFiFriendResult.Added, WiFiGame.MeetFriend(a, new(record.AsMemory(0x40)), record));
        Assert.Equal("Zoro", WiFiGame.TextOf(all[0].WiFi.FriendRecord(0)[..0x14]));

        for (int i = 1; i < WiFiGame.FriendCount; i++) new WfcFriendData(all[0].Save.AsMemory(0x40 + i * 12, 12)).SetProfileId(900000 + i, false);
        new WfcFriendData(all[0].Save.AsMemory(0x40, 12)).SetProfileId(900000, false);
        Assert.Equal(WiFiFriendResult.ListFull, WiFiGame.AddFriendCode(a, code));
        all[0].WiFi.DeleteFriend(3);
        Assert.Equal(WiFiFriendResult.Added, WiFiGame.AddFriendCode(a, code));
        Assert.Equal(0xFF, all[0].WiFi.FriendRecord(3)[0x15]);
    }

    [Theory]
    [InlineData("123456789012", 123456789012ul)]
    [InlineData("42", 42ul)]
    [InlineData("12a", 0ul)]
    [InlineData("", 0ul)]
    public void CodesAreReadFromBothKindsOfDigits(string text, ulong code)
    {
        Assert.Equal(code, WiFiGame.ParseCode(Encoding.ASCII.GetBytes(text)));
        byte[] wide = [.. text.SelectMany(c => c is >= '0' and <= '9' ? new byte[] { 0x82, (byte)(0x4F + c - '0') } : [0x82, 0x81])];
        Assert.Equal(code, WiFiGame.ParseCode(wide));
        Assert.Equal(code, WiFiGame.ParseCode([.. wide, 0, 0]));
    }
}
