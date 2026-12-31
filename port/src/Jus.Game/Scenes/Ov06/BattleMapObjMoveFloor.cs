namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// One moving floor (BattleMapObj.cpp). BattleMapMoveFloorInit main 0x02085D74 builds the 0x38-byte work:
/// +0 map, +4 path (16 bytes per point), +8 neighbour list, +0xC/+0x10 home (record +4/+6 &lt;&lt; 8),
/// +0x14 timer, +0x16 path index, +0x17 path count, +0x18 neighbour count, +0x19 speed index, +0x1A floor
/// record (map info +0x30 + i), +0x1C/+0x1E record offset (record +2/+3 &lt;&lt; 8), +0x30 motion (0x401100 +
/// image), +0x34 mode, +0x35 state, +0x36 flags. Its object owns a <see cref="BattleMoveObject"/> with no
/// gravity (+0x34 |= 2) and no friction (+0x3C = 0).
/// </summary>
public sealed class BattleMoveFloor
{
    /// <summary>A path point at run time: x, y (24.8 px), velocity (1/256 px per frame), frames.</summary>
    public struct Point { public int X, Y; public short Vx, Vy, Frames; }

    public BattleMoveFloorRecord Data { get; }
    public BattleMoveObject Move { get; } = new();
    public Point[] Path { get; private set; } = [];
    public int HomeX { get; }
    public int HomeY { get; }
    public short Timer;                      // +0x14
    public byte Index;                       // +0x16
    public byte Count;                       // +0x17
    public short Record { get; }             // +0x1A
    public short OffsetX { get; }            // +0x1C
    public short OffsetY { get; }            // +0x1E
    public int Motion { get; }               // +0x30
    public byte Mode => Data.Mode;           // +0x34
    public byte State;                       // +0x35
    public ushort Flags36;                   // +0x36
    /// <summary>The image the floor shows now (FUN_02023894(node, motion, 0)).</summary>
    public int CurrentMotion { get; set; }

    internal BattleMoveFloor(BattleMoveFloorRecord data, short record, bool gimmicksOn, IReadOnlyList<short> speeds)
    {
        Data = data;
        HomeX = data.HomeX << 8;
        HomeY = data.HomeY << 8;
        OffsetX = (short)(data.RecordOffsetX << 8);
        OffsetY = (short)(data.RecordOffsetY << 8);
        Record = record;
        Motion = data.Image + 0x401100;
        CurrentMotion = Motion;
        Count = (byte)data.Path.Count;
        // the init table 0x020A00C0 by mode: 0/3/5 BattleMapMoveFloorInitNormal, 1/2 FUN_02086068, 4 FUN_02086074
        switch (data.Mode)
        {
            case 0 or 3 or 5: InitNormal(gimmicksOn, speeds); break;
            case 1 or 2: Count = 0; break;
            case 4: Count = 0; Timer = 0x78; State = 0; break;
        }
        // BattleMapMoveFloorCreate creates the object with FUN_02083624(BattleMapMoveFloorInit, …) → FUN_020834D4, which
        // runs the init callback first (node = home << 4) and then FUN_0207C988 → FUN_02082C34 with the node position >> 4,
        // so the move object starts at the home position
        Move.X = Move.PrevX = HomeX;
        Move.Y = Move.PrevY = HomeY;
        Move.CopyPosition();
        Move.Flags |= BattleMoveObject.FlagNoGravity;        // BattleMapMoveFloorCreate: +0x34 |= 2
        Move.FrictionX = Move.FrictionY = 0;                  // +0x3C = 0
        Move.MaxSpeed = 0x20;                                  // FUN_02082C34: +0x3E = 0x20 for every move object
        if (Count != 0)
        {
            ref var p = ref Path[Index];
            Move.Vx = p.Vx;                                    // FUN_02085A04
            Move.Vy = p.Vy;
            Timer = p.Frames;
        }
    }

    /// <summary>BattleMapMoveFloorInitNormal 0x02085EDC. With the gimmicks off (0x020AFEBC == 0) the path is
    /// empty. Type 0 points move from the previous point (the home first): frames = (int)(256·sqrt(dx² + dy²)
    /// / speed) in single-precision float (FUN_0200C954 int→float, FUN_0200CB80 sqrt, FUN_0200C9E4 ·256.0,
    /// FUN_0200C5AC divide, FUN_0200C914 float→int; these soft-float helpers are identified by their use,
    /// inferred), velocity = (d &lt;&lt; 8) / frames, then frames − 1. Type 1 points wait (velocity 0, the
    /// previous position) for the low 16 bits of their s32.</summary>
    private void InitNormal(bool gimmicksOn, IReadOnlyList<short> speeds)
    {
        if (!gimmicksOn) { Count = 0; return; }
        Path = new Point[Count];
        int px = HomeX, py = HomeY;
        for (int i = 0; i < Count; i++)
        {
            var src = Data.Path[i];
            ref var p = ref Path[i];
            if (src.Type == 0)
            {
                p.X = src.X << 8;
                p.Y = src.Y << 8;
                int dy = (src.Y * 0x100 - py) >> 8;
                int dx = (p.X - px) >> 8;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                float t = 256.0f * dist;
                float f = t / speeds[Data.SpeedIndex];
                p.Frames = (short)(int)f;
                p.Vx = (short)BattleDiv.Div(dx << 8, p.Frames);
                p.Vy = (short)BattleDiv.Div(dy << 8, p.Frames);
                p.Frames--;
            }
            else if (src.Type == 1)
            {
                p.Vx = p.Vy = 0;
                p.X = px;
                p.Y = py;
                p.Frames = (short)src.Value;
            }
            px = p.X;
            py = p.Y;
        }
    }

    /// <summary>FUN_020860F8 (modes 0 and 5): count the timer down; when it runs out, snap to the current
    /// point, advance (wrapping), and take the next point's velocity and frames.</summary>
    internal void StepPath()
    {
        short t = Timer;
        Timer--;
        if (t != 0) return;
        int i = Index++;
        Move.X = Path[i].X;
        Move.Y = Path[i].Y;
        if (Index == Count) Index = 0;
        ref var n = ref Path[Index];
        Move.Vx = n.Vx;
        Move.Vy = n.Vy;
        Timer = n.Frames;
    }

    /// <summary>The position <paramref name="frames"/> frames ahead (FUN_020855DC; used by the AI side).
    /// Returns the given position when the floor is frozen or has no path.</summary>
    public (int X, int Y) Predict(int x, int y, int frames)
    {
        if ((Move.Flags & 0x200) != 0 || Count == 0) return (x, y);
        int i = Index;
        if (frames < (ushort)Timer) return (Path[i].Vx * frames + x, Path[i].Vy * frames + y);
        frames -= (ushort)Timer;
        int prev = i;
        while (true)
        {
            i = (i + 1) & 0xFF;
            if (i == Count) i = 0;
            if (frames < (ushort)Path[i].Frames) break;
            frames -= (ushort)Path[i].Frames;
            prev = i;
        }
        return (Path[i].Vx * frames + Path[prev].X + OffsetX, Path[i].Vy * frames + Path[prev].Y + OffsetY);
    }
}

/// <summary>
/// The moving floors of a stage: BattleMapMoveFloorCreate main 0x02085704 (manager 0x14 bytes, map work
/// +0x30; task priority 0xA4000, FUN_020860C0), the per-object callback FUN_0208608C → mode table
/// 0x020A00A8, and the floor-record update FUN_020865FC.
/// <para>Order per frame in the original: the object callbacks (mode behaviour), the move manager step
/// (task 0xA1000), then the floor manager task (0xA4000) writing every floor's record. <see cref="Update"/>
/// does the same; pass <c>stepMoves: false</c> when the floors' move objects are registered with the
/// battle's <see cref="BattleMoveManager"/> instead.</para>
/// </summary>
public sealed class BattleMapMoveFloors
{
    private readonly BattleStageObjects _stage;
    public bool GimmicksOn { get; }
    public IReadOnlyList<BattleMoveFloor> Floors { get; }

    /// <summary>"Something stands on the floor": the floor's collision object +0x78 bit 0
    /// (FUN_020862E8), set by FUN_020802D0 when a character lands on it (<see cref="BattleMapFloorCollision"/>
    /// installs this); the default is false.</summary>
    public Func<BattleMoveFloor, bool> TopContact { get; set; } = _ => false;
    /// <summary>The floor sprite's motion has ended (mode 1 tests the motion's vfunc 0x68); set by
    /// <see cref="BattleMapFloorSprites"/>, false without sprites.</summary>
    public Func<BattleMoveFloor, bool> MotionEnded { get; set; } = _ => false;
    /// <summary>jus_ColProps_Reset 0x0207A878(floor object +0x14): the floor's collision box goes, and stays away unless the
    /// motion that starts next brings one. Set by <see cref="BattleMapFloorCollision"/>.</summary>
    public Action<BattleMoveFloor> ResetCollision { get; set; } = _ => { };

    /// <param name="speeds">The move-floor speed table (arm9 0x02092EA8, s16; a JUS table export).</param>
    /// <param name="gimmicksOn">0x020AFEBC (battle setup +0x2C).</param>
    public BattleMapMoveFloors(BattleMobFile mob, BattleStageObjects stage, IReadOnlyList<short> speeds, bool gimmicksOn)
    {
        _stage = stage;
        GimmicksOn = gimmicksOn;
        var list = new List<BattleMoveFloor>();
        for (int i = 0; i < mob.MoveFloors.Count; i++)
        {
            var f = new BattleMoveFloor(mob.MoveFloors[i], (short)(stage.FirstMoveFloorRecord + i), gimmicksOn, speeds);
            // BattleMapMoveFloorCreate: with a path, start with point +0x16's velocity (done in the ctor)
            list.Add(f);
        }
        Floors = list;
    }

    /// <summary>One frame. <paramref name="stepMoves"/>: step the floors' move objects here (gravity is
    /// irrelevant, they have flag 2).</summary>
    public void Update(bool stepMoves = true)
    {
        Callbacks();
        if (stepMoves) StepMoves();
        SyncRecords();
    }

    /// <summary>The per-object callbacks, registered by FUN_02083B74(obj, cb, 0) in the object manager's list +0x74,
    /// which its task FUN_02083F94 runs at priority 0x9F000 (after the hit pass 0x9E000).</summary>
    public void Callbacks()
    {
        foreach (var f in Floors)
        {
            if (GimmicksOn) Behave(f);                       // callback FUN_0208608C
            else SyncRecord(f);                              // callback FUN_020865B8 (the gimmicks are off)
        }
    }

    /// <summary>The floors' part of the move step (task 0xA1000).</summary>
    public void StepMoves() { foreach (var f in Floors) f.Move.Step(0); }

    /// <summary>The floors' part of the position copy (task 0xA6000, <see cref="BattleMoveManager.CopyPositions"/>).</summary>
    public void CopyPositions() { foreach (var f in Floors) f.Move.CopyPosition(); }

    /// <summary>The floor manager task FUN_020860C0 (0xA4000).</summary>
    public void SyncRecords() { foreach (var f in Floors) SyncRecord(f); }

    /// <summary>FUN_0208608C: unless the move object is frozen (+0x34 bit 0x200, FUN_020856E8), run the
    /// mode's function (0x020A00A8).</summary>
    private void Behave(BattleMoveFloor f)
    {
        if ((f.Move.Flags & 0x200) != 0) return;
        switch (f.Mode)
        {
            case 0 or 5: f.StepPath(); break;                 // FUN_020860F8
            case 1: Toggle(f); break;                         // FUN_02086178
            case 2: Sink(f); break;                           // FUN_02086264
            case 3: RideOnly(f); break;                       // FUN_02086310
            case 4: Crumble(f); break;                        // FUN_02086364
        }
    }

    /// <summary>FUN_02086178: each time the motion ends, toggle +0x35: 0 → 1 makes the floor's record
    /// non-solid (+0x15 = 0), 1 → 0 makes it solid (+0x15 |= 4); clear the collision box and show motion +0x30 + state.</summary>
    private void Toggle(BattleMoveFloor f)
    {
        if (!MotionEnded(f)) return;
        if (f.State == 0)
        {
            _stage.SetRecordFlags(f.Record, 0);
            f.State = 1;
        }
        else
        {
            _stage.SetRecordFlags(f.Record, (byte)(_stage.RecordFlags(f.Record) | 4));
            f.State = 0;
        }
        ResetCollision(f);
        f.CurrentMotion = f.Motion + f.State;
    }

    /// <summary>FUN_02086264: while something stands on it the floor sinks (vy = 0x80); otherwise it rises
    /// (vy = −0x80) while below its home, and at or above the home it stops there (previous = current,
    /// current = home, velocity 0).</summary>
    private void Sink(BattleMoveFloor f)
    {
        if (TopContact(f)) { f.Move.Vy = 0x80; return; }
        if (f.HomeY < f.Move.Y) { f.Move.Vy = -0x80; return; }
        f.Move.PrevX = f.Move.X;
        f.Move.PrevY = f.Move.Y;
        f.Move.X = f.HomeX;
        f.Move.Y = f.HomeY;
        f.Move.Vx = f.Move.Vy = 0;
    }

    /// <summary>FUN_02086310: the path runs only while something stands on the floor; otherwise it stops.</summary>
    private static void RideOnly(BattleMoveFloor f, bool onTop)
    {
        if (!onTop) { f.Move.Vx = f.Move.Vy = 0; return; }
        ref var p = ref f.Path[f.Index];
        f.Move.Vx = p.Vx;
        f.Move.Vy = p.Vy;
        f.StepPath();
    }

    private void RideOnly(BattleMoveFloor f) => RideOnly(f, TopContact(f));

    /// <summary>FUN_02086364: a crumbling floor. While stood on: every 0x78 frames +0x35 advances (motion
    /// +0x30 + 3 + state); after state 2 it breaks (state 3, 0x168 frames, record non-solid, motion +6). Not
    /// stood on and not broken: back to motion +0x30 + state. Broken: after 0x168 frames it comes back
    /// (state 0, 0x78 frames, record solid, motion +0x30). Bit 0 of +0x36 remembers "stood on last frame".</summary>
    private void Crumble(BattleMoveFloor f)
    {
        if (TopContact(f))
        {
            short t = f.Timer;
            f.Timer--;
            if (t == 0)
            {
                if (f.State == 2)
                {
                    f.State = 3;
                    f.Timer = 0x168;
                    _stage.SetRecordFlags(f.Record, 0);
                    f.Flags36 |= 1;
                    ResetCollision(f);
                    f.CurrentMotion = f.Motion + 6;
                }
                else
                {
                    f.State++;
                    f.Timer = 0x78;
                    f.CurrentMotion = f.Motion + 3 + f.State;
                }
            }
            if ((f.Flags36 & 1) == 0) f.CurrentMotion = f.Motion + 3 + f.State;
            f.Flags36 |= 1;
            return;
        }
        if (f.State != 3)
        {
            if ((f.Flags36 & 1) != 0) f.CurrentMotion = f.Motion + f.State;
            f.Flags36 &= 0xFFFE;
            return;
        }
        short u = f.Timer;
        f.Timer--;
        if (u == 0)
        {
            f.State = 0;
            f.Timer = 0x78;
            _stage.SetRecordFlags(f.Record, (byte)(_stage.RecordFlags(f.Record) | 4));
            ResetCollision(f);
            f.CurrentMotion = f.Motion + f.State;
        }
        f.Flags36 &= 0xFFFE;
    }

    /// <summary>FUN_020865FC: write the floor's position into its record (object + record offset), drop the
    /// record's old links (and the partner's back link), then, when the record is solid (+0x15 bit 2), link
    /// it to each neighbour record that is level with it (|dy| ≤ 0x100) and touching (within 1 px) on the
    /// left (this +0x15 bit 0 / +0x10, partner bit 1 / +0x12) or on the right (bit 1 / +0x12, partner bit 0 /
    /// +0x10).</summary>
    public void SyncRecord(BattleMoveFloor f)
    {
        var s = _stage;
        int r = f.Record;
        s.SetRecordPos(r, f.Move.X + f.OffsetX, f.Move.Y + f.OffsetY);
        s.SetRecordFlags(r, (byte)(s.RecordFlags(r) & 0xFC));
        if (s.RecordLinkLeft(r) != -1)
        {
            int o = s.RecordLinkLeft(r);
            s.SetRecordFlags(o, (byte)(s.RecordFlags(o) & 0xFD));
            s.SetRecordLinkRight(o, -1);
            s.SetRecordLinkLeft(r, -1);
        }
        if (s.RecordLinkRight(r) != -1)
        {
            int o = s.RecordLinkRight(r);
            s.SetRecordFlags(o, (byte)(s.RecordFlags(o) & 0xFE));
            s.SetRecordLinkLeft(o, -1);
            s.SetRecordLinkRight(r, -1);
        }
        if ((s.RecordFlags(r) & 4) == 0) return;
        foreach (short n in f.Data.Neighbours)
        {
            int dy = s.RecordY(r) - s.RecordY(n);
            if (dy <= -0x101 || dy >= 0x101) continue;
            int rx = s.RecordX(r), ox = s.RecordX(n);
            bool leftTouch = ox < rx && rx < ox + s.RecordWidth(n) + 0x100;
            if (leftTouch)
            {
                s.SetRecordFlags(r, (byte)(s.RecordFlags(r) | 1));
                s.SetRecordFlags(n, (byte)(s.RecordFlags(n) | 2));
                s.SetRecordLinkLeft(r, n);
                s.SetRecordLinkRight(n, (short)r);
            }
            else if (rx < ox && ox < rx + s.RecordWidth(r) + 0x100)
            {
                s.SetRecordFlags(r, (byte)(s.RecordFlags(r) | 2));
                s.SetRecordFlags(n, (byte)(s.RecordFlags(n) | 1));
                s.SetRecordLinkRight(r, n);
                s.SetRecordLinkLeft(n, (short)r);
            }
        }
    }

    /// <summary>FUN_02085C40(manager, map, i, solid): show or hide floor i (motion +0x30 / +0x30 + 1, record
    /// +0x15 |= 4 or = 0).</summary>
    public void SetSolid(int i, bool solid)
    {
        var f = Floors[i];
        ResetCollision(f);
        if (!solid)
        {
            f.CurrentMotion = f.Motion + 1;
            _stage.SetRecordFlags(f.Record, 0);
        }
        else
        {
            f.CurrentMotion = f.Motion;
            _stage.SetRecordFlags(f.Record, (byte)(_stage.RecordFlags(f.Record) | 4));
        }
    }

    /// <summary>FUN_02085D00(manager, map, x, y): true when (x, y) (24.8 px) lies on a solid floor record:
    /// y above the record's y and x within [x, x + width].</summary>
    public bool OnFloor(int x, int y)
    {
        foreach (var f in Floors)
        {
            int r = f.Record;
            if ((_stage.RecordFlags(r) & 4) == 0 || y >= _stage.RecordY(r)) continue;
            int rx = _stage.RecordX(r);
            if (rx <= x && x <= rx + _stage.RecordWidth(r)) return true;
        }
        return false;
    }
}
