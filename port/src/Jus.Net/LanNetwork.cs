using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using Jus.Game.Net;

namespace Jus.Net;

/// <summary>
/// The local network in place of the DS's local wireless. A host listens on the first free of eight fixed ports; a
/// searching machine asks all of them on every network it is on (and on itself, so that two copies of the game on one
/// computer find each other), and the hosts answer with their info, as a DS parent does with its beacon.
/// </summary>
public sealed class LanNetwork : ICommNetwork, IDisposable
{
    /// <summary>The port's own choice of ports.</summary>
    public const int FirstPort = 23720, PortCount = 8;
    public const int MaxInfo = 512;

    private const byte Query = 0x20, Answer = 0x21;                                   // beside GroupNode's packet types
    private const long QueryEvery = 400, HostGoneAfter = 2000;

    private sealed record Found(CommHost Host, Endpoint At, long Seen);

    private readonly Func<long> _clock;
    private readonly bool _loopbackOnly;
    private readonly List<Found> _found = [];
    private IUdpPort? _port;
    private GroupNode? _node;
    private bool _searching, _noNetwork;
    private byte[] _info = [];
    private ulong _hostId;
    private long _queryAt;
    private uint _token;

    /// <param name="loopbackOnly">Only this computer (tests).</param>
    public LanNetwork(Func<long>? clock = null, bool loopbackOnly = false)
    {
        _clock = clock ?? (() => Environment.TickCount64);
        _loopbackOnly = loopbackOnly;
    }

    public CommNetState State => _noNetwork ? CommNetState.Failed : _searching ? CommNetState.Searching : _node?.State ?? CommNetState.Closed;
    public CommNetFailure Failure => _noNetwork ? CommNetFailure.NoNetwork : _node?.Failure ?? CommNetFailure.None;
    public int Self => _node?.Self ?? -1;
    public int Members => _node?.Members ?? 0;
    public uint GroupId => _node?.GroupId ?? 0;
    public int LinkLevel => _node?.LinkLevel ?? 0;
    public IReadOnlyList<CommHost> Hosts { get; private set; } = [];

    public bool EntryOpen
    {
        get => _node?.EntryOpen ?? false;
        set { if (_node is { } n) n.EntryOpen = value; }
    }

    public void Host(ReadOnlySpan<byte> info, int maxMembers)
    {
        Close();
        for (int i = 0; i < PortCount && _port is null; i++) _port = UdpPort.TryOpen(FirstPort + i, Address);
        if (!Opened()) return;
        SetInfo(info);
        _hostId = RandomId();
        _node!.Host(maxMembers);
    }

    public void SetInfo(ReadOnlySpan<byte> info)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(info.Length, MaxInfo);
        _info = info.ToArray();
    }

    public void Search()
    {
        Close();
        _port = UdpPort.TryOpen(0, Address);
        if (!Opened()) return;
        _searching = true;
        _queryAt = 0;
        _token = (uint)RandomId();
    }

    public void Join(CommHost host)
    {
        if (_node is null || _found.Find(f => f.Host.Id == host.Id) is not { } f) { _noNetwork = _node is null; return; }
        _searching = false;
        _node.LocalAddress = new(_loopbackOnly ? f.At.Address : UdpPort.LocalAddress(), _port!.Local.Port);
        _node.Join(f.At);
    }

    public void Close()
    {
        _node?.Close();
        _node = null;
        _port?.Dispose();
        _port = null;
        _searching = _noNetwork = false;
        _found.Clear();
        Hosts = [];
    }

    public void Dispose() => Close();

    public void Poll()
    {
        if (_port is null || _node is null) return;
        long now = _clock();
        while (_port.TryReceive(out var from, out var p))
        {
            if (!p.StartsWith(GroupNode.Magic) || p.Length < 3) continue;
            if (p[2] == Query) AnswerQuery(from, p);
            else if (p[2] == Answer) OnAnswer(from, p, now);
            else _node.Handle(from, p);
            if (_port is null) return;
        }
        _node.Poll();
        if (!_searching) return;
        if (_found.RemoveAll(f => now - f.Seen > HostGoneAfter) > 0) Hosts = [.. _found.Select(f => f.Host)];
        if (_queryAt != 0 && now - _queryAt < QueryEvery) return;
        _queryAt = Math.Max(1, now);
        SendQueries();
    }

    public void SendReliable(int aids, ReadOnlySpan<byte> message) => _node?.SendReliable(aids, message);
    public void Send(int peer, ReadOnlySpan<byte> packet) => _node?.SendDatagram(peer, packet);

    public bool TryReceive(out int peer, out ReadOnlySpan<byte> packet)
    {
        if (_node is not null) return _node.TryReceive(out peer, out packet);
        peer = -1;
        packet = default;
        return false;
    }

    public bool TryTake(out CommEvent e)
    {
        if (_node is not null) return _node.TryTake(out e);
        e = default;
        return false;
    }

    private IPAddress Address => _loopbackOnly ? IPAddress.Loopback : IPAddress.Any;

    private bool Opened()
    {
        _noNetwork = _port is null;
        _node = _port is null ? null : new GroupNode(_port, _clock);
        return !_noNetwork;
    }

    private static ulong RandomId() => BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(8));

    // Query: magic, type, version, token. Answer: + host id, members, max, info length, info

    private void SendQueries()
    {
        Span<byte> q = stackalloc byte[8];
        GroupNode.Magic.CopyTo(q);
        q[2] = Query;
        q[3] = GroupNode.Version;
        BinaryPrimitives.WriteUInt32LittleEndian(q[4..], _token);
        List<uint> to = _loopbackOnly ? [] : UdpPort.BroadcastAddresses();
        to.Add(0x7F000001);
        foreach (uint a in to)
            for (int i = 0; i < PortCount; i++) _port!.Send(new(a, (ushort)(FirstPort + i)), q);
    }

    private void AnswerQuery(Endpoint from, ReadOnlySpan<byte> q)
    {
        if (_node!.State != CommNetState.Hosting || !_node.EntryOpen || q.Length < 8 || q[3] != GroupNode.Version) return;
        Span<byte> a = stackalloc byte[20 + MaxInfo];
        q[..8].CopyTo(a);
        a[2] = Answer;
        BinaryPrimitives.WriteUInt64LittleEndian(a[8..], _hostId);
        a[16] = (byte)int.PopCount(_node.Members);
        a[17] = (byte)_node.MaxMembers;
        BinaryPrimitives.WriteUInt16LittleEndian(a[18..], (ushort)_info.Length);
        _info.CopyTo(a[20..]);
        _port!.Send(from, a[..(20 + _info.Length)]);
    }

    private void OnAnswer(Endpoint from, ReadOnlySpan<byte> a, long now)
    {
        if (!_searching || a.Length < 20 || a[3] != GroupNode.Version || BinaryPrimitives.ReadUInt32LittleEndian(a[4..]) != _token) return;
        int length = BinaryPrimitives.ReadUInt16LittleEndian(a[18..]);
        if (length > MaxInfo || a.Length < 20 + length) return;
        var host = new CommHost(BinaryPrimitives.ReadUInt64LittleEndian(a[8..]), a.Slice(20, length).ToArray(), a[16], a[17]);
        int i = _found.FindIndex(f => f.Host.Id == host.Id);
        // a host on this computer or on two networks answers more than once: keep the first address that still answers
        if (i < 0) _found.Add(new(host, from, now));
        else if (_found[i].At == from || now - _found[i].Seen > QueryEvery * 2) _found[i] = new(host, from, now);
        Hosts = [.. _found.Select(f => f.Host)];
    }
}
