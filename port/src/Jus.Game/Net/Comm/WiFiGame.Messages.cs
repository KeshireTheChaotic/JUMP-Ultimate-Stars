using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Net.Comm;

/// <summary>What the machines of a group send each other (0x021A2968..0x021A3177), the game's messages (0x0219E22C,
/// 0x0219F428..0x021A0150) and the barrier (0x0219D984..0x0219DB90). Every packet starts with four letters
/// (0x021A36F0).</summary>
public sealed partial class WiFiGame
{
    private static ReadOnlySpan<byte> KeepAliveMagic => "JUdM"u8;
    private static ReadOnlySpan<byte> DoneMagic => "JUps"u8;
    private static ReadOnlySpan<byte> GameMagic => "JU1w"u8;
    private static ReadOnlySpan<byte> AcknowledgeMagic => "JURe"u8;
    private static ReadOnlySpan<byte> PingMagic => "JUPn"u8;
    private static ReadOnlySpan<byte> FrameMagic => "JUpf"u8;

    private const int Everybody = 0xFF;
    private const int BattleOn = 0x101, BattleOff = 0x102, ExchangeOff = 0x103, ShowYourself = 0x104, VoiceOff = 0x105;

    private readonly record struct Message(uint Id, byte[] Data, int Code = 0, int Slot = 0);
    private readonly Queue<Message> _queue = new();                                   // the engine's queue in front of 0x0219E22C
    private readonly Queue<(ICommWindow To, CommMessage Message)> _toWindow = new();
    private ICommWindow? _window;                                                     // +0x1C40

    public void SetWindow(ICommWindow? window) => _window = window;

    // ---- the own data, until every machine has it (+0xC24) ----

    private bool _pending;
    private int _sent, _acknowledgedBy, _known, _acknowledged;                        // by aid

    private int Others => _service.MemberMask & ~(1 << _service.SelfAid);

    private void ResetSender() => _known = _acknowledged = 0;                         // FUN_0219D908

    /// <summary>FUN_021A2C48: the data goes out as it is when a machine's turn comes.</summary>
    private void SendOwn()
    {
        _pending = true;
        _sent = _acknowledgedBy = 0;
        Flush();
    }

    /// <summary>FUN_021A2C68. Barrier and game messages, which the original keeps back while the line is busy, are queued by the
    /// port's service.</summary>
    private void Flush()
    {
        if (!_pending) return;
        int to = Others & ~_sent;
        if (to != 0) _sent |= _service.SendReliable(to, Own.Raw);
    }

    /// <summary>FUN_021A2D70, FUN_021A2D98.</summary>
    private void Acknowledge()
    {
        int to = _known & ~_acknowledged & Others;
        if (to != 0) _acknowledged |= _service.SendReliable(to, AcknowledgeMagic);
    }

    /// <summary>FUN_0219D880: everybody has this machine's data and this one has everybody's.</summary>
    private bool EverybodyKnown => (!_pending || (_acknowledgedBy & Others) == Others) && (_known & Others) == Others;

    /// <summary>0x0219CE1C with FUN_021A2978.</summary>
    private void OnReceived(int aid, ReadOnlySpan<byte> d)
    {
        if ((uint)aid >= CommSession.Machines || d.Length < 4 || d.StartsWith(KeepAliveMagic)) return;
        if (d.Length == 6 && d.StartsWith(PingMagic)) _pings[aid] = Math.Min(BinaryPrimitives.ReadUInt16BigEndian(d[4..]), (ushort)0x7FFF);
        else if (d.Length == 8 && d.StartsWith(FrameMagic)) { if (aid < Slots) _barrierFrames[aid] = BinaryPrimitives.ReadUInt16LittleEndian(d[4..]) & 0x7FFF; }
        else if (d.Length == 4 && d.StartsWith(DoneMagic)) _barrierDone |= 1 << aid;
        else if (d.Length >= 10 && d.StartsWith(GameMagic)) OnGameMessage((sbyte)d[4], d[8..]);
        else if (d.Length == 4 && d.StartsWith(AcknowledgeMagic))
        {
            _acknowledgedBy |= 1 << aid;
            if ((_acknowledgedBy & Others) == Others) _pending = false;
        }
        else if (WiFiPersonalData.LooksValid(d))
        {
            OnPersonalData(aid, d);
            _known |= 1 << aid;
            _acknowledged &= ~(1 << aid);
            Acknowledge();
        }
    }

    /// <summary>FUN_0219C684. The leader gives out the slots; the others take them from its data.</summary>
    private void OnPersonalData(int aid, ReadOnlySpan<byte> data)
    {
        data[..WiFiPersonalData.Size].CopyTo(_others[aid].Raw);
        if (!_withFriends && LocalSlot < 0) return;
        if (IsLeader)
        {
            if (SlotOfAid(aid) >= 0) return;
            AddSlot(aid);
            _slots.CopyTo(Own.Slots);
            _coming--;                                                                // FUN_0219A3C0
            ShowComing();
            SendOwn();
            _announced = _service.MemberMask;
            PushNewSlot(SlotOfAid(aid));
            UpdateGroup();
        }
        else if (Leads(aid))
        {
            Span<byte> before = stackalloc byte[Slots];
            _slots.CopyTo(before);
            if (_others[aid].LostSlots != 0)
            {
                _comm.SetDisconnected();
                GroupClosed = HasError = true;
                _game.Globals.Battle.SetDefaults();
            }
            _others[aid].Slots.CopyTo(_slots);
            bool changed = false;
            for (int i = 0; i < Slots; i++)
            {
                if (before[i] == _slots[i]) continue;
                if (before[i] == Free) PushNewSlot(i);
                if (_slots[i] == Free && !IsClosed) TellSlotLeft(i);
                changed = true;
            }
            if (changed) UpdateGroup();
        }
        else if (IsNewSlot(SlotOfAid(aid))) UpdateName(SlotOfAid(aid), !_withFriends, true);
    }

    /// <summary>FUN_0219C024: something every ten frames, so that nobody counts as gone.</summary>
    private void KeepAlive()
    {
        if (_wait != 0)
        {
            _wait--;
            return;
        }
        _service.SendUnreliable(Others, KeepAliveMagic);
        _wait = 10;
    }

    // ---- way to the others ----

    private readonly ushort[] _pings = new ushort[CommSession.Machines];

    private void ClearPings() => Array.Fill(_pings, (ushort)0x8000);                  // FUN_02167EA4

    /// <summary>Milliseconds to a machine and back as last told, or 0x8000 when nothing is known.</summary>
    public int PingOf(int aid) => _pings[aid];

    // ---- game messages ----

    /// <summary>FUN_0219F834: to the machines in <paramref name="aids"/>, this one too.</summary>
    private void SendGame(int code, ReadOnlySpan<byte> data, int slot, int aids = Everybody)
    {
        if (IsOver || slot < 0) return;
        var p = new byte[10 + data.Length];
        GameMagic.CopyTo(p);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(4), slot);
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(8), (ushort)code);
        data.CopyTo(p.AsSpan(10));
        if ((aids & Others) != 0) _service.SendReliable(aids & Others, p);
        if ((aids >> _service.SelfAid & 1) != 0) OnGameMessage(slot, p.AsSpan(8));
    }

    private void SendOwnGame(int code, ReadOnlySpan<byte> data, int aids = Everybody) => SendGame(code, data, LocalSlot, aids);

    private void SendU16(CommCode code, int value) => SendOwnGame((int)code, [(byte)value, (byte)(value >> 8)]);
    private void SendByte(CommCode code, int value) => SendOwnGame((int)code, [(byte)value]);

    /// <summary>FUN_0219F654.</summary>
    private void OnGameMessage(int slot, ReadOnlySpan<byte> d)
    {
        int code = BinaryPrimitives.ReadUInt16LittleEndian(d);
        uint id = (code & 0x8000) != 0 ? 0x70000005u : (code & 0x7F00) == 0 ? 0x70000004u : 0x7FF00000u;
        _queue.Enqueue(new(id, d[2..].ToArray(), id == 0x70000005 ? code & 0x7FFF : id == 0x70000004 ? code : code & 0xFFF, slot));
    }

    /// <summary>FUN_0219F428.</summary>
    private void TellSlotAssigned(int slot) => _queue.Enqueue(new(0x70000004, [], (int)CommCode.SlotAssigned, slot));
    /// <summary>FUN_0219F554.</summary>
    private void TellSlotLeft(int slot) => _queue.Enqueue(new(0x70000004, [], (int)CommCode.SlotLeft, slot));
    /// <summary>FUN_0219F4AC.</summary>
    private void TellName(int slot, bool isNew)
    {
        if (isNew && _withFriends) _comm.QueueSlot(slot);
        _queue.Enqueue(new(0x70000004, [], (int)CommCode.NameDone, slot));
    }

    private void Tell(CommMessage m)
    {
        if (_window is { } w) _toWindow.Enqueue((w, m));
    }

    private void Deliver()
    {
        for (int n = _queue.Count; n > 0 && !IsOver && _queue.TryDequeue(out var m); n--) Handle(m);
        for (int n = _toWindow.Count; n > 0 && _toWindow.TryDequeue(out var m); n--) m.To.OnCommMessage(m.Message);
    }

    /// <summary>The message object's function 0x0219E22C.</summary>
    private void Handle(Message m)
    {
        switch (m.Id)
        {
            case 0x70000004: HandleGame((CommCode)m.Code, m.Slot, m.Data); break;
            case 0x70000005: Tell(new(CommMessageId.Custom) { Code = m.Code, Value = m.Slot, Data = m.Data }); break;
            case 0x70000006:
                if (_result < 0) break;
                LeaveGroup();
                Tell(new(CommMessageId.Disconnected));
                _comm.SetDisconnected();
                break;
            case 0x70000007: Tell(new(CommMessageId.Error)); break;
            default:
                if (m.Code == BattleOn) _inBattle = true;
                else if (m.Code == BattleOff) _inBattle = false;
                else if (m.Code == ShowYourself && !IsLeader) SendOwn();
                // 0x103 resets the original's input exchange; 0x105 and 0x106 are about the voice chat
                break;
        }
    }

    private void HandleGame(CommCode code, int slot, ReadOnlySpan<byte> d)
    {
        int need = code switch
        {
            CommCode.Stage or CommCode.Rule or CommCode.Setting1C or CommCode.Team or CommCode.CpuLevel => 2,
            CommCode.Setting2B or CommCode.Setting2C or CommCode.TeamFlag or CommCode.CpuCount => 1,
            CommCode.Seed => 4,
            CommCode.DeckDone => Ov06Deck.Size,
            CommCode.RecordDone => PlayerRecordWork.Size,
            _ => 0,
        };
        if (d.Length < need || (need > 4 && (uint)slot >= Slots))
        {
            Log($"message {code} with {d.Length} bytes from slot {slot} ignored");
            return;
        }
        int U16(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadUInt16LittleEndian(b);
        switch (code)
        {
            case CommCode.Stage: SetSetup32(0xC, U16(d)); break;
            case CommCode.Rule: SetSetup32(0x10, U16(d)); break;
            case CommCode.Setting1C: SetSetup32(0x1C, U16(d)); break;
            case CommCode.Setting2B: Setup[0x2B] = d[0]; break;
            case CommCode.Setting2C: Setup[0x2C] = d[0]; break;
            case CommCode.TeamFlag: Setup[0x2D] = (byte)(d[0] != 0 ? 1 : 0); break;
            case CommCode.Team: if (d[0] < Slots) Setup[0x2E + d[0]] = d[1]; break;
            case CommCode.CpuLevel: if (d[0] < Slots) Setup[0x34 + d[0]] = d[1]; break;
            case CommCode.CpuCount:
                Setup[0x33] = d[0];
                SetSetup32(0, _game.Globals.Battle.I32(4) + (sbyte)d[0]);
                break;
            case CommCode.Seed:
                Seed = BinaryPrimitives.ReadUInt32LittleEndian(d);
                _game.BattleRandom.Seed(Seed);
                break;
            case CommCode.DeckDone: d[..Ov06Deck.Size].CopyTo(BattleDeckCopies.Of(_game.Globals)[slot] ??= new byte[Ov06Deck.Size]); break;
            case CommCode.RecordDone:
                d[..PlayerRecordWork.Size].CopyTo(Record(slot));
                if (!_withFriends && Own.HasSubstituteName) Record(slot).Slice(0x3C, 4).Clear();
                break;
            case CommCode.SyncStart:
                _sync = 2;
                PadsOff = true;
                break;
            case CommCode.SyncStop:
                _sync = 0;
                SendOwnGame(ExchangeOff, []);
                break;
            case CommCode.Start or CommCode.SlotLeft or CommCode.SlotAssigned or CommCode.NameDone
                or CommCode.Ready or CommCode.Proceed or CommCode.EndRequest or CommCode.Ending: break;
            default: return;
        }
        Tell(new(CommMessageId.Data) { Code = (int)code, Value = slot });
        switch (code)
        {
            case CommCode.Ready: _comm.SetReady(slot); break;
            case CommCode.Proceed: _comm.SetProceed(); break;
            case CommCode.EndRequest: _comm.SetEndRequested(); break;
            case CommCode.Ending: _comm.SetEnding(); break;
        }
    }

    public void SendStage(int stage) => SendU16(CommCode.Stage, stage);
    public void SendRule(int rule) => SendU16(CommCode.Rule, rule);
    public void SendSetting1C(int value) => SendU16(CommCode.Setting1C, value);
    public void SendSetting2B(int value) => SendByte(CommCode.Setting2B, value);
    public void SendSetting2C(int value) => SendByte(CommCode.Setting2C, value);
    public void SendTeamFlag(int value) => SendByte(CommCode.TeamFlag, value);
    public void SendTeam(int player, int team) => SendOwnGame((int)CommCode.Team, [(byte)player, (byte)team]);
    public void SendCpuCount(int count) => SendByte(CommCode.CpuCount, count);
    public void SendCpuLevel(int player, int level) => SendOwnGame((int)CommCode.CpuLevel, [(byte)player, (byte)level]);

    public void SendSeed(uint seed)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, seed);
        SendOwnGame((int)CommCode.Seed, b);
    }

    public void SendReady(int slot) => SendGame((int)CommCode.Ready, [], slot);
    public void SendProceed() => SendOwnGame((int)CommCode.Proceed, []);
    public void SendEnding() => SendOwnGame((int)CommCode.Ending, []);
    public void SendEndRequest() => SendOwnGame((int)CommCode.EndRequest, [], 1 << LeaderAid);
    public void SendCustom(int id, ReadOnlySpan<byte> data) => SendOwnGame(id | 0x8000, data);
    public void StartSync() => SendOwnGame((int)CommCode.SyncStart, []);
    public void StopSync() => SendOwnGame((int)CommCode.SyncStop, []);
    public void SendMessage102() => SendOwnGame(BattleOff, []);
    public void SendDeck(ReadOnlySpan<byte> deck, int slot) => SendGame((int)CommCode.DeckDone, deck[..Ov06Deck.Size], slot);

    public void SendMessage105()
    {
        if (IsLeader) SendOwnGame(VoiceOff, []);
    }

    /// <summary>FUN_0219FFD8: strangers get the record without what tells who the player is.</summary>
    public void SendRecord(ReadOnlySpan<byte> record, int slot)
    {
        var r = record[..PlayerRecordWork.Size].ToArray();
        if (slot == LocalSlot && !_withFriends)
        {
            Own.ShownNameBytes.CopyTo(r);
            r.AsSpan(0x14, 0x20).Clear();
            r.AsSpan(0x40, 0xC).Clear();
            if (Own.HasSubstituteName) r.AsSpan(0x3C, 4).Clear();
        }
        SendGame((int)CommCode.RecordDone, r, slot);
    }

    /// <summary>FUN_0219F8F0.</summary>
    public void Leave()
    {
        if (IsOver || !IsLeader) return;
        _queue.Enqueue(new(0x70000006, []));
        _comm.SetDisconnected();
    }

    // ---- input exchange: its state, and the barrier that brings all machines to one frame ----

    private int _exchangeFrame, _holdAt = -1;                                         // exchange +0x18, +0x28
    private bool _held;                                                               // exchange +1
    private readonly int[] _barrierFrames = [-1, -1, -1, -1];                         // +0x1C30
    private int _barrierDone;                                                         // +0x1C38

    /// <summary>Exchange +0x8A1: every pad reads 0 (FUN_021A1348).</summary>
    public bool PadsOff { get; private set; }

    public int SyncState => _exchange;
    public bool BarrierRestart => false;
    public int SyncFrame => _exchangeFrame;
    public void SetExchange8A1() => PadsOff = true;
    public void ClearExchange8A1() => PadsOff = false;
    public void HoldSync(bool on, int frame) => (_held, _holdAt) = (on, frame);       // FUN_021A1170
    public bool SyncHeld => _held && (_holdAt < 0 || (_holdAt & 0x7FFF) == _exchangeFrame); // FUN_021A117C

    /// <summary>The frame counter of FUN_021A1348: it stands still while the barrier holds it.</summary>
    private void RunExchange()
    {
        if (!SyncHeld) _exchangeFrame = _exchangeFrame + 1 & 0x7FFF;
    }

    public void BarrierClear() => ClearBarrier();

    private void ClearBarrier()
    {
        Array.Fill(_barrierFrames, -1);
        _barrierDone = 0;
    }

    public void BarrierSendFrame(int frame)
    {
        frame &= 0x7FFF;
        if (_service.SelfAid < Slots) _barrierFrames[_service.SelfAid] = frame;
        Span<byte> p = stackalloc byte[8];
        p.Clear();
        FrameMagic.CopyTo(p);
        BinaryPrimitives.WriteUInt16LittleEndian(p[4..], (ushort)frame);
        _service.SendReliable(Others, p);
    }

    public bool BarrierFramesArrived
    {
        get
        {
            for (int aid = 0; aid < Slots; aid++) if ((Others >> aid & 1) != 0 && _barrierFrames[aid] < 0) return false;
            return true;
        }
    }

    /// <summary>The count wraps at 0x8000.</summary>
    public int BarrierFrame
    {
        get
        {
            int best = -1;
            foreach (int f in _barrierFrames)
            {
                if (f < 0) continue;
                int d = f >= best ? f - best : f + 0x8000 - best;
                if (best < 0 || d is > 0 and < 0x3FFF) best = f;
            }
            return best;
        }
    }

    public void BarrierSendDone()
    {
        _barrierDone |= 1 << _service.SelfAid;
        _service.SendReliable(Others, DoneMagic);
    }

    public bool BarrierDone => ((_barrierDone | 1 << _service.SelfAid) & _service.MemberMask) == _service.MemberMask;
}
