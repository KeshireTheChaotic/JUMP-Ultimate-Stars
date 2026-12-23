using System.Diagnostics;
using Jus.Game.Assets;
using Jus.Game.Net;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>The battle scene of a group, from the session layer down: slots, seed, inputs, end and errors.</summary>
public sealed class NetBattleTests
{
    private static readonly string[] Decks = ["deck/jadv/001.bin", "deck/jadv/002.bin", "deck/jadv/008.bin", "deck/jadv/010.bin"];

    private sealed class Console : ICommWindow
    {
        public readonly FakePlatform Platform = new();
        public readonly JusGame Game;
        public NetBattle? Battle;
        public Console(ICommNetwork network)
        {
            Game = new JusGame(Platform, new TestExternals());
            Game.Comm.Network = network;
            Assert.True(Game.Comm.Wrappers.Open());
        }
        public CommSession Comm => Game.Comm;
        public void OnCommMessage(CommMessage message) { }

        public void Start(int players, int time)
        {
            var b = Game.Globals.Battle.Raw;
            BitConverter.TryWriteBytes(b, players);                                   // 0x020AFE90
            BitConverter.TryWriteBytes(b.AsSpan(4), players);
            BitConverter.TryWriteBytes(b.AsSpan(8), Comm.LocalSlot);
            BitConverter.TryWriteBytes(b.AsSpan(0x1C), time);
            for (int i = 0; i < players; i++) BattleDeckCopies.Of(Game.Globals)[i] = BattleTests.CpuDeckStatic(Decks[i]);
            Game.BattleRandom.Next();                                                 // the scenes before may draw differently
            Battle = new NetBattle(Game, BattleSetup.FromGlobals(Game, 6), new Ov06JusTablesStageTable(Game.Tables!));
        }
    }

    private static Console[] Group(int players, int watchers, int time)
    {
        var hub = new FakeCommHub();
        return Group(hub.Machine, players, watchers, time);
    }

    /// <summary>Frames until the condition holds; a real network needs real time.</summary>
    private static void Until(List<Console> all, Func<bool> done)
    {
        for (var clock = Stopwatch.StartNew(); !done(); Thread.Sleep(1))
        {
            Assert.True(clock.ElapsedMilliseconds < 10000);
            foreach (var c in all) c.Comm.Update();
        }
    }

    private static Console[] Group(Func<ICommNetwork> network, int players, int watchers, int time, int kind = 1)
    {
        var all = new List<Console> { new(network()) };
        all[0].Comm.Host(all[0], kind);
        for (int i = 1; i < players + watchers; i++)
        {
            var c = new Console(network());
            all.Add(c);
            c.Comm.Search(c, kind);
            Until(all, () => c.Comm.Partners.Count > 0);
            Assert.True(c.Comm.Join(Assert.Single(c.Comm.Partners), i >= players));
            Until(all, () => all.All(m => m.Comm.MemberCount == all.Count && m.Comm.LocalSlot >= 0));
        }
        all[0].Comm.Wrappers.SendSeed(0xABCD1234);
        all[0].Comm.Start();
        all[0].Comm.Wrappers.StartSync();
        Until(all, () => all.All(c => c.Comm.Sync == CommSyncState.Waiting));
        Assert.All(all, c => Assert.Equal((0xABCD1234u, CommSyncState.Waiting), (c.Comm.Seed, c.Comm.Sync)));
        foreach (var c in all) c.Start(players, time);
        return [.. all];
    }

    private static void Frame(Console[] all, int t)
    {
        for (int i = 0; i < all.Length; i++)
        {
            var c = all[i];
            var pad = ((t / 25 + i) % 4) switch { 0 => PadButtons.Right, 1 => PadButtons.Left | PadButtons.B, 2 => PadButtons.Y, _ => PadButtons.Up };
            if (t % 5 > 2) pad &= ~(PadButtons.B | PadButtons.Y);
            c.Platform.Input = InputState.Next(c.Platform.Input, pad, false, 0, 0);
            c.Comm.Update();
            if (t >= 7 * i) c.Battle!.Update();                                       // nobody is ready at the same time
        }
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    public void AGroupPlaysABattleToItsEnd(int players, int watchers)
    {
        var all = Group(players, watchers, time: 600);
        Assert.All(all, c => Assert.NotSame(c.Platform, c.Game.Platform));
        for (int t = 0; t < 3000 && !all.All(c => c.Battle!.Finished); t++) Frame(all, t);
        Assert.All(all, c => Assert.True(c.Battle!.Finished, $"{c.Battle.Session!.Error} {c.Battle.Session.Frame}"));
        Assert.All(all, c => Assert.Equal((RollbackError.None, CommSyncState.Running, false), (c.Battle!.Session!.Error, c.Comm.Sync, c.Comm.Wrappers.HasError)));
        Assert.Single(all.Select(c => (c.Battle!.Session!.Frame, c.Battle.Scene.SyncHash(), c.Game.Globals.Director.ExitCode)).Distinct());
        Assert.True(all[0].Battle!.Session!.Frame > 600);
        Assert.Equal(watchers > 0, all[^1].Battle!.Session!.Watching);
        Assert.All(all, c => Assert.Same(c.Platform, c.Game.Platform));               // its own platform object again

        all[0].Comm.Wrappers.StopSync();                                              // Result_Add
        for (int i = 0; i < 4; i++) foreach (var c in all) c.Comm.Update();
        Assert.All(all, c => Assert.Equal(CommSyncState.Off, c.Comm.Sync));
    }

    /// <summary>The same over real sockets on this computer.</summary>
    [Fact]
    public void AGroupPlaysABattleOverTheLocalNetwork()
    {
        var networks = new List<Jus.Net.LanNetwork>();
        try
        {
            var all = Group(() => { networks.Add(new(loopbackOnly: true)); return networks[^1]; }, 2, 1, time: 600,
                kind: 0x20 + Environment.ProcessId % 0x40);                          // not the hosts of another test run
            for (int t = 0; t < 3000 && !all.All(c => c.Battle!.Finished); t++) { Frame(all, t); Thread.Sleep(1); }
            Assert.All(all, c => Assert.True(c.Battle!.Finished, $"{c.Battle.Session!.Error} {c.Battle.Session.Frame}"));
            Assert.All(all, c => Assert.Equal(RollbackError.None, c.Battle!.Session!.Error));
            Assert.Single(all.Select(c => (c.Battle!.Session!.Frame, c.Battle.Scene.SyncHash(), c.Game.Globals.Director.ExitCode)).Distinct());
        }
        finally { foreach (var n in networks) n.Dispose(); }
    }

    [Theory]
    [InlineData(0)]                                                                   // the host leaves
    [InlineData(1)]                                                                   // a guest leaves
    public void TheBattleEndsWhenAPlayerLeaves(int who)
    {
        var all = Group(3, 0, time: 3600);
        int t = 0;
        for (; t < 300; t++) Frame(all, t);
        Assert.All(all, c => Assert.True(c.Battle!.Session!.Running));
        all[who].Comm.Network!.Close();
        Console[] rest = [.. all.Where((_, i) => i != who)];
        for (; t < 1500 && !rest.All(c => c.Battle!.Finished); t++) Frame(rest, t);
        Assert.All(rest, c => Assert.True(c.Battle!.Finished));
        Assert.All(rest, c => Assert.Equal(1, c.Game.Globals.Director.ExitCode));
        Assert.All(rest, c => Assert.True(c.Comm.Wrappers.IsActive && c.Comm.Wrappers.HasError)); // the director goes to scene 42
        Assert.All(rest, c => Assert.Same(c.Platform, c.Game.Platform));
    }

    [Fact]
    public void ASoftResetInANetworkBattleGivesThePlatformBack()
    {
        var all = Group(2, 0, time: 3600);
        for (int t = 0; t < 40; t++) Frame(all, t);
        all[0].Battle!.Dispose();
        all[0].Battle!.Dispose();
        Assert.Same(all[0].Platform, all[0].Game.Platform);
    }
}
