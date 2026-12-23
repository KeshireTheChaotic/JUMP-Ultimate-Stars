using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu pages 8 (0x021629BC, the host) and 9 (0x021629CC, a guest), CommuMenuDataMemberEnt.cpp (Add_Core 0x021627E4): two
/// players exchange their record and the deck chosen before (battle setup +0x24). The received pair goes into the save's list of
/// other players' decks. The menu then ends with code 7; back returns to page 7.
/// </summary>
public sealed class CommuExchangePage : CommuMemberPage, ICommWindow
{
    private readonly CommuMenuScene _menu;
    private readonly CommuEntryObj _entry;
    private readonly bool _host;                            // +0xAC
    private int _result;                                    // +0xB0
    private bool _waiting = true;                           // +0xAD: nothing was started yet
    private bool _closeSession = true;                      // +0xAE
    private int _decks, _records, _other;                   // +0xB4, +0xB8: slots whose deck / record came; +0xBC

    public CommuExchangePage(JusGame game, CommuMenuScene menu, bool host) : base(game, 4, host, exchange: true)
    {
        _menu = menu;
        _host = host;
        _entry = menu.Entry ??= CommuEntryObj.Init(game, null);
        if (host)
        {
            _entry.Host(2);                                                            // 0x02158DE0
            CommuMemberEntPage.OwnName(game).CopyTo(Members[0].Name);
            Members[0].Valid = true;
        }
        _entry.Forward = this;                                                         // 0x02158D7C
        game.Comm.ClearReady();                                                        // FUN_020882E0
        game.Comm.ClearProceed();                                                      // FUN_02088330
        Start();
    }

    public bool IsHost => _host;

    /// <summary>0x021629DC.</summary>
    void ICommWindow.OnCommMessage(CommMessage m)
    {
        if (m.Id != CommMessageId.Data || (CommCode)m.Code is not (CommCode.DeckDone or CommCode.RecordDone)) return;
        if (m.Value == BitConverter.ToInt32(Game.Globals.Battle.Raw, 8)) return;       // 0x020AFE98
        if ((CommCode)m.Code == CommCode.DeckDone) _decks |= 1 << m.Value;
        else _records |= 1 << m.Value;
        _other = m.Value;
    }

    /// <summary>0x02162AFC.</summary>
    private bool Broken(bool orDisconnected = true)
    {
        if (!CommuMemberEntPage.IsBroken(Game.Comm, orDisconnected)) return false;
        _closeSession = false;
        return true;
    }

    /// <summary>0x02162DCC.</summary>
    protected override IEnumerable<int> Check()
    {
        if (!_waiting) yield break;
        var comm = Game.Comm;
        if (_result < 1)
        {
            if (_entry.Started)
            {
                comm.Wrappers.SendReady(comm.Wrappers.LocalSlot);
                _result = 1;
            }
        }
        else
        {
            if (Broken())
            {
                yield return 1;
                yield break;
            }
            bool all = true;
            if (comm.Wrappers.IsHost)
                for (int s = 1; s < comm.Wrappers.PlayerCount; s++) all &= comm.IsReady(s);
            else all = comm.MayProceed;
            if (all)
            {
                if (comm.Wrappers.IsHost)
                {
                    comm.ClearReady();
                    comm.Wrappers.SendProceed();
                }
                else comm.ClearProceed();
                foreach (int f in Exchange()) yield return f;
                yield return 1;
                yield break;
            }
        }
        if (!_entry.Failed) yield break;
        _result = -2;
        Locked = true;
        Effect(Game, 0xB);
        foreach (int f in ShowAndWait(0x51)) yield return f;
        yield return 1;
    }

    /// <summary>0x02162B54.</summary>
    private IEnumerable<int> Exchange()
    {
        var comm = Game.Comm;
        var w = comm.Wrappers;
        Locked = true;
        _waiting = false;
        int own = w.LocalSlot;
        w.SendReady(own);
        yield return 0;
        while (!comm.IsReady(own ^ 1))
        {
            if (Broken()) yield break;
            yield return 0;
        }
        comm.ClearReady();
        var save = Game.Globals.Save.Image.Data;
        WiFiGame.ExportOwn(Game, save.AsSpan(0xAB8 + 0x40, 12));                       // 0x0219BACC
        byte[] deck = save.AsSpan(0xB04 + Game.Globals.Battle.Raw[0x24] * 0x5C, 0x5C).ToArray();   // FUN_02071F10
        byte[] record = save.AsSpan(0xAB8, 0x4C).ToArray();
        w.SendRecord(record, own);
        yield return 0;
        w.SendDeck(deck, own);
        while (_records == 0 || _decks == 0)
        {
            if (Broken()) yield break;
            yield return 0;
        }
        w.SendReady(own);
        yield return 0;
        if (own == 0)
        {
            while (!comm.IsReady(1))
            {
                if (Broken()) yield break;
                yield return 0;
            }
            comm.Disconnect();                                                         // FUN_0208C17C
        }
        else
            while (!_entry.Failed)                                                     // until the host has gone
            {
                if (Broken(false)) yield break;
                yield return 0;
            }
        _entry.End(true);
        _menu.Entry = null;
        w.SleepAllowed = true;                                                         // FUN_02086C24

        int index = ReceivedDecks.Receive(Game, Game.Globals.PlayerRecords.Of(_other),
            Scenes.Ov06.BattleDeckCopies.Of(Game.Globals)[_other], 4);                  // FUN_02070CA4
        if (index < 0)
        {
            Game.Halt("0x02162B54 stores the received deck at entry -1 of a full list");
            yield break;
        }
        Game.Globals.Battle.Raw[0x20] = 2;                                             // 0x020AFEB0
        Game.Globals.Battle.Raw[0x24] = (byte)index;                                   // 0x020AFEB4
        foreach (int f in ShowAndWait(0x4D)) yield return f;
    }

    /// <summary>0x02162FBC. Unlike 0x02159FC8 a guest's rows are never taken away again.</summary>
    protected override void UpdateMembers()
    {
        if (!_waiting) return;
        if (_host) CommuMemberEntPage.HostMembers(_entry, Members, 0);
        else if (_entry.LocalSlot >= 0)
        {
            Local = _entry.LocalSlot;
            CommuMemberEntPage.FillGuest(Game, _entry, Members, clear: false);
        }
    }

    /// <summary>0x02162F50.</summary>
    protected override void Decide()
    {
        Locked = true;
        Game.Comm.CloseEntry();                                                        // FUN_0208A3DC
        Game.Comm.Start();                                                             // FUN_0208BF9C
        _result = 1;
    }

    /// <summary>0x02162F78.</summary>
    protected override void Cancel() => _result = -1;

    /// <summary>0x02163148.</summary>
    protected override void Next()
    {
        if (_result < 0) _menu.Page = 7;
        else _menu.EndWith(7);
    }

    protected override void Ended()
    {
        if (_menu.Entry is null) return;                                               // it ended with the exchange
        _entry.End(_closeSession);
        _menu.Entry = null;
    }
}
