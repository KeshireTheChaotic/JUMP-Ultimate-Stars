using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Jus.Net.Wfc;

namespace Jus.Net.Tests;

/// <summary>
/// A small WFC server inside the test, on loopback. It follows the rules of WiiLink's wfc-server that a client can run
/// into: what it checks before it accepts a login, a heartbeat, a match message or a question to the player list, and how
/// it rewrites addresses. Written from the protocol; it is no substitute for a try against the real one.
/// </summary>
internal sealed class TestWfcServer : IDisposable
{
    public const string Game = "testgame", Key = "Abc123";
    /// <summary>What the clients call themselves, when it is not the test game.</summary>
    public string GameName { get; init; } = Game;
    public string GameKey { get; init; } = Key;

    private readonly TcpListener _nas = Listen(), _gp = Listen(), _list = Listen();
    private readonly UdpClient _qr = new(new IPEndPoint(IPAddress.Loopback, 0)), _nat = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly CancellationTokenSource _stop = new();
    private readonly object _lock = new();
    private ulong _nextUser = 5000;
    private int _nextProfile = 1000;

    private sealed class Account { public string Id = ""; public int Profile; }
    private sealed class Online
    {
        public int Profile;
        public required NetworkStream Stream;
        public readonly HashSet<int> Added = [], Friends = [];
        public string Status = "|s|0|ss|Offline";
        public ulong Address;                                                         // from its last reservation or answer
    }
    private sealed class Listed
    {
        public required IPEndPoint At;
        public byte[] Session = [];
        public Dictionary<string, string> Keys = [];
        public bool Checked;
        public string Challenge = "";
        public uint SearchId;
        public uint Count;
        public string Pid = "";
    }

    private readonly Dictionary<string, string> _tokens = [];                         // token → "user/gsbrcd/challenge"
    private readonly Dictionary<string, Account> _accounts = [];
    private readonly Dictionary<int, Online> _online = [];
    private readonly Dictionary<ulong, Listed> _listed = [];
    private readonly Dictionary<uint, Dictionary<byte, IPEndPoint>> _pairs = [];

    /// <summary>Hide players' addresses from each other, as the real server does for different networks.</summary>
    public bool HideAddresses { get; init; } = true;
    public List<string> Errors { get; } = [];
    public List<string> Requests { get; } = [];
    public string BadName { get; init; } = "badname";

    public TestWfcServer()
    {
        Accept(_nas, Nas);
        Accept(_gp, Profile);
        Accept(_list, List);
        Loop(_qr, Presence);
        Loop(_nat, Nat);
    }

    public WfcServer Settings => new()
    {
        Dns = null, Address = "127.0.0.1", AccountPort = PortOf(_nas), ProfilePort = PortOf(_gp), ListPort = PortOf(_list),
        PresencePort = ((IPEndPoint)_qr.Client.LocalEndPoint!).Port, NegotiationPort = ((IPEndPoint)_nat.Client.LocalEndPoint!).Port,
    };

    public void Dispose()
    {
        _stop.Cancel();
        foreach (var l in new[] { _nas, _gp, _list }) l.Stop();
        _qr.Dispose();
        _nat.Dispose();
    }

    /// <summary>End a player's session, as when the server restarts.</summary>
    public void Drop(int profile)
    {
        lock (_lock)
        {
            _dropped.Add(profile.ToString());                                         // it may be asking for something at this moment
            _online[profile].Stream.Close();
        }
    }
    private readonly HashSet<string> _dropped = [];

    private static TcpListener Listen() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); return l; }
    private static int PortOf(TcpListener l) => ((IPEndPoint)l.LocalEndpoint).Port;

    private void Error(string s) { lock (_lock) Errors.Add(s); }

    private async void Accept(TcpListener l, Func<NetworkStream, Task> serve)
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await l.AcceptTcpClientAsync(_stop.Token); }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { return; }
            _ = Task.Run(async () =>
            {
                try { using (c) await serve(c.GetStream()); }
                catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
                catch (Exception e) { Error(e.ToString()); }
            });
        }
    }

    private async void Loop(UdpClient u, Action<IPEndPoint, byte[]> handle)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var r = await u.ReceiveAsync(_stop.Token);
                lock (_lock) handle(r.RemoteEndPoint, r.Buffer);
            }
            catch (SocketException) when (!_stop.IsCancellationRequested) { }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { return; }
            catch (Exception e) { Error(e.ToString()); }
        }
    }

    // ---- accounts ----

    private async Task Nas(NetworkStream s)
    {
        var text = new StringBuilder();
        var b = new byte[2048];
        string body;
        while (true)
        {
            int n = await s.ReadAsync(b, _stop.Token);
            if (n == 0) return;
            text.Append(Encoding.Latin1.GetString(b, 0, n));
            string t = text.ToString();
            int head = t.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (head < 0) continue;
            int length = int.Parse(t[..head].Split("\r\n").First(l => l.StartsWith("Content-Length:"))[15..]);
            if (t.Length < head + 4 + length) continue;
            if (!t.StartsWith("POST /ac ") || !t.Contains("\r\nHost: nas.")) Error("bad request: " + t);
            body = t[(head + 4)..];
            break;
        }
        var f = body.Split('&').Select(x => x.Split('=')).ToDictionary(x => x[0], x => WfcText.Decode(x[1])!);
        string F(string k) => f.TryGetValue(k, out var v) ? Encoding.Latin1.GetString(v) : "";
        var r = new Dictionary<string, string> { ["retry"] = "0" };
        lock (_lock)
        {
            Requests.Add(F("action"));
            if (F("action") == "acctcreate") { r["returncd"] = "002"; r["userid"] = (_nextUser++).ToString(); }
            else if (F("action") == "login" && F("gamecd").Length == 4 && ulong.TryParse(F("userid"), out _) && F("gsbrcd").Length >= 4 && F("unitcd") == "0" && f.ContainsKey("devname"))
            {
                string token = "WLNAS" + WfcText.Random(40), challenge = WfcText.Random(8);
                _tokens[token] = F("userid") + "/" + F("gsbrcd") + "/" + challenge;
                r["returncd"] = Encoding.Unicode.GetString(f["ingamesn"]) == BadName ? "040" : "001";
                r["token"] = token;
                r["challenge"] = challenge;
            }
            else r["returncd"] = "103";
        }
        string reply = string.Join('&', r.Select(x => x.Key + "=" + WfcText.Encode(Encoding.Latin1.GetBytes(x.Value)))) + "\0";
        await s.WriteAsync(Encoding.Latin1.GetBytes($"HTTP/1.0 200 OK\r\nContent-Type: text/plain\r\nContent-Length: {reply.Length}\r\n\r\n{reply}"), _stop.Token);
    }

    // ---- profiles ----

    private static void Write(Online o, SpyMessage m) { try { o.Stream.Write(m.ToBytes()); } catch (IOException) { } catch (ObjectDisposedException) { } }

    private async Task Profile(NetworkStream s)
    {
        string challenge = WfcText.Random(10);
        await s.WriteAsync(new SpyMessage("lc", "1").Add("challenge", challenge).Add("id", "1").ToBytes(), _stop.Token);
        Online? self = null;
        var text = new StringBuilder();
        var b = new byte[2048];
        try
        {
            while (await s.ReadAsync(b, _stop.Token) is var n and > 0)
            {
                text.Append(Encoding.Latin1.GetString(b, 0, n));
                while (SpyMessage.Take(text) is { } m)
                    lock (_lock)
                    {
                        if (m.Command == "login") self = Login(s, m, challenge);
                        else if (self is not null) Command(self, m);
                    }
            }
        }
        finally
        {
            lock (_lock)
                if (self is not null && _online.Remove(self.Profile))
                    foreach (int f in self.Friends)
                        if (_online.TryGetValue(f, out var o) && o.Friends.Remove(self.Profile))
                            Write(o, new SpyMessage("bm", "100").Add("f", self.Profile.ToString()).Add("msg", "|s|0|ss|Offline|ls||ip|0|p|0|qm|0"));
        }
    }

    private Online? Login(NetworkStream s, SpyMessage m, string challenge)
    {
        if (!_tokens.TryGetValue(m["authtoken"] ?? "", out string? t)) { Error("unknown token"); return null; }
        var p = t.Split('/');
        string c = WfcText.Md5(p[2]), pad = new(' ', 48);
        if (m["response"] != WfcText.Md5(c + pad + m["authtoken"] + m["challenge"] + challenge + c)) { Error("wrong response"); return null; }
        string id = p[0] + "/" + p[1];
        if (!_accounts.TryGetValue(id, out var a)) _accounts[id] = a = new() { Id = id, Profile = m.Number("profileid") is > 0 and var want ? want : _nextProfile++ };
        var o = new Online { Profile = a.Profile, Stream = s };
        _online[a.Profile] = o;
        Write(o, new SpyMessage("lc", "2").Add("sesskey", "77").Add("proof", WfcText.Md5(c + pad + m["authtoken"] + challenge + m["challenge"] + c))
            .Add("userid", "0").Add("profileid", a.Profile.ToString()).Add("uniquenick", "x").Add("lt", "y").Add("id", "1"));
        return o;
    }

    private void Command(Online o, SpyMessage m)
    {
        if (m.Command != "ka" && m["sesskey"] != "77") Error("no session key: " + m.Command);
        switch (m.Command)
        {
            case "status":
                o.Status = $"|s|{m.Value}|ss|{m["statstring"]}|ls|{m["locstring"]}|ip|0|p|0|qm|0";
                foreach (int f in o.Friends) ShowStatus(o, f);
                break;
            case "addbuddy":
                int id = m.Number("newprofileid");
                o.Added.Add(id);
                if (!_online.TryGetValue(id, out var other) || !other.Added.Contains(o.Profile)) break;
                o.Friends.Add(id);
                other.Friends.Add(o.Profile);
                foreach (var (to, about) in new[] { (o, other), (other, o) })
                {
                    Write(to, new SpyMessage("bm", "4").Add("f", about.Profile.ToString()).Add("msg", ""));
                    Write(to, new SpyMessage("bm", "1").Add("f", about.Profile.ToString()).Add("msg", "I have authorized your request to add me to your list"));
                    ShowStatus(about, to.Profile);
                }
                break;
            case "delbuddy":
                int gone = m.Number("delprofileid");
                o.Added.Remove(gone);
                o.Friends.Remove(gone);
                if (_online.TryGetValue(gone, out var g) && g.Friends.Contains(o.Profile))
                    Write(g, new SpyMessage("bm", "100").Add("f", o.Profile.ToString()).Add("msg", "|s|0|ss|Offline|ls||ip|0|p|0|qm|0"));
                break;
            case "bm":
                int target = m.Number("t");
                if (!o.Friends.Contains(target)) { Write(o, new SpyMessage("error", "").Add("err", "2305").Add("errmsg", "not friends")); break; }
                if (MatchMessage.FromText(m["msg"] ?? "", (uint)o.Profile) is not { } match) { Error("bad message " + m["msg"]); break; }
                if (match.Command is MatchCommand.Reservation or MatchCommand.Accept)
                {
                    o.Address = Code(match.ReplyTo);
                    if (!_listed.ContainsKey(o.Address)) { Error("not on the list: " + match.ReplyTo); break; }
                    Rewrite(match);
                }
                if (_online.TryGetValue(target, out var t))
                    Write(t, new SpyMessage("bm", "1").Add("f", o.Profile.ToString()).Add("msg", match.ToText()));
                else Write(o, new SpyMessage("bm", "1").Add("f", target.ToString()).Add("msg", "GPCM3vMAT\x0003" + "16"));
                break;
            case "logout": o.Stream.Close(); break;
        }
    }

    private void ShowStatus(Online of, int to)
    {
        if (_online.TryGetValue(to, out var o)) Write(o, new SpyMessage("bm", "100").Add("f", of.Profile.ToString()).Add("msg", of.Status));
    }

    // ---- presence ----

    private static ulong Code(Endpoint e) => (ulong)e.Port << 32 | e.Address;
    private static Endpoint End(IPEndPoint e) => Endpoint.From(e.Address, e.Port);

    /// <summary>What others see of a player: the search id, or the address on the same network.</summary>
    private Endpoint Seen(Listed l) => HideAddresses ? new(l.SearchId, 1) : End(l.At);

    private Listed? Find(Endpoint e) => _listed.Values.FirstOrDefault(l => Seen(l) == e);

    /// <summary>Replace the sender's address in a reservation or an acceptance.</summary>
    private void Rewrite(MatchMessage m)
    {
        int at = m.Command == MatchCommand.Reservation ? 4 : 4 + 4 * m.Body[0];
        if (!_listed.TryGetValue(Code(m.ReplyTo), out var l)) return;
        BinaryPrimitives.WriteUInt32BigEndian(m.Body.AsSpan(at), Seen(l).Address);
        BinaryPrimitives.WriteUInt32LittleEndian(m.Body.AsSpan(at + 4), Seen(l).Port);
    }

    private void Reply(IPEndPoint to, byte type, byte[] session, params byte[] body) => _qr.Send([0xFE, 0xFD, type, .. session, .. body], to);

    private void Presence(IPEndPoint from, byte[] p)
    {
        if (p.Length < 5) return;
        ulong code = Code(End(from));
        byte[] session = p[1..5];
        _listed.TryGetValue(code, out var l);
        switch (p[0])
        {
            case 3:
                var parts = Encoding.Latin1.GetString(p, 5, p.Length - 5).Split('\0');
                var keys = new Dictionary<string, string>();
                for (int i = 0; i + 1 < parts.Length; i += 2) if (parts[i].Length > 0) keys[parts[i]] = parts[i + 1];
                bool unknown = keys.GetValueOrDefault("publicip", "0") == "0";
                if (!unknown && (keys["publicip"] != ((int)BinaryPrimitives.ReverseEndianness(End(from).Address)).ToString() || keys["publicport"] != from.Port.ToString())) { Error("wrong public address"); return; }
                if (keys.GetValueOrDefault("statechanged") == "2") { _listed.Remove(code); return; }
                if (keys["gamename"] != GameName) Error("wrong game");
                if (keys.TryGetValue("dwc_pid", out string? pid) && !_online.ContainsKey(int.Parse(pid))) { if (!_dropped.Contains(pid)) Error("profile not logged in"); return; }
                if (l is null) _listed[code] = l = new() { At = from, SearchId = (uint)(100 + _listed.Count) };
                l.Session = session;
                l.Keys = keys;
                l.Pid = pid ?? "";
                if (!l.Checked || unknown)
                {
                    if (l.Challenge == "") l.Challenge = WfcText.Random(6) + "00" + End(from).Address.ToString("X8") + from.Port.ToString("X4");
                    Reply(from, 1, session, [.. Encoding.ASCII.GetBytes(l.Challenge), 0]);
                }
                break;
            case 1 when l is not null: l.Checked = true; Reply(from, 10, session); break;
            case 7: break;
            case 8: Reply(from, 8, [0, 0, 0, 0]); break;
        }
    }

    // ---- player list ----

    private async Task List(NetworkStream s)
    {
        var b = new byte[4096];
        int have = 0;
        while (await s.ReadAsync(b.AsMemory(have), _stop.Token) is var n and > 0)
        {
            have += n;
            while (have >= 2 && BinaryPrimitives.ReadUInt16BigEndian(b) is var length && have >= length)
            {
                var p = b[..length];
                b.AsSpan(length, have - length).CopyTo(b);
                have -= length;
                byte[]? reply = null;
                lock (_lock)
                    if (p[2] == 0) reply = Search(p);
                    else if (p[2] == 2) Pass(p);
                if (reply is not null) await s.WriteAsync(reply, _stop.Token);
            }
        }
    }

    private byte[] Search(byte[] p)
    {
        int at = 9;
        string Text() { int e = Array.IndexOf(p, (byte)0, at); string t = Encoding.Latin1.GetString(p, at, e - at); at = e + 1; return t; }
        if (Text() != GameName || Text() != GameName) Error("wrong game in list");
        var challenge = p[at..(at += 8)];
        string filter = Text();
        var fields = Text().Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var o = new MemoryStream();
        o.Write([127, 0, 0, 1, 0, 0, (byte)fields.Length]);
        foreach (string f in fields) { o.WriteByte(0); o.Write(Encoding.Latin1.GetBytes(f)); o.WriteByte(0); }
        o.WriteByte(0);
        foreach (var l in _listed.Values)
        {
            if (!l.Checked || !Matches(filter, l.Keys)) continue;
            var e = new byte[6];
            Seen(l).Write(e);
            o.WriteByte(0x40 | 0x10 | 0x02 | 0x20 | 0x08);
            o.Write([.. e, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
            foreach (string f in fields) { o.WriteByte(0xFF); o.Write(Encoding.Latin1.GetBytes(l.Keys.GetValueOrDefault(f, ""))); o.WriteByte(0); }
        }
        o.Write([0, 0xFF, 0xFF, 0xFF, 0xFF]);
        var data = o.ToArray();
        byte[] random = RandomNumberGenerator.GetBytes(13);
        new ListCipher(Encoding.ASCII.GetBytes(GameKey), challenge, random).Encrypt(data);
        return [5 ^ 0xEC, 0, 0, 1, 2, 3, 13 ^ 0xEA, .. random, .. data];
    }

    /// <summary>Comparisons joined by "and", with brackets around groups.</summary>
    private static bool Matches(string filter, Dictionary<string, string> keys)
    {
        foreach (string part in filter.Replace("(", "").Replace(")", "").Split(" and "))
        {
            var w = part.Trim().Split(' ', 3);
            string have = keys.GetValueOrDefault(w[0], w[0]), want = w[2].Trim('\'');
            if (!(w[1] switch { "=" => have == want, "!=" => have != want, "<" => int.Parse(have) < int.Parse(want), _ => throw new FormatException(filter) })) return false;
        }
        return true;
    }

    private void Pass(byte[] p)
    {
        var to = Find(Endpoint.Read(p.AsSpan(3)));
        var m = p[9..];
        if (to is null || !to.Checked) return;
        if (!Negotiation.Owns(m))
        {
            if (MatchMessage.FromPost(m) is not { } match) { Error("bad match message"); return; }
            if (!_listed.TryGetValue(Code(match.From), out var from) || !from.Checked || from.Pid != match.ProfileId.ToString()) { Error("sender not known: " + match.From); return; }
            if (match.Command is MatchCommand.Reservation or MatchCommand.Accept)
            {
                if (match.ReplyTo != match.From) { Error("addresses differ"); return; }
                Rewrite(match);
            }
            m = (match with { From = Seen(from) }).ToPost();
        }
        var n = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(n, ++to.Count);
        Reply(to.At, 6, to.Session, [.. n, .. m]);
        Reply(to.At, 6, to.Session, [.. n, .. m]);                                    // it repeats what is not confirmed in time
    }

    // ---- NAT negotiation ----

    private void Nat(IPEndPoint from, byte[] p)
    {
        if (p.Length < 14 || !Negotiation.Owns(p)) return;
        uint cookie = Negotiation.CookieOf(p);
        if (p[7] == 13)
        {
            var r = p[..21];
            r[7] = 14;
            _nat.Send(r, from);
            return;
        }
        if (p[7] != 0) return;
        if (!_pairs.TryGetValue(cookie, out var pair)) _pairs[cookie] = pair = [];
        _nat.Send([.. p[..7], 1, .. p[8..14], 0xFF, 0xFF, 0x6D, 0x16, 0xB5, 0x7D, 0xEA], from);
        if (p[12] != 0) pair[p[13]] = from;
        if (pair.Count < 2) return;
        foreach (byte i in new byte[] { 0, 1 })
        {
            var e = new byte[6];
            End(pair[(byte)(1 - i)]).Write(e);
            _nat.Send([.. p[..7], 5, .. p[8..12], .. e, 0x42, 0], pair[i]);
        }
    }
}
