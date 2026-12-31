namespace Jus.Game.Scenes.Ov06;

/// <summary>The per-type fields of a shot (the original reuses shot +0x30… differently per type; the names say which).</summary>
public sealed partial class BattleShot
{
    // type 7 (0x0216DF50)
    /// <summary>Type 7 +0x38: the x direction (±0x100), turned by a wall bounce.</summary>
    public short Dir38;
    // type 9 (0x0216B2C8)
    /// <summary>Type 9 +0x30: the followed player's character object (battle +0xDC + 4·args +0x1D → +0x1A8).</summary>
    public BattleObj? Target;
    /// <summary>Type 9 +0x38 / +0x3C: the offset from the target (args +0xC / +0x10).</summary>
    public int TargetOffX, TargetOffY;
    // type 11 (0x0216EF7C)
    /// <summary>Type 11 +0x50 = FUN_0216F9D0 (true) until the wait is over, then 0x0216F398.</summary>
    public bool Waiting;
    /// <summary>Type 11 +0x54 (frames waited) / +0x56 (record +0x1E).</summary>
    public short Count54, Wait56;
    // type 13 (0x0216FB10)
    /// <summary>Type 13: the object's note track (Battle_NoteTrackCreate(obj +0x18, node, obj, 0, 0)).</summary>
    public BattleNoteTrack? Notes;
    /// <summary>Type 13: the note track's task group (FUN_02155634(track, p) = vfunc 0x94(0x1000 &lt;&lt; p)); p is the first of
    /// four collision +0x34 bit pairs 0x11 (shifting right), or −1 → LSL by 255 → group 0, which no hit-stop mask runs.</summary>
    public uint NoteGroup;
    /// <summary>Type 13 +0x48 bit 0: the x offset +0x3C from the shooter is kept (record flag 0x200 on a conveyor).</summary>
    public byte Flags48;
    public int OwnerOff3C;
    /// <summary>Type 13 +0x4C: the object it is attached to (FUN_0216FA9C, note command 0x19), 0x26 px above it.</summary>
    public BattleObj? Attached;
    // type 8 (0x02170044)
    /// <summary>Type 8 +0x30 / +0x32: the direction; +0x34 / +0x38 the start; +0x3C the range in px (record +0x1E).</summary>
    public short PatrolDirX, PatrolDirY, PatrolRange;
    public int PatrolX, PatrolY;
    /// <summary>+0x30 as a pool index: the segment pool slot (0..8) of a segment-family or type-24 shot, −1 for none.</summary>
    public int PoolSlot = -1;
    // type 24 (0x02170900)
    /// <summary>Type 24 +0x30: a slot of the shot manager's segment pool (+0x1E7C, 9 × 0x108): 0x20 objects of 8 bytes.</summary>
    public BattleObj?[]? SprayObjs;
    public short[]? SprayAge;
    /// <summary>Type 24 +0x50: frames; +0x54: which motion the next object plays (+0x40 / +0x44).</summary>
    public byte Spray50, Spray54;
    public int SprayX, SprayY, SprayMotion40, SprayMotion44;
    public short SprayDirX, SprayDirY;
    public byte Spray51;
    public bool Spray52;
    public uint Spray48, Spray4C;
    /// <summary>Type 24 +0x2C: the shooter (forgotten once it is gone).</summary>
    public BattleObj? Shooter;
}

/// <summary>
/// The shot types other than the object types 0 / 15 / 21 / 22 (create / update / destroy tables 0x02172864 / 0x0217278C /
/// 0x021727F8, BattleObjShot.cpp, ov06):
/// <list type="bullet">
/// <item>7 (0x0216DF50 / 0x0216E1C0 / 0x0216E39C): a shot that runs along the ground (gravity on, stage contact).</item>
/// <item>8 (0x02170044 / 0x0217016C / 0x021702A0): a shot that patrols ±record +0x1E px around its start.</item>
/// <item>9 (0x0216B2C8 / 0x0216B3E8 / 0x0216B4CC): a shot stuck to a player (args +0x1D).</item>
/// <item>11 (0x0216EF7C / 0x0216F79C → FUN_0216F9D0 / 0x0216F398, 0x0216F99C): an object shot placed at the nearest
/// opponent (at most 128 px away), waiting record +0x1E frames before it moves.</item>
/// <item>13 (0x0216FB10 / 0x0216FDCC / 0x0216FFC8): an object with its own note track (an attack performed by a shot); it
/// lives until an end request (note command 3, FUN_021585B8).</item>
/// <item>24 (0x02170900 / 0x02170A00 / 0x02170B2C): a spray of short-lived objects, one every 3 frames while its life
/// lasts.</item>
/// </list>
/// The segment family 1–5, 14, 23, 25 is in BattleObjShotSegments.cs; 6 / 10 / 16 / 18, 12 / 20 and 17 / 19 are in
/// BattleObjShotHoming.cs. Type 26 (0x0216B2A0) makes nothing and returns 0, so nothing is lost. The node groups (vfunc 0x94: type 13's note track FUN_02155634, the
/// shooter's group copied by FUN_0216ACC8 / FUN_0216C5F0 / FUN_02170B84) gate the hit-stop since 2026-12-16.
/// </summary>
public sealed partial class BattleShotManager
{
    /// <summary>The segment pool +0x1E7C: 9 slots of 0x108 bytes (types 24 and the segment family), by owner. FUN_0216B514 /
    /// 0x02170900 take the first slot whose +0x100 bit 0 is clear and set it; FUN_0216C55C / 0x02170B2C zero-fill the slot
    /// (FUN_020517FC, 0x108 bytes), which also clears that bit.</summary>
    private readonly BattleShot?[] _poolSlots = new BattleShot?[9];

    /// <summary>The first free pool slot, taken for <paramref name="shot"/>; false when all 9 are in use.</summary>
    private bool TakePoolSlot(BattleShot shot)
    {
        int i = Array.IndexOf(_poolSlots, null);
        if (i < 0) return false;
        _poolSlots[i] = shot;
        shot.PoolSlot = i;
        return true;
    }

    private void FreePoolSlot(BattleShot shot)
    {
        if (shot.PoolSlot >= 0 && _poolSlots[shot.PoolSlot] == shot) _poolSlots[shot.PoolSlot] = null;
        shot.PoolSlot = -1;
    }

    private bool CreateOther(BattleShot shot, BattleObj shooter, ref BattleShotArgs a, out BattleShot? result)
    {
        result = null;
        switch (shot.Type)
        {
            case 7: CreateGround(shot, shooter, ref a); return true;
            case 8: CreatePatrol(shot, shooter, ref a); return true;
            case 9: CreateStuck(shot, shooter, ref a); return true;
            case 11: CreateAimed(shot, shooter, ref a); return true;
            case 13: result = CreateNoteShot(shot, shooter, ref a); return true;
            case 24: CreateSpray(shot, shooter, ref a); return true;
            case 26: return true;                                                       // 0x0216B2A0: return 0
            default:
                return CreateSegments(shot, shooter, ref a, out result)                 // BattleObjShotSegments.cs
                    || CreateHomingFamily(shot, shooter, ref a, out result);            // BattleObjShotHoming.cs
        }
    }

    private bool StepOther(BattleShot s) => s.Type switch
    {
        7 => StepGround(s),
        8 => StepPatrol(s),
        9 => StepStuck(s),
        11 => s.Waiting ? StepWait(s) : StepObject(s),                                  // 0x0216F79C: (*(shot +0x50))()
        13 => StepNoteShot(s),
        24 => StepSpray(s),
        26 => s.Life-- >= 0,                                                            // 0x0216B2A8
        _ => SegmentType(s.Type) ? StepSegments(s) : StepHomingFamily(s),
    };

    private void DestroyOther(BattleShot s)
    {
        switch (s.Type)
        {
            case 7: case 8: case 9: case 11:                                            // 0x0216E39C / 0x021702A0 / 0x0216B4CC / 0x0216F99C
                DestroyObjectShot(s);
                break;
            case 13: DestroyNoteShot(s); break;
            case 24: DestroySpray(s); break;
            case 1: case 2: case 3: case 4: case 5: case 14: case 23: case 25:         // 0x0216C55C / 0x0216C5BC
                DestroySegments(s);
                break;
            case 6: case 10: case 16: case 18: case 12: case 20: case 17: case 19:     // 0x0216DD1C / 0x0216D4CC / 0x021708E4
                DestroyObjectShot(s);
                break;
        }
    }

    // ---- helpers shared by the types

    /// <summary>FUN_0216E820(obj, shooter, parent): collision +0x68 = parent, +0x6C = the shooter's (its records), +0x175 =
    /// the shooter's low 6 bits.</summary>
    private static void Bind(BattleObj obj, BattleObj shooter, BattleHitObject? parent)
    {
        var col = obj.Col!;
        col.Parent = parent;
        obj.Works = shooter.Works;
        if (shooter.Col is { } sc) col.Class175 = (byte)((col.Class175 & 0xC0) | (sc.Class175 & 0x3F));
    }

    /// <summary>FUN_0216EB8C(obj, motion) for a new object, whose node plays that motion from frame 0 already: the props reset
    /// (FUN_0207A878), then the motion's collision tracks (<see cref="BattleObj.BindMotion"/>); the node keeps its position
    /// (read before, FUN_0216E54C after).</summary>
    private static void PlayCreated(BattleObj obj)
    {
        obj.Props?.Reset();
        var m = obj.Move;
        var (x, y) = (m?.ShownX ?? 0, m?.ShownY ?? 0);
        obj.BindMotion();
        if (m is not null) { m.ShownX = x; m.ShownY = y; }
    }

    /// <summary>FUN_02023894(node, id, 0) on a shot's object, after FUN_0207A878 when <paramref name="reset"/>.</summary>
    private static void PlayOn(BattleObj obj, int id, bool reset)
    {
        if (reset) obj.Props?.Reset();
        (obj.Node as BattleShotNode)?.Play(id);
        obj.BindMotion();
    }

    /// <summary>FUN_0216EC88(obj, shot, noGravity, edgeStop, hitMotion): move +0x34 bit 2, collision +0x78 bit 0x4000000,
    /// shot +0x26 |= 0x10 when <paramref name="hitMotion"/>, collision +0x40 |= 8.</summary>
    private static void MoveSetup(BattleObj obj, BattleShot s, bool noGravity, bool edgeStop, bool hitMotion)
    {
        var col = obj.Col!;
        if (noGravity) col.Move.Flags |= BattleMoveObject.FlagNoGravity; else col.Move.Flags &= ~BattleMoveObject.FlagNoGravity;
        if (edgeStop) col.Flags78 |= 0x4000000; else col.Flags78 &= 0xFBFFFFFF;
        if (hitMotion) s.Flags |= 0x10;
        col.Flags40 |= 8;
    }

    /// <summary>The object of a shot at the args' point: FUN_02083624(FUN_0216E3D0, args, p34, p3C, 0).</summary>
    private BattleObj? MakeObject(BattleObj shooter, BattleShotArgs a, uint p34, uint p3C) =>
        _objs.Create(o => InitObject(o, shooter, a), p34, 0, p3C, 0, shooter.Works, _ => (a.X, a.Y));

    /// <summary>(speed · d) &gt;&gt; 8 as the original computes it (u16 · s16 in unsigned arithmetic, logical shift).</summary>
    private static short Vel(ushort speed, short d) => (short)((uint)speed * (uint)(int)d >> 8);

    /// <summary>FUN_0216E780(shooter, &amp;pos): the cell record 8 px left of and 1 px above the point (FUN_0207D328) and its
    /// box (FUN_02083760); when there is none or its kind is 0xB, the cell 1 px above the point. A solid kind
    /// (FUN_020836DC) puts x 8 px beyond the record's side facing the shooter (right of it when the record starts left of
    /// the shooter). Returns x.</summary>
    private int WallPush(BattleObj shooter, int x, int y)
    {
        Span<int> box = stackalloc int[4];
        int kind = _host.RecordBox(_host.CellRecord(x - 0x800, y - 0x100), box);
        if (kind == -1 || kind == 0xB) kind = _host.RecordBox(_host.CellRecord(x, y - 0x100), box);
        if (kind != -1 && _host.SolidKind(kind))
            x = box[0] < shooter.Move!.X ? box[0] + box[2] + 0x800 : box[0] - 0x800;
        return x;
    }

    /// <summary>FUN_0216E6D4(shooter, &amp;pos, &amp;out): out = pos; when the floor under (x, shooter's y) (FUN_02083788) is more
    /// than 1 px from the shooter's y, x = FUN_0216E730: 4 px inside the shooter's floor edge on the point's side
    /// (edges = collision +0x88 / +0x8C; for a point at the shooter's x, the nearer edge). The distances come from FUN_0207F050
    /// (<see cref="BattleStageEdge"/>). Without a floor record (the original reads an uninitialised word) x stays.</summary>
    private int KeepOnFloor(BattleObj shooter, int x)
    {
        var m = shooter.Move!;
        if (_host.FloorY(x, m.Y) is not { } fy)
        {
            if (_logged.Add(-1)) _host.Log("Battle: shot FUN_0216E6D4 without a floor record (uninitialised in the original); x kept");
            return x;
        }
        int d = Math.Abs(m.Y - fy);
        if (d < 0x101) return x;
        if (_host.Edges(shooter.Col!) is not { } e)
        {
            if (_logged.Add(-2)) _host.Log("Battle: shot FUN_0216E730 without collision +0x88 / +0x8C; x kept");
            return x;
        }
        int s = m.X, left = s - e.Left, right = s + e.Right;
        if (x < s) return left + 0x400;
        if (s < x) return right - 0x400;
        return right - s < s - left ? right - 0x400 : left + 0x400;
    }

    // ---- type 7

    /// <summary>
    /// 0x0216DF50(shot, shooter, args): a blocked point (FUN_020836B4 = 0 one px above it) is pushed out of the wall
    /// (FUN_0216E780, then with record flag 0x400 FUN_0216E6D4). Without record flag 0x8000 y = the shooter's (and 0x400 →
    /// FUN_0216E6D4 again); with it y = the floor under the point − 1 (no floor, or a pit cell there: no shot). The wall
    /// test again; then the object (p34 = shooter +0x34 &amp; 0xFFFF | 0x1000, p3C = shooter +0x3C &amp; 0xFFFF), FUN_0216E820,
    /// +0x30 = the shooter unless it is being destroyed, +0x38 = ±0x100 by the facing, negated when angle + 0x40 ≥ 0x80;
    /// FUN_0216EB8C; FUN_0216EC88(obj, shot, gravity on, args flag 8, record flag 0x100); +0x78 &amp;= ~0x130000.
    /// </summary>
    private void CreateGround(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        uint rf = shot.Rec.Flags;
        if (!_host.PointClear(a.X, a.Y - 0x100))
        {
            a.X = WallPush(shooter, a.X, a.Y);
            if ((rf & 0x400) != 0) a.X = KeepOnFloor(shooter, a.X);
        }
        int? floor = _host.FloorY(a.X, a.Y);
        if ((rf & 0x8000) == 0)
        {
            a.Y = shooter.Move!.Y;
            if ((rf & 0x400) != 0) a.X = KeepOnFloor(shooter, a.X);
        }
        else
        {
            // a missing record makes FUN_02083788 return an uninitialised word in the original; the port takes −1 (no shot)
            if (floor is not { } fy || fy == -1) { shot.Flags |= 8; return; }
            a.Y = fy - 1;
            if ((sbyte)_host.StageKind(a.X, a.Y) == 7) { shot.Flags |= 8; return; }
        }
        if (!_host.PointClear(a.X, a.Y - 0x100))
        {
            a.X = WallPush(shooter, a.X, a.Y);
            if ((rf & 0x400) != 0) a.X = KeepOnFloor(shooter, a.X);
        }
        var scol = shooter.Col!;
        var obj = MakeObject(shooter, a, (scol.Flags34 & 0xFFFF) | 0x1000, shooter.Col3C & 0xFFFF);
        shot.Obj = obj;
        if (obj is null) { shot.Flags |= 8; return; }
        Bind(obj, shooter, shot.Parent);
        if ((shooter.Flags2C & 1) == 0) shot.Owner = shooter;
        shot.Dir38 = a.FacingLeft ? (short)-0x100 : (short)0x100;
        if (a.Angle + 0x40 >= 0x80) shot.Dir38 = (short)-shot.Dir38;
        PlayCreated(obj);                                                                // FUN_0216EB8C
        if ((a.Flags & 2) != 0) shot.Shadow = MakeShadow(shooter, obj, a.Value18, a.FacingLeft);   // FUN_0216ECE4 → +0x34
        MoveSetup(obj, shot, false, (a.Flags & 8) != 0, (rf & 0x100) != 0);
        obj.Col!.Flags78 &= 0xFFFCFFFF;
        obj.Col.Flags78 &= 0xFFEFFFFF;
    }

    /// <summary>
    /// 0x0216E1C0: a new hit (FUN_0216ED30) sets +0x26 bit 0x80 and ends the shot with record flag 0x80; a wall
    /// (FUN_0216EA84 on +0x38) ends it with record flag 0x1000, collision +0x38 bit 1 or a record with +0x18 bit 1; move
    /// +0x24 = speed · +0x38 &gt;&gt; 8; ended by object +0x2C bit 8, +0x78 bit 0x400, +0x78 bit 0x400000 (+0x26 |= 0x200), the
    /// shooter going (unless record flag 0x20000; with it its collision +0x40 bit 0x10 → +0x200 end) and x outside
    /// 0x100…0x3FF00 (+0x200). After the wall test the shadow (+0x34) is shown while grounded (+0x78 bit 2, vfunc 0xD8).
    /// </summary>
    private bool StepGround(BattleShot s)
    {
        var obj = s.Obj!;
        var col = obj.Col!;
        var m = col.Move;
        if (NewHit(obj)) s.Flags |= 0x80;
        if ((s.Rec.Flags & 0x80) != 0 && (s.Flags & 0x80) != 0) return false;
        if (Bounce(obj, s, ref s.Dir38) && ((s.Rec.Flags & 0x1000) != 0 || (col.Flags38 & 1) != 0 || obj.Records.Any(r => (r.Flags18 & 1) != 0)))
            return false;
        if (s.Shadow is { } shadow) shadow.Visible = (col.Flags78 & 2) != 0;
        m.Vx = Vel(s.Speed, s.Dir38);
        if ((obj.Flags2C & 8) != 0) return false;
        if ((col.Flags78 & 0x400) != 0) return false;
        if ((col.Flags78 & 0x400000) != 0) { s.Flags |= 0x200; return false; }
        if (s.Owner is { } owner)
        {
            if ((owner.Flags2C & 9) != 0)
            {
                s.Owner = null;
                return (s.Rec.Flags & 0x20000) == 0;
            }
            if ((s.Rec.Flags & 0x20000) != 0 && owner.Col is { } oc && (oc.Flags40 & 0x10) != 0) { s.Flags |= 0x200; return false; }
        }
        if (m.X < 0x100 || m.X > 0x3FF00) { s.Flags |= 0x200; return false; }
        return true;
    }

    // ---- type 8

    /// <summary>
    /// 0x02170044: the object (p3C | 0x800), FUN_0216E820, FUN_0216EB8C, the direction FUN_0216E898(angle, facing) into
    /// +0x30 / +0x32, +0x34 / +0x38 = the start, +0x3C = record +0x1E, FUN_0216EC88(obj, shot, gravity off, 0, 0); without
    /// collision +0x38 bit 8 +0x78 |= 0x30000, else FUN_0207D11C(col, 1) (FUN_0216E780's result is written to the args after
    /// the object was made, so it changes nothing); +0x78 |= 0x100000.
    /// </summary>
    private void CreatePatrol(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        var scol = shooter.Col!;
        var obj = MakeObject(shooter, a, (scol.Flags34 & 0xFFFF) | 0x1000, (shooter.Col3C & 0xFFFF) | 0x800);
        shot.Obj = obj;
        if (obj is null) { shot.Flags |= 8; return; }
        Bind(obj, shooter, shot.Parent);
        (shot.PatrolDirX, shot.PatrolDirY) = Direction(a.Angle, a.FacingLeft);
        shot.PatrolX = a.X; shot.PatrolY = a.Y;
        shot.PatrolRange = shot.Rec.Next1E;
        PlayCreated(obj);                                                                // FUN_0216EB8C
        MoveSetup(obj, shot, true, false, false);
        var col = obj.Col!;
        if ((col.Flags38 & 8) == 0) col.Flags78 |= 0x30000;
        else col.PassFloors(true);
        col.Flags78 |= 0x100000;
    }

    /// <summary>0x0217016C: |x − start x| ≥ range·0x100 turns the x direction (and, without record flag 0x10, the facing,
    /// FUN_02083950); move velocity = speed · direction &gt;&gt; 8; a new hit sets +0x26 bit 0x80; ended by object +0x2C bit 8,
    /// +0x78 bit 0x400000 (+0x200), collision +0x38 bit 8 while grounded, x outside 0x100…0x3FF00 (+0x200).</summary>
    private bool StepPatrol(BattleShot s)
    {
        var obj = s.Obj!;
        var col = obj.Col!;
        var m = col.Move;
        if (s.PatrolRange * 0x100 <= Math.Abs(m.X - s.PatrolX))
        {
            s.PatrolDirX = (short)-s.PatrolDirX;
            if ((s.Rec.Flags & 0x10) == 0) obj.SetFacing(s.PatrolDirX < 0);
        }
        m.Vx = Vel(s.Speed, s.PatrolDirX);
        m.Vy = Vel(s.Speed, s.PatrolDirY);
        if (NewHit(obj)) s.Flags |= 0x80;
        if ((obj.Flags2C & 8) != 0) return false;
        if ((col.Flags78 & 0x400000) != 0) { s.Flags |= 0x200; return false; }
        if ((col.Flags38 & 8) != 0 && (col.Flags78 & 2) != 0) return false;
        if (m.X < 0x100 || m.X > 0x3FF00) { s.Flags |= 0x200; return false; }
        return true;
    }

    // ---- type 9

    /// <summary>
    /// 0x0216B2C8: +0x40 = args +0x1D (a player), +0x30 = that player's character object, the point = its position +
    /// args +0xC / +0x10 (kept in +0x38 / +0x3C); the object (p34 = shooter +0x34 | 0x1000, p3C = ~(1 &lt;&lt; player) &amp;
    /// 0xFFFFFF | 0x18400700), FUN_0216E820, FUN_0216EB8C, FUN_0216EC88(obj, shot, gravity off, 0, 0).
    /// <para>Where args +0x1D comes from (2026-12-01): character notes (FUN_02157A44 command 2, 0x02157BB0: −1), follow-ups
    /// (FUN_0216EE44: −1) and record type 15 (FUN_0216A944: −1) pass −1; type 22's per-hit records (FUN_0216F8D8: the hit
    /// player i, 0x0216F944) and the support notes (FUN_0215807C: chara +0x1E5) pass a player. hk_b_01's type-9 records 1 / 4 / 7
    /// are fired only by its type-22 records 0 / 3 / 6, so they always get the hit player.</para>
    /// <para>With −1 the original reads battle work +0xD8 (0x0216B2F4) = Battle_PauseWiFiCreate 0x0214F524's result, which is
    /// null unless FUN_0208C51C (communication); then `ldr r0,[r0,#0x1A8]` (0x0216B2F8) reads address 0x1A8, which no MPU
    /// region covers (crt0 0x02000A6C, literals 0x02000B28…0x02000B44: 0x04000000/64 MB, 0x02000000/8 MB, 0x027E0000/128 KB,
    /// 0x08000000/128 MB, 0x027C0000/16 KB, 0x01000000/16 MB, 0xFFFF0000/32 KB, 0x027FF000/4 KB): a data abort, handled by
    /// OSi_ExceptionHandler 0x02054908 (installed by OS_InitException 0x02054A8C at 0x027FFD9C); there is no user handler
    /// (0x020AADF8 = 0), so it ends in the loop at 0x0205495C: the game freezes. In the ROM data the only −1 path to a type-9
    /// record is bb_s_24 record 6's landing follow-up (record 0), and record 6 is fired by nothing (BattleShotPlayerTests), so
    /// the freeze is unreachable in the ROM data. The port reproduces it (owner's decision, 2026-12-01): −1 →
    /// <see cref="IBattleShotHost.Abort"/> = <see cref="JusGame.Halt"/>. (Online, battle +0xD8 is the Wi-Fi pause object and
    /// the read would succeed; communication is not ported, so +0xD8 is always null here.)</para>
    /// </summary>
    private void CreateStuck(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        int p = a.Byte1D;
        if (p == -1)
        {
            _host.Abort("battle shot type 9 with player −1: battle work +0xD8 = null, ldr r0,[r0,#0x1A8] at 0x0216B2F8 → data abort");
            shot.Flags |= 8;
            return;
        }
        if ((uint)p > 3 || _host.PlayerObject(p) is not { Move: { } tm } target)
        {
            if (_logged.Add(-9)) _host.Log($"Battle: shot type 9 with player {p} (battle work +0xDC + 4·p): no character object; no shot");
            shot.Flags |= 8;
            return;
        }
        shot.Target = target;
        a.X = tm.X + a.OffX;
        a.Y = tm.Y + a.OffY;
        shot.TargetOffX = a.OffX; shot.TargetOffY = a.OffY;
        uint p3C = (~(1u << p) & 0xFFFFFF) | 0x18400700;
        var obj = MakeObject(shooter, a, shooter.Col!.Flags34 | 0x1000, p3C);
        shot.Obj = obj;
        if (obj is null) { shot.Flags |= 8; return; }
        Bind(obj, shooter, shot.Parent);
        PlayCreated(obj);                                                                // FUN_0216EB8C
        MoveSetup(obj, shot, true, false, false);
    }

    /// <summary>0x0216B3E8: with record flag 0x200 the shot follows its target (previous = current, current = target +
    /// offset) until the target is being destroyed (then forgotten); a new hit sets +0x26 bit 0x80; object +0x2C bit 8
    /// ends it; a pit cell or +0x78 bit 0x400000 → +0x200, end.</summary>
    private bool StepStuck(BattleShot s)
    {
        var obj = s.Obj!;
        var col = obj.Col!;
        var m = col.Move;
        if ((s.Rec.Flags & 0x200) != 0 && s.Target is { } t)
        {
            if ((t.Flags2C & 1) == 0 && t.Move is { } tm)
            {
                m.PrevX = m.X; m.PrevY = m.Y;
                m.X = tm.X + s.TargetOffX;
                m.Y = tm.Y + s.TargetOffY;
            }
            else s.Target = null;
        }
        if (NewHit(obj)) s.Flags |= 0x80;
        if ((obj.Flags2C & 8) != 0) return false;
        if ((sbyte)_host.StageKind(m.X, m.Y) == 7 || (col.Flags78 & 0x400000) != 0) { s.Flags |= 0x200; return false; }
        return true;
    }

    // ---- type 11

    /// <summary>FUN_0216E9D0(shooter): the nearest category-9 object that is not being destroyed or gone, has HP
    /// (collision +0x17C), a player nibble and not the shooter's (support bits folded down); distance² in px, unsigned,
    /// the first of equals.</summary>
    private BattleObj? Nearest(BattleObj shooter)
    {
        var scol = shooter.Col!;
        uint own = scol.Flags34;
        if ((own & 0xF0) != 0) own |= (own & 0xF0) >> 4;
        var sm = scol.Move;
        BattleObj? best = null;
        uint bestD = 0xFFFFFFFF;
        foreach (var o in _objs.Category(9))
        {
            if ((o.Flags2C & 1) != 0 || (o.Flags2C & 8) != 0 || o.Col is not { } c || c.Value17C == 0) continue;
            uint p = c.Flags34 & 0xF;
            if (p == 0 || (own & 0xF) == p) continue;
            int dy = (c.Move.Y - sm.Y) >> 8, dx = (c.Move.X - sm.X) >> 8;
            uint d = (uint)(dx * dx + dy * dy);
            if (d < bestD) { best = o; bestD = d; }
        }
        return best;
    }

    /// <summary>
    /// 0x0216EF7C: the point is the nearest opponent's position (FUN_0216E9D0; the shooter's own when none); farther than
    /// 128 px it is pulled to 128 px from the shooter (single-precision: dist = (float)sqrt((double)(dx² + dy²)),
    /// FUN_0200C500 compare, x = (int)((float)sx + (float)(dx &lt;&lt; 15) / dist)); + args +0xC / +0x10, facing right, then
    /// the object shot 0x0216EEF4. +0x54 = 0; record +0x1E ≠ 0 → wait that many frames first (FUN_0216F9D0).
    /// </summary>
    private void CreateAimed(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        var sm = shooter.Move!;
        var target = Nearest(shooter);
        int px = target?.Move?.X ?? sm.X, py = target?.Move?.Y ?? sm.Y;
        int dy = (py - sm.Y) >> 8, dx = (px - sm.X) >> 8;
        float dist = (float)Math.Sqrt((double)(dx * dx + dy * dy));
        if (!(128f >= dist))
        {
            px = (int)((float)sm.X + (float)(dx << 15) / dist);
            py = (int)((float)sm.Y + (float)(dy << 15) / dist);
        }
        a.X = px + a.OffX;
        a.Y = py + a.OffY;
        a.FacingLeft = false;
        CreateObjectShot(shot, shooter, ref a);
        shot.Count54 = 0;
        short w = shot.Rec.Next1E;
        shot.Waiting = w != 0;
        shot.Wait56 = w;
    }

    /// <summary>FUN_0216F9D0: the shot stands still (move +0x24 / +0x26 = 0); once +0x54 (before its +1) passes +0x56 the
    /// update becomes 0x0216F398 and, with record +0x18 ≠ 0, the props reset (FUN_0207A878) and that motion plays.
    /// Ends on object +0x2C bit 8 or +0x78 bit 0x400.</summary>
    private bool StepWait(BattleShot s)
    {
        var obj = s.Obj!;
        var m = obj.Move!;
        m.Vx = m.Vy = 0;
        short c = s.Count54++;
        if (s.Wait56 < c)
        {
            s.Waiting = false;
            if (s.Rec.Value18 != 0)
            {
                PlayOn(obj, s.Rec.Value18, true);
            }
        }
        if ((obj.Flags2C & 8) != 0) return false;
        return (obj.Col!.Flags78 & 0x400) == 0;
    }

    // ---- type 13

    /// <summary>
    /// 0x0216FB10: record flag 0x400 → y = the shooter's and FUN_0216E6D4; the object (p34 &amp; 0xFFFF | 0x1000, p3C &amp;
    /// 0xFFFF), FUN_0216E820, FUN_0216EB8C, FUN_0216EC88(obj, shot, gravity on, 0, 0), +0x78 &amp;= ~0x130000, collision +0x40
    /// |= 8, +0x26 |= 2 (no life count). Record flag 0x200 on a running conveyor under the shooter (FUN_02083724 at its feet
    /// + 1 px) whose direction a (0 / 1) points to the shot's side keeps the x offset (+0x48 bit 0, +0x3C). The note track
    /// (Battle_NoteTrackCreate(obj +0x18, node, obj, 0, 0): no command callback) gets the shooter track's +0xA4 / +0xA6; the
    /// object starts at the shooter and sweeps to the point (FUN_0216FDB8, move +0x34 bit 0x100); +0x30 = the shooter,
    /// +0x40 / +0x44 = its position. The shot is returned (FUN_02158470 keeps it in slot +0x84).
    /// </summary>
    private BattleShot? CreateNoteShot(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        var sm = shooter.Move!;
        uint rf = shot.Rec.Flags;
        if ((rf & 0x400) != 0)
        {
            a.Y = sm.Y;
            a.X = KeepOnFloor(shooter, a.X);
        }
        var scol = shooter.Col!;
        var obj = MakeObject(shooter, a, (scol.Flags34 & 0xFFFF) | 0x1000, shooter.Col3C & 0xFFFF);
        shot.Obj = obj;
        if (obj is null) { shot.Flags |= 8; return null; }
        Bind(obj, shooter, shot.Parent);
        PlayCreated(obj);                                                                // FUN_0216EB8C
        MoveSetup(obj, shot, false, false, false);
        var col = obj.Col!;
        col.Flags78 &= 0xFFEFFFFF;
        col.Flags78 &= 0xFFFCFFFF;
        col.Flags40 |= 8;
        shot.Flags |= 2;
        if ((rf & 0x200) != 0 && _host.Conveyor(sm.X, sm.Y + 0x100, out byte dir))
        {
            int off = a.X - sm.X;
            if ((dir == 0 && off > 0) || (dir == 1 && off < 0)) { shot.Flags48 |= 1; shot.OwnerOff3C = off; }
        }
        if (obj.Node is BattleShotNode node)
        {
            var t = new BattleNoteTrack(node.Motions);
            t.Note += n => NoteShotNote(shot, n);
            t.Reset += old => NoteShotReset(shot, old);
            t.Watch = new BattleNoteWatchHost(() => col.Flags78, d => BattleStageEdge.EdgeWithin(col, d), obj.SetFacing, () => col);   // track +0x7C
            if (_host.NoteBranchTable is { } table)                                    // slots 0x021710A8, conditions 0x02172040
            {
                t.Branch = new BattleNoteBranch(table);
                t.BranchWorld = new ShotBranchWorld(obj, node, _host);
                t.JumpToMarker = node.JumpToMarker;
            }
            t.SetMotion(node.Sprite.MotionId);
            shot.Notes = t;
            obj.Notes = t;
            int p = -1;
            uint bits = col.Flags34;
            for (int i = 0; i < 4; i++)
            {
                if ((bits & 0x11) != 0) { p = i; break; }
                bits = (bits & 0xFF) >> 1;
            }
            shot.NoteGroup = p >= 0 ? 0x1000u << p : 0;                                // FUN_02155634
            t.Update(node.Sprite, node.Ended, col.Move, () => node.FacingLeft);              // Battle_NoteTrackCreate's FUN_02155688 call
            (t.SeArcA4, t.SeArcA6) = ((short)shot.SeArc22, (short)shot.SeArc24);       // after it: a sound note at time 0 stays silent
        }
        PlaceFrom(col.Move, sm.X, sm.Y, a.X, a.Y);
        shot.Owner = shooter;
        shot.OwnerX = sm.X; shot.OwnerY = sm.Y;
        return shot;
    }

    /// <summary>The shot track's type-0 conditions: no controller (+0x78) and no callback (+0x70).</summary>
    private sealed class ShotBranchWorld(BattleObj obj, BattleShotNode node, IBattleShotHost host) : IBattleNoteBranchWorld
    {
        private BattleHitObject? Col => obj.Col;
        public BattleInputController? Controller => null;
        public bool Flipped => node.FacingLeft;
        public uint Contact78 => Col?.Flags78 ?? 0;
        public uint Flags40 => Col?.Flags40 ?? 0;
        public uint Dealt158 => Col?.Dealt158 ?? 0;
        public uint Dealt15C => Col?.Dealt15C ?? 0;
        public uint OwnerDealt164 => Col?.OwnerDealt164 ?? 0;
        public bool HasJoints => Col is { } c && c.Joints.Count != 0;
        public bool? EdgeWithin(uint distance) => Col is { } c ? BattleStageEdge.EdgeWithin(c, distance) : null;
        public bool HasCallback => false;
        public bool Callback(int code, int arg) => false;
        public uint Random() => host.Random.Next();
    }

    /// <summary>The note tracks of the type-13 shots (task 0x86000; Battle_NoteTrackCreate runs FUN_02155688 once at once,
    /// then per frame): a motion change restarts the track (FUN_021554E0) and resumes the motion (FUN_02028330). During a
    /// hit-stop a track runs only while its group (<see cref="BattleShot.NoteGroup"/>) is in the world mask.</summary>
    public void UpdateNoteTracks()
    {
        for (int i = _live.Count - 1; i >= 0; i--)
        {
            var s = _live[i];
            if (s.Notes is not { } t || s.Obj is not { Node: BattleShotNode node, Move: { } m }) continue;
            if (!_host.TaskRuns(s.NoteGroup)) continue;                                // off the run list in a hit-stop
            if (t.MotionId != node.Sprite.MotionId)
            {
                t.SetMotion(node.Sprite.MotionId);
                node.Paused = false;
            }
            t.Update(node.Sprite, node.Ended, m, () => node.FacingLeft);
        }
    }

    /// <summary>The note handlers a track without a command callback runs (table 0x0217200C; see
    /// <see cref="BattleNoteActions"/>): type 2 sub 0 quake, sub 1 show / hide; type 3 sub 1 pause + stop, sub 2 the
    /// 0x20000000 body bits; type 4 the sounds. Command notes (type 3 sub 0) have no callback here.</summary>
    private void NoteShotNote(BattleShot s, BattleNote n)
    {
        if (s.Obj is not { Node: BattleShotNode node } obj || s.Notes is not { } t) return;
        int arg = n.S16(2);
        switch (n.Type, n.Subtype)
        {
            case (2, 0): _host.Quake(n.U8(2), n.U8(3), n.U8(4)); break;                 // FUN_021520DC
            case (2, 1):                                                                // 0x02156860
                if (arg == 0) { t.Flags |= 0x100000; node.Visible = false; }
                else { t.Flags &= ~0x100000u; node.Visible = true; }
                break;
            case (3, 1): node.Paused = true; t.Flags |= BattleNoteTrack.MotionStopped; break;  // 0x0215693C
            case (3, 2):                                                                // 0x02156960
                if ((ushort)arg != 0) { t.Flags |= 0x400000; HurtBits(obj, 0x20000000, true); }
                else HurtBits(obj, 0x20000000, false);
                break;
            case (4, 0): _host.PlaySe(0x7A, arg); break;                                // 0x021569CC
            case (4, 1): if (t.SeArcA4 != 0) _host.PlaySe(t.SeArcA4, arg); break;       // 0x021569E0
            case (4, 2): if (t.SeArcA6 != 0) _host.PlaySe(t.SeArcA6, arg); break;       // 0x021569FC
        }
    }

    /// <summary>FUN_021554E0's undo for the shot object (see <see cref="BattleNoteActions.Reset"/>).</summary>
    private static void NoteShotReset(BattleShot s, uint old)
    {
        if (s.Obj is not { } obj) return;
        if ((old & 0x100000) != 0 && obj.Node is { } n) n.Visible = true;
        if ((old & 0x200000) != 0 && obj.Move is { } m) m.Flags &= ~BattleMoveObject.FlagNoGravity;
        if ((old & 0x400000) != 0) HurtBits(obj, 0x20000000, false);
    }

    /// <summary>FUN_0207CE7C (on) / FUN_0207CEC8 (off): +0x3C and the hurt records (+0x14 &amp; 0x60000000) +0x1C / node mask.</summary>
    private static void HurtBits(BattleObj o, uint bits, bool on)
    {
        if (on) o.Col3C |= bits; else o.Col3C &= ~bits;
        foreach (var r in o.Records)
            if ((r.Flags14 & 0x60000000) != 0)
            {
                if (on) r.Flags1C |= bits; else r.Flags1C &= ~bits;
                if (r.Node is { } nd) { if (on) nd.Mask14 |= bits; else nd.Mask14 &= ~bits; }
            }
    }

    /// <summary>
    /// 0x0216FDCC: the shooter is forgotten once gone (+0x2C &amp; 9); a new hit sets +0x26 bit 0x80; an end request (+0x26
    /// bit 0) ends it. With the shooter: +0x48 bit 0 keeps x = shooter x + +0x3C (previous = current); record flag 0x200000
    /// moves it with the shooter (+0x40 / +0x44). When the motion has not ended (vfunc 0x68) and the track stopped
    /// (FUN_02155620): collision +0x3C |= 0x30000000 (FUN_0207CFE0), the nodes hidden (vfunc 0xD8(0)), the motion ended
    /// (vfunc 0x70) and paused (FUN_020282F4). Attached (+0x4C, not gone): at the object's position − 0x26 px.
    /// </summary>
    private bool StepNoteShot(BattleShot s)
    {
        var obj = s.Obj!;
        var m = obj.Move!;
        if (s.Owner is { } o0 && (o0.Flags2C & 9) != 0) s.Owner = null;
        if (NewHit(obj)) s.Flags |= 0x80;
        if ((s.Flags & 1) != 0) return false;
        if (s.Owner is { Move: { } om })
        {
            if ((s.Flags48 & 1) != 0)
            {
                int y = m.Y;
                m.PrevX = m.X; m.PrevY = m.Y;
                m.X = om.X + s.OwnerOff3C;
                m.Y = y;
            }
            if ((s.Rec.Flags & 0x200000) != 0)
            {
                m.X += om.X - s.OwnerX;                                                 // FUN_0216FDB8
                m.Y += om.Y - s.OwnerY;
                s.OwnerX = om.X; s.OwnerY = om.Y;                                       // FUN_02166A1C
            }
        }
        if (obj.Node is BattleShotNode node && !node.Ended && s.Notes is { } t && (t.Flags & BattleNoteTrack.MotionStopped) != 0)
        {
            obj.AddCol3CBits(0x30000000);
            node.Visible = false;
            node.Ended = true;
            node.Paused = true;
        }
        if (s.Attached is { } at)
        {
            if ((at.Flags2C & 9) == 0 && at.Move is { } am) { m.X = am.X; m.Y = am.Y - 0x2600; }
            else s.Attached = null;
        }
        return true;
    }

    /// <summary>FUN_0216FA9C(shot, obj) (note command 0x19 on slot +0x84): +0x4C = obj and the shot's current and previous
    /// position = obj's − 0x26 px.</summary>
    public static void Attach(BattleShot s, BattleObj target)
    {
        s.Attached = target;
        if (s.Obj?.Move is not { } m || target.Move is not { } tm) return;
        m.X = m.PrevX = tm.X;
        m.Y = m.PrevY = tm.Y - 0x2600;
    }

    /// <summary>FUN_0216FB04 (note command 0x1A): +0x4C = 0.</summary>
    public static void Detach(BattleShot s) => s.Attached = null;

    /// <summary>0x0216FFC8: the nodes stop (FUN_020282F4, display), FUN_0216E5A0, FUN_02083648.</summary>
    private void DestroyNoteShot(BattleShot s)
    {
        if (s.Obj is { } obj) obj.Notes = null;
        s.Notes = null;
        DestroyObjectShot(s);
    }

    // ---- type 24

    /// <summary>
    /// 0x02170900: a free slot of the segment pool (none: the pool's +0x100 |= 2 and the shot runs with +0x30 = 0, which the
    /// update then reads as a slot at address 0 — the port makes no shot); +0x34 = args +4/+8, +0x51 = args +0x25, +0x52 =
    /// the facing, +0x40 = args +0x14, +0x44 = record +0x10, +0x53 = args +0x1E (0), +0x2C = the shooter, +0x48 / +0x4C = its
    /// collision +0x34 / +0x3C, +0x54 = 0, the direction FUN_0216E898(angle, facing) into +0x3C / +0x3E; the first object
    /// (FUN_02170B84 into the slot's first entry); +0x26 |= 2.
    /// </summary>
    private void CreateSpray(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        if (!TakePoolSlot(shot))
        {
            if (_logged.Add(-24)) _host.Log("Battle: shot type 24 with the segment pool full (the original then reads a slot at 0); no shot");
            shot.Flags |= 8;
            return;
        }
        shot.SprayObjs = new BattleObj?[0x20];
        shot.SprayAge = new short[0x20];
        shot.SprayX = a.X; shot.SprayY = a.Y;
        shot.Spray51 = a.Byte25;
        shot.Spray52 = a.FacingLeft;
        shot.SprayMotion40 = a.Motion;
        shot.SprayMotion44 = shot.Rec.Value10;
        shot.Shooter = shooter;
        shot.Spray48 = shooter.Col!.Flags34;
        shot.Spray4C = shooter.Col3C;
        shot.Spray54 = 0;
        (shot.SprayDirX, shot.SprayDirY) = Direction(a.Angle, a.FacingLeft);
        SprayOne(shot, 0);
        shot.Flags |= 2;
    }

    /// <summary>FUN_02170B84(entry, shot +0x2C, shot): an object at +0x34 ± a random 0…6 − 3 px in x then y (FUN_02031070 %
    /// 7), facing +0x52, motion +0x40 / +0x44 by +0x54, args flags 0, +0x25 = +0x51; p34 = +0x48 &amp; 0xFFFF | 0x1000, p3C =
    /// +0x4C &amp; 0xFFFF | 0x800. With the shooter: FUN_0216E820 and the shooter's node group (vfunc 0x94); FUN_0216EB8C;
    /// FUN_0216EC88(obj, shot, gravity off, 0, 0); move velocity = shot speed · direction &gt;&gt; 8; +0x78 |= 0x130000; object
    /// +0x30 = the shot; age 0.</summary>
    private void SprayOne(BattleShot s, int i)
    {
        int x = s.SprayX + ((int)BattleDiv.UMod(_host.Random.Next(), 7) - 3) * 0x100;
        int y = s.SprayY + ((int)BattleDiv.UMod(_host.Random.Next(), 7) - 3) * 0x100;
        if (s.Shooter is not { } shooter) return;
        var a = new BattleShotArgs
        {
            X = x, Y = y, FacingLeft = s.Spray52, Byte25 = s.Spray51, Flags = 0,
            Motion = s.Spray54 == 0 ? s.SprayMotion40 : s.SprayMotion44,
        };
        var obj = MakeObject(shooter, a, (s.Spray48 & 0xFFFF) | 0x1000, (s.Spray4C & 0xFFFF) | 0x800);
        s.SprayObjs![i] = obj;
        if (obj is null) return;
        s.SprayAge![i] = 0;
        Bind(obj, shooter, s.Parent);
        CopyGroup(obj, shooter);
        PlayCreated(obj);                                                                // FUN_0216EB8C
        MoveSetup(obj, s, true, false, false);
        var m = obj.Move!;
        m.Vx = Vel(s.Speed, s.SprayDirX);
        m.Vy = Vel(s.Speed, s.SprayDirY);
        obj.Col!.Flags78 |= 0x30000;
        obj.Col.Flags78 |= 0x100000;
        obj.Data30 = s;
    }

    /// <summary>0x02170A00: +0x50 +1; the shooter gone (+0x2C &amp; 9) → forgotten, end. Each object: removed when it is
    /// being destroyed by a hit (object +0x2C bit 8) or its age (before +1) passes 0x18. Life +0x18 = 0 → alive while any
    /// object was. Else every third frame (+0x50 % 3 = 0) a new object in the first free entry (+0x54 flips); life −1.</summary>
    private bool StepSpray(BattleShot s)
    {
        s.Spray50++;
        if (s.Shooter is { } sh && (sh.Flags2C & 9) != 0) { s.Shooter = null; return false; }
        bool none = true;
        var objs = s.SprayObjs!;
        var age = s.SprayAge!;
        for (int i = 0; i < 0x20; i++)
        {
            if (objs[i] is not { } o) continue;
            none = false;
            if ((o.Flags2C & 8) != 0 || age[i]++ > 0x18)
            {
                _objs.Remove(o);
                objs[i] = null;
            }
        }
        if (s.Life == 0) return !none;
        if (s.Spray50 % 3 == 0)
            for (int i = 0; i < 0x20; i++)
                if (objs[i] is null)
                {
                    SprayOne(s, i);
                    s.Spray54 ^= 1;
                    break;
                }
        s.Life--;
        return true;
    }

    /// <summary>0x02170B2C: every object removed (FUN_02083648), the slot cleared.</summary>
    private void DestroySpray(BattleShot s)
    {
        if (s.SprayObjs is not { } objs) return;
        for (int i = 0; i < objs.Length; i++)
            if (objs[i] is { } o) { _objs.Remove(o); objs[i] = null; }
        s.SprayObjs = null;
        FreePoolSlot(s);
    }
}
