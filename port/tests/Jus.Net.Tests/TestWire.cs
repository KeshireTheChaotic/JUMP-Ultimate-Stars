using Jus.Net;

namespace Jus.Net.Tests;

/// <summary>A network inside the test: machines at made-up addresses, a clock the test moves, loss, delay, and routers that
/// only let in answers.</summary>
internal sealed class TestWire(int seed = 1, double loss = 0, int delay = 20, int jitter = 0)
{
    private readonly Random _random = new(seed);
    private readonly Dictionary<Endpoint, Port> _ports = [];
    private readonly PriorityQueue<(Endpoint From, Endpoint To, byte[] Data), (long, int)> _queue = new();
    private int _order;

    public long Now { get; private set; } = 1000;
    public int Sent { get; private set; }

    /// <summary>Drop packets for which this returns false.</summary>
    public Func<Endpoint, Endpoint, bool> Lets { get; set; } = (_, _) => true;

    public Port Open(uint address, ushort port)
    {
        var p = new Port(this, new(address, port));
        _ports.Add(p.Local, p);
        return p;
    }

    public void Advance(int ms)
    {
        Now += ms;
        while (_queue.TryPeek(out var m, out var due) && due.Item1 <= Now)
        {
            _queue.Dequeue();
            if (_ports.TryGetValue(m.To, out var p)) p.Inbox.Enqueue((m.From, m.Data));
        }
    }

    internal sealed class Port(TestWire wire, Endpoint local) : IUdpPort
    {
        public readonly Queue<(Endpoint From, byte[] Data)> Inbox = new();
        public Endpoint Local => local;

        public void Send(Endpoint to, ReadOnlySpan<byte> packet)
        {
            wire.Sent++;
            if (!wire.Lets(local, to) || wire._random.NextDouble() < wire.LossRate) return;
            wire._queue.Enqueue((local, to, packet.ToArray()), (wire.Now + wire.Delay + wire._random.Next(wire.Jitter + 1), wire._order++));
        }

        public bool TryReceive(out Endpoint from, out ReadOnlySpan<byte> packet)
        {
            bool any = Inbox.TryDequeue(out var m);
            from = m.From;
            packet = m.Data;
            return any;
        }

        public void Dispose() => wire._ports.Remove(local);
    }

    private double LossRate => loss;
    private int Delay => delay;
    private int Jitter => jitter;
}
