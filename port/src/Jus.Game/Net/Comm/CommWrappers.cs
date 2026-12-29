using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Net.Comm;

/// <summary>
/// ARM9 0x02086B00..0x02088800: the functions the scenes call without caring whether the group plays over local wireless
/// (<see cref="CommSession"/>) or over Wi-Fi (<see cref="IWiFiGame"/>, overlay 10).
///
/// <para>Not here: the pads FUN_020875B0 / FUN_020875D8 (the rollback session has the inputs) and the loading screen
/// 0x02087E48..0x020881F8.</para>
/// </summary>
[SharedInSnapshots]
public sealed class CommWrappers
{
    private readonly JusGame _game;
    private readonly CommSession _s;
    private int _received;                                                            // 0x0214BE2A, one bit per slot
    private IEnumerator<bool>? _barrier;                                              // running = byte 0x0214BE1C

    internal CommWrappers(JusGame game, CommSession session)
    {
        (_game, _s) = (game, session);
        Antenna = new CommWrapAntenna(game, session);
        Loading = new CommWrapLoading(game);
    }

    /// <summary>The signal strength icon.</summary>
    public CommWrapAntenna Antenna { get; }
    /// <summary>The loading icon.</summary>
    public CommWrapLoading Loading { get; }

    internal void Reboot()
    {
        SleepAllowed = true;
        Antenna.Remove();
        Loading.Remove();
        _received = 0;
        _barrier = null;
    }

    private IWiFiGame? WiFi => _s.WiFi;
    private byte[] Setup => _game.Globals.Battle.Raw;                                 // 0x020AFE90

    // ---- state ----

    /// <summary>FUN_0208C51C.</summary>
    public bool IsWiFi => WiFi is not null;

    /// <summary>FUN_02086BD4: a communication session, 0x020AFEB8 ≠ 0 or Wi-Fi.</summary>
    public bool IsActive => Setup[0x28] != 0 || IsWiFi;

    /// <summary>Byte 0x020A0170, 1 at the start: closing the console may put it to sleep. Get FUN_02086C14, set
    /// FUN_02086C24, clear FUN_02086C38.</summary>
    public bool SleepAllowed { get; set; } = true;

    /// <summary>FUN_02086C4C: the session is broken.</summary>
    public bool HasError => WiFi is { } w ? (w.IsClosed || w.HasError) && _s.WiFiErrorsCount : _s.HasError;

    /// <summary>FUN_02086C94.</summary>
    public void RaiseError()
    {
        if (!IsWiFi) _s.RaiseError();
    }

    // ---- for the battle's rollback session (the port's own) ----

    /// <summary>The group's datagrams, by aid.</summary>
    public IRollbackLink? Link => IsWiFi ? WiFi!.Link : _s.Link;
    /// <summary>A number all machines of the group share.</summary>
    public uint GroupId => WiFi?.GroupId ?? _s.GroupId;
    /// <summary>The last seed sent or received (<see cref="CommCode.Seed"/>).</summary>
    public uint Seed => WiFi?.Seed ?? _s.Seed;

    /// <summary>The synchronised input has failed. No input for too long is the original's library error
    /// (FUN_0208A060 → FUN_02088904(9)).</summary>
    public void SyncFailed(RollbackError error, string why)
    {
        if (WiFi is { } w) w.SyncFailed(why);
        else if (error == RollbackError.Stalled) _s.RaiseNetworkError(why);
        else _s.RaiseError();
    }

    /// <summary>FUN_02086CAC: who gets the messages.</summary>
    public void SetWindow(ICommWindow? window)
    {
        if (!IsActive) return;
        if (WiFi is { } w) w.SetWindow(window);
        else _s.SetWindow(window);
    }

    /// <summary>FUN_02086CF4: open the wireless session unless there is one. False when the port has no network to open it
    /// on.</summary>
    public bool Open()
    {
        if (Setup[0x28] != 0) return true;
        if (!_s.Open()) return false;
        SleepAllowed = false;
        _s.ClearDisconnectFlags();
        return true;
    }

    /// <summary>FUN_02086D30: close the wireless session.</summary>
    public void Close()
    {
        if (Setup[0x28] == 0) return;
        _s.Close();
        Setup[0x28] = 0;
    }

    /// <summary>FUN_02086D60: machines in the group.</summary>
    public int MemberCount => WiFi?.MemberCount ?? _s.MemberCount;

    /// <summary>FUN_02086D80: players in the group.</summary>
    public int PlayerCount => WiFi?.MemberCount ?? _s.PlayerCount;

    /// <summary>FUN_02086DA0: one bit per player slot.</summary>
    public int PlayerMask
    {
        get
        {
            if (WiFi is not { } w) return (1 << _s.PlayerCount) - 1;
            int slots = 0;
            for (int aid = 0; aid < CommSession.Players; aid++)
                if ((w.MemberMask >> aid & 1) != 0) slots |= (int)CommSession.Bit(SlotOfAid(aid));
            return slots;
        }
    }

    /// <summary>FUN_020876AC: this machine's slot.</summary>
    public int LocalSlot => WiFi?.LocalSlot ?? _s.LocalSlot;

    /// <summary>FUN_020876CC.</summary>
    public int SlotOfAid(int aid) => WiFi?.SlotOfAid(aid) ?? _s.SlotOfAid(aid);

    /// <summary>FUN_020876F8: this machine leads the group. True without a session, as in the original.</summary>
    public bool IsHost => WiFi?.IsLeader ?? _s.IsHost;

    /// <summary>FUN_02087724.</summary>
    public CommRole Role =>
        !IsActive || LocalSlot == 0 ? CommRole.None : (uint)LocalSlot < CommSession.Players ? CommRole.Player : CommRole.Watcher;

    /// <summary>FUN_02087770: 0 wireless or nothing, else 1 or 2 by <see cref="IWiFiGame.Mode"/>.</summary>
    public int WiFiMode => WiFi is not { } w ? 0 : w.Mode == 1 ? 1 : 2;

    // ---- settings; only slot 0 or the Wi-Fi leader sends them ----

    private bool MaySend => WiFi?.IsLeader ?? _s.LocalSlot == 0;

    /// <summary>FUN_02086E6C: stage 0x020AFE9C.</summary>
    public void SendStage(int stage)
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendStage(stage);
        else _s.SendStage(stage);
    }

    /// <summary>FUN_02086EB0: rule 0x020AFEA0.</summary>
    public void SendRule(int rule)
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendRule(rule);
        else _s.SendRule(rule);
    }

    /// <summary>FUN_02086EF4: 0x020AFEAC.</summary>
    public void SendSetting1C(int value)
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendSetting1C(value);
        else _s.SendSetting1C(value);
    }

    /// <summary>FUN_02086F38: 0x020AFEBB.</summary>
    public void SendSetting2B(int value)
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendSetting2B(value);
        else _s.SendSetting2B(value);
    }

    /// <summary>FUN_02086F7C: 0x020AFEBC.</summary>
    public void SendSetting2C(int value)
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendSetting2C(value);
        else _s.SendSetting2C(value);
    }

    /// <summary>FUN_02086FC0: team flag 0x020AFEBD.</summary>
    public void SendTeamFlag(int value)
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendTeamFlag(value);
        else _s.SendTeamFlag(value);
    }

    /// <summary>FUN_02087004: 0x020AFEBE + player.</summary>
    public void SendTeam(int player, int team)
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendTeam(player, team);
        else _s.SendTeam(player, team);
    }

    /// <summary>FUN_02087054: 0x020AFEC3; the others also set 0x020AFE90.</summary>
    public void SendCpuCount(int count)
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendCpuCount(count);
        else _s.SendCpuCount(count);
    }

    /// <summary>FUN_02087098: 0x020AFEC4 + player.</summary>
    public void SendCpuLevel(int player, int level)
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendCpuLevel(player, level);
        else _s.SendCpuLevel(player, level);
    }

    /// <summary>FUN_020870E8: seed the random generator of every machine.</summary>
    public void SendSeed(uint seed)
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendSeed(seed);
        else _s.SendSeed(seed);
    }

    // ---- going on together ----

    /// <summary>FUN_0208712C: the slot is ready.</summary>
    public void SendReady(int slot)
    {
        if (WiFi is { } w) w.SendReady(slot);
        else _s.SendReady(slot);
    }

    /// <summary>FUN_02087160: everybody go on.</summary>
    public void SendProceed()
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendProceed();
        else _s.SendProceed();
    }

    /// <summary>FUN_02087198: the communication is about to end.</summary>
    public void SendEnding()
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.SendEnding();
        else _s.SendEnding();
    }

    /// <summary>FUN_020871D0: ask the host to end it.</summary>
    public void SendEndRequest()
    {
        if (WiFi is { } w) w.SendEndRequest();
        else _s.SendEndRequest(_s.LocalSlot);
    }

    /// <summary>FUN_020871F4: leave.</summary>
    public void Disconnect()
    {
        if (WiFi is { } w) w.Leave();
        else _s.Disconnect();
    }

    /// <summary>FUN_02087214: a message for the others' windows.</summary>
    public void SendCustom(int id, ReadOnlySpan<byte> data)
    {
        if (WiFi is { } w) w.SendCustom(id, data);
        else _s.SendCustom(id, data);
    }

    /// <summary>FUN_020872D4: start the synchronised input on every machine.</summary>
    public void StartSync()
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.StartSync();
        else _s.StartSync();
    }

    /// <summary>FUN_0208730C: stop it.</summary>
    public void StopSync()
    {
        if (!MaySend) return;
        if (WiFi is { } w) w.StopSync();
        else _s.StopSync(true);
    }

    // ---- records and decks ----

    /// <summary>FUN_02086E04: a 0x4C-byte player record.</summary>
    public void SendRecord(ReadOnlySpan<byte> record, int slot)
    {
        if (WiFi is { } w) w.SendRecord(record, slot);
        else _s.SendRecord(record, slot);
    }

    /// <summary>FUN_02086E38: a 0x5C-byte deck.</summary>
    public void SendDeck(ReadOnlySpan<byte> deck, int slot)
    {
        if (WiFi is { } w) w.SendDeck(deck, slot);
        else _s.SendDeck(deck, slot);
    }

    /// <summary>FUN_02087688: clear the four player records.</summary>
    public void ClearRecords() => Array.Clear(_game.Globals.PlayerRecords.Raw);       // FUN_020725A0 × 4

    /// <summary>FUN_020883F4: the host sends its record, and the guests answer with theirs (<see cref="AnswerExchange"/>). The
    /// original waits until all have arrived or the session is broken: <see cref="ExchangeDone"/>.</summary>
    public void BeginExchange(ReadOnlySpan<byte> record)
    {
        if (!IsHost) return;
        _received = (int)CommSession.Bit(LocalSlot);
        SendRecord(record, LocalSlot);
    }

    /// <summary>0x0208846C: the same with the decks.</summary>
    public void BeginDeckExchange(ReadOnlySpan<byte> deck)
    {
        if (!IsHost) return;
        _received = (int)CommSession.Bit(LocalSlot);
        SendDeck(deck, LocalSlot);
    }

    /// <summary>The wait of FUN_020883F4 and 0x0208846C is over.</summary>
    public bool ExchangeDone => !IsHost || (PlayerMask & ~(_received & 0xFF)) == 0 || HasError;

    /// <summary>FUN_020884E4, called by a window with every message it gets: a guest answers the host's record with its own
    /// and the host's deck with its own; the host notes whose have arrived. Watchers do nothing.</summary>
    public void AnswerExchange(CommMessage m, ReadOnlySpan<byte> record, ReadOnlySpan<byte> deck)
    {
        if (Role == CommRole.Watcher || m.Id != CommMessageId.Data) return;
        var code = (CommCode)m.Code;
        if (code is not (CommCode.DeckDone or CommCode.RecordDone)) return;
        if (IsHost)
        {
            if ((uint)m.Value < (uint)PlayerCount) _received |= 1 << m.Value;
        }
        else if (m.Value == 0)
        {
            if (code == CommCode.DeckDone) SendDeck(deck, LocalSlot);
            else SendRecord(record, LocalSlot);
        }
    }

    /// <summary>FUN_0208865C: the host sends the CPU players' decks, records and levels. The slots after the players' take
    /// the decks chosen at 0x020AFEB0 / 0x020AFEB4, and the name at 0x020A0210 with the slot added to its fifth
    /// character.</summary>
    public void SendCpuPlayers()
    {
        if (!IsHost) return;
        if (_game.Tables?.CpuPlayerName is not { } name)
        {
            _game.Platform.Log("communication: the CPU player name is missing from the JUS tables (re-run jus extract)");
            return;
        }
        for (int i = 0; i < (sbyte)Setup[0x33]; i++)
        {
            int slot = i + _game.Globals.Battle.I32(4);
            if ((uint)slot >= CommSession.Players) return;                            // past the four slots; the original does not check
            int source = (sbyte)Setup[0x20 + slot], index = Setup[0x24 + slot];
            var record = _game.Globals.PlayerRecords.Of(slot);
            record.Clear();
            BattleDeckCopies.Of(_game.Globals)[slot] = null;
            BattleSetup.FillCopy(_game, slot, source, index);                         // FUN_020708E4; FUN_02070A28 / FUN_02070B5C read the same
            if (BattleDeckCopies.Of(_game.Globals)[slot] is { } deck) SendDeck(deck, slot);
            name.CopyTo(record);
            BitConverter.TryWriteBytes(record[8..], (ushort)(BitConverter.ToUInt16(name, 8) + slot));
            SendRecord(record, slot);
            SendCpuLevel(slot, (sbyte)Setup[0x34 + slot]);
        }
    }

    // ---- Wi-Fi only ----

    /// <summary>FUN_02087250.</summary>
    public void StartVoice() => WiFi?.StartVoice();
    /// <summary>FUN_02087268.</summary>
    public void StopVoice() => WiFi?.StopVoice();
    /// <summary>FUN_02087280.</summary>
    public void SendWiFiMessage105() => WiFi?.SendMessage105();
    /// <summary>FUN_02087298.</summary>
    public void StopVoiceIfDone() => WiFi?.StopVoiceIfDone();
    /// <summary>FUN_020872B0.</summary>
    public int VoiceOf(int player) => WiFi?.VoiceOf(player) ?? 0;
    /// <summary>FUN_02087348.</summary>
    public void SetExchange8A1() => WiFi?.SetExchange8A1();
    /// <summary>FUN_02087360.</summary>
    public void ClearExchange8A1() => WiFi?.ClearExchange8A1();

    /// <summary>FUN_02087600.</summary>
    public void SetMatchingFlag()
    {
        if (WiFi is { IsLeader: true } w) w.SetMatchingFlag(true);
    }

    /// <summary>FUN_02087628: clear the matching flag and the slot queue.</summary>
    public void ClearMatchingFlag()
    {
        if (WiFi is { IsLeader: true } w) w.SetMatchingFlag(false);
        _s.ClearSlotQueue();
    }

    /// <summary>0x02086A14: machines left a Wi-Fi group while nobody watched it; the flag is cleared.</summary>
    public bool TakeGroupClosed()
    {
        if (WiFi is not { GroupClosed: true } w) return false;
        w.ClearGroupClosed();
        return true;
    }

    /// <summary>FUN_0219D794: somebody else is about to join a Wi-Fi group.</summary>
    public bool MoreAreComing => WiFi?.MoreAreComing ?? false;
    /// <summary>FUN_0219CD00.</summary>
    public void DateFriend(int player) => WiFi?.DateFriend(player);

    /// <summary>FUN_02087654: a member is gone and the group is being formed again.</summary>
    public bool CheckMembers() => WiFi?.CheckMembers() ?? false;
    /// <summary>FUN_02087670.</summary>
    public void SendWiFiMessage102() => WiFi?.SendMessage102();

    /// <summary>FUN_0208779C, after a battle: count it for every opponent from the friend list. The places are stage work
    /// +0xA (0x020AFEE6), in a team battle +0xE (0x020AFEEA), where only the other team counts.</summary>
    public void CountFriendBattles()
    {
        if (WiFi is not { Mode: 2 } w) return;
        var stage = _game.Globals.Stage;
        int local = _game.Globals.Battle.I32(8);
        bool teams = Setup[0x2D] != 0;
        int places = teams ? 0xE : 0xA;
        for (int i = 0; i < _game.Globals.Battle.I32(4); i++)
        {
            if (i == local) continue;
            int friend = w.FriendOf(i);
            if (friend < 0) continue;
            if (teams && Setup[0x2E + local] == Setup[0x2E + i]) continue;
            int own = stage.S8(places + local), their = stage.S8(places + i);
            w.CountFriendBattle(friend, own < their, their, own);
        }
    }

    /// <summary>FUN_02087390: hold the Wi-Fi input exchange at the same frame on every machine. The original waits inside; here
    /// <see cref="StepBarrier"/> runs a frame of it. A second call joins the running one.</summary>
    public void BeginBarrier()
    {
        if (WiFi is { } w) _barrier ??= Barrier(w).GetEnumerator();
    }

    /// <summary>One frame of the barrier; true when it is over (or none runs).</summary>
    public bool StepBarrier()
    {
        if (_barrier is not { } b) return true;
        if (b.MoveNext()) return false;
        _barrier = null;
        return true;
    }

    /// <summary>The body of FUN_02087390; every yield is a frame it waits.</summary>
    private IEnumerable<bool> Barrier(IWiFiGame w)
    {
        while (true)
        {
            while (w.BarrierRestart)
            {
                if (HasError) yield break;
                yield return true;
            }
            while (w.SyncState != 5)
            {
                if (HasError) yield break;
                if (w.BarrierRestart) goto Again;
                yield return true;
            }
            w.HoldSync(true, -1);
            yield return true;
            w.BarrierSendFrame(w.SyncFrame + 1);
            while (!w.BarrierFramesArrived)
            {
                if (HasError) yield break;
                if (w.BarrierRestart) goto Again;
                yield return true;
            }
            w.HoldSync(true, w.BarrierFrame);
            while (!w.SyncHeld)
            {
                if (HasError) yield break;
                if (w.BarrierRestart) goto Again;
                yield return true;
            }
            w.BarrierSendDone();
            while (!w.BarrierDone)
            {
                if (HasError) yield break;
                if (w.BarrierRestart) goto Again;
                yield return true;
            }
            w.BarrierClear();
            w.HoldSync(false, -1);
            yield break;
        Again:
            w.BarrierClear();
        }
    }
}
