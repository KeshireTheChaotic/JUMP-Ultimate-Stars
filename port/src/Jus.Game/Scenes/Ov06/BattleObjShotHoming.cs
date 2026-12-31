namespace Jus.Game.Scenes.Ov06;

/// <summary>The fields of the homing (6 / 10 / 16 / 18), boomerang (12 / 20) and steered (17 / 19) shots.</summary>
public sealed partial class BattleShot
{
    // types 6 / 10 / 16 / 18 (0x0216D88C)
    /// <summary>+0x34: the nearest opponent at the creation (FUN_0216E9D0); +0x30 points at its position. Both are cleared
    /// once it is gone (+0x2C &amp; 9).</summary>
    public BattleObj? HomeTarget;
    /// <summary>+0x38 / +0x3A: the direction (·256).</summary>
    public short HomeDirX, HomeDirY;
    /// <summary>Type 10 +0x3C / +0x40 / +0x44: record +0x10 / +0x14 / +0x18 (the motions by direction); +0x48 the motion
    /// playing.</summary>
    public int HomeMotion3C, HomeMotion40, HomeMotion44, HomeMotion48;
    /// <summary>Type 18 +0x4C / +0x50: the start point; +0x54: the life at the start.</summary>
    public int HomeStartX, HomeStartY;
    public ushort HomeLife54;

    // types 12 / 20 (FUN_0216D1CC)
    /// <summary>+0x30: the shooter (forgotten once it is being destroyed).</summary>
    public BattleObj? BoomOwner;
    /// <summary>+0x34 / +0x38: the direction (·256, s32).</summary>
    public int BoomDirX, BoomDirY;
    /// <summary>+0x3C / +0x40: the start of the current leg; +0x4C / +0x50: the return path's base point.</summary>
    public int BoomStartX, BoomStartY, BoomBaseX, BoomBaseY;
    /// <summary>+0x44 / +0x46: the offset from the shooter it returns to (args +0xC mirrored by the facing, args +0x10).</summary>
    public short BoomOffX, BoomOffY;
    /// <summary>+0x48 / +0x4A: the axis the sideways drift is measured against.</summary>
    public short BoomAxisX, BoomAxisY;
    /// <summary>+0x54: the step function: 1 out (FUN_0216D4E8), 2 back (FUN_0216D6AC), 3 held (FUN_0216D82C).</summary>
    public byte BoomPhase;
    /// <summary>+0x58: the range in px (record +0x1E).</summary>
    public short BoomRange;
    /// <summary>+0x5A / +0x5C: the direction's change per frame.</summary>
    public short BoomTurnX, BoomTurnY;
    /// <summary>+0x5E: frames out, then the return progress (0…0x100); +0x60 its step; +0x62 the frames of a turn.</summary>
    public short BoomT, BoomTStep, BoomFrames;
    /// <summary>+0x64 / +0x66: the sideways drift of the return.</summary>
    public short BoomPerpX, BoomPerpY;

    // types 17 / 19 (0x02170500)
    /// <summary>+0x30 / +0x32: the direction; +0x34: the angle (−0x80 − angle facing left).</summary>
    public short SteerDirX, SteerDirY;
    public byte SteerAngle;
}

/// <summary>
/// The homing, boomerang and pad-steered shots of BattleObjShot.cpp (ov06; create / update / destroy tables 0x02172864 /
/// 0x0217278C / 0x021727F8):
/// <list type="bullet">
/// <item>6 (0x0216D88C / 0x0216DA3C / 0x0216DD1C), 16 (0x0216D9DC / 0x0216DC50: 6 plus the node rotation FUN_0216DE40): a
/// shot turning toward the nearest opponent (16 px above its position).</item>
/// <item>10 (0x0216D99C / 0x0216DC30): as 6, its motion chosen by the direction's y (FUN_0216DD38).</item>
/// <item>18 (0x0216D9F8 / 0x0216DC70): homing for the first half of its life, then back to its start point.</item>
/// <item>12 / 20 (0x0216D05C / 0x0216D0C8, FUN_0216D1CC; update 0x0216D44C, destroy 0x0216D4CC): out along a curve
/// until record +0x1E px from the start, back to the shooter + offset, then held there until the end request.</item>
/// <item>17 (0x02170500 / 0x021706C8 / 0x021708E4): turned by the shooter's pad (shot +0x14), until the end request.</item>
/// <item>19 (0x0217061C / 0x02170850): moved left / right by the pad, with the stage contact, until the end request.</item>
/// </list>
/// The node rotations (FUN_0216DE40, atan2 of the direction) are drawn (<see cref="BattleShotRotation"/>).
/// </summary>
public sealed partial class BattleShotManager
{
    private bool CreateHomingFamily(BattleShot shot, BattleObj shooter, ref BattleShotArgs a, out BattleShot? result)
    {
        result = null;
        switch (shot.Type)
        {
            case 6: CreateHoming(shot, shooter, ref a); return true;
            case 10:                                                                    // 0x0216D99C
                if (!CreateHoming(shot, shooter, ref a)) return true;
                shot.HomeMotion3C = shot.Rec.Value10;
                shot.HomeMotion40 = shot.Rec.Effect14;
                shot.HomeMotion44 = shot.Rec.Value18;
                HomingMotion(shot);
                return true;
            case 16:                                                                    // 0x0216D9DC
                CreateHoming(shot, shooter, ref a);
                HomingRotation(shot);                                                   // FUN_0216DE40
                return true;
            case 18:                                                                    // 0x0216D9F8
                bool made = CreateHoming(shot, shooter, ref a);
                HomingRotation(shot);                                                   // FUN_0216DE40
                if (!made) return true;
                shot.Flags |= 2;
                shot.HomeStartX = a.X; shot.HomeStartY = a.Y;
                shot.HomeLife54 = (ushort)shot.Life;
                return true;
            case 12: case 20:
                if (!CreateBoomerang(shot, shooter, ref a)) return true;
                if (shot.Type == 12) BoomerangInit12(shot); else BoomerangInit20(shot, a.FacingLeft);
                result = shot;
                return true;
            case 17: case 19:
                if (!CreateSteered(shot, shooter, ref a)) return true;
                if (shot.Type == 19) SteeredInit19(shot, shooter, a);
                result = shot;
                return true;
            default: return false;
        }
    }

    private bool StepHomingFamily(BattleShot s) => s.Type switch
    {
        6 => StepHoming(s),
        16 => StepHoming(s) | HomingRotation(s),                                       // 0x0216DC50: + FUN_0216DE40
        10 => StepHomingMotion(s),
        18 => StepReturn(s),
        12 or 20 => StepBoomerang(s),
        17 => StepSteered(s),
        19 => StepSlider(s),
        _ => false,
    };

    // ---- 6 / 10 / 16 / 18

    /// <summary>
    /// 0x0216D88C(shot, shooter, args): +0x34 = the nearest opponent (FUN_0216E9D0), +0x30 = its position (or 0); the
    /// object (p34 &amp; 0xFFFF | 0x1000, p3C &amp; 0xFFFF | 0x800; failure sets +0x26 bit 8); the direction FUN_0216E898(angle,
    /// facing) into +0x38 / +0x3A, FUN_0216E820, FUN_0216EB8C, FUN_0216EC88(obj, shot, gravity off, 0, 0), +0x78 |= 0x30000 |
    /// 0x100000. Returns 0.
    /// </summary>
    private bool CreateHoming(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        shot.HomeTarget = Nearest(shooter);
        var scol = shooter.Col!;
        var obj = MakeObject(shooter, a, (scol.Flags34 & 0xFFFF) | 0x1000, (shooter.Col3C & 0xFFFF) | 0x800);
        shot.Obj = obj;
        if (obj is null) { shot.Flags |= 8; return false; }
        (shot.HomeDirX, shot.HomeDirY) = Direction(a.Angle, a.FacingLeft);
        Bind(obj, shooter, shot.Parent);
        PlayCreated(obj);                                                                // FUN_0216EB8C
        MoveSetup(obj, shot, true, false, false);
        obj.Col!.Flags78 |= 0x30000;
        obj.Col.Flags78 |= 0x100000;
        return true;
    }

    /// <summary>
    /// 0x0216DA3C: the target forgotten once gone (+0x2C &amp; 9). With a target: c = (target x − x) · (−dy &gt;&gt; 5) + (target y
    /// − y − 0x1000) · (dx &gt;&gt; 5); c &gt; 0 turns the direction by (−dy &gt;&gt; 5, dx &gt;&gt; 5), c &lt; 0 by the opposite; then it is
    /// normalised (<see cref="Normalize"/>). Velocity = speed · direction &gt;&gt; 8. (The facing update is unreachable: it tests
    /// bit 4 of (record flags == 0).) A new hit sets +0x26 bit 0x80; object +0x2C bit 3 or +0x78 bit 0x400 ends it.
    /// </summary>
    private static bool StepHoming(BattleShot s)
    {
        if (s.HomeTarget is { } t0 && (t0.Flags2C & 9) != 0) s.HomeTarget = null;
        var obj = s.Obj!;
        var m = obj.Move!;
        if (s.HomeTarget?.Move is { } tm)
        {
            short dx = s.HomeDirX;
            int ry = dx >> 5;
            int rx = -s.HomeDirY >> 5;
            int c = unchecked((tm.X - m.X) * rx + (tm.Y - m.Y - 0x1000) * ry);
            if (c > 0)
            {
                s.HomeDirX = (short)(dx + rx);
                s.HomeDirY = (short)(s.HomeDirY + ry);
            }
            else if (c < 0)
            {
                s.HomeDirX = (short)(dx - rx);
                s.HomeDirY = (short)(s.HomeDirY - ry);
            }
            (s.HomeDirX, s.HomeDirY) = Normalize(s.HomeDirX, s.HomeDirY);
        }
        m.Vx = (short)((s.Speed * s.HomeDirX) >> 8);
        m.Vy = (short)((s.Speed * s.HomeDirY) >> 8);
        if (NewHit(obj)) s.Flags |= 0x80;
        if ((obj.Flags2C & 8) != 0) return false;
        return (obj.Col!.Flags78 & 0x400) == 0;
    }

    /// <summary>0x0216DC30 (type 10): 0x0216DA3C, then FUN_0216DD38.</summary>
    private bool StepHomingMotion(BattleShot s)
    {
        bool r = StepHoming(s);
        HomingMotion(s);
        return r;
    }

    /// <summary>
    /// FUN_0216DD38: the node's vertical flip off (FUN_0216DE00(obj, 0)); by the direction's y: ≤ −0xC0 record +0xC, ≤ −0x40
    /// +0x3C, ≤ 0x40 +0x40, ≤ 0xC0 +0x44, else record +0xC flipped vertically (FUN_0216DE00(obj, 1)); facing left when the
    /// direction's x &lt; 0 (FUN_02083950); a motion other than +0x48 plays (FUN_02023894 + vfunc 0x6C) and is kept in +0x48.
    /// </summary>
    private static void HomingMotion(BattleShot s)
    {
        var obj = s.Obj!;
        VFlip(obj, false);
        short y = s.HomeDirY;
        int motion;
        if (y <= -0xC0) motion = s.Rec.Motion;
        else if (y <= -0x40) motion = s.HomeMotion3C;
        else if (y <= 0x40) motion = s.HomeMotion40;
        else if (y <= 0xC0) motion = s.HomeMotion44;
        else
        {
            motion = s.Rec.Motion;
            VFlip(obj, true);
        }
        obj.SetFacing(s.HomeDirX < 0);
        if (s.HomeMotion48 == motion) return;
        s.HomeMotion48 = motion;
        PlayOn(obj, motion, false);
    }

    /// <summary>FUN_0216DE00(obj, v): the node drawable's vertical flip (vfunc 0x60 = FUN_02032EC4, drawable +0x49), then the
    /// props' rects again (FUN_0207AA20).</summary>
    private static void VFlip(BattleObj obj, bool v)
    {
        if (obj.Node is null) return;
        if (obj.Node is BattleShotNode n) n.FlippedV = v;
        if (obj.Col is { } c) c.FlippedV = v;
        obj.Props?.Reflip();
    }

    /// <summary>FUN_0216DE40(shot) (<see cref="BattleShotRotation"/>): the node angle from the direction (+0x38 / +0x3A),
    /// − 0x8000 when the node faces left (drawable +0x48). Types 16 / 18 call it after the create too, where a failed
    /// object leaves +0x2C = 0: its read of [0 + 8] data-aborts (no MPU region below 0x01000000), so the port halts.
    /// Always false (it does not change the step's result).</summary>
    private bool HomingRotation(BattleShot s)
    {
        if (s.Obj is null)
        {
            _host.Abort("battle shot type " + s.Type + " whose object failed: FUN_0216DE40 reads shot +0x2C (0) + 8 → data abort");
            return false;
        }
        if (s.Obj.Node is BattleShotNode n) n.Rotation = BattleShotRotation.Facing(s.HomeDirX, s.HomeDirY, n.FacingLeft);
        return false;
    }

    /// <summary>0x0216DC70 (type 18): while the life (+0x18) is above half the start life (+0x54 &gt;&gt; 1) 0x0216DA3C (+ the
    /// rotation); at 0 or below it ends; otherwise the direction and the velocity = (start − position) / life (FUN_0200D12C).
    /// The life −1 every frame (+0x26 bit 1 keeps the shot task from counting it).</summary>
    private bool StepReturn(BattleShot s)
    {
        bool r;
        if ((s.HomeLife54 >> 1) < s.Life) { r = StepHoming(s); HomingRotation(s); }
        else if (s.Life < 1) r = false;
        else
        {
            var m = s.Obj!.Move!;
            s.HomeDirX = (short)BattleDiv.Div(s.HomeStartX - m.X, s.Life);
            s.HomeDirY = (short)BattleDiv.Div(s.HomeStartY - m.Y, s.Life);
            m.Vx = s.HomeDirX;
            m.Vy = s.HomeDirY;
            HomingRotation(s);
            r = true;
        }
        s.Life--;
        return r;
    }

    // ---- 12 / 20

    /// <summary>
    /// FUN_0216D1CC(shot, shooter, args): the object (p34 &amp; 0xFFFF | 0x1000, p3C &amp; 0xFFFF | 0x800; failure: +0x26 bit 8);
    /// FUN_0216E820; +0x34 / +0x38 = cos / sin of the angle (FUN_0216D3B0 / FUN_0216D404, the same arithmetic as
    /// FUN_0216E898; x negated facing left) &gt;&gt; 4, +0x44 = args +0xC (negated facing left), +0x46 = args +0x10, +0x30 = the
    /// shooter, +0x58 = record +0x1E, +0x3C / +0x40 = the start, +0x5E = 0; FUN_0216EB8C; +0x26 |= 2; the step
    /// FUN_0216D4E8; record flag 0x100 → +0x26 |= 0x10; FUN_0216EC88(obj, shot, gravity off, 0, flag 0x100); +0x78 |= 0x30000
    /// | 0x100000. Returns the shot.
    /// </summary>
    private bool CreateBoomerang(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        var scol = shooter.Col!;
        var obj = MakeObject(shooter, a, (scol.Flags34 & 0xFFFF) | 0x1000, (shooter.Col3C & 0xFFFF) | 0x800);
        shot.Obj = obj;
        if (obj is null) { shot.Flags |= 8; return false; }
        Bind(obj, shooter, shot.Parent);
        var (dx, dy) = Direction(a.Angle, a.FacingLeft);
        shot.BoomDirX = dx;
        shot.BoomDirY = dy;
        shot.BoomOffX = a.FacingLeft ? (short)-(short)a.OffX : (short)a.OffX;
        shot.BoomOffY = (short)a.OffY;
        shot.BoomOwner = shooter;
        shot.BoomRange = shot.Rec.Next1E;
        shot.BoomStartX = a.X; shot.BoomStartY = a.Y;
        shot.BoomT = 0;
        shot.Flags |= 2;
        shot.BoomPhase = 1;
        bool hitMotion = (shot.Rec.Flags & 0x100) != 0;
        if (hitMotion) shot.Flags |= 0x10;
        PlayCreated(obj);                                                                // FUN_0216EB8C
        MoveSetup(obj, shot, true, false, hitMotion);
        obj.Col!.Flags78 |= 0x30000;
        obj.Col.Flags78 |= 0x100000;
        return true;
    }

    /// <summary>0x0216D05C (type 12): +0x62 = (+0x58 &lt;&lt; 8) / (|speed · +0x34| &gt;&gt; 8) + 1, +0x5C = −((+0x38 &lt;&lt; 1) /
    /// +0x62), +0x5A = 0, axis (0x100, 0).</summary>
    private static void BoomerangInit12(BattleShot s)
    {
        int p = unchecked(s.Speed * s.BoomDirX);
        if (p < 0) p = -p;
        s.BoomFrames = (short)(BattleDiv.Div(s.BoomRange << 8, p >> 8) + 1);
        s.BoomTurnY = (short)-BattleDiv.Div(s.BoomDirY << 1, (ushort)s.BoomFrames);
        s.BoomTurnX = 0;
        s.BoomAxisX = 0x100;
        s.BoomAxisY = 0;
    }

    /// <summary>
    /// 0x0216D0C8 (type 20): with a = −(x + y), b = −(|x| + y): len = sqrt((double)((x + a/2)² + (y + b/2)²)) (FUN_0200B850,
    /// FUN_0200BB00), t = (float)(speed · len / 256.0) (FUN_0200B890, FUN_0200B8CC multiply, FUN_0200D534 divide,
    /// FUN_0200B6C4), +0x62 = (u32)(1.0f + (float)(+0x58 &lt;&lt; 8) / t) (FUN_0200C914); +0x5A = a / +0x62, +0x5C = b / +0x62;
    /// axis (0xB5, −0xB5), x negated facing left.
    /// </summary>
    private static void BoomerangInit20(BattleShot s, bool facingLeft)
    {
        int x = s.BoomDirX, y = s.BoomDirY;
        int a = -(y + x);
        int ax = x < 0 ? -x : x;
        int b = -(ax + y);
        int hy = y + (b + (int)((uint)b >> 31) >> 1);
        int hx = x + (a + (int)((uint)a >> 31) >> 1);
        double len = Math.Sqrt((double)unchecked(hx * hx + hy * hy));
        double prod = (double)s.Speed * len;
        float t = (float)(prod / 256.0);
        float q = (float)(s.BoomRange << 8) / t;
        float w = 1.0f + q;
        s.BoomFrames = (short)FloatToUInt(w);
        s.BoomTurnX = (short)BattleDiv.Div(a, (ushort)s.BoomFrames);
        s.BoomTurnY = (short)BattleDiv.Div(b, (ushort)s.BoomFrames);
        s.BoomAxisX = 0xB5;
        s.BoomAxisY = -0xB5;
        if (facingLeft) s.BoomAxisX = (short)-s.BoomAxisX;
    }

    /// <summary>FUN_0200C914: float → u32, truncating; negative → 0 (−0 too), too large → 0xFFFFFFFF.</summary>
    private static uint FloatToUInt(float f)
    {
        if (float.IsNaN(f)) return 0xFFFFFFFF;
        if (f <= 0) return 0;
        if (f >= 4294967296f) return 0xFFFFFFFF;
        return (uint)f;
    }

    /// <summary>0x0216D44C: a new hit plays the hit motion (FUN_0216EC18(obj, shot, 0)) and sets +0x26 bit 0x80; the end
    /// requested ends it; without the shooter, or with it being destroyed (+0x2C bit 0), it is forgotten and the shot keeps
    /// its velocity; else the step (+0x54).</summary>
    private bool StepBoomerang(BattleShot s)
    {
        var obj = s.Obj!;
        if (NewHit(obj))
        {
            HitMotion(obj, s);
            s.Flags |= 0x80;
        }
        if ((s.Flags & 1) != 0) return false;
        if (s.BoomOwner is not { } owner || (owner.Flags2C & 1) != 0)
        {
            s.BoomOwner = null;
            return true;
        }
        switch (s.BoomPhase)
        {
            case 1: BoomOut(s, obj.Move!); break;
            case 2: BoomBack(s, obj.Move!, owner.Move!); break;
            default: BoomHold(s, obj.Move!, owner.Move!); break;
        }
        return true;
    }

    /// <summary>
    /// FUN_0216D4E8: +0x5E +1; the distance from the start (sqrt in double, FUN_0200B850 / FUN_0200BB00 / FUN_0200B6C4) ≥
    /// (float)(+0x58 &lt;&lt; 8) (FUN_0200C450) turns it: type 20 (x, y) = (y, −x) and x negated when the axis x &lt; 0, type 12
    /// x negated; the turn and the axis negated; the start = the base = the position; +0x60 = 0x100 / +0x5E + 1, +0x5E = 0,
    /// the drift 0, velocity 0, the step FUN_0216D6AC. Otherwise velocity = speed · direction &gt;&gt; 8, then the direction +=
    /// the turn.
    /// </summary>
    private static void BoomOut(BattleShot s, BattleMoveObject m)
    {
        s.BoomT++;
        int dy = m.Y - s.BoomStartY, dx = m.X - s.BoomStartX;
        float dist = (float)Math.Sqrt((double)unchecked(dx * dx + dy * dy));
        if (dist >= (float)(s.BoomRange << 8))
        {
            if (s.Type == 20)
            {
                int nx = s.BoomDirY, ny = -s.BoomDirX;
                s.BoomDirX = nx; s.BoomDirY = ny;
                if (s.BoomAxisX < 0) s.BoomDirX = -s.BoomDirX;
            }
            else s.BoomDirX = -s.BoomDirX;
            s.BoomTurnX = (short)-s.BoomTurnX;
            s.BoomTurnY = (short)-s.BoomTurnY;
            s.BoomAxisX = (short)-s.BoomAxisX;
            s.BoomAxisY = (short)-s.BoomAxisY;
            s.BoomStartX = m.X; s.BoomStartY = m.Y;
            s.BoomBaseX = s.BoomStartX; s.BoomBaseY = s.BoomStartY;
            s.BoomTStep = (short)(BattleDiv.Div(0x100, (ushort)s.BoomT) + 1);
            s.BoomT = 0;
            s.BoomPerpX = s.BoomPerpY = 0;
            m.Vx = m.Vy = 0;
            s.BoomPhase = 2;
            return;
        }
        m.Vx = (short)((uint)(s.Speed * s.BoomDirX) >> 8);
        m.Vy = (short)((uint)(s.Speed * s.BoomDirY) >> 8);
        s.BoomDirY += s.BoomTurnY;
        s.BoomDirX += s.BoomTurnX;
    }

    /// <summary>
    /// FUN_0216D6AC: +0x5E += +0x60; base = start + ((shooter + offset − start) · +0x5E) &gt;&gt; 8; d = direction · axis; the
    /// drift += speed · (direction − (d · axis &gt;&gt; 16)) &gt;&gt; 8 per axis; the position (previous = current, FUN_0216D800) =
    /// base + drift; the direction += the turn. Past 0xFF (+0x5E as u16): velocity 0 and the step FUN_0216D82C.
    /// </summary>
    private static void BoomBack(BattleShot s, BattleMoveObject m, BattleMoveObject om)
    {
        s.BoomT += s.BoomTStep;
        uint t = (ushort)s.BoomT;
        int bx = s.BoomStartX + ((int)unchecked((uint)(om.X + s.BoomOffX - s.BoomStartX) * t) >> 8);
        int dot = unchecked(s.BoomDirX * s.BoomAxisX + s.BoomDirY * s.BoomAxisY);
        int by = s.BoomStartY + ((int)unchecked((uint)(om.Y + s.BoomOffY - s.BoomStartY) * t) >> 8);
        s.BoomPerpX += (short)((uint)(s.Speed * (s.BoomDirX - (unchecked(dot * s.BoomAxisX) >> 16))) >> 8);
        s.BoomPerpY += (short)((uint)(s.Speed * (s.BoomDirY - (unchecked(dot * s.BoomAxisY) >> 16))) >> 8);
        s.BoomBaseX = bx; s.BoomBaseY = by;
        int px = bx + s.BoomPerpX, py = by + s.BoomPerpY;
        s.BoomDirX += s.BoomTurnX;
        s.BoomDirY += s.BoomTurnY;
        m.PrevX = m.X; m.PrevY = m.Y;
        m.X = px; m.Y = py;
        if ((ushort)s.BoomT > 0xFF)
        {
            m.Vx = m.Vy = 0;
            s.BoomPhase = 3;
        }
    }

    /// <summary>FUN_0216D82C: the position (previous = current) = the shooter + the offset; velocity 0.</summary>
    private static void BoomHold(BattleShot s, BattleMoveObject m, BattleMoveObject om)
    {
        m.PrevX = m.X; m.PrevY = m.Y;
        m.X = om.X + s.BoomOffX;
        m.Y = om.Y + s.BoomOffY;
        m.Vx = m.Vy = 0;
    }

    // ---- 17 / 19

    /// <summary>
    /// 0x02170500(shot, shooter, args): the object (p34 &amp; 0xFFFF | 0x1000, p3C &amp; 0xFFFF | 0x800; failure: +0x26 bit 8),
    /// FUN_0216E820, FUN_0216EB8C, the direction FUN_0216E898(angle, facing) into +0x30 / +0x32, +0x34 = the angle (−0x80 −
    /// angle facing left), FUN_0216EC88(obj, shot, gravity off, 0, 0), +0x78 |= 0x30000 (FUN_02170600) | 0x100000, +0x26 |=
    /// 2. Returns the shot.
    /// </summary>
    private bool CreateSteered(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        var scol = shooter.Col!;
        var obj = MakeObject(shooter, a, (scol.Flags34 & 0xFFFF) | 0x1000, (shooter.Col3C & 0xFFFF) | 0x800);
        shot.Obj = obj;
        if (obj is null) { shot.Flags |= 8; return false; }
        Bind(obj, shooter, shot.Parent);
        (shot.SteerDirX, shot.SteerDirY) = Direction(a.Angle, a.FacingLeft);
        shot.SteerAngle = a.FacingLeft ? (byte)(-0x80 - a.Angle) : a.Angle;
        PlayCreated(obj);                                                                // FUN_0216EB8C
        MoveSetup(obj, shot, true, false, false);
        obj.Col!.Flags78 |= 0x30000;
        obj.Col.Flags78 |= 0x100000;
        shot.Flags |= 2;
        return true;
    }

    /// <summary>0x0217061C (type 19): after 0x02170500 the stage contact is on (+0x78 &amp;= ~0x130000) and the object sweeps
    /// from the shooter's position to the point (current = shooter, previous = current, move +0x34 |= 0x100, current =
    /// args +4 / +8).</summary>
    private static void SteeredInit19(BattleShot s, BattleObj shooter, in BattleShotArgs a)
    {
        var col = s.Obj!.Col!;
        col.Flags78 &= 0xFFFCFFFF;
        col.Flags78 &= 0xFFEFFFFF;
        var sm = shooter.Move!;
        PlaceFrom(col.Move, sm.X, sm.Y, a.X, a.Y);
    }

    /// <summary>0x021706C8 (type 17): a new hit sets +0x26 bit 0x80; the end requested ends it; the pad (FUN_02170828 on
    /// +0x14): Up / Down turn +0x32 by ∓0x40, Left / Right +0x30 by ∓0x40; normalised (<see cref="Normalize"/>); velocity =
    /// (speed · direction · 0x100) &gt;&gt; 16 (FUN_0217083C).</summary>
    private static bool StepSteered(BattleShot s)
    {
        var obj = s.Obj!;
        if (NewHit(obj)) s.Flags |= 0x80;
        if ((s.Flags & 1) != 0) return false;
        uint pad = s.Pad?.Invoke() ?? 0;
        if ((pad & 1) != 0) s.SteerDirY = (short)(s.SteerDirY - 0x40);
        if ((pad & 2) != 0) s.SteerDirY = (short)(s.SteerDirY + 0x40);
        if ((pad & 8) != 0) s.SteerDirX = (short)(s.SteerDirX - 0x40);
        if ((pad & 4) != 0) s.SteerDirX = (short)(s.SteerDirX + 0x40);
        (s.SteerDirX, s.SteerDirY) = Normalize(s.SteerDirX, s.SteerDirY);
        var m = obj.Move!;
        m.Vx = (short)SegStep(s.Speed, s.SteerDirX);
        m.Vy = (short)SegStep(s.Speed, s.SteerDirY);
        return true;
    }

    /// <summary>0x02170850 (type 19): a new hit sets +0x26 bit 0x80; the end requested ends it; vx = (Left −0x100, Right
    /// +0x100 from the pad) + speed · +0x30 &gt;&gt; 8, vy = (speed · +0x32 · 0x100) &gt;&gt; 16.</summary>
    private static bool StepSlider(BattleShot s)
    {
        var obj = s.Obj!;
        if (NewHit(obj)) s.Flags |= 0x80;
        if ((s.Flags & 1) != 0) return false;
        uint pad = s.Pad?.Invoke() ?? 0;
        int i = 0;
        if ((pad & 8) != 0) i = -0x100;
        if ((pad & 4) != 0) i += 0x100;
        var m = obj.Move!;
        m.Vx = (short)(i + ((int)((uint)(s.Speed * s.SteerDirX)) >> 8));
        m.Vy = (short)SegStep(s.Speed, s.SteerDirY);
        return true;
    }
}
