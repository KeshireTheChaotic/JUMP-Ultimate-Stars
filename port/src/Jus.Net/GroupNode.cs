using System.Buffers.Binary;
using System.Security.Cryptography;
using Jus.Game.Net;

namespace Jus.Net;

/// <summary>
/// One machine's part of a group: joining, the list of members, messages that arrive in order, and plain datagrams.
/// It does not care how the machines found each other; <see cref="LanNetwork"/> and the WiiLink client use it over the
/// port they own.
///
/// <para>The host (aid 0) decides who is in. Every pair of machines talks directly once a packet has come through; until
/// then, and when a router never lets one through, the host passes their packets on.</para>
/// </summary>
public sealed class GroupNode
{
    public const int MaxMachines = 8;                                                 // the original's 8 aids
    public const int MaxMessage = 1024;
    /// <summary>First bytes of every packet. Distinct from GameSpy's QR2 (FE FD) and NATNEG (FD FC), which share the port.</summary>
    public static ReadOnlySpan<byte> Magic => "JU"u8;
    /// <summary>Raised whenever the packets change, so that different versions of the port do not meet.</summary>
    public const byte Version = 1;

    private const int HeaderSize = 9;                                                 // magic, type, group id, from, to
    private const long HelloEvery = 250, ResendAfter = 120, PingEvery = 500, LostAfter = 8000, DirectLostAfter = 2000, JoinEvery = 300, JoinLimit = 10000;
    private const int MaxInFlight = 32;

    private enum PacketType : byte
    {
        Join = 1, Welcome = 2, Refuse = 3,                                            // before a machine is a member
        Hello = 4, HelloAck = 5, Reliable = 6, Ack = 7, Datagram = 8, Ping = 9, Leave = 10,
    }

    private enum Channel : byte { Message = 0, MemberJoined = 1, MemberLeft = 2 }

    private readonly record struct Outgoing(uint Seq, byte[] Body) { public long SentAt { get; init; } }

    private sealed class Member(int aid)
    {
        public readonly int Aid = aid;
        public Endpoint Public, Local;                                                // as the host saw it, and on its own network
        public Endpoint Direct;                                                       // where a packet has come through; empty = via the host
        public ulong Nonce;
        public long Heard, HelloAt, SentAt;
        // messages to it
        public uint NextSeq = 1;
        public readonly Queue<byte[]> Waiting = new();
        public readonly List<Outgoing> InFlight = [];
        // messages from it
        public uint Expected = 1;
        public readonly SortedDictionary<uint, byte[]> Early = [];
        public bool AckDue;
    }

    private readonly IUdpPort _port;
    private readonly Func<long> _clock;
    private readonly Member?[] _members = new Member?[MaxMachines];
    private readonly Queue<CommEvent> _events = new();
    private readonly Queue<(int From, byte[] Packet)> _datagrams = new();
    private readonly byte[] _out = new byte[UdpPort.MaxPacket];
    private ulong _key;                                                               // known to members only; a Hello must carry it
    // joining
    private Endpoint[] _hostAt = [];
    private ulong _nonce;
    private long _joinStarted, _joinAt;

    /// <param name="clock">Milliseconds; a test can supply its own.</param>
    public GroupNode(IUdpPort port, Func<long>? clock = null)
    {
        _port = port;
        _clock = clock ?? (() => Environment.TickCount64);
    }

    public CommNetState State { get; private set; } = CommNetState.Closed;
    public CommNetFailure Failure { get; private set; }
    public int Self { get; private set; } = -1;
    public uint GroupId { get; private set; }
    public int MaxMembers { get; private set; }
    public bool EntryOpen { get; set; }
    /// <summary>What a machine must show to be let in. The host sets it after <see cref="Host"/>, a guest before
    /// <see cref="Join"/>; 0 = everybody may join.</summary>
    public ulong Ticket { get; set; }
    /// <summary>The address other networks see this machine at, when known (from a STUN-like answer).</summary>
    public Endpoint LocalAddress { get; set; }

    public int Members
    {
        get
        {
            int m = Self >= 0 ? 1 << Self : 0;
            foreach (var x in _members) if (x is not null) m |= 1 << x.Aid;
            return m;
        }
    }

    /// <summary>See <see cref="ICommNetwork.LinkLevel"/>. The host goes by the member it has not heard for longest, a guest by the
    /// host. Everybody sends something at least every <see cref="PingEvery"/>, so more than a second of silence means that packets
    /// are missing; after <see cref="LostAfter"/> the member is gone.</summary>
    public int LinkLevel
    {
        get
        {
            if (State is not (CommNetState.Hosting or CommNetState.Joined)) return 0;
            long silent = -1, now = _clock();
            foreach (var m in _members) if (m is not null && (Self == 0 || m.Aid == 0)) silent = Math.Max(silent, now - m.Heard);
            return silent switch { < 0 => 0, <= 1000 => 3, <= 2000 => 2, <= 4000 => 1, _ => 0 };
        }
    }

    /// <summary>The machine has a direct path to <paramref name="aid"/> (otherwise the host passes packets on).</summary>
    public bool IsDirect(int aid) => Get(aid) is { Direct.IsEmpty: false };

    // ---- opening and closing ----

    public void Host(int maxMembers)
    {
        Reset();
        MaxMembers = Math.Clamp(maxMembers, 1, MaxMachines);
        Span<byte> r = stackalloc byte[12];
        RandomNumberGenerator.Fill(r);
        GroupId = BinaryPrimitives.ReadUInt32LittleEndian(r) | 1;
        _key = BinaryPrimitives.ReadUInt64LittleEndian(r[4..]);
        Self = 0;
        EntryOpen = true;
        State = CommNetState.Hosting;
    }

    /// <summary>Ask the host at any of <paramref name="hostAt"/> (its public and its local address) to be let in.</summary>
    public void Join(params Endpoint[] hostAt)
    {
        ulong ticket = Ticket;
        Reset();
        Ticket = ticket;
        _hostAt = [.. hostAt.Where(e => !e.IsEmpty).Distinct()];
        Span<byte> r = stackalloc byte[8];
        RandomNumberGenerator.Fill(r);
        _nonce = BinaryPrimitives.ReadUInt64LittleEndian(r);
        _joinStarted = _clock();
        _joinAt = 0;
        State = CommNetState.Joining;
    }

    /// <summary>While joining: another address the host may answer at.</summary>
    public void AddHostAddress(Endpoint e)
    {
        if (State != CommNetState.Joining || e.IsEmpty || _hostAt.Contains(e)) return;
        _hostAt = [.. _hostAt, e];
        _joinAt = 0;
    }

    /// <summary>The host puts a member out.</summary>
    public void Expel(int aid)
    {
        if (Self != 0 || Get(aid) is not { } m) return;
        for (int n = 0; n < 3; n++) Transmit(m, PacketType.Leave, []);
        Drop(m);
    }

    public void Close()
    {
        if (Self >= 0)
            for (int n = 0; n < 3; n++)                                               // not confirmed: a few copies
                foreach (var m in _members)
                    if (m is not null) Transmit(m, PacketType.Leave, []);
        Reset();
    }

    private void Reset()
    {
        Array.Clear(_members);
        _events.Clear();
        _datagrams.Clear();
        Self = -1;
        GroupId = 0;
        _key = 0;
        _hostAt = [];
        EntryOpen = false;
        Ticket = 0;
        Failure = CommNetFailure.None;
        State = CommNetState.Closed;
    }

    private void Fail(CommNetFailure why)
    {
        Array.Clear(_members);
        Self = -1;
        Failure = why;
        State = CommNetState.Failed;
    }

    // ---- sending ----

    /// <summary>Queue a message for the machines in <paramref name="aids"/>.</summary>
    public void SendReliable(int aids, ReadOnlySpan<byte> message)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(message.Length, MaxMessage);
        foreach (var m in _members)
            if (m is not null && (aids >> m.Aid & 1) != 0) Queue(m, Channel.Message, message);
    }

    /// <summary>Send a packet that may get lost.</summary>
    public void SendDatagram(int aid, ReadOnlySpan<byte> packet)
    {
        if (Get(aid) is { } m) Transmit(m, PacketType.Datagram, packet);
    }

    private static void Queue(Member m, Channel channel, ReadOnlySpan<byte> body)
    {
        var b = new byte[body.Length + 1];
        b[0] = (byte)channel;
        body.CopyTo(b.AsSpan(1));
        m.Waiting.Enqueue(b);
    }

    private Member? Get(int aid) => (uint)aid < MaxMachines ? _members[aid] : null;

    private void Transmit(Member m, PacketType type, ReadOnlySpan<byte> body)
    {
        var via = !m.Direct.IsEmpty ? m.Direct : Self == 0 ? m.Public : Get(0)?.Direct ?? default;
        TransmitTo(via, m, type, body);
    }

    private void TransmitTo(Endpoint to, Member m, PacketType type, ReadOnlySpan<byte> body)
    {
        var p = _out.AsSpan(0, HeaderSize + body.Length);
        Magic.CopyTo(p);
        p[2] = (byte)type;
        BinaryPrimitives.WriteUInt32LittleEndian(p[3..], GroupId);
        p[7] = (byte)Self;
        p[8] = (byte)m.Aid;
        body.CopyTo(p[HeaderSize..]);
        _port.Send(to, p);
        m.SentAt = _clock();
    }

    // ---- once per frame ----

    public bool TryTake(out CommEvent e) => _events.TryDequeue(out e);

    public bool TryReceive(out int aid, out ReadOnlySpan<byte> packet)
    {
        bool any = _datagrams.TryDequeue(out var d);
        aid = d.From;
        packet = d.Packet;
        return any;
    }

    /// <summary>Handle a packet that starts with <see cref="Magic"/>. The owner of the port calls this.</summary>
    public void Handle(Endpoint from, ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || !p.StartsWith(Magic)) return;
        switch ((PacketType)p[2])
        {
            case PacketType.Join: OnJoin(from, p[3..]); return;
            case PacketType.Welcome: OnWelcome(from, p[3..]); return;
            case PacketType.Refuse: OnRefuse(p[3..]); return;
        }
        if (Self < 0 || p.Length < HeaderSize || BinaryPrimitives.ReadUInt32LittleEndian(p[3..]) != GroupId) return;
        int sender = p[7], to = p[8];
        if (sender == Self || Get(sender) is not { } m) return;
        var type = (PacketType)p[2];
        if (to != Self)
        {
            // only the host passes packets on, and only for the member they really come from
            if (Self == 0 && Get(to) is { } target && from == m.Direct) _port.Send(target.Direct.IsEmpty ? target.Public : target.Direct, p);
            return;
        }
        var body = p[HeaderSize..];
        bool viaHost = sender != 0 && Get(0) is { } host && from == host.Direct;
        if (type is PacketType.Hello or PacketType.HelloAck)
        {
            if (body.Length < 8 || BinaryPrimitives.ReadUInt64LittleEndian(body) != _key || viaHost) return;
            m.Direct = from;
            m.Heard = _clock();
            if (type == PacketType.Hello) SendHello(m, from, PacketType.HelloAck);
            return;
        }
        if (from != m.Direct && !viaHost) return;                                     // not from where this member is
        m.Heard = _clock();
        switch (type)
        {
            case PacketType.Reliable: OnReliable(m, body); break;
            case PacketType.Ack when body.Length >= 4: OnAck(m, BinaryPrimitives.ReadUInt32LittleEndian(body)); break;
            case PacketType.Datagram: if (_datagrams.Count < 1024) _datagrams.Enqueue((sender, body.ToArray())); break;
            case PacketType.Leave: Drop(m); break;
        }
    }

    /// <summary>Timers: joining, opening direct paths, sending messages again, silence.</summary>
    public void Poll()
    {
        long now = _clock();
        Span<byte> ack = stackalloc byte[4];
        if (State == CommNetState.Joining)
        {
            if (now - _joinStarted > JoinLimit) { Fail(CommNetFailure.NoAnswer); return; }
            if (_joinAt == 0 || now - _joinAt >= JoinEvery) { _joinAt = now; SendJoin(); }
            return;
        }
        foreach (var m in _members)
        {
            if (m is null || _members[m.Aid] != m) continue;
            if (now - m.Heard > LostAfter) { Drop(m); if (Self < 0) return; continue; }
            if (Self != 0 && m.Aid != 0 && now - m.Heard > DirectLostAfter) m.Direct = default; // back to the way over the host
            if (m.Direct.IsEmpty && now - m.HelloAt >= HelloEvery)
            {
                m.HelloAt = now;
                SendHello(m, m.Public, PacketType.Hello);
                if (m.Local != m.Public) SendHello(m, m.Local, PacketType.Hello);
            }
            SendMessages(m, now);
            if (m.AckDue)
            {
                m.AckDue = false;
                BinaryPrimitives.WriteUInt32LittleEndian(ack, m.Expected - 1);
                Transmit(m, PacketType.Ack, ack);
            }
            if (now - m.SentAt >= PingEvery) Transmit(m, PacketType.Ping, []);
        }
    }

    private void SendMessages(Member m, long now)
    {
        while (m.InFlight.Count < MaxInFlight && m.Waiting.TryDequeue(out var body)) m.InFlight.Add(new(m.NextSeq++, body) { SentAt = long.MinValue / 2 });
        Span<byte> p = stackalloc byte[5 + MaxMessage];
        for (int i = 0; i < m.InFlight.Count; i++)
        {
            var o = m.InFlight[i];
            if (now - o.SentAt < ResendAfter) continue;
            m.InFlight[i] = o with { SentAt = now };
            BinaryPrimitives.WriteUInt32LittleEndian(p, o.Seq);
            o.Body.CopyTo(p[4..]);
            Transmit(m, PacketType.Reliable, p[..(4 + o.Body.Length)]);
        }
    }

    private void OnAck(Member m, uint seq) => m.InFlight.RemoveAll(o => o.Seq <= seq);

    private void OnReliable(Member m, ReadOnlySpan<byte> p)
    {
        if (p.Length < 5) return;
        uint seq = BinaryPrimitives.ReadUInt32LittleEndian(p);
        m.AckDue = true;
        if (seq < m.Expected || seq >= m.Expected + 2 * MaxInFlight) return;
        m.Early[seq] = p[4..].ToArray();
        while (m.Early.Remove(m.Expected, out var body))
        {
            m.Expected++;
            Deliver(m, (Channel)body[0], body.AsSpan(1));
            if (Self < 0 || _members[m.Aid] != m) return;
        }
    }

    private void Deliver(Member m, Channel channel, ReadOnlySpan<byte> body)
    {
        switch (channel)
        {
            case Channel.Message:
                _events.Enqueue(new(CommEventKind.Data, m.Aid, body.ToArray()));
                break;
            case Channel.MemberJoined when m.Aid == 0 && body.Length >= MemberSize:
                AddMember(ReadMember(body));
                break;
            case Channel.MemberLeft when m.Aid == 0 && body.Length >= 1:
                if (body[0] != 0 && Get(body[0]) is { } gone) Remove(gone);
                break;
        }
    }

    // ---- members ----

    private const int MemberSize = 1 + 2 * Endpoint.Size;

    private static void WriteMember(Span<byte> p, Member m)
    {
        p[0] = (byte)m.Aid;
        m.Public.Write(p[1..]);
        m.Local.Write(p[(1 + Endpoint.Size)..]);
    }

    private static Member? ReadMember(ReadOnlySpan<byte> p) =>
        p[0] >= MaxMachines ? null : new Member(p[0]) { Public = Endpoint.Read(p[1..]), Local = Endpoint.Read(p[(1 + Endpoint.Size)..]) };

    private void AddMember(Member? m)
    {
        if (m is null || m.Aid == Self || _members[m.Aid] is not null) return;
        m.Heard = _clock();
        _members[m.Aid] = m;
        _events.Enqueue(new(CommEventKind.Joined, m.Aid, []));
    }

    /// <summary>A member left or went silent.</summary>
    private void Drop(Member m)
    {
        if (Self != 0)
        {
            if (m.Aid == 0) Fail(CommNetFailure.HostLost);                            // the others are the host's to report
            else m.Heard = _clock();
            return;
        }
        Remove(m);
        foreach (var o in _members) if (o is not null) Queue(o, Channel.MemberLeft, [(byte)m.Aid]);
    }

    private void Remove(Member m)
    {
        _members[m.Aid] = null;
        _events.Enqueue(new(CommEventKind.Left, m.Aid, []));
    }

    // ---- joining ----
    // Join: version, nonce, own local address, ticket. Welcome: nonce, group id, key, aid, max, count, members. Refuse: nonce, reason

    private const int JoinSize = 9 + Endpoint.Size + 8;

    private void SendJoin()
    {
        Span<byte> p = stackalloc byte[3 + JoinSize];
        Magic.CopyTo(p);
        p[2] = (byte)PacketType.Join;
        p[3] = Version;
        BinaryPrimitives.WriteUInt64LittleEndian(p[4..], _nonce);
        LocalAddress.Write(p[12..]);
        BinaryPrimitives.WriteUInt64LittleEndian(p[(12 + Endpoint.Size)..], Ticket);
        foreach (var e in _hostAt) _port.Send(e, p);
    }

    private void OnJoin(Endpoint from, ReadOnlySpan<byte> p)
    {
        if (State != CommNetState.Hosting || p.Length < JoinSize) return;
        ulong nonce = BinaryPrimitives.ReadUInt64LittleEndian(p[1..]);
        Member? m = null;
        foreach (var x in _members) if (x is not null && x.Nonce == nonce) m = x;     // its Welcome got lost
        if (m is null)
        {
            if (p[0] != Version || !EntryOpen || BinaryPrimitives.ReadUInt64LittleEndian(p[(9 + Endpoint.Size)..]) != Ticket) { Refuse(from, nonce, CommNetFailure.Refused); return; }
            int aid = -1;
            for (int i = 1; i < MaxMembers && aid < 0; i++) if (_members[i] is null) aid = i;
            if (aid < 0) { Refuse(from, nonce, CommNetFailure.Full); return; }
            m = new Member(aid) { Public = from, Local = Endpoint.Read(p[9..]), Direct = from, Nonce = nonce };
            Span<byte> news = stackalloc byte[MemberSize];
            WriteMember(news, m);
            foreach (var x in _members) if (x is not null) Queue(x, Channel.MemberJoined, news);
            AddMember(m);
        }
        if (m.Public != from) return;
        Span<byte> w = stackalloc byte[3 + 23 + MaxMachines * MemberSize];
        Magic.CopyTo(w);
        w[2] = (byte)PacketType.Welcome;
        BinaryPrimitives.WriteUInt64LittleEndian(w[3..], nonce);
        BinaryPrimitives.WriteUInt32LittleEndian(w[11..], GroupId);
        BinaryPrimitives.WriteUInt64LittleEndian(w[15..], _key);
        w[23] = (byte)m.Aid;
        w[24] = (byte)MaxMembers;
        int n = 0;
        foreach (var x in _members)
            if (x is not null && x != m) WriteMember(w[(26 + MemberSize * n++)..], x);
        w[25] = (byte)n;
        _port.Send(from, w[..(26 + MemberSize * n)]);
    }

    private void Refuse(Endpoint to, ulong nonce, CommNetFailure why)
    {
        Span<byte> r = stackalloc byte[12];
        Magic.CopyTo(r);
        r[2] = (byte)PacketType.Refuse;
        BinaryPrimitives.WriteUInt64LittleEndian(r[3..], nonce);
        r[11] = (byte)why;
        _port.Send(to, r);
    }

    private void OnRefuse(ReadOnlySpan<byte> p)
    {
        if (State != CommNetState.Joining || p.Length < 9 || BinaryPrimitives.ReadUInt64LittleEndian(p) != _nonce) return;
        Fail(p[8] == (byte)CommNetFailure.Full ? CommNetFailure.Full : CommNetFailure.Refused);
    }

    private void OnWelcome(Endpoint from, ReadOnlySpan<byte> p)
    {
        if (State != CommNetState.Joining || p.Length < 23 || BinaryPrimitives.ReadUInt64LittleEndian(p) != _nonce) return;
        int aid = p[20], count = p[22];
        if (aid is 0 or >= MaxMachines || p.Length < 23 + count * MemberSize) return;
        GroupId = BinaryPrimitives.ReadUInt32LittleEndian(p[8..]);
        _key = BinaryPrimitives.ReadUInt64LittleEndian(p[12..]);
        Self = aid;
        MaxMembers = p[21];
        State = CommNetState.Joined;
        AddMember(new Member(0) { Public = from, Local = from, Direct = from });
        for (int i = 0; i < count; i++) AddMember(ReadMember(p[(23 + i * MemberSize)..]));
    }

    private void SendHello(Member m, Endpoint to, PacketType type)
    {
        Span<byte> k = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(k, _key);
        TransmitTo(to, m, type, k);
    }
}
