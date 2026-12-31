namespace Jus.Game.Scenes.Ov06;

/// <summary>One entry of a segment-pool slot (8 bytes: +0 the object, +4 u16 age / history index, +6 flags: bit 0 live,
/// 1 kept (no contact / age removal), 2 not carried with the shooter, 3 no velocity update).</summary>
public sealed class BattleShotSegment
{
    public BattleObj? Obj;
    public short Age;
    public byte Flags;
    public bool Live => (Flags & 1) != 0;
}

/// <summary>The segment family's fields of a shot (struct at shot +0x2C, "ctx" in the comments: ctx +n = shot +0x2C + n).</summary>
public sealed partial class BattleShot
{
    /// <summary>+0x2C (ctx +0): the shooter, forgotten once it is being destroyed (FUN_0216CE38).</summary>
    public BattleObj? SegShooter;
    /// <summary>The object the shot was fired by, kept for the port's resource lookups (the original creates the segment
    /// nodes from the motion id alone, FUN_02010BB4) and for its record table (see <see cref="BattleShotManager"/>).</summary>
    internal BattleObj? SegCreator;
    /// <summary>+0x30 (ctx +4): the segment-pool slot's 32 entries.</summary>
    public BattleShotSegment[]? Segments;
    /// <summary>+0x34 (ctx +8): the segment task (0xA7000) is asleep (FUN_020282F4).</summary>
    public bool SegTaskAsleep;
    internal int SegTask;                       // which task callback: 0 FUN_0216CE6C, 14 FUN_0216CEEC, 5 FUN_0216CFA4
    /// <summary>+0x38 / +0x3C (ctx +0xC / +0x10): the offset from the shooter (args +0xC / +0x10).</summary>
    public int SegOffX, SegOffY;
    /// <summary>+0x40 / +0x44 (ctx +0x14 / +0x18): the shooter's position when last read.</summary>
    public int SegShooterX, SegShooterY;
    /// <summary>+0x48 / +0x4A (ctx +0x1C / +0x1E): the direction (FUN_0216E898(angle, 0)), y made positive.</summary>
    public short SegDirX, SegDirY;
    /// <summary>+0x4C (ctx +0x20): bit 2 the next segment stands still, bit 3 stopped (type 14), bit 4 hit (type 14),
    /// bit 5 the head hit its shooter's player (type 5).</summary>
    public byte SegFlags;
    /// <summary>+0x4D (ctx +0x21): frames (types 2 / 5 / 23 / 25 count it; FUN_0216C5F0 writes the motion frame).</summary>
    public byte SegFrames;
    /// <summary>+0x4E (ctx +0x22): segments made.</summary>
    public byte SegCount;
    /// <summary>+0x4F (ctx +0x23): the fade step (FUN_0216CD9C).</summary>
    public byte SegFade;
    /// <summary>+0x50 / +0x54 (ctx +0x24 / +0x28): the shooter's collision +0x34 / +0x3C.</summary>
    public uint SegP34, SegP3C;
    /// <summary>+0x58 / +0x5A (ctx +0x2C / +0x2E): the distance left to the next segment.</summary>
    public short SegAccX, SegAccY;
    /// <summary>+0x5C / +0x5E (ctx +0x30 / +0x32): the distance between segments (0x18 px · direction).</summary>
    public short SegStepX, SegStepY;
    /// <summary>+0x60 (ctx +0x34): the angle; +0x61 / +0x62 (ctx +0x35 / +0x36): the x sign (−1 facing left) and the
    /// y sign; +0x63 (ctx +0x37): args +0x25.</summary>
    public byte SegAngle;
    public sbyte SegSignX, SegSignY;
    public byte SegByte63;
    /// <summary>+0x64 (type 23): which motion the next segment plays (index into ov06 0x021716BC).</summary>
    public byte SegToggle;
    /// <summary>+0x64 (type 5): the path history (a 0x604-byte slot of pool +0x27C4: 0x80 × {x, y, angle}); +0x68 its
    /// write index.</summary>
    public (int X, int Y, int Angle)[]? SegHistory;
    public byte SegHistIndex;
    /// <summary>+0x14: the shooter's pad device (FUN_02158470: *(track +0x78) = chara +0x1C's first word); its current
    /// word (device +0x18 + 4·+0x70, game pad layout) is what FUN_02170828 reads. Null when the shot was not returned
    /// to a character's note track (the pool entry is zeroed by FUN_0216B220).</summary>
    public Func<uint>? Pad;
}

/// <summary>
/// The segment family of BattleObjShot.cpp (ov06): a shot made of up to 32 objects in a slot of the shot manager's
/// segment pool (+0x1E7C, 9 slots of 0x108 bytes, shared with type 24), created by FUN_0216B514, each one by
/// FUN_0216C5F0, moved with the shooter by a task at 0xA7000 (FUN_0216CE6C / FUN_0216CEEC / FUN_0216CFA4), stepped by
/// FUN_0216C958 and faded by FUN_0216CD9C once the end is requested; destroyed by FUN_0216C55C (FUN_0216C5BC for type 5).
/// <list type="bullet">
/// <item>1, 3, 4 (create 0x0216B4F4, update 0x0216BA2C): a new segment (record +0x10) every 0x18 px of travel.</item>
/// <item>2 (0x0216B514, 0x0216BB08): at most record +0x1C + 1 segments, the last one record +0x18; its life counts.</item>
/// <item>5 (0x0216B910, 0x0216BE0C): a snake steered with the pad (shot +0x14) whose body follows the head's path
/// (FUN_0216C028), 12 segments.</item>
/// <item>14 (0x0216B768, 0x0216BC24): a head running on the floor with gravity and the edge stop; segments trail it.</item>
/// <item>23 (0x0216B9B0, 0x0216C328): as 1, alternating the motions record +0x10 / +0x18 (ov06 0x021716BC).</item>
/// <item>25 (0x0216B9D8, 0x0216C430; translated 2026-12-16, <see cref="StepTrailStill"/>): a trail that stays where it
/// was laid; the only record is bc_b_02 13, fired by motion 0x7422B. Its update walks 32 entries from r4, which is the
/// new entry on a frame that adds one, slot + 0x100 when all 32 are in use, or FUN_0216AF04's r4 = 0x199 (0x0216AF2C)
/// when no segment is due. The walk from a new entry runs past the slot into the next pool slot, whose entries (another
/// shot's, or zeros) are stepped as the original does; reading at 0x199 is a data abort (no MPU region covers it, crt0
/// 0x02000A6C), so the port stops the game there (<see cref="IBattleShotHost.Abort"/>). The halfword countdown +0x58 is
/// not refilled once all 32 entries are in use, so it wraps positive about 37 frames after firing and reaches that path;
/// motion 0x7422B ends the shot 16 frames after firing it (note commands 2 at frame 53, 3 at frame 69). Only a walk past
/// the last pool slot (into the type-5 path buffers +0x27C4) is not modelled; it needs all 9 slots in use.</item>
/// </list>
/// The node rotations (FUN_02023738 by the angle / the path) are drawn (BattleShotRotation.cs), the fade's node
/// scale (FUN_02023700 with the .bss table 0x02172A48) too, and the entries take the shooter's node group (vfunc 0x94, see
/// BattleShotManager.CopyGroup), all since 2026-12-16.
/// </summary>
public sealed partial class BattleShotManager
{
    private int _historySlots = 4;                                                   // pool +0x27C4: 4 × 0x604

    private static bool SegmentType(int t) => t is 1 or 2 or 3 or 4 or 5 or 14 or 23 or 25;

    /// <summary>FUN_0216A8F0 (what the CPU reads from a note-track slot, IBattleAiWorld.Shot): FUN_0216A910's object,
    /// else the first entry of the shot's pool slot (FUN_0216B4E8: **(shot +0x30)).</summary>
    public static BattleObj? CpuObject(BattleShot s)
    {
        if (ObjectOf(s) is { } o) return o;
        if (s.Segments is { } segs) return segs[0].Obj;
        if (s.SprayObjs is { } spray) return spray[0];
        return null;
    }

    private bool CreateSegments(BattleShot shot, BattleObj shooter, ref BattleShotArgs a, out BattleShot? result)
    {
        result = null;
        switch (shot.Type)
        {
            case 1: case 3: case 4:                                                     // 0x0216B4F4
                if (!SegmentBase(shot, shooter, ref a)) return true;
                shot.Flags |= 2;
                break;
            case 2:                                                                     // 0x0216B514
                if (!SegmentBase(shot, shooter, ref a)) return true;
                break;
            case 5: if (!CreateSnake(shot, shooter, ref a)) return true; break;
            case 14: if (!CreateCrawler(shot, shooter, ref a)) return true; break;
            case 23:                                                                    // 0x0216B9B0
                if (!SegmentBase(shot, shooter, ref a)) return true;
                shot.Flags |= 2;
                shot.SegToggle = 0;
                break;
            case 25:                                                                    // 0x0216B9D8
                if (!SegmentBase(shot, shooter, ref a))
                {
                    // the create ignores FUN_0216B514's result and reads shot +0x30 (0) + 6
                    _host.Abort("shot type 25 with the segment pool full: 0x0216B9D8 reads entry flags at address 6 (data abort)");
                    return true;
                }
                shot.Flags |= 2;
                foreach (var e in shot.Segments!) if (e.Live) e.Flags |= 4;
                shot.SegTaskAsleep = true;                                              // FUN_020282F4(task)
                break;
            default: return false;
        }
        result = shot;                                                                  // the creators return the shot
        return true;
    }

    private bool StepSegments(BattleShot s) => s.Type switch
    {
        1 or 3 or 4 => StepTrail(s),
        2 => StepCounted(s),
        5 => StepSnake(s),
        14 => StepCrawler(s),
        23 => StepAlternating(s),
        25 => StepTrailStill(s),
        _ => false,
    };

    /// <summary>
    /// FUN_0216B514(shot, shooter, args): +0x2C = the shooter, +0x4E = 0, the first free slot of the segment pool (none:
    /// pool +0x100 |= 2 and the shot runs with +0x30 = 0, which its update reads as a slot at address 0 — the port makes
    /// no shot); the direction FUN_0216E898(angle, 0) with y made positive (+0x62 = its sign), +0x38 = args +0xC / +0x10,
    /// +0x61 = −1 facing left else 1, +0x4F = 0, +0x60 = the angle, +0x40 = the shooter's position, +0x5C / +0x5E =
    /// direction · 0x1800 &gt;&gt; 8, +0x58 / +0x5A = 0, +0x63 = args +0x25, +0x50 / +0x54 = the shooter's collision +0x34 /
    /// +0x3C; the task (FUN_02026F94, callback FUN_0216CE6C, priority 0xA7000); with record +0x14 a standing segment of that
    /// motion in entry 1 (+0x4C bit 2 while it is made), then the head (args motion = record +0xC) in entry 0.
    /// </summary>
    private bool SegmentBase(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        if (!TakePoolSlot(shot))
        {
            if (_logged.Add(-1001)) _host.Log("Battle: segment shot with the pool full (the original then reads a slot at 0); no shot");
            shot.Flags |= 8;
            return false;
        }
        shot.SegShooter = shooter;
        shot.SegCreator = shooter;
        shot.SegCount = 0;
        shot.Segments = [.. Enumerable.Range(0, 0x20).Select(_ => new BattleShotSegment())];
        var (dx, dy) = Direction(a.Angle, false);
        shot.SegDirX = dx;
        if (dy < 0) { shot.SegSignY = -1; shot.SegDirY = (short)-dy; }
        else { shot.SegSignY = 1; shot.SegDirY = dy; }
        shot.SegOffX = a.OffX; shot.SegOffY = a.OffY;
        shot.SegSignX = a.FacingLeft ? (sbyte)-1 : (sbyte)1;
        shot.SegFade = 0;
        shot.SegAngle = a.Angle;
        var m = shooter.Move!;
        shot.SegShooterX = m.X; shot.SegShooterY = m.Y;                                 // FUN_0216B740
        shot.SegStepX = (short)((uint)(shot.SegDirX * 0x1800) >> 8);
        shot.SegStepY = (short)((uint)(shot.SegDirY * 0x1800) >> 8);
        shot.SegAccX = shot.SegAccY = 0;
        shot.SegByte63 = a.Byte25;
        shot.SegP34 = shooter.Col!.Flags34;
        shot.SegP3C = shooter.Col3C;
        shot.SegTask = 0;
        shot.SegTaskAsleep = false;
        if (shot.Rec.Effect14 != 0)
        {
            shot.SegFlags |= 4;
            SegmentMake(shot, 1, shot.Rec.Effect14);
            shot.SegCount++;
            shot.SegFlags &= unchecked((byte)~4);
        }
        SegmentMake(shot, 0, shot.Rec.Motion);
        shot.SegCount++;
        return true;
    }

    /// <summary>
    /// FUN_0216C5F0(entry, ctx, shooter, shot, motion): the object FUN_02083624(FUN_0216CB04, …, ctx +0x24 &amp; 0xFFFF |
    /// 0x1000, ctx +0x28 &amp; 0xFFFF) — FUN_0216CB04 makes the node (draw priority 0x8A000, shown, facing left when ctx +0x35 =
    /// −1, object +0x39 = ctx +0x37) at the shooter's last position + (offset x · sign, offset y); failure sets shot +0x26
    /// bit 8. Age 0; with a shooter FUN_0216E820 (parent shot +0x28); the motion plays; the previous position = that point
    /// and the current one = it − (+0x58 · x sign, +0x5A · y sign). Over the live entries the new motion takes each one's
    /// time (vfunc 0xA0 → vfunc 0xB8; ctx +0x21 = the frame) and its draw priority becomes the highest one + 0x1000 (from
    /// 0x8A000; above 0xFE000 back to 0x8A000). Unless ctx +0x20 bit 2: ctx +0x2C += ctx +0x30 (both axes) and the velocity
    /// = sign · speed · direction &gt;&gt; 8; otherwise vx = 0 and entry flags |= 2 | 8. FUN_0216EC88(obj, shot, gravity off,
    /// 0, 0); record flag 0x1000 clear → +0x78 |= 0x30000, else +0x78 &amp;= ~0x30000 and FUN_0207D11C(col, 1); +0x78 |=
    /// 0x100000; move friction (+0x3C u16) = 0; the entry is live; object +0x30 = the shot.
    /// </summary>
    private void SegmentMake(BattleShot s, int index, int motion)
    {
        var e = s.Segments![index];
        var res = s.SegCreator!;
        int x = s.SegOffX * s.SegSignX + s.SegShooterX, y = s.SegShooterY + s.SegOffY;
        var a = new BattleShotArgs { X = x, Y = y, Motion = motion, FacingLeft = s.SegSignX == -1, Byte25 = s.SegByte63 };
        // without a shooter (forgotten) the original leaves collision +0x6C at 0; the port keeps the creator's record table
        var obj = _objs.Create(o => InitObject(o, res, a), (s.SegP34 & 0xFFFF) | 0x1000, 0, s.SegP3C & 0xFFFF, 0, res.Works, _ => (x, y));
        e.Obj = obj;
        if (obj is null) { s.Flags |= 8; return; }
        e.Age = 0;
        if (s.SegShooter is { } sh) { Bind(obj, sh, s.Parent); CopyGroup(obj, sh); }    // FUN_0216E820, vfunc 0x94
        PlayCreated(obj);                                                               // FUN_0207A878, FUN_02023894 + vfunc 0x6C
        var m = obj.Move!;
        int px = m.X, py = m.Y;
        m.PrevX = m.X; m.PrevY = m.Y;
        m.X = px - s.SegAccX * s.SegSignX;
        m.Y = py - s.SegAccY * s.SegSignY;
        var node = obj.Node as BattleShotNode;
        if (s.SegAngle != 0 && node is not null)                                        // 0x0216CB04: FUN_02023738
            node.Rotation = s.SegSignX == -1 ? s.SegAngle * -0x100 : s.SegAngle << 8;
        int prio = 0x8A;
        foreach (var other in s.Segments)
        {
            if (!other.Live || other.Obj?.Node is not BattleShotNode on) continue;
            int t = on.Sprite.Frame;                                                    // vfunc 0xA0 (time, frames)
            node?.SetFrame(t);                                                   // vfunc 0xB8
            s.SegFrames = (byte)t;
            int p = on.DrawPrio ?? 0x8A000;                                             // FUN_0216B750: drawable +6 << 4
            if (prio * 0x1000 < p) prio = (p >> 12) & 0xFF;
        }
        prio = (prio + 1) & 0xFF;
        if (prio > 0xFE) prio = 0x8A;
        if (node is not null) node.DrawPrio = prio << 12;                               // FUN_021512BC
        if ((s.SegFlags & 4) == 0)
        {
            s.SegAccX = (short)(s.SegAccX + s.SegStepX);
            s.SegAccY = (short)(s.SegAccY + s.SegStepY);
            m.Vx = SVel(s.SegSignX, s.Speed, s.SegDirX);
            m.Vy = SVel(s.SegSignY, s.Speed, s.SegDirY);
        }
        else
        {
            m.Vx = 0;
            e.Flags |= 10;
        }
        MoveSetup(obj, s, true, false, false);
        var col = obj.Col!;
        if ((s.Rec.Flags & 0x1000) == 0) col.Flags78 |= 0x30000;                        // FUN_0216B8F4(obj, 1)
        else
        {
            col.Flags78 &= 0xFFFCFFFF;
            col.PassFloors(true);
        }
        col.Flags78 |= 0x100000;
        m.FrictionX = m.FrictionY = 0;
        e.Flags |= 1;
        obj.Data30 = s;
    }

    /// <summary>sign · speed · d &gt;&gt; 8 (s8 · u16 · s16 in unsigned arithmetic, logical shift, low 16 bits).</summary>
    private static short SVel(sbyte sign, ushort speed, short d) => (short)((uint)(sign * speed * d) >> 8);

    /// <summary>The step of one frame along an axis: (speed · d · 0x100) &gt;&gt; 16 (as the updates compute it).</summary>
    private static int SegStep(ushort speed, short d) => (int)((uint)(speed * d) << 8) >> 16;

    /// <summary>FUN_0216CE38(ctx): a shooter being destroyed (+0x2C bit 0) is forgotten and the task sleeps.</summary>
    private static void SegForget(BattleShot s)
    {
        if (s.SegShooter is not { } sh || (sh.Flags2C & 1) == 0) return;
        s.SegShooter = null;
        s.SegTaskAsleep = true;
    }

    /// <summary>The first free entry (flags bit 0 clear), or −1.</summary>
    private static int FreeEntry(BattleShot s)
    {
        for (int i = 0; i < 0x20; i++) if (!s.Segments![i].Live) return i;
        return -1;
    }

    /// <summary>FUN_0216CD9C(shot, ctx): with the end requested (+0x26 bit 0): past fade step 4 the shot ends (false);
    /// otherwise the step +1 and every live entry's node gets scale y = 0x02172A48[step] (FUN_02023700; x stays) and its
    /// move velocity +0x24 / +0x26 = 0. True otherwise. The table is .bss filled by the static initialiser FUN_02171A04
    /// with FUN_02153EB0(float) = trunc(f · 4096.0f) (FUN_0200C9E4 multiply, FUN_0200C8E0 truncating convert) of 1.0,
    /// 0.8, 0.6, 0.4, 0.2, 0.</summary>
    private static bool SegFadeStep(BattleShot s)
    {
        if ((s.Flags & 1) == 0) return true;
        if (s.SegFade > 4) return false;
        s.SegFade++;
        foreach (var e in s.Segments!)
        {
            if (!e.Live) continue;
            (e.Obj?.Node as BattleShotNode)?.SetScaleY(SegFadeScale[s.SegFade]);
            if (e.Obj?.Move is { } m) { m.Vx = 0; m.Vy = 0; }
        }
        return true;
    }

    /// <summary>0x02172A48 as FUN_02171A04 fills it.</summary>
    private static readonly int[] SegFadeScale = [0x1000, 0xCCC, 0x999, 0x666, 0x333, 0];

    /// <summary>FUN_0216CD10(shot, ctx): with a shooter, delta = its position − ctx +0x14 and ctx +0x14 = its position;
    /// then FUN_0216C958 on every live entry. Without a shooter the delta is an uninitialised stack pair in the original;
    /// the port uses 0.</summary>
    private void SegMove(BattleShot s)
    {
        int dx = 0, dy = 0;
        if (s.SegShooter?.Move is { } m)
        {
            dx = m.X - s.SegShooterX; dy = m.Y - s.SegShooterY;
            s.SegShooterX = m.X; s.SegShooterY = m.Y;
        }
        else if (_logged.Add(-1002)) _host.Log("Battle: segment shot without its shooter (FUN_0216CD10 reads an uninitialised delta); 0 used");
        foreach (var e in s.Segments!)
            if (e.Live) SegEntryStep(s, e, dx, dy);
    }

    /// <summary>
    /// FUN_0216C958(shot, entry, ctx, delta): unless entry bit 3 the velocity = sign · speed · direction &gt;&gt; 8; unless
    /// bit 2 the position + delta (current only, FUN_0216CAF0). Unless bit 1: a stage contact (+0x78 &amp; 0xF) with record
    /// flag 0x1000, collision +0x38 bit 0 or a record with +0x18 bit 0 (FUN_0216EE14) removes it; object +0x2C bit 3, or
    /// else the age (before +1) above 0x20, removes it. x below 0x100 or above 0x3FF00 removes it. Removal: bit 0 cleared,
    /// FUN_02083648.
    /// </summary>
    private void SegEntryStep(BattleShot s, BattleShotSegment e, int dx, int dy)
    {
        var obj = e.Obj!;
        var col = obj.Col!;
        var m = col.Move;
        if ((e.Flags & 8) == 0)
        {
            m.Vx = SVel(s.SegSignX, s.Speed, s.SegDirX);
            m.Vy = SVel(s.SegSignY, s.Speed, s.SegDirY);
        }
        if ((e.Flags & 4) == 0) { m.X += dx; m.Y += dy; }
        if ((e.Flags & 2) == 0 && (col.Flags78 & 0xF) != 0
            && ((s.Rec.Flags & 0x1000) != 0 || (col.Flags38 & 1) != 0 || obj.Records.Any(r => (r.Flags18 & 1) != 0)))
        {
            SegRemove(e);
            return;
        }
        if (((obj.Flags2C & 8) != 0 || e.Age++ > 0x20) && (e.Flags & 2) == 0)
        {
            SegRemove(e);
            return;
        }
        if (m.X < 0x100 || m.X > 0x3FF00) SegRemove(e);
    }

    private void SegRemove(BattleShotSegment e)
    {
        e.Flags &= 0xFE;
        if (e.Obj is { } o) _objs.Remove(o);
    }

    // ---- types 1 / 3 / 4, 2, 23

    /// <summary>The spawn test of 0x0216BA2C / 0x0216C328: +0x58 / +0x5A −= the frame's step; a new segment when either
    /// would go below 0 with one more step.</summary>
    private static bool SegAdvance(BattleShot s)
    {
        int sx = SegStep(s.Speed, s.SegDirX), sy = SegStep(s.Speed, s.SegDirY);
        s.SegAccX = (short)(s.SegAccX - sx);
        s.SegAccY = (short)(s.SegAccY - sy);
        return s.SegAccX - sx < 0 || s.SegAccY - sy < 0;
    }

    /// <summary>0x0216BA2C (types 1, 3, 4): FUN_0216CE38; the end requested → FUN_0216CD9C; else a new segment of record
    /// +0x10 in the first free entry when due (<see cref="SegAdvance"/>), FUN_0216CD10, true.</summary>
    private bool StepTrail(BattleShot s)
    {
        SegForget(s);
        if ((s.Flags & 1) != 0) return SegFadeStep(s);
        if (SegAdvance(s) && FreeEntry(s) is var i and >= 0) SegmentMake(s, i, s.Rec.Value10);
        SegMove(s);
        return true;
    }

    /// <summary>0x0216BB08 (type 2): +0x4D +1; FUN_0216CE38; the end requested → FUN_0216CD9C; +0x58 / +0x5A −= the step;
    /// while +0x4E ≤ record +0x1C and +0x58 &lt; 0 a new segment in the first free entry (the one at +0x4E = record +0x1C
    /// plays record +0x18, the others +0x10), +0x4E +1; FUN_0216CD10, true.</summary>
    private bool StepCounted(BattleShot s)
    {
        s.SegFrames++;
        SegForget(s);
        if ((s.Flags & 1) != 0) return SegFadeStep(s);
        s.SegAccX = (short)(s.SegAccX - SegStep(s.Speed, s.SegDirX));
        s.SegAccY = (short)(s.SegAccY - SegStep(s.Speed, s.SegDirY));
        if (s.SegCount <= s.Rec.Next1C && s.SegAccX < 0 && FreeEntry(s) is var i and >= 0)
        {
            SegmentMake(s, i, s.SegCount == s.Rec.Next1C ? s.Rec.Value18 : s.Rec.Value10);
            s.SegCount++;
        }
        SegMove(s);
        return true;
    }

    /// <summary>0x0216C328 (type 23): as 0x0216BA2C with +0x4D +1; a new segment plays record word +0x10 + 4 · ov06
    /// 0x021716BC[+0x64] and flips +0x64 (only when a free entry was found).</summary>
    private bool StepAlternating(BattleShot s)
    {
        s.SegFrames++;
        SegForget(s);
        if ((s.Flags & 1) != 0) return SegFadeStep(s);
        if (SegAdvance(s) && FreeEntry(s) is var i and >= 0)
        {
            if (_host.SegmentMotionIndex(s.SegToggle) is not { } k)
            {
                if (_logged.Add(-1023)) _host.Log("Battle: shot type 23 without ov06 table 0x021716BC (re-run jus extract); no segment");
            }
            else
            {
                SegmentMake(s, i, RecordWord(s.Rec, 0x10 + 4 * k));
                s.SegToggle ^= 1;
            }
        }
        SegMove(s);
        return true;
    }

    /// <summary>
    /// 0x0216C430 (type 25): +0x4D +1; FUN_0216CE38; the end requested → FUN_0216CD9C. Else the spawn test of
    /// <see cref="SegAdvance"/>. A new segment goes in the first free entry (FUN_0216C5F0 with record +0x10, then entry
    /// flags |= 4), and r4 = that entry, or slot + 0x100 when all 32 are in use. Then 32 entries are walked from r4
    /// (0x0216C510…0x0216C54C), each live one through FUN_0216C958(shot, entry, ctx, (0, 0)); there is no FUN_0216CD10,
    /// so the older entries are not stepped. With no new segment due, r4 is still FUN_0216AF04's r4 = 0x999 − 0x800 =
    /// 0x199 (0x0216AF2C), and the first read <c>ldrb r0,[r4,#6]</c> is outside every MPU region crt0 0x02000A6C sets up
    /// (I/O 0x04000000, main 0x02000000, 0x027E0000, cartridge, DTCM, ITCM 0x01000000–0x01FFFFFF, BIOS, 0x027FF000):
    /// a data abort.
    /// </summary>
    private bool StepTrailStill(BattleShot s)
    {
        s.SegFrames++;
        SegForget(s);
        if ((s.Flags & 1) != 0) return SegFadeStep(s);
        if (!SegAdvance(s))
        {
            _host.Abort("shot type 25 without a new segment: 0x0216C430 reads entry flags at 0x199 + 6 (data abort)");
            return true;
        }
        int start = FreeEntry(s);
        if (start >= 0)
        {
            SegmentMake(s, start, s.Rec.Value10);
            s.Segments![start].Flags |= 4;
        }
        else start = 0x20;
        for (int j = start; j < start + 0x20; j++) WalkPoolEntry(s, j);
        return true;
    }

    /// <summary>
    /// Entry <paramref name="j"/> of the type-25 walk, counted in 8-byte steps from the start of the shot's pool slot:
    /// 0..31 its own entries; 32 the slot's last 8 bytes (+0x100 holds the in-use flags, +0x101…+0x107 are never written
    /// and the slot is zero-filled on release, so its flag byte +0x106 is 0); from 33 on the next slot's entries (slots are
    /// 0x108 bytes), live when another segment-family or type-24 shot owns that slot, and stepped by FUN_0216C958 with
    /// this shot's context. Past the last slot the walk reads pool +0x27C4 (the type-5 path buffers); that is not
    /// modelled.
    /// </summary>
    private void WalkPoolEntry(BattleShot s, int j)
    {
        if (j < 0x20)
        {
            var e = s.Segments![j];
            if (e.Live) SegEntryStep(s, e, 0, 0);
            return;
        }
        if (j == 0x20) return;
        int next = s.PoolSlot + 1, k = j - 0x21;
        if (next >= _poolSlots.Length)
        {
            if (_logged.Add(-1025)) _host.Log("Battle: shot type 25 in the last pool slot walks past the pool (+0x27C4, the type-5 path buffers); not modelled");
            return;
        }
        if (_poolSlots[next] is not { } o) return;                                       // zero-filled
        if (o.Segments is { } segs)
        {
            if (segs[k].Live) SegEntryStep(s, segs[k], 0, 0);
        }
        else if (o.SprayObjs is { } objs && objs[k] is { } obj)
        {
            // FUN_02170B84 sets only bit 0 of a type-24 entry; its age is the same s16 at +4
            var e = new BattleShotSegment { Obj = obj, Age = o.SprayAge![k], Flags = 1 };
            SegEntryStep(s, e, 0, 0);
            o.SprayAge[k] = e.Age;
            if (!e.Live) objs[k] = null;
        }
    }

    /// <summary>The record's u32 at <paramref name="offset"/> (+0x10 / +0x14 / +0x18 are the motion words).</summary>
    private static int RecordWord(BattleShotRecord r, int offset) => offset switch
    {
        0xC => r.Motion,
        0x10 => r.Value10,
        0x14 => r.Effect14,
        0x18 => r.Value18,
        0x1C => (byte)r.Next1C | (byte)r.Next1D << 8 | (ushort)r.Next1E << 16,
        _ => 0,
    };

    // ---- type 14

    /// <summary>
    /// 0x0216B768(shot, shooter, args): y = the shooter's; x is kept within the shooter's floor (collision +0x88 / +0x8C:
    /// below its left end → left end + 4 px, beyond its right end → right end − 4 px); a blocked point (FUN_020836B4 one px
    /// above it) is pushed out of the wall (FUN_0216E780); the offset is rebuilt from the point (args +0xC = x − shooter x,
    /// mirrored facing left; +0x10 = 0), then FUN_0216B514. The task is FUN_0216CEEC, +0x64 = the slot; the head (entry 0)
    /// is kept (flags | 2 | 4), loses collision +0x3C bit 0x800 (FUN_0207D020), runs with gravity and the edge stop
    /// (FUN_0216EC88(head, shot, 0, 1, record flag 0x100)) and with the stage contact (+0x78 &amp;= ~0x130000); +0x26 |= 2.
    /// </summary>
    private bool CreateCrawler(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        var sm = shooter.Move!;
        a.Y = sm.Y;
        if (_host.Edges(shooter.Col!) is { } ed)
        {
            int left = sm.X - ed.Left, right = sm.X + ed.Right;
            if (a.X < left) a.X = left + 0x400;
            else if (right < a.X) a.X = right - 0x400;
        }
        else if (_logged.Add(-2)) _host.Log("Battle: shot 0x0216B768 without collision +0x88 / +0x8C; x kept");
        if (!_host.PointClear(a.X, a.Y - 0x100)) a.X = WallPush(shooter, a.X, a.Y);
        if (!a.FacingLeft) { a.OffX = a.X - sm.X; a.OffY = a.Y - sm.Y; }
        else { a.OffX = sm.X - a.X; a.OffY = sm.Y - a.Y; }
        if (!SegmentBase(shot, shooter, ref a)) return false;
        shot.SegTask = 14;
        var head = shot.Segments![0];
        head.Flags |= 2;
        head.Flags |= 4;
        shot.Flags |= 2;
        if (head.Obj is not { } ho) return true;
        ho.ClearCol3CBits(0x800);
        MoveSetup(ho, shot, false, true, (shot.Rec.Flags & 0x100) != 0);
        ho.Col!.Flags78 &= 0xFFFCFFFF;                                                  // FUN_0216B8F4(head, 0)
        ho.Col.Flags78 &= 0xFFEFFFFF;
        return true;
    }

    /// <summary>
    /// 0x0216BC24 (type 14): FUN_0216CE38; unless +0x4C bit 4, a new hit of the head (FUN_0216ED30) plays the hit motion
    /// (FUN_0216EC18(head, shot, 1): the props reset first), +0x4C |= 0x18, every live entry's vx = 0, +0x26 |= 0x80. The
    /// end requested → FUN_0216CD9C. Stopped (+0x4C bit 3) → true. The head standing (vx = 0), at a wall (+0x78 4 / 8) or the
    /// life (+0x18, before −1) below 0 → every vx = 0, +0x4C |= 8, true. Else +0x58 −= the step; below 0 a new segment of
    /// record +0x10 in the first free entry, kept (| 2), +0x4E +1; FUN_0216CD10, true. The original keeps reading the head
    /// after FUN_0216C958 removed it (x out of 0x100…0x3FF00); the port then stops the shot.
    /// </summary>
    private bool StepCrawler(BattleShot s)
    {
        SegForget(s);
        var head = s.Segments![0].Obj!;
        if ((head.Flags2C & 1) != 0)
        {
            if (_logged.Add(-1014)) _host.Log("Battle: shot type 14 after its head was removed (the original reads the freed object); stopped");
            s.SegFlags |= 8;
            return (s.Flags & 1) == 0 || SegFadeStep(s);
        }
        if ((s.SegFlags & 0x10) == 0 && NewHit(head))
        {
            if ((s.Flags & 0x10) != 0)
            {
                PlayOn(head, s.Rec.Value18, true);                                      // FUN_0216EC18, third argument 1
                s.Flags &= unchecked((ushort)~0x10);
            }
            s.SegFlags |= 0x18;
            StopAll(s);
            s.Flags |= 0x80;
        }
        if ((s.Flags & 1) != 0) return SegFadeStep(s);
        if ((s.SegFlags & 8) != 0) return true;
        var hc = head.Col!;
        if (hc.Move.Vx == 0 || (hc.Flags78 & 4) != 0 || (hc.Flags78 & 8) != 0 || s.Life-- < 0)
        {
            StopAll(s);
            s.SegFlags |= 8;
            return true;
        }
        s.SegAccX = (short)(s.SegAccX - SegStep(s.Speed, s.SegDirX));
        if (s.SegAccX < 0 && FreeEntry(s) is var i and >= 0)
        {
            SegmentMake(s, i, s.Rec.Value10);
            s.Segments[i].Flags |= 2;
            s.SegCount++;
        }
        SegMove(s);
        return true;
    }

    private static void StopAll(BattleShot s)
    {
        foreach (var e in s.Segments!)
            if (e.Live && e.Obj?.Move is { } m) m.Vx = 0;
    }

    // ---- type 5

    /// <summary>
    /// 0x0216B910(shot, shooter, args): FUN_0216B514, +0x26 |= 2, facing left negates +0x48, +0x5C = 0x1800, +0x68 = 0, the
    /// first free slot of pool +0x27C4 (4 × 0x604; none leaves +0x64 unset in the original — the port makes no shot), the
    /// task FUN_0216CFA4.
    /// </summary>
    private bool CreateSnake(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        if (_historySlots == 0)
        {
            if (_logged.Add(-1005)) _host.Log("Battle: shot type 5 with the history pool full (+0x64 stays unset in the original); no shot");
            shot.Flags |= 8;
            return false;
        }
        if (!SegmentBase(shot, shooter, ref a)) return false;
        shot.Flags |= 2;
        if (a.FacingLeft) shot.SegDirX = (short)-shot.SegDirX;
        shot.SegStepX = 0x1800;
        shot.SegHistIndex = 0;
        _historySlots--;
        shot.SegHistory = new (int, int, int)[0x80];
        shot.SegTask = 5;
        return true;
    }

    /// <summary>
    /// 0x0216BE0C (type 5). Not ended: while +0x4E &lt; 12, +0x58 −= the speed and, when +0x58 − speed &lt; 0, a segment in
    /// the first free entry (the 12th plays record +0x18 and puts the task to sleep, the others record +0x10) standing
    /// still (velocity 0, move +0x34 |= 0x1000), kept (| 2), age 0, +0x4E +1. The pad (FUN_02170828 on shot +0x14): Up /
    /// Down turn +0x4A by ∓0x40, Left / Right +0x48 by ∓0x40. The head (entry 0) with collision +0x40 bit 0, a shooter
    /// and a new hit (FUN_0216ED30) whose +0x158 player nibble is the shooter's own → +0x4C |= 0x20. Then FUN_0216C028.
    /// Ended: unless +0x4C bit 5 and while the life +0x18 is not 0, FUN_0216C028 and life −1; else FUN_0216CD9C.
    /// </summary>
    private bool StepSnake(BattleShot s)
    {
        var slot = s.Segments!;
        SegForget(s);
        if ((s.Flags & 1) == 0)
        {
            if (s.SegCount < 0xC)
            {
                s.SegAccX = (short)(s.SegAccX - s.Speed);
                if (s.SegAccX - s.Speed < 0 && FreeEntry(s) is var i and >= 0)
                {
                    if (s.SegCount == 0xB)
                    {
                        SegmentMake(s, i, s.Rec.Value18);
                        s.SegTaskAsleep = true;                                         // FUN_020282F4
                    }
                    else SegmentMake(s, i, s.Rec.Value10);
                    if (slot[i].Obj?.Move is { } nm)
                    {
                        nm.Vy = 0; nm.Vx = 0;
                        nm.Flags |= 0x1000;
                    }
                    s.SegCount++;
                    slot[i].Flags |= 2;
                    slot[i].Age = 0;
                }
            }
            uint pad = s.Pad?.Invoke() ?? 0;
            if ((pad & 1) != 0) s.SegDirY = (short)(s.SegDirY - 0x40);
            if ((pad & 2) != 0) s.SegDirY = (short)(s.SegDirY + 0x40);
            if ((pad & 8) != 0) s.SegDirX = (short)(s.SegDirX - 0x40);
            if ((pad & 4) != 0) s.SegDirX = (short)(s.SegDirX + 0x40);
            if (slot[0].Obj is { Col: { } hc } head && (hc.Flags40 & 1) != 0 && s.SegShooter is { } sh)
            {
                uint dealt = hc.Dealt158;
                if (NewHit(head) && (dealt & 0xF) == (sh.Col!.Flags34 & 0xF)) s.SegFlags |= 0x20;
            }
            SnakeFollow(s);
            return true;
        }
        if ((s.SegFlags & 0x20) == 0 && s.Life != 0)
        {
            SnakeFollow(s);
            s.Life--;
            return true;
        }
        return SegFadeStep(s);
    }

    /// <summary>
    /// FUN_0216C028(shot, ctx): entries 1…31 that are live and without bit 3 take the path point of their age (previous =
    /// current, current = history[age], the node angle = its angle) and the age +1 (past 0x7F back to 0); the head's
    /// position goes to history[+0x68] (+0x68 +1, past 0x7F back to 0); the direction is normalised (single-precision:
    /// len = (int)(4096 · sqrtf(x² + y²)), FUN_0216C2FC: (d &lt;&lt; 18) / (len / 64), then · 0x100 / 0x1000 toward zero) and
    /// the head's velocity = speed · direction &gt;&gt; 8. The head's node angle: atan2 of the direction (FUN_02023738, <see cref="BattleShotRotation"/>).
    /// </summary>
    private void SnakeFollow(BattleShot s)
    {
        var slot = s.Segments!;
        var hist = s.SegHistory!;
        for (int i = 1; i < 0x20; i++)
        {
            var e = slot[i];
            if (!e.Live || (e.Flags & 8) != 0 || e.Obj?.Move is not { } m) continue;
            var p = hist[e.Age];
            m.PrevX = m.X; m.PrevY = m.Y;
            m.X = p.X; m.Y = p.Y;
            if (e.Obj.Node is BattleShotNode en) en.Rotation = p.Angle;                // FUN_02023738(entry, history +8)
            e.Age++;
            if (e.Age > 0x7F) e.Age = 0;
        }
        var head = slot[0].Obj;
        // history +8 = the head transform's vfunc 0x60: its angle, 0 while it has no rotating transform (0x02024E24)
        if (head?.Move is { } hm) hist[s.SegHistIndex] = (hm.X, hm.Y, (head.Node as BattleShotNode)?.Rotation ?? 0);
        s.SegHistIndex++;
        if (s.SegHistIndex > 0x7F) s.SegHistIndex = 0;
        (s.SegDirX, s.SegDirY) = Normalize(s.SegDirX, s.SegDirY);
        if (head?.Move is { } m0)
        {
            m0.Vx = (short)((uint)(s.Speed * s.SegDirX) >> 8);
            m0.Vy = (short)((uint)(s.Speed * s.SegDirY) >> 8);
        }
        if (head?.Node is BattleShotNode hn)                                            // FUN_02023738(head, atan2 of the direction)
            hn.Rotation = BattleShotRotation.Facing(s.SegDirX, s.SegDirY, s.SegSignX == -1);
    }

    /// <summary>The direction normalisation of FUN_0216C028 / 0x0216DA3C / 0x021706C8: len = (int)(4096f · sqrtf((float)(x·x)
    /// + (float)(y·y))) (FUN_0200C954, FUN_0200BFB4, FUN_0200CB80, FUN_0200C9E4, FUN_0200C8E0), each component through
    /// FUN_0216C2FC ((v &lt;&lt; 18) / (len / 64), FUN_0200D12C), then (r · 0x100) / 0x1000 rounded toward zero.</summary>
    public static (short X, short Y) Normalize(short x, short y)
    {
        float sum = (float)(x * x) + (float)(y * y);
        int len = (int)(4096f * MathF.Sqrt(sum));
        int div = (len + (int)((uint)(len >> 5) >> 26)) >> 6;
        return (Unit(x, div), Unit(y, div));
    }

    private static short Unit(short v, int div)
    {
        int r = BattleDiv.Div(v << 18, div);
        int t = r * 0x100;
        return (short)((t + (int)((uint)(t >> 11) >> 20)) >> 12);
    }

    // ---- the segment tasks (0xA7000) and the destroy

    /// <summary>
    /// The segment tasks (priority 0xA7000, newest first), each unless asleep:
    /// <list type="bullet">
    /// <item>FUN_0216CE6C: delta = the shooter's position − ctx +0x14, ctx +0x14 = it; every live entry without bit 2 moves by
    /// the delta (current position, FUN_0216CAF0).</item>
    /// <item>FUN_0216CEEC (type 14): the same, but only entries farther from the head in x than |delta x|.</item>
    /// <item>FUN_0216CFA4 (type 5): as FUN_0216CE6C, and every history point moves by the delta too.</item>
    /// </list>
    /// </summary>
    public void SegmentTasks()
    {
        for (int k = _live.Count - 1; k >= 0; k--)
        {
            var s = _live[k];
            if (s.Segments is not { } slot || s.SegTaskAsleep || s.SegShooter?.Move is not { } sm) continue;
            int dx = sm.X - s.SegShooterX, dy = sm.Y - s.SegShooterY;
            s.SegShooterX = sm.X; s.SegShooterY = sm.Y;
            int headX = slot[0].Obj?.Move?.X ?? 0;
            foreach (var e in slot)
            {
                if (!e.Live || (e.Flags & 4) != 0 || e.Obj?.Move is not { } m) continue;
                if (s.SegTask == 14 && Math.Abs(dx) >= Math.Abs(headX - m.X)) continue;
                m.X += dx; m.Y += dy;
            }
            if (s.SegTask == 5 && s.SegHistory is { } h)
                for (int i = 0; i < h.Length; i++) h[i] = (h[i].X + dx, h[i].Y + dy, h[i].Angle);
        }
    }

    /// <summary>FUN_0216C55C: every live entry's object removed (FUN_02083648), the task deleted, the slot cleared;
    /// FUN_0216C5BC (type 5) frees the history slot first.</summary>
    private void DestroySegments(BattleShot s)
    {
        if (s.SegHistory is not null) { s.SegHistory = null; _historySlots++; }
        if (s.Segments is not { } slot) return;
        foreach (var e in slot)
            if (e.Live) SegRemove(e);
        s.Segments = null;
        s.SegTaskAsleep = true;
        FreePoolSlot(s);
    }
}
