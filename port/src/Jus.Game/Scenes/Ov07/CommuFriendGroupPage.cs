using Jus.Game.Net.Comm;
using Jus.Game.Net.Wfc;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu pages 17 (0x02155EFC, the host) and 18 (0x02155F08, a guest), CommuMenuWiFiMemberEnt.cpp (Add 0x02155D24): a group
/// of friends. The host starts with OK, and every machine agrees before the menu ends with code 0xF. Back returns to page 16.
/// </summary>
public sealed class CommuFriendGroupPage : CommuMemberPage
{
    /// <summary>+0xB4.</summary>
    private enum State { Host = 0, Member = 1, Joining = 2, LetGo = 3, Asking = 4, Full = 5 }

    private readonly CommuMenuScene _menu;
    private readonly WiFiGame? _wifi;
    private State _state;
    private int _friend;                                    // +0x10C
    private int _result;                                    // +0xAC
    private bool _done, _expected;                          // +0xA8, +0xA9: that the connection ends is this page's own doing
    private int _late;                                      // +0x110

    public CommuFriendGroupPage(JusGame game, CommuMenuScene menu, bool host) : base(game, 4, host)
    {
        _menu = menu;
        _wifi = game.Comm.WiFi as WiFiGame;
        game.Comm.ClearProceed();                                                      // FUN_02088330
        if (_wifi is { } wifi)
        {
            wifi.SetFlag4(false);                                                      // 0x0219B448
            if (host)
            {
                (wifi.Request, wifi.GroupSize) = (3, 4);
                wifi.SetMatchingFlag(true);                                            // 0x0219B1C4
            }
            else
            {
                _friend = menu.Arg20;                                                  // FUN_0214DDB0
                wifi.StatusOfFriend(_friend, out int members, out var data);
                if (members == 4 || data is { GuestCount: > 2 }) _state = State.Full;
                else if (data is not { Flag2: true })
                {
                    wifi.FriendToJoin = _friend;                                       // 0x0219B0B4
                    _state = State.Joining;
                }
                else
                {
                    wifi.AskHost(data.ProfileId);                                      // 0x0219D674
                    _state = State.Asking;
                }
            }
            wifi.Window.Attach(new CommuWindow(Window), 0, false);                     // 0x02156038
        }
        Run(Agree());
        Start();
    }

    private bool HasError => _wifi is { IsOver: false, Window.HasError: true };        // 0x021A3264

    /// <summary>0x02155F14.</summary>
    protected override IEnumerable<int> Check()
    {
        if (HasError || _done)
        {
            yield return 1;
            yield break;
        }
        if (_state == State.Host || _expected || _wifi is not { IsOver: false, IsLost: true }) yield break;   // 0x0219AF84
        _result = -1;
        _friend = -1;
        _wifi.AskHost(0);                                                              // 0x0219D6C4
        Locked = true;
        Effect(Game, 0xB);
        foreach (int f in ShowAndWait(0x51)) yield return f;
        yield return 1;
    }

    /// <summary>0x02155FF4.</summary>
    protected override void Decide()
    {
        Locked = true;
        _wifi?.SetMatchingFlag(false);
        _wifi?.SetFlag2WithMembers(true);                                              // 0x0219B26C
    }

    /// <summary>0x02156010.</summary>
    protected override void Cancel()
    {
        _result = -1;
        Leave();
        void Leave()
        {
            if (_state != State.Host) { _wifi?.LeaveAsGuest(); return; }               // 0x0219AF04
            _wifi?.SetMatchingFlag(false);
            _wifi?.LeaveAsHost();                                                      // 0x0219AE88
        }
    }

    /// <summary>The task 0x02156050: everybody says yes to the start.</summary>
    private IEnumerable<int> Agree()
    {
        for (; !_done; )
        {
            yield return 0;
            if (_wifi is not { IsOver: false, LocalSlot: >= 0 } wifi) continue;
            if (_late != 0)
            {
                BackOff = true;
                if (--_late != 0) continue;
                wifi.AnswerFlag2(true);                                                // 0x0219B2E4
                End(2);
                yield break;
            }
            if (!wifi.HostFlag2) continue;                                             // 0x0219B1F8
            BackOff = true;
            foreach (int f in Frames(0x3C)) yield return f;
            wifi.AnswerFlag2(true);
            while (!wifi.AllHaveFlag2) yield return 0;                                 // 0x0219B36C
            if (wifi.AskedAreMembers)                                                  // 0x0219B408
            {
                wifi.SetMatchingFlag(true);
                End(1);
                yield break;
            }
            if (wifi.LocalAid == 0)
            {
                wifi.SetMatchingFlag(true);
                wifi.SetFlag2WithMembers(false);
            }
            BackOff = false;
            Locked = false;
            Effect(Game, 2);
        }

        void End(int result)
        {
            _wifi!.DateFriends();                                                      // 0x0219CCBC
            Game.Comm.ClearSlotQueue();                                                // FUN_02088808
            _result = result;
            _done = true;
        }
    }

    /// <summary>0x021561A8.</summary>
    protected override void UpdateMembers()
    {
        if (_wifi is not { IsOver: false } wifi) return;
        if (_state == State.Member && wifi.IsLeader) wifi.LeaveAsGuest();              // 0x0219B634
        if (_state is State.Host or State.Member || wifi.LocalSlot > 0) ShowGroup(wifi);
        else
        {
            Local = -1;
            if (_friend >= 0) Join(wifi);
        }
    }

    private void ShowGroup(WiFiGame wifi)
    {
        Local = wifi.LocalSlot;
        if (_state == State.Joining) _state = State.Member;
        for (int i = 0; i < Members.Length; i++)
        {
            var data = wifi.DataOf(wifi.AidOfSlot(i));                                 // 0x0219B5AC(i, 0)
            Members[i].Valid = data is not null;
            Members[i].OnTheWay = false;
            data?.NameBytes.CopyTo(Members[i].Name);
        }
        int coming = wifi.LocalAid == 0 ? wifi.Coming + wifi.FriendsWaiting(0, WiFiGame.FriendCount)   // 0x0219A400, 0x0219D6F0
            : wifi.FriendToJoin >= 0 ? wifi.DataOf(0)?.GuestsComing ?? 0 : 0;          // 0x021A21F0
        for (int i = 0; i < Members.Length && coming > 0; i++)
        {
            if (Members[i].Valid) continue;
            Members[i].Valid = Members[i].OnTheWay = true;
            coming--;
        }
    }

    /// <summary>The way into the friend's group (switch at 0x02156314).</summary>
    private void Join(WiFiGame wifi)
    {
        bool online = wifi.StatusOfFriend(_friend, out int members, out var data) != WfcFriendStatus.Offline;   // 0x0219B0E8
        bool hosts = online && data is not null && data.Is(WiFiActivity.Host);
        switch (_state)
        {
            case State.Joining when !hosts:
                wifi.LeaveAsGuest();
                _result = -1;
                break;
            case State.Joining when !data!.Matching:                                   // 0x021A1F68
                wifi.LeaveAsGuest();
                if (data.GuestCount < 3) (_state, _expected) = (State.LetGo, true);
                else _state = State.Full;
                break;
            case State.LetGo when wifi.Own.Is(WiFiActivity.None):
                wifi.Request = 4;
                wifi.AskHost(data?.ProfileId ?? 0);                                    // 0x021A1DC4
                (_state, _expected) = (State.Asking, false);
                break;
            case State.Asking when !hosts || members == 4:
                wifi.LeaveAsGuest();
                _result = -1;
                break;
            case State.Asking when data!.Matching:                                     // 0x0219B1EC
                wifi.FriendToJoin = _friend;
                (_state, _late) = (State.Joining, 0xB4);
                break;
            case State.Full:
                _done = true;
                _result = -1;
                break;
        }
        Members[0].Valid = true;
        Members[0].OnTheWay = false;
        if (data is null) Array.Clear(Members[0].Name); else data.NameBytes.CopyTo(Members[0].Name);
        for (int i = 1; i < Members.Length; i++) Members[i].Valid = Members[i].OnTheWay = i <= members;
    }

    protected override void Dark() => _wifi?.Window.Detach();                          // 0x02156048

    /// <summary>0x02156440.</summary>
    protected override void Next()
    {
        if (_result < 1)
        {
            _wifi?.AskHost(0);
            _menu.Page = 0x10;
            return;
        }
        if (_wifi is { LocalAid: not 0 }) _wifi.AskHost(0);
        _wifi?.NewSlotsSeen();                                                         // 0x0219A564
        Game.Comm.Wrappers.SetMatchingFlag();                                          // FUN_02087600
        _menu.EndWith(0xF);
    }

    protected override void Ended()
    {
        if (_result > 0 && _wifi is { IsClosed: false }) _wifi.EndWithAnyLoss = true;  // 0x0219BF68
    }
}
