using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Jus.Net.Wfc;

/// <summary>
/// This machine's entry on the player list (GameSpy's QR2): a heartbeat with its keys, a sign of life, and messages other
/// players send through the server. It shares the UDP port with the group.
/// </summary>
internal sealed class Presence(IUdpPort port, Func<long> clock, Endpoint server, string game, string key)
{
    private const long BeatEvery = 60000, AliveEvery = 20000, RetryEvery = 2000;
    private const byte Challenge = 1, Heartbeat = 3, Message = 6, MessageAck = 7, KeepAlive = 8, Registered = 10;

    private readonly byte[] _session = RandomNumberGenerator.GetBytes(4);
    private readonly Queue<byte[]> _messages = new();
    private readonly HashSet<uint> _seen = [];
    private List<(string Key, string Value)> _keys = [];
    private long _beatAt, _aliveAt;
    private bool _started;

    /// <summary>The server knows this machine; others can find it and send to it.</summary>
    public bool IsRegistered { get; private set; }
    /// <summary>This machine's address as the server sees it.</summary>
    public Endpoint Public { get; private set; }

    public static bool Owns(ReadOnlySpan<byte> packet) => packet.Length >= 7 && packet[0] == 0xFE && packet[1] == 0xFD;

    /// <summary>Show these keys from now on.</summary>
    public void Set(IEnumerable<(string, string)> keys)
    {
        _keys = [.. keys];
        _started = true;
        Beat(1);
    }

    public void Stop()
    {
        if (_started) Beat(2);
        _started = IsRegistered = false;
    }

    public bool TryTake(out byte[] message) => _messages.TryDequeue(out message!);

    public void Poll()
    {
        if (!_started) return;
        long now = clock();
        if (now - _beatAt >= (IsRegistered ? BeatEvery : RetryEvery)) Beat(0);
        if (now - _aliveAt >= AliveEvery)
        {
            _aliveAt = now;
            Send(KeepAlive, []);
        }
    }

    public void Handle(Endpoint from, ReadOnlySpan<byte> p)
    {
        if (from != server || !Owns(p)) return;
        var body = p[7..];
        switch (p[2])
        {
            case Challenge when body.Length is > 1 and < 0x42 && body[^1] == 0:
                // "6 random characters, 00, address and port in hex"
                string c = Encoding.ASCII.GetString(body[..^1]);
                bool moved = false;
                if (c.Length >= 20 && uint.TryParse(c.AsSpan(8, 8), System.Globalization.NumberStyles.HexNumber, null, out uint a)
                    && ushort.TryParse(c.AsSpan(16, 4), System.Globalization.NumberStyles.HexNumber, null, out ushort q))
                {
                    moved = Public != new Endpoint(a, q);
                    Public = new(a, q);
                }
                Send(Challenge, Encoding.ASCII.GetBytes(Answer(body[..^1].ToArray()) + "\0"));
                if (moved) Beat(1);
                break;
            case Registered:
                IsRegistered = !Public.IsEmpty;
                break;
            case Message when body.Length > 4:
                uint n = BinaryPrimitives.ReadUInt32BigEndian(body);
                Send(MessageAck, body[..4]);
                if (_seen.Add(n) && _messages.Count < 64) _messages.Enqueue(body[4..].ToArray());
                break;
        }
    }

    private void Beat(int changed)
    {
        _beatAt = clock();
        var s = new StringBuilder();
        void Put(string k, string v) => s.Append(k).Append('\0').Append(v).Append('\0');
        if (Public.IsEmpty) { Put("publicip", "0"); Put("publicport", "0"); }
        else
        {
            // a DS prints the address as it lies in its memory
            Put("publicip", ((int)BinaryPrimitives.ReverseEndianness(Public.Address)).ToString());
            Put("publicport", Public.Port.ToString());
        }
        Put("natneg", "1");
        if (changed != 0) Put("statechanged", changed.ToString());
        Put("gamename", game);
        foreach (var (k, v) in _keys) Put(k, v);
        s.Append('\0');
        Send(Heartbeat, Encoding.Latin1.GetBytes(s.ToString()));
    }

    private void Send(byte type, ReadOnlySpan<byte> body)
    {
        var p = new byte[5 + body.Length];
        p[0] = type;
        _session.CopyTo(p, 1);
        body.CopyTo(p.AsSpan(5));
        port.Send(server, p);
    }

    /// <summary>FUN_0218D80C: RC4 with the input mixed into its index (FUN_0218D890), then ordinary Base64 (FUN_0218D964).</summary>
    private string Answer(byte[] c)
    {
        var s = new byte[256];
        for (int i = 0; i < 256; i++) s[i] = (byte)i;
        byte x = 0, y = 0;
        for (int i = 0; i < 256; i++)
        {
            y += (byte)(s[i] + key[i % key.Length]);
            (s[i], s[y]) = (s[y], s[i]);
        }
        y = 0;
        for (int i = 0; i < c.Length; i++)
        {
            x += (byte)(c[i] + 1);
            y += s[x];
            (s[x], s[y]) = (s[y], s[x]);
            c[i] ^= s[(byte)(s[x] + s[y])];
        }
        // it fills the last group with zero bits instead of '='
        return Convert.ToBase64String([.. c, .. new byte[(3 - c.Length % 3) % 3]]);
    }
}
