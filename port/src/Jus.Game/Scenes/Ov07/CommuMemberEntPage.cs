using Jus.Game.Net.Comm;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenuWLCmnMemEnt.cpp (overlay 7; Add 0x02159B94, update 0x02159D98, member list 0x02159FC8, end 0x0215A168): the group of
/// a wireless battle (pages 3, the host, 0x0215C1A4, and 4, a guest, 0x0215C1F8) and of a wireless quiz (pages 12
/// 0x02163514 and 13 0x02163568, without watchers). The host starts with OK (Start key) once two are there; when everybody
/// has answered, the menu ends with code 2 (quiz: 8). Back returns to the host list, page 2 (quiz: 11).
/// </summary>
public sealed class CommuMemberEntPage : CommuMemberPage
{
    private readonly CommuMenuScene _menu;
    private readonly bool _host, _quiz;                     // +0xB0
    private readonly CommuEntryObj _entry;
    private int _result;                                    // +0xAC: 1 = started, -1 = cancelled
    private bool _done;                                     // +0xA4
    private bool _closeSession = true;                      // +0xA5

    public CommuMemberEntPage(JusGame game, CommuMenuScene menu, bool host, bool quiz = false) : base(game, 4, host, watchers: !quiz)
    {
        _menu = menu;
        (_host, _quiz) = (host, quiz);
        _entry = menu.Entry ??= CommuEntryObj.Init(game, null);
        if (host)
        {
            _entry.Host(quiz ? 1 : 0);                                                 // 0x02158DE0
            OwnName(game).CopyTo(Members[0].Name);
            Members[0].Valid = true;
        }
        game.Comm.ClearProceed();                                                      // FUN_02088330
        game.Comm.ClearReady();                                                        // FUN_020882E0
        Start();
    }

    /// <summary>FUN_02071F08.</summary>
    internal static ReadOnlySpan<byte> OwnName(JusGame game) => game.Globals.Save.Image.Data.AsSpan(0xAB8, CommInfo.NameSize);

    public bool IsHost => _host;

    /// <summary>0x02159D98.</summary>
    protected override IEnumerable<int> Check()
    {
        bool end = false;
        if (_done) end = true;
        else if (_result < 1)
        {
            if (_entry.Started)
            {
                Game.Comm.Wrappers.SendReady(Game.Comm.Wrappers.LocalSlot);
                _result = 1;
            }
        }
        else end = WaitForAll();
        if (!end && _entry.Failed)                                                     // 0x021598B8
        {
            _result = -1;
            Locked = true;                                                             // FUN_021586BC
            Effect(Game, 0xB);
            foreach (int f in ShowAndWait(0x51)) yield return f;
            end = true;
        }
        if (end) yield return 1;
    }

    /// <summary>The part after the start: everybody answers. True ends the page.</summary>
    private bool WaitForAll()
    {
        var comm = Game.Comm;
        var w = comm.Wrappers;
        if (IsBroken(comm, true))
        {
            _closeSession = false;
            return true;
        }
        if (!w.IsHost)
        {
            if (!comm.MayProceed) return false;
            comm.ClearProceed();
            comm.ClearReady();
            _done = true;
            return false;
        }
        int players = w.PlayerCount, watchers = w.MemberCount - players;
        for (int s = 1; s < players; s++) if (!comm.IsReady(s)) return false;
        for (int s = 4; s < watchers + 4; s++) if (!comm.IsReady(s)) return false;
        comm.ClearReady();
        w.SendProceed();
        comm.ClearReady();                                                             // the original does it twice
        w.SendProceed();
        _done = true;
        return false;
    }

    /// <summary>The session has an error (FUN_02086C4C), or <paramref name="orDisconnected"/> it was cut (FUN_020882C4), which
    /// then becomes one.</summary>
    internal static bool IsBroken(CommSession comm, bool orDisconnected)
    {
        if (comm.Wrappers.HasError) return true;
        if (!orDisconnected || !comm.IsDisconnected) return false;
        comm.ClearDisconnected();                                                      // FUN_02088290
        comm.Wrappers.RaiseError();                                                    // FUN_02086C94
        return true;
    }

    protected override void UpdateMembers() => WatcherCount = _host ? HostMembers(_entry, Members, WatcherCount) : GuestMembers(true);

    /// <summary>The host's list, when it changed (0x02159FC8, 0x02162FBC); gives the watchers.</summary>
    internal static int HostMembers(CommuEntryObj entry, Span<Member> members, int watchers)
    {
        if (entry.GuestsChanged < 0) return watchers;
        int n = 1;
        foreach (var g in entry.Guests)
            if (g.Valid && !g.Info!.Watcher && n < members.Length)
            {
                (members[n].Valid, members[n].OnTheWay) = (true, false);
                g.Info.NameBytes.CopyTo(members[n++].Name);
            }
        for (; n < members.Length; n++) members[n].Valid = false;
        entry.GuestsChanged = -1;                                                      // 0x0215979C
        return entry.Watchers;                                                         // 0x021597FC
    }

    private int GuestMembers(bool clear)
    {
        if (_entry.LocalSlot >= 0)
        {
            Local = _entry.LocalSlot;
            FillGuest(Game, _entry, Members, clear);
        }
        return _entry.Watchers;                                                        // 0x021598A4
    }

    /// <summary>A guest's list: the host, itself and who else is there, with the names that were sent.</summary>
    internal static void FillGuest(JusGame game, CommuEntryObj entry, Span<Member> members, bool clear)
    {
        int n = 0;
        for (int slot = 0; slot < members.Length; slot++)
        {
            if (slot != 0 && slot != entry.LocalSlot && !entry.Present(slot)) continue;
            members[n].Valid = true;
            game.Globals.PlayerRecords.Of(slot)[..CommInfo.NameSize].CopyTo(members[n++].Name);   // FUN_02070CDC
        }
        for (; clear && n < members.Length; n++) members[n].Valid = false;
    }

    /// <summary>0x02159D64.</summary>
    protected override void Decide()
    {
        InputOn = false;                                                               // 0x021B65BC
        Game.Comm.CloseEntry();                                                        // FUN_0208A3DC
        Game.Comm.Start();                                                             // FUN_0208BF9C
        _result = 1;
    }

    /// <summary>0x02159D84.</summary>
    protected override void Cancel()
    {
        _result = -1;
        Game.Comm.Disconnect();                                                        // FUN_0208C17C
    }

    /// <summary>0x0215C260 / 0x021635D0, 0x0215C24C / 0x021635BC.</summary>
    protected override void Next()
    {
        if (_result < 0) _menu.Page = _quiz ? 11 : 2;
        else _menu.EndWith(_quiz ? 8 : 2);
    }

    /// <summary>0x0215A168.</summary>
    protected override void Ended()
    {
        _menu.Entry = null;
        if (_result < 0) _entry.End(_closeSession);
        else
        {
            _entry.End(false);
            var b = Game.Globals.Battle.Raw;
            BitConverter.TryWriteBytes(b.AsSpan(8), Game.Comm.LocalSlot);              // 0x020AFE98
            BitConverter.TryWriteBytes(b, Game.Comm.PlayerCount);                      // 0x020AFE90
            BitConverter.TryWriteBytes(b.AsSpan(4), Game.Comm.PlayerCount);            // 0x020AFE94
        }
        Game.Comm.ClearProceed();
        Game.Comm.ClearReady();
    }
}
