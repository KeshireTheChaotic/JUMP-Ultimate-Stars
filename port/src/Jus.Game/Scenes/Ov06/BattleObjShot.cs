using System.Buffers.Binary;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// One 0x20-byte shot record of a character's <c>chr/shot/&lt;name&gt;.bin</c> (BattlePrmData +4 / +0x10,
/// Battle_PrmDataInit 0x021702BC; the record of index i is at data + i·0x20). Field meanings are the readers' ones:
/// FUN_0216ACC8, FUN_0216F100, FUN_0216F398, FUN_0216E5A0, FUN_02158470.
/// </summary>
public sealed record BattleShotRecord(
    byte Type,          // +0: the type (create / update / destroy tables 0x02172864 / 0x0217278C / 0x021727F8)
    byte Angle,         // +1: the direction in 1/256 turns (FUN_0216E898), struct +0x24
    ushort Max,         // +2: the most shots of this record alive per counter (FUN_02158470; 0 = no limit)
    ushort Speed,       // +4: shot +0x20 (velocity = speed · direction &gt;&gt; 8)
    short Life,         // +6: shot +0x18 frames (0 → 0x1E)
    uint Flags,         // +8
    int Motion,         // +0xC: the shot node's motion (struct +0x14)
    int Value10,        // +0x10: struct +0x18; with flag 0x20 the wall / ground end effect (shot +0x40); with flag 2
                        //        the shadow effect (FUN_0216F100 / 0x0216DF50 pass struct +0x18 to FUN_0216ECE4)
    int Effect14,       // +0x14: with flag 1 the end effect (shot +0x1C); with flag 0x20 shot +0x44
    int Value18,        // +0x18: the motion played on a hit (flag 0x100, FUN_0216EC18)
    sbyte Next1C,       // +0x1C: the record fired when the shot ends (flag 0x40, FUN_0216E5A0)
    sbyte Next1D,       // +0x1D: the record fired on a hit / landing (flags 0x80 / 0x40000 / 0x100000), the SE number
                        //        (flag 0x10000) and the random spread (flags 0x4000 / 0x80000)
    short Next1E)       // +0x1E: the record type 22 fires per player hit (FUN_0216F8D8)
{
    public const int Size = 0x20;

    public static BattleShotRecord Parse(ReadOnlySpan<byte> d) => new(
        d[0], d[1], BinaryPrimitives.ReadUInt16LittleEndian(d[2..]), BinaryPrimitives.ReadUInt16LittleEndian(d[4..]),
        BinaryPrimitives.ReadInt16LittleEndian(d[6..]), BinaryPrimitives.ReadUInt32LittleEndian(d[8..]),
        BinaryPrimitives.ReadInt32LittleEndian(d[0xC..]), BinaryPrimitives.ReadInt32LittleEndian(d[0x10..]),
        BinaryPrimitives.ReadInt32LittleEndian(d[0x14..]), BinaryPrimitives.ReadInt32LittleEndian(d[0x18..]),
        (sbyte)d[0x1C], (sbyte)d[0x1D], BinaryPrimitives.ReadInt16LittleEndian(d[0x1E..]));
}

/// <summary>A character's shot file (BattlePrmData +0x10): its 0x20-byte records.</summary>
public sealed class BattleShotData
{
    private readonly BattleShotRecord[] _records;
    public BattleShotData(byte[] file)
    {
        _records = new BattleShotRecord[file.Length / BattleShotRecord.Size];
        for (int i = 0; i < _records.Length; i++) _records[i] = BattleShotRecord.Parse(file.AsSpan(i * BattleShotRecord.Size));
    }
    public int Count => _records.Length;
    /// <summary>Record i (data + i·0x20). An index past the file reads past it in the original; the port has no such
    /// bytes, so it returns null and no shot is made.</summary>
    public BattleShotRecord? this[int i] => (uint)i < (uint)_records.Length ? _records[i] : null;
}

/// <summary>A shot counter byte (chara +0xE4 + attack, FUN_02157A44 command 2): counts the live shots of a limited record.</summary>
public sealed class BattleShotCounter
{
    private sbyte _value;
    private readonly Func<sbyte>? _get;
    private readonly Action<sbyte>? _set;
    public BattleShotCounter() { }
    /// <summary>A counter byte that is another field (attacks 15 / 16: chara +0xF3 / +0xF4).</summary>
    public BattleShotCounter(Func<sbyte> get, Action<sbyte> set) { _get = get; _set = set; }
    public sbyte Value
    {
        get => _get is not null ? _get() : _value;
        set { if (_set is not null) _set(value); else _value = value; }
    }
}

/// <summary>The 0x28-byte argument block FUN_0216A944 / FUN_0216AB58 build for FUN_0216ACC8 and the type creators.</summary>
public struct BattleShotArgs
{
    public int X, Y;            // +4 / +8: the spawn point (1/256 px)
    public int OffX, OffY;      // +0xC / +0x10: the offset from the shooter (FUN_0216F100 steps back by it)
    public int Motion;          // +0x14: record +0xC
    public int Value18;         // +0x18: record +0x10
    public bool FacingLeft;     // +0x1C
    public sbyte Byte1D;        // +0x1D
    public uint Flags;          // +0x20: record +8
    public byte Angle;          // +0x24: record +1
    public byte Byte25;         // +0x25 (→ object +0x39)
}

/// <summary>One shot (0x6C bytes, pool of 0x48 in Battle_ObjShotManCreate). Offsets are the original ones.</summary>
public sealed partial class BattleShot
{
    public BattleShotRecord Rec = null!;        // +8
    public BattleShotData Data = null!;         // +0xC (the shooter's BattlePrmData; its +0x10 records)
    public BattleShotCounter? Counter;          // +0x10
    public int Value14;                         // +0x14 (FUN_02158470: *(track +0x78), the controller pointer)
    public short Life;                          // +0x18
    public byte Type;                           // +0x1A
    public byte Fade;                           // +0x1B: the fade-out step (FUN_0216AF04)
    public int Effect;                          // +0x1C: the effect played when it ends (FUN_0216E5A0)
    public ushort Speed;                        // +0x20
    public ushort SeArc22, SeArc24;             // +0x22 / +0x24: the SE archives (note track +0xA4 / +0xA6)
    /// <summary>+0x26: 1 end requested (FUN_0216AC10), 2 no life count, 4 bounced, 8 creation failed, 0x10 hit motion
    /// pending, 0x20 landed, 0x40 fading out, 0x80 hit something, 0x100 frozen (hit-stop), 0x200 no end action, 0x400.</summary>
    public ushort Flags;
    public BattleHitObject? Parent;             // +0x28: the damage owner (collision +0x68)
    public BattleObj? Obj;                      // +0x2C: its object (types 0 / 11 / 15 / 21 / 22)
    public BattleObj? Owner;                    // +0x30: the shooter's object, followed with record flag 0x200
    public int OwnerX, OwnerY;                  // +0x34 / +0x38: the shooter's position last frame
    public short DirX, DirY;                    // +0x3C / +0x3E: the direction (·256)
    public int Effect40, Effect44;              // +0x40 / +0x44 (record flag 0x20)
    public sbyte Byte4C;                        // +0x4C: the shadow's range in px (record +0x1D, flag 2)
    /// <summary>The shadow effect (record flag 2, FUN_0216ECE4): +0x48 for the FUN_0216F100 types, +0x34 for type 7.</summary>
    public BattleEffect? Shadow;
}

/// <summary>What the shots need from the battle outside the object manager.</summary>
public interface IBattleShotHost
{
    /// <summary>FUN_02010BB4(0, motion, 0) + FUN_02151294 (FUN_0216E3D0): the shot's display node playing
    /// <paramref name="motion"/> (null when the motion is not found).</summary>
    IBattleObjNode? CreateNode(BattleObj shooter, int motion);
    /// <summary>FUN_020836FC → collision manager +0x11C = 0x0207E2C0: the s8 kind of the stage cell at a point.</summary>
    int StageKind(int x, int y);
    /// <summary>FUN_0207342C(arc, n).</summary>
    void PlaySe(int arc, int n);
    /// <summary>FUN_0206C7FC(id, x, y, 0): a battle effect at a world pixel position (display only).</summary>
    void Effect(int id, int x, int y);
    /// <summary>FUN_02031070 on the battle generator (FUN_0215B3E0 = random % n).</summary>
    IBattleRandom Random { get; }
    void Log(string message);
    /// <summary>FUN_0206C7FC(id, 0, 0, 0) for an effect the caller re-parents to a node (the shadow FUN_0216ECE4, the
    /// fade's 0x220007 in FUN_0216AF04): a shown effect widget at (0, 0), or null when no mounted motion set has the id.
    /// <paramref name="shooter"/> (when given) has its variant archives mounted first.</summary>
    BattleEffect? EffectWidget(BattleObj? shooter, int id) => null;
    /// <summary>The hit-stop mask test for a task group (<see cref="BattleHitStop.Runs"/>); true outside a hit-stop.</summary>
    bool TaskRuns(uint group) => true;
    /// <summary>0x02171098 (<see cref="BattleNoteBranch.TableAddress"/>), or null when the JUS tables lack it.</summary>
    byte[]? NoteBranchTable => null;
    /// <summary>A data abort on the ARM9: <see cref="JusGame.Halt"/> (the game freezes).</summary>
    void Abort(string reason) => Log(reason);
    /// <summary>FUN_020836B4 → collision manager +0x10C = 0x0207E018: the stage cell at the point is clear (its kind has a
    /// 0 in ov06 table 0x02171538).</summary>
    bool PointClear(int x, int y) => true;
    /// <summary>FUN_0207D328 → +0x120 = 0x0207E318: the s16 record of the grid cell at the point (FUN_02161BAC).</summary>
    short CellRecord(int x, int y) => -1;
    /// <summary>FUN_02083760 → +0x138 = 0x0207E2E0 → 0x0216293C: −1 (box untouched) for a record out of range, else the
    /// record's first 16 bytes {x, y, w, h} and its kind +0x14.</summary>
    sbyte RecordBox(int rec, Span<int> box) => -1;
    /// <summary>FUN_020836DC → +0x124 = 0x0207E338 case 5: table 0x02171538[kind] ≠ 0.</summary>
    bool SolidKind(int kind) => false;
    /// <summary>FUN_02083788 → +0x114 = 0x0207E280: the record under the point (0x0207E06C, the grid and the moving floors)
    /// and its +4 (the floor's y). Null when there is none: the original then returns an uninitialised stack word.</summary>
    int? FloorY(int x, int y) => null;
    /// <summary>Collision +0x88 / +0x8C: the distances to the floor's left / right edge, written by the collision manager's
    /// +0x100 callback 0x0207F050 (BattleStageEdge.cs). Null when the host has no collision manager.</summary>
    (int Left, int Right)? Edges(BattleHitObject col) => null;
    /// <summary>Battle work (0x02172960) +0xDC + 4p → chara +0x1A8: player p's character object.</summary>
    BattleObj? PlayerObject(int player) => null;
    /// <summary>FUN_02083724(x, y, &amp;a, &amp;b) → +0x134 = 0x0207E5FC → FUN_021629A4: for a kind-6 cell while map +0x3C
    /// bit 3 is clear, a = conveyor +3, b = conveyor +2 (conveyor = map +0x20 entry [record +0x16]); true when it runs.</summary>
    bool Conveyor(int x, int y, out byte a) { a = 0; return false; }
    /// <summary>FUN_021520DC(frames, ax, ay).</summary>
    void Quake(short frames, byte ax, byte ay) { }
    /// <summary>ov06 0x021716BC[i] (type 23, 0x0216C328: the record word +0x10 + 4·value a segment plays); null when the
    /// table is not available.</summary>
    byte? SegmentMotionIndex(int i) => null;
}

/// <summary>
/// The shot manager, Battle_ObjShotManCreate (ov06 0x0216A7BC, BattleObjShot.cpp; battle +0x110, global DAT_021729EC):
/// +0 live shots, +8 shots that end this frame, +0x10 the free pool (0x48 shots of 0x6C bytes at +0x1C), +0x18 the task
/// (priority 0x88000, FUN_0216AF04, flags 0x10000).
/// <para>Translated: firing (FUN_0216A944 / FUN_0216AB58 / FUN_0216ACC8, the command-2 note path FUN_02158470 /
/// FUN_0215857C), the update task with the fade-out and the end pass FUN_0216B220, hit-stop FUN_0216AC78 / FUN_0216ACA0,
/// FUN_0216AC10, FUN_0216AC20, FUN_0216A8F0 / FUN_0216A910, and the object-based types 0, 15, 21, 22 (create 0x0216EEF4 →
/// object init FUN_0216E3D0 → FUN_0216F100; update 0x0216F398, type 21 0x0216F7AC, type 22 0x0216F8D8; destroy 0x0216F99C
/// → FUN_0216E5A0 / FUN_0216EE44).</para>
/// <para>Types 7, 8, 9, 11, 13, 24 and 26 are in BattleObjShotTypes.cs, the segment family 1–5, 14, 23, 25 in
/// BattleObjShotSegments.cs, 6 / 10 / 16 / 18, 12 / 20 and 17 / 19 in BattleObjShotHoming.cs. The shadow (record flag 2, FUN_0216ECE4) is drawn since 2026-12-16 (FUN_0216F398's floor
/// search, 0x0216E1C0's grounded test). The fade's node scale (0x021729F8 / 0x02172A20) is drawn since 2026-12-16.</para>
/// </summary>
public sealed partial class BattleShotManager
{
    public const int PoolSize = 0x48;
    private readonly BattleObjManager _objs;
    private readonly IBattleShotHost _host;
    private readonly List<BattleShot> _live = [];          // +0
    private readonly List<BattleShot> _ending = [];        // +8
    private int _free = PoolSize;                          // +0x10
    private readonly HashSet<int> _logged = [];

    public BattleShotManager(BattleObjManager objs, IBattleShotHost host)
    {
        _objs = objs;
        _host = host;
    }

    public IReadOnlyList<BattleShot> Live => _live;
    public int FreeShots => _free;

    /// <summary>The object-based types (create 0x0216EEF4).</summary>
    private static bool ObjectType(int t) => t is 0 or 15 or 21 or 22;

    /// <summary>
    /// FUN_0216A944(shooter, data, index, dx, dy, counter, p7, se24, se22, parent, p11): a shot of record
    /// <paramref name="index"/>. Record type 15 fires one record-type shot at every character of category 9 that is not
    /// gone, has no +0x38 bit 0x800 (a support object), is not on the shooter's team (+0x3C low nibble), has HP
    /// (+0x17C ≠ 0) and another player nibble (the shooter's +0x34 with the support bits folded down when its +0x38 has
    /// 0x800), at that character's position + (dx, dy), through FUN_0216AB58 (the counter only with the first); it
    /// returns null. Other records start at the shooter + (dx mirrored by its facing, dy) through FUN_0216ACC8.
    /// </summary>
    public BattleShot? Fire(BattleObj shooter, BattleShotData data, int index, int dx, int dy, BattleShotCounter? counter,
        sbyte p7, ushort se24, ushort se22, BattleHitObject? parent, byte p11)
    {
        if (data[index] is not { } rec || shooter.Col is not { } scol) return null;
        if (rec.Type == 0xF)
        {
            uint own = scol.Flags34;
            if ((scol.Flags38 & 0x800) != 0) own |= (own & 0xF0) >> 4;
            var c = counter;
            foreach (var t in _objs.Category(9).ToArray())
            {
                if (t.Gone || t.Col is not { } tc) continue;
                if ((tc.Flags38 & 0x800) != 0) continue;
                if ((own & 0xF & t.Col3C & 0xF) != 0) continue;
                if (tc.Value17C == 0 || (own & 0xF) == (tc.Flags34 & 0xF)) continue;
                FireAt(shooter, data, rec, false, tc.Move.X + dx, tc.Move.Y + dy, p11, c, parent, -1, 0, 0);
                c = null;
            }
            return null;
        }
        if (_free == 0) return null;
        var m = scol.Move;
        bool left = shooter.FacingLeft;                                                  // FUN_0216AB3C
        var shot = new BattleShot { Data = data, Counter = counter, SeArc24 = se24, SeArc22 = se22 };
        var args = new BattleShotArgs { OffX = dx, OffY = dy, Byte25 = p11 };
        return Start(shot, ref args, shooter, rec, left, m.X + (left ? -dx : dx), m.Y + dy, p7, parent);
    }

    /// <summary>FUN_0216AB58(shooter, record, facing, x, y, p6, counter, parent, p9, se24, se22): a shot at an absolute
    /// point (no offset); +0xC = the shooter's collision +0x6C (its shot data).</summary>
    public BattleShot? FireAt(BattleObj shooter, BattleShotData data, BattleShotRecord rec, bool facingLeft, int x, int y,
        byte p6, BattleShotCounter? counter, BattleHitObject? parent, sbyte p9, ushort se24, ushort se22)
    {
        if (_free == 0) return null;
        var shot = new BattleShot { Data = data, Counter = counter, SeArc24 = se24, SeArc22 = se22 };
        var args = new BattleShotArgs { Byte25 = p6 };
        return Start(shot, ref args, shooter, rec, facingLeft, x, y, p9, parent);
    }

    /// <summary>
    /// FUN_0216ACC8(shot, args, shooter, record, facing, x, y, p8, parent): record flag 0x4000 / 0x80000 adds
    /// (random % (2·+0x1D) − +0x1D)·0x100 to x / y (FUN_0215B3E0); the args and the shot's fields from the record (life 0
    /// → 0x1E; the parent defaults to the shooter's collision object; the end effect +0x14 with flag 1); the type's
    /// creator; on failure (+0x26 bit 8) the counter is given back and nothing is returned. Otherwise the shot's object
    /// takes the shooter's draw priority, object +0x30 = the shot, its move object is unfrozen, the shot goes live, and
    /// with flag 0x10000 the SE +0x1D plays (&lt; 200 archive 0x7A, &lt; 220 archive +0x24 with n − 200, else +0x22 with
    /// n − 220). The creator's result is returned: the object types return 0, so only the other types end up in the
    /// note track's slots (FUN_02158470).
    /// </summary>
    private BattleShot? Start(BattleShot shot, ref BattleShotArgs a, BattleObj shooter, BattleShotRecord rec, bool facingLeft,
        int x, int y, sbyte p8, BattleHitObject? parent)
    {
        if ((rec.Flags & 0x4000) != 0) x += ((int)BattleDiv.UMod(_host.Random.Next(), (uint)(rec.Next1D << 1)) - rec.Next1D) * 0x100;
        if ((rec.Flags & 0x80000) != 0) y += ((int)BattleDiv.UMod(_host.Random.Next(), (uint)(rec.Next1D << 1)) - rec.Next1D) * 0x100;
        a.Motion = rec.Motion;
        a.Value18 = rec.Value10;
        a.X = x; a.Y = y;
        a.FacingLeft = facingLeft;
        a.Byte1D = p8;
        a.Angle = rec.Angle;
        a.Flags = rec.Flags;
        shot.Rec = rec;
        shot.Type = rec.Type;
        shot.Speed = rec.Speed;
        shot.Flags = 0;
        shot.Life = rec.Life == 0 ? (short)0x1E : rec.Life;
        shot.Parent = parent ?? shooter.Col;
        shot.Effect = (rec.Flags & 1) != 0 ? rec.Effect14 : 0;
        BattleShot? result;
        if (ObjectType(rec.Type)) result = CreateObjectShot(shot, shooter, ref a);
        else if (CreateOther(shot, shooter, ref a, out var other)) result = other;      // BattleObjShotTypes.cs
        else
        {
            if (_logged.Add(rec.Type)) _host.Log($"Battle: shot type {rec.Type} (creator 0x{(rec.Type < Creators.Length ? Creators[rec.Type] : 0):X8}) is not translated");
            shot.Flags |= 8;
            result = null;
        }
        if ((shot.Flags & 8) != 0)
        {
            if (shot.Counter is { Value: not 0 } c) c.Value--;
            return null;
        }
        if (ObjectOf(shot) is { } o && o.Move is { } om)
        {
            CopyGroup(o, shooter);
            o.Data30 = shot;
            om.Flags &= ~0x200u;
        }
        _free--;
        _live.Add(shot);
        if ((rec.Flags & 0x10000) != 0)
        {
            int n = (byte)rec.Next1D;
            if (n < 200) _host.PlaySe(0x7A, n);
            else if (n < 0xDC) _host.PlaySe(shot.SeArc24, n - 200);
            else _host.PlaySe(shot.SeArc22, n - 0xDC);
        }
        return result;
    }

    /// <summary>The create table 0x02172864 (for the log of untranslated types).</summary>
    private static readonly uint[] Creators =
    [
        0x0216EEF4, 0x0216B4F4, 0x0216B514, 0x0216B4F4, 0x0216B4F4, 0x0216B910, 0x0216D88C, 0x0216DF50, 0x02170044, 0x0216B2C8,
        0x0216D99C, 0x0216EF7C, 0x0216D05C, 0x0216FB10, 0x0216B768, 0x0216EEF4, 0x0216D9DC, 0x02170500, 0x0216D9F8, 0x0217061C,
        0x0216D0C8, 0x0216EEF4, 0x0216EEF4, 0x0216B9B0, 0x02170900, 0x0216B9D8, 0x0216B2A0,
    ];

    /// <summary>
    /// 0x0216EEF4(shot, shooter, args): the object FUN_02083624(FUN_0216E3D0, args, (shooter +0x34 | 0x1000) &amp; 0xFFFF,
    /// shooter +0x3C &amp; 0xFFFF, 0) — so +0x34 has 0x1000 (category 0), +0x38 = 0 and +0x3C starts from the shooter's
    /// low half; failure sets +0x26 bit 8, else FUN_0216F100. Returns 0.
    /// </summary>
    private BattleShot? CreateObjectShot(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        var args = a;
        var scol = shooter.Col!;
        var obj = _objs.Create(o => InitObject(o, shooter, args), (scol.Flags34 | 0x1000) & 0xFFFF, 0, shooter.Col3C & 0xFFFF, 0,
            shooter.Works, _ => (args.X, args.Y));
        shot.Obj = obj;
        if (obj is null) { shot.Flags |= 8; return null; }
        Setup(shot, shooter, ref a);
        return null;
    }

    /// <summary>FUN_0216E3D0(obj, args): the node (FUN_02151294 with the motion, on the top display, draw priority 0x8A000,
    /// shown) at (x, y) &lt;&lt; 4; unless args flag 0x10 it faces the args' facing (FUN_02083950); object +0x39 = args +0x25.
    /// Returns 0.</summary>
    private object? InitObject(BattleObj obj, BattleObj shooter, BattleShotArgs a)
    {
        var node = _host.CreateNode(shooter, a.Motion);
        if (node is null) return null;
        node.Visible = true;
        obj.SetNode(node);
        if ((a.Flags & 0x10) == 0) obj.SetFacing(a.FacingLeft);
        obj.Byte39 = a.Byte25;
        return 0;
    }

    /// <summary>
    /// FUN_0216F100(shot, shooter, args):
    /// <list type="bullet">
    /// <item>FUN_0216E820: collision +0x68 = the shot's parent, +0x6C = the shooter's (its records), +0x175 = the shooter's
    /// low 6 bits; +0x34 / +0x38 = the shooter's position; +0x30 = the shooter unless it is being destroyed.</item>
    /// <item>The direction (FUN_0216E898); flag 0x20: +0x40 / +0x44 = record +0x10 / +0x14 and no end effect.</item>
    /// <item>FUN_0216EB8C: the motion args +0x14 plays.</item>
    /// <item>Placement: unless collision +0x38 bit 0x10, when +0x38 bit 8 and the record flags 0x800 / 0x1000 are all clear
    /// +0x78 |= 0x30000 | 0x100000 (no stage contact: FUN_0207F480 leaves objects with 0x10000 out of the contact list);
    /// otherwise +0x78 &amp;= ~0x30000, FUN_0207D11C(col, 1) (+0x78 |= 0x20000, floor records +0x90 → +0x98), the previous
    /// position = the shooter's (x ∓ offset, y − dy) and the current one = (x, y), so the first contact sweeps from the
    /// shooter. Then FUN_0207CFE0(col, 0x800).</item>
    /// <item>Move +0x24 / +0x26 = speed · direction &gt;&gt; 8; FUN_0216EC88: gravity off unless record flag 4, +0x78 bit
    /// 0x4000000 cleared, record flag 0x100 → +0x26 bit 0x10, collision +0x40 |= 8.</item>
    /// </list>
    /// The motion start binds the collision tracks at once, so +0x38 has the record bits here and the shot can hit in this frame.
    /// </summary>
    private void Setup(BattleShot shot, BattleObj shooter, ref BattleShotArgs a)
    {
        var obj = shot.Obj!;
        var col = obj.Col!;
        var scol = shooter.Col!;
        col.Parent = shot.Parent;                                                     // FUN_0216E820
        obj.Works = shooter.Works;
        col.Class175 = (byte)((col.Class175 & 0xC0) | (scol.Class175 & 0x3F));
        shot.OwnerX = scol.Move.X; shot.OwnerY = scol.Move.Y;                         // FUN_02166A1C
        if ((shooter.Flags2C & 1) == 0) shot.Owner = shooter;
        (shot.DirX, shot.DirY) = Direction(a.Angle, a.FacingLeft);                    // FUN_0216E898
        if ((a.Flags & 0x20) == 0) { shot.Effect40 = shot.Effect44 = 0; }
        else
        {
            shot.Effect40 = shot.Rec.Value10;
            shot.Effect44 = shot.Rec.Effect14;
            shot.Effect = 0;
        }
        PlayCreated(obj);                                                              // FUN_0216EB8C (the node was created with that motion)
        if ((a.Flags & 2) != 0)
        {
            shot.Shadow = MakeShadow(shooter, obj, a.Value18, a.FacingLeft);          // FUN_0216ECE4 → +0x48
            shot.Byte4C = shot.Rec.Next1D;
        }
        int x0 = a.FacingLeft ? a.X + a.OffX : a.X - a.OffX;
        int y0 = a.Y - a.OffY;
        var m = col.Move;
        if ((col.Flags38 & 0x10) == 0)
        {
            if ((col.Flags38 & 8) == 0 && (a.Flags & 0x800) == 0 && (a.Flags & 0x1000) == 0)
            {
                col.Flags78 |= 0x30000;                                                // FUN_0216F338(obj, 1)
                col.Flags78 |= 0x100000;
            }
            else
            {
                col.Flags78 &= 0xFFFCFFFF;                                             // FUN_0216F338(obj, 0)
                col.PassFloors(true);                                                 // FUN_0207D11C(col, 1)
                PlaceFrom(m, x0, y0, a.X, a.Y);
            }
            obj.AddCol3CBits(0x800);                                                   // FUN_0207CFE0
        }
        else PlaceFrom(m, x0, y0, a.X, a.Y);
        m.Vx = (short)((uint)shot.Speed * (uint)(int)shot.DirX >> 8);
        m.Vy = (short)((uint)shot.Speed * (uint)(int)shot.DirY >> 8);
        // FUN_0216EC88(obj, shot, !(flag 4), 0, flag 0x100)
        if ((a.Flags & 4) == 0) m.Flags |= BattleMoveObject.FlagNoGravity; else m.Flags &= ~BattleMoveObject.FlagNoGravity;
        col.Flags78 &= 0xFBFFFFFF;
        if ((shot.Rec.Flags & 0x100) != 0) shot.Flags |= 0x10;
        col.Flags40 |= 8;
    }

    /// <summary>FUN_0216F354 (x0, y0), FUN_0216F368 (previous = current, current = (x0, y0), move +0x34 bit 0x100 keeps the
    /// previous position through the next step), FUN_0216F354 (x, y).</summary>
    private static void PlaceFrom(BattleMoveObject m, int x0, int y0, int x, int y)
    {
        m.X = x0; m.Y = y0;
        m.PrevX = m.X; m.PrevY = m.Y;
        m.X = x0; m.Y = y0;
        m.Flags |= BattleMoveObject.FlagKeepPrevious;
        m.X = x; m.Y = y;
    }

    /// <summary>FUN_0216E988: the angle (in 1/65536 half turns · 2) as 20.12 radians, in single-precision float like the
    /// original's soft-float calls (__floatsisf, ·π, ÷65536, ·4096, truncation).</summary>
    private static int Radians(int a)
    {
        float f = (float)(a << 1);
        f = 3.14159274f * f;
        f = f / 65536f;
        f = 4096f * f;
        return (int)f;
    }

    /// <summary>FUN_0216E898(angle, facing): x = cos (FUN_0216E934, FUN_02009838 = fdlibm cos), negated when facing left,
    /// y = sin (FUN_02009C54), each (float)(r / 4096) → double → float · 4096 → int, then &gt;&gt; 4.</summary>
    public static (short X, short Y) Direction(byte angle, bool facingLeft)
    {
        int a = angle << 8;
        float r = (float)Radians(a) / 4096f;
        int c = (int)(4096f * (float)Math.Cos(r));
        if (facingLeft) c = -c;
        float r2 = (float)Radians(a) / 4096f;
        int s = (int)(4096f * (float)Math.Sin(r2));
        return ((short)(c >> 4), (short)(s >> 4));
    }

    /// <summary>FUN_0216A910: the shot's object — none for types 1, 5, 14, 23, 24, 25, else +0x2C (for the segment types
    /// 2, 3, 4 that is the shooter, ctx +0, so FUN_0216ACC8 sets the shooter's object +0x30 to the shot).</summary>
    public static BattleObj? ObjectOf(BattleShot s) =>
        s.Type is 1 or 5 or 14 or 0x17 or 0x18 or 0x19 ? null : s.Type is 2 or 3 or 4 ? s.SegShooter : s.Obj;

    /// <summary>FUN_0216ACC8 / FUN_0216C5F0 / FUN_02170B84: node vfunc 0x94 with the shooter node's group +0x3C &amp;
    /// 0x7FFFFFFF (FUN_0216ACC8 sets it on the object's nodes +8 and +0xC, one node in the port). Copied where the
    /// port knows the shooter node's group (<see cref="IBattleObjNode.TaskGroup"/>: gimmicks 0x400, supports 0x10 &lt;&lt; p,
    /// fighters 1 &lt;&lt; p: their object node is CharaData +8, inside the CharaData +0xC tree that FUN_0215F578's vfunc 0x94
    /// = FUN_020249D0 sets recursively). The group gates the shot's motion in a hit-stop and its drawing.</summary>
    private static void CopyGroup(BattleObj obj, BattleObj shooter)
    {
        if (shooter.Node?.TaskGroup is { } g && obj.Node is { } n && !ReferenceEquals(n, shooter.Node)) n.SetTaskGroup(g & 0x7FFFFFFF);
    }

    /// <summary>FUN_0216AC10: +0x26 |= 1 (the end request the steered types read).</summary>
    public static void RequestEnd(BattleShot s) => s.Flags |= 1;

    /// <summary>FUN_0216AC78: every live shot is frozen (+0x26 |= 0x100; the update task skips it).</summary>
    public void Freeze() { foreach (var s in _live) s.Flags |= 0x100; }
    /// <summary>FUN_0216ACA0: the reverse.</summary>
    public void Thaw() { foreach (var s in _live) s.Flags &= unchecked((ushort)~0x100); }

    /// <summary>FUN_0216AC20 (the manager's destruction FUN_0216A8C8): every live shot gets +0x26 bit 0x200 (no end action)
    /// and ends now through FUN_0216B220.</summary>
    public void EndAll()
    {
        foreach (var s in _live) { s.Flags |= 0x200; _ending.Add(s); }
        _live.Clear();
        EndPass();
    }

    /// <summary>
    /// The task FUN_0216AF04 (priority 0x88000): per live shot that is not frozen: unless fading (+0x26 bit 0x40) its
    /// update (table 0x0217278C) runs and, without +0x26 bit 2, the life counts down (ending once it was below 0 before
    /// the decrement); a fading shot (its object found by FUN_0216A910, else it ends) steps +0x1B and sets its node's
    /// scale: x = 0x021729F8[step] (FUN_02169194 → FUN_020236CC → transform vfunc 0x28 = +0x34), y = 0x02172A20[step]
    /// (FUN_02023700 → vfunc 0x2C = +0x38); both install the scaling transform (FUN_02023580) and set flag 4. At step 8
    /// x = 0 and the node is hidden (vfunc 0xD8(0)), and the shot ends. The two tables are .bss filled on first use by
    /// this function's own immediates (guards 0x021729F0 / 0x021729F4): x 1.0 → 0.04, y 1.0 → 1.25, a squash, not a fade
    /// of the alpha. A shot whose update returned 0 ends — unless record flag 0x2000 and it is not fading yet: then its
    /// object (if any) starts the fade: FUN_0206C7FC(0x220007, 0, 0, 0) re-parented to the object's node (vfunc 0xD4;
    /// none without a node), step 0. Then FUN_0216B220.
    /// </summary>
    public void Update()
    {
        foreach (var s in _live.ToArray())
        {
            if ((s.Flags & 0x100) != 0) continue;
            bool keep;
            if ((s.Flags & 0x40) == 0)
            {
                keep = Step(s);
                if ((s.Flags & 2) == 0 && s.Life-- < 0) keep = false;
            }
            else if (ObjectOf(s) is not { } fo) keep = false;
            else
            {
                s.Fade++;
                var sn = fo.Node as BattleShotNode;
                sn?.SetScale(FadeScaleX[s.Fade], FadeScaleY[s.Fade]);
                keep = s.Fade < 8;
                if (!keep && fo.Node is { } n)
                {
                    sn?.SetScale(0, FadeScaleY[s.Fade]);                                    // FUN_02169194(node, 0)
                    n.Visible = false;
                }
            }
            if (keep) continue;
            if ((s.Rec.Flags & 0x2000) == 0 || (s.Flags & 0x40) != 0)
            {
                _live.Remove(s);
                _ending.Add(s);
            }
            else if (ObjectOf(s) is { } o)
            {
                if (_host.EffectWidget(null, 0x220007) is { } fx && o.Node is not null && o.Move is { } om)
                    fx.Parent = () => (om.ShownX >> 8, om.ShownY >> 8);
                s.Fade = 0;
                s.Flags |= 0x40;
            }
        }
        EndPass();
    }

    /// <summary>FUN_0216AF04's scale tables 0x021729F8 (x) / 0x02172A20 (y), indexed by the step +0x1B.</summary>
    private static readonly int[] FadeScaleX = [0x1000, 0xE66, 0x999, 0x733, 0x4CC, 0x266, 0x199, 0x147, 0xF5, 0xA3];
    private static readonly int[] FadeScaleY = [0x1000, 0x1066, 0x10CC, 0x1133, 0x1199, 0x1200, 0x1266, 0x12CC, 0x1333, 0x1400];

    /// <summary>FUN_0216B220: per ending shot: the counter is given back (when not 0), its destroy (table 0x021727F8), back
    /// to the pool.</summary>
    private void EndPass()
    {
        while (_ending.Count > 0)
        {
            var s = _ending[0];
            if (s.Counter is { Value: not 0 } c) c.Value--;
            if (ObjectType(s.Type)) DestroyObjectShot(s);
            else DestroyOther(s);                                                       // BattleObjShotTypes.cs
            _ending.RemoveAt(0);
            _free++;
        }
    }

    private bool Step(BattleShot s) => s.Type switch
    {
        22 => StepType22(s),
        0 or 15 => StepObject(s),        // 0x0216F398
        21 => StepRotated(s),            // 0x0216F7AC
        _ => StepOther(s),               // BattleObjShotTypes.cs
    };

    /// <summary>0x0216F7AC (type 21): 0x0216F398, then the node angle from the move velocity (+0x24 / +0x26), − 0x8000 when
    /// the node faces left (FUN_02155C9C), whatever 0x0216F398 returned (<see cref="BattleShotRotation"/>).</summary>
    private bool StepRotated(BattleShot s)
    {
        bool r = StepObject(s);
        if (s.Obj is { Node: BattleShotNode n, Move: { } m }) n.Rotation = BattleShotRotation.Facing(m.Vx, m.Vy, n.FacingLeft);
        return r;
    }

    /// <summary>
    /// 0x0216F398: the object shot's frame; false ends it.
    /// <list type="number">
    /// <item>A new hit (FUN_0216ED30) → FUN_0216EC18 (pending record flag 0x100: the motion record +0x18 plays) and +0x26 |= 0x80.</item>
    /// <item>+0x40 set and a wall (+0x78 4 / 8) or collision +0x40 bit 0x40000 → end effect = +0x40.</item>
    /// <item>+0x78 bit 0x400 (wall flag) → end (effect +0x40 when set).</item>
    /// <item>The stage cell kind at the position is 7 (pit) or +0x78 bit 0x400000 → +0x26 |= 0x200, end.</item>
    /// <item>Collision +0x38 &amp; 0x18 and grounded → effect +0x44, +0x26 |= 0x20, end. Object +0x2C bit 8 or ceiling
    /// (+0x78 bit 1) → end.</item>
    /// <item>FUN_0216EA84 (wall: record flag 0x800 bounces once — the x direction turns, the node faces the new way
    /// unless record flag 0x10, +0x26 |= 4) and then record flag 0x1000, collision +0x38 bit 1 or a record with +0x18
    /// bit 1 (FUN_0216EE14) → end (effect +0x40).</item>
    /// <item>Move +0x24 = speed · x &gt;&gt; 8, +0x26 = speed · y &gt;&gt; 8 while gravity is off.</item>
    /// <item>The shooter (+0x30): gone (+0x2C bits 1 | 8) → forgotten, the shot ends unless record flag 0x20000; record
    /// flag 0x200 → the shot moves with it; record flag 0x20000 and its collision +0x40 bit 0x10 → +0x26 |= 0x200, end.</item>
    /// <item>Record flag 0x400000: collision +0x28 (its grab joints, BattleColJoint.cs) ≠ 0 → +0x26 |= 0x400, else with
    /// +0x26 bit 0x400 → end.</item>
    /// <item>x &lt; 0x100 or x &gt; 0x3FF00 → +0x26 |= 0x200, end.</item>
    /// </list>
    /// </summary>
    private bool StepObject(BattleShot s)
    {
        var obj = s.Obj!;
        var col = obj.Col!;
        var m = col.Move;
        if (NewHit(obj))
        {
            HitMotion(obj, s);
            s.Flags |= 0x80;
        }
        ShadowToFloor(s, col);
        if (s.Effect40 != 0 && ((col.Flags78 & 4) != 0 || (col.Flags78 & 8) != 0 || (col.Flags40 & 0x40000) != 0))
            s.Effect = s.Effect40;
        if ((col.Flags78 & 0x400) != 0)
        {
            if (s.Effect40 != 0) s.Effect = s.Effect40;
            return false;
        }
        if ((sbyte)_host.StageKind(m.X, m.Y) == 7 || (col.Flags78 & 0x400000) != 0)
        {
            s.Flags |= 0x200;
            return false;
        }
        if ((col.Flags38 & 0x18) != 0 && (col.Flags78 & 2) != 0)
        {
            if (s.Effect44 != 0) s.Effect = s.Effect44;
            s.Flags |= 0x20;
            return false;
        }
        if ((obj.Flags2C & 8) != 0) return false;
        if ((col.Flags78 & 1) != 0) return false;
        if (Bounce(obj, s) && ((s.Rec.Flags & 0x1000) != 0 || (col.Flags38 & 1) != 0 || obj.Records.Any(r => (r.Flags18 & 1) != 0)))
        {
            if (s.Effect40 != 0) s.Effect = s.Effect40;
            return false;
        }
        m.Vx = (short)((uint)s.Speed * (uint)(int)s.DirX >> 8);
        if ((m.Flags & BattleMoveObject.FlagNoGravity) != 0) m.Vy = (short)((uint)s.Speed * (uint)(int)s.DirY >> 8);
        if (s.Owner is { } owner)
        {
            if ((owner.Flags2C & 9) != 0)
            {
                s.Owner = null;
                return (s.Rec.Flags & 0x20000) == 0;
            }
            if ((s.Rec.Flags & 0x200) != 0 && owner.Move is { } om)
            {
                m.X += om.X - s.OwnerX;                                               // FUN_0216F354
                m.Y += om.Y - s.OwnerY;
                s.OwnerX = om.X; s.OwnerY = om.Y;                                     // FUN_02166A1C
            }
            if ((s.Rec.Flags & 0x20000) != 0 && owner.Col is { } oc && (oc.Flags40 & 0x10) != 0)
            {
                s.Flags |= 0x200;
                return false;
            }
        }
        if ((s.Rec.Flags & 0x400000) != 0)
        {
            if (col.Joints.Count != 0) s.Flags |= 0x400;                              // collision +0x28 (BattleColJoint.cs)
            else if ((s.Flags & 0x400) != 0) return false;
        }
        if (m.X < 0x100 || m.X > 0x3FF00)
        {
            s.Flags |= 0x200;
            return false;
        }
        return true;
    }

    /// <summary>0x0216F8D8 (type 22): for each player bit i of collision +0x158 (the hurt boxes it hit this frame) the
    /// record +0x1E fires at the object's position (FUN_0216AB58: facing = the node's flip, p6 = object +0x39, no counter,
    /// no parent, p9 = i, the shot's SE archives); then 0x0216F398.</summary>
    private bool StepType22(BattleShot s)
    {
        var obj = s.Obj!;
        var col = obj.Col!;
        uint bits = col.Dealt158 & 0xF;
        for (int i = 0; i < 4; i++, bits >>= 1)
        {
            if ((bits & 1) == 0) continue;
            if (s.Data[s.Rec.Next1E] is { } r)
                FireAt(obj, s.Data, r, obj.FacingLeft, col.Move.X, col.Move.Y, obj.Byte39, null, null, (sbyte)i, s.SeArc24, s.SeArc22);
        }
        return StepObject(s);
    }

    /// <summary>FUN_0216ED30(obj): over the engine object's contacts not ended (+0x10 bit 0x20) and not continuing (bit 1)
    /// whose node A has an attack record (+0x10 bit 0x10000000) and node B a player's hurt record (+0x10: a player nibble,
    /// none of 0xFFFFF0, bit 0x20000000; B's owner +0x40 without 0x18000080; B +0x14 without 0x10000000), the player
    /// nibbles are gathered; players whose B node has +0x10 bit 0x40000000 are taken out. True when any is left.</summary>
    private static bool NewHit(BattleObj obj)
    {
        if (obj.ColObj is not { } co) return false;
        uint hit = 0, blocked = 0;
        foreach (var c in co.Contacts)
        {
            if ((c.Flags & 0x20) != 0) continue;
            uint b = c.B.Mask10;
            if ((c.Flags & 1) == 0 && (c.A.Mask10 & 0x10000000) != 0 && (b & 0xF) != 0 && (b & 0xFFFFF0) == 0 && (b & 0x20000000) != 0
                && (c.B.Record?.Owner.Flags40 & 0x18000080) == 0 && (c.B.Mask14 & 0x10000000) == 0)
                hit |= b & 0xF;
            if ((b & 0x40000000) != 0) blocked |= b & 0xF;
        }
        return (hit & ~blocked) != 0;
    }

    /// <summary>FUN_0216EC18(obj, shot, 0): with +0x26 bit 0x10 the node plays record +0x18 (FUN_02023894 + vfunc 0x6C) and
    /// the bit is cleared.</summary>
    private static void HitMotion(BattleObj obj, BattleShot s)
    {
        if ((s.Flags & 0x10) == 0) return;
        PlayOn(obj, s.Rec.Value18, false);
        s.Flags &= unchecked((ushort)~0x10);
    }

    /// <summary>FUN_0216EA84(obj, shot, &amp;dir, shadow): 0 when there is no wall contact (+0x26 bit 4 cleared); with record
    /// flag 0x800 and no bounce yet: a left-wall contact while moving right keeps going (1); otherwise x turns, the node
    /// faces the old direction's side unless record flag 0x10 (FUN_02083950), +0x26 |= 4. Returns 1.</summary>
    private static bool Bounce(BattleObj obj, BattleShot s) => Bounce(obj, s, ref s.DirX);

    /// <summary>FUN_0216EA84 with the direction word it is given (type 7 passes its +0x38). Its 4th argument is the
    /// shadow (FUN_0216F398 passes +0x48, 0x0216E1C0 +0x34): on a bounce its drawable faces the same way (vfunc 0x5C).</summary>
    private static bool Bounce(BattleObj obj, BattleShot s, ref short dirX)
    {
        uint c78 = obj.Col!.Flags78;
        uint left = c78 & 4;
        if (left == 0 && (c78 & 8) == 0)
        {
            s.Flags &= unchecked((ushort)~4);
            return false;
        }
        if ((s.Rec.Flags & 0x800) != 0 && (s.Flags & 4) == 0)
        {
            short dx = dirX;
            if (left != 0 && dx >= 1) return true;
            bool face = dx > 0;
            dirX = (short)-dx;
            if ((s.Rec.Flags & 0x10) == 0) obj.SetFacing(face);
            if (s.Shadow is { } shadow) shadow.Flipped = face;
            s.Flags |= 4;
        }
        return true;
    }

    /// <summary>
    /// FUN_0216ECE4(obj, id, flip): FUN_0206C7FC(id, 0, 0, 0), re-parented to the shot's node (FUN_021544C8 → vfunc 0xD4,
    /// so its position is relative to the node, which sits at the object's position), its drawable's flip = args +0x1C
    /// (vfunc 0x5C). Only bl_s_04 record 13 (type 7, effect 0x17843F, a looping motion) has record flag 2 in the ROM.
    /// </summary>
    private BattleEffect? MakeShadow(BattleObj shooter, BattleObj obj, int id, bool flip)
    {
        if (_host.EffectWidget(shooter, id) is not { } e) return null;
        var m = obj.Col!.Move;
        e.Parent = () => (m.ShownX >> 8, m.ShownY >> 8);
        e.Flipped = flip;
        return e;
    }

    /// <summary>FUN_0216F398's shadow block (+0x48): hidden while collision +0x78 bit 4 or 8 (a wall contact); otherwise
    /// the floor under the object (FUN_02083788 at move +0xC / +0x10) gives dy = (floor − y) &gt;&gt; 8 px: no floor (−1),
    /// dy &lt; 1 or dy &gt; +0x4C (signed, ldrsb) hides it, else it is shown with its transform +0x10 = dy &lt;&lt; 12 (flags
    /// +0x24 |= 0x31), i.e. dy px below the node. A missing floor record (FUN_02083788's uninitialised result) is taken
    /// as no floor. The case of a rotated parent node (type 21) is not modelled; no record in the ROM has it.</summary>
    private void ShadowToFloor(BattleShot s, BattleHitObject col)
    {
        if (s.Shadow is not { } sh) return;
        if ((col.Flags78 & 4) != 0 || (col.Flags78 & 8) != 0) { sh.Visible = false; return; }
        var m = col.Move;
        int fy = _host.FloorY(m.X, m.Y) ?? -1;
        int dy = (fy - m.Y) >> 8;
        if (fy == -1 || dy < 1 || s.Byte4C < dy) { sh.Visible = false; return; }
        sh.Visible = true;
        sh.Y = dy;
    }

    /// <summary>0x0216F99C / 0x0216E39C: FUN_0216E5A0, the shadow (+0x48 / +0x34) deleted (vfunc 8), FUN_02083648(obj).
    /// The other destroy functions sharing this have no shadow.</summary>
    private void DestroyObjectShot(BattleShot s)
    {
        if (s.Obj is not { } obj) return;
        EndAction(s, obj);
        s.Shadow?.Remove();
        s.Shadow = null;
        _objs.Remove(obj);
    }

    /// <summary>
    /// FUN_0216E5A0(shot, obj), skipped with +0x26 bit 0x200: the end effect +0x1C at the object (display only); then the
    /// follow-up record (FUN_0216EE44): +0x1D when record flag 0x80 and the shot hit (+0x26 bit 0x80), 0x40000 and
    /// collision +0x40 bit 0x100000, or 0x100000 and grounded; else +0x1C with flag 0x40.
    /// </summary>
    private void EndAction(BattleShot s, BattleObj obj)
    {
        if ((s.Flags & 0x200) != 0) return;
        var col = obj.Col!;
        if (s.Effect != 0) _host.Effect(s.Effect, col.Move.X >> 8, col.Move.Y >> 8);
        uint f = s.Rec.Flags;
        if ((f & 0x80) != 0 && (s.Flags & 0x80) != 0) { FollowUp(s, obj, s.Rec.Next1D); return; }
        if ((f & 0x40000) != 0 && (col.Flags40 & 0x100000) != 0) { FollowUp(s, obj, s.Rec.Next1D); return; }
        if ((f & 0x100000) != 0 && (col.Flags78 & 2) != 0) { FollowUp(s, obj, s.Rec.Next1D); return; }
        if ((f & 0x40) == 0) return;
        FollowUp(s, obj, s.Rec.Next1C);
    }

    /// <summary>FUN_0216EE44(shot, obj, index): the object's +0x78 bits 0x100000 / 0x30000 and FUN_0207D11C cleared,
    /// FUN_0207D020(col, 0x800), the counter +1, then FUN_0216A944(obj, data, index, 0, 0, counter, −1, +0x24, +0x22,
    /// +0x28, obj +0x39): the follow-up starts at the ending shot, which is its shooter.</summary>
    private void FollowUp(BattleShot s, BattleObj obj, int index)
    {
        var col = obj.Col!;
        col.Flags78 &= 0xFFEFFFFF;
        col.Flags78 &= 0xFFFCFFFF;
        col.PassFloors(false);
        obj.ClearCol3CBits(0x800);
        if (s.Counter is { } c) c.Value++;
        Fire(obj, s.Data, index, 0, 0, s.Counter, -1, s.SeArc24, s.SeArc22, s.Parent, obj.Byte39);
    }
}

/// <summary>The display node of an object shot: the sprite of the motion set that holds the motion (the character's
/// type-variant archive, e.g. <c>chr/bb_b_01_4.aar</c> ALMT 0x84160 for motion 0x84165), drawn at the move position.</summary>
public sealed class BattleShotNode(Engine.Ov06CharaSprite sprite, Assets.AlmtMotionSet motions) : IBattleObjNode
{
    private int _starts;
    public Engine.Ov06CharaSprite Sprite => sprite;
    public Assets.AlmtMotionSet Motions => motions;
    internal BattleGenerators? Generators { get; set; }

    internal void StepGenerators(BattleEffects effects, BattleObj obj)
    {
        if (Generators is null || obj.Move is not { } move) return;
        Generators.Evaluate(sprite.MotionId, _starts, sprite.Frame, (node, id) =>
            BattleGenerators.Spawn(effects, node, id, () => (move.ShownX >> 8, move.ShownY >> 8), () => sprite.Flipped, TaskGroup));
    }
    /// <summary>FUN_020282F4 / FUN_02028330: the motion does not advance while paused.</summary>
    public bool Paused { get; set; }
    public bool Asleep => Paused;
    /// <summary>The motion object's ended flag (vfunc 0x68; vfunc 0x70 sets it, a new motion clears it).</summary>
    public bool Ended { get; set; }
    public bool FacingLeft => sprite.Flipped;
    public void SetFacing(bool left) => sprite.Flipped = left;
    public bool Visible { get => sprite.Visible; set => sprite.Visible = value; }
    public (Assets.AlmtMotionSet Set, int MotionId, int Starts, int Frame)? CollisionMotion => (motions, sprite.MotionId, _starts, sprite.Frame);
    /// <summary>The motion task: a non-looping motion that runs past its end ends (vfunc 0x70, as
    /// <see cref="BattleStageObjNode.StepMotion"/>); nothing while paused.</summary>
    public void StepMotion()
    {
        if (Paused) return;
        sprite.Update();
        if (sprite.Ended) Ended = true;
        else if (sprite.LoopJumped) Ended = false;
    }
    public void Draw(IScreen screen, int x, int y) => sprite.Draw(screen, x, y);
    /// <summary>FUN_02023738(node, angle) (<see cref="BattleShotRotation"/>): the node transform's angle; null until the
    /// first call. In battle 0x020A0C4D is set (Battle_Add), so the rotated cells get the texture inset.</summary>
    public int? Rotation
    {
        get => sprite.Rotation;
        set { sprite.Rotation = value; sprite.TexInset = true; }
    }
    /// <summary>The node transform's scale (20.12), null until set (FUN_020236CC / FUN_02023700).</summary>
    public (int X, int Y)? Scale => sprite.ScaleX is { } x && sprite.ScaleY is { } y ? (x, y) : null;
    /// <summary>The group set by node vfunc 0x94 (the shooter's, FUN_0216ACC8 / FUN_0216C5F0 / FUN_02170B84); null =
    /// not set, the motion is not gated.</summary>
    public uint? TaskGroup { get; private set; }
    public void SetTaskGroup(uint group) => TaskGroup = group;
    /// <summary>FUN_020236CC + FUN_02023700: scale x and y. FUN_02023580 gives the node the scaling transform first.</summary>
    public void SetScale(int x, int y) { sprite.ScaleX = x; sprite.ScaleY = y; }
    /// <summary>FUN_02023700 alone: scale y; x keeps what the transform had — 1.0 when FUN_02023580 installs it (the ctor
    /// 0x0202A6B8 copies the base transform's vfuncs 0x34 / 0x38 = 0x0202A730 / 0x0202A73C, both 1.0).</summary>
    public void SetScaleY(int y) { sprite.ScaleX ??= 0x1000; sprite.ScaleY = y; }
    public Action? TimeSet { get; set; }
    /// <summary>vfunc 0xB8.</summary>
    public void SetFrame(int frame) { if (sprite.SetFrame(frame)) TimeSet?.Invoke(); }
    /// <summary>Motion controller vfunc 0xEC (0x0201BFA0 → 0x0201F93C): jump to the Marker key with value n.</summary>
    public BattleMotionJump? JumpToMarker(int n)
    {
        var j = BattleNoteBranch.MarkerJump(motions, sprite.MotionId, n);
        if (j is { } jj) { if (sprite.SetFrame(jj.Frame, jj.CurrentOnly)) TimeSet?.Invoke(); }
        return j;
    }
    /// <summary>FUN_0216E3D0 / 0x0216CB04: the node drawable's vfunc 0x10 with 0x8A000 before it is shown (FUN_0216C5F0
    /// then sets a segment's own, FUN_021512BC).</summary>
    public int? DrawPrio { get; set; } = 0x8A000;
    /// <summary>The drawable's vertical flip (+0x49, vfunc 0x60 = FUN_02032EC4; FUN_0216DE00).</summary>
    public bool FlippedV { get => sprite.FlippedV; set => sprite.FlippedV = value; }
    /// <summary>FUN_02023894(node, id, 0): the motion plays from frame 0 (a motion of another set is not played).</summary>
    public void Play(int id)
    {
        if (motions.Motions.All(m => m.Id != id)) return;
        sprite.SetMotion(id);
        Ended = false;
        _starts++;
    }
}
