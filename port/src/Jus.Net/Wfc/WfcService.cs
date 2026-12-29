using System.Net;
using System.Text;
using Jus.Game.Net;
using Jus.Game.Net.Wfc;

namespace Jus.Net.Wfc;

/// <summary>
/// The Wi-Fi service on a WiiLink WFC server (https://github.com/WiiLink24/wfc-server), written from its protocol.
/// This file has the connection, the account and the friend list; <c>WfcService.Match.cs</c> has matching and the group.
///
/// <para>Players of the port meet only players of the port: its battles use rollback and cannot run together with a DS's
/// lockstep. The list shows them under a matching version of their own, and messages between friends carry a mark.</para>
/// </summary>
public sealed partial class WfcService : IWfcService, IDisposable
{
    // The game shows the number; its own table (FUN_0219AA34) makes the message from the range.
    private const int NoName = -52100, NoAccountServer = -20100, AccountRefused = -20000, OtherProfile = -60000;
    private const int LoginLost = -61010, LoginRefused = -61020, FriendsLost = -71010, MatchLost = -81010, IdleLost = -91010;
    private const string Mark = "JUP";                                                // beside DWC's SCM / SCN in the status text

    private enum LoginStep { None, FindServer, Create, Account, Profile }

    private readonly WfcServer _server;
    private readonly Func<long> _clock;
    private readonly IPAddress? _bind;
    private readonly CancellationTokenSource _stop = new();
    private Task<WfcAddresses>? _finding;
    private WfcAddresses? _at;

    private WfcGameId? _game;
    private WfcUserData _user;
    private Memory<byte> _friends;
    private int _friendCount;

    private LoginStep _login;
    private AccountRequest? _account;
    private string _name = "";
    private ulong _userId;
    private Action<int, int>? _loginDone;
    private ProfileClient? _profile;

    private readonly record struct Shown(WfcFriendStatus Status, string Text, byte[] Data);
    private readonly Dictionary<int, Shown> _shown = [];
    private readonly HashSet<int> _onServer = [];
    private Action<int, bool>? _friendsDone;
    private Action<int, WfcFriendStatus, byte[]>? _friendStatus;
    private Action<int, int>? _friendRemoved;
    private long _friendsAt;
    private bool _friendsChanged;
    private WfcFriendStatus _ownStatus = WfcFriendStatus.Online;
    private string _ownData = "";

    /// <param name="bind">The address to use (tests: loopback).</param>
    public WfcService(WfcServer server, Func<long>? clock = null, IPAddress? bind = null)
    {
        _server = server;
        _clock = clock ?? (() => Environment.TickCount64);
        _bind = bind;
    }

    public Action<string>? Log { get; set; }

    // ---- Internet connection ----

    public int InternetState { get; private set; }

    public int LinkLevel => InternetState != 4 ? 0 : State == WfcState.Connected && _node is { } n && n.Members != 1 << n.Self ? n.LinkLevel : 3;

    public void Connect()
    {
        if (InternetState is 2 or 4 || LastError.IsError) return;
        InternetState = 2;
        _finding = null;
        _at = null;
    }

    public bool Disconnect()
    {
        Close();
        InternetState = 0;
        return true;
    }

    // ---- errors ----

    public WfcError LastError { get; private set; }

    public void ClearError()
    {
        if (LastError.Kind != WfcErrorKind.Fatal) LastError = default;
    }

    private void Fail(int code, WfcErrorKind kind, string why)
    {
        if (LastError.IsError) return;
        Log?.Invoke($"Wi-Fi: {why} ({-code})");
        LastError = new(code, kind);
        const int e = 6;                                                              // DWC's "network" class; the game only tests for 0
        if (_login != LoginStep.None)
        {
            _login = LoginStep.None;
            Take(ref _loginDone)?.Invoke(e, 0);
        }
        Take(ref _friendsDone)?.Invoke(e, _friendsChanged);
        if (State is WfcState.Matching or WfcState.Connected) FailMatch(e);
        if (kind != WfcErrorKind.Light) State = WfcState.Closed;
    }

    private static T? Take<T>(ref T? field) where T : class
    {
        var v = field;
        field = null;
        return v;
    }

    // ---- opening, login ----

    public WfcState State { get; private set; }
    public int NameCheck { get; private set; }

    public void Open(WfcUserData user, Memory<byte> friends, int friendCount, WfcGameId game)
    {
        Close();
        _user = user;
        _friends = friends;
        _friendCount = friendCount;
        _game = game;
    }

    public void Close()
    {
        StopMatch();
        _account?.Dispose();
        _account = null;
        _presence?.Stop();
        _presence = null;
        _post?.Dispose();
        _post = null;
        _profile?.Dispose();
        _profile = null;
        _port?.Dispose();
        _port = null;
        _node = null;
        _login = LoginStep.None;
        _loginDone = null;
        _friendsDone = null;
        _friendStatus = null;
        _friendRemoved = null;
        _shown.Clear();
        _onServer.Clear();
        _matchKeys.Clear();
        _early = default;
        _entryBlock = false;
        _ownData = "";
        _ownStatus = WfcFriendStatus.Online;
        NameCheck = 0;
        State = WfcState.Closed;
    }

    public void Dispose()
    {
        Close();
        _stop.Cancel();
        _stop.Dispose();
    }

    public bool Login(string name, Action<int, int> done)
    {
        if (LastError.IsError || _game is null || State != WfcState.Closed || _login != LoginStep.None) return false;
        _name = name;
        _loginDone = done;
        _login = LoginStep.FindServer;
        State = WfcState.LoggingIn;
        return true;
    }

    private void PollInternet()
    {
        if (InternetState != 2) return;
        // the list server's name needs the game's name, which is known only later; the account server's will do here
        _finding ??= _server.ResolveAsync(_game?.Name ?? "", _stop.Token);
        if (!_finding.IsCompleted) return;
        bool found = _finding.IsCompletedSuccessfully;
        _finding = null;
        InternetState = found ? 4 : 7;
        if (!found) Fail(NoName, WfcErrorKind.Disconnect, "the server's address was not found");
    }

    private void PollLogin()
    {
        switch (_login)
        {
            case LoginStep.FindServer:
                _finding ??= _server.ResolveAsync(_game!.Name, _stop.Token);
                if (!_finding.IsCompleted) return;
                if (!_finding.IsCompletedSuccessfully) { _finding = null; Fail(NoName, WfcErrorKind.Disconnect, "the server's address was not found"); return; }
                _at = _finding.Result;
                _finding = null;
                _userId = _user.HasAccount ? _user.Account.UserId : 0;
                if (_user.HasAccount) AskAccount();
                else
                {
                    _login = LoginStep.Create;
                    _account = new(_at, _clock, ("action", "acctcreate"u8.ToArray()), ("gamecd", Ascii(_game!.GameCode)), ("unitcd", "0"u8.ToArray()));
                }
                break;
            case LoginStep.Create:
                if (!_account!.Poll()) return;
                if (Answer("002") is not { } made || !ulong.TryParse(made.GetValueOrDefault("userid"), out _userId) || _userId > WfcFriendData.UserIdMask) { RefuseAccount(); return; }
                AskAccount();
                break;
            case LoginStep.Account:
                if (!_account!.Poll()) return;
                if (Answer("001", "040") is not { } a || !a.TryGetValue("token", out string? token) || !a.TryGetValue("challenge", out string? challenge)) { RefuseAccount(); return; }
                NameCheck = a["returncd"] == "040" ? 2 : 1;
                _login = LoginStep.Profile;
                _profile = new(_at!.Profile, _clock, token, challenge, _game!.Name, _game.ProductId, _user.HasProfile ? _user.ProfileId : 0);
                break;
            case LoginStep.Profile:
                if (_profile!.Refused is { } why) { Fail(LoginRefused, WfcErrorKind.CloseService, "login refused: " + why); return; }
                if (_profile.ProfileId == 0) return;
                LoggedIn();
                break;
        }
    }

    private static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);

    private Dictionary<string, string>? Answer(params string[] good)
    {
        var r = _account!.Reply;
        return r is not null && r.TryGetValue("returncd", out string? c) && good.Contains(c) ? r : null;
    }

    private void RefuseAccount()
    {
        int code = _account!.Reply is { } r && int.TryParse(r.GetValueOrDefault("returncd"), out int c) ? AccountRefused - c : NoAccountServer;
        Fail(code, WfcErrorKind.CloseService, code == NoAccountServer ? "the account server did not answer" : "the account server refused");
    }

    /// <summary>The account's name for this game: game code and player id (the end of FUN_02069A2C's text).</summary>
    private void AskAccount()
    {
        var id = _user.HasAccount ? _user.Account : _user.Local;
        var name = Encoding.Unicode.GetBytes(_name);
        _login = LoginStep.Account;
        _account = new(_at!, _clock, ("action", "login"u8.ToArray()), ("gamecd", Ascii(_game!.GameCode)), ("userid", Ascii(_userId.ToString())),
            ("gsbrcd", Ascii(_game.GameCode + WfcText.Base32(id.PlayerId, 32))), ("lang", "00"u8.ToArray()), ("unitcd", "0"u8.ToArray()),
            ("devname", name), ("ingamesn", name));
    }

    private void LoggedIn()
    {
        int id = _profile!.ProfileId;
        if (_user.HasProfile && _user.ProfileId != id) { Fail(OtherProfile, WfcErrorKind.CloseService, "the account has another profile"); return; } // FUN_021773E0
        if (!_user.HasAccount) _user.SetAccount(_userId, _user.Local.PlayerId, id);
        _port = UdpPort.TryOpen(0, _bind);
        if (_port is null) { Fail(LoginLost, WfcErrorKind.CloseService, "no UDP port"); return; }
        _node = new(_port, _clock) { LocalAddress = LocalEndpoint };
        _post = new(_at!.List, _clock);
        _presence = new(_port, _clock, _at.Presence, _game!.Name, _game.Key);
        _login = LoginStep.None;
        State = WfcState.Online;
        ShowSelf(WfcFriendStatus.Online);
        ShowOnList();
        Take(ref _loginDone)?.Invoke(0, id);
    }

    private Endpoint LocalEndpoint => new(_bind is { } b ? Endpoint.From(b, 1).Address : UdpPort.LocalAddress(), _port!.Local.Port);

    // ---- once per frame ----

    public void Process()
    {
        PollInternet();
        if (State == WfcState.LoggingIn) PollLogin();
        if (_profile is { } p)
        {
            p.Poll();
            while (_profile == p && p.TryTake(out var m)) OnProfileMessage(m);
            if (_profile != p) return;
            if (p.Lost && !LastError.IsError)
                Fail(State switch
                {
                    WfcState.LoggingIn => LoginLost,
                    _ when _friendsDone is not null => FriendsLost,
                    WfcState.Matching => MatchLost,
                    _ => IdleLost,
                }, WfcErrorKind.CloseService, "the connection to the server was lost");
        }
        if (State < WfcState.Online) return;
        PollFriends();
        PollNetwork();
    }

    private void OnProfileMessage(SpyMessage m)
    {
        switch (m.Command)
        {
            case "bm":
                int from = m.Number("f");
                string text = m["msg"] ?? "";
                if (m.Value == "100") OnStatus(from, text);
                else if (m.Value == "4" || (m.Value == "1" && text.StartsWith("I have authorized", StringComparison.Ordinal))) OnAccepted(from);
                else if (m.Value == "2" && FriendIndex(from) >= 0) _profile!.Send("authadd", "", ("fromprofileid", from.ToString()), ("sig", text));
                else if (m.Value == "1" && MatchMessage.FromText(text, (uint)from) is { } match) OnMatchMessage(match, true);
                break;
            case "error":
                Log?.Invoke($"Wi-Fi: {m["err"]} {m["errmsg"]}");
                if (m["fatal"] is not null) Fail(IdleLost, WfcErrorKind.CloseService, "the server ended the session");
                break;
        }
    }

    // ---- friends ----

    private WfcFriendData Friend(int i) => new(_friends.Slice(i * WfcFriendData.Size, WfcFriendData.Size));

    /// <summary>The place of a profile on the friend list, or -1 (FUN_02177F3C).</summary>
    private int FriendIndex(int profileId)
    {
        for (int i = 0; profileId > 0 && i < _friendCount; i++) if (Friend(i).ProfileIdFor(_user) == profileId) return i;
        return -1;
    }

    public bool FriendsIdle => _friendsDone is null;
    public Action<int>? FriendAccepted { get; set; }

    public bool UpdateFriends(Action<int, bool> done, Action<int, WfcFriendStatus, byte[]>? status, Action<int, int>? removed)
    {
        if (LastError.IsError || State < WfcState.Online || _friendsDone is not null) return false;
        _friendsDone = done;
        _friendStatus = status;
        _friendRemoved = removed;
        _friendsChanged = false;
        _friendsAt = 0;
        return true;
    }

    private void PollFriends()
    {
        if (_friendsDone is null) return;
        if (_friendsAt == 0)
        {
            _friendsAt = _clock();
            RemoveDoubles();
            // Friends exchanged before they had a profile (type 1) stay as they are: a WiiLink server does not tell which
            // profile such an id belongs to, and neither did the port find another way to learn it.
            for (int i = 0; i < _friendCount; i++)
                if (Friend(i).ProfileIdFor(_user) is > 0 and var id && _onServer.Add(id)) _profile!.Send("addbuddy", "", ("newprofileid", id.ToString()), ("reason", ""));
            return;
        }
        // who is online answers at once; give the answers a moment, so that the list is complete when the game goes on
        if (_profile!.AllSent && _clock() - _friendsAt >= 700) Take(ref _friendsDone)!(0, _friendsChanged);
    }

    /// <summary>FUN_02177AD0: of two entries for one person the first stays and takes over what the second knew.</summary>
    private void RemoveDoubles()
    {
        for (int i = 0; i < _friendCount; i++)
        {
            int id = Friend(i).ProfileIdFor(_user);
            for (int j = i + 1; id > 0 && j < _friendCount; j++)
            {
                if (Friend(j).ProfileIdFor(_user) != id) continue;
                bool mutual = Friend(i).IsMutual || Friend(j).IsMutual;
                if (mutual || Friend(j).Type == WfcFriendType.ProfileId) Friend(i).SetProfileId(id, mutual);
                Friend(j).Clear();
                _friendsChanged = true;
                _friendRemoved?.Invoke(j, i);
            }
        }
    }

    private void OnAccepted(int id)
    {
        int i = FriendIndex(id);
        if (i < 0 || Friend(i).IsMutual) return;
        Friend(i).SetProfileId(id, true);
        _friendsChanged = true;
        if (FriendsIdle) FriendAccepted?.Invoke(i);                                   // FUN_02177E54
        var s = _shown.GetValueOrDefault(id);
        _friendStatus?.Invoke(i, s.Status, s.Data ?? []);
    }

    /// <summary>"|s|number|ss|text|ls|data|…"</summary>
    private void OnStatus(int id, string text)
    {
        var p = text.Split('|');
        string Part(string key)
        {
            for (int i = 1; i + 1 < p.Length; i += 2) if (p[i] == key) return p[i + 1];
            return "";
        }
        var status = int.TryParse(Part("s"), out int n) && n is >= 0 and <= 6 ? (WfcFriendStatus)n : WfcFriendStatus.Offline;
        string shown = Part("ss");
        // a DS in a group of its own looks busy: its group is no place for the port
        if (status is WfcFriendStatus.Hosting && WfcText.Field(shown, Mark) is null) status = WfcFriendStatus.Playing;
        var data = status == WfcFriendStatus.Offline ? [] : WfcText.Decode(Part("ls")) ?? [];
        _shown[id] = new(status, shown, data);
        if (FriendIndex(id) is >= 0 and var friend) _friendStatus?.Invoke(friend, status, data);
    }

    public void DeleteFriend(WfcFriendData friend)
    {
        if (_profile is { ProfileId: not 0 } && friend.ProfileIdFor(_user) is > 0 and var id && _onServer.Remove(id))
        {
            _profile.Send("delbuddy", "", ("delprofileid", id.ToString()));
            _shown.Remove(id);
        }
        friend.Clear();
    }

    public bool SetOwnData(ReadOnlySpan<byte> data)
    {
        string s = WfcText.Encode(data);
        if (State < WfcState.Online || s.Length > 0xFF) return false;
        _ownData = s;
        ShowSelf(_ownStatus);
        return true;
    }

    /// <summary>Tell friends what this player does.</summary>
    private void ShowSelf(WfcFriendStatus status)
    {
        _ownStatus = status;
        string text = $"/{Mark}/{GroupNode.Version}";
        if (status == WfcFriendStatus.Hosting) text = $"/SCM/{_others}/SCN/{int.PopCount(_announced)}" + text;
        _profile?.Send("status", ((int)status).ToString(), ("statstring", text), ("locstring", _ownData));
    }

    /// <summary>For tests: a raw command, as another client would send it.</summary>
    internal void SendAsDs(string command, string value, params (string, string)[] fields) => _profile!.Send(command, value, fields);

    public WfcFriendStatus GetFriend(WfcFriendData friend, out int maxEntry, out int entry, out byte[] data)
    {
        maxEntry = entry = 0;
        data = [];
        if (!_shown.TryGetValue(friend.ProfileIdFor(_user), out var s)) return WfcFriendStatus.Offline;
        data = s.Data;
        if (s.Status == WfcFriendStatus.Hosting)
        {
            maxEntry = int.TryParse(WfcText.Field(s.Text, "SCM"), out int m) ? m : 0;
            entry = int.TryParse(WfcText.Field(s.Text, "SCN"), out int n) ? n : 0;
        }
        return s.Status;
    }
}
