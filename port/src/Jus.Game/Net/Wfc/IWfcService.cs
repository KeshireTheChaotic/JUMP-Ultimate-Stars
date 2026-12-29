namespace Jus.Game.Net.Wfc;

/// <summary>What the service is doing (DWC's work +0x24, FUN_02176640).</summary>
public enum WfcState { Closed = 0, LoggingIn = 1, Online = 3, Matching = 5, Connected = 6 }

/// <summary>A friend's state as the service shows it (FUN_0217836C reads the limits only for <see cref="Hosting"/>).</summary>
public enum WfcFriendStatus { Offline = 0, Online = 1, Playing = 2, MatchingAnybody = 3, MatchingFriends = 4, Joined = 5, Hosting = 6 }

/// <summary>What an error means for the caller (the second result of DWC_GetLastErrorEx, FUN_0217578C). The numbers are the
/// original's; the game's own table FUN_0219AA34 turns code and kind into a message.</summary>
public enum WfcErrorKind
{
    None = 0,
    /// <summary>Clear it and go on; matching stops.</summary>
    Light = 1,
    /// <summary>Leave the service (<see cref="IWfcService.Close"/>).</summary>
    CloseService = 3,
    CloseServiceAndGroup = 4,
    /// <summary>Also give up the Internet connection.</summary>
    Disconnect = 6,
    Fatal = 7,
}

/// <param name="Code">0 or a negative number: the game shows its absolute value.</param>
public readonly record struct WfcError(int Code, WfcErrorKind Kind)
{
    public bool IsError => Code != 0;
}

/// <summary>Called when matching ends. <paramref name="error"/> 0 = connected; <paramref name="cancelled"/> = this side called
/// <see cref="IWfcService.Cancel"/>.</summary>
public delegate void WfcMatched(int error, bool cancelled);

/// <summary>Called for a group with a host: once for this machine and once for each other machine that joins.</summary>
/// <param name="self">It is about this machine.</param>
/// <param name="isHost">It is about the host.</param>
/// <param name="friend">The machine's place on the friend list, or -1.</param>
public delegate void WfcJoined(int error, bool cancelled, bool self, bool isHost, int friend);

/// <param name="local">This side closed the connection.</param>
/// <param name="friend">The machine's place on the friend list, or -1.</param>
public delegate void WfcClosed(int error, bool local, bool isHost, int aid, int friend);

public delegate void WfcReceived(int aid, ReadOnlySpan<byte> data);

/// <summary>
/// The Wi-Fi service as the game uses it: what is left of Nintendo's DWC library (overlay 10, 0x02172A60–0x02199E57) once
/// its sockets, its access-point code and its GameSpy SDK are replaced. Every member names the DWC function the game calls.
/// The implementation talks to a WiiLink WFC server.
///
/// <para>Calls return at once. All callbacks come from inside <see cref="Process"/>, on the game's thread.</para>
/// </summary>
public interface IWfcService : IRollbackLink
{
    // ---- Internet connection ----

    /// <summary>FUN_021759A4: 0 before <see cref="Connect"/>, 2 connecting, 4 connected, 5 closing, 6 lost, 7 error, 8 fatal
    /// error.</summary>
    int InternetState { get; }
    /// <summary>FUN_02175B38 / FUN_02175AF8 / FUN_02175A90, called by FUN_021665B8.</summary>
    void Connect();
    /// <summary>FUN_02175918: close the connection; true once it is closed.</summary>
    bool Disconnect();
    /// <summary>0x02199DB4: the signal of the access point, 0–3; 0 while there is no connection to the Internet. The computer's own
    /// connection has no such number here: it counts as 3, and in a group <see cref="ICommNetwork.LinkLevel"/>'s rule applies.</summary>
    int LinkLevel { get; }

    // ---- errors ----

    /// <summary>FUN_0217578C. It stays set until <see cref="ClearError"/>; while it is set most calls do nothing.</summary>
    WfcError LastError { get; }
    /// <summary>FUN_02175770. A fatal error cannot be cleared.</summary>
    void ClearError();

    // ---- account and friends ----

    WfcState State { get; }

    /// <summary>FUN_02176DE8. <paramref name="friends"/> is <paramref name="friendCount"/> entries of
    /// <see cref="WfcFriendData"/>; the service writes to it when a friend's profile becomes known or adds us back.</summary>
    void Open(WfcUserData user, Memory<byte> friends, int friendCount, WfcGameId game);
    /// <summary>FUN_02176CF8.</summary>
    void Close();
    /// <summary>FUN_02176B50, once per frame.</summary>
    void Process();

    /// <summary>FUN_02176AA8: log in, making the account first if the user data has none.</summary>
    /// <param name="done">(error, profile id)</param>
    bool Login(string name, Action<int, int> done);
    /// <summary>FUN_02175B84, valid after a login: 0 or 1 = the name is fine, 2 = the server refused it.</summary>
    int NameCheck { get; }

    /// <summary>FUN_02176A40: bring the friend list on the server in step with the game's.</summary>
    /// <param name="done">(error, the list or an entry in it changed)</param>
    /// <param name="status">(friend, status, the friend's own data)</param>
    /// <param name="removed">(removed entry, entry it was the same as)</param>
    bool UpdateFriends(Action<int, bool> done, Action<int, WfcFriendStatus, byte[]>? status, Action<int, int>? removed);
    /// <summary>FUN_02178294: no friend update is running.</summary>
    bool FriendsIdle { get; }
    /// <summary>FUN_02178214: called with the friend's place when a friend has added us back.</summary>
    Action<int>? FriendAccepted { get; set; }
    /// <summary>FUN_02178230: take a friend off the server's list and clear the entry.</summary>
    void DeleteFriend(WfcFriendData friend);

    /// <summary>FUN_021782B4: the data friends see beside our status (at most 0xBF bytes).</summary>
    bool SetOwnData(ReadOnlySpan<byte> data);
    /// <summary>FUN_0217830C. <paramref name="data"/> is empty when the friend has not set any; the two limits are 0 unless the
    /// friend is <see cref="WfcFriendStatus.Hosting"/>.</summary>
    WfcFriendStatus GetFriend(WfcFriendData friend, out int maxEntry, out int entry, out byte[] data);

    // ---- matching ----

    /// <summary>FUN_0217E59C: a key other players' filters can test.</summary>
    void SetMatchKey(string key, string value);
    /// <summary>FUN_0217E480 with option 0: start with fewer players once <paramref name="milliseconds"/> have passed.
    /// <paramref name="entries"/> counts this machine too.</summary>
    void SetEarlyStart(bool on, int entries, int milliseconds);
    /// <summary>FUN_0217E420 (option 0's progress): -1 = off, 0 = still waiting, 1 = the time is over.</summary>
    int EarlyStart(out long elapsedMilliseconds);
    /// <summary>FUN_0217E480 with option 1: a group with a host lets nobody else in while this is on.</summary>
    void SetEntryBlock(bool on);

    /// <summary>FUN_021769DC: play with <paramref name="others"/> strangers.</summary>
    /// <param name="filter">A condition on their match keys.</param>
    bool ConnectToAnybody(int others, string filter, WfcMatched done);
    /// <summary>FUN_02176974: open a group for friends.</summary>
    /// <param name="joining">A friend has begun to join.</param>
    bool Host(int others, WfcJoined joined, Action<int>? joining);
    /// <summary>FUN_02176830: join a friend's group. The original can also report other guests who begin to join (command 7 of
    /// FUN_0217B348), which the game ignores on every machine but the host (0x0219D144).</summary>
    bool Join(int friend, WfcJoined joined);
    /// <summary>FUN_0217E670.</summary>
    bool CanCancel { get; }
    /// <summary>FUN_0217E6B0: the matching callback then comes with cancelled = true.</summary>
    bool Cancel();
    /// <summary>FUN_02176798: leave the group. 0 = done, 1 = there was no connection, -1 = not possible now.</summary>
    int CloseAll();
    /// <summary>FUN_02176754: close the connection to one machine. 0 = done, -1 = not possible now, -2 = not connected.</summary>
    int CloseConnection(int aid);
    /// <summary>FUN_02176810.</summary>
    WfcClosed? Closed { get; set; }

    // ---- the group ----

    /// <summary>FUN_021766FC.</summary>
    int SelfAid { get; }
    /// <summary>FUN_02176714: machines in the group, this one included.</summary>
    int MemberCount { get; }
    /// <summary>FUN_0217668C: one bit per aid.</summary>
    int MemberMask { get; }
    /// <summary>FUN_02176654.</summary>
    bool IsMember(int aid);
    /// <summary>The machine's place on the friend list, or -1.</summary>
    int FriendOf(int aid);
    /// <summary>A number all members share.</summary>
    uint GroupId { get; }

    /// <summary>FUN_0217EE90 / FUN_0217ED94. Returns the aids it was sent to.</summary>
    int SendReliable(int aids, ReadOnlySpan<byte> data);
    /// <summary>FUN_0217ED34 / FUN_0217ECEC.</summary>
    int SendUnreliable(int aids, ReadOnlySpan<byte> data);
    /// <summary>FUN_0217EC58: both kinds of message.</summary>
    WfcReceived? Received { get; set; }
    /// <summary>FUN_0217EB74: call <see cref="ReceiveTimeout"/> when nothing came from <paramref name="aid"/> for this long.
    /// 0 = never.</summary>
    void SetReceiveTimeout(int aid, int milliseconds);
    /// <summary>FUN_0217EC3C.</summary>
    Action<int>? ReceiveTimeout { get; set; }
    /// <summary>FUN_0217EC74: measure the way to a machine; <see cref="Ponged"/> gets (milliseconds, aid).</summary>
    bool Ping(int aid);
    /// <summary>FUN_0217EC20.</summary>
    Action<int, int>? Ponged { get; set; }
}

/// <summary>What the game calls itself on the service (the arguments of FUN_02176DE8 in FUN_02166674).</summary>
public sealed record WfcGameId(int ProductId, string Name, string Key, string GameCode);
