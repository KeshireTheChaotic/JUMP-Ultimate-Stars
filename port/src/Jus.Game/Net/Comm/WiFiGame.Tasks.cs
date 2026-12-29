using Jus.Game.Net.Wfc;

namespace Jus.Game.Net.Comm;

/// <summary>The connection: tasks 0x02166388..0x02167180 of overlay 7 and the idle and group tasks 0x0219BDEC, 0x0219C074 and
/// 0x0219C198 of overlay 10. The object runs one of them each frame.</summary>
public sealed partial class WiFiGame
{
    private const int ReceiveLimit = 10000;                                           // milliseconds of silence after which a machine is gone
    private const int FullGroupTime = 60000;                                          // FUN_02166B14: then two are enough

    // ---- account ----

    /// <summary>0x02166388.</summary>
    private void CheckAccount()
    {
        if (!User.IsValid)
        {
            User.Create(GameCode);
            User.ClearChanged();
        }
        // FUN_0206981C compares the account with the console it was made on. The port's accounts belong to the save, so the
        // question about another console's account (0x02166468) does not come up.
        _task = User.HasProfile ? AskConnect : AskNewAccount;
    }

    private uint GameCode => CodeOf(_tables);
    private static uint CodeOf(WiFiTables tables) =>
        System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(System.Text.Encoding.ASCII.GetBytes(tables.Service.GameCode));

    private void AskNewAccount() => Ask(0, 1, StartConnecting, GiveUp);               // 0x021663F0
    private void AskConnect() => Ask(7, 8, StartConnecting, GiveUp);                  // 0x02166570

    /// <summary>A window, and when it is closed its answer.</summary>
    private void Ask(int window, int answer, Action yes, Action no)
    {
        if (Window.Dialog(window)) _task = Window.Dialog(answer) ? yes : no;
    }

    private void GiveUp() => Window.Dialog(0xD);                                         // 0x02166858

    // ---- connection and login ----

    /// <summary>0x021665B8.</summary>
    private void StartConnecting()
    {
        _comm.Wrappers.SleepAllowed = false;                                          // FUN_02086C38
        _comm.Wrappers.Antenna.Create(true);                                          // FUN_02087974
        Window.Dialog(9);
        if (!_connecting)
        {
            _connecting = true;
            _service.Connect();
        }
        _task = WaitForInternet;
    }

    /// <summary>0x0216660C and 0x02166634.</summary>
    private void WaitForInternet()
    {
        _service.Process();                                                           // FUN_02175A18
        if (StopOnError() || _service.InternetState is not (4 or 7 or 8)) return;
        if (_service.InternetState == 4) _task = OpenService;
        else
        {
            ReadError();
            ShowError();
        }
    }

    /// <summary>0x02166674.</summary>
    private void OpenService()
    {
        if (!_opened)
        {
            _opened = true;
            _service.Open(User, SaveData.AsMemory(FriendsAt, FriendCount * WfcFriendData.Size), FriendCount, _tables.Service);
            _localError = 0;
            if (!_service.Login(TextOf(_loginName), LoggedIn))
            {
                ReadError();
                ShowError();
                return;
            }
        }
        _task = WaitForLogin;
    }

    public static string TextOf(ReadOnlySpan<byte> utf16)
    {
        var s = new System.Text.StringBuilder();
        for (int i = 0; i + 1 < utf16.Length && (utf16[i] | utf16[i + 1]) != 0; i += 2) s.Append((char)(utf16[i] | utf16[i + 1] << 8));
        return s.ToString();
    }

    /// <summary>0x02166710.</summary>
    private void WaitForLogin()
    {
        if (Step() || Stage != WiFiStage.LoggedIn || !Window.Dialog(0xA)) return;
        _task = TakeAccountChanged() ? SaveAccount : CheckName;
    }

    /// <summary>0x0216679C.</summary>
    private void SaveAccount()
    {
        if (!Step() && Window.Dialog(0xB)) _task = CheckName;
    }

    /// <summary>0x02166760: a name the server refused is not shown to strangers.</summary>
    private void CheckName()
    {
        if (Step()) return;
        if (_service.NameCheck == 2)
        {
            // FUN_0219A588 picks a row of the table with a random number; the table has one
            _game.BattleRandom.Next();
            Own.SetSubstituteName(_tables.SubstituteName);
        }
        _task = AskForFriends;
    }

    /// <summary>0x021667CC.</summary>
    private void AskForFriends()
    {
        if (!Step() && _service.UpdateFriends(FriendsUpdated, FriendSeen, FriendMerged)) _task = WaitForFriends;
    }

    /// <summary>0x02166810.</summary>
    private void WaitForFriends()
    {
        if (Step() || _result == 0) return;
        FriendsChanged();
        RefreshFriends = false;
        Stage = WiFiStage.Idle;
        _inGroupCall = false;
        ClearNewSlots();
        _task = Idle;
    }

    // ---- idle ----

    /// <summary>0x0219BDEC.</summary>
    private void Idle()
    {
        if (Step()) return;
        if (RefreshFriends)
        {
            _result = 0;
            _task = AskForFriends;
            return;
        }
        _task = Request switch
        {
            1 => StartStrangers,
            3 => _inGroupCall ? WaitForEnd : StartHosting,
            4 => _inGroupCall ? ScanFriends : StartJoining,
            _ => Idle,
        };
    }

    /// <summary>FUN_0219BF84.</summary>
    private void BackToIdle()
    {
        Request = 0;
        Stage = WiFiStage.Idle;
        _sync = 0;
        _inGroupCall = false;
        ClearSlots();
        ClearNewSlots();
        _slots.CopyTo(Own.Slots);
        SetActivity(WiFiActivity.None);
        SetFlag2(false);
        GroupClosed = false;
        _task = Idle;
    }

    /// <summary>What the three ways into a group clear first.</summary>
    private void Prepare()
    {
        SetUpAlone();                                                                 // FUN_021671E4
        ClearSlots();
        Array.Fill(_playerFriends, (sbyte)-1);                                        // FUN_0219A328
        ClearPings();                                                                 // FUN_0219D964
        ClearBarrier();                                                               // FUN_0219D984
        ForgetOthers();                                                               // FUN_021671B8
        ResetSender();                                                                // FUN_0219D908
        _service.ReceiveTimeout = null;                                               // FUN_0219CB6C
        _inBattle = false;
    }

    private void ForgetOthers()
    {
        foreach (var o in _others) Array.Clear(o.Raw);
        SetSetup32(0, 1);
        SetSetup32(4, 1);
    }

    private void ClearSessionFlags()
    {
        _comm.ClearDisconnectFlags();                                                 // FUN_02088234
        _comm.ClearReady();                                                           // FUN_020882E0
        _comm.ClearProceed();                                                         // FUN_02088330
        _keepEntry = false;
        _result = 0;
    }

    // ---- with anybody ----

    /// <summary>0x02166B14.</summary>
    private void StartStrangers()
    {
        if (Step()) return;
        Own.SetRecord(RecordU16(2), RecordU16(4));                                    // FUN_021A1CFC
        _service.SetMatchKey(_tables.MatchKey, _tables.MatchValue);
        _service.SetEarlyStart(true, 2, FullGroupTime);
        Prepare();
        SetActivity(WiFiActivity.WithAnybody);
        _withFriends = false;
        _task = FindStrangers;
        FindStrangers();
    }

    /// <summary>0x02166BB8.</summary>
    private void FindStrangers()
    {
        string filter = Fill(Fill(_tables.MatchFilter, _tables.MatchKey), _tables.MatchValue); // sprintf
        ClearSessionFlags();
        if (_service.ConnectToAnybody(GroupSize - 1, filter, StrangersFound))
        {
            _task = WaitForStrangers;
            SearchTime = 0;
            SearchTimeOver = false;
        }
        else if (_service.CanCancel) _service.Cancel();
    }

    private static string Fill(string format, string value) =>
        format.IndexOf("%s", StringComparison.Ordinal) is var at and >= 0 ? format.Remove(at, 2).Insert(at, value) : format;

    /// <summary>0x021673E0.</summary>
    private void StrangersFound(int error, bool cancelled)
    {
        if (error == 0) _result = (sbyte)(cancelled ? -1 : 1);
    }

    /// <summary>0x02166C4C.</summary>
    private void WaitForStrangers()
    {
        if (Step()) return;
        if (_result > 0)
        {
            Stage = WiFiStage.Matched;
            SlotsByAid();
            _announced = _service.MemberMask;
            SendOwn();
            _task = WaitForTheirData;
            SearchTimeOver = false;
        }
        else if (_result < 0)
        {
            BackToIdle();
            SearchTimeOver = false;
        }
        else
        {
            if (_service.EarlyStart(out long elapsed) == 1) SearchTimeOver = true;
            SearchTime = elapsed;
        }
    }

    /// <summary>0x02166D14.</summary>
    private void WaitForTheirData()
    {
        if (Step()) return;
        if (_result < 0)
        {
            BackToIdle();
            SearchTimeOver = false;
            return;
        }
        if (!EverybodyKnown) return;
        Stage = WiFiStage.Group;
        _wait = 0;
        _task = InGroup;
        _count = _service.MemberCount;
        _mask = _service.MemberMask;
        WatchForSilence();
        SetSetup32(8, -1);
        Record(0)[..WiFiPersonalData.NameSize].Clear();
        UpdateGroup();
        Matched?.Invoke();
    }

    // ---- with friends ----

    /// <summary>0x02166DF8.</summary>
    private void StartHosting()
    {
        if (Step()) return;
        _service.SetEntryBlock(false);
        Prepare();
        Own.ClearGuests();
        Array.Clear(_wantToJoin);                                                     // FUN_0219D648
        SetMatchingFlag(true);
        SetActivity(WiFiActivity.Host);
        _withFriends = true;
        ClearSessionFlags();
        _coming = 0;
        ShowComing();
        if (!_service.Host(GroupSize - 1, Joined, Joining))
        {
            ReadError();
            ShowError();
            return;
        }
        _inGroupCall = true;
        Stage = WiFiStage.Group;
        _wait = 0;
        _task = InGroup;
        AddSlot(_service.SelfAid);
        SetSetup32(8, LocalSlot);
        TellSlotAssigned(LocalSlot);
        Own.NameBytes.CopyTo(Record(LocalSlot));
        TellName(LocalSlot, true);
    }

    /// <summary>0x02166F60.</summary>
    private void StartJoining()
    {
        if (Step()) return;
        SetActivity(WiFiActivity.Guest);
        _withFriends = true;
        ClearFriendGroups();
        FriendToJoin = -1;
        _inGroupCall = true;
        _result = 0;
        _task = ScanFriends;
    }

    /// <summary>0x02166FC4: look at the friends' groups until the player has chosen one.</summary>
    private void ScanFriends()
    {
        if (Step()) return;
        if (_result < 0)
        {
            BackToIdle();
            return;
        }
        RefreshFriends = false;
        IsScanning = true;
        LookAtFriends();
        if (FriendToJoin < 0) return;
        _task = JoinFriend;
        _inGroupCall = false;
        IsScanning = false;
    }

    /// <summary>0x0216703C.</summary>
    private void JoinFriend()
    {
        if (Step()) return;
        _coming = 0;
        ShowComing();
        Prepare();
        ClearSessionFlags();
        if (!_service.Join(FriendToJoin, Joined))
        {
            ReadError();
            ShowError();
            return;
        }
        _inGroupCall = true;
        _task = WaitForHost;
    }

    /// <summary>0x02167100.</summary>
    private void WaitForHost()
    {
        if (Step()) return;
        if (_result < 0) BackToIdle();
        else if (_result > 0) _task = WaitForSlot;
    }

    /// <summary>0x02167134: the host gives this machine a slot when its data has arrived there.</summary>
    private void WaitForSlot()
    {
        if (Step()) return;
        if (_result < 0) BackToIdle();
        else if (LocalSlot >= 0)
        {
            Stage = WiFiStage.Group;
            _wait = 0;
            _task = InGroup;
        }
    }

    /// <summary>0x02167180.</summary>
    private void WaitForEnd()
    {
        if (!Step() && _result < 0) BackToIdle();
    }

    // ---- in a group ----

    /// <summary>0x0219C074.</summary>
    private void InGroup()
    {
        if (Step()) return;
        if (_result < 0)
        {
            BackToIdle();
            return;
        }
        if (_sync != 2)
        {
            KeepAlive();
            return;
        }
        _inBattle = true;                                                             // FUN_0219A41C
        _exchangeFrame = 0;
        _exchange = 5;
        _task = InExchange;
    }

    /// <summary>0x0219C198: the battle's inputs go round. The rollback session does that in the port.</summary>
    private void InExchange()
    {
        if (Step()) return;
        if (_result < 0)
        {
            BackToIdle();
            _exchange = 0;
            return;
        }
        if (_sync != 2)
        {
            _exchange = 0;
            _wait = 0;
            _task = InGroup;
            return;
        }
        KeepAlive();                                                                  // the original's exchange sends every frame, in the menus too
        RunExchange();
    }

    // ---- leaving ----

    /// <summary>0x02166870.</summary>
    private void AskLeave()
    {
        if (Step()) return;
        IsLeaving = true;
        if (!Window.Dialog(0xE)) return;
        if (Window.Dialog(0xF))
        {
            SetActivity(WiFiActivity.None);
            if (RefreshFriends) { _task = LeaveAfterFriends; return; }
            FriendsChanged();
            _task = LeaveNow;
            return;
        }
        if (Stage is WiFiStage.Idle or WiFiStage.Matched) _task = Idle;
        else if (Stage == WiFiStage.Group) _task = InGroup;
        IsLeaving = false;
    }

    /// <summary>+0x50.</summary>
    public bool IsLeaving { get; private set; }

    /// <summary>0x02166920.</summary>
    private void LeaveAfterFriends()
    {
        if (Step() || _result == 0) return;
        FriendsChanged();
        _task = LeaveNow;
    }

    /// <summary>0x02166958.</summary>
    private void LeaveNow()
    {
        IsLeaving = true;
        SetActivity(WiFiActivity.None);
        Window.Dialog(0x10);
        CloseService();
        Disconnect();
        _task = SayGoodbye;
    }

    /// <summary>0x0216699C.</summary>
    private void SayGoodbye()
    {
        if (Window.Dialog(0x11)) Finish();
    }

    // ---- after an error window ----

    /// <summary>FUN_021672A0: what the error costs, done while its window is up. The number goes to <see cref="Recover"/>.</summary>
    internal int CleanUpAfterError()
    {
        if (_localError != 0) _recovery = 1;
        else
        {
            _service.ClearError();
            _recovery = _error.Kind switch
            {
                WfcErrorKind.CloseService => _error.Code == -80430 ? 1 : 2,
                WfcErrorKind.Disconnect => 3,
                WfcErrorKind.Fatal => 4,
                _ => 0,
            };
        }
        if (_recovery is 1 or 2 or 3) CloseService();
        if (_recovery is 2 or 3)
        {
            Disconnect();
            _service.ClearError();
        }
        return _recovery;
    }

    private int _recovery;                                                            // +0x38

    /// <summary>FUN_02167344 and FUN_02167234, after the window: true = the session goes on (it logs in again).</summary>
    /// <param name="tryAgain">The window belongs to a menu that can go on.</param>
    internal bool Recover(bool tryAgain)
    {
        _localError = 0;
        _error = default;
        if (!tryAgain) return false;
        if (_recovery == 1)
        {
            Request = 0;
            Stage = WiFiStage.Offline;
            _task = OpenService;
        }
        return _recovery is 0 or 1;
    }
}
