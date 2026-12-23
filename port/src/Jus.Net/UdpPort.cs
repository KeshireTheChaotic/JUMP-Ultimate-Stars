using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Jus.Net;

/// <summary>An IPv4 address and UDP port.</summary>
public readonly record struct Endpoint(uint Address, ushort Port)
{
    public const int Size = 6;
    public bool IsEmpty => Address == 0 || Port == 0;

    public static Endpoint From(IPAddress a, int port)
    {
        Span<byte> b = stackalloc byte[4];
        return a.TryWriteBytes(b, out int n) && n == 4 ? new(BinaryPrimitives.ReadUInt32BigEndian(b), (ushort)port) : default;
    }

    public IPEndPoint ToIPEndPoint()
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(b, Address);
        return new IPEndPoint(new IPAddress(b), Port);
    }

    public static Endpoint Read(ReadOnlySpan<byte> p) => new(BinaryPrimitives.ReadUInt32BigEndian(p), BinaryPrimitives.ReadUInt16BigEndian(p[4..]));

    public void Write(Span<byte> p)
    {
        BinaryPrimitives.WriteUInt32BigEndian(p, Address);
        BinaryPrimitives.WriteUInt16BigEndian(p[4..], Port);
    }

    public override string ToString() => $"{Address >> 24}.{Address >> 16 & 0xFF}.{Address >> 8 & 0xFF}.{Address & 0xFF}:{Port}";
}

/// <summary>Datagrams in and out, without waiting. A test can put a lossy network in between.</summary>
public interface IUdpPort : IDisposable
{
    Endpoint Local { get; }
    void Send(Endpoint to, ReadOnlySpan<byte> packet);
    /// <summary>The next packet; its bytes are valid until the next call.</summary>
    bool TryReceive(out Endpoint from, out ReadOnlySpan<byte> packet);
}

/// <summary>A non-blocking IPv4 UDP socket.</summary>
public sealed class UdpPort : IUdpPort
{
    public const int MaxPacket = 1400;                                                // below the usual MTU: no fragments

    private readonly Socket _socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    private readonly byte[] _buffer = new byte[2048];
    private readonly SocketAddress _from = new(AddressFamily.InterNetwork);

    private UdpPort() { }

    /// <summary>Bind to <paramref name="port"/> (0 = any). Null when the port is taken.</summary>
    public static UdpPort? TryOpen(int port = 0, IPAddress? address = null)
    {
        var u = new UdpPort();
        try
        {
            u._socket.Blocking = false;
            u._socket.EnableBroadcast = true;
            // a packet that found nobody must not make the next receive fail (WSAECONNRESET on Windows)
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                u._socket.IOControl(unchecked((int)0x9800000C), [0, 0, 0, 0], null);  // SIO_UDP_CONNRESET = false
            u._socket.Bind(new IPEndPoint(address ?? IPAddress.Any, port));
            u.Local = Endpoint.From(((IPEndPoint)u._socket.LocalEndPoint!).Address, ((IPEndPoint)u._socket.LocalEndPoint!).Port);
            return u;
        }
        catch (SocketException)
        {
            u.Dispose();
            return null;
        }
    }

    public Endpoint Local { get; private set; }

    public void Send(Endpoint to, ReadOnlySpan<byte> packet)
    {
        if (to.IsEmpty) return;
        try { _socket.SendTo(packet, to.ToIPEndPoint()); }
        catch (SocketException) { }                                                   // like a lost packet; silence limits report a dead link
    }

    public bool TryReceive(out Endpoint from, out ReadOnlySpan<byte> packet)
    {
        while (true)
        {
            try
            {
                if (_socket.Available == 0) break;
                int n = _socket.ReceiveFrom(_buffer, SocketFlags.None, _from);
                var b = _from.Buffer.Span;                                            // sockaddr_in: family, port, address
                from = new(BinaryPrimitives.ReadUInt32BigEndian(b[4..]), BinaryPrimitives.ReadUInt16BigEndian(b[2..]));
                packet = _buffer.AsSpan(0, n);
                return true;
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.WouldBlock) { break; }
            catch (SocketException) { }                                               // an error about one packet: read the next
        }
        from = default;
        packet = default;
        return false;
    }

    public void Dispose() => _socket.Dispose();

    /// <summary>The broadcast address of every network this machine is on.</summary>
    public static List<uint> BroadcastAddresses()
    {
        var list = new List<uint>();
        foreach (var (a, mask) in LocalNetworks()) if (!list.Contains(a | ~mask)) list.Add(a | ~mask);
        return list;
    }

    /// <summary>This machine's address on its (first) network with a gateway, else on any, else 0.</summary>
    public static uint LocalAddress()
    {
        foreach (var (a, _) in LocalNetworks()) return a;
        return 0;
    }

    private static List<(uint Address, uint Mask)> LocalNetworks()
    {
        var with = new List<(uint, uint)>();
        var without = new List<(uint, uint)>();
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var p = n.GetIPProperties();
                bool gateway = p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                foreach (var u in p.UnicastAddresses)
                    if (u.Address.AddressFamily == AddressFamily.InterNetwork)
                        (gateway ? with : without).Add((Endpoint.From(u.Address, 1).Address, Endpoint.From(u.IPv4Mask, 1).Address));
            }
        }
        catch (NetworkInformationException) { }
        with.AddRange(without);
        return with;
    }
}
