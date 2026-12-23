using System.Buffers.Binary;
using Jus.Game.Net.Comm;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenuWrlsEntryObj.cpp (overlay 7): the window object of the wireless session while a group is formed (0x0216AD78,
/// work 0xBEC). It keeps the hosts that were found, the machines that joined (host) and the taken slots (guest). It lives
/// from page 2 until the member entry page has ended, in <see cref="CommuMenuScene.Entry"/>. Init 0x02158C68, message handler
/// 0x02158E90.
/// </summary>
public sealed class CommuEntryObj : ICommWindow
{
    public const int PartnerCount = 12, GuestCount = 11;

    /// <summary>+0x10: 0xDC bytes: valid, the announced info (+4) and the whole announcement (+0x1C).</summary>
    public struct PartnerEntry
    {
        public bool Valid;
        public CommInfo? Info;
        public CommPartner? Host;
    }

    /// <summary>+0xA64: 0x22 bytes: valid, address (+4), info (+0xA; its byte 0x16 = +0x20 tells a watcher).</summary>
    public struct GuestEntry
    {
        public bool Valid;
        public byte[]? Address;
        public CommInfo? Info;
    }

    private readonly JusGame _game;
    private readonly PartnerEntry[] _partners = new PartnerEntry[PartnerCount];
    private readonly GuestEntry[] _guests = new GuestEntry[GuestCount];
    private readonly bool[] _present = new bool[4];                  // +0xBE1
    private int _maxGuests, _maxWatchers;                            // +8, +0xC
    private bool _joinOk = true;                                     // +0xBE8

    /// <summary>+4 (FUN_02158D7C): who gets the messages this object does not handle.</summary>
    public ICommWindow? Forward { get; set; }
    public ReadOnlySpan<PartnerEntry> Partners => _partners;
    public ReadOnlySpan<GuestEntry> Guests => _guests;
    /// <summary>+0xA60 (0x021596D4): the lowest partner entry that changed, or -1. 0x021596E8 clears it.</summary>
    public int PartnersChanged { get; set; } = -1;
    /// <summary>+0xBDC (0x02159788): the lowest guest entry that changed, or -1. 0x0215979C clears it.</summary>
    public int GuestsChanged { get; set; } = -1;
    /// <summary>+0xBE0 (0x021598A4).</summary>
    public int Watchers { get; private set; }
    /// <summary>+0xBE5 (0x02159868): the host started.</summary>
    public bool Started { get; private set; }
    /// <summary>+0xBE6 (0x0215988C): this machine's slot; -1 = not known yet.</summary>
    public int LocalSlot { get; private set; }
    /// <summary>+0xBE7.</summary>
    public bool Disconnected { get; private set; }

    private CommSession Comm => _game.Comm;

    /// <summary>0x02158C68: opens the session when there is no object yet, and resets the counters.</summary>
    public static CommuEntryObj Init(JusGame game, CommuEntryObj? old)
    {
        if (old is null) game.Comm.Wrappers.Open();
        var e = old ?? new CommuEntryObj(game);
        e.Watchers = 0;
        e.PartnersChanged = e.GuestsChanged = -1;
        return e;
    }

    private CommuEntryObj(JusGame game) => _game = game;

    /// <summary>0x02158D24: the end of the object; with <paramref name="close"/> also of the session.</summary>
    public void End(bool close)
    {
        if (close) _game.Comm.Wrappers.Close();
        else Comm.WindowClosed(this);
    }

    /// <summary>0x02158D90: how many may join to play and to watch, by the kind of group.</summary>
    private void SetLimits(int kind)
    {
        if (kind is < 0 or > 2) return;
        (_maxGuests, _maxWatchers) = kind switch { 0 => (3, 8), 1 => (3, 0), _ => (1, 0) };
    }

    /// <summary>0x02158DE0: open a group.</summary>
    public void Host(int kind)
    {
        SetLimits(kind);
        Comm.MaxPlayers = _maxGuests + 1;                                              // FUN_0208C1E4
        Comm.Host(this, kind);                                                         // FUN_0208B8EC
        LocalSlot = 0;
        BitConverter.TryWriteBytes(_game.Globals.Battle.Raw.AsSpan(8), 0);             // 0x020AFE98
    }

    /// <summary>0x02158E40: look for groups.</summary>
    public void Search(int kind)
    {
        LocalSlot = -1;
        Disconnected = false;
        _joinOk = true;
        SetLimits(kind);
        Comm.Search(this, kind);                                                       // FUN_0208BA84
    }

    /// <summary>0x02159700: join the group of entry <paramref name="i"/> to play or to watch.
    /// <see cref="CommSession.Join"/> answers later than FUN_0208BB00: see <see cref="Joining"/>.</summary>
    public void Join(int i, bool watcher) => _joinOk = _partners[i].Host is { } h && Comm.Join(h, watcher);

    /// <summary>FUN_0208BB00 has not returned yet in the original.</summary>
    public bool Joining => _joinOk && Comm.JoinState == CommJoinState.Joining;

    /// <summary>0x021598B8: the host is gone or did not let this machine in.</summary>
    public bool Failed => Disconnected || !_joinOk || Comm.JoinState == CommJoinState.Failed;

    /// <summary>0x02159840.</summary>
    public bool Present(int slot) => _present[slot];

    /// <summary>0x021597B4 (players) and 0x021597FC (watchers) among the machines that joined.</summary>
    private int CountGuests(bool watchers)
    {
        int n = 0;
        foreach (var g in _guests) if (g.Valid && g.Info!.Watcher == watchers) n++;
        return n;
    }

    /// <summary>0x02158E90.</summary>
    public void OnCommMessage(CommMessage m)
    {
        switch (m.Id)
        {
            case CommMessageId.PartnerFound: PartnerFound(m.Partner!); break;
            case CommMessageId.PartnerLost: PartnerLost(m.Partner!); break;
            case CommMessageId.GuestJoined: GuestJoined(m.Guest!); break;
            case CommMessageId.GuestLeft: GuestLeft(m.Guest!); break;
            case CommMessageId.Disconnected: Disconnected = true; break;
            case CommMessageId.Data when Data(m): break;
            default: Forward?.OnCommMessage(m); break;
        }
    }

    /// <summary>0x0215961C: the entry with this name and this host.</summary>
    private int Find(CommPartner p) => Array.FindIndex(_partners, e =>
        e.Valid && e.Info!.NameBytes.SequenceEqual(p.Info.NameBytes) && e.Host!.Host.Id == p.Host.Id);

    private void PartnerFound(CommPartner p)
    {
        int i = Find(p);
        if (i < 0) i = Array.FindIndex(_partners, e => !e.Valid);
        else if (_partners[i].Info!.Raw.AsSpan().SequenceEqual(p.Info.Raw)) return;
        if (i < 0) return;
        _partners[i] = new() { Valid = true, Info = new CommInfo(p.Info.Raw), Host = p };
        MarkPartner(i);
    }

    /// <summary>The entries after the lost one are overwritten with it (FUN_02051890(entry i, entry i + 1)): the original means
    /// to close the gap but copies the wrong way. The other hosts come back with their next announcement.</summary>
    private void PartnerLost(CommPartner p)
    {
        int i = Find(p);
        if (i < 0) return;
        _partners[i].Valid = false;
        MarkPartner(i);
        for (; i < PartnerCount - 1; i++) _partners[i + 1] = _partners[i];
        _partners[PartnerCount - 1].Valid = false;
    }

    /// <summary>0x02159694.</summary>
    private void MarkPartner(int i) => PartnersChanged = PartnersChanged < 0 ? i : Math.Min(PartnersChanged, i);

    private void GuestJoined(CommGuest g)
    {
        int i = Array.FindIndex(_guests, e => !e.Valid);
        if (i < 0) return;
        if (g.Info.Watcher ? CountGuests(true) >= _maxWatchers : CountGuests(false) >= _maxGuests) return;
        _guests[i] = new() { Valid = true, Address = [.. g.Address], Info = new CommInfo(g.Info.Raw) };
        MarkGuest(i);
        Watchers = CountGuests(true);
    }

    private void GuestLeft(CommGuest g)
    {
        int i = Array.FindIndex(_guests, e => e.Valid && e.Address!.AsSpan().SequenceEqual(g.Address));
        if (i < 0) return;
        _guests[i].Valid = false;
        MarkGuest(i);
        for (; i < GuestCount - 1; i++) _guests[i] = _guests[i + 1];
        _guests[GuestCount - 1].Valid = false;
        Watchers = CountGuests(true);
    }

    /// <summary>0x02159740.</summary>
    private void MarkGuest(int i) => GuestsChanged = GuestsChanged < 0 ? i : Math.Min(GuestsChanged, i);

    private bool Data(CommMessage m)
    {
        switch ((CommCode)m.Code)
        {
            case CommCode.NameDone: SetPresent(m.Value, true); return true;
            case CommCode.Start:
                Started = true;
                UpdateLocal();
                return true;
            case CommCode.SlotLeft:
                SetPresent(m.Value, false);
                UpdateLocal();
                return true;
            case CommCode.SlotAssigned:
                _present[0] = true;
                SetLocal();
                return true;
            case CommCode.Counts:
                Watchers = m.Value & 0xFF;
                for (int i = 0; i < 4; i++) _present[i] = i < (m.Value >> 8 & 0xFF);
                return true;
            default: return false;
        }
    }

    private void UpdateLocal()
    {
        if (LocalSlot >= 0) SetPresent(LocalSlot, false);
        SetLocal();
    }

    private void SetLocal()
    {
        LocalSlot = Comm.LocalSlot;                                                    // FUN_0208C11C
        SetPresent(LocalSlot, true);
        BitConverter.TryWriteBytes(_game.Globals.Battle.Raw.AsSpan(8), LocalSlot);     // 0x020AFE98
    }

    /// <summary>The byte at +0xBE1 + slot, which the original does not check: a watcher's slot (4 up, when one leaves) and -1
    /// hit the fields around the four.</summary>
    private void SetPresent(int slot, bool on)
    {
        switch (slot)
        {
            case -1: Watchers = on ? 1 : 0; break;
            case >= 0 and < 4: _present[slot] = on; break;
            case 4: Started = on; break;
            case 5: LocalSlot = on ? 1 : 0; break;
            case 6: Disconnected = on; break;
            case 7: _joinOk = on; break;
        }
    }
}
