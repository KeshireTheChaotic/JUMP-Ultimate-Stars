using Jus.Game.Net.Wfc;

namespace Jus.Game.Net.Comm;

/// <summary>What the service calls (0x02167358, 0x0219CE1C..0x0219D644).</summary>
public sealed partial class WiFiGame
{
    private int _announced;                                                           // +0xA50: machines that are in for good
    private int _asked;                                                               // +0xA51

    /// <summary>0x02167358.</summary>
    private void LoggedIn(int error, int profileId)
    {
        if (error != 0) return;
        Stage = WiFiStage.LoggedIn;
        Own.SetProfile(User);                                                         // FUN_021A1D90
        ShowOwn();
        _service.FriendAccepted = FriendAccepted;
        _service.Received = OnReceived;
        _service.ReceiveTimeout = null;
        _service.Closed = ConnectionClosed;
        _inBattle = false;
    }

    private void ShowComing()                                                         // FUN_0219A384, FUN_0219A3C0
    {
        Own.GuestsComing = _coming;
        ShowOwn();
    }

    /// <summary>FUN_0219CB58 and the ten seconds each machine gets.</summary>
    private void WatchForSilence()
    {
        _service.ReceiveTimeout = Silent;
        for (int aid = 0; aid < Slots; aid++)
            if (aid != _service.SelfAid && _service.IsMember(aid)) _service.SetReceiveTimeout(aid, ReceiveLimit);
    }

    /// <summary>0x0219CFBC.</summary>
    private void Joined(int error, bool cancelled, bool self, bool isHost, int friend)
    {
        if (error != 0) return;
        if (cancelled)
        {
            if (self)
            {
                if (IsLeader) _result = -1;
            }
            else if (isHost || (_service.MemberMask & 1) == 0) _result = -1;
            else if (_service.SelfAid == 0)
            {
                _coming--;
                ShowComing();
                SendOwn();
            }
            return;
        }
        if (isHost) return;
        if (self) _result = 1;
        else if (_service.SelfAid == 0)
        {
            if (friend >= 0) Own.AddGuest(Friend(friend).ProfileIdFor(User));
            ShowOwn();
            SendMessage104();
        }
        else _announced = _service.MemberMask;
        WatchForSilence();
    }

    /// <summary>FUN_0219FB60: the leader wants everybody's data.</summary>
    private void SendMessage104()
    {
        if (IsLeader) SendOwnGame(ShowYourself, []);
    }

    /// <summary>0x0219D144: a friend is on the way.</summary>
    private void Joining(int friend)
    {
        if (_service.SelfAid != 0) return;
        _coming++;
        ShowComing();
        SendOwn();
    }

    /// <summary>FUN_0219B6BC.</summary>
    private bool ExchangeOn => _exchange != 0 || _sync == 2;

    /// <summary>0x0219CE8C: nothing came from a machine for ten seconds.</summary>
    private void Silent(int aid)
    {
        if (_inBattle)
        {
            _service.CloseConnection(aid);
            return;
        }
        _closing = _keepEntry;
        _service.CloseConnection(aid);
        _closing = false;
        if (_keepEntry) SendEndRequest();                                             // FUN_020871D0
    }

    /// <summary>0x0219D1AC.</summary>
    private void ConnectionClosed(int error, bool local, bool isHost, int aid, int friend)
    {
        if (error != 0) return;
        if (Own.Is(WiFiActivity.WithAnybody))
        {
            if (local || _inBattle) return;
            if (!ExchangeOn) _result = -1;
            _service.CloseAll();
            return;
        }
        if (!local && (isHost || Leads(aid)))
        {
            if (!ExchangeOn) _result = -1;
            _service.CloseAll();
            return;
        }
        bool lead = IsLeader && aid != _service.SelfAid;
        if (!_inBattle)
        {
            if (lead)
            {
                if (friend >= 0) Own.RemoveGuest(Friend(friend).ProfileIdFor(User));
                if (!_closing)
                {
                    if (_result >= 0)
                    {
                        if (SlotOfAid(aid) < 0) _coming--;
                        Own.GuestsComing = _coming;
                        FreeSlot(SlotOfAid(aid));
                        _slots.CopyTo(Own.Slots);
                        ShowOwn();
                        SendOwn();
                    }
                    if (!IsClosed)
                    {
                        TellSlotLeft(UsedSlots);
                        if (_result >= 0) UpdateGroup();
                    }
                }
            }
        }
        else if (!IsClosed)
        {
            if (lead && friend >= 0) Own.RemoveGuest(Friend(friend).ProfileIdFor(User));
            TellSlotLeft(SlotOfAid(aid));
        }
        if (!local) _announced = _service.MemberMask;
    }

    // ---- the leader closes the group; the others say yes or no ----

    public void SetMatchingFlag(bool on)                                              // FUN_0219B1C4, FUN_021A1E28
    {
        if (Own.Matching == on) return;
        Own.Matching = on;
        ShowOwn();
    }

    /// <summary>FUN_0219B19C: the leader's flag.</summary>
    public bool MatchingFlag => Own.Matching;

    private void SetFlag2(bool on)                                                    // FUN_021A1E68
    {
        if (Own.Flag2 == on) return;
        Own.Flag2 = on;
        ShowOwn();
    }

    /// <summary>What the friend whose group this machine joined shows beside their status (FUN_0219B0E8 with +0x59).</summary>
    private WiFiPersonalData? HostOnList => FriendToJoin >= 0 ? DataOfFriend(FriendToJoin) : null;

    /// <summary>FUN_0219B1F8: flag 2 of the host.</summary>
    public bool HostFlag2 => _service.SelfAid == 0 ? Own.Flag2 : _service.IsMember(0) && HostOnList is { Flag2: true };

    /// <summary>FUN_0219B26C.</summary>
    public void SetFlag2WithMembers(bool on)
    {
        Own.Members = _service.MemberMask;
        Own.Flag2 = on;                                                               // FUN_021A1EA8
        ShowOwn();
        _announced = _asked = _service.MemberMask;
    }

    /// <summary>FUN_0219B2E4.</summary>
    public void AnswerFlag2(bool on)
    {
        SetFlag2(on);
        SendOwn();
        if (_service.SelfAid != 0) _announced = _asked = HostOnList?.Members ?? 0;
    }

    /// <summary>FUN_0219B36C.</summary>
    public bool AllHaveFlag2
    {
        get
        {
            for (int aid = 0; aid < Slots; aid++)
                if ((_asked >> aid & 1) != 0 && _service.IsMember(aid) && DataOf(aid) is not { Flag2: true }) return false;
            return true;
        }
    }

    /// <summary>FUN_0219B408.</summary>
    public bool AskedAreMembers => _asked == _service.MemberMask;

    /// <summary>FUN_0219B448.</summary>
    public void SetFlag4(bool on)
    {
        if (Own.Flag4 != on)                                                          // FUN_021A1EC4
        {
            Own.Flag4 = on;
            ShowOwn();
        }
        SendOwn();
    }
}
