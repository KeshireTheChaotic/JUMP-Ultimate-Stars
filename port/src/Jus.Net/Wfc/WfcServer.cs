using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Jus.Net.Wfc;

/// <summary>
/// Where the service is. The game's own host names (nas.nintendowifi.net, gpcm.gs.nintendowifi.net, …) are kept; the
/// server's DNS answers them, which is how a DS reaches a WiiLink WFC server too.
/// </summary>
public sealed record WfcServer
{
    /// <summary>WiiLink WFC's DNS server for DS games (https://wfc.wiilink.ca/dns).</summary>
    public const string WiiLinkDns = "5.161.56.11";

    /// <summary>The DNS server to ask; null = the computer's own.</summary>
    public string? Dns { get; init; } = WiiLinkDns;
    /// <summary>One address or name for everything instead of asking for the game's names, e.g. a server on the own network.</summary>
    public string? Address { get; init; }
    public string Domain { get; init; } = "nintendowifi.net";

    // The ports are GameSpy's and part of the protocol; a test server uses others.
    public int AccountPort { get; init; } = 80;
    public int ProfilePort { get; init; } = 29900;
    public int ListPort { get; init; } = 28910;
    public int PresencePort { get; init; } = 27900;
    public int NegotiationPort { get; init; } = 27901;

    /// <summary>Read a setting: empty = WiiLink, "dns:1.2.3.4" = another DNS server, anything else = one address for
    /// everything.</summary>
    public static WfcServer Parse(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text)) return new();
        return text.StartsWith("dns:", StringComparison.OrdinalIgnoreCase) ? new() { Dns = text[4..].Trim() } : new() { Dns = null, Address = text };
    }

    /// <summary>The list server's name carries a number made from the game's name (FUN_02181514).</summary>
    public static int ListNumber(string game)
    {
        uint h = 0;
        foreach (char c in game) h = unchecked(h * 0x9CCF9319 + char.ToLowerInvariant(c));
        return (int)(h % 20);
    }

    internal async Task<WfcAddresses> ResolveAsync(string game, CancellationToken stop)
    {
        // as in the game: 0x021A3810, 0x021A5488, 0x021A4D3C, 0x021A6948, 0x021A6718
        string[] names = [$"nas.{Domain}", $"gpcm.gs.{Domain}", $"{game}.ms{ListNumber(game)}.gs.{Domain}", $"{game}.master.gs.{Domain}", $"natneg1.gs.{Domain}"];
        var a = await Task.WhenAll(names.Select(n => LookUpAsync(Address ?? n, stop))).ConfigureAwait(false);
        return new(names[0], new(a[0], (ushort)AccountPort), new(a[1], (ushort)ProfilePort), new(a[2], (ushort)ListPort),
            new(a[3], (ushort)PresencePort), new(a[4], (ushort)NegotiationPort));
    }

    private async Task<uint> LookUpAsync(string name, CancellationToken stop)
    {
        if (IPAddress.TryParse(name, out var ip)) return Endpoint.From(ip, 1).Address;
        if (Dns is { } dns && Address is null)
        {
            var server = IPAddress.Parse(dns);
            for (int n = 0; n < 3; n++)
                if (await AskAsync(server, name, stop).ConfigureAwait(false) is var a and not 0) return a;
            throw new SocketException((int)SocketError.HostNotFound);
        }
        foreach (var found in await System.Net.Dns.GetHostAddressesAsync(name, AddressFamily.InterNetwork, stop).ConfigureAwait(false))
            return Endpoint.From(found, 1).Address;
        throw new SocketException((int)SocketError.HostNotFound);
    }

    /// <summary>One DNS question for an A record (RFC 1035); 0 = no answer in time.</summary>
    private static async Task<uint> AskAsync(IPAddress server, string name, CancellationToken stop)
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        udp.Connect(server, 53);
        var q = new MemoryStream();
        ushort id = BinaryPrimitives.ReadUInt16LittleEndian(RandomNumberGenerator.GetBytes(2));
        q.Write([(byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0]);
        foreach (string part in name.Split('.'))
        {
            q.WriteByte((byte)part.Length);
            q.Write(Encoding.ASCII.GetBytes(part));
        }
        q.Write([0, 0, 1, 0, 1]);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(2000);
        try
        {
            await udp.SendAsync(q.ToArray(), limit.Token).ConfigureAwait(false);
            while (true)
            {
                var r = await udp.ReceiveAsync(limit.Token).ConfigureAwait(false);
                if (ReadAnswer(r.Buffer, id, out uint address)) return address;
            }
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { return 0; }
        catch (SocketException) { return 0; }
    }

    /// <summary>True when <paramref name="p"/> answers question <paramref name="id"/>; the address is 0 when it has none.</summary>
    internal static bool ReadAnswer(ReadOnlySpan<byte> p, ushort id, out uint address)
    {
        address = 0;
        if (p.Length < 12 || BinaryPrimitives.ReadUInt16BigEndian(p) != id || (p[2] & 0x80) == 0) return false;
        int questions = BinaryPrimitives.ReadUInt16BigEndian(p[4..]), answers = BinaryPrimitives.ReadUInt16BigEndian(p[6..]), at = 12;
        for (int i = 0; i < questions; i++) if (!SkipName(p, ref at) || (at += 4) > p.Length) return true;
        for (int i = 0; i < answers; i++)
        {
            if (!SkipName(p, ref at) || at + 10 > p.Length) return true;
            int type = BinaryPrimitives.ReadUInt16BigEndian(p[at..]), n = BinaryPrimitives.ReadUInt16BigEndian(p[(at + 8)..]);
            at += 10;
            if (at + n > p.Length) return true;
            if (type == 1 && n == 4) { address = BinaryPrimitives.ReadUInt32BigEndian(p[at..]); return true; }
            at += n;
        }
        return true;
    }

    private static bool SkipName(ReadOnlySpan<byte> p, ref int at)
    {
        while (at < p.Length)
        {
            int n = p[at++];
            if (n == 0) return true;
            if ((n & 0xC0) == 0xC0) { at++; return at <= p.Length; }
            at += n;
        }
        return false;
    }
}

internal sealed record WfcAddresses(string AccountHost, Endpoint Account, Endpoint Profile, Endpoint List, Endpoint Presence, Endpoint Negotiation);
