using System.Text;

namespace Jus.Net.Wfc;

/// <summary>One request to the account server (NAS): an HTTP form whose values are Base64, as the game sends it
/// (FUN_02172A90 / FUN_02173420). Plain HTTP: the servers only offer the DS's outdated encryption beside it.</summary>
internal sealed class AccountRequest : IDisposable
{
    private const long Limit = 15000;

    private readonly TcpLink _tcp;
    private readonly Func<long> _clock;
    private readonly long _started;
    private readonly MemoryStream _reply = new();

    public AccountRequest(WfcAddresses at, Func<long> clock, params (string Key, byte[] Value)[] fields)
    {
        _clock = clock;
        _started = clock();
        _tcp = new(at.Account, clock);
        string body = string.Join('&', fields.Select(f => f.Key + "=" + WfcText.Encode(f.Value)));
        _tcp.Send(Encoding.ASCII.GetBytes($"POST /ac HTTP/1.0\r\nContent-type: application/x-www-form-urlencoded\r\nHost: {at.AccountHost}\r\nContent-Length: {body.Length}\r\n\r\n{body}"));
    }

    /// <summary>The server's answer, once <see cref="Poll"/> returned true; null = none.</summary>
    public Dictionary<string, string>? Reply { get; private set; }

    /// <summary>True once the request is over.</summary>
    public bool Poll()
    {
        _tcp.Poll(d => { if (_reply.Length < 0x10000) _reply.Write(d); });
        Reply = Read(Encoding.Latin1.GetString(_reply.GetBuffer(), 0, (int)_reply.Length), _tcp.Closed);
        if (Reply is null && !_tcp.Closed && _clock() - _started < Limit) return false;
        _tcp.Dispose();
        return true;
    }

    private static Dictionary<string, string>? Read(string s, bool closed)
    {
        int split = s.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (split < 0) return null;
        string head = s[..split], body = s[(split + 4)..];
        var lines = head.Split("\r\n");
        if (lines[0].Split(' ') is not [_, "200", ..]) return closed ? [] : null;
        foreach (string l in lines)
            if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase) && int.TryParse(l[15..], out int n))
            {
                if (body.Length < n) return null;
                body = body[..n];
                closed = true;
            }
        if (!closed) return null;
        var r = new Dictionary<string, string>();
        foreach (string f in body.TrimEnd('\0', '\r', '\n').Split('&'))
            if (f.IndexOf('=') is var e and > 0 && WfcText.Decode(Uri.UnescapeDataString(f[(e + 1)..])) is { } v)
                r[f[..e]] = Encoding.Latin1.GetString(v);
        return r;
    }

    public void Dispose() => _tcp.Dispose();
}
