using System.Buffers.Binary;
using System.Text;

namespace Jus.Net.Wfc;

/// <summary>
/// One pair of machines finds each other's address and opens the way through both routers (GameSpy's NATNEG). Both use the
/// UDP port the group uses, so the way it opens is the group's.
/// </summary>
internal sealed class Negotiation(IUdpPort port, Func<long> clock, Endpoint server, string game, uint cookie, bool isHost)
{
    public const long Limit = 25000;                                                  // the server forgets the pair after 30 s
    private const long Every = 500;
    private const byte Version = 3, Init = 0, Connect = 5, ConnectAck = 6, Ping = 7, Report = 13;
    public static ReadOnlySpan<byte> Magic => [0xFD, 0xFC, 0x1E, 0x66, 0x6A, 0xB2];

    private readonly long _started = clock();
    private long _sentAt = long.MinValue / 2;
    private int _reports;

    public uint Cookie => cookie;
    private byte Index => isHost ? (byte)1 : (byte)0;

    /// <summary>The other machine's address, once known.</summary>
    public Endpoint Peer { get; private set; }
    /// <summary>A packet of the other machine came from here; differs from <see cref="Peer"/> behind some routers.</summary>
    public Endpoint Seen { get; private set; }
    public bool IsOver => clock() - _started > Limit || _reports >= 3;

    public static bool Owns(ReadOnlySpan<byte> packet) => packet.StartsWith(Magic);
    public static uint CookieOf(ReadOnlySpan<byte> packet) => packet.Length >= 12 ? BinaryPrimitives.ReadUInt32BigEndian(packet[8..]) : 0;

    /// <summary>The message that asks the host to take part.</summary>
    public static byte[] Invitation(uint cookie)
    {
        var p = new byte[10];
        Magic.CopyTo(p);
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(6), cookie);
        return p;
    }

    public void Poll()
    {
        if (IsOver || clock() - _sentAt < Every) return;
        _sentAt = clock();
        if (Peer.IsEmpty)
        {
            var name = Encoding.ASCII.GetBytes(game + "\0");
            for (byte type = 0; type < 2; type++) Send(server, Init, [type, Index, 1, 0, 0, 0, 0, 0, 0, .. name]);
            return;
        }
        Span<byte> p = stackalloc byte[8];
        Peer.Write(p);
        p[6] = Seen.IsEmpty ? (byte)0 : (byte)1;
        Send(Peer, Ping, p);
        if (!Seen.IsEmpty && Seen != Peer) Send(Seen, Ping, p);
    }

    public void Handle(Endpoint from, ReadOnlySpan<byte> p)
    {
        if (p.Length < 12) return;
        if (from == server)
        {
            if (p[7] != Connect || p.Length < 20) return;
            Send(server, ConnectAck, [0, Index, 1, 0, 0, 0, 0, 0, 0]);
            if (p[19] != 0) return;                                                   // the other side did not turn up
            if (Peer.IsEmpty) _sentAt = long.MinValue / 2;
            Peer = Endpoint.Read(p[12..]);
        }
        else if (p[7] == Ping && !Peer.IsEmpty) Seen = from;
    }

    /// <summary>Tell the server how it went.</summary>
    public void Finish(bool ok)
    {
        if (_reports > 0) return;
        for (; _reports < 3; _reports++)
            Send(server, Report, [0, Index, ok ? (byte)1 : (byte)0, 0, 0, 0, 6, 0, 0, 0, 0, .. Encoding.ASCII.GetBytes(game + "\0")]);
    }

    private void Send(Endpoint to, byte command, ReadOnlySpan<byte> body)
    {
        var p = new byte[12 + body.Length];
        Magic.CopyTo(p);
        p[6] = Version;
        p[7] = command;
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(8), cookie);
        body.CopyTo(p.AsSpan(12));
        port.Send(to, p);
    }
}
