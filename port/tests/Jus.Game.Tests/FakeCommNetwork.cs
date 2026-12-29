using Jus.Game.Net;

namespace Jus.Game.Tests;

/// <summary>Machines in one process that can reach each other: the medium of <see cref="FakeCommNetwork"/>.</summary>
internal sealed class FakeCommHub
{
    public readonly List<FakeCommNetwork> Machines = [];
    public uint Groups;
    public ulong HostIds;

    public FakeCommNetwork Machine()
    {
        var m = new FakeCommNetwork(this);
        Machines.Add(m);
        return m;
    }
}

/// <summary>An <see cref="ICommNetwork"/> without a network, with the event order the interface documents. What others send
/// arrives with the next <see cref="Poll"/>.</summary>
internal sealed class FakeCommNetwork(FakeCommHub hub) : ICommNetwork
{
    private sealed class Group(FakeCommNetwork host, uint id, ulong hostId, int max)
    {
        public readonly FakeCommNetwork?[] Members = new FakeCommNetwork?[8];
        public readonly FakeCommNetwork Host = host;
        public readonly uint Id = id;
        public readonly ulong HostId = hostId;
        public readonly int Max = max;
        public byte[] Info = [];
        public bool Open = true;
        public int Count => Members.Count(m => m is not null);
    }

    private Group? _group;
    private CommHost? _joining;
    private readonly Queue<CommEvent> _incoming = new(), _events = new();
    private readonly Queue<(int, byte[])> _packets = new();
    private bool _hostLost;

    /// <summary>The next <see cref="Host"/> or <see cref="Search"/> finds no network.</summary>
    public bool Broken { get; set; }

    public CommNetState State { get; private set; }
    public CommNetFailure Failure { get; private set; }
    public int Self { get; private set; } = -1;
    public int Members => _group is { } g ? Enumerable.Range(0, 8).Where(i => g.Members[i] is not null).Sum(i => 1 << i) : 0;
    public uint GroupId => _group?.Id ?? 0;
    /// <summary>What it says while another machine is in the group.</summary>
    public int Level { get; set; } = 3;
    public int LinkLevel => _group is { Count: > 1 } ? Level : 0;
    public IReadOnlyList<CommHost> Hosts { get; private set; } = [];

    public bool EntryOpen
    {
        get => State == CommNetState.Hosting && _group!.Open;
        set { if (State == CommNetState.Hosting) _group!.Open = value; }
    }

    public void Host(ReadOnlySpan<byte> info, int maxMembers)
    {
        Close();
        if (Broken) { Fail(CommNetFailure.NoNetwork); return; }
        _group = new Group(this, ++hub.Groups, ++hub.HostIds, maxMembers) { Info = info.ToArray() };
        _group.Members[0] = this;
        Self = 0;
        State = CommNetState.Hosting;
    }

    public void SetInfo(ReadOnlySpan<byte> info) => _group!.Info = info.ToArray();

    public void Search()
    {
        Close();
        if (Broken) { Fail(CommNetFailure.NoNetwork); return; }
        State = CommNetState.Searching;
    }

    public void Join(CommHost host)
    {
        _joining = host;
        State = CommNetState.Joining;
    }

    public void Close()
    {
        if (_group is { } g)
        {
            _group = null;
            g.Members[Self] = null;
            foreach (var m in g.Members)
            {
                if (m is null) continue;
                if (Self == 0) m._hostLost = true;
                else m._incoming.Enqueue(new(CommEventKind.Left, Self, []));
            }
        }
        _joining = null;
        _hostLost = false;
        _incoming.Clear();
        _events.Clear();
        _packets.Clear();
        Hosts = [];
        Self = -1;
        Failure = CommNetFailure.None;
        State = CommNetState.Closed;
    }

    private void Fail(CommNetFailure why)
    {
        _group = null;
        Self = -1;
        Failure = why;
        State = CommNetState.Failed;
    }

    public void Poll()
    {
        while (_incoming.TryDequeue(out var e)) _events.Enqueue(e);
        if (_hostLost) { _hostLost = false; Fail(CommNetFailure.HostLost); }
        if (State == CommNetState.Searching)
            Hosts = [.. hub.Machines.Where(m => m.EntryOpen).Select(m => m._group!).Select(g => new CommHost(g.HostId, g.Info, g.Count, g.Max))];
        if (_joining is not { } host) return;
        _joining = null;
        if (hub.Machines.Find(m => m.State == CommNetState.Hosting && m._group!.HostId == host.Id)?._group is not { } to) Fail(CommNetFailure.NoAnswer);
        else if (!to.Open) Fail(CommNetFailure.Refused);
        else if (Array.IndexOf(to.Members, null) is var aid && (aid < 0 || aid >= to.Max)) Fail(CommNetFailure.Full);
        else
        {
            for (int i = 0; i < 8; i++)
                if (to.Members[i] is { } m)
                {
                    m._incoming.Enqueue(new(CommEventKind.Joined, aid, []));
                    _events.Enqueue(new(CommEventKind.Joined, i, []));
                }
            to.Members[aid] = this;
            _group = to;
            Self = aid;
            State = CommNetState.Joined;
        }
    }

    public void SendReliable(int aids, ReadOnlySpan<byte> message)
    {
        Assert.True(message.Length <= 1024);
        if (_group is not { } g) return;
        for (int i = 0; i < 8; i++)
            if (i != Self && (aids >> i & 1) != 0) g.Members[i]?._incoming.Enqueue(new(CommEventKind.Data, Self, message.ToArray()));
    }

    public bool TryTake(out CommEvent e) => _events.TryDequeue(out e);

    public void Send(int peer, ReadOnlySpan<byte> packet) => _group?.Members[peer]?._packets.Enqueue((Self, packet.ToArray()));

    public bool TryReceive(out int peer, out ReadOnlySpan<byte> packet)
    {
        bool any = _packets.TryDequeue(out var p);
        peer = p.Item1;
        packet = p.Item2;
        return any;
    }
}
