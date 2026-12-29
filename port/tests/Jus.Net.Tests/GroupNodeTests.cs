using Jus.Game.Net;
using Jus.Net;

namespace Jus.Net.Tests;

public class GroupNodeTests
{
    private sealed class Machine(TestWire wire, uint address)
    {
        public readonly TestWire.Port Port = wire.Open(address, 5000);
        public GroupNode Node = null!;
        public readonly List<CommEvent> Events = [];
        public readonly List<(int From, byte[] Data)> Datagrams = [];

        public Machine Start() { Node = new GroupNode(Port, () => wire.Now); return this; }

        public void Tick()
        {
            while (Port.TryReceive(out var from, out var p)) Node.Handle(from, p);
            Node.Poll();
            while (Node.TryTake(out var e)) Events.Add(e);
            while (Node.TryReceive(out int a, out var d)) Datagrams.Add((a, d.ToArray()));
        }

        public byte[][] DataFrom(int aid) => [.. Events.Where(e => e.Kind == CommEventKind.Data && e.Aid == aid).Select(e => e.Data)];
    }

    private static Machine[] Open(TestWire wire, int count) =>
        [.. Enumerable.Range(0, count).Select(i => new Machine(wire, 0x0A000001u + (uint)i).Start())];

    private static void Run(TestWire wire, Machine[] machines, int ms, Func<bool>? until = null)
    {
        for (int t = 0; t < ms && until?.Invoke() != true; t += 16)
        {
            foreach (var m in machines) m.Tick();
            wire.Advance(16);
        }
        if (until is not null) Assert.True(until(), $"not reached within {ms} ms");
    }

    private static void JoinAll(TestWire wire, Machine[] m, int max = 8)
    {
        m[0].Node.Host(max);
        foreach (var x in m[1..])
        {
            x.Node.Join(m[0].Port.Local);
            Run(wire, m, 9000, () => x.Node.State == CommNetState.Joined);            // one after the other: aids in order
        }
        int all = (1 << m.Length) - 1;
        Run(wire, m, 9000, () => m.All(x => x.Node.Members == all));
    }

    [Fact]
    public void TheLinkLevelFallsWhileTheOtherIsSilent()
    {
        var wire = new TestWire(1, 0, 5, 5);
        var m = Open(wire, 3);
        Assert.Equal(0, m[0].Node.LinkLevel);
        m[0].Node.Host(8);
        Assert.Equal(0, m[0].Node.LinkLevel);                                         // nobody there yet
        JoinAll(wire, m);
        Run(wire, m, 3000);
        Assert.All(m, x => Assert.Equal(3, x.Node.LinkLevel));
        var levels = new List<int>();
        Run(wire, m[..2], 7000, () => { levels.Add(m[0].Node.LinkLevel); return levels[^1] == 0; }); // machine 2 says nothing more
        Assert.Equal([3, 2, 1, 0], levels.Distinct());
        Assert.Equal(3, m[1].Node.LinkLevel);                                         // it hears the host
    }

    [Theory]
    [InlineData(2, 0.0)]
    [InlineData(4, 0.0)]
    [InlineData(8, 0.0)]
    [InlineData(4, 0.25)]
    public void EveryMachineLearnsWhoIsInTheGroup(int count, double loss)
    {
        var wire = new TestWire(count, loss, 30, 40);
        var m = Open(wire, count);
        JoinAll(wire, m);
        for (int i = 0; i < count; i++)
        {
            Assert.Equal(i, m[i].Node.Self);
            Assert.Equal(m[0].Node.GroupId, m[i].Node.GroupId);
            var joined = m[i].Events.Where(e => e.Kind == CommEventKind.Joined).Select(e => e.Aid).ToArray();
            Assert.Equal(Enumerable.Range(0, count).Where(a => a != i), joined.Order());
            if (i > 0) Assert.Equal(0, joined[0]);
        }
        Run(wire, m, 9000, () => m.All(x => Enumerable.Range(0, count).All(a => a == x.Node.Self || x.Node.IsDirect(a))));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.3)]
    public void MessagesArriveOnceAndInOrder(double loss)
    {
        var wire = new TestWire(7, loss, 20, 60);
        var m = Open(wire, 3);
        JoinAll(wire, m);
        for (int n = 0; n < 200; n++)
            for (int i = 0; i < 3; i++) m[i].Node.SendReliable(0xFF, [(byte)i, (byte)n, .. new byte[n]]);
        Run(wire, m, 60000, () => m.All(x => Enumerable.Range(0, 3).All(a => a == x.Node.Self || x.DataFrom(a).Length >= 200)));
        Run(wire, m, 1000);
        foreach (var x in m)
            for (int a = 0; a < 3; a++)
            {
                if (a == x.Node.Self) { Assert.Empty(x.DataFrom(a)); continue; }
                var got = x.DataFrom(a);
                Assert.Equal(200, got.Length);
                for (int n = 0; n < 200; n++) { Assert.Equal(n, got[n][1]); Assert.Equal(2 + n, got[n].Length); }
            }
    }

    [Fact]
    public void ALargestMessageFitsInAPacket()
    {
        var wire = new TestWire();
        var m = Open(wire, 2);
        JoinAll(wire, m);
        var big = new byte[GroupNode.MaxMessage];
        new Random(3).NextBytes(big);
        m[1].Node.SendReliable(1, big);
        Run(wire, m, 1000, () => m[0].DataFrom(1).Length == 1);
        Assert.Equal(big, m[0].DataFrom(1)[0]);
    }

    /// <summary>Two guests whose routers never let the other in still talk, over the host.</summary>
    [Fact]
    public void TheHostPassesPacketsOnWhenGuestsCannotReachEachOther()
    {
        var wire = new TestWire(5);
        var m = Open(wire, 3);
        var host = m[0].Port.Local;
        wire.Lets = (from, to) => from == host || to == host;
        JoinAll(wire, m);
        m[1].Node.SendReliable(1 << 2, [42]);
        m[2].Node.SendDatagram(1, [43]);
        Run(wire, m, 2000, () => m[2].DataFrom(1).Length == 1 && m[1].Datagrams.Count == 1);
        Assert.False(m[1].Node.IsDirect(2));
        Assert.Equal((2, 43), (m[1].Datagrams[0].From, m[1].Datagrams[0].Data[0]));
        Run(wire, m, 20000);                                                          // and nobody is thrown out for it
        Assert.All(m, x => Assert.Equal(7, x.Node.Members));
    }

    /// <summary>A path that worked and then dies falls back to the host.</summary>
    [Fact]
    public void AClosedDirectPathGoesBackToTheHost()
    {
        var wire = new TestWire(6);
        var m = Open(wire, 3);
        JoinAll(wire, m);
        Run(wire, m, 3000, () => m[1].Node.IsDirect(2) && m[2].Node.IsDirect(1));
        var host = m[0].Port.Local;
        wire.Lets = (from, to) => from == host || to == host;
        m[1].Node.SendReliable(1 << 2, [9]);
        Run(wire, m, 6000, () => m[2].DataFrom(1).Length == 1);
        Assert.All(m, x => Assert.Equal(7, x.Node.Members));
    }

    [Fact]
    public void LeavingAndGoingSilentAreReported()
    {
        var wire = new TestWire(8);
        var m = Open(wire, 4);
        JoinAll(wire, m);
        m[1].Node.Close();
        Assert.Equal(CommNetState.Closed, m[1].Node.State);
        Machine[] rest = [m[0], m[2], m[3]];
        Run(wire, rest, 2000, () => rest.All(x => x.Node.Members == 0b1101));
        Assert.All(rest, x => Assert.Single(x.Events, e => e.Kind == CommEventKind.Left && e.Aid == 1));

        rest = [m[0], m[3]];                                                          // machine 2 is switched off
        Run(wire, rest, 12000, () => rest.All(x => x.Node.Members == 0b1001));

        // the freed place is used again
        var late = new Machine(wire, 0x0A000063).Start();
        rest = [m[0], m[3], late];
        late.Node.Join(m[0].Port.Local);
        Run(wire, rest, 3000, () => rest.All(x => x.Node.Members == 0b1011));
        Assert.Equal(1, late.Node.Self);

        m[0].Node.Close();
        rest = [m[3], late];
        Run(wire, rest, 2000, () => rest.All(x => x.Node.State == CommNetState.Failed));
        Assert.All(rest, x => Assert.Equal(CommNetFailure.HostLost, x.Node.Failure));
    }

    [Fact]
    public void AFullOrClosedGroupRefuses()
    {
        var wire = new TestWire();
        var m = Open(wire, 4);
        m[0].Node.Host(2);
        m[1].Node.Join(m[0].Port.Local);
        Run(wire, m, 2000, () => m[1].Node.State == CommNetState.Joined);
        m[2].Node.Join(m[0].Port.Local);
        Run(wire, m, 2000, () => m[2].Node.State == CommNetState.Failed);
        Assert.Equal(CommNetFailure.Full, m[2].Node.Failure);
        m[0].Node.EntryOpen = false;
        m[2].Node.Join(m[0].Port.Local);
        Run(wire, m, 2000, () => m[2].Node.State == CommNetState.Failed);
        Assert.Equal(CommNetFailure.Refused, m[2].Node.Failure);
        m[3].Node.Join(new Endpoint(0x0A0000FF, 1));
        Run(wire, m, 12000, () => m[3].Node.State == CommNetState.Failed);
        Assert.Equal(CommNetFailure.NoAnswer, m[3].Node.Failure);
    }

    /// <summary>Packets of strangers, cut-off packets and noise change nothing.</summary>
    [Fact]
    public void StrangersAndNoiseAreIgnored()
    {
        var wire = new TestWire();
        var m = Open(wire, 3);
        JoinAll(wire, m);
        var stranger = wire.Open(0x0B000001, 7);
        var random = new Random(4);
        for (int n = 0; n < 20000; n++)
        {
            var p = new byte[random.Next(0, 60)];
            random.NextBytes(p);
            if (p.Length > 9)
            {
                "JU"u8.CopyTo(p);
                p[2] = (byte)random.Next(12);
                BitConverter.TryWriteBytes(p.AsSpan(3), m[0].Node.GroupId);
                p[7] = (byte)random.Next(4);
                p[8] = (byte)random.Next(4);
            }
            if (p.Length > 2 && p[2] == 1) p[2] = 2;                                  // a real join is allowed to come from anywhere
            stranger.Send(m[n % 3].Port.Local, p);
            if (n % 200 == 0) Run(wire, m, 32);
        }
        Run(wire, m, 1000);
        Assert.All(m, x => Assert.Equal(7, x.Node.Members));
        Assert.All(m, x => Assert.DoesNotContain(x.Events, e => e.Kind != CommEventKind.Joined));
        Assert.All(m, x => Assert.Empty(x.Datagrams));
    }
}
