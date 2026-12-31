using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The collision boxes a battle object's motion turns on (BattleProp "CollisionType0/1" 0x0207A2A8 →
/// Battle_ColObjAddColWork 0x0207B11C → the battle callback FUN_0207D440).
///
/// A motion has per-slot tracks CollisionTypeN (s16 type), CollisionEnableN and CollisionRectN ({s16 left, top,
/// right, bottom} px; FUN_02079E40 turns it into a {x, y, half-w, half-h} box, x negated when the node is flipped).
/// The type selects the box's 0x14-byte record: below 0x100 the built-in records at 0x0209FC2C with the type
/// flags 0x0209FB84 / FBBC / FBF4; from 0x100 record (type − 0x100) of the character's chr/col/&lt;name&gt;.bin
/// (BattlePrmData +0xC). A record whose byte 0 is 0 is a hurt box (+0x14 bit 0x20000000), otherwise an attack box
/// (0x10000000); record +8 bits add the per-bit flags 0x0209FD44 / DC4 / E44.
/// The type-6 number of FUN_0207D440 (+0x28, manager +0x14C) belongs to the moving floors (BattleMapFloorCol.cs).
/// </summary>
public sealed class BattleColWorks(JusTables tables, byte[]? charaCol)
{
    /// <summary>BattlePrmData +0x14 (Battle_PrmDataInit 0x021702BC): the 8-byte records {u32 effect id, u16 sound slot, u16
    /// sound} of chr/effect/&lt;name&gt;.bin; empty without that file.</summary>
    public byte[] EffectRecords { get; init; } = [];
    /// <summary>BattlePrmData +0x18 (4 × s16): the sound archive by slot. Battle_PrmDataInit sets {−1, 0x7A, −1, −1};
    /// FUN_02157114 puts the battle koma's own two into slots 2 and 3 (FUN_02157314).</summary>
    public short[] SoundArchives { get; } = [-1, 0x7A, -1, -1];

    private uint Tab(uint addr, int i) => BinaryPrimitives.ReadUInt32LittleEndian(tables.ReadRange(addr + (uint)i * 4, 4));

    /// <summary>The 0x14-byte record of a type.</summary>
    public byte[] Record(int type) => type < 0x100
        ? tables.ReadRange(0x0209FC2Cu + (uint)Math.Min(type, 13) * 0x14, 0x14)
        : charaCol is { } c && (type - 0x100) * 0x14 + 0x14 <= c.Length ? c.AsSpan((type - 0x100) * 0x14, 0x14).ToArray() : new byte[0x14];

    /// <summary>FUN_0207D440's flags for a box of <paramref name="type"/> on an object with +0x34/+0x38/+0x3C.</summary>
    public (uint F14, uint F18, uint F1C, byte[] Record) Flags(int type, uint obj34, uint obj38, uint obj3C)
    {
        uint f14 = obj34, f18 = obj38, f1C;
        var rec = Record(type);
        if (type < 0x100)
        {
            int t = Math.Min(type, 13);
            f14 |= Tab(0x0209FB84, t);
            f18 |= Tab(0x0209FBBC, t);
            f1C = obj3C | Tab(0x0209FBF4, t);
            if ((f14 & 0x20000) != 0) f1C &= 0xFFFEFFFF;
            if (type == 1) f1C |= 0xFF;
            if (type == 2 || (obj34 & 0x1000) != 0) f1C |= obj3C & 0x30000000;
            if (type == 9) f14 &= 0xFFFFFF00;
            if ((f14 & 0x10F0) != 0) f1C |= 0x100;
        }
        else
        {
            f1C = obj3C & 0xCFFFFFFF;
            if (rec[0] == 0) f14 = f14 & 0xEFFFEFFF | 0x20000000;
            else
            {
                uint old = f14;
                f14 = f14 & 0xDFFFFFFF | 0x10000000;
                if ((old & 0x1000) != 0) f1C |= 0x8000000;
            }
            if ((f14 & 0x100) != 0 && (f14 & 0x10000000) != 0) f1C |= 0x100009F0;
            uint lo = f1C & 0xF;
            if (lo != 0) f1C |= lo << 4;
        }
        uint bits = BinaryPrimitives.ReadUInt32LittleEndian(rec.AsSpan(8));
        for (int i = 0; i < 32; i++)
        {
            if ((bits & (1u << i)) != 0)
            {
                f14 |= Tab(0x0209FD44, i);
                f18 |= Tab(0x0209FDC4, i);
                f1C |= Tab(0x0209FE44, i);
            }
            if ((bits & 0x800000) != 0) f14 |= 0x100;
        }
        f1C |= 0x200000;
        if ((f18 & 0x1000) != 0)
        {
            f1C |= 0x100000FF;
            f1C &= ~(f14 & 0xF);
            f14 = f14 & 0xFFFFFFF0 | 0x100;
        }
        return (f14, f18, f1C, rec);
    }

    /// <summary>FUN_0207D440 as the add-work callback of the engine (BattleColEngine.cs): the record for a new node of
    /// <paramref name="node"/>.Type with the object's +0x34 / +0x38 / +0x3C, appended to the object's record list (+8);
    /// node +0x18 bit 0x80 for types ≥ 0x100 unless +0x14 &amp; 0x2100; the object's body box (+0x70 / +0x74) becomes this
    /// node when there is none yet or the record is a hurt box. An attack box that is the object's only record (+4 == 0: none
    /// before it) lets the object pass through floors and walls: +0x78 |= 0x20000 without +0x18 bit 0x10, |= 0x10000 without
    /// bit 8 (0x0207D718). With +0x18 bit 0x10000 only the objects this one holds can be hit (joint +0xC, 0x0207D7A8). The
    /// caller does +0x38 |= +0x18 &amp; 0x18.</summary>
    public BattleHitBox MakeRecord(BattleColNode node, BattleHitObject owner, List<BattleHitBox> records,
        uint obj34, uint obj38, uint obj3C)
    {
        var (f14, f18, f1C, rec) = Flags(node.Type, obj34, obj38, obj3C);
        var box = new BattleHitBox { Owner = owner, Flags14 = f14, Flags18 = f18, Flags1C = f1C, Data = BattleAttackData.Parse(rec), List = records };
        records.Add(box);
        if (node.Type != 6 && (f14 & 0x10000000) != 0 && records.Count == 1)
        {
            if ((f18 & 0x10) == 0) owner.Flags78 |= 0x20000;
            if ((f18 & 8) == 0) owner.Flags78 |= 0x10000;
        }
        if ((f18 & 0x10000) != 0)
        {
            uint held = 0;
            foreach (var j in owner.Joints)
                if (!j.Faults("FUN_0207D440 (joint +0xC)")) held |= j.B.Flags34 & 0xFF;
            if (held != 0) box.Flags1C = f1C & 0xFFFFFF00 | ~held & 0xFF;
        }
        if (node.Type >= 0x100)
        {
            node.Flags18 |= 0x80;
            if ((f14 & 0x2100) != 0) node.Flags18 &= 0x7F;
        }
        if (node.Obj.Body is null || (f14 & BattleHitBox.HurtBox) != 0) node.Obj.BodyNode = node;
        return box;
    }

    /// <summary>The boxes a motion has on at <paramref name="frame"/> (target 0, slots 0 and 1), as hit boxes owned by
    /// <paramref name="owner"/>; <paramref name="body"/> gets the body box +0x70 (FUN_0207D440: set by the first box and
    /// by every hurt box, so the last hurt box wins).</summary>
    public List<BattleHitBox> Boxes(AlmtMotionSet set, int motionId, int frame, bool flipped, BattleHitObject owner,
        uint obj34, uint obj38, uint obj3C, out BattleBox? body)
    {
        body = null;
        var list = new List<BattleHitBox>();
        for (int slot = 0; slot < 2; slot++)
        {
            int enable = Value(set, motionId, frame, $"CollisionEnable{slot}", 2) is { } e ? BinaryPrimitives.ReadInt16LittleEndian(e) : 0;
            if (enable == 0) continue;
            var typeBytes = Value(set, motionId, frame, $"CollisionType{slot}", 2);
            var rect = Value(set, motionId, frame, $"CollisionRect{slot}", 8);
            if (typeBytes is null || rect is null) continue;
            int type = BinaryPrimitives.ReadInt16LittleEndian(typeBytes);
            short l = BinaryPrimitives.ReadInt16LittleEndian(rect), t = BinaryPrimitives.ReadInt16LittleEndian(rect.AsSpan(2));
            short r = BinaryPrimitives.ReadInt16LittleEndian(rect.AsSpan(4)), b = BinaryPrimitives.ReadInt16LittleEndian(rect.AsSpan(6));
            int cx = (l + r) / 2;
            var box = new BattleBox((short)(flipped ? -cx : cx), (short)((t + b) / 2), (short)((r - l) / 2), (short)((b - t) / 2));
            var (f14, f18, f1C, rec) = Flags(type, obj34, obj38, obj3C);
            list.Add(new BattleHitBox { Owner = owner, Box = box, Flags14 = f14, Flags18 = f18, Flags1C = f1C, Data = BattleAttackData.Parse(rec) });
            if (body is null || (f14 & BattleHitBox.HurtBox) != 0) body = box;   // +0x70: the first box, then any hurt box
        }
        return list;
    }

    /// <summary>A track's value at a frame (constant, or the last key at or before the frame).</summary>
    private static byte[]? Value(AlmtMotionSet set, int motionId, int frame, string property, int size)
    {
        int prop = set.PropertyIndex(property);
        if (prop < 0) return null;
        var d = set.Data;
        foreach (var (target, t) in set.MotionTracks(motionId))
        {
            if (target != 0 || t.Property != prop) continue;
            if (!t.Keyed) return d.AsSpan(t.Offset, size).ToArray();
            int stride = 2 + ((size + 1) & ~1);
            int best = -1;
            for (int p = t.Offset; ; p += stride)
            {
                int f = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p));
                if (f == 0xFFFF || f > frame) break;
                best = p + 2;
            }
            return best < 0 ? null : d.AsSpan(best, size).ToArray();
        }
        return null;
    }
}
