using System.Buffers.Binary;

namespace Jus.Game.Net;

/// <summary>Why a session stopped.</summary>
public enum RollbackError
{
    None,
    /// <summary>No input from a player for <see cref="RollbackOptions.StallLimit"/> frames: the original's error 9
    /// (FUN_0208A060: more than 0xB4 tries).</summary>
    Stalled,
    /// <summary>Nothing at all from a machine for <see cref="RollbackOptions.LostLimit"/> frames: the original's system
    /// message 0x70000001.</summary>
    PeerLost,
    /// <summary>Two machines computed different states for the same inputs.</summary>
    Desync,
    /// <summary>The machines never all reported ready.</summary>
    NoStart,
    /// <summary>A machine left the session on purpose.</summary>
    PeerLeft,
}

public sealed record RollbackOptions
{
    /// <summary>Frames between reading the pad and using it. The original waits only while a peer's packet is more than 2
    /// frames old (FUN_0208A060: frame − 2), so 2 is the lag its players have.</summary>
    public int InputDelay { get; init; } = 2;
    /// <summary>How many frames may run on predicted input.</summary>
    public int MaxPrediction { get; init; } = 8;
    /// <summary>FUN_0208A060's limit of 0xB4 tries.</summary>
    public int StallLimit { get; init; } = 0xB4;
    /// <summary>The original reports a silent partner lost after 0xF0 frames.</summary>
    public int LostLimit { get; init; } = 0xF0;
    /// <summary>Ticks to wait for all machines to be ready. The original has no counterpart that was read (its Wi-Fi
    /// barrier FUN_02087390 only ends on success or on an error), so this is the port's own limit: 60 s.</summary>
    public int StartLimit { get; init; } = 3600;
    /// <summary>Frames between compared checksums.</summary>
    public int ChecksumInterval { get; init; } = 16;
    /// <summary>A lost machine does not end the session: its player presses nothing from then on. That is what the original
    /// does on Wi-Fi (0x0219CE8C, 0x0219D1AC and FUN_021A0E54 take the machine out of the exchange, whose pad then reads 0);
    /// in local wireless play a lost machine is an error.</summary>
    public bool PlayOnWithoutLost { get; init; }
    /// <summary>With <see cref="PlayOnWithoutLost"/>: the original gives up on machines after 0x4B0 frames without agreement
    /// (0x0219C198).</summary>
    public int GiveUpLimit { get; init; } = 0x4B0;
}

/// <summary>
/// Rollback netcode, in place of the original's lockstep exchange (FUN_0208BB64 builds the packet, FUN_0208A060 waits
/// for every console). Each machine runs its own copy of the simulation. A frame runs at once with the inputs that are
/// known; a missing input is predicted to be the player's last known one. When the real input differs, the state from
/// before that frame is put back and the frames since are run again.
///
/// <para>Machines are numbered 0.. ("peers"); the first <see cref="Players"/> of them play, the rest watch. A
/// watcher sends no input and runs only frames whose inputs are all known, so it never rolls back.</para>
///
/// <para><b>Lost machines</b> (<see cref="RollbackOptions.PlayOnWithoutLost"/>): the machines that are left may have got
/// different numbers of inputs from the lost one. Each tells the others which machines it has lost and the last inputs it
/// has from them. Once all name the same machines, the most anybody has is what everybody uses; after it the lost player
/// presses nothing.</para>
/// </summary>
public sealed class RollbackSession
{
    private const int Ring = 256;                 // frames of history; far above delay + prediction + a stall
    private const int MaxRun = 32;                // inputs per packet
    private const byte Magic = 0x4A;              // 'J'
    private const int Always = int.MaxValue / 2;  // the last known frame of a player who presses nothing any more

    /// <summary>Out: the receiver was given up; Lost: the lost machines and one lost player's inputs.</summary>
    private enum PacketType : byte { Sync = 1, Input = 2, Leave = 3, Out = 4, Lost = 5 }

    private sealed class Peer
    {
        public bool Ready;                        // has sent anything for this session
        public int AckedByPeer = -1;              // our inputs it has, up to this frame
        public int Frame;                         // the frame it was at when it last wrote
        public int Advantage;                     // how far ahead of us it says it is
        public int Silent;                        // ticks since its last packet
        public bool Finished;
        public bool Left;
        public int Told;                          // the lost machines it has named, one bit each
        public int Heard;                         // the players among them whose inputs it has sent since it named these machines
        public bool Settled;                      // it says that it has agreed on these machines
        public bool Answer;                       // it asked
    }

    private readonly IRollbackSimulation _sim;
    private readonly IRollbackLink _link;
    private readonly RollbackOptions _o;
    private readonly uint _id;
    private readonly Peer?[] _peers;
    private readonly NetInput[][] _real;          // [player][frame % Ring]
    private readonly NetInput[][] _used;
    private readonly int[] _last;                 // last frame whose input is known, per player
    private readonly SortedSet<int> _saved = [];
    private readonly ulong[] _hash = new ulong[Ring];
    private readonly Dictionary<int, ulong> _remoteHash = [];
    private readonly NetInput[] _frameInputs;
    private int _firstWrong = int.MaxValue;
    private int _stall, _startTicks, _endTicks, _tick, _lingering;
    private int _checked = -1;
    private readonly int[] _end;                  // a lost player's last real input; int.MaxValue while the player is there
    private int _lost, _settled;                  // lost machines; those the others agree on

    /// <param name="sessionId">Agreed by all machines; packets with another id are ignored.</param>
    /// <param name="self">This machine's number.</param>
    /// <param name="machines">Machines in all, watchers included.</param>
    public RollbackSession(IRollbackSimulation sim, IRollbackLink link, uint sessionId, int players, int self, int machines,
        RollbackOptions? options = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(players, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(machines, players);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(machines, 8);                  // the original's 8 aids (work +0x30..0x37)
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)self, (uint)machines);
        _sim = sim;
        _link = link;
        _o = options ?? new RollbackOptions();
        if (_o.InputDelay < 0 || _o.MaxPrediction < 0 || _o.InputDelay + _o.MaxPrediction + _o.StallLimit > Ring - MaxRun)
            throw new ArgumentOutOfRangeException(nameof(options));
        // two machines' knowledge of a player differs by less than two predictions and delays; it must fit into a packet
        if (_o.PlayOnWithoutLost && 2 * (_o.MaxPrediction + _o.InputDelay + 2) > MaxRun) throw new ArgumentOutOfRangeException(nameof(options));
        _id = sessionId;
        Players = players;
        Self = self;
        _peers = new Peer?[machines];
        for (int i = 0; i < machines; i++) if (i != self) _peers[i] = new Peer();
        _real = NewRings();
        _used = NewRings();
        _last = new int[players];
        // the frames before the first delayed input run with nothing pressed (the original's pads read 0 until both
        // sides are in state 2, FUN_0208BB64)
        Array.Fill(_last, _o.InputDelay - 1);
        _end = new int[players];
        Array.Fill(_end, int.MaxValue);
        _frameInputs = new NetInput[players];

        NetInput[][] NewRings()
        {
            var r = new NetInput[players][];
            for (int i = 0; i < players; i++) r[i] = new NetInput[Ring];
            return r;
        }
    }

    public int Players { get; }
    public int Self { get; }
    public bool Watching => Self >= Players;
    /// <summary>All machines have answered.</summary>
    public bool Running { get; private set; }
    /// <summary>No frame can run because something from another machine is missing: the start, or a player's input.</summary>
    public bool Waiting => !Running || _stall > 0;
    /// <summary>The next frame to run.</summary>
    public int Frame { get; private set; }
    public RollbackError Error { get; private set; }
    /// <summary>The machine an error is about, or -1.</summary>
    public int ErrorPeer { get; private set; } = -1;
    /// <summary>The simulation has ended, its last frame used only real inputs, and the others have what they need.</summary>
    public bool Finished { get; private set; }

    /// <summary>Rollbacks so far, and the frames they ran again.</summary>
    public int Rollbacks { get; private set; }
    public int ReplayedFrames { get; private set; }

    /// <summary>The last frame whose inputs are all known.</summary>
    public int Confirmed
    {
        get
        {
            int c = int.MaxValue;
            foreach (int l in _last) c = Math.Min(c, l);
            return c;
        }
    }

    /// <summary>One display frame: take in packets, correct wrong predictions, run a frame when possible, and send.
    /// True when a new frame ran (and drew).</summary>
    public bool Tick(NetInput local)
    {
        if (Error != RollbackError.None || Finished) return false;
        _tick++;
        Receive();
        if (Error != RollbackError.None) return false;
        if (_lost != 0) AgreeOnLost();
        if (!Running && !TryStart()) return false;
        CheckSilence();
        if (Error != RollbackError.None) return false;
        if (_firstWrong < Frame) Rollback();
        _firstWrong = int.MaxValue;
        CompareChecksums();
        if (Error != RollbackError.None) return false;

        bool ran = false;
        if (_sim.Finished) Finish();
        else if (Blocked())
        {
            Stall();
        }
        else
        {
            _stall = 0;
            if (!TooFarAhead())
            {
                if (!Watching)
                {
                    int f = _last[Self] + 1;
                    _real[Self][f % Ring] = local;
                    _last[Self] = f;
                }
                RunFrame(replay: false);
                ran = true;
            }
        }
        SendInputs();
        return ran;
    }

    /// <summary>Leave on purpose; the others get <see cref="RollbackError.PeerLeft"/> instead of waiting for the
    /// silence limit.</summary>
    public void Leave()
    {
        Span<byte> p = stackalloc byte[6];
        Header(p, PacketType.Leave);
        for (int n = 0; n < 3; n++)                                                   // unreliable: a few copies
            for (int i = 0; i < _peers.Length; i++)
                if (_peers[i] is { Left: false }) _link.Send(i, p);
    }

    /// <summary>The connection to a machine is gone. With <see cref="RollbackOptions.PlayOnWithoutLost"/> the others go on;
    /// otherwise the session ends if it was a player.</summary>
    public void Lose(int peer)
    {
        if (Error != RollbackError.None || Finished || (uint)peer >= (uint)_peers.Length || _peers[peer] is not { Finished: false }) return;
        if (_o.PlayOnWithoutLost) GiveUp(peer);
        else if (peer < Players) Fail(RollbackError.PeerLost, peer);
        else _peers[peer]!.Left = true;
    }

    /// <summary>The machines the session goes on without, one bit each.</summary>
    public int LostMachines => _lost;

    // ---- lost machines ----

    private void GiveUp(int peer)
    {
        if (_peers[peer] is not { Left: false } p) return;
        p.Left = true;
        _lost |= 1 << peer;
        foreach (int key in _remoteHash.Keys.Where(k => (k & 7) == peer).ToArray()) _remoteHash.Remove(key);
        foreach (var q in _peers)
            if (q is not null) (q.Settled, q.Heard) = (false, q.Told == _lost ? q.Heard : 0);
        Span<byte> packet = stackalloc byte[6];
        Header(packet, PacketType.Out);
        for (int n = 0; n < 3; n++) _link.Send(peer, packet);
    }

    /// <summary>Tell the others about the lost machines, and settle once they have all told the same.</summary>
    private void AgreeOnLost()
    {
        int players = _lost & (1 << Players) - 1;
        bool all = true;
        foreach (var p in _peers)
            if (p is { Left: false, Finished: false }) all &= p.Told == _lost && (p.Heard & players) == players;
        if (all && _settled != _lost)
        {
            for (int i = 0; i < Players; i++)
                if (((_lost & ~_settled) >> i & 1) != 0) Settle(i);
            _settled = _lost;
        }
        for (int i = 0; i < _peers.Length; i++)
            if (_peers[i] is { Left: false } p && (p.Answer || (!p.Finished && !(p.Settled && _settled == _lost))))
            {
                p.Answer = false;
                SendLost(i, players);
            }
    }

    private void Settle(int player)
    {
        int end = _end[player] = _last[player];
        _last[player] = Always;
        for (int f = end + 1; f < Frame; f++)
            if (_used[player][f % Ring] != default) { _firstWrong = Math.Min(_firstWrong, f); break; }
    }

    // Lost: +6 lost machines, +7 flags (1 = agreed on, 2 = knows that the receiver has agreed), +8 player (0xFF = only watchers are lost), +9 s32 last frame, +13 u8
    // count, then the inputs up to it

    private void SendLost(int to, int players)
    {
        Span<byte> p = stackalloc byte[14 + MaxRun * NetInput.Size];
        Header(p, PacketType.Lost);
        p[6] = (byte)_lost;
        p[7] = (byte)((_settled == _lost ? 1 : 0) | (_peers[to]!.Settled ? 2 : 0));
        p[8] = 0xFF;
        if (players == 0) _link.Send(to, p[..14]);
        for (int i = 0; i < Players; i++)
        {
            if ((players >> i & 1) == 0) continue;
            int last = Math.Min(_last[i], _end[i]), count = Math.Min(last + 1, MaxRun);
            p[8] = (byte)i;
            BinaryPrimitives.WriteInt32LittleEndian(p[9..], last);
            p[13] = (byte)count;
            for (int k = 0; k < count; k++) _real[i][(last - count + 1 + k) % Ring].Write(p[(14 + k * NetInput.Size)..]);
            _link.Send(to, p[..(14 + count * NetInput.Size)]);
        }
    }

    private void ReadLost(Peer peer, ReadOnlySpan<byte> p)
    {
        int lost = p[6] & (1 << _peers.Length) - 1 & ~(1 << Self);
        if ((lost & peer.Told) != peer.Told) return;                                  // late: it has named more since
        for (int i = 0; i < _peers.Length; i++) if ((lost >> i & 1) != 0) GiveUp(i);
        if (peer.Told != lost) (peer.Told, peer.Heard) = (lost, 0);
        peer.Settled = (p[7] & 1) != 0 && lost == _lost;
        peer.Answer |= (p[7] & 2) == 0;
        int player = p[8], last = BinaryPrimitives.ReadInt32LittleEndian(p[9..]);
        if (player >= Players || (lost >> player & 1) == 0) return;
        peer.Heard |= 1 << player;
        if (_end[player] != int.MaxValue) return;
        for (int k = 0; k < p[13]; k++) TakeInput(player, last - p[13] + 1 + k, NetInput.Read(p[(14 + k * NetInput.Size)..]));
    }

    /// <summary>A frame could not run for want of input.</summary>
    private void Stall()
    {
        _stall++;
        if (!_o.PlayOnWithoutLost)
        {
            if (_stall > _o.StallLimit) Fail(RollbackError.Stalled, SlowestPlayer());
        }
        else if (_stall > _o.GiveUpLimit)
        {
            _stall = 0;
            for (int i = 0; i < _peers.Length; i++)
                if (_peers[i] is { Left: false, Finished: false } p && (_lost != _settled ? p.Told != _lost : i == SlowestPlayer())) GiveUp(i);
        }
    }

    // ---- running ----

    private bool Blocked()
    {
        int unknown = Frame - Confirmed;                                              // the frame about to run needs 0 to be fully known
        return Watching ? unknown > 0 : Frame - OthersConfirmed() > _o.MaxPrediction;
    }

    private int OthersConfirmed()
    {
        int c = int.MaxValue;
        for (int i = 0; i < Players; i++) if (i != Self) c = Math.Min(c, _last[i]);
        return c;
    }

    private int SlowestPlayer()
    {
        int s = -1;
        for (int i = 0; i < Players; i++) if (i != Self && (s < 0 || _last[i] < _last[s])) s = i;
        return s;
    }

    /// <summary>Machines that run ahead make the others roll back further. Half of the difference between the two views
    /// of the lead is the real lead (the travel time cancels out); wait one frame now and then until it is gone.</summary>
    private bool TooFarAhead()
    {
        if (_tick % 4 != 0) return false;
        for (int i = 0; i < Players; i++)
            if (_peers[i] is { Left: false, Finished: false } p && (Frame - p.Frame - p.Advantage) / 2 >= 1) return true;
        return false;
    }

    private void RunFrame(bool replay)
    {
        int f = Frame;
        bool predicted = false;
        for (int i = 0; i < Players; i++)
        {
            bool known = f <= _last[i];
            predicted |= !known;
            _frameInputs[i] = known ? f > _end[i] ? default : _real[i][f % Ring] : Predict(i);
            _used[i][f % Ring] = _frameInputs[i];
        }
        // a frame that runs on real inputs is never undone, so its state is not needed
        if (predicted && !_saved.Contains(f) && (!replay || NothingSavedSinceConfirmed(f)))
        {
            _sim.SaveState(f);
            _saved.Add(f);
        }
        _sim.Step(f, _frameInputs, replay);
        Frame = f + 1;
        _hash[Frame % Ring] = _sim.Checksum();
        DropOldStates();
    }

    /// <summary>During a replay one state is enough: the first frame that may still turn out wrong. Later ones can be
    /// reached from it.</summary>
    private bool NothingSavedSinceConfirmed(int f) => _saved.Count == 0 || _saved.Max <= Confirmed || f == Confirmed + 1;

    private NetInput Predict(int player) => _last[player] < 0 ? default : _real[player][_last[player] % Ring];

    private void Rollback()
    {
        int target = Frame, from = -1;
        foreach (int s in _saved) if (s <= _firstWrong) from = s;
        if (from < 0) throw new InvalidOperationException($"no saved state at or before frame {_firstWrong}");
        _sim.LoadState(from);
        _saved.RemoveWhere(s => { if (s <= from) return false; _sim.DropState(s); return true; });
        Frame = from;
        Rollbacks++;
        // the corrected inputs can end the battle earlier than the wrong ones did
        while (Frame < target && !_sim.Finished)
        {
            RunFrame(replay: true);
            ReplayedFrames++;
        }
    }

    private void DropOldStates()
    {
        // keep the newest state at or before the first frame that can still be wrong
        int need = Confirmed + 1, keep = -1;
        foreach (int s in _saved) if (s <= need) keep = s;
        if (keep < 0) return;
        if (Confirmed >= Frame - 1) keep = int.MaxValue;                              // everything run so far is final
        _saved.RemoveWhere(s => { if (s >= keep) return false; _sim.DropState(s); return true; });
    }

    /// <summary>The end is only real once the frames before it ran on real inputs. Then stay until every other machine has
    /// all the inputs it needs to reach the same end.</summary>
    private void Finish()
    {
        if (Confirmed < Frame - 1)
        {
            Stall();
            return;
        }
        _stall = 0;
        bool all = true;
        foreach (var p in _peers)
            if (p is { Left: false, Finished: false } && (Watching || _o.PlayOnWithoutLost || p.AckedByPeer < Frame - 1)) all = false;
        if (all && ++_lingering > 8 || ++_endTicks > _o.LostLimit) Finished = true; // the last packets can be lost: send a few more
    }

    // ---- checks ----

    private bool TryStart()
    {
        bool ready = true;
        foreach (var p in _peers) ready &= p is null || p.Ready || p.Left;
        if (ready)
        {
            Running = true;
            return true;
        }
        if (++_startTicks > _o.StartLimit)
        {
            Fail(RollbackError.NoStart, Array.FindIndex(_peers, p => p is { Ready: false, Left: false }));
            return false;
        }
        Span<byte> sync = stackalloc byte[6];
        Header(sync, PacketType.Sync);
        if ((_startTicks & 3) == 1)
            for (int i = 0; i < _peers.Length; i++)
                if (_peers[i] is { Left: false }) _link.Send(i, sync);
        return false;
    }

    private void CheckSilence()
    {
        if (_sim.Finished && Confirmed >= Frame - 1) return;                          // nothing more is needed from anyone
        for (int i = 0; i < _peers.Length; i++)
        {
            if (_peers[i] is not { } p || p.Finished || _o.PlayOnWithoutLost) continue;       // there the group says who is lost
            if (p.Left) { if (i < Players) Fail(RollbackError.PeerLeft, i); continue; }
            if (++p.Silent <= _o.LostLimit) continue;
            if (i < Players) Fail(RollbackError.PeerLost, i);
            else p.Left = true;                                                       // a watcher that disappears stops nobody
        }
    }

    private void CompareChecksums()
    {
        if (_remoteHash.Count == 0) return;
        int final = Math.Min(Confirmed + 1, Frame);                                   // the state before this frame is final
        foreach (var (key, theirs) in _remoteHash.ToArray())
        {
            int frame = key >> 3;
            if (frame > final) continue;
            _remoteHash.Remove(key);
            if (frame <= Frame - Ring) continue;
            _checked = Math.Max(_checked, frame);
            if (_hash[frame % Ring] != theirs) { Fail(RollbackError.Desync, key & 7); return; }
        }
    }

    /// <summary>The last frame whose state another machine confirmed to be the same, or -1.</summary>
    public int LastCheckedFrame => _checked;

    private void Fail(RollbackError e, int peer)
    {
        if (Error != RollbackError.None) return;
        Error = e;
        ErrorPeer = peer;
        if (e is not RollbackError.PeerLeft) Leave();
    }

    // ---- packets ----
    // +0 magic, +1 type, +2 u32 session id
    // Input: +6 s32 frame, +10 s8 lead over the receiver, +11 flags (1 = finished), +12 s32 last input frame received from
    // the receiver, +16 s32 checksum frame (-1 = none), +20 u64 checksum, +28 s32 first input frame, +32 u8 count, then
    // count × NetInput

    private void Header(Span<byte> p, PacketType type)
    {
        p[0] = Magic;
        p[1] = (byte)type;
        BinaryPrimitives.WriteUInt32LittleEndian(p[2..], _id);
    }

    private void SendInputs()
    {
        Span<byte> p = stackalloc byte[33 + MaxRun * NetInput.Size];
        Header(p, PacketType.Input);
        BinaryPrimitives.WriteInt32LittleEndian(p[6..], Frame);
        int hashFrame = Math.Min(Confirmed + 1, Frame);
        hashFrame -= hashFrame % _o.ChecksumInterval;
        if (hashFrame == 0 || hashFrame <= Frame - Ring) hashFrame = -1;
        BinaryPrimitives.WriteInt32LittleEndian(p[16..], hashFrame);
        BinaryPrimitives.WriteUInt64LittleEndian(p[20..], hashFrame < 0 ? 0 : _hash[hashFrame % Ring]);
        p[11] = (byte)(_sim.Finished && Confirmed >= Frame - 1 ? 1 : 0);
        for (int i = 0; i < _peers.Length; i++)
        {
            if (_peers[i] is not { Left: false } peer) continue;
            p[10] = (byte)(sbyte)Math.Clamp(Frame - peer.Frame, -127, 127);
            BinaryPrimitives.WriteInt32LittleEndian(p[12..], i < Players ? _last[i] : -1);
            int first = peer.AckedByPeer + 1, count = 0;
            if (!Watching)
            {
                count = Math.Clamp(_last[Self] - first + 1, 0, MaxRun);
                for (int k = 0; k < count; k++) _real[Self][(first + k) % Ring].Write(p[(33 + k * NetInput.Size)..]);
            }
            BinaryPrimitives.WriteInt32LittleEndian(p[28..], first);
            p[32] = (byte)count;
            _link.Send(i, p[..(33 + count * NetInput.Size)]);
        }
    }

    private void Receive()
    {
        while (_link.TryReceive(out int from, out var p))
        {
            if ((uint)from >= (uint)_peers.Length || _peers[from] is not { } peer) continue;
            if (p.Length < 6 || p[0] != Magic || BinaryPrimitives.ReadUInt32LittleEndian(p[2..]) != _id) continue;
            if (peer.Left && _o.PlayOnWithoutLost) continue;                          // what the others were told must stay true
            switch ((PacketType)p[1])
            {
                case PacketType.Sync:
                    peer.Ready = true;
                    peer.Silent = 0;
                    if (Running) AnswerSync(from);
                    break;
                case PacketType.Leave:
                    if (_o.PlayOnWithoutLost) Lose(from);
                    else peer.Left = true;
                    break;
                case PacketType.Out when _o.PlayOnWithoutLost && !peer.Finished:       // the others go on without this machine, and it without them
                    for (int i = 0; i < _peers.Length; i++) if (_peers[i] is not null) GiveUp(i);
                    break;
                case PacketType.Lost when _o.PlayOnWithoutLost && p.Length >= 14 && p[13] <= MaxRun && p.Length >= 14 + p[13] * NetInput.Size:
                    peer.Silent = 0;
                    ReadLost(peer, p);
                    break;
                case PacketType.Input when p.Length >= 33 && p.Length >= 33 + p[32] * NetInput.Size && p[32] <= MaxRun:
                    peer.Ready = true;
                    peer.Silent = 0;
                    ReadInputs(from, peer, p);
                    break;
            }
        }
    }

    /// <summary>A machine that still waits for the start needs a packet from us even if we are past it.</summary>
    private void AnswerSync(int to)
    {
        Span<byte> sync = stackalloc byte[6];
        Header(sync, PacketType.Sync);
        _link.Send(to, sync);
    }

    private void ReadInputs(int from, Peer peer, ReadOnlySpan<byte> p)
    {
        int frame = BinaryPrimitives.ReadInt32LittleEndian(p[6..]);
        if (frame >= peer.Frame)                                                      // an older packet arriving late says nothing new
        {
            peer.Frame = frame;
            peer.Advantage = (sbyte)p[10];
        }
        peer.Finished |= (p[11] & 1) != 0;
        int ack = BinaryPrimitives.ReadInt32LittleEndian(p[12..]);
        if (!Watching && ack <= _last[Self]) peer.AckedByPeer = Math.Max(peer.AckedByPeer, ack);
        int hashFrame = BinaryPrimitives.ReadInt32LittleEndian(p[16..]);
        if (hashFrame > _checked && hashFrame < Frame + Ring && from < 8)
            _remoteHash[hashFrame << 3 | from] = BinaryPrimitives.ReadUInt64LittleEndian(p[20..]);
        if (from >= Players) return;
        int first = BinaryPrimitives.ReadInt32LittleEndian(p[28..]);
        for (int k = 0; k < p[32]; k++) TakeInput(from, first + k, NetInput.Read(p[(33 + k * NetInput.Size)..]));
    }

    private void TakeInput(int player, int f, NetInput input)
    {
        if (f != _last[player] + 1 || f >= Frame + Ring / 2) return;                  // known already, a gap, or it would overwrite history still in use
        _real[player][f % Ring] = input;
        _last[player] = f;
        if (f < Frame && _used[player][f % Ring] != input) _firstWrong = Math.Min(_firstWrong, f);
    }
}
