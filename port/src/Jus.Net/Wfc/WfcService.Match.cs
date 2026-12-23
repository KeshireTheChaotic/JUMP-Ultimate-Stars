using System.Buffers.Binary;
using System.Security.Cryptography;
using Jus.Game.Net;
using Jus.Game.Net.Wfc;

namespace Jus.Net.Wfc;

/// <summary>
/// Matching and the group.
///
/// <para>One machine hosts a <see cref="GroupNode"/>. A machine that wants in asks the host (<see cref="MatchMessage"/>
/// Reservation), gets a ticket (Accept), and the two open the way through their routers (<see cref="Negotiation"/>).
/// Strangers: everybody hosts and searches at once; a machine that is alone moves into a group it finds, and of two that
/// are alone the one with the higher profile id moves. Friends: the host waits, the friend asks.</para>
/// </summary>
public sealed partial class WfcService
{
    /// <summary>Stands where a DS shows DWC's matching version, so neither finds the other.</summary>
    private static int MatchingVersion => 1000 + GroupNode.Version;
    private const int CannotConnect = -86420, GroupFull = -80430;
    private const uint AnybodyType = 0, FriendGroupType = 3;                          // DWC's match types
    private const long PendingLimit = 25000;

    private enum Mode { None, Anybody, Host, Join }
    private enum Note : byte { Game = 0, Start = 1, Identity = 2, GamePart = 3 }      // first byte of a reliable message
    private enum Packet : byte { Game = 0, Rollback = 1, Ping = 2, Pong = 3 }         // … of a datagram

    /// <summary>This machine on its way into a group.</summary>
    private sealed class Approach(uint profile, Endpoint to, bool friend, long now)
    {
        public readonly uint Profile = profile;
        public readonly bool Friend = friend;
        public readonly long Started = now;
        public Endpoint To = to, Local;
        public Negotiation? Way;
        public ulong Ticket;
        public long SentAt = long.MinValue / 2;
        public bool Asked;
    }

    private IUdpPort? _port;
    private GroupNode? _node;
    private Presence? _presence;
    private PlayerPost? _post;

    private Mode _mode;
    private int _others;
    private string _filter = "";
    private readonly List<(string Key, string Value)> _matchKeys = [];
    private (bool On, int Entries, int Limit, long From) _early;
    private bool _entryBlock;
    private bool _cancelled;
    private WfcMatched? _matched;
    private WfcJoined? _joined;
    private Action<int>? _joining;

    private ulong _ticket;
    private readonly Dictionary<uint, long> _pending = [];                            // guests on their way, by profile
    private readonly List<Negotiation> _ways = [];
    private Approach? _approach;
    private PlayerListQuery? _query;
    private long _searchAt;

    // the group
    private readonly uint[] _profiles = new uint[GroupNode.MaxMachines];
    private readonly long[] _heard = new long[GroupNode.MaxMachines];
    private readonly int[] _silence = new int[GroupNode.MaxMachines];
    private readonly MemoryStream?[] _parts = new MemoryStream?[GroupNode.MaxMachines];
    private readonly Queue<(int Aid, byte[] Data)> _held = new(), _rollback = new();
    private int _announced, _shut, _expelled;                                         // aids: known to the game, cut off here, put out
    private byte[] _taken = [];

    // ---- requests ----

    public void SetMatchKey(string key, string value)
    {
        _matchKeys.RemoveAll(k => k.Key == key);
        _matchKeys.Add((key, value));
        if (State >= WfcState.Online) ShowOnList();
    }

    public void SetEarlyStart(bool on, int entries, int milliseconds) => _early = (on, entries, milliseconds, _clock());

    public int EarlyStart(out long elapsedMilliseconds)
    {
        elapsedMilliseconds = _early.On ? _clock() - _early.From : 0;
        return !_early.On ? -1 : elapsedMilliseconds >= _early.Limit ? 1 : 0;
    }

    public void SetEntryBlock(bool on) => _entryBlock = on;

    public bool ConnectToAnybody(int others, string filter, WfcMatched done)
    {
        if (!Begin(Mode.Anybody, others)) return false;
        _matched = done;
        _filter = filter;
        _searchAt = 0;
        if (_early.On) _early.From = _clock();
        OpenGroup();
        ShowSelf(WfcFriendStatus.MatchingAnybody);
        ShowOnList();
        return true;
    }

    public bool Host(int others, WfcJoined joined, Action<int>? joining)
    {
        if (!Begin(Mode.Host, others)) return false;
        _joined = joined;
        _joining = joining;
        OpenGroup();
        ShowSelf(WfcFriendStatus.Hosting);
        ShowOnList();
        return true;
    }

    public bool Join(int friend, WfcJoined joined)
    {
        int profile = (uint)friend < (uint)_friendCount ? Friend(friend).ProfileIdFor(_user) : 0;
        if (profile <= 0 || !Begin(Mode.Join, GroupNode.MaxMachines - 1)) return false;
        _joined = joined;
        ShowSelf(WfcFriendStatus.MatchingFriends);
        ShowOnList();
        _approach = new((uint)profile, default, true, _clock());
        return true;
    }

    private bool Begin(Mode mode, int others)
    {
        if (LastError.IsError || State != WfcState.Online || _mode != Mode.None) return false;
        _mode = mode;
        _others = Math.Clamp(others, 1, GroupNode.MaxMachines - 1);
        State = WfcState.Matching;
        return true;
    }

    private void OpenGroup()
    {
        _node!.Host(_others + 1);
        _ticket = BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(8)) | 1;
        _node.Ticket = _ticket;
        _pending.Clear();
    }

    public bool CanCancel => !LastError.IsError && State == WfcState.Matching && !_cancelled;

    public bool Cancel()
    {
        if (!CanCancel) return false;
        return _cancelled = true;
    }

    public int CloseAll()
    {
        if (LastError.IsError || State is not (WfcState.Matching or WfcState.Connected)) return -1;
        int left = _announced;
        LeaveGroup(true);
        return left != 0 ? 0 : 1;
    }

    public int CloseConnection(int aid)
    {
        if (LastError.IsError || State is not (WfcState.Matching or WfcState.Connected)) return -1;
        if (!IsMember(aid) || aid == SelfAid) return -2;
        if (SelfAid == 0)
        {
            _expelled |= 1 << aid;
            _node!.Expel(aid);
        }
        else if (aid == 0) LeaveGroup(true);
        else
        {
            _shut |= 1 << aid;
            Lose(aid, true);
        }
        return 0;
    }

    public WfcClosed? Closed { get; set; }

    // ---- the group, as the game sees it ----

    public int SelfAid => State == WfcState.Connected || _mode == Mode.Host ? Math.Max(_node!.Self, 0) : 0;
    public int MemberMask => State == WfcState.Connected ? _announced | 1 << SelfAid : 0;
    public int MemberCount => int.PopCount(MemberMask);
    public bool IsMember(int aid) => (uint)aid < GroupNode.MaxMachines && (MemberMask >> aid & 1) != 0;
    public int FriendOf(int aid) => (uint)aid < GroupNode.MaxMachines ? FriendIndex((int)_profiles[aid]) : -1;
    public uint GroupId => _node?.GroupId ?? 0;

    public WfcReceived? Received { get; set; }
    public Action<int>? ReceiveTimeout { get; set; }
    public Action<int, int>? Ponged { get; set; }

    public void SetReceiveTimeout(int aid, int milliseconds)
    {
        if ((uint)aid >= GroupNode.MaxMachines) return;
        _silence[aid] = milliseconds;
        _heard[aid] = _clock();
    }

    public int SendReliable(int aids, ReadOnlySpan<byte> data)
    {
        aids &= _announced;
        if (aids == 0) return 0;
        const int most = GroupNode.MaxMessage - 1;
        Span<byte> m = stackalloc byte[GroupNode.MaxMessage];
        do
        {
            int n = Math.Min(data.Length, most);
            m[0] = (byte)(data.Length > most ? Note.GamePart : Note.Game);
            data[..n].CopyTo(m[1..]);
            _node!.SendReliable(aids, m[..(n + 1)]);
            data = data[n..];
        }
        while (!data.IsEmpty);
        return aids;
    }

    public int SendUnreliable(int aids, ReadOnlySpan<byte> data)
    {
        aids &= _announced;
        for (int aid = 0; aid < GroupNode.MaxMachines; aid++) if ((aids >> aid & 1) != 0) SendPacket(aid, Packet.Game, data);
        return aids;
    }

    public void Send(int peer, ReadOnlySpan<byte> packet)
    {
        if ((_announced >> peer & 1) != 0) SendPacket(peer, Packet.Rollback, packet);
    }

    public bool TryReceive(out int peer, out ReadOnlySpan<byte> packet)
    {
        bool any = _rollback.TryDequeue(out var p);
        peer = p.Aid;
        packet = _taken = p.Data ?? [];
        return any;
    }

    public bool Ping(int aid)
    {
        if ((_announced >> aid & 1) == 0) return false;
        Span<byte> t = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(t, _clock());
        SendPacket(aid, Packet.Ping, t);
        return true;
    }

    private void SendPacket(int aid, Packet type, ReadOnlySpan<byte> data)
    {
        Span<byte> p = stackalloc byte[1 + data.Length];
        p[0] = (byte)type;
        data.CopyTo(p[1..]);
        _node!.SendDatagram(aid, p);
    }

    // ---- once per frame ----

    private void PollNetwork()
    {
        while (_port is { } port && port.TryReceive(out var from, out var p))
        {
            if (Presence.Owns(p)) _presence!.Handle(from, p);
            else if (Negotiation.Owns(p))
            {
                uint cookie = Negotiation.CookieOf(p);
                if (_approach?.Way is { } w && w.Cookie == cookie) w.Handle(from, p);
                foreach (var x in _ways) if (x.Cookie == cookie) x.Handle(from, p);
            }
            else
            {
                foreach (var x in _ways) if (from == x.Peer || from == x.Seen) x.Finish(true); // the guest got through
                _node!.Handle(from, p);
            }
        }
        _presence!.Poll();
        while (_presence is { } q && q.TryTake(out var post))
        {
            if (Negotiation.Owns(post)) OnInvitation(post);
            else if (MatchMessage.FromPost(post) is { } m) OnMatchMessage(m, false);
        }
        if (_presence is null) return;
        _post!.Poll();
        _node!.Poll();
        PollGroup();
        if (_node is null || State < WfcState.Online) return;
        PollMatch();
    }

    private void PollMatch()
    {
        long now = _clock();
        foreach (var w in _ways) w.Poll();
        _ways.RemoveAll(static w => w.IsOver);
        foreach (var (id, at) in _pending) if (now - at > PendingLimit) _pending.Remove(id);
        if (_cancelled)
        {
            var (mode, matched, joined) = (_mode, _matched, _joined);
            LeaveGroup(true);
            matched?.Invoke(0, true);
            joined?.Invoke(0, true, true, mode == Mode.Host, -1);
            return;
        }
        if (_node!.Self == 0) _node.EntryOpen = Accepts;
        if (_approach is not null) PollApproach(now);
        else if (_mode == Mode.Join && State == WfcState.Matching && _node.State == CommNetState.Failed) ApproachFailed(DenyReason.None);
        else if (_mode == Mode.Anybody && State == WfcState.Matching)
        {
            if (_node.State == CommNetState.Failed) SearchAgain(now);                 // the host went before the start
            else if (_node.Self == 0) PollSearch(now);
        }
    }

    /// <summary>Strangers: look for a group while nobody has come to this one; start when it is full.</summary>
    private void PollSearch(long now)
    {
        int here = int.PopCount(_node!.Members);
        if (here > _others || (here > 1 && EarlyStart(out _) == 1 && here >= _early.Entries))
        {
            _node.SendReliable(~0, [(byte)Note.Start]);
            Start();
            return;
        }
        if (here > 1 || _pending.Count > 0) { _query?.Dispose(); _query = null; return; }
        if (_query is null)
        {
            if (now < _searchAt || !_presence!.IsRegistered) return;
            string condition = $"dwc_mver = {MatchingVersion} and dwc_pid != {_profile!.ProfileId} and maxplayers = {_others} and numplayers < {_others}"
                + $" and dwc_mtype = {AnybodyType} and dwc_hoststate = 2 and dwc_suspend = 0" + (_filter.Length > 0 ? $" and ({_filter})" : "");
            _query = new(_at!.List, _clock, _game!.Name, _game.Key, condition, "dwc_pid", "numplayers");
        }
        if (!_query.Poll()) return;
        var found = _query.Players;
        _query = null;
        _searchAt = now + 2500 + RandomNumberGenerator.GetInt32(2000);
        uint self = (uint)_profile!.ProfileId;
        var best = found?.Where(f => f.ProfileId != 0 && f.ProfileId != self && (f["numplayers"] != "0" || f.ProfileId < self))
            .OrderByDescending(f => int.TryParse(f["numplayers"], out int n) ? n : 0).ThenBy(f => f.ProfileId).FirstOrDefault();
        if (best is null) return;
        _approach = new(best.ProfileId, best.Address, false, now);
        ShowOnList();
    }

    private void SearchAgain(long now)
    {
        _approach?.Way?.Finish(false);
        _approach = null;
        ForgetGroup();
        OpenGroup();
        _searchAt = now + 500 + RandomNumberGenerator.GetInt32(2500);
        ShowOnList();
    }

    // ---- towards a host ----

    private void PollApproach(long now)
    {
        var a = _approach!;
        if (_node!.State == CommNetState.Joined)
        {
            a.Way?.Finish(true);
            _approach = null;
            return;                                                                   // PollGroup goes on when everybody is known
        }
        if (_node.State == CommNetState.Failed || now - a.Started > Negotiation.Limit)
        {
            ApproachFailed(_node.Failure == CommNetFailure.Full ? DenyReason.Full : DenyReason.None);
            return;
        }
        if (!_presence!.IsRegistered) return;
        if (a.Way is null)
        {
            if (now - a.Started > 12000 && a.Asked) { ApproachFailed(DenyReason.None); return; }
            if (now - a.SentAt < 3000) return;
            a.SentAt = now;
            a.Asked = true;
            Post(a.Profile, a.To, a.Friend, MatchCommand.Reservation, MatchMessage.Reservation(a.Friend ? FriendGroupType : AnybodyType, _presence.Public));
            return;
        }
        a.Way.Poll();
        if (now - a.SentAt >= 3000 && a.Way.Peer.IsEmpty)
        {
            a.SentAt = now;
            _post!.Send(a.To, Negotiation.Invitation(a.Way.Cookie));
            if (a.To.Address == _presence.Public.Address) Post(a.Profile, a.To, a.Friend, MatchCommand.TellAddress, MatchMessage.TellAddress(LocalEndpoint));
        }
        foreach (var at in (ReadOnlySpan<Endpoint>)[a.Way.Peer, a.Way.Seen, a.Local])
        {
            if (at.IsEmpty) continue;
            if (_node.State == CommNetState.Joining) _node.AddHostAddress(at);
            else
            {
                _node.Ticket = a.Ticket;
                _node.Join(at);
            }
        }
    }

    private void ApproachFailed(DenyReason why)
    {
        if (_mode == Mode.Anybody) { SearchAgain(_clock()); return; }
        _approach?.Way?.Finish(false);
        bool full = why is DenyReason.Full or DenyReason.Closed or DenyReason.Locked or DenyReason.Condition;
        Fail(full ? GroupFull : CannotConnect, full ? WfcErrorKind.Light : WfcErrorKind.CloseService, full ? $"the group cannot be joined ({why})" : "no way to the host was found");
    }

    // ---- messages between machines that are not in one group yet ----

    private void Post(uint profile, Endpoint to, bool friend, MatchCommand command, byte[] body)
    {
        var m = new MatchMessage(command, (uint)_profile!.ProfileId, _presence!.Public, body);
        if (friend) _profile.Send("bm", "1", ("t", profile.ToString()), ("msg", m.ToText()));
        else _post!.Send(to, m.ToPost());
    }

    private bool Accepts => _mode switch
    {
        Mode.Host => !_entryBlock,
        Mode.Anybody => State == WfcState.Matching && _approach is null,
        _ => false,
    };

    private void OnMatchMessage(MatchMessage m, bool friend)
    {
        if (State < WfcState.Online || m.ProfileId == 0) return;
        switch (m.Command)
        {
            case MatchCommand.Reservation:
                var why = !m.IsOurs ? DenyReason.Condition
                    : _node!.Self != 0 || !Accepts || (_mode == Mode.Host) != friend ? DenyReason.Locked
                    : int.PopCount(_node.Members) + _pending.Count(p => p.Key != m.ProfileId) > _others ? DenyReason.Full : DenyReason.None;
                if (why != DenyReason.None) { Post(m.ProfileId, m.ReplyTo, friend, MatchCommand.Deny, MatchMessage.Deny(why)); return; }
                bool first = !_pending.ContainsKey(m.ProfileId);
                _pending[m.ProfileId] = _clock();
                Post(m.ProfileId, m.ReplyTo, friend, MatchCommand.Accept, MatchMessage.Accept(_presence!.Public, (uint)_profile!.ProfileId, _ticket));
                if (first && _mode == Mode.Host) _joining?.Invoke(FriendIndex((int)m.ProfileId));
                break;
            case MatchCommand.Accept when _approach is { Way: null } a && a.Profile == m.ProfileId:
                if (!m.IsOurs) { ApproachFailed(DenyReason.Condition); return; }
                a.To = m.ReplyTo;
                a.Ticket = m.Ticket;
                a.SentAt = long.MinValue / 2;
                a.Way = new(_port!, _clock, _at!.Negotiation, _game!.Name, BinaryPrimitives.ReadUInt32LittleEndian(RandomNumberGenerator.GetBytes(4)) | 1, false);
                break;
            case MatchCommand.Deny when _approach is { } a && a.Profile == m.ProfileId:
                ApproachFailed(m.Reason == DenyReason.None ? DenyReason.Closed : m.Reason);
                break;
            case MatchCommand.TellAddress:
                if (_approach is { } b && b.Profile == m.ProfileId) b.Local = m.LocalAddress;
                else if (_pending.ContainsKey(m.ProfileId)) Post(m.ProfileId, m.ReplyTo, friend, MatchCommand.TellAddress, MatchMessage.TellAddress(LocalEndpoint));
                break;
        }
    }

    /// <summary>A guest asks this host to open the way. The message does not say who it is from; it only counts while guests
    /// are expected.</summary>
    private void OnInvitation(byte[] p)
    {
        if (p.Length != 10 || _pending.Count == 0 || _ways.Count >= GroupNode.MaxMachines) return;
        uint cookie = BinaryPrimitives.ReadUInt32BigEndian(p.AsSpan(6));
        if (_ways.Exists(w => w.Cookie == cookie)) return;
        _ways.Add(new(_port!, _clock, _at!.Negotiation, _game!.Name, cookie, true));
    }

    // ---- the group ----

    private void PollGroup()
    {
        long now = _clock();
        while (_node is { } n && n.TryTake(out var e))
            switch (e.Kind)
            {
                case CommEventKind.Joined:
                    _heard[e.Aid] = now;
                    var id = new byte[5];
                    id[0] = (byte)Note.Identity;
                    BinaryPrimitives.WriteUInt32LittleEndian(id.AsSpan(1), (uint)_profile!.ProfileId);
                    n.SendReliable(1 << e.Aid, id);
                    break;
                case CommEventKind.Left: Lose(e.Aid, (_expelled >> e.Aid & 1) != 0); break;
                case CommEventKind.Data: OnNote(e.Aid, e.Data); break;
            }
        if (_node is null || State < WfcState.Matching) return;
        while (_node.TryReceive(out int aid, out var p))
        {
            if (p.IsEmpty || (_shut >> aid & 1) != 0) continue;
            _heard[aid] = now;
            var body = p[1..];
            switch ((Packet)p[0])
            {
                case Packet.Game: Deliver(aid, body); break;
                case Packet.Rollback when _rollback.Count < 1024: _rollback.Enqueue((aid, body.ToArray())); break;
                case Packet.Ping: SendPacket(aid, Packet.Pong, body); break;
                case Packet.Pong when body.Length == 8: Ponged?.Invoke((int)(now - BinaryPrimitives.ReadInt64LittleEndian(body)), aid); break;
            }
            if (_node is null) return;
        }
        if (_mode == Mode.Join && State == WfcState.Matching && _node.State == CommNetState.Joined && EveryoneKnown) Start();
        if (State != WfcState.Connected) return;
        if (_node.State == CommNetState.Failed) { LeaveGroup(false); return; }
        while (State == WfcState.Connected && _held.TryDequeue(out var h)) Received?.Invoke(h.Aid, h.Data);
        for (int aid = 0; aid < GroupNode.MaxMachines && State == WfcState.Connected; aid++)
        {
            if ((_announced >> aid & 1) == 0 || _silence[aid] == 0 || now - _heard[aid] < _silence[aid]) continue;
            _heard[aid] = now;
            ReceiveTimeout?.Invoke(aid);
        }
    }

    /// <summary>Every member has said who it is.</summary>
    private bool EveryoneKnown
    {
        get
        {
            for (int m = _node!.Members & ~(1 << _node.Self); m != 0; m &= m - 1) if (_profiles[int.TrailingZeroCount(m)] == 0) return false;
            return true;
        }
    }

    private void OnNote(int aid, byte[] m)
    {
        if (m.Length == 0 || (_shut >> aid & 1) != 0) return;
        _heard[aid] = _clock();
        switch ((Note)m[0])
        {
            case Note.Identity when m.Length == 5:
                _profiles[aid] = BinaryPrimitives.ReadUInt32LittleEndian(m.AsSpan(1));
                _pending.Remove(_profiles[aid]);
                if (_mode == Mode.Host && State == WfcState.Matching) State = WfcState.Connected; // the first guest
                if (State == WfcState.Connected && (_announced >> aid & 1) == 0)
                {
                    _announced |= 1 << aid;
                    if (_mode == Mode.Host) ShowSelf(WfcFriendStatus.Hosting);
                    ShowOnList();
                    _joined?.Invoke(0, false, false, aid == 0, FriendOf(aid));
                }
                else if (_mode == Mode.Anybody) ShowOnList();
                break;
            case Note.Start when aid == 0 && _mode == Mode.Anybody && State == WfcState.Matching:
                Start();
                break;
            case Note.Game or Note.GamePart:
                var whole = _parts[aid] ??= new();
                if (whole.Length < 0x10000) whole.Write(m.AsSpan(1));
                if (m[0] == (byte)Note.GamePart) break;
                var data = whole.ToArray();
                whole.SetLength(0);
                Deliver(aid, data);
                break;
        }
    }

    private void Deliver(int aid, ReadOnlySpan<byte> data)
    {
        // a machine that started a moment earlier may already be sending
        if (State == WfcState.Connected && _held.Count == 0) Received?.Invoke(aid, data);
        else if (_held.Count < 1024) _held.Enqueue((aid, data.ToArray()));
    }

    /// <summary>The group stands: tell the game.</summary>
    private void Start()
    {
        State = WfcState.Connected;
        _announced = _node!.Members & ~(1 << _node.Self);
        Array.Fill(_heard, _clock());
        ShowSelf(_mode == Mode.Anybody ? WfcFriendStatus.Playing : WfcFriendStatus.Joined);
        ShowOnList();
        Take(ref _matched)?.Invoke(0, false);
        _joined?.Invoke(0, false, true, false, -1);
    }

    /// <summary>A machine is gone from the group.</summary>
    private void Lose(int aid, bool local)
    {
        int friend = FriendOf(aid);
        bool known = (_announced >> aid & 1) != 0;
        _announced &= ~(1 << aid);
        _expelled &= ~(1 << aid);
        if (((_node?.Members ?? 0) >> aid & 1) == 0)                                  // not only cut off here
        {
            _shut &= ~(1 << aid);
            _profiles[aid] = 0;
        }
        _parts[aid] = null;
        _silence[aid] = 0;
        if (_mode == Mode.Host) ShowSelf(WfcFriendStatus.Hosting);
        ShowOnList();
        if (known) Closed?.Invoke(0, local, aid == 0, aid, friend);
    }

    /// <summary>This machine leaves, or the host is gone.</summary>
    private void LeaveGroup(bool local)
    {
        int gone = _announced;
        var friends = new int[GroupNode.MaxMachines];
        for (int aid = 0; aid < friends.Length; aid++) friends[aid] = FriendOf(aid);
        StopMatch();
        if (State is WfcState.Matching or WfcState.Connected) State = WfcState.Online;
        ShowSelf(WfcFriendStatus.Online);
        ShowOnList();
        for (int aid = 0; aid < friends.Length; aid++) if ((gone >> aid & 1) != 0) Closed?.Invoke(0, local, aid == 0, aid, friends[aid]);
    }

    private void FailMatch(int error)
    {
        var (matched, joined, mode, was) = (_matched, _joined, _mode, State);
        LeaveGroup(false);
        if (was != WfcState.Matching) return;
        matched?.Invoke(error, false);
        joined?.Invoke(error, false, true, mode == Mode.Host, -1);
    }

    private void StopMatch()
    {
        _approach?.Way?.Finish(false);
        _approach = null;
        _query?.Dispose();
        _query = null;
        _matched = null;
        _joined = null;
        _joining = null;
        _cancelled = false;
        _mode = Mode.None;
        ForgetGroup();
    }

    private void ForgetGroup()
    {
        _node?.Close();
        _pending.Clear();
        _ways.Clear();
        _held.Clear();
        _rollback.Clear();
        _announced = _shut = _expelled = 0;
        Array.Clear(_profiles);
        Array.Clear(_silence);
        Array.Clear(_parts);
    }

    /// <summary>This machine's entry on the player list.</summary>
    private void ShowOnList()
    {
        if (_presence is null) return;
        bool open = _mode == Mode.Anybody && State == WfcState.Matching && _approach is null && _node!.Self == 0;
        int here = _node!.Self == 0 ? int.PopCount(_node.Members) - 1 : 0;
        _presence.Set([("dwc_pid", _profile!.ProfileId.ToString()), ("dwc_mver", MatchingVersion.ToString()),
            ("dwc_mtype", (_mode is Mode.Host ? 2 : _mode is Mode.Join ? FriendGroupType : AnybodyType).ToString()),
            ("dwc_hoststate", open ? "2" : "0"), ("dwc_suspend", open ? "0" : "1"),
            ("maxplayers", _others.ToString()), ("numplayers", here.ToString()), .. _matchKeys]);
    }
}
