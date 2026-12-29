using System.Buffers.Binary;
using Jus.Game.Net.Wfc;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Net.Comm;

/// <summary>What the game calls itself on the service and the texts of its matching (exported from overlays 7 and 10 by
/// <c>jus extract</c>; see <see cref="Assets.JusTables.WiFi"/>).</summary>
/// <param name="Service">FUN_02166674's arguments.</param>
/// <param name="MatchKey">0x0216AC24: the match key's name; <paramref name="MatchValue"/> 0x0216AC20: its value.</param>
/// <param name="MatchFilter">0x0216AC60: the condition on others, with two %s.</param>
/// <param name="SubstituteName">Overlay 10 0x021A3658: the 10 UTF-16 characters shown in place of a refused name.</param>
/// <param name="SubstituteNameText">The same name in Shift-JIS (0x021A366C), for the message that asks about it.</param>
public sealed record WiFiTables(WfcGameId Service, string MatchKey, string MatchValue, string MatchFilter, byte[] SubstituteName,
    byte[] SubstituteNameText);

/// <summary>Work +0x48: how far the connection is.</summary>
public enum WiFiStage { Offline = 0, LoggedIn = 1, Idle = 2, Matched = 3, Group = 4 }

/// <summary>
/// The game's Wi-Fi session: WiFiGame.cpp in overlay 10 (0x02199E58..0x021A34F8) with its connection tasks in overlay 7
/// (0x02166190..0x02167F20). The work at 0x0214CCF8 is this object. It runs on <see cref="IWfcService"/> in place of the DWC
/// library.
///
/// <para><b>Files:</b> this one has the state, the slots, the errors and leaving; <c>WiFiGame.Tasks.cs</c> the connection
/// tasks; <c>WiFiGame.Service.cs</c> the service's callbacks; <c>WiFiGame.Messages.cs</c> what goes between the machines;
/// <c>WiFiGame.Friends.cs</c> the friend list.</para>
///
/// <para><b>Differences:</b> the input exchange (object +0x1BD4) is the battle's rollback session, so only its state and the
/// barrier are kept here; the agreement on machines that are lost during it (+0x61..+0x6B, FUN_0219CB80, FUN_0219CBA4) is
/// that session's too. The voice chat (libVCT, +0x1BD8) has no counterpart: nobody is ever heard.</para>
/// </summary>
public sealed partial class WiFiGame : IWiFiGame, IDisposable
{
    private const int Slots = CommSession.Players;
    private const byte Free = 0xFF;

    private readonly JusGame _game;
    private readonly CommSession _comm;
    private readonly IWfcService _service;
    private readonly WiFiTables _tables;

    private Action _task;                                                             // FUN_02028384 on the work's object +8
    private bool _connecting;                                                         // +0x0C
    private bool _opened;                                                             // +0x10
    private int _internet;                                                            // +0x20
    private WfcError _error;                                                          // +0x24, +0x28, +0x2C
    private int _localError;                                                          // +0x30
    private int _wait;                                                                // +0x3C
    private int _sync;                                                                // +0x4C: 2 = the input exchange is on
    private bool _inGroupCall;                                                        // +0x51: Host or Join was called
    private bool _keepEntry;                                                          // +0x55
    private bool _closing;                                                            // +0x56
    private sbyte _result;                                                            // +0x57: 1 = connected, -1 = lost or left
    private bool _withFriends;                                                        // +0x5C
    private int _exchange;                                                            // +0x5F: 5 = the input exchange runs
    private bool _inBattle;                                                           // +0x60
    private readonly byte[] _loginName = new byte[0x16];                              // +0x70
    private readonly byte[] _slots = [Free, Free, Free, Free];                        // +0x8E0: aid by slot
    private readonly sbyte[] _newSlots = [-1, -1, -1, -1];                            // +0x8E4
    private readonly sbyte[] _playerFriends = [-1, -1, -1, -1];                       // +0x8E8: friend by aid
    private readonly WiFiPersonalData[] _others = new WiFiPersonalData[CommSession.Machines]; // +0x8EC
    private int _count, _mask;                                                        // +0xA2C, +0xA30: the group as last looked at
    private int _coming;                                                              // +0xA4C

    /// <summary>FUN_02166190. The caller puts the object into <see cref="CommSession.WiFi"/>.</summary>
    public WiFiGame(JusGame game, IWfcService service, WiFiTables tables)
    {
        _game = game;
        _comm = game.Comm;
        _service = service;
        _tables = tables;
        for (int i = 0; i < _others.Length; i++) _others[i] = new();
        _friendsBefore = Friends.ToArray();                                           // FUN_0219A22C
        OwnRecord[..WiFiPersonalData.NameSize].CopyTo(_loginName);
        InitOwn();
        ClearBarrier();
        Window = new(game, this);
        _task = CheckAccount;
    }

    private byte[] SaveData => _game.Globals.Save.Image.Data;
    private WfcUserData User => new(SaveData.AsMemory(0, WfcUserData.Size));          // FUN_02070FD4
    private Span<byte> OwnRecord => SaveData.AsSpan(0xAB8, PlayerRecordWork.Size);    // FUN_02071F08
    private ushort RecordU16(int at) =>                                               // FUN_020726BC, FUN_02072734
        BinaryPrimitives.ReadUInt16LittleEndian(SaveData.AsSpan(SaveImage.RecordsOffset + SaveImage.CurrentRecord(SaveData) * SaveImage.RecordSize + at));
    private Span<byte> Record(int slot) => _game.Globals.PlayerRecords.Of(slot);      // FUN_02070CDC
    private byte[] Setup => _game.Globals.Battle.Raw;                                 // 0x020AFE90
    private void SetSetup32(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(Setup.AsSpan(at), v);
    private void Log(string s) => _game.Platform.Log("Wi-Fi: " + s);

    /// <summary>+0x88: what this machine shows the others.</summary>
    public WiFiPersonalData Own { get; } = new();

    /// <summary>The questions and messages (+0x1BE0).</summary>
    public WiFiWindow Window { get; }

    private void InitOwn() => Own.Init(OwnRecord, RecordU16(2), RecordU16(4));
    /// <summary>FUN_021A1E04.</summary>
    private void ShowOwn() => _service.SetOwnData(Own.Raw);
    /// <summary>FUN_021A1E14.</summary>
    private void SetActivity(WiFiActivity a)
    {
        Own.Activity = a;
        ShowOwn();
    }

    // ---- once per frame ----

    /// <summary>The work's own object, then the one that hands out the messages (0x0219E0D0, 0x0219E22C).</summary>
    public void Update()
    {
        if (IsOver) return;
        _task();
        if (IsOver) return;
        if (_result < 0)                                                              // FUN_0219E0D0
        {
            Tell(new(CommMessageId.Disconnected));
            _comm.SetDisconnected();
        }
        Deliver();
        Window.Update();
    }

    /// <summary>FUN_0219BC20: the service, then errors, then what is waiting to be sent. True = there is an error; the task has
    /// been changed then.</summary>
    private bool Step()
    {
        int internet = _service.InternetState;                                        // FUN_0219BBB4
        bool broken = internet != _internet && internet is 7 or 8;
        _internet = internet;
        if (!broken) _service.Process();
        if (StopOnError()) return true;
        Flush();
        Acknowledge();
        return false;
    }

    /// <summary>FUN_0219BB10.</summary>
    private bool StopOnError()
    {
        ReadError();
        if (!_error.IsError && _localError == 0) return false;
        if (!_error.IsError)
        {
            SetActivity(WiFiActivity.None);
            if (_service.CanCancel) _service.Cancel();
        }
        _queue.Enqueue(new(0x70000007, []));                                          // FUN_0219F5D8
        ShowError();
        _exchange = 0;
        _inBattle = false;                                                            // FUN_0219A438
        return true;
    }

    private void ShowError()
    {
        Log($"error {_error.Code} ({_error.Kind}), {_localError}");
        Window.Dialog(0x12);
        _task = AfterError;
    }

    /// <summary>FUN_0219A7F4. A light error is over at once: the group could not be joined.</summary>
    private void ReadError()
    {
        _error = _service.LastError;
        if (_error.Kind != WfcErrorKind.Light) return;
        _service.ClearError();
        LeaveAsGuest();
        _error = default;
    }

    /// <summary>FUN_0219BC98.</summary>
    private void AfterError()
    {
        if (_error.IsError && (_error.Kind is WfcErrorKind.Disconnect or WfcErrorKind.Fatal || ErrorMessage(_error) is not (-1 or 9 or 0xC))) return;
        _service.Process();
    }

    /// <summary>FUN_0219AA34: which of the windows from 0x15 on explains an error, or -1.</summary>
    public static int ErrorMessage(WfcError e)
    {
        if (e.Code >= 0) return -1;
        return -e.Code switch
        {
            20101 or >= 23000 and <= 23999 => 7,
            20108 => 1,
            20110 => 2,
            20100 or >= 20102 and <= 20109 or >= 20111 and <= 20999 => 0,
            >= 52004 and <= 52098 or >= 52104 and <= 52198 or >= 52204 and <= 52298 or >= 52300 and <= 52399 or >= 53000 and <= 53299 => 0,
            >= 51200 and <= 51299 => 8,
            >= 50000 and <= 50099 => 6,
            51103 => 5,
            >= 51099 and <= 51198 or >= 51300 and <= 51398 => 3,
            >= 52000 and <= 52003 or >= 52100 and <= 52103 or >= 52200 and <= 52203 => 4,
            80430 => 9,
            _ => e.Kind is WfcErrorKind.CloseService or WfcErrorKind.Disconnect or WfcErrorKind.Fatal ? 0xB : 0xC,
        };
    }

    // ---- state ----

    /// <summary>+0x48 (FUN_0219A464).</summary>
    public WiFiStage Stage { get; private set; }
    /// <summary>The error the window shows (FUN_0219A9B0, FUN_0219A9CC, FUN_0219A9E8).</summary>
    public WfcError Error => _error;
    /// <summary>+0x30 (FUN_0219A974): an error of the game's own, not of the service.</summary>
    public int LocalError => _localError;
    /// <summary>FUN_0219A998: an error the service knows nothing of (3 = nobody else was left).</summary>
    public void Fail(int error)
    {
        if (!IsOver) _localError = error;
    }

    /// <summary>FUN_0219A93C.</summary>
    public bool IsClosed => IsOver || _error.IsError || _localError != 0;
    /// <summary>FUN_0219A884 (+0x34); FUN_0219A8C4 clears it.</summary>
    public bool HasError { get; private set; }
    public void ClearGroupError() => HasError = false;
    /// <summary>+0x35 (FUN_0219A904, FUN_0219A920): machines are gone and the others were told.</summary>
    public bool GroupClosed { get; private set; }
    public void ClearGroupClosed() => GroupClosed = false;
    /// <summary>FUN_02166314 has run: the work is gone.</summary>
    public bool IsOver { get; private set; }
    /// <summary>FUN_0219B088: +0x57 &lt; 0.</summary>
    public bool IsLost => _result < 0;

    /// <summary>+0x5B (FUN_0219ADF4): what to do when idle: 1 play with anybody, 3 host, 4 join a friend.</summary>
    public int Request { get; set; }
    /// <summary>+0x5A (FUN_0219AE0C): players of the group to make.</summary>
    public int GroupSize { get; set; } = 2;
    /// <summary>+0x59 (FUN_0219B0B4): the friend to join, or -1.</summary>
    public int FriendToJoin { get; set; }
    /// <summary>+0x53 (FUN_0219BECC): bring the friend list up to date when idle.</summary>
    public bool RefreshFriends { get; set; }
    /// <summary>+0x54 (FUN_0219BF28): the friends' groups are being looked at. FUN_0219BF0C clears it.</summary>
    public bool IsScanning { get; set; }
    /// <summary>+0x55 (FUN_0219BF68; FUN_0219BF4C clears it): a machine that falls silent ends the whole group.</summary>
    public bool EndWithAnyLoss { get => _keepEntry; set => _keepEntry = value; }
    /// <summary>+0xA34: how much of the time for a full group is over, in milliseconds (FUN_0219A7E0).</summary>
    public long SearchTime { get; private set; }
    /// <summary>+0xA3C: that time is over.</summary>
    public bool SearchTimeOver { get; private set; }
    /// <summary>+0x68: called when a group of strangers is complete.</summary>
    public Action? Matched { get; set; }

    public int Mode => IsOver ? 0 : _withFriends ? 2 : 1;                             // FUN_0219A484
    public int MemberCount => _count;                                                 // FUN_0219B4BC: +0xA2C
    public int MemberMask => _service.MemberMask;
    /// <summary>FUN_0219B4A4 (FUN_02176714): the machines here now, this one included.</summary>
    public int HereCount => IsOver ? 0 : Math.Max(1, System.Numerics.BitOperations.PopCount((uint)_service.MemberMask));
    public bool IsLeader => Leads(_service.SelfAid);
    public int LocalSlot => SlotOfAid(_service.SelfAid);
    /// <summary>FUN_0219B614 (FUN_021766FC): 0 = the machine that hosts the connections.</summary>
    public int LocalAid => IsOver ? 0 : _service.SelfAid;
    /// <summary>FUN_0219A400, +0xA4C: guests that were let in and are not here yet.</summary>
    public int Coming => _coming;
    public IRollbackLink? Link => _service;
    public uint GroupId => _service.GroupId;
    public uint Seed { get; private set; }

    public void SyncFailed(string why)
    {
        Log("the battle ended: " + why);
        if (!IsClosed) HasError = true;                                               // else scene 42 has to tell more than that
    }

    public void CloseConnection(int aid) => _service.CloseConnection(aid);

    /// <summary>FUN_0219B644: no machine with a lower aid is here.</summary>
    private bool Leads(int aid)
    {
        for (int i = 0; i < aid; i++) if (_service.IsMember(i)) return false;
        return true;
    }

    /// <summary>FUN_0219B688: the leader's aid.</summary>
    public int LeaderAid
    {
        get
        {
            for (int i = 0; i < CommSession.Machines; i++) if (_service.IsMember(i)) return i;
            return 0;
        }
    }

    /// <summary>FUN_0219B4F4: what a machine shows, or null when it is not here.</summary>
    public WiFiPersonalData? DataOf(int aid) =>
        aid == _service.SelfAid ? Own : aid is Free or < 0 || !_service.IsMember(aid) ? null : _others[aid];

    // ---- slots ----

    /// <summary>FUN_0219CB14.</summary>
    public int SlotOfAid(int aid) => Array.IndexOf(_slots, (byte)aid) is var s && aid != Free ? s : -1;
    /// <summary>FUN_0219CAF4: 0xFF = nobody.</summary>
    public int AidOfSlot(int slot) => (uint)slot < Slots ? _slots[slot] : Free;

    private void ClearSlots() => Array.Fill(_slots, Free);                            // FUN_0219C9C4

    private void AddSlot(int aid)                                                     // FUN_0219C9E4
    {
        if (Array.IndexOf(_slots, Free) is var s and >= 0) _slots[s] = (byte)aid;
    }

    private void FreeSlot(int slot)                                                   // FUN_0219CA34, FUN_0219CA5C
    {
        if ((uint)slot < Slots) _slots[slot] = Free;
        var used = _slots.Where(a => a != Free).ToArray();
        ClearSlots();
        used.CopyTo(_slots, 0);
    }

    private int UsedSlots => _slots.Count(a => a != Free);                            // FUN_0219CAC0

    /// <summary>FUN_0219C92C: strangers sit in the order of their aids.</summary>
    private void SlotsByAid()
    {
        ClearSlots();
        for (int aid = 0; aid < GroupSize; aid++) if (_service.IsMember(aid) || aid == _service.SelfAid) AddSlot(aid);
        _slots.CopyTo(Own.Slots);
    }

    private void ClearNewSlots() => Array.Fill(_newSlots, (sbyte)-1);                 // FUN_0219A4B4

    private void PushNewSlot(int slot)                                                // FUN_0219A4E0
    {
        if (Array.IndexOf(_newSlots, (sbyte)-1) is var i and >= 0) _newSlots[i] = (sbyte)slot;
    }

    private bool IsNewSlot(int slot) => slot >= 0 && _newSlots.Contains((sbyte)slot); // FUN_0219A51C

    /// <summary>FUN_0219A564: the menu has shown the new players.</summary>
    public void NewSlotsSeen()
    {
        ClearNewSlots();
        UpdateGroup();
    }

    /// <summary>FUN_0219A6D0: the battle setup follows the group.</summary>
    private void UpdateGroup()
    {
        int self = LocalSlot;
        if (self < 0) return;
        int members = _service.MemberCount, before = _game.Globals.Battle.I32(4);
        bool grew = members > before;
        SetSetup32(4, members);
        if (before >= _game.Globals.Battle.I32(0)) SetSetup32(0, members);
        _count = members;
        _mask = _service.MemberMask;
        if (_game.Globals.Battle.I32(8) != self)
        {
            SetSetup32(8, self);
            TellSlotAssigned(self);
        }
        for (int slot = 0; slot < members; slot++) UpdateName(slot, !_withFriends, grew);
    }

    /// <summary>FUN_0219A668.</summary>
    private void UpdateName(int slot, bool shown, bool isNew)
    {
        if (DataOf(AidOfSlot(slot)) is not { } d) return;
        var name = shown ? d.ShownNameBytes : d.NameBytes;
        var record = Record(slot)[..WiFiPersonalData.NameSize];
        if (record.SequenceEqual(name)) return;
        name.CopyTo(record);
        TellName(slot, isNew);
    }

    /// <summary>FUN_021671E4: the battle setup of somebody who is alone.</summary>
    private void SetUpAlone()
    {
        SetSetup32(0, 1);
        SetSetup32(4, 1);
        SetSetup32(8, 0);
        OwnRecord[..WiFiPersonalData.NameSize].CopyTo(Record(0));
        for (int i = 1; i < Slots; i++) Record(i)[..WiFiPersonalData.NameSize].Clear();
    }

    /// <summary>FUN_0219CD24.</summary>
    public bool CheckMembers()
    {
        if (IsOver || !IsLeader || _service.MemberCount == _count) return false;
        int gone = _mask & ~_service.MemberMask, lost = 0;
        for (int aid = 0; aid < CommSession.Machines; aid++)
            if ((gone >> aid & 1) != 0 && SlotOfAid(aid) is var s and >= 0) lost |= 1 << s;
        if (lost == 0) return false;
        _comm.SetDisconnected();
        GroupClosed = HasError = true;
        _slots.CopyTo(Own.Slots);
        ShowOwn();
        Own.LostSlots = lost;
        SendOwn();
        Own.LostSlots = 0;
        _game.Globals.Battle.SetDefaults();
        return true;
    }

    // ---- leaving ----

    /// <summary>FUN_0219AE24: stop playing with anybody.</summary>
    public void LeaveStrangers()
    {
        if (IsOver || !Own.Is(WiFiActivity.WithAnybody)) return;
        if (Stage == WiFiStage.Idle) _service.Cancel();
        else if (Stage == WiFiStage.Matched) CloseGroup();
    }

    /// <summary>FUN_0219AE88: close the own group for friends.</summary>
    public void LeaveAsHost()
    {
        if (IsOver || !(Own.Is(WiFiActivity.Host) || Own.Is(WiFiActivity.Host3)) || Stage is not (WiFiStage.Idle or WiFiStage.Group)) return;
        _result = -1;
        if (!_service.Cancel()) _service.CloseAll();
    }

    /// <summary>FUN_0219AF04: leave a friend's group.</summary>
    public void LeaveAsGuest()
    {
        if (IsOver || !(Own.Is(WiFiActivity.Guest) || Own.Is(WiFiActivity.Guest5))) return;
        if (Stage != WiFiStage.Idle)
        {
            LeaveGroup();
            return;
        }
        _result = -1;
        if (!_service.Cancel()) _service.CloseAll();
    }

    /// <summary>FUN_0219AFB0.</summary>
    public void LeaveGroup()
    {
        if (IsOver || Stage is not (WiFiStage.Matched or WiFiStage.Group)) return;
        bool host = Own.Is(WiFiActivity.Host), guest = Own.Is(WiFiActivity.Guest);
        if (!host && !guest && !Own.Is(WiFiActivity.WithAnybody)) return;
        if (host || (guest && IsLeader)) _service.Cancel();
        CloseGroup();
    }

    private void CloseGroup()
    {
        _result = -1;
        _service.CloseAll();
    }

    /// <summary>FUN_0219A588: it picks one of the substitute names; there is only one.</summary>
    public void PickSubstituteName() => Own.SetSubstituteName(_tables.SubstituteName);
    /// <summary>FUN_0219A62C.</summary>
    public byte[] SubstituteNameText => _tables.SubstituteNameText;

    /// <summary>FUN_0219BD9C: ask whether to end the connection, and end it (0x02166870).</summary>
    public void AskToLeave()
    {
        if (!IsOver && Stage > WiFiStage.Offline) _task = AskLeave;
    }

    /// <summary>FUN_0219A0A4: end it without a question or a word.</summary>
    public void End()
    {
        if (IsOver) return;
        CloseService();
        Disconnect();
        Finish();
    }

    private void CloseService()                                                       // FUN_02166AF0
    {
        if (!_opened) return;
        Stage = WiFiStage.Offline;
        _service.Close();
        _opened = false;
    }

    private void Disconnect()                                                         // FUN_021669E8
    {
        if (!_connecting) return;
        _service.Disconnect();
        _connecting = false;
        _comm.Wrappers.SleepAllowed = true;                                           // FUN_02086C24
        _comm.Wrappers.Antenna.Remove();                                              // FUN_02087980
    }

    /// <summary>FUN_02166314.</summary>
    private void Finish()
    {
        IsOver = true;
        _queue.Clear();
        SetUpAlone();
        if (_comm.WiFi == this) _comm.WiFi = null;
        Dispose();
    }

    public void Dispose()
    {
        IsOver = true;
        if (_disposed) return;
        _disposed = true;
        (_service as IDisposable)?.Dispose();
    }

    private bool _disposed;

    // ---- voice chat (libVCT): not in the port ----

    public void StartVoice() { }
    public void StopVoice() { }
    public void StopVoiceIfDone() { }
    public int VoiceOf(int player) => 0;
    public int LinkLevel => _service.LinkLevel;
}
