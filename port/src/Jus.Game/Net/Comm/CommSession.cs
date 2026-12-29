using System.Buffers.Binary;
using System.Security.Cryptography;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Net.Comm;

/// <summary>
/// The game's wireless session: CommGame.cpp and the part of CommLib.cpp above the radio (ARM9 0x02088230..0x0208C600),
/// on an <see cref="ICommNetwork"/> in place of the NitroSDK's WM library. <see cref="Wrappers"/> holds the functions
/// 0x02086B00..0x02088800 that pick between this session and the Wi-Fi one; the scenes mostly call those.
///
/// <para>The original's functions that wait (they run whole engine frames through 0x020A0E18) do not wait here. Pauses that
/// only kept the 0x400-byte send buffer from overflowing are gone; joining is a state (<see cref="JoinState"/>).</para>
///
/// <para>The radio delivered a guest's info with the connection and let the host turn a guest away.
/// <see cref="ICommNetwork"/> has neither, so a guest introduces itself with a first message and the host answers it
/// (<see cref="Control"/>). Messages go only to guests that were let in.</para>
///
/// <para>Left out, because only the radio needs them: power-on FUN_0208A49C, mode and channel FUN_0208A4C4 / FUN_0208A4D0, and
/// the search for a quiet channel FUN_02089B54 (used for download play, overlay 7).</para>
/// </summary>
[SharedInSnapshots]
public sealed class CommSession
{
    /// <summary>Slots and aids: 0..3 play, 4..7 watch.</summary>
    public const int Machines = 8, Players = 4;
    /// <summary>The game's radio id, FUN_02089CC4(0x341) in CommInit.</summary>
    public const uint GameId = 0x341;

    private const int Everybody = 0xFFFF, NotTheHost = 0xFFFE;                        // the destinations 0x0208A1E0 is given
    private const int AnnounceHeader = 6;                                             // game id, tag; then the CommInfo
    private const sbyte Free = -1, PlayerComing = -2, WatcherComing = -3;             // entry slots, FUN_0208B818

    /// <summary>The port's own messages between a guest and the host, with ids the game does not use.</summary>
    private enum Control { Hello = 0x7F00, Accepted = 0x7F01, Refused = 0x7F02 }

    /// <summary>Who is let in: FUN_0208A518 stores one of these functions.</summary>
    private enum Entry { Everyone, BySlots, DownloadPlay }

    /// <summary>The session work *0x0214CCEC (0x60 bytes, allocated by CommInit).</summary>
    private sealed class Work
    {
        public readonly CommInfo Info = new();                                        // +0
        public readonly List<CommPartner> Partners = [];                              // +0x18
        public ICommWindow? Window;                                                   // +0x24
        public readonly sbyte[] Slot = new sbyte[Machines];                           // +0x30, by aid
        public readonly sbyte[] EntrySlot = new sbyte[Machines];                      // +0x3C, by aid
        public CommSyncState Sync;                                                    // +0x48
        public bool ErrorPosted;                                                      // +0x49
        public bool Started;                                                          // +0x4A
        public int MaxPlayers = 4;                                                    // +0x4C
        public uint Seed;                                                             // +0x50
        public readonly sbyte[] DownloadSlot = new sbyte[3];                          // +0x54

        public Entry Entry;                                                           // 0x0214BE90, cleared by CommLibInit
        public bool LibraryError;                                                     // 0x0214BEA4 = 9 or 10
        public int Accepted;                                                          // the connected guests, one bit per aid
        public readonly CommGuest?[] Guests = new CommGuest?[Machines];
        public CommJoinState Join;
        public CommPartner? JoinHost;
        public bool JoinWatcher, HelloSent;
        public int Kind;                                                              // 0x0214BEA0
        public int Tag;                                                               // 0x0214BF0C, of the announced group
        public readonly Queue<(ICommWindow To, CommMessage Message)> Outbox = new();
    }

    private readonly JusGame _game;
    private readonly byte[] _address = RandomNumberGenerator.GetBytes(6);
    private Work? _w;
    private ICommNetwork? _net;                                                       // the one the session was opened on
    private int _ownAid;
    private ushort _tag;                                                              // 0x0214BE4E
    private bool _linkLost, _reshuffle, _playerLost;                                  // 0x0214CCE0..E2
    private readonly byte[] _order = new byte[Players];                               // 0x0214CCF0
    private byte _flags3, _flags4;                                                    // 0x0214BE2B, 0x0214BE2C
    private uint _ready;                                                              // 0x0214BE30
    private readonly byte[] _slotQueue = new byte[2];                                 // 0x0214BE34
    private int _queueRead, _queueWrite;                                              // 0x0214BE28, 0x0214BE29
    private readonly byte[][] _downloadGuests = [new byte[6], new byte[6], new byte[6]]; // 0x0214BECC

    public CommSession(JusGame game)
    {
        _game = game;
        Wrappers = new CommWrappers(game, this);
    }

    /// <summary>What sessions run on; null = none can be opened. A change counts from the next <see cref="Open"/>.</summary>
    public ICommNetwork? Network { get; set; }

    /// <summary>The object at 0x0214CCF8 (<see cref="WiFiGame"/>); FUN_0208C51C = it exists.</summary>
    public IWiFiGame? WiFi { get; set; }

    /// <summary>FUN_02166190: start a Wi-Fi session, or return the one that runs. Null when the host program offers no
    /// service or the game data was extracted before the port had Wi-Fi.</summary>
    public WiFiGame? OpenWiFi()
    {
        if (WiFi is WiFiGame open) return open;
        if (_game.WfcService is not { } service || _game.Tables?.WiFi is not { } tables)
        {
            _game.Platform.Log("Wi-Fi: " + (_game.WfcService is null ? "not available here" : "the game data has no Wi-Fi names; run \"jus extract\" again"));
            return null;
        }
        var game = new WiFiGame(_game, service(), tables);
        WiFi = game;
        return game;
    }

    public CommWrappers Wrappers { get; }

    /// <summary>The datagrams of the open session, for the battle's rollback session.</summary>
    public IRollbackLink? Link => _net;
    /// <summary>A number all machines of the group share.</summary>
    public uint GroupId => _net?.GroupId ?? 0;

    /// <summary>The session work exists (0x0214CCEC ≠ 0).</summary>
    public bool IsOpen => _w is not null;

    private byte[] Setup => _game.Globals.Battle.Raw;                                 // 0x020AFE90
    private Span<byte> Record(int slot) => _game.Globals.PlayerRecords.Of(slot);      // FUN_02070CDC

    private byte[] Deck(int slot) => BattleDeckCopies.Of(_game.Globals)[slot] ??= new byte[Ov06Deck.Size]; // FUN_02070CA4

    // ---- opening and closing ----

    /// <summary>CommGame::CommInit 0x0208B644 (with CommLib::CommLibInit). False when there is no <see cref="Network"/>;
    /// nothing is changed then.</summary>
    public bool Open()
    {
        if (Network is null)
        {
            _game.Platform.Log("communication: no network to open a session on");
            return false;
        }
        if (_w is not null) Close();
        Wrappers.Antenna.Create(false);                                               // FUN_02087968
        _net = Network;
        _net.Close();
        _w = new Work();
        ClearSlots(_w);
        _ownAid = 0;
        _playerLost = _linkLost = false;
        if (_tag == 0) _tag = (ushort)_game.BattleRandom.Next();                      // CommLibInit, FUN_02031070
        Setup[0x28] = 1;                                                              // 0x020AFEB8
        return true;
    }

    /// <summary>FUN_0208B784. Its argument says whether the radio is switched off too, which the port does not tell apart.</summary>
    public void Close()
    {
        if (_w is null) return;
        StopSync(false);
        _net!.Close();
        _w = null;
        _net = null;
        _ownAid = 0;
        _linkLost = _playerLost = false;
        Wrappers.Antenna.Remove();                                                    // FUN_02087980
        Setup[0x28] = 0;
    }

    /// <summary>WM_GetLinkLevel FUN_020587F4: 0 outside a group.</summary>
    internal int LinkLevel => _net is { State: CommNetState.Hosting or CommNetState.Joined } n ? Math.Clamp(n.LinkLevel, 0, 3) : 0;

    /// <summary>The "passing by" exchange, the running or the last one.</summary>
    public PassingExchange? Passing { get; private set; }

    /// <summary>FUN_02161DAC: offer <paramref name="data"/> to whoever waits nearby. Does nothing without a
    /// <see cref="Network"/> or while an exchange runs.</summary>
    public void StartPassing(byte[] data)
    {
        if (Passing is { Running: true }) return;
        if (Network is null) _game.Platform.Log("communication: no network to exchange data on");
        Passing = Network is null ? null : new PassingExchange(Network, data);
    }

    /// <summary>The reboot after a soft reset (FUN_0206DCEC): FUN_0208B784(1), then .bss is cleared.</summary>
    internal void Reboot()
    {
        Close();
        Passing?.Stop();
        Passing = null;
        (WiFi as IDisposable)?.Dispose();
        WiFi = null;
        _tag = 0;
        _reshuffle = false;
        Array.Clear(_order);
        _flags3 = _flags4 = 0;
        IsStarted = false;
        _ready = 0;
        Array.Clear(_slotQueue);
        _queueRead = _queueWrite = 0;
        WiFiFlag = WiFiErrorsCount = false;
        foreach (var a in _downloadGuests) Array.Clear(a);
        Wrappers.Reboot();
    }

    private static void ClearSlots(Work w)
    {
        Array.Fill(w.Slot, Free);
        Array.Fill(w.EntrySlot, Free);
    }

    /// <summary>FUN_0208BADC: who gets the messages from now on.</summary>
    public void SetWindow(ICommWindow? window)
    {
        if (_w is { } w) w.Window = window;
    }

    /// <summary>0x0208B8D4: the window is gone (the original has the object system call this).</summary>
    public void WindowClosed(ICommWindow window)
    {
        if (_w is not { } w) return;
        if (w.Window == window) w.Window = null;
        for (int n = w.Outbox.Count; n > 0; n--)
            if (w.Outbox.Dequeue() is var m && m.To != window) w.Outbox.Enqueue(m);
    }

    // ---- host ----

    /// <summary>FUN_0208B8EC: open a group that others can join; <paramref name="kind"/> 0..3 is what they search for. Up to
    /// <see cref="MaxPlayers"/> play and four watch. This machine takes slot 0.</summary>
    public void Host(ICommWindow? window, int kind)
    {
        if (_w is not { } w) return;
        BeginHost(w, window);
        w.Info.Machines = (byte)MemberCount;
        w.Info.Players = (byte)PlayerCount;
        w.Entry = Entry.BySlots;
        Announce(w, kind, 7);                                                         // 0x02089548
    }

    /// <summary>FUN_0208B9A0: the same after a download-play start (0x020AFEB9): the guests are the machines the program was
    /// sent to (<see cref="DownloadGuest"/>) and keep the slots they had there.</summary>
    public void HostAfterDownload(ICommWindow? window, int kind, int maxGuests)
    {
        if (_w is not { } w) return;
        BeginHost(w, window);
        if (Setup[0x29] != 0)
        {
            sbyte n = 0;
            for (int i = 0; i < w.DownloadSlot.Length; i++)
                w.DownloadSlot[i] = HasDownloadGuest(i + 1) ? n++ : Free;
            w.Entry = Entry.DownloadPlay;
        }
        Announce(w, kind, maxGuests);
    }

    private void BeginHost(Work w, ICommWindow? window)
    {
        w.Slot[0] = w.EntrySlot[0] = 0;
        w.Window = window;
        WriteOwner(w.Info);
        w.Info.NameBytes.CopyTo(Record(0));                                           // FUN_020725E0(record 0, name, 0)
    }

    /// <summary>The owner's name (FUN_0205542C, the console's settings). FUN_02071DAC keeps the save's own record +0xAB8 equal
    /// to it (<see cref="JusGame.ApplyConsoleSettings"/>), so the port takes it from there.</summary>
    private void WriteOwner(CommInfo info)
    {
        _game.Globals.Save.Image.Data.AsSpan(0xAB8, CommInfo.NameSize).CopyTo(info.NameBytes);
        info.NameLength = (byte)info.Name.Length;
    }

    private void Announce(Work w, int kind, int maxGuests)
    {
        w.Kind = kind;
        w.Accepted = 0;
        Array.Clear(w.Guests);
        w.Join = CommJoinState.None;
        _ownAid = 0;
        w.Tag = NextTag(kind);
        if (_net!.State != CommNetState.Closed) _net.Close();
        _net.Host(Announcement(w), Math.Clamp(maxGuests + 1, 1, Machines));
        _net.EntryOpen = true;
    }

    private static byte[] Announcement(Work w)
    {
        var b = new byte[AnnounceHeader + CommInfo.Size];
        BinaryPrimitives.WriteUInt32LittleEndian(b, GameId);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), (ushort)w.Tag);
        w.Info.Raw.CopyTo(b, AnnounceHeader);
        return b;
    }

    /// <summary>FUN_0208A47C: the tag of a new group, <paramref name="kind"/> in the two high bits and a running number.</summary>
    public int NextTag(int kind) => (kind & 3) << 14 | _tag++ & 0x3FFF;

    /// <summary>FUN_0208A5F8: announce the current numbers.</summary>
    private void AnnounceCounts(Work w)
    {
        w.Info.Machines = (byte)MemberCount;
        w.Info.Players = (byte)PlayerCount;
        if (_net!.State == CommNetState.Hosting) _net.SetInfo(Announcement(w));
    }

    /// <summary>FUN_0208A3DC (FUN_0208C174): let nobody in any more.</summary>
    public void CloseEntry()
    {
        if (_net is { State: CommNetState.Hosting } net) net.EntryOpen = false;
    }

    /// <summary>FUN_0208C1E4: how many may play.</summary>
    public int MaxPlayers
    {
        get => _w?.MaxPlayers ?? 4;
        set { if (_w is { } w) w.MaxPlayers = value; }
    }

    /// <summary>FUN_0208A4DC: the address of the machine that download play sent the program to as guest 1..3 (0x0214BECC).
    /// The port has no download play, so nothing fills it.</summary>
    public Span<byte> DownloadGuest(int guest) => _downloadGuests[guest - 1];

    /// <summary>FUN_0208A4EC.</summary>
    public bool HasDownloadGuest(int guest) => DownloadGuest(guest).ContainsAnyExcept((byte)0);

    /// <summary>FUN_0208B7EC: the players let in, slots given or not.</summary>
    private static int EntryPlayers(Work w)
    {
        int n = 0;
        foreach (sbyte e in w.EntrySlot) if (e is >= 0 and < Players or PlayerComing) n++;
        return n;
    }

    /// <summary>FUN_0208B818 / FUN_0208B88C: may the machine come in.</summary>
    private bool LetIn(Work w, int aid, CommGuest guest)
    {
        switch (w.Entry)
        {
            case Entry.BySlots:
                int players = EntryPlayers(w);
                if (!guest.Info.Watcher)
                {
                    if ((uint)w.MaxPlayers <= (uint)players) return false;
                    w.EntrySlot[aid] = PlayerComing;
                    return true;
                }
                int all = w.EntrySlot.Count(e => e != Free);
                if (all - players > 3) return false;
                w.EntrySlot[aid] = WatcherComing;
                return true;
            case Entry.DownloadPlay:
                for (int i = 0; i < w.DownloadSlot.Length; i++)
                    if (guest.Address.AsSpan().SequenceEqual(DownloadGuest(i + 1)))
                    {
                        w.EntrySlot[aid] = (sbyte)(w.DownloadSlot[i] + 1);
                        return true;
                    }
                return false;
            default: return true;
        }
    }

    /// <summary>MessageFunc 0x0208A834, message 0x70000002: give the guest a slot and tell everybody.</summary>
    private void OnGuestJoined(Work w, int aid)
    {
        var guest = w.Guests[aid]!;
        int slot;
        if (w.EntrySlot[aid] >= 0) slot = w.Slot[aid] = w.EntrySlot[aid];
        else slot = guest.Info.Watcher ? TakeSlot(w, aid, Players) : TakeSlot(w, aid, 0);
        Post(w, new(CommMessageId.GuestJoined) { Guest = guest });
        SendSlots();
        if (slot < Players)
        {
            guest.Info.NameBytes.CopyTo(Record(slot));
            SendNames();
        }
        SendCounts();
        AnnounceCounts(w);
    }

    /// <summary>MessageFunc 0x0208A834, message 0x70000003. A player who leaves after <see cref="Start"/> breaks the session;
    /// otherwise the others move up.</summary>
    private void OnGuestLeft(Work w, int aid, CommGuest guest)
    {
        int slot = w.Slot[aid];
        if ((uint)slot < Players && w.Started)
        {
            _playerLost = true;
            return;
        }
        w.Slot[aid] = w.EntrySlot[aid] = Free;
        Post(w, new(CommMessageId.GuestLeft) { Guest = guest });
        if (!w.Started) AnnounceCounts(w);
        SendId((ushort)(slot << 8 | (int)CommCode.SlotLeft), Everybody);
        for (int s = 0; s < Machines; s++)
        {
            int a = AidOfSlot(s);
            if (a < 0) continue;
            w.Slot[a] = w.EntrySlot[a] = Free;
            if (s >= Players) { TakeSlot(w, a, Players); continue; }
            int now = TakeSlot(w, a, 0);
            if (now != s) Record(s)[..CommInfo.NameSize].CopyTo(Record(now));         // FUN_020725E0(.., 0)
        }
        SendSlots();
        SendNames();
        SendCounts();
    }

    /// <summary>FUN_0208A61C (first = 0) / FUN_0208A66C (first = 4): the lowest free of four slots goes to the aid. With none
    /// free the first is returned and nothing stored.</summary>
    private static int TakeSlot(Work w, int aid, int first)
    {
        for (int s = first; s < first + Players; s++)
            if (Array.IndexOf(w.Slot, (sbyte)s) < 0)
            {
                w.Slot[aid] = w.EntrySlot[aid] = (sbyte)s;
                return s;
            }
        return first;
    }

    /// <summary>FUN_0208B4EC.</summary>
    private void SendSlots()
    {
        for (int s = 1; s < Machines; s++)
            if (AidOfSlot(s) is var aid and >= 0) SendU16(s << 8 | (int)CommCode.SlotAssigned, aid, NotTheHost);
    }

    /// <summary>FUN_0208B568.</summary>
    private void SendNames()
    {
        for (int s = 1; s < Players; s++)
        {
            if (AidOfSlot(s) < 0) continue;
            Send(s << 8 | (int)CommCode.Name0, Record(s)[..0xC], Everybody);
            Send(s << 8 | (int)CommCode.Name1, Record(s).Slice(0xC, 8), Everybody);
        }
    }

    /// <summary>FUN_0208A5C4.</summary>
    private void SendCounts() => SendU16((int)CommCode.Counts, MemberCount - PlayerCount | PlayerCount << 8, NotTheHost);

    // ---- guest ----

    /// <summary>FUN_0208BA84: look for groups of the kind; they arrive as <see cref="CommMessageId.PartnerFound"/>.</summary>
    public void Search(ICommWindow? window, int kind)
    {
        if (_w is not { } w) return;
        w.Window = window;
        w.Kind = kind;
        w.Join = CommJoinState.None;
        w.Accepted = 0;
        if (_net!.State != CommNetState.Closed) _net.Close();
        _net.Search();
    }

    /// <summary>The hosts heard of (session work +0x18).</summary>
    public IReadOnlyList<CommPartner> Partners => _w?.Partners ?? [];

    /// <summary>FUN_0208BB00: join a host, to play or to watch. The original returns when it is decided; here
    /// <see cref="JoinState"/> tells. Fails at once unless a search is running.</summary>
    public bool Join(CommPartner host, bool watcher)
    {
        if (_w is not { } w) return false;
        if (_net!.State != CommNetState.Searching)
        {
            w.Join = CommJoinState.Failed;
            return false;
        }
        w.Join = CommJoinState.Joining;
        w.JoinHost = host;
        w.JoinWatcher = watcher;
        w.HelloSent = false;
        _ownAid = 0;                                                                  // FUN_02058E64
        _net.Join(host.Host);
        return true;
    }

    public CommJoinState JoinState => _w?.Join ?? CommJoinState.None;

    /// <summary>The introduction FUN_0208BB00 connects with.</summary>
    private void SendHello(Work w)
    {
        var info = new CommInfo();
        WriteOwner(info);
        info.NameLength = 0;                                                          // it copies the name only
        info.Watcher = w.JoinWatcher;
        var b = new byte[_address.Length + CommInfo.Size];
        _address.CopyTo(b, 0);
        info.Raw.CopyTo(b, _address.Length);
        SendControl(Control.Hello, b, 0);
        w.HelloSent = true;
    }

    private void OnAccepted(Work w)
    {
        if (w.Join != CommJoinState.Joining) return;
        w.Slot[0] = w.EntrySlot[0] = 0;
        w.JoinHost!.Info.NameBytes.CopyTo(Record(0));
        w.Join = CommJoinState.Joined;
    }

    /// <summary>MessageFunc 0x0208A834, message 0x70000006: the host is gone.</summary>
    private void OnDisconnected(Work w)
    {
        if (w.Join == CommJoinState.Joining) w.Join = CommJoinState.Failed;
        _net!.Close();
        ClearSlots(w);
        w.Partners.Clear();                                                           // FUN_0208A6BC
        Post(w, new(CommMessageId.Disconnected));
        SetDisconnected();
        if (w.Sync > CommSyncState.Off) _linkLost = true;
    }

    /// <summary>FUN_0208C17C: leave the group, or as the host send everybody away. The window of a host still hears of every
    /// guest that leaves.</summary>
    public void Disconnect()
    {
        if (_w is not { } w) return;
        int gone = w.Accepted;
        bool host = IsHost;
        _net!.Close();
        w.Accepted = 0;
        w.Join = CommJoinState.None;
        ClearSlots(w);
        if (!host)
        {
            w.Partners.Clear();
            return;
        }
        w.Slot[0] = w.EntrySlot[0] = 0;
        for (int aid = 1; aid < Machines; aid++)
            if ((gone >> aid & 1) != 0) OnGuestLeft(w, aid, w.Guests[aid]!);
    }

    // ---- slots ----

    /// <summary>FUN_02057ADC: 0 for a host and without a connection; a guest keeps its aid until it connects again.</summary>
    public int OwnAid => _ownAid;

    /// <summary>FUN_02057ADC() == 0. Also true when nothing is connected, as in the original.</summary>
    public bool IsHost => _ownAid == 0;

    /// <summary>FUN_0208C11C: this machine's slot, -1 when it has none. 0 without a session (the original reads through a
    /// null pointer then).</summary>
    public int LocalSlot => _w?.Slot[_ownAid] ?? 0;

    /// <summary>FUN_0208C13C: the slot of an aid, or -1.</summary>
    public int SlotOfAid(int aid) => _w is { } w && (uint)aid < Machines ? w.Slot[aid] : Free;

    /// <summary>FUN_0208C14C: the aid in a slot, or -1.</summary>
    public int AidOfSlot(int slot) => _w is { } w ? Array.IndexOf(w.Slot, (sbyte)slot) : -1;

    /// <summary>FUN_0208BCE4: machines with a slot.</summary>
    public int MemberCount => _w?.Slot.Count(s => s != Free) ?? 0;

    /// <summary>FUN_0208BD0C: machines that play.</summary>
    public int PlayerCount => _w?.Slot.Count(s => s is >= 0 and < Players) ?? 0;

    /// <summary>FUN_0208C1F0: 0x020AFE90 = machines + CPU players (0x020AFEC3).</summary>
    public void CountPlayers() => BitConverter.TryWriteBytes(Setup, MemberCount + (sbyte)Setup[0x33]);

    /// <summary>FUN_0208C244 returns 0.</summary>
    public int Fun0208C244() => 0;

    // ---- errors ----

    /// <summary>FUN_0208C220: the network failed, a player left a started group, or the host was lost while the inputs were
    /// synchronised.</summary>
    public bool HasError => _w is { LibraryError: true } || _playerLost || _linkLost;

    /// <summary>FUN_0208C300: end with an error.</summary>
    public void RaiseError() => _linkLost = true;

    /// <summary>FUN_02088904: the radio library reports an error; CommLib is in state 9 from then on.</summary>
    public void RaiseNetworkError(string what)
    {
        if (_w is not { } w) return;
        if (!w.LibraryError) _game.Platform.Log($"communication: {what}");
        w.LibraryError = true;
    }

    // ---- flags 0x0214BE2B..0x0214BE30 ----

    /// <summary>FUN_020882C4 (byte +3 bit 0): the host is gone (<see cref="CommMessageId.Disconnected"/>).</summary>
    public bool IsDisconnected => (_flags3 & 1) != 0;
    /// <summary>FUN_02088260.</summary>
    public void SetDisconnected() => _flags3 |= 1;
    /// <summary>FUN_02088290.</summary>
    public void ClearDisconnected() => _flags3 &= 0xFE;
    /// <summary>FUN_020882A8 (byte +3 bit 1): <see cref="CommCode.EndRequest"/> arrived (set by FUN_02088248).</summary>
    public bool IsEndRequested => (_flags3 & 2) != 0;
    /// <summary>FUN_02088248.</summary>
    internal void SetEndRequested() => _flags3 |= 2;
    /// <summary>FUN_02088278.</summary>
    public void ClearEndRequested() => _flags3 &= 0xFD;
    /// <summary>FUN_02088234: both.</summary>
    public void ClearDisconnectFlags() => _flags3 = 0;

    /// <summary>FUN_02088310: <see cref="CommCode.Ready"/> of the slot arrived.</summary>
    public bool IsReady(int slot) => (_ready & Bit(slot)) != 0;
    /// <summary>FUN_020882F4.</summary>
    internal void SetReady(int slot) => _ready |= Bit(slot);
    /// <summary>FUN_020882E0.</summary>
    public void ClearReady() => _ready = 0;

    /// <summary>1 &lt;&lt; slot as the ARM computes it: no bit at all from 32 on, so none for slot -1 either.</summary>
    internal static uint Bit(int slot) => (slot & 0xFF) < 32 ? 1u << slot : 0;

    /// <summary>FUN_02088360 (byte +4 bit 0): <see cref="CommCode.Proceed"/> arrived (set by FUN_02088348).</summary>
    public bool MayProceed => (_flags4 & 1) != 0;
    /// <summary>FUN_02088394 (byte +4 bit 1): <see cref="CommCode.Ending"/> was sent or arrived (set by FUN_0208837C).</summary>
    public bool IsEnding => (_flags4 & 2) != 0;
    /// <summary>FUN_02088348, FUN_0208837C.</summary>
    internal void SetProceed() => _flags4 |= 1;
    internal void SetEnding() => _flags4 |= 2;
    /// <summary>FUN_02088330: clears both.</summary>
    public void ClearProceed() => _flags4 &= 0xFC;

    /// <summary>FUN_020883D8 (byte +5): <see cref="CommCode.Start"/> arrived (set by FUN_020883C4).</summary>
    public bool IsStarted { get; private set; }
    /// <summary>FUN_020883B0.</summary>
    public void ClearStarted() => IsStarted = false;

    // ---- slot queue 0x0214BE34 ----

    /// <summary>FUN_02088808. Overlay 10 fills the queue with the slots of players who join a Wi-Fi group later
    /// (0x0219F4AC).</summary>
    public void ClearSlotQueue()
    {
        Array.Fill(_slotQueue, (byte)0xFF);
        _queueRead = _queueWrite = 0;
    }

    /// <summary>FUN_02088840: add a slot unless it is there already.</summary>
    public void QueueSlot(int slot)
    {
        if (_slotQueue.Contains((byte)slot)) return;
        _slotQueue[_queueWrite] = (byte)slot;
        _queueWrite = _queueWrite + 1 & 1;
    }

    /// <summary>FUN_02088898: the next slot, or -1.</summary>
    public int TakeQueuedSlot()
    {
        if (_queueRead == _queueWrite) return -1;
        int slot = _slotQueue[_queueRead];
        _slotQueue[_queueRead] = 0xFF;
        _queueRead = _queueRead + 1 & 1;
        return slot;
    }

    /// <summary>FUN_020888E4.</summary>
    public bool HasQueuedSlot => _queueRead != _queueWrite;

    // ---- order 0x0214CCF0 ----

    /// <summary>FUN_0208C248: the next <see cref="NextOrder"/> draws a new order.</summary>
    public void Reshuffle() => _reshuffle = true;

    /// <summary>FUN_0208C254: move the order of the four players on by one, or draw it anew.</summary>
    public void NextOrder()
    {
        if (!_reshuffle)
        {
            byte first = _order[0];
            for (int i = 0; i < Players - 1; i++) _order[i] = _order[i + 1];
            _order[Players - 1] = first;
            return;
        }
        List<byte> left = [0, 1, 2, 3];
        for (int i = 0; i < Players; i++)
        {
            int n = (int)(_game.BattleRandom.Next() % (uint)left.Count);
            _order[i] = left[n];
            left.RemoveAt(n);
        }
        _reshuffle = false;
    }

    /// <summary>FUN_0208C2EC.</summary>
    public int Order(int i) => _order[i];

    // ---- Wi-Fi bytes 0x0214CCF4 ----

    /// <summary>FUN_0208C538: the state a Wi-Fi session starts with.</summary>
    public void ResetWiFiFlags() => (WiFiFlag, WiFiErrorsCount) = (false, true);
    /// <summary>Byte +0: get FUN_0208C588, set FUN_0208C598 (overlay 10 only).</summary>
    public bool WiFiFlag { get; private set; }
    public void SetWiFiFlag() => WiFiFlag = true;
    /// <summary>FUN_0208C564: read and clear it.</summary>
    public bool TakeWiFiFlag() => (WiFiFlag, WiFiFlag = false).Item1;
    /// <summary>Byte +1: get FUN_0208C5AC, set FUN_0208C5BC, clear FUN_0208C5D0. A Wi-Fi error counts only while it is set
    /// (FUN_02086C4C).</summary>
    public bool WiFiErrorsCount { get; set; }

    // ---- synchronised input ----

    /// <summary>Session work +0x48. FUN_0208C0F0 = not <see cref="CommSyncState.Off"/>.</summary>
    public CommSyncState Sync => _w?.Sync ?? CommSyncState.Off;

    /// <summary>FUN_0208C0F0.</summary>
    public bool IsSyncOn => Sync != CommSyncState.Off;

    /// <summary>The synchronised input starts on this machine; the slots are final. The battle opens its rollback session
    /// here (in place of FUN_0208C018's pads and the frame function FUN_0208BB64).</summary>
    public event Action? SyncStarted;
    /// <summary>It ends.</summary>
    public event Action? SyncStopped;

    /// <summary>FUN_0208C018. The host tells the guests, who run it when the message arrives.</summary>
    public void StartSync()
    {
        if (_w is not { } w) return;
        if (IsHost) SendId((int)CommCode.SyncStart, Everybody);
        w.Sync = CommSyncState.Waiting;
        SyncStarted?.Invoke();
    }

    /// <summary>State 1 → 2: inputs of all machines arrive (FUN_0208BB64 finds out in the original, the rollback session in
    /// the port).</summary>
    public void SetSyncRunning()
    {
        if (_w is { Sync: CommSyncState.Waiting } w) w.Sync = CommSyncState.Running;
    }

    /// <summary>FUN_0208C080.</summary>
    public void StopSync(bool tellOthers)
    {
        if (_w is not { } w || w.Sync == CommSyncState.Off) return;
        if (tellOthers && IsHost) SendId((int)CommCode.SyncStop, Everybody);
        w.Sync = CommSyncState.Off;
        SyncStopped?.Invoke();
    }

    /// <summary>Session work +0x50: the last seed sent or received.</summary>
    public uint Seed => _w?.Seed ?? 0;

    // ---- sending ----

    /// <summary>FUN_0208BE84.</summary>
    public void SendStage(int stage) => SendU16((int)CommCode.Stage, stage, Everybody);
    /// <summary>FUN_0208BE9C.</summary>
    public void SendRule(int rule) => SendU16((int)CommCode.Rule, rule, Everybody);
    /// <summary>FUN_0208BEB4.</summary>
    public void SendSetting1C(int value) => SendU16((int)CommCode.Setting1C, value, Everybody);
    /// <summary>FUN_0208BECC.</summary>
    public void SendSetting2B(int value) => SendU16((int)CommCode.Setting2B, value, Everybody);
    /// <summary>FUN_0208BEE4.</summary>
    public void SendSetting2C(int value) => SendU16((int)CommCode.Setting2C, value, Everybody);
    /// <summary>FUN_0208BEFC.</summary>
    public void SendTeamFlag(int value) => SendU16((int)CommCode.TeamFlag, value, Everybody);
    /// <summary>FUN_0208BF14.</summary>
    public void SendTeam(int player, int team) => Send((int)CommCode.Team, [(byte)player, (byte)team], Everybody);
    /// <summary>FUN_0208BF30.</summary>
    public void SendCpuCount(int count) => SendU16((int)CommCode.CpuCount, count, Everybody);
    /// <summary>FUN_0208BF48.</summary>
    public void SendCpuLevel(int player, int level) => Send((int)CommCode.CpuLevel, [(byte)player, (byte)level], Everybody);

    /// <summary>FUN_0208BF64: seed the random generator here and on the other machines.</summary>
    public void SendSeed(uint seed)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, seed);
        Send((int)CommCode.Seed, b, Everybody);
        SetSeed(seed);
    }

    private void SetSeed(uint seed)
    {
        _game.BattleRandom.Seed(seed);                                                // FUN_02030F24
        if (_w is { } w) w.Seed = seed;
    }

    /// <summary>FUN_0208BF9C: the group is complete. A player who leaves from now on is an error.</summary>
    public void Start()
    {
        if (_w is not { } w) return;
        SendId((int)CommCode.Start, Everybody);
        w.Started = true;
    }

    /// <summary>FUN_0208BFBC.</summary>
    public void SendReady(int slot) => SendId(slot << 8 | (int)CommCode.Ready, Everybody);
    /// <summary>FUN_0208BFCC.</summary>
    public void SendProceed() => SendId((int)CommCode.Proceed, Everybody);
    /// <summary>FUN_0208BFF0.</summary>
    public void SendEndRequest(int slot) => SendId(slot << 8 | (int)CommCode.EndRequest, Everybody);

    /// <summary>FUN_0208BFDC. The network needs a frame or two to send it before <see cref="Disconnect"/>; the original's
    /// callers wait as well (0x02086ACC).</summary>
    public void SendEnding()
    {
        SendId((int)CommCode.Ending, Everybody);
        SetEnding();
    }

    /// <summary>FUN_0208C004: a message for the others' windows (<see cref="CommMessageId.Custom"/>). A guest's goes to the
    /// host only.</summary>
    public void SendCustom(int id, ReadOnlySpan<byte> data) => Send(id | 0x8000, data, Everybody);

    /// <summary>FUN_0208BD34: a player record in pieces. The host sends a guest's on to the others.</summary>
    public void SendRecord(ReadOnlySpan<byte> record, int slot)
    {
        SendPieces(record[..PlayerRecordWork.Size], slot, CommCode.Record0);
        if (_w is not null && IsHost && slot == 0) record[..PlayerRecordWork.Size].CopyTo(Record(0)); // FUN_02070CF0
    }

    /// <summary>FUN_0208BDF4: a deck in pieces, likewise.</summary>
    public void SendDeck(ReadOnlySpan<byte> deck, int slot)
    {
        SendPieces(deck[..Ov06Deck.Size], slot, CommCode.Deck0);
        if (_w is not null && IsHost && slot == 0) deck[..Ov06Deck.Size].CopyTo(Deck(0)); // FUN_02070CB8
    }

    private void SendPieces(ReadOnlySpan<byte> data, int slot, CommCode first)
    {
        for (int i = 0; i * PieceSize < data.Length; i++)
            Send(slot << 8 | (int)first + i, data.Slice(i * PieceSize, Math.Min(PieceSize, data.Length - i * PieceSize)), Everybody);
    }

    private const int PieceSize = 0xC;

    private void SendU16(int id, int value, int aids)
    {
        Span<byte> b = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)value);
        Send(id, b, aids);
    }

    /// <summary>FUN_0208A250.</summary>
    private void SendId(int id, int aids) => Send(id, [], aids);

    /// <summary>FUN_0208A1E0: the id, then the data up to an even length. A guest only ever reaches the host.</summary>
    private void Send(int id, ReadOnlySpan<byte> data, int aids)
    {
        if (_w is not { } w || _net is not { } net) return;
        int to = net.State switch
        {
            CommNetState.Hosting => aids & w.Accepted,
            CommNetState.Joined => 1,
            _ => 0,
        };
        if (to != 0) net.SendReliable(to, Pack(id, data));
    }

    private void SendControl(Control id, ReadOnlySpan<byte> data, int aid) => _net!.SendReliable(1 << aid, Pack((int)id, data));

    private static byte[] Pack(int id, ReadOnlySpan<byte> data)
    {
        var b = new byte[2 + (data.Length + 1 & ~1)];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)id);
        data.CopyTo(b.AsSpan(2));
        return b;
    }

    // ---- every frame ----

    /// <summary>Once per frame: take what the network brings, then the frame functions of the two objects CommInit creates
    /// (FUN_0208A6F8, FUN_0208B5EC), then hand the messages to the window.</summary>
    public void Update()
    {
        (WiFi as WiFiGame)?.Update();
        if (_w is not { } w) return;
        var net = _net!;
        net.Poll();
        CheckNetwork(w, net);
        while (_w == w && net.TryTake(out var e)) OnEvent(w, e);
        if (_w != w) return;
        HearHosts(w, net);
        AgePartners(w);
        PostError(w);
        for (int n = w.Outbox.Count; n > 0 && _w == w && w.Outbox.TryDequeue(out var m); n--) m.To.OnCommMessage(m.Message);
    }

    private void CheckNetwork(Work w, ICommNetwork net)
    {
        switch (net.State)
        {
            case CommNetState.Joined when !w.HelloSent && w.Join == CommJoinState.Joining:
                _ownAid = net.Self;
                SendHello(w);
                break;
            case CommNetState.Failed:
                while (_w == w && net.State == CommNetState.Failed && net.TryTake(out var e)) OnEvent(w, e);
                if (_w != w || net.State != CommNetState.Failed) break;
                var why = net.Failure;
                if (why == CommNetFailure.HostLost) { OnDisconnected(w); break; }
                net.Close();
                if (w.Join == CommJoinState.Joining) w.Join = CommJoinState.Failed;
                // Full and Refused are WM's errors "over max entry" and "no entry", after which CommLib is in state 9
                // (0x020896C0). No answer is its plain failure: state 8, no session error.
                if (why != CommNetFailure.NoAnswer) RaiseNetworkError($"the network failed ({why})");
                break;
        }
    }

    private void OnEvent(Work w, CommEvent e)
    {
        bool host = _net!.State == CommNetState.Hosting;
        switch (e.Kind)
        {
            case CommEventKind.Left when host && (w.Accepted >> e.Aid & 1) != 0:
                w.Accepted &= ~(1 << e.Aid);
                OnGuestLeft(w, e.Aid, w.Guests[e.Aid]!);
                break;
            case CommEventKind.Data when e.Data.Length >= 2:
                int id = BinaryPrimitives.ReadUInt16LittleEndian(e.Data);
                var data = e.Data.AsSpan(2);
                if (host)
                {
                    if (id == (int)Control.Hello) OnHello(w, e.Aid, data);
                    else if ((w.Accepted >> e.Aid & 1) != 0) OnMessage(w, id, data);
                }
                else if (e.Aid == 0)
                {
                    if (id == (int)Control.Accepted) OnAccepted(w);
                    else if (id == (int)Control.Refused) OnDisconnected(w);
                    else OnMessage(w, id, data);
                }
                break;
        }
    }

    private void OnHello(Work w, int aid, ReadOnlySpan<byte> data)
    {
        if ((uint)(aid - 1) >= Machines - 1 || (w.Accepted >> aid & 1) != 0 || data.Length < _address.Length + CommInfo.Size) return;
        var guest = new CommGuest(data[.._address.Length].ToArray(), new CommInfo(data[_address.Length..]));
        if (!LetIn(w, aid, guest))
        {
            SendControl(Control.Refused, [], aid);
            return;
        }
        w.Accepted |= 1 << aid;
        w.Guests[aid] = guest;
        SendControl(Control.Accepted, [], aid);
        OnGuestJoined(w, aid);
    }

    /// <summary>The scan callback (it keeps hosts of this game and kind) and MessageFunc 0x0208A834, message 0x70000000. A
    /// listed host counts as heard every frame.</summary>
    private void HearHosts(Work w, ICommNetwork net)
    {
        if (net.State != CommNetState.Searching) return;
        foreach (var h in net.Hosts)
        {
            if (h.Info.Length < AnnounceHeader + CommInfo.Size || BinaryPrimitives.ReadUInt32LittleEndian(h.Info) != GameId
                || BinaryPrimitives.ReadUInt16LittleEndian(h.Info.AsSpan(4)) >> 14 != (w.Kind & 3)) continue;
            var p = w.Partners.Find(p => p.Host.Id == h.Id);
            if (p is null) w.Partners.Add(p = new(h, new CommInfo(h.Info.AsSpan(AnnounceHeader))));
            else if (p.Host != h)
            {
                p.Host = h;
                p.Info = new CommInfo(h.Info.AsSpan(AnnounceHeader));
            }
            p.Timer = CommPartner.Lifetime;
            Post(w, new(CommMessageId.PartnerFound) { Partner = p });
        }
    }

    /// <summary>FUN_0208A6F8.</summary>
    private static void AgePartners(Work w)
    {
        for (int i = w.Partners.Count - 1; i >= 0; i--)
        {
            var p = w.Partners[i];
            if (--p.Timer != 0) continue;
            Post(w, new(CommMessageId.PartnerLost) { Partner = p });
            w.Partners.RemoveAt(i);
        }
    }

    /// <summary>FUN_0208B5EC.</summary>
    private void PostError(Work w)
    {
        if (w.ErrorPosted || !HasError || w.Window is null) return;
        Post(w, new(CommMessageId.Error));
        w.ErrorPosted = true;
    }

    private static void Post(Work w, CommMessage m)
    {
        if (w.Window is { } window) w.Outbox.Enqueue((window, m));
    }

    // ---- MessageFunc 0x0208A834, messages 0x70000004 and 0x70000005 ----

    private void OnMessage(Work w, int id, ReadOnlySpan<byte> data)
    {
        if ((id & 0x8000) != 0)
        {
            Post(w, new(CommMessageId.Custom) { Code = id & 0x7FFF, Data = data.ToArray() });
            return;
        }
        int slot = id >> 8;
        var code = (CommCode)id;
        if (data.Length < DataSize(code) || code is >= CommCode.Name0 and <= CommCode.RecordLast and not CommCode.Seed && slot >= Players)
        {
            _game.Platform.Log($"communication: message 0x{id:X4} with {data.Length} bytes ignored");
            return;
        }
        void Tell(CommCode c) => Post(w, new(CommMessageId.Data) { Code = (int)c, Value = slot });
        int U16(ReadOnlySpan<byte> d) => BinaryPrimitives.ReadUInt16LittleEndian(d);
        switch (code)
        {
            case CommCode.Start:
                Tell(code);
                IsStarted = true;                                                     // FUN_020883C4
                break;
            case CommCode.Ready:
                Tell(code);
                if (IsHost) SendId(id, NotTheHost);
                SetReady(slot);
                break;
            case CommCode.Proceed:
                Tell(code);
                SetProceed();
                break;
            case CommCode.Ending:
                Tell(code);
                SetEnding();
                break;
            case CommCode.EndRequest:
                Tell(code);
                SetEndRequested();
                break;
            case CommCode.SlotLeft:
                // the original also writes through aid -1 when the slot is empty here
                if (AidOfSlot((sbyte)slot) is var gone and >= 0) w.Slot[gone] = w.EntrySlot[gone] = Free;
                Tell(code);
                break;
            case CommCode.SlotAssigned:
                int aid = U16(data);
                if (aid >= Machines || w.Slot[aid] == (sbyte)slot) break;
                w.Slot[aid] = (sbyte)slot;
                Tell(code);
                break;
            case CommCode.Stage: SetSetup32(0xC, U16(data)); Tell(code); break;
            case CommCode.Rule: SetSetup32(0x10, U16(data)); Tell(code); break;
            case CommCode.Setting1C: SetSetup32(0x1C, U16(data)); Tell(code); break;
            case CommCode.Setting2B: Setup[0x2B] = data[0]; Tell(code); break;
            case CommCode.Setting2C: Setup[0x2C] = data[0]; Tell(code); break;
            case CommCode.TeamFlag: Setup[0x2D] = data[0]; Tell(code); break;
            case CommCode.Team:
                if (data[0] < Players) Setup[0x2E + data[0]] = data[1];
                Tell(code);
                break;
            case CommCode.CpuCount:
                Setup[0x33] = data[0];
                SetSetup32(0, _game.Globals.Battle.I32(4) + (sbyte)data[0]);
                Tell(code);
                break;
            case CommCode.CpuLevel:
                if (data[0] < Players) Setup[0x34 + data[0]] = data[1];
                Tell(code);
                break;
            case CommCode.Name0:
                data[..0xC].CopyTo(Record(slot));
                break;
            case CommCode.Name1:
                data[..8].CopyTo(Record(slot)[0xC..]);
                Tell(CommCode.NameDone);
                break;
            case CommCode.Seed:
                SetSeed(BinaryPrimitives.ReadUInt32LittleEndian(data));
                Tell(code);
                break;
            case >= CommCode.Deck0 and <= CommCode.DeckLast:
                data[..DataSize(code)].CopyTo(Deck(slot).AsSpan((code - CommCode.Deck0) * PieceSize));
                if (code != CommCode.DeckLast) break;
                Tell(CommCode.DeckDone);
                if (IsHost) SendDeck(Deck(slot), slot);
                break;
            case >= CommCode.Record0 and <= CommCode.RecordLast:
                data[..DataSize(code)].CopyTo(Record(slot)[((code - CommCode.Record0) * PieceSize)..]);
                if (code != CommCode.RecordLast) break;
                Tell(CommCode.RecordDone);
                if (IsHost) SendRecord(Record(slot), slot);
                break;
            case CommCode.SyncStart: StartSync(); break;
            case CommCode.SyncStop: StopSync(true); break;
            case CommCode.Counts:
                Post(w, new(CommMessageId.Data) { Code = (int)code, Value = U16(data) });
                break;
        }
    }

    private void SetSetup32(int offset, int value) => BitConverter.TryWriteBytes(Setup.AsSpan(offset), value);

    private static int DataSize(CommCode code) => code switch
    {
        CommCode.SlotAssigned or >= CommCode.Stage and <= CommCode.CpuLevel or CommCode.Counts => 2,
        CommCode.Name0 => 0xC,
        CommCode.Name1 => 8,
        CommCode.Seed => 4,
        CommCode.DeckLast => 8,
        >= CommCode.Deck0 and < CommCode.DeckLast => PieceSize,
        CommCode.RecordLast => 4,
        >= CommCode.Record0 and < CommCode.RecordLast => PieceSize,
        _ => 0,
    };
}
