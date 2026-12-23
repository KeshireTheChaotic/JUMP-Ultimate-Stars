using System.Buffers.Binary;
using Jus.Game.Net.Wfc;

namespace Jus.Game.Net.Comm;

/// <summary>What <see cref="WiFiGame.AddFriend(WfcFriendData, ReadOnlySpan{byte})"/> answers (FUN_021A237C).</summary>
public enum WiFiFriendResult
{
    OwnCode = -4,
    /// <summary>No friend data, or a wrong code.</summary>
    Invalid = -3,
    ListFull = -2,
    /// <summary>The list is being compared with the server's just now.</summary>
    Busy = -1,
    Added = 0,
    AlreadyThere = 1,
}

/// <summary>A friend's open group (0x02167B88): entry of the list +0xA88.</summary>
/// <param name="Friend">Place on the friend list, or -1: no group.</param>
/// <param name="Members">Machines in it.</param>
/// <param name="OnTheWay">Guests the host has promised a place, minus those that are in.</param>
/// <param name="Open">The host still lets friends in.</param>
public readonly record struct WiFiFriendGroup(int Friend, int Members, int OnTheWay, bool Open);

/// <summary>The friend list (save +0x40, records +0x298) and what the service tells about it.</summary>
public sealed partial class WiFiGame
{
    public const int FriendCount = 50;                                                // +0x44
    public const int FriendsAt = 0x40;
    private const int FriendRecordsAt = 0x298, FriendRecordSize = 0x20;
    private const int ReceivedCountAt = 0xAB5, ReceivedAt = 0x1CFC;
    private const int CodeDigits = 12;

    private byte[] _friendsBefore;                                                    // +0x1C
    private readonly bool[] _wantToJoin = new bool[FriendCount];                      // +0xA53
    private readonly WiFiFriendGroup[] _groups = new WiFiFriendGroup[FriendCount];    // +0xA88
    private int _nextFriend;

    private Memory<byte> Friends => SaveData.AsMemory(FriendsAt, FriendCount * WfcFriendData.Size);
    private WfcFriendData Friend(int i) => new(Friends.Slice(i * WfcFriendData.Size, WfcFriendData.Size));

    /// <summary>FUN_0219AD18: the account was changed since this was last asked.</summary>
    public static bool TakeAccountChanged(GameGlobals globals)
    {
        var user = new WfcUserData(globals.Save.Image.Data.AsMemory(0, WfcUserData.Size));
        if (!user.Changed) return false;
        user.ClearChanged();
        return true;
    }

    private bool TakeAccountChanged() => TakeAccountChanged(_game.Globals);

    /// <summary>FUN_0219AD8C: there is something to save.</summary>
    public bool NeedsSave => User.Changed || _comm.WiFiFlag;
    /// <summary>FUN_0219AD4C: the same, and it counts as done.</summary>
    public bool TakeNeedsSave() => TakeAccountChanged() | _comm.TakeWiFiFlag();

    // ---- from the service ----

    /// <summary>0x02167410. A friend whose entry changed keeps the records received from them.</summary>
    private void FriendsUpdated(int error, bool changed)
    {
        if (error != 0)
        {
            _result = -1;
            return;
        }
        if (changed) FriendsChanged();
        _result = 1;
    }

    /// <summary>FUN_0219A278.</summary>
    private void FriendsChanged()
    {
        for (int i = 0; i < FriendCount; i++)
        {
            var before = _friendsBefore.AsMemory(i * WfcFriendData.Size, WfcFriendData.Size);
            if (before.Span.SequenceEqual(Friend(i).Data.Span)) continue;
            Rename(new(before), Friend(i));
            _comm.SetWiFiFlag();
        }
        _friendsBefore = Friends.ToArray();
    }

    /// <summary>FUN_0219A1A8: the received records of a friend get the friend's new data.</summary>
    private void Rename(WfcFriendData from, WfcFriendData to)
    {
        for (int i = 0; i < SaveData[ReceivedCountAt]; i++)
        {
            var record = SaveData.AsMemory(ReceivedAt + i * PlayerRecordWork.Size, PlayerRecordWork.Size);
            var data = new WfcFriendData(record.Slice(0x40, WfcFriendData.Size));
            if (BinaryPrimitives.ReadUInt32LittleEndian(record.Span[0x3C..]) == 0 || data.Type == WfcFriendType.None || !data.SameAs(from)) continue;
            to.Data.CopyTo(data.Data);
            ClearMutual(data);
            _comm.SetWiFiFlag();
        }
    }

    private static void ClearMutual(WfcFriendData d)                                  // FUN_02069BA0
    {
        if (d.IsMutual) d.SetProfileId(BinaryPrimitives.ReadInt32LittleEndian(d.Data.Span[4..]));
    }

    /// <summary>0x0219D4A4: a friend has added us too.</summary>
    private void FriendAccepted(int friend)
    {
        var before = new WfcFriendData(Friend(friend).Data.ToArray());
        ClearMutual(before);
        Rename(before, Friend(friend));
        _comm.SetWiFiFlag();
    }

    /// <summary>0x0219D618: two entries were the same friend.</summary>
    private void FriendMerged(int removed, int stays)
    {
        Rename(new(_friendsBefore.AsMemory(removed * WfcFriendData.Size, WfcFriendData.Size)), Friend(stays));
        _comm.SetWiFiFlag();
    }

    /// <summary>0x0219D4F0: a friend's status. A host counts the friends who want to join.</summary>
    private void FriendSeen(int friend, WfcFriendStatus status, byte[] data)
    {
        _wantToJoin[friend] = false;
        if (status == WfcFriendStatus.Offline || !WiFiPersonalData.LooksValid(data)) return;
        var d = new WiFiPersonalData(data);
        if (SetFriendName(friend, d.NameBytes)) _comm.SetWiFiFlag();
        _wantToJoin[friend] = d.Is(WiFiActivity.Guest) && d.HostProfile == Own.ProfileId && Own.Is(WiFiActivity.Host);
    }

    /// <summary>FUN_0219D6F0: friends among <paramref name="count"/> from <paramref name="first"/> on who want to join this
    /// machine's group and are not in it.</summary>
    public int FriendsWaiting(int first, int count)
    {
        if (!MatchingFlag) return 0;
        int n = 0;
        for (int i = first; i < first + count; i++)
            if (_wantToJoin[i] && !(Own.Is(WiFiActivity.Host) && Own.HasGuest(Friend(i).ProfileIdFor(User)))) n++;
        return n;
    }

    /// <summary>FUN_0219D794: somebody else is about to join.</summary>
    public bool MoreAreComing =>
        _service.MemberCount < Slots && ((_service.SelfAid == 0 && FriendsWaiting(0, FriendCount) > 0) || _coming > 0);

    /// <summary>FUN_0219D674, FUN_0219D6C4: tell a host that this player wants to join; 0 = nobody.</summary>
    public void AskHost(int profileId)
    {
        if (profileId != 0 && !Own.Is(WiFiActivity.Guest)) return;
        Own.HostProfile = profileId;
        ShowOwn();
    }

    // ---- groups of friends ----

    /// <summary>FUN_0219D7EC, FUN_0219D80C.</summary>
    public IReadOnlyList<WiFiFriendGroup> FriendGroups => _groups;

    private void ClearFriendGroups()                                                  // FUN_02167B28
    {
        Array.Fill(_groups, new(-1, 0, 0, false));
        _nextFriend = 0;
    }

    /// <summary>FUN_0219B0E8 (FUN_0217830C): a friend's status, the machines in their group with the host, and what they show.</summary>
    public WfcFriendStatus StatusOfFriend(int friend, out int members, out WiFiPersonalData? data)
    {
        members = 0;
        data = null;
        if (IsOver || (uint)friend >= FriendCount) return WfcFriendStatus.Offline;
        var status = _service.GetFriend(Friend(friend), out _, out members, out var d);
        if (WiFiPersonalData.LooksValid(d)) data = new(d);
        return status;
    }

    private WiFiPersonalData? DataOfFriend(int friend)
    {
        _service.GetFriend(Friend(friend), out _, out _, out var d);
        return WiFiPersonalData.LooksValid(d) ? new(d) : null;
    }

    /// <summary>FUN_02167B88: four friends each frame.</summary>
    private void LookAtFriends()
    {
        for (int n = 0; n < 4; n++)
        {
            int i = (_nextFriend + n) % FriendCount;
            _groups[i] = new(-1, 0, 0, false);
            var status = _service.GetFriend(Friend(i), out _, out int members, out var data);
            if (!WiFiPersonalData.LooksValid(data)) continue;
            var d = new WiFiPersonalData(data);
            if (!FriendName(i).SequenceEqual(d.NameBytes)) d.NameBytes.CopyTo(FriendName(i)); // FUN_021A1FF8
            if (status == WfcFriendStatus.Hosting && d.Is(WiFiActivity.Host))
                _groups[i] = new(i, members, d.GuestCount + 1 - members, d.Matching || d.Flag2);
        }
        _nextFriend = (_nextFriend + 4) % FriendCount;
    }

    /// <summary>FUN_0219CBD8: which players are friends on both sides.</summary>
    private void FindFriends()
    {
        Array.Fill(_playerFriends, (sbyte)-1);
        if (Mode != 2) return;
        for (int slot = 0; slot < _count; slot++)
        {
            int aid = AidOfSlot(slot);
            if (aid == Free || aid == _service.SelfAid || !_service.IsMember(aid)) continue;
            int id = _others[aid].ProfileId;
            for (int i = 0; i < FriendCount; i++)
            {
                if (Friend(i).ProfileIdFor(User) != id) continue;
                if (Friend(i).IsMutual) _playerFriends[aid] = (sbyte)i;
                break;
            }
        }
    }

    public int FriendOf(int player) => AidOfSlot(player) is var aid and not Free ? _playerFriends[aid] : -1;

    /// <summary>FUN_0219CCBC: note today's date for the friends in the group.</summary>
    public void DateFriends()
    {
        FindFriends();
        for (int aid = 0; aid < Slots; aid++) if (_playerFriends[aid] >= 0) SetDateToday(_playerFriends[aid]);
    }

    /// <summary>FUN_0219CD00.</summary>
    public void DateFriend(int player)
    {
        FindFriends();
        if (FriendOf(player) is var f and >= 0) SetDateToday(f);
    }

    public void CountFriendBattle(int friend, bool won, int theirRank, int ownRank)   // FUN_021A28A8
    {
        Count(0x1C);
        if (won) Count(0x1E);

        void Count(int at)
        {
            var c = FriendRecord(friend)[at..];
            if (BinaryPrimitives.ReadUInt16LittleEndian(c) is var n and < 9999) BinaryPrimitives.WriteUInt16LittleEndian(c, (ushort)(n + 1));
        }
    }

    // ---- friend records ----

    /// <summary>+0x00 name, +0x14 date {year, month, day, hour, minute, second}, +0x1C battles, +0x1E wins. Month 0xFF: added by
    /// code, and the name holds the code's digits.</summary>
    public Span<byte> FriendRecord(int i) => RecordOfFriend(_game, i);
    private Span<byte> FriendName(int i) => FriendRecord(i)[..WiFiPersonalData.NameSize];

    private static Span<byte> RecordOfFriend(JusGame game, int i) =>
        game.Globals.Save.Image.Data.AsSpan(FriendRecordsAt + i * FriendRecordSize, FriendRecordSize);

    private void SetDateToday(int i)                                                  // FUN_021A2854
    {
        var now = _game.Platform.Now;
        ReadOnlySpan<byte> date = [(byte)(now.Year % 100), (byte)now.Month, (byte)now.Day, (byte)now.Hour, (byte)now.Minute, (byte)now.Second];
        date.CopyTo(FriendRecord(i)[0x14..]);
    }

    /// <summary>FUN_021A2784.</summary>
    private bool SetFriendName(int i, ReadOnlySpan<byte> name)
    {
        var r = FriendRecord(i);
        bool code = r[0x15] == 0xFF;
        if (!code && FriendName(i).SequenceEqual(name)) return false;
        name.CopyTo(r);
        if (code) r.Slice(0x14, 6).Clear();
        return true;
    }

    // ---- codes, adding and deleting; the menus use these without a connection too ----

    /// <summary>FUN_0219ADCC: this account's friend code, or 0.</summary>
    public static ulong OwnCode(JusGame game) => new WfcUserData(game.Globals.Save.Image.Data.AsMemory(0, WfcUserData.Size)).FriendCode;

    /// <summary>FUN_0219C3F8: twelve ASCII digits.</summary>
    public static byte[] CodeText(ulong code) => System.Text.Encoding.ASCII.GetBytes((code % 1_000_000_000_000).ToString("D12"));

    /// <summary>FUN_0219C43C, FUN_0219C4E8: up to twelve digits, ASCII or full-width Shift-JIS; 0 when there is anything
    /// else.</summary>
    public static ulong ParseCode(ReadOnlySpan<byte> text)
    {
        int end = text.IndexOf((byte)0);
        if (end >= 0) text = text[..end];
        ulong code = 0;
        if (!text[..Math.Min(CodeDigits, text.Length)].ContainsAnyExceptInRange((byte)'0', (byte)'9'))
        {
            foreach (byte c in text[..Math.Min(CodeDigits, text.Length)]) code = code * 10 + (ulong)(c - '0');
            return code;
        }
        for (int i = 0; i + 1 < text.Length && i < CodeDigits * 2; i += 2)
        {
            int c = text[i] << 8 | text[i + 1];
            if (c is < 0x824F or > 0x8258) return 0;
            code = code * 10 + (ulong)(c - 0x824F);
        }
        return code;
    }

    /// <summary>FUN_021A237C; <paramref name="at"/> is the entry found or the first free one.</summary>
    private static WiFiFriendResult Check(JusGame game, WfcFriendData friend, out int at)
    {
        at = -1;
        var save = game.Globals.Save.Image.Data;
        var user = new WfcUserData(save.AsMemory(0, WfcUserData.Size));
        if (friend.Type == WfcFriendType.None) return WiFiFriendResult.Invalid;
        if (friend.Type == WfcFriendType.FriendCode)
        {
            if (!WfcUserData.IsFriendCode(friend.FriendCode, user.GameCode)) return WiFiFriendResult.Invalid;
            if (user.FriendCode != 0 && friend.FriendCode == user.FriendCode) return WiFiFriendResult.OwnCode;
        }
        int id = friend.ProfileIdFor(user), free = -1;
        for (int i = 0; i < FriendCount; i++)
        {
            var f = new WfcFriendData(save.AsMemory(FriendsAt + i * WfcFriendData.Size, WfcFriendData.Size));
            if (friend.SameAs(f) || (id > 0 && f.ProfileIdFor(user) == id))
            {
                at = i;
                return WiFiFriendResult.AlreadyThere;
            }
            if (free < 0 && f.Type == WfcFriendType.None) free = i;
        }
        if (game.Comm.WiFi is WiFiGame { _service.FriendsIdle: false }) return WiFiFriendResult.Busy;
        at = free;
        return free < 0 ? WiFiFriendResult.ListFull : WiFiFriendResult.Added;
    }

    /// <summary>FUN_021A24FC, FUN_021A2310 (a player's record).</summary>
    /// <param name="name">The name in a player's record; empty when there is none.</param>
    public static WiFiFriendResult AddFriend(JusGame game, WfcFriendData friend, ReadOnlySpan<byte> name)
    {
        var result = Check(game, friend, out int at);
        if (result != WiFiFriendResult.Added) return result;
        friend.Data.Span.CopyTo(game.Globals.Save.Image.Data.AsSpan(FriendsAt + at * WfcFriendData.Size));
        var r = RecordOfFriend(game, at);
        r.Clear();
        if (!name.IsEmpty) name[..WiFiPersonalData.NameSize].CopyTo(r);
        else if (friend.Type == WfcFriendType.FriendCode)
        {
            CodeText(friend.FriendCode).CopyTo(r);
            r[0x15] = 0xFF;
        }
        game.Comm.SetWiFiFlag();
        return result;
    }

    /// <summary>FUN_021A28D4: a code that was typed in.</summary>
    public static WiFiFriendResult AddFriendCode(JusGame game, ulong code)
    {
        var f = new WfcFriendData(new byte[WfcFriendData.Size]);
        f.SetFriendCode(code);
        return AddFriend(game, f, []);
    }

    /// <summary>FUN_021A2600: a friend met over the network takes the place of the code that was typed in for them.</summary>
    public static WiFiFriendResult MeetFriend(JusGame game, WfcFriendData friend, ReadOnlySpan<byte> name)
    {
        if (friend.Type != WfcFriendType.ProfileId) return WiFiFriendResult.Invalid;
        var result = Check(game, friend, out int at);
        if (result != WiFiFriendResult.AlreadyThere) return result;
        var entry = game.Globals.Save.Image.Data.AsMemory(FriendsAt + at * WfcFriendData.Size, WfcFriendData.Size);
        if (new WfcFriendData(entry).Type != WfcFriendType.FriendCode) return result;
        friend.Data.CopyTo(entry);
        var r = RecordOfFriend(game, at);
        r.Clear();
        if (!name.IsEmpty) name[..WiFiPersonalData.NameSize].CopyTo(r);
        game.Comm.SetWiFiFlag();
        return WiFiFriendResult.Added;
    }

    /// <summary>FUN_021A2254: a player's record says how to befriend them.</summary>
    public static bool HasFriendData(Memory<byte> record) => new WfcFriendData(record.Slice(0x40, WfcFriendData.Size)).Type != WfcFriendType.None;

    /// <summary>FUN_021A2270.</summary>
    public static bool IsOnList(JusGame game, Memory<byte> record)
    {
        var save = game.Globals.Save.Image.Data;
        var user = new WfcUserData(save.AsMemory(0, WfcUserData.Size));
        var who = new WfcFriendData(record.Slice(0x40, WfcFriendData.Size));
        int id = who.ProfileIdFor(user);
        for (int i = 0; i < FriendCount; i++)
        {
            var f = new WfcFriendData(save.AsMemory(FriendsAt + i * WfcFriendData.Size, WfcFriendData.Size));
            if (who.SameAs(f) || (id > 0 && f.ProfileIdFor(user) == id)) return true;
        }
        return false;
    }

    /// <summary>FUN_02070FF4: an entry of the friend list.</summary>
    public static WfcFriendData FriendEntry(JusGame game, int i) =>
        new(game.Globals.Save.Image.Data.AsMemory(FriendsAt + i * WfcFriendData.Size, WfcFriendData.Size));

    /// <summary>FUN_0219DF88.</summary>
    public static bool ListIsFull(JusGame game)
    {
        for (int i = 0; i < FriendCount; i++) if (FriendEntry(game, i).Type == WfcFriendType.None) return false;
        return true;
    }

    /// <summary>FUN_02071050, FUN_020710F8, FUN_020711C0, FUN_02071200: see <see cref="FriendRecord"/>.</summary>
    public static ReadOnlySpan<byte> FriendRecordOf(JusGame game, int i) => RecordOfFriend(game, i);

    /// <summary>FUN_021A2958 from the menus, where there may be no connection: then the entry is only cleared.</summary>
    public static void DeleteFriend(JusGame game, int friend)
    {
        if (game.Comm.WiFi is WiFiGame { IsOver: false } wifi)
        {
            wifi.DeleteFriend(friend);
            return;
        }
        FriendEntry(game, friend).Clear();                                             // FUN_02178230
        game.Comm.SetWiFiFlag();
    }

    /// <summary>FUN_021A2340 for every record that other players gave (count FUN_020720D8, records FUN_02072050).</summary>
    public static void MeetRecordOwners(JusGame game)
    {
        var save = game.Globals.Save.Image.Data;
        for (int i = 0; i < save[0xAB5]; i++)
        {
            var record = save.AsMemory(0x1CFC + i * 0x4C, 0x4C);
            MeetFriend(game, new WfcFriendData(record.Slice(0x40, WfcFriendData.Size)), record.Span);
        }
    }

    /// <summary>FUN_021A2958.</summary>
    public void DeleteFriend(int friend)
    {
        _service.DeleteFriend(Friend(friend));
        _comm.SetWiFiFlag();
    }

    /// <summary>FUN_0219BA50: a save without account data (or with damaged data) gets new data; true when it did.</summary>
    public static bool MakeAccountData(JusGame game)
    {
        if (game.Tables?.WiFi is not { } tables) return false;
        var user = new WfcUserData(game.Globals.Save.Image.Data.AsMemory(0, WfcUserData.Size));
        if (user.IsValid) return false;
        user.Create(CodeOf(tables));
        user.ClearChanged();
        return true;
    }

    /// <summary>FUN_0219BACC: put this account's friend data into the own record (+0x40), so that others can befriend it.</summary>
    public static void ExportOwn(JusGame game, Span<byte> friendData)
    {
        var user = new WfcUserData(game.Globals.Save.Image.Data.AsMemory(0, WfcUserData.Size));
        var d = new WfcFriendData(new byte[WfcFriendData.Size]);
        if (user.IsValid) d.SetFrom(user);
        d.Data.Span.CopyTo(friendData);
    }
}
