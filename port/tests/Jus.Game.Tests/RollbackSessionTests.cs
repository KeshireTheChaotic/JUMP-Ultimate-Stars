using Jus.Game.Net;

namespace Jus.Game.Tests;

/// <summary>Datagrams between machines in one process, with delay, jitter, loss and duplicates from a fixed seed.</summary>
internal sealed class TestNetwork(int machines, int seed, int delay = 0, int jitter = 0, int lossPercent = 0)
{
    private readonly Random _random = new(seed);
    private readonly List<(int Due, int From, byte[] Data)>[] _queues = [.. Enumerable.Range(0, machines).Select(_ => new List<(int, int, byte[])>())];
    private int _now;
    public bool[] Cut { get; } = new bool[machines];

    public void NextTick() => _now++;
    public IRollbackLink Link(int self) => new End(this, self);

    private sealed class End(TestNetwork net, int self) : IRollbackLink
    {
        public void Send(int peer, ReadOnlySpan<byte> packet)
        {
            if (net.Cut[self] || net.Cut[peer]) return;
            int copies = net._random.Next(100) < net.Loss ? 0 : net.Loss > 0 && net._random.Next(50) == 0 ? 2 : 1;
            for (int i = 0; i < copies; i++)
                net._queues[peer].Add((net._now + net.DelayOf(), self, packet.ToArray()));
        }

        public bool TryReceive(out int peer, out ReadOnlySpan<byte> packet)
        {
            var q = net._queues[self];
            int i = q.FindIndex(p => p.Due <= net._now);
            if (i < 0) { peer = -1; packet = default; return false; }
            (_, peer, var data) = q[i];
            packet = data;
            q.RemoveAt(i);
            return true;
        }
    }

    private int Loss => lossPercent;
    private int DelayOf() => delay + (jitter > 0 ? _random.Next(jitter + 1) : 0);
}

/// <summary>A small simulation whose state depends on every input of every frame.</summary>
internal sealed class ToySimulation(int players, int length) : IRollbackSimulation
{
    private ulong _state = 1;
    private int _frame;
    private readonly Dictionary<int, (ulong, int)> _saved = [];
    public int MostSaved { get; private set; }
    public ulong Drift { get; set; }

    public bool Finished => _frame >= length;
    public ulong State => _state;

    public void Step(int frame, ReadOnlySpan<NetInput> inputs, bool replay)
    {
        Assert.Equal(_frame, frame);
        Assert.Equal(players, inputs.Length);
        foreach (var i in inputs) _state = (_state ^ (ulong)(i.Word | i.X << 16 | i.Y << 24)) * 0x100000001B3 + 1;
        _state += Drift;
        _frame++;
    }

    public void SaveState(int frame) { Assert.Equal(_frame, frame); _saved[frame] = (_state, _frame); MostSaved = Math.Max(MostSaved, _saved.Count); }
    public void LoadState(int frame) => (_state, _frame) = _saved[frame];
    public void DropState(int frame) => Assert.True(_saved.Remove(frame));
    public ulong Checksum() => _state;
}

public sealed class RollbackSessionTests
{
    private const int Length = 600;

    /// <summary>What player p presses on its n-th own frame: held for a while, as a person does.</summary>
    private static NetInput Press(int p, int n)
    {
        uint r = (uint)(n / (5 + p) * 7919 + p * 104729 + 17);
        r = (r ^ r >> 13) * 0x5BD1E995;
        return new NetInput((ushort)(r >> 7 & 0xF3FF), (byte)(r >> 3), (byte)(r >> 11));
    }

    private static (RollbackSession[] Sessions, ToySimulation[] Sims) Run(TestNetwork net, int players, int machines,
        RollbackOptions? options = null, int startSpread = 0, int limit = 6000, Action<int, RollbackSession[], ToySimulation[]>? each = null)
    {
        var sims = Enumerable.Range(0, machines).Select(_ => new ToySimulation(players, Length)).ToArray();
        var sessions = sims.Select((s, i) => new RollbackSession(s, net.Link(i), 0xC0DE, players, i, machines, options)).ToArray();
        var pressed = new int[machines];
        for (int t = 0; t < limit && !sessions.All(s => s.Finished || s.Error != RollbackError.None); t++)
        {
            net.NextTick();
            each?.Invoke(t, sessions, sims);
            for (int i = 0; i < machines; i++)
                if (t >= i * startSpread && sessions[i].Tick(Press(i, pressed[i]))) pressed[i]++;
        }
        return (sessions, sims);
    }

    private static ulong Expected(int players, int delay)
    {
        var s = new ToySimulation(players, Length);
        for (int f = 0; f < Length; f++)
            s.Step(f, [.. Enumerable.Range(0, players).Select(p => f < delay ? default : Press(p, f - delay))], false);
        return s.State;
    }

    [Theory]
    [InlineData(2, 2, 0, 0, 0)]
    [InlineData(2, 2, 3, 2, 0)]
    [InlineData(2, 2, 6, 4, 20)]
    [InlineData(3, 3, 4, 3, 10)]
    [InlineData(4, 4, 5, 5, 15)]
    [InlineData(2, 4, 4, 3, 10)]                  // two watchers
    [InlineData(4, 8, 2, 1, 5)]
    public void EveryMachineEndsInTheStateOfTheRealInputs(int players, int machines, int delay, int jitter, int loss)
    {
        var net = new TestNetwork(machines, seed: 5, delay, jitter, loss);
        var (sessions, sims) = Run(net, players, machines, startSpread: 7);
        Assert.All(sessions, s => Assert.Equal((RollbackError.None, true), (s.Error, s.Finished)));
        Assert.All(sims, s => Assert.Equal(Expected(players, 2), s.State));
        Assert.All(sessions, s => Assert.True(s.LastCheckedFrame > Length - 64));
        Assert.All(sims, s => Assert.True(s.MostSaved <= 11));
        Assert.All(sessions.Skip(players), s => Assert.Equal(0, s.Rollbacks));     // watchers run on real inputs only
        if (delay > 2) Assert.Contains(sessions, s => s.Rollbacks > 0);
    }

    [Fact]
    public void NothingIsSavedOrReplayedWhenInputsArriveWithinTheDelay()
    {
        var (sessions, sims) = Run(new TestNetwork(2, 1, delay: 1), 2, 2);
        Assert.All(sessions, s => Assert.True(s.Finished));
        Assert.All(sessions, s => Assert.Equal(0, s.Rollbacks));
        Assert.All(sims, s => Assert.InRange(s.MostSaved, 0, 1));
    }

    [Fact]
    public void WithoutPredictionItIsLockstep()
    {
        var (sessions, sims) = Run(new TestNetwork(2, 1, delay: 5), 2, 2, new RollbackOptions { MaxPrediction = 0 });
        Assert.All(sessions, s => Assert.Equal((true, 0), (s.Finished, s.Rollbacks)));
        Assert.All(sims, s => Assert.Equal(Expected(2, 2), s.State));
    }

    [Fact]
    public void ASilentPlayerEndsTheSessionWithTheOriginalsError9()
    {
        var net = new TestNetwork(2, 1, delay: 1);
        int cut = 0, last = 0;
        var (sessions, _) = Run(net, 2, 2, each: (t, s, _) =>
        {
            if (t == 100) { net.Cut[1] = true; cut = t; }
            last = t;                                                             // the run stops once both have failed
        });
        Assert.Equal((RollbackError.Stalled, 1), (sessions[0].Error, sessions[0].ErrorPeer));
        Assert.InRange(last - cut, 0xB4, 0xB4 + 16);                             // 0xB4 tries after the prediction ran out
    }

    [Fact]
    public void ASilentWatcherStopsNobody()
    {
        var net = new TestNetwork(3, 1, delay: 1);
        var (sessions, sims) = Run(net, 2, 3, each: (t, _, _) => net.Cut[2] |= t == 100);
        Assert.All(sessions.Take(2), s => Assert.True(s.Finished));
        Assert.All(sims.Take(2), s => Assert.Equal(Expected(2, 2), s.State));
    }

    [Fact]
    public void ALeavingPlayerIsReportedAtOnce()
    {
        var net = new TestNetwork(2, 1, delay: 1);
        var (sessions, _) = Run(net, 2, 2, limit: 120, each: (t, s, _) => { if (t == 100) { s[1].Leave(); net.Cut[1] = false; } });
        Assert.Equal((RollbackError.PeerLeft, 1), (sessions[0].Error, sessions[0].ErrorPeer));
    }

    [Fact]
    public void DifferentStatesAreFound()
    {
        var net = new TestNetwork(2, 1, delay: 3);
        var (sessions, _) = Run(net, 2, 2, each: (t, _, sims) => { if (t == 200) sims[1].Drift = 1; });
        Assert.Contains(sessions, s => s.Error == RollbackError.Desync);
    }

    [Fact]
    public void PacketsOfAnotherSessionAreIgnored()
    {
        var net = new TestNetwork(2, 1);
        var a = new RollbackSession(new ToySimulation(2, 10), net.Link(0), 1, 2, 0, 2, new RollbackOptions { StartLimit = 50 });
        var b = new RollbackSession(new ToySimulation(2, 10), net.Link(1), 2, 2, 1, 2, new RollbackOptions { StartLimit = 50 });
        for (int t = 0; t < 60; t++) { net.NextTick(); a.Tick(default); b.Tick(default); }
        Assert.Equal((RollbackError.NoStart, 0), (a.Error, a.Frame));
        Assert.Equal((RollbackError.NoStart, 0), (b.Error, b.Frame));
    }

    /// <summary>On Wi-Fi the others go on: the lost players press nothing after the last input anybody got from them, on all
    /// machines from the same frame on.</summary>
    [Theory]
    [InlineData(2, 2, 3, 2, 0, new[] { 1 })]
    [InlineData(3, 3, 3, 3, 10, new[] { 1 })]
    [InlineData(4, 4, 5, 5, 20, new[] { 0 })]
    [InlineData(4, 4, 4, 4, 15, new[] { 1, 3 })]
    [InlineData(3, 5, 4, 4, 15, new[] { 2, 4 })]
    public void TheOthersPlayOnWithoutLostMachines(int players, int machines, int delay, int jitter, int loss, int[] gone)
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            var net = new TestNetwork(machines, seed, delay, jitter, loss);
            var random = new Random(seed);
            // each goes at its own time, and each of the others notices at its own time, or only hears of it
            var goes = gone.Select((_, i) => 100 + 7 * seed + i * random.Next(12)).ToArray();
            var notices = gone.Select((_, i) => Enumerable.Range(0, machines).Select(m => goes[i] + 30 + random.Next(60)).ToArray()).ToArray();
            int[] stay = [.. Enumerable.Range(0, machines).Except(gone)];
            int deaf = stay.Length > 1 ? stay[^1] : -1;
            var (sessions, sims) = Run(net, players, machines, new() { PlayOnWithoutLost = true }, each: (t, s, _) =>
            {
                for (int i = 0; i < gone.Length; i++)
                {
                    if (t == goes[i]) { net.Cut[gone[i]] = true; s[gone[i]].Leave(); }
                    foreach (int m in stay) if (m != deaf && t == notices[i][m]) s[m].Lose(gone[i]);
                }
            }, limit: 5000);
            foreach (int m in stay)
            {
                Assert.Equal((RollbackError.None, true), (sessions[m].Error, sessions[m].Finished));
                Assert.Equal(gone.Sum(g => 1 << g), sessions[m].LostMachines);
                Assert.Equal(sims[stay[0]].State, sims[m].State);
            }
        }
    }

    [Fact]
    public void AMachineThatWasPutOutPlaysOnAlone()
    {
        var net = new TestNetwork(3, 5, 3, 2, 10);
        var (sessions, sims) = Run(net, 3, 3, new() { PlayOnWithoutLost = true }, each: (t, s, _) => { if (t == 200) s[0].Lose(2); });
        Assert.All(sessions, s => Assert.Equal((RollbackError.None, true), (s.Error, s.Finished)));
        Assert.Equal([0b100, 0b100, 0b011], sessions.Select(s => s.LostMachines));
        Assert.Equal(sims[0].State, sims[1].State);
    }

    [Fact]
    public void AMachineNobodyMissesIsGivenUpAfterTheOriginalsLimit()
    {
        var net = new TestNetwork(2, 5, 2);
        int stalled = 0;
        var (sessions, _) = Run(net, 2, 2, new() { PlayOnWithoutLost = true }, each: (t, s, _) =>
        {
            if (t == 100) net.Cut[1] = true;
            if (t > 100 && s[0].LostMachines == 0) stalled++;
        });
        Assert.InRange(stalled, 0x4B0, 0x4B0 + 40);
        Assert.True(sessions[0].Finished);
    }
}
