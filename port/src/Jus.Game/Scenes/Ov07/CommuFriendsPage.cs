using Jus.Game.Net.Comm;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu page 16, CommuMenuWiFiFrMatch.cpp (Add 0x0215579C): the friends who host a group. The page first brings the
/// friend list up to date, then the session looks at the friends all the time. A row opens page 18, "become the host" page
/// 17, back page 14.
/// </summary>
public sealed class CommuFriendsPage : CommuHostListPage
{
    private readonly CommuMenuScene _menu;
    private readonly WiFiGame? _wifi;
    private readonly int[] _friends = new int[WiFiGame.FriendCount];                   // +0x5B8
    private int _chosen, _friend;                                                      // +0x5F0, +0x5F4

    public CommuFriendsPage(JusGame game, CommuMenuScene menu) : base(game, WiFiGame.FriendCount, pairs: false, openCounts: true)
    {
        _menu = menu;
        _wifi = game.Comm.WiFi as WiFiGame;
        Array.Fill(_friends, -1);
        if (_wifi is not null)
        {
            _wifi.RefreshFriends = true;                                               // 0x0219BECC
            _wifi.IsScanning = false;                                                  // 0x0219BF0C
            (_wifi.Request, _wifi.GroupSize) = (4, 4);                                 // 0x0219ADF4, 0x0219AE0C
            _wifi.Window.Attach(new CommuWindow(Window), 0, false);                    // 0x021559F0
        }
        Start();
    }

    private bool HasError => _wifi is { IsOver: false, Window.HasError: true };        // 0x021A3264
    protected override bool Alive => !HasError;                                        // 0x02155970

    /// <summary>0x02155988.</summary>
    protected override bool Waiting => !HasError && (_wifi is { IsOver: false, RefreshFriends: true } || _wifi is not { IsOver: false, IsScanning: true });

    protected override void Choose(int id)                                             // 0x021559C0
    {
        _chosen = id;
        if (id != HostRow) _friend = _friends[id];
    }

    protected override void ChooseBack() => _chosen = -1;                              // 0x021559E4
    protected override void Dark() => _wifi?.Window.Detach();                          // 0x02155A08

    /// <summary>0x02155A3C.</summary>
    protected override void UpdateEntries()
    {
        if (_wifi is not { IsOver: false, RefreshFriends: false }) return;
        int n = 0;
        foreach (var g in _wifi.FriendGroups)
        {
            if (g.Friend < 0) continue;
            ref var e = ref Entries[n];
            var name = _wifi.FriendRecord(g.Friend)[..0x14];
            bool other = _friends[n] != g.Friend;
            if (other && ChangedFrom < 0) ChangedFrom = n;
            if (other || e.Open != g.Open || !e.Name.AsSpan().SequenceEqual(name) || e.Players != g.Members || e.OnTheWay != g.OnTheWay)
            {
                (e.Valid, e.Open, e.Changed, e.Players, e.OnTheWay) = (true, g.Open, true, g.Members, g.OnTheWay);
                name.CopyTo(e.Name);
                _friends[n] = g.Friend;
            }
            n++;
        }
        if (n < _friends.Length && _friends[n] != -1 && ChangedFrom < 0) ChangedFrom = n;
        for (; n < Entries.Length; n++)
        {
            Entries[n].Valid = false;
            _friends[n] = -1;
        }
    }

    /// <summary>0x02155C20.</summary>
    protected override void Next()
    {
        if (_chosen is < 0 or HostRow) _wifi?.LeaveAsGuest();                          // 0x0219AF04
        if (_chosen < 0) _menu.Page = 0xE;
        else if (_chosen == HostRow) _menu.Page = 0x11;
        else
        {
            _menu.Arg20 = _friend;                                                     // FUN_0214DDA4
            _menu.Page = 0x12;
        }
    }
}
