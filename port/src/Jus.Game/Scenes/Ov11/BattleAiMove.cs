using System.Buffers.Binary;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov11;

/// <summary>A navigation node of one move object (0x48 bytes from the nav pool +0x18): +8 + 8·t the link lists by
/// move type t (entries of 0xC bytes {next, prev, node}), +0x40 the floor, +0x44 the score, +0x46 search flags
/// (bit 0 / 1 candidate, 2 dead end, 3 on the path).</summary>
public sealed class AiMoveNode(AiNavFloor floor)
{
    public AiNavFloor Floor { get; } = floor;
    public List<AiMoveNode>[] Links { get; } = [[], [], [], [], [], [], []];
    public short Score;
    public byte Flags46;
}

/// <summary>
/// BattleAIMove (BattleAI_Move.cpp, 400 bytes), one per AI koma record (record [2]); BattleAIMove_Create 0x0217693C
/// and its task FUN_02177444 (priority 0x93000, created asleep; FUN_02175AA4 / FUN_02173270 wake it for the current
/// koma in mode 1).
///
/// <para>The move file <c>chr/ai/move/&lt;stage&gt;/&lt;f|n|s&gt;_&lt;h|m|l&gt;.bin</c> (FUN_02177060; "AIMV"):
/// +4 + 4·t (t &lt; 7) offsets of the 0x28-byte move-type records copied to +0x14 + 0x28·t; +0x20 + 4·n the offset of
/// node n's block: 8 bytes, then 7 rows (by move type) of 16 s8 floor-record ids (−1 ends a row). Node n is the n-th
/// standable floor record. Type record fields read: +0 max horizontal gap and +4 max rise (link rebuild, types 2..6),
/// +8 / +0xC jump-hold frames (move modes 4..6: type 2 +8/+0xC, type 3 +0xC, type 4 +8).</para>
///
/// <para>Fields: +0 the path (head = the character's floor node), +8 the nodes, +0x12C/+0x130 target position,
/// +0x134 target floor box, +0x144 target record, +0x146 its kind, +0x148/+0x14C the walk point, +0x150 the box of
/// the floor being moved to, +0x160 its record, +0x162 its kind, +0x16C/+0x17C/+0x17E the floor being left,
/// +0x180 flags (1 jumping, 2 move types 5/6 allowed (chara +0x128 bit 1, FUN_02173C54), 4 stopped, 0x10 ignore
/// obstacles in FUN_02176D64, 0x20 moving, 0x40 time limit, 0x80 no path), +0x184 time limit, +0x188 counter,
/// +0x18A the link type being taken, +0x18B the mode (table 0x02181864), +0x18C the jump step, +0x18F the dash step.</para>
///
/// <para><b>FUN_02178B70</b> (mode 7) waits for the d-pad direction: it yields the task (DAT_020A0E18 =
/// FUN_02049188 while the task list runs, see FUN_020345D4 / FUN_02034500) until the pad's current latched word
/// (ring slot +0x18 + 4·[+0x70]) has the bit or none of the last 16 latched words (+0x12C) has it. A yielded task keeps
/// its context (FUN_02027D84) and is resumed at its place in later frames (FUN_02027D44), whether or not it was put to
/// sleep meanwhile; it then continues the rest of the mode and of FUN_02177444. The port keeps that as
/// <see cref="WaitMask"/>: nothing outside the AI's task order is needed from the caller.</para>
/// </summary>
public sealed class BattleAiMove
{
    private readonly IBattleAiWorld _w;
    private readonly BattleAi _ai;
    private readonly BattleAiPlayer _o;
    private readonly BattleAiNav _nav;
    private readonly Mt19937 _rng;
    private readonly int[] _p = new int[7 * 0x28 / 4];          // +0x14 .. +0x12B

    public List<AiMoveNode> Nodes { get; } = [];             // +0x08
    public List<AiMoveNode> Path { get; } = [];              // +0x00 (index 0 = head)
    public bool Awake;                                       // the task's sleep state
    public int TargetX, TargetY;                             // +0x12C / +0x130
    public readonly int[] TargetBox = new int[4];            // +0x134
    public short TargetRec;                                  // +0x144
    public sbyte TargetKind;                                 // +0x146
    public int WalkX, WalkY;                                 // +0x148 / +0x14C
    public readonly int[] ToBox = new int[4];                // +0x150
    public short ToRec;                                      // +0x160
    public sbyte ToKind;                                     // +0x162
    public readonly int[] FromBox = new int[4];              // +0x16C
    public short FromRec;                                    // +0x17C
    public sbyte FromKind;                                   // +0x17E
    public uint Flags;                                       // +0x180
    public int Timer;                                        // +0x184
    public ushort Count;                                     // +0x188
    public sbyte LinkType;                                   // +0x18A
    public sbyte Mode;                                       // +0x18B
    public byte Step;                                        // +0x18C
    public byte DashStep;                                    // +0x18F
    /// <summary>The direction FUN_02178B70 is waiting for (0 = not suspended).</summary>
    public uint WaitMask { get; private set; }

    /// <summary>The move-type record value at an original offset (+0x14 .. +0x12B).</summary>
    public int Param(int offset) => _p[(offset - 0x14) / 4];

    /// <summary>BattleAIMove_Create 0x0217693C (after the file is loaded: <paramref name="file"/> = FUN_02033410's data,
    /// see <see cref="FilePath"/>). A missing file gives a move without nodes (the original would read through a null
    /// data pointer).</summary>
    public BattleAiMove(IBattleAiWorld world, BattleAi ai, BattleAiPlayer owner, BattleAiNav nav, Mt19937 rng, byte[]? file)
    {
        _w = world;
        _ai = ai;
        _o = owner;
        _nav = nav;
        _rng = rng;
        if (file is null) return;
        for (int t = 0; t < 7; t++)
        {
            int off = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4 + t * 4));
            for (int k = 0; k < 10; k++)
                _p[t * 10 + k] = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(off + k * 4));
        }
        foreach (var f in nav.Floors)
            if (f.Record >= 0) Nodes.Add(new AiMoveNode(f));
        for (int n = 0; n < Nodes.Count; n++)
        {
            int blk = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(0x20 + n * 4));
            for (int r = 0; r < 7; r++)
                for (int k = 0; k < 0x10; k++)
                {
                    int id = (sbyte)file[blk + r * 0x10 + k + 8];
                    if (id < 0) break;
                    var target = Nodes.Find(x => x.Floor.Record == id);
                    if (target is not null) Nodes[n].Links[r].Add(target);
                }
        }
    }

    /// <summary>FUN_02177060(stage, s10, s11 % 8): "chr/ai/move/" + stage name (0x02092D08) + "/" + letter
    /// 0x02181858[0x021811C8[s10]] + "_" + letter 0x0218184C[0x021811D0[s11]] + ".bin". The tables come from
    /// <paramref name="t"/>; null when the letter strings are not exported.</summary>
    public static string? FilePath(BattleAiTables t, string stage, int s10, int s11)
    {
        if ((uint)s10 > 7 || (uint)s11 > 7) return null;                 // outside the 8-entry tables
        var a = t.MoveLetterA((byte)t.U8(BattleAiTables.MoveSpeedClass + (uint)s10));
        var b = t.MoveLetterB((byte)t.U8(BattleAiTables.MoveHeightClass + (uint)s11));
        return a is null || b is null ? null : $"chr/ai/move/{stage}/{a}_{b}.bin";
    }

    private int P => _o.Index;
    private bool Grounded => (_o.FlagsD4 & 2) != 0;                 // FUN_02178224

    /// <summary>FUN_02178F40.</summary>
    public void Stop()
    {
        Mode = 0;
        Flags = (Flags & ~0x20u) | 4;
    }

    /// <summary>FUN_02176D14 (a suspended FUN_02178B70 is not cancelled).</summary>
    public void Reset()
    {
        Count = 0;
        Mode = 0;
        _o.Pad.Held = 0;
    }

    /// <summary>FUN_02177010: turn towards a point (mode 8).</summary>
    public void MoveToPoint(int x, int y)
    {
        _o.Pad.Held = 0;
        TargetX = x;
        TargetY = y;
        Mode = 8;
        Count = 0;
    }

    /// <summary>FUN_02176D64(move, pos, record): set the target. Returns 0 (set, or already heading there), 2 (pit
    /// below), 3 (floor kind not standable), 4 (point not clear).</summary>
    public int SetTarget(int x, int y, int record)
    {
        if (Math.Abs(x - TargetX) >> 8 < 6 && Math.Abs(y - TargetY) >> 8 < 6 && Mode != 0) return 0;
        int cx = _w.PosX(P) >> 8, cy = _w.PosY(P) >> 8;
        int tx = x >> 8, ty = y >> 8;
        bool moved = false;
        foreach (var b in _nav.Obstacles)
        {
            if (b.X0 < tx && tx < b.X1 && b.Y0 < ty && ty < b.Y1)
            {
                if ((Flags & 0x10) != 0) continue;
                if (b.X0 > cx) { tx = b.X0 - 8; moved = true; }
                if (b.X1 < cx) { moved = true; tx = b.X1 + 8; }
            }
            else if (b.Y0 <= cy && cy <= b.Y1 && b.Y0 <= ty && ty <= b.Y1)
            {
                if (tx < cx) { if (tx < b.X0) { moved = true; tx = b.X1 + 8; } }
                else if (b.X1 < cx) { moved = true; tx = b.X0 - 8; }
            }
        }
        if (moved) { x = tx << 8; y = ty << 8; record = -1; }
        if (_w.NavPitBelow(x, y - 0x200)) return 2;                   // FUN_02083B4C
        if (record < 0) record = _w.NavRecordAt(x, y);                // FUN_020837B0
        // (record −1 makes the original read the bytes before the floor table; the port answers "not standable")
        var f = _nav.Floor(record);
        if (f is null || !_w.FloorKindUsable(f.Kind)) return 3;
        if (!_w.NavPointClear(x, y)) return 4;                        // FUN_020836B4
        if (x < f.X + 0x400) x = f.X + 0x400;
        if (x > f.X + f.W - 0x400) x = f.X + f.W - 0x400;
        if (Mode == 0)
        {
            Mode = 1;
            if ((Flags & 0x40) == 0) { Timer = 0xF0; Flags |= 0x40; }
        }
        TargetX = x;
        TargetY = y;
        TargetRec = (short)record;
        TargetKind = f.Kind;
        TargetBox[0] = f.X; TargetBox[1] = f.Y; TargetBox[2] = f.W; TargetBox[3] = f.H;
        ToRec = -1;
        FromRec = ToRec;
        Flags = (Flags & ~0x84u) | 0x20;
        return 0;
    }

    // ---------------------------------------------------------------- task FUN_02177444

    /// <summary>The move task, run at priority 0x93000 while <see cref="Awake"/> (or while suspended in FUN_02178B70).</summary>
    public void Task()
    {
        if (WaitMask != 0)
        {
            if (!WaitDone(WaitMask)) return;
            _o.Pad.Held |= WaitMask;                                    // the rest of mode 7
            WaitMask = 0;
            AfterMode();
            return;
        }
        if (!Awake) return;
        if ((_o.FlagsD4 & 1) == 0) return;
        if (_o.State!.Disabled(10)) return;
        if ((_ai.LastFrame & 0xF) == P * 4) RebuildLinks();
        bool stopped = false;
        if ((Flags & 0x20) != 0)
        {
            bool bad = TargetRec >= 0 && _nav.Floor(TargetRec) is { Active: false };
            if (ToRec < 0)
            {
                if (FromRec >= 0 && _nav.Floor(FromRec) is { Active: false }) bad = true;
            }
            else if (_nav.Floor(ToRec) is { Active: false }) bad = true;
            if (bad) { Stop(); stopped = true; }
        }
        if (stopped) return;
        if (!_o.State.Disabled(10) && !Grounded && (Flags & 0x20) != 0)
        {
            int x = _w.PosX(P);
            if (ToBox[0] < x && x < ToBox[0] + ToBox[2]) _o.Pad.Held &= ~0xCu;
            else if (_w.State(P) != 0x10)
            {
                _o.Pad.Held &= ~0xCu;
                uint c78 = _w.Col78(P);
                if (x < ToBox[0] && (c78 & 8) == 0) _o.Pad.Held |= 4;
                if (ToBox[0] + ToBox[2] < x && (c78 & 4) == 0) _o.Pad.Held |= 8;
            }
        }
        int px = _w.PosX(P), py = _w.PosY(P);
        foreach (var n in Nodes)
        {
            n.Score = 0;
            var f = n.Floor;
            if (!f.Active) { n.Score -= 100; continue; }
            int dx = px < f.X ? f.X - px : f.X + f.W < px ? px - (f.X + f.W) : 0;
            int dy = py < f.Y ? f.Y - py : f.Y + f.H < py ? py - (f.Y + f.H) : 0;
            int d = Math.Min((dx + dy) >> 8, 0x400);
            n.Score += (short)((uint)((0x400 - d) * 0x1900) >> 16);
            if (f.Kind == 0xC) n.Score = (short)((uint)(n.Score * 0xCC) >> 8);
        }
        switch (Mode)                                                    // table 0x02181864
        {
            case 1: Plan(); break;                                       // 0x02177C60
            case 2: Choose(); break;                                     // 0x02178250
            case 3: Drop(); break;                                       // 0x02178760
            case 4: case 5: case 6: Jump(); break;                       // 0x021788C8
            case 7: Walk(); break;                                       // 0x02178BD0
            case 8: Turn(); break;                                       // 0x02178DE0
            default: break;                                              // 0: 0x02178F18
        }
        if (WaitMask != 0) return;                                       // suspended in FUN_02178B70
        AfterMode();
    }

    /// <summary>The part of FUN_02177444 after the mode call: obstacle avoidance and the time limit.</summary>
    private void AfterMode()
    {
        if (!_o.State!.Disabled(10) && _w.AiBodyBox(P) is { } box)      // FUN_020839A8
        {
            int best = 0x7FFF;
            int x = (short)((uint)_w.PosX(P) >> 8), y = (short)((uint)_w.PosY(P) >> 8);
            foreach (var b in _nav.Obstacles)
            {
                if (Math.Abs(x - b.CX) > b.HW + (short)(box.HalfWidth + 0x10)) continue;
                if (Math.Abs(y - b.CY) > b.HH + (short)(box.HalfHeight + 0x10)) continue;
                int d = (short)(b.CX - x);
                if (Math.Abs(d) < Math.Abs(best)) best = d;
            }
            if (best != 0x7FFF)
            {
                _o.Pad.Held &= ~0xCu;
                if (best == 0) _o.Pad.Pulse |= (_rng.Next() & 1) == 0 ? 4u : 8u;
                else _o.Pad.Pulse |= best < 1 ? 4u : 8u;
            }
        }
        if ((Flags & 0x40) != 0 && --Timer < 0)
        {
            Timer = 0;
            Flags &= ~0x40u;
            _o.Avoid = (sbyte)_o.Action;
            _o.Action = 1;
            Mode = 0;
            Flags &= ~0x20u;
        }
    }

    /// <summary>The link rebuild at the top of FUN_02177444 (every 16 frames, player p at frame 4p): links to and from
    /// moving floors (kind 0xC) are recomputed from the floor boxes and the type records' gap/rise limits.</summary>
    private void RebuildLinks()
    {
        foreach (var a in Nodes)
        {
            var fa = a.Floor;
            bool movingA = fa.Kind == 0xC;
            foreach (var row in a.Links)
                if (movingA) row.Clear();
                else row.RemoveAll(n => n.Floor.Kind == 0xC);
            foreach (var b in Nodes)
            {
                if (a == b) continue;
                var fb = b.Floor;
                if (!movingA && fb.Kind != 0xC) continue;
                int gap = 0;
                bool overlap = false, found = false;
                int aRight = fa.X + fa.W, bRight = fb.X + fb.W;
                if ((fb.X < fa.X && fa.X < bRight) || (fb.X < aRight && aRight < bRight)) overlap = true;
                else if (bRight < fa.X) gap = fa.X - bRight;
                else gap = fb.X - aRight;
                if (fb.Y < fa.Y)
                {
                    for (int t = 2; t < 7; t++)
                    {
                        if (Param(0x14 + t * 0x28 + 4) < fb.Y - fa.Y)
                        {
                            if (overlap) found = true;
                            else if (gap < Param(0x14 + t * 0x28)) found = true;
                        }
                        if (found) { a.Links[t].Add(b); break; }
                    }
                }
                else if (overlap || gap < 0x101)
                    a.Links[fa.Y == fb.Y ? 0 : 1].Add(b);
            }
        }
    }

    /// <summary>FUN_02178B70's condition.</summary>
    private bool WaitDone(uint mask) => (mask & _o.Pad.Current) != 0 || (mask & _o.Pad.RecentOr) == 0;

    // ---------------------------------------------------------------- mode 1: 0x02177C60 (plan the path)

    private readonly AiMoveNode?[] _scratch = new AiMoveNode?[0x180];   // 0x02183A3C + 0x27B7C: 16 × 24 {node, score}
    private readonly short[] _scratchScore = new short[0x180];

    private void Plan()
    {
        if (_o.State!.Disabled(10)) { Stop(); return; }
        Flags &= ~1u;
        if (P != (_ai.LastFrame & 7) || !Grounded || _w.State(P) == 0x17) return;
        int cur = -1;
        bool none = true;
        for (int i = 0; i < 2; i++)
        {
            cur = _w.CharaFloorRecord(P, i);                              // col +0x90 + 2i
            if (cur >= 0) { none = false; break; }
        }
        if (!none)
        {
            if (cur == TargetRec)
            {
                ToRec = -1;
                WalkX = TargetX; WalkY = TargetY;
                var tf = _nav.Floor(cur)!;
                FromBox[0] = tf.X; FromBox[1] = tf.Y; FromBox[2] = tf.W; FromBox[3] = tf.H;
                FromKind = tf.Kind;
                FromRec = (short)cur;
                Mode = 7;
                return;
            }
            Path.Clear();
            AiMoveNode? start = null;
            foreach (var n in Nodes)
            {
                n.Flags46 &= 0xF0;
                if (TargetRec == n.Floor.Record) start = n;
            }
            if (start is null || !start.Floor.Active) { Stop(); return; }
            Search(start, cur);
            if ((Flags & 4) != 0) { Path.Clear(); return; }
        }
        // Native enters mode 2 even when both floor slots are empty. There is no valid
        // route to execute in that case; retain planning until contact is restored.
        if (none) return;
        ToRec = -1;
        Mode = 2;
    }

    private void Search(AiMoveNode start, int cur)
    {
        Path.Insert(0, start);
        start.Flags46 |= 8;
        Array.Clear(_scratch);
        Array.Clear(_scratchScore);
        int level = 0;
        do
        {
            AiMoveNode? best = null;
            short bestScore = -0x8000;
            int cnt = 0, rowBase = level * 0x18;
            foreach (var n in Nodes)
            {
                if (!n.Floor.Active || (n.Flags46 & 0xF) != 0) continue;
                bool block = ((1 << (byte)n.Floor.Kind) & 3) != 0 && (n.Floor.Flags & 6) == 6;
                for (int t = 0; t < 7; t++)
                {
                    if (t == 1 && block) continue;
                    if ((Flags & 2) == 0 && t > 4) break;
                    foreach (var l in n.Links[t])
                    {
                        if ((t < 2 || !block) && l.Floor.Active && l.Floor.Record == start.Floor.Record)
                        {
                            if (bestScore < n.Score) { best = n; bestScore = n.Score; }
                            n.Flags46 |= 2;
                            if (cnt < 0x18) { _scratch[rowBase + cnt] = n; _scratchScore[rowBase + cnt] = n.Score; }
                            cnt++;
                        }
                    }
                }
            }
            if (best is null)
            {
                foreach (var n in Nodes) n.Flags46 &= 0xFD;
                start.Flags46 |= 4;
                do
                {
                    if (--level < 0) { best = null; goto Done; }
                    short s = -0x8000;
                    rowBase = level * 0x18;
                    for (int i = 0; i < 0x18 && _scratch[rowBase + i] is { } c; i++)
                        if ((c.Flags46 & 4) == 0 && s < _scratchScore[rowBase + i]) { best = c; s = _scratchScore[rowBase + i]; }
                    if (Path.Count > 0) Path.RemoveAt(0);
                } while (best is null);
                Path.Insert(0, best);
                best.Flags46 = (byte)((best.Flags46 & 0xFE) | 8);
            }
            else
            {
                foreach (var n in Nodes)
                    if ((n.Flags46 & 2) != 0) n.Flags46 = (byte)((n.Flags46 & 0xFD) | 1);
                Path.Insert(0, best);
                best.Flags46 = (byte)((best.Flags46 & 0xFE) | 8);
            }
        Done:
            if (best is null || best.Floor.Record == cur)
            {
                if (best is null) { Flags |= 0x80; Stop(); }
                return;
            }
            level++;
            start = best;
        } while (level < 0x10);
        Stop();
    }

    // ---------------------------------------------------------------- mode 2: 0x02178250 (take the next link)

    private void Choose()
    {
        if (Path.Count == 0) return;
        var head = Path[0];
        if (Path.Count < 2) { Stop(); return; }
        var next = Path[1];
        if (_w.Chara1EC(P) != 0) return;
        int t = 0;
        for (; t < 7; t++)
            if (head.Links[t].Contains(next)) break;
        if (t == 7) { Path.Clear(); Mode = 1; return; }
        LinkType = (sbyte)t;
        Count = 0;
        Step = 0;
        var to = next.Floor;
        var from = head.Floor;
        ToRec = to.Record; ToKind = to.Kind;
        ToBox[0] = to.X; ToBox[1] = to.Y; ToBox[2] = to.W; ToBox[3] = to.H;
        FromRec = from.Record; FromKind = from.Kind;
        FromBox[0] = from.X; FromBox[1] = from.Y; FromBox[2] = from.W; FromBox[3] = from.H;
        int toX = ToBox[0], toR = toX + ToBox[2], fX = FromBox[0], fR = fX + FromBox[2];
        int x = _w.PosX(P), y = _w.PosY(P);
        var fromF = _nav.Floor(FromRec)!;
        bool overlap = (toX <= fX && fX <= toR) || (toX <= fR && fR <= toR) || (fX <= toX && toX <= fR) || (fX <= toR && toR <= fR);
        if (overlap)
        {
            int lo = Math.Max(fX, toX), hi = Math.Min(fR, toR);
            if (x < lo - 0x400 || x > hi + 0x400)
            {
                WalkY = y;
                WalkX = x < lo ? lo : hi;
                Mode = 7;
                return;
            }
            if (LinkType == 1)
            {
                if ((byte)(FromKind - 1) > 1) { Mode = 3; return; }
                WalkY = y;
                uint ff = fromF.Flags & 0xFFFFF;
                if ((ff & 2) != 0) WalkX = fR + 0x1000;
                else if ((ff & 4) != 0) WalkX = fX - 0x1000;
                else WalkX = x - fX > fR - x ? fR + 0x1000 : fX - 0x1000;
                Mode = 7;
                return;
            }
            if ((byte)(ToKind - 1) > 1)
            {
                if (!_o.State!.Disabled(0xB)) Mode = 4; else Stop();
                return;
            }
            uint f5 = fromF.Flags & 0xFFFFF, f3 = _nav.Floor(ToRec)!.Flags & 0xFFFFF;
            if ((f5 & 2) == 0 && (f3 & 2) != 0 && fX >= toX)
            {
                if ((f5 & 4) == 0 && (f3 & 4) != 0 && fR <= toR)
                    WalkX = x - toX > toR - x ? toR + 0x1000 : toX - 0x1000;
                else WalkX = toR + 0x1000;
            }
            else WalkX = toX - 0x1000;
            Mode = 7;
            return;
        }
        if (LinkType == 0)
        {
            WalkY = y;
            WalkX = fX > toR ? fX - 0x1000 : fR + 0x1000;
        }
        else if (LinkType == 1 && (byte)(FromKind - 1) <= 1)
        {
            WalkY = y;
            uint ff = fromF.Flags & 0xFFFFF;
            // 02178250, disjoint-floor branch: only bit 1 forces the right edge.
            // Unlike the overlapping-floor branch, bit 2 does not force left.
            if ((ff & 2) != 0) WalkX = fR + 0x1000;
            else WalkX = x - fX > fR - x ? fR + 0x1000 : fX - 0x1000;
        }
        else WalkX = fX > toR ? fX + 0x1000 : fR - 0x1000;
        Mode = 7;
        int d = Math.Abs(x - WalkX);
        if (LinkType == 1)
        {
            if (d < 0x400) Mode = 3;
            return;
        }
        if (d >= 0x1800) return;
        if (LinkType == 0) { Mode = 1; return; }
        if (!_o.State!.Disabled(0xB)) Mode = 4; else Stop();
    }

    // ---------------------------------------------------------------- mode 3: 0x02178760 (drop through)

    private void Drop()
    {
        if (_w.Chara1EC(P) != 0) return;
        ushort c = Count;
        if (!Grounded)
        {
            if (c == 0x10) { _o.Pad.Held &= ~0x12u; Count++; return; }
            if (c == 0x11)
            {
                if (_o.State!.Try(0x21)) Count++;
                else { Count = 0; Mode = 1; }
                return;
            }
            Count = (ushort)(c + 1);
            if (c == 0x1E) { _o.Pad.Held &= ~0x12u; Count = 0; Mode = 1; return; }
            if (Count > 0x13) _o.Pad.Held |= 2;
            if (Count > 0x19) _o.Pad.Held |= 0x10;
            return;
        }
        if (c == 0) { _o.Pad.Held |= 2; Count++; return; }
        Count = (ushort)(c + 1);
        if (c < 9) return;
        _o.Pad.Held |= 0x10;
        Count = 0x10;
    }

    // ---------------------------------------------------------------- modes 4..6: 0x021788C8 (jump)

    private void Jump()
    {
        if (_w.Chara1EC(P) != 0) return;
        if (Step > 2 && Grounded)
        {
            Mode = 1;
            _o.Pad.Held &= ~0x10u;
            return;
        }
        switch (Step)
        {
            case 0:
                _o.Pad.Held = (_o.Pad.Held & ~0xCu) | 0x10;
                Flags |= 1;
                Step++;
                break;
            case 1:
                if (Count > 8)
                {
                    _o.Pad.Held &= ~0x10u;
                    Step++;
                    if (LinkType == 2) Mode = 1;
                }
                break;
            case 2:
                if (LinkType == 3 || LinkType == 5)
                {
                    if (Param(0x70) - 4 < Count) { _o.Pad.Held |= 0x10; Step++; }
                }
                else if (Param(0x6C) - 2 < Count) { _o.Pad.Held |= 0x10; Step++; }
                break;
            case 9:
                _o.Pad.Held &= ~0x10u;
                Step++;
                if ((byte)(LinkType - 3) < 2) Mode = 1;
                break;
            case 10:
                if (LinkType == 5)
                {
                    if (Param(0x98) - 4 < Count) { _o.Pad.Held |= 0x10; Step++; }
                }
                else if (Param(0xBC) - 2 < Count) { _o.Pad.Held |= 0x10; Step++; }
                break;
            case 0x11:
                _o.Pad.Held &= ~0x10u;
                Step++;
                Mode = 1;
                break;
            default:
                if (Step <= 0x10) Step++;                                // 3..8 and 0xB..0x10
                break;
        }
        Count++;
    }

    // ---------------------------------------------------------------- mode 7: 0x02178BD0 (walk to +0x148)

    private void Walk()
    {
        _o.Pad.Held &= ~0xCu;
        int x = _w.PosX(P);
        int d = x - WalkX;
        if (Math.Abs(d) < 0x180)
        {
            if (ToRec < 0) Stop(); else Mode = 1;
            return;
        }
        bool dash = false;
        if (Math.Abs(d) > 0x8000 && !_o.State!.Disabled(0xC) && _o.State.CheckC())
        {
            int r = _w.CharaDashStep(P);                                  // ov06 0x0215DA74
            if (r == 0 && DashStep == 0) { dash = true; DashStep = 1; }
        }
        uint c78 = _w.Col78(P);
        uint dir;
        if (WalkX < x)
        {
            if ((c78 & 4) != 0) WalkX = x + 0x800;
            dir = 8;
        }
        else
        {
            if ((c78 & 8) != 0) WalkX = x - 0x800;
            dir = 4;
        }
        if (dash)
        {
            byte s = DashStep;
            if (s == 1 || s == 2 || (byte)(s - 6) < 2) _o.Pad.Held |= dir;
            DashStep++;
            if (_w.CharaDashStep(P) != 0) DashStep = 0;
            return;
        }
        if (!WaitDone(dir)) { WaitMask = dir; return; }                 // FUN_02178B70
        _o.Pad.Held |= dir;
    }

    // ---------------------------------------------------------------- mode 8: 0x02178DE0 (turn towards +0x12C)

    private void Turn()
    {
        if (_w.Chara1EC(P) != 0) return;
        if (Grounded && _w.CharaDB(P) != 0) return;
        ushort c = Count;
        int d = TargetX - _w.PosX(P);
        if (c == 0)
        {
            if ((_o.FlagsD4 & 0x80) == 0)
            {
                if (d < 0 && (_o.Pad.RecentOr & 8) == 0) { _o.Pad.Held |= 8; Count++; }
                if (d >= 0) { Count = 0; Mode = 0; }
            }
            else
            {
                if (d > 0 && (_o.Pad.RecentOr & 4) == 0) { _o.Pad.Held |= 4; Count++; }
                if (d < 1) { Count = 0; Mode = 0; }
            }
            return;
        }
        Count = (ushort)(c + 1);
        if (c < 2) return;
        _o.Pad.Held &= ~0xCu;
        Count = 0;
        Mode = 0;
    }
}
