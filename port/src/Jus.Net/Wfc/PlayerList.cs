using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Jus.Net.Wfc;

/// <param name="Address">Where the server passes messages to; the real address only when both are on one network.</param>
internal sealed record ListedPlayer(Endpoint Address, Dictionary<string, string> Keys)
{
    public string this[string key] => Keys.GetValueOrDefault(key, "");
    public uint ProfileId => uint.TryParse(this["dwc_pid"], out uint n) ? n : 0;
}

/// <summary>One question to the player list (GameSpy's server browser).</summary>
internal sealed class PlayerListQuery : IDisposable
{
    private const long Limit = 10000;

    private readonly TcpLink _tcp;
    private readonly Func<long> _clock;
    private readonly long _started;
    private readonly byte[] _key, _challenge = RandomNumberGenerator.GetBytes(8);
    private readonly MemoryStream _in = new();

    public PlayerListQuery(Endpoint server, Func<long> clock, string game, string key, string filter, params string[] fields)
    {
        _clock = clock;
        _started = clock();
        _key = Encoding.ASCII.GetBytes(key);
        _tcp = new(server, clock);
        var q = new MemoryStream();
        void Text(string s) { q.Write(Encoding.Latin1.GetBytes(s)); q.WriteByte(0); }
        q.Write([0, 0, 0, 1, 3, 0, 0, 0, 0]);                                         // length, list request, versions
        Text(game);
        Text(game);
        q.Write(_challenge);
        Text(filter);
        Text(string.Concat(fields.Select(f => "\\" + f)));
        q.Write([0, 0, 0, 0]);
        var b = q.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(b, (ushort)b.Length);
        _tcp.Send(b);
    }

    /// <summary>The players found; null when the question failed.</summary>
    public List<ListedPlayer>? Players { get; private set; }

    /// <summary>True once the question is over.</summary>
    public bool Poll()
    {
        _tcp.Poll(d => { if (_in.Length < 0x40000) _in.Write(d); });
        Players = Read(_in.GetBuffer().AsSpan(0, (int)_in.Length), _key, _challenge);
        if (Players is null && !_tcp.Closed && _clock() - _started < Limit) return false;
        _tcp.Dispose();
        return true;
    }

    public void Dispose() => _tcp.Dispose();

    /// <summary>The whole reply (FUN_02180820), or null while something is missing.</summary>
    internal static List<ListedPlayer>? Read(ReadOnlySpan<byte> raw, byte[] key, byte[] challenge)
    {
        if (raw.IsEmpty) return null;
        int head = (raw[0] ^ 0xEC) + 2;
        if (raw.Length < head) return null;
        int start = head + (raw[head - 1] ^ 0xEA);
        if (raw.Length < start) return null;
        var data = raw[start..].ToArray();
        new ListCipher(key, challenge, raw[head..start]).Decrypt(data);

        var r = new Reader(data);
        r.Skip(6);                                                                    // our own address
        var names = new string[r.Byte()];
        for (int i = 0; i < names.Length; i++) { r.Skip(1); names[i] = r.Text(); }
        for (int n = r.Byte(); n > 0; n--) r.Text();                                  // popular values
        var list = new List<ListedPlayer>();
        while (!r.Missing)
        {
            int flags = r.Byte();
            uint address = r.Long();
            if (address == 0xFFFFFFFF) return r.Missing ? null : list;
            ushort port = 0;
            if ((flags & 0x10) != 0) port = r.Short();
            if ((flags & 0x02) != 0) r.Skip(4);                                       // its address on its own network
            if ((flags & 0x20) != 0) r.Skip(2);
            if ((flags & 0x08) != 0) r.Skip(4);
            var keys = new Dictionary<string, string>();
            if ((flags & 0x40) != 0)
                foreach (string name in names) { r.Skip(1); keys[name] = r.Text(); }
            list.Add(new(new(address, port), keys));
        }
        return null;
    }

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _d = data;
        private int _at;
        public bool Missing { get; private set; }

        private ReadOnlySpan<byte> Take(int n)
        {
            if (Missing || _at + n > _d.Length) { Missing = true; return new byte[n]; }
            _at += n;
            return _d.Slice(_at - n, n);
        }

        public void Skip(int n) => Take(n);
        public int Byte() => Take(1)[0];
        public ushort Short() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));
        public uint Long() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));

        public string Text()
        {
            int n = Missing ? -1 : _d[_at..].IndexOf((byte)0);
            if (n < 0) { Missing = true; return ""; }
            string s = Encoding.Latin1.GetString(_d.Slice(_at, n));
            _at += n + 1;
            return s;
        }
    }
}

/// <summary>Messages the list server passes to another player's <see cref="Presence"/>.</summary>
internal sealed class PlayerPost(Endpoint server, Func<long> clock) : IDisposable
{
    private TcpLink? _tcp;
    private long _used;

    public void Send(Endpoint to, ReadOnlySpan<byte> message)
    {
        if (_tcp is null || _tcp.Closed) _tcp = new(server, clock);
        _used = clock();
        var p = new byte[9 + message.Length];
        BinaryPrimitives.WriteUInt16BigEndian(p, (ushort)p.Length);
        p[2] = 2;
        to.Write(p.AsSpan(3));
        message.CopyTo(p.AsSpan(9));
        _tcp.Send(p);
    }

    public void Poll()
    {
        if (_tcp is null) return;
        _tcp.Poll(static _ => { });
        if (_tcp.AllSent && clock() - _used > 20000) Dispose();
    }

    public void Dispose()
    {
        _tcp?.Dispose();
        _tcp = null;
    }
}
