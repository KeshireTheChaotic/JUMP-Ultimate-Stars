namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu pages 7 and 11: the plain host list (<see cref="CommuHostListPage"/>) with the wireless hosts that were found.
/// Page 7, CommuMenuDataLeaderSel.cpp (Add 0x021624E8), looks for a partner to exchange data with; back ends the menu with code
/// 7. Page 11, CommuMenuQuizLeaderSel.cpp (Add 0x0216321C), looks for a quiz; back returns to page 1. A row opens page 9 / 13,
/// "become the host" page 8 / 12.
/// </summary>
public sealed class CommuNearbyHostsPage : CommuHostListPage
{
    private readonly CommuMenuScene _menu;
    private readonly CommuEntryObj _entry;
    private readonly bool _exchange;
    private int _chosen;                                    // +0x38

    public CommuNearbyHostsPage(JusGame game, CommuMenuScene menu, bool exchange)
        : base(game, CommuEntryObj.PartnerCount, pairs: exchange, openCounts: false)
    {
        _menu = menu;
        _exchange = exchange;
        _entry = menu.Entry = CommuEntryObj.Init(game, menu.Entry);
        _entry.Search(exchange ? 2 : 1);                                               // 0x02158E40
        ChangedFrom = 0;
        Start();
    }

    /// <summary>0x02162784, 0x021634B4.</summary>
    protected override bool Alive => true;

    /// <summary>CommuMenuWLLeaderState.cpp 0x02159AF4.</summary>
    protected override void UpdateEntries()
    {
        int from = _entry.PartnersChanged;                                             // 0x021596D4
        if (from < 0) return;
        for (int i = from; i < Entries.Length; i++)
        {
            ref readonly var p = ref _entry.Partners[i];
            ref var e = ref Entries[i];
            (e.Valid, e.Changed) = (p.Valid, true);
            if (p.Info is not { } info) continue;
            info.NameBytes.CopyTo(e.Name);
            e.Players = info.Players;
        }
        ChangedFrom = from;
        _entry.PartnersChanged = -1;                                                   // 0x021596E8
    }

    /// <summary>0x0216278C, 0x021634BC.</summary>
    protected override void Choose(int id)
    {
        _chosen = id;
        if (id != HostRow) _entry.Join(id, false);                                     // 0x02159700
    }

    /// <summary>FUN_0208BB00 has not returned yet in the original.</summary>
    protected override bool Settling => _entry.Joining;

    /// <summary>0x021627D0, 0x02163500.</summary>
    protected override void ChooseBack()
    {
        _chosen = -1;
        Game.Comm.Disconnect();                                                        // FUN_0208C17C
    }

    /// <summary>0x02162734, 0x02163464.</summary>
    protected override void Next()
    {
        if (_chosen >= 0) _menu.Page = (_exchange ? 8 : 12) + (_chosen == HostRow ? 0 : 1);
        else if (_exchange) _menu.EndWith(7);
        else _menu.Page = 1;
    }

    /// <summary>0x02162694, 0x021633C4.</summary>
    protected override void Ended()
    {
        if (_chosen >= 0) return;
        _entry.End(true);                                                              // 0x02158D24
        _menu.Entry = null;
        Game.Comm.Wrappers.SleepAllowed = true;                                        // FUN_02086C24
    }
}
