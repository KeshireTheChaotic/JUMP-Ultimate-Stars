using System.Text;

namespace Jus.Net.Wfc;

/// <summary>The connection to the profile server (GameSpy's Presence): login, friends and their status, messages to
/// friends. The session lasts as long as this connection.</summary>
internal sealed class ProfileClient(Endpoint server, Func<long> clock, string token, string accountChallenge, string game, int product, int profileId) : IDisposable
{
    private const long AliveEvery = 60000, LoginLimit = 20000;

    private readonly TcpLink _tcp = new(server, clock);
    private readonly StringBuilder _in = new();
    private readonly Queue<SpyMessage> _messages = new();
    private readonly string _challenge = WfcText.Random(32);
    private readonly long _started = clock();
    private string _serverChallenge = "", _session = "";
    private long _aliveAt = clock();

    /// <summary>0 until the login is through.</summary>
    public int ProfileId { get; private set; }
    public bool Lost { get; private set; }
    /// <summary>The server refused the login.</summary>
    public string? Refused { get; private set; }
    public bool AllSent => _tcp.AllSent;

    public bool TryTake(out SpyMessage message) => _messages.TryDequeue(out message!);

    public void Poll()
    {
        if (Lost) return;
        _tcp.Poll(d => { if (_in.Length < 0x20000) _in.Append(Encoding.Latin1.GetString(d)); });
        while (SpyMessage.Take(_in) is { } m) Handle(m);
        if (ProfileId != 0 && clock() - _aliveAt >= AliveEvery)
        {
            _aliveAt = clock();
            Write(new SpyMessage("ka", ""));
        }
        if (_tcp.Closed || (ProfileId == 0 && clock() - _started > LoginLimit)) Lost = true;
    }

    private void Handle(SpyMessage m)
    {
        switch (m.Command)
        {
            case "lc" when m.Value == "1":
                _serverChallenge = m["challenge"] ?? "";
                var login = new SpyMessage("login", "").Add("challenge", _challenge).Add("authtoken", token).Add("partnerid", "11")
                    .Add("response", Proof(_challenge, _serverChallenge)).Add("firewall", "1").Add("port", "0")
                    .Add("productid", product.ToString()).Add("gamename", game).Add("namespaceid", "16").Add("sdkrevision", "3");
                // an account from another server keeps its friend code when the new one has not given it away
                if (profileId > 0) login.Add("profileid", profileId.ToString());
                Write(login.Add("id", "1"));
                break;
            case "lc" when m.Value == "2":
                if (m["proof"] != Proof(_serverChallenge, _challenge)) { Refused = "wrong proof"; return; }
                _session = m["sesskey"] ?? "";
                ProfileId = m.Number("profileid");
                break;
            case "error" when ProfileId == 0:
                Refused = $"{m["err"]} {m["errmsg"]}";
                break;
            case "ka": break;
            default: _messages.Enqueue(m); break;
        }
    }

    /// <summary>Proves that the sender knows the account server's challenge; the server answers with the two swapped.</summary>
    private string Proof(string first, string second)
    {
        string c = WfcText.Md5(accountChallenge);
        return WfcText.Md5(c + new string(' ', 48) + token + first + second + c);
    }

    /// <summary>Send a command of this session.</summary>
    public void Send(string command, string value, params (string Key, string Value)[] fields)
    {
        var m = new SpyMessage(command, value).Add("sesskey", _session);
        foreach (var (k, v) in fields) m.Add(k, v);
        Write(m);
    }

    private void Write(SpyMessage m) => _tcp.Send(m.ToBytes());

    public void Dispose()
    {
        if (ProfileId != 0 && !_tcp.Closed)
        {
            Send("logout", "");
            _tcp.Poll(static _ => { });
        }
        _tcp.Dispose();
    }
}
