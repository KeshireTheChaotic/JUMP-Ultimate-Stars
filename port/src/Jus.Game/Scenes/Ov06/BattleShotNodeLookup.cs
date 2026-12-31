using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// How a shot's display node is found (FUN_0216E3D0 / 0x0216CB04 → FUN_02010BB4(0, motion, 0), then the motion through
/// FUN_02023894 → FUN_0201C170):
/// <list type="bullet">
/// <item>FUN_02010BB4: a creator registered for a range holding the id (FUN_020107F4; the character data FUN_02074728 /
/// FUN_02074CF4 register clones of templates made by FUN_02074C74 → FUN_02010ADC from the 'C' resource at the range's
/// start), else the 'C' resource found by FUN_02010644(id | 0x43000000). Both come from a ranged 'C' resource, which
/// the port searches (<see cref="ResourceManager.FindRanged"/>); no 'C' → no node, no shot.</item>
/// <item>FUN_0201C170: the 'A' resources FUN_02010644(id | 0x41000000) returns, in order, until one whose motion set has
/// the motion (the set class's vfunc 0x40 ≠ −1).</item>
/// <item>The drawn 'SP01' node's DSTX bank is its TextureID property (jus_Prop_TextureID::vfunc_09 0x0202507C): the
/// motion's track for the SP01 target, a constant or keyed with the base property's step evaluator (property +4 = 0
/// from the base ctor 0x0202C4AC → FUN_0201E1E4: the last key at or before the frame). A motion without the track
/// leaves the bank as it was.</item>
/// </list>
/// Not modelled: a keyed TextureID track with its own interpolator (bit 0x80; none was found in the shot motions,
/// see the log) and FUN_0201C170's cache FUN_02032598 (it returns the same set).
/// </summary>
public sealed class BattleShotNodeLookup(ResourceManager res, Action<string>? log = null)
{
    private readonly Dictionary<AlarEntry, AlmtMotionSet?> _sets = [];
    private readonly Dictionary<int, DstxBank?> _banks = [];
    private readonly HashSet<int> _logged = [];
    private readonly Dictionary<AlarEntry, AlodFile?> _trees = [];

    /// <summary>
    /// The node FUN_0216E3D0 / 0x0216CB04 end up with: <see cref="Create"/>'s, or — when a 'C' resource serves the motion
    /// but no 'A' set holds it (gt_b_02 record 1, motion 0x182A1: 'C' 0x182A0, set 0x182A0 without it) — a
    /// <see cref="BattleShotBareNode"/>: FUN_02010BB4 still builds the node from the 'C' resource, FUN_0216E3D0 never looks
    /// at the motion, and FUN_0216EB8C ignores FUN_02023894's 0 and starts the controller (vfunc 0x6C = 0x02012354); it draws
    /// nothing and never ends (see <see cref="BattleShotBareNode"/>). Null
    /// only without a 'C' resource (or when a set holds the motion but gives no texture bank).
    /// </summary>
    public IBattleObjNode? CreateNode(int motion)
    {
        if (Create(motion) is { } node) return node;
        if (!res.FindRanged(motion, (byte)'C').Any()) return null;
        foreach (var (a, e) in res.FindRanged(motion, (byte)'A'))
            if (_sets.TryGetValue(e, out var s) && s is not null && s.Motions.Any(m => m.Id == motion)) return null;   // the texture case
        return new BattleShotBareNode();
    }

    /// <summary>The node for <paramref name="motion"/>, or null when no 'C' / 'A' resource serves it.</summary>
    public BattleShotNode? Create(int motion)
    {
        foreach (var (archive, entry) in res.FindRanged(motion, (byte)'C'))
        {
            var node = BindMotion(motion);
            if (node is null || node.Motions.PropertyIndex("GenerateID") < 0) return node;
            // FUN_0216E3D0 creates the whole 'C' tree. GN children run for the shot's
            // lifetime, independently of the fighter and other copies of the same shot.
            if (!_trees.TryGetValue(entry, out var tree))
            {
                try { tree = new AlodFile(res.Read(archive, entry)); }
                catch (InvalidDataException) { tree = null; }
                _trees[entry] = tree;
            }
            if (tree is not null) node.Generators = new BattleGenerators(node.Motions, tree);
            return node;
        }
        return Miss(motion, "no 'C' resource");
    }

    /// <summary>FUN_02023894 on an existing SP01 node, where no ALOD lookup is required.</summary>
    internal BattleShotNode? BindMotion(int motion)
    {
        AlmtMotionSet? set = null;
        foreach (var (a, e) in res.FindRanged(motion, (byte)'A'))
        {
            if (!_sets.TryGetValue(e, out var s))
            {
                try { s = new AlmtMotionSet(res.Read(a, e)); } catch (InvalidDataException) { s = null; }
                _sets[e] = s;
            }
            if (s is not null && s.Motions.Any(m => m.Id == motion)) { set = s; break; }
        }
        if (set is null) return Miss(motion, "no 'A' set holds it");
        if (TextureId(set, motion, 0) is not { } tex || BankOf(tex) is not { } first)
            return Miss(motion, "no TextureID bank");
        var sprite = new Engine.Ov06CharaSprite(first, set, motion);
        BindTexture(sprite, set);
        return new BattleShotNode(sprite, set);
    }

    /// <summary>What FUN_0206C7FC binds to a new 'SP01' widget for an id outside the CommonEffect groups (FUN_02023894 →
    /// FUN_0201C170 over the mounted 'A' resources; no 'C' resource is needed): the motion set holding the motion and
    /// the bank of its TextureID at frame 0. Null when no set holds it or no bank is found.</summary>
    public (DstxBank Bank, AlmtMotionSet Set)? EffectSource(int motion)
    {
        foreach (var (a, e) in res.FindRanged(motion, (byte)'A'))
        {
            if (!_sets.TryGetValue(e, out var s))
            {
                try { s = new AlmtMotionSet(res.Read(a, e)); } catch (InvalidDataException) { s = null; }
                _sets[e] = s;
            }
            if (s is null || !s.Motions.Any(m => m.Id == motion)) continue;
            return TextureId(s, motion, 0) is { } tex && BankOf(tex) is { } b ? (b, s) : null;
        }
        return null;
    }

    private BattleShotNode? Miss(int motion, string why)
    {
        if (_logged.Add(motion)) log?.Invoke($"Battle: shot node 0x{motion:X6} not made ({why})");
        return null;
    }

    // jus_Prop_TextureID::vfunc_09 (0x0202507C) binds the SP01 node of fighters, effects and shots.
    // Keep each fighter's own base palette, including its status colours.
    internal void BindTexture(Engine.Ov06CharaSprite sprite, AlmtMotionSet set, int? baseId = null)
    {
        if (set.PropertyIndex("TextureID") < 0) return;
        var original = sprite.Bank;
        // The track descriptors are immutable for a given motion. Only the
        // key lookup needs to run every frame, including skipped replay frames.
        int previous = -1;
        AlmtMotionSet.Track? track = null;
        sprite.BankResolver = (id, frame) =>
        {
            if (id != previous)
            {
                track = TextureTrack(set, id);
                previous = id;
            }
            return TextureId(set, id, frame, track) is { } tex ? (tex == baseId ? original : BankOf(tex)) : null;
        };
    }

    private DstxBank? BankOf(int id)
    {
        if (_banks.TryGetValue(id, out var b)) return b;
        try { b = new DstxBank(res.Read(id, (byte)'@'), t => res.Read(t, (byte)'B')); }
        catch (Exception e) when (e is FileNotFoundException or KeyNotFoundException or InvalidDataException or NotSupportedException) { b = null; }
        if (b is not null) _banks[id] = b; // later character switches mount additional variants
        return b;
    }

    /// <summary>The SP01 target's TextureID value at <paramref name="frame"/> of the motion, or null without the track.</summary>
    public int? TextureId(AlmtMotionSet set, int motion, int frame) =>
        TextureId(set, motion, frame, TextureTrack(set, motion));

    private static AlmtMotionSet.Track? TextureTrack(AlmtMotionSet set, int motion)
    {
        int prop = set.PropertyIndex("TextureID");
        if (prop < 0) return null;
        foreach (var (target, track) in set.MotionTracks(motion))
            if (track.Property == prop && set.TargetClasses[target] == "SP01") return track;
        return null;
    }

    private int? TextureId(AlmtMotionSet set, int motion, int frame, AlmtMotionSet.Track? track)
    {
        if (track is { } tr)
        {
            if (!tr.Keyed) return BinaryPrimitives.ReadInt32LittleEndian(set.Data.AsSpan(tr.Offset));
            if (tr.Interpolator != 0)
            {
                if (_logged.Add(-motion)) log?.Invoke($"Battle: motion 0x{motion:X6} TextureID with interpolator 0x{tr.Interpolator:X4} not ported; bank kept");
                return null;
            }
            int? v = null;
            for (int p = tr.Offset; ; p += 6)                                         // FUN_0201E1E4: {u16 frame, s32}
            {
                int f = BinaryPrimitives.ReadUInt16LittleEndian(set.Data.AsSpan(p));
                if (f == 0xFFFF || f > frame) break;
                v = BinaryPrimitives.ReadInt32LittleEndian(set.Data.AsSpan(p + 2));
            }
            return v ?? BinaryPrimitives.ReadInt32LittleEndian(set.Data.AsSpan(tr.Offset + 2));   // the first key (the walk back stops there)
        }
        return null;
    }
}

/// <summary>
/// A shot node built from its 'C' resource with no motion bound (<see cref="BattleShotNodeLookup.CreateNode"/>). What follows
/// from the code:
/// <list type="bullet">
/// <item>No collision boxes: FUN_0216EB8C resets the props first (FUN_0207A878) and only the motion binder 0x0201F11C
/// sets CollisionType / Enable / Rect, so the object has no records (<see cref="CollisionMotion"/> = null).</item>
/// <item>The object itself (move, life, the shot type's update, the object pool entry) runs as for any shot.</item>
/// <item>Drawing (traced 2026-12-01): nothing. The drawable's material (+0x14, ctor jus_Class_02094c34 0x020194EC from the
/// drawable ctors 0x0201456C / 0x02014604 / 0x020146B8) starts with texture slot +0xC = DAT_020A1054, the default texture
/// object (the one FUN_02035E88 returns for an unknown id). Only the TextureID property (jus_Prop_TextureID::vfunc_09
/// 0x0202507C → FUN_020250F8 → FUN_02019C74) replaces it, and only the motion binder (vfunc 0xD4 = 0x0201F11C) applies it;
/// the 'C' 0x182A0 SP01 node carries no ALOD properties (node +8 = 0). jus_TagSPD3::vfunc_07 (ITCM 0x01FF804C, asm
/// 0x01FF8084…0x01FF8094) returns without drawing while the slot is DAT_020A1054 (0x0203F5C8 does the same for 2D).
/// When the shooter's CharaData registered a template for the range (FUN_02074728: base + type·0x20, 0x20 ids; for
/// gt_b_02 type 5 = 0x182A0…0x182BF), FUN_02010BB4 returns a clone of it (FUN_02074540) instead; the template is bound
/// with index −1 (FUN_02023894(…, −1) → FUN_0201C170 → vfunc 0xB0 = jus_Class_0209cac0::vfunc_44 0x0201EF6C, which calls
/// the binder only for an index ≥ 0), so it keeps the default texture too, and the clone copies its material
/// (FUN_02019D4C). Nothing is drawn on either path.</item>
/// <item>The end flag (+0x28, vfunc 0x68): vfunc 0x6C (0x02012354) clears it. The node's own controller (vtable
/// 0x0209CEF8, ctor 0x0201B988) is built in loop mode (+0x32 bit 1, ctor (flags &amp; 0xE2) | 2), and its step 0x0201BDEC
/// (vfunc 0xC8, run by the motion task FUN_0201C118) only calls the end (vfunc 0x70 = 0x02012340) on the non-loop branch
/// (asm 0x0201BE20…0x0201BE30), so <see cref="Ended"/> stays false. For the clone path the controller is a
/// jus_Class_0209cac0: its step 0x0201F7EC first runs the base step 0x0209CEF8 vfunc_50 (the same end rule), then only
/// the FF8n → FF0n marker loop (vfunc 0xEC = 0x0201BFA0 → 0x0201F93C) when a marker track is bound (+0x54, set by the
/// binder 0x0201F11C for the track at property +0x6A). The index −1 binding binds no record, so +0x54 stays 0 (cleared
/// at 0x0201F11C) and the clone path ends like the node path (checked 2026-12-16).</item>
/// <item>Reachability: gt_b_02 record 1 (type 7) is the only record whose motion has no set, and nothing fires it (no note
/// command 2 with argument 1 in any gt_b_02 motion set, no follow-up +0x1C / +0x1D and no type-22 +0x1E pointing at it;
/// BattleShotPlayerTests).</item>
/// </list>
/// </summary>
public sealed class BattleShotBareNode : IBattleObjNode
{
    public bool FacingLeft { get; private set; }
    public void SetFacing(bool left) => FacingLeft = left;
    public bool Visible { get; set; }
    public bool Ended { get; set; }
    public (AlmtMotionSet Set, int MotionId, int Starts, int Frame)? CollisionMotion => null;
    public void StepMotion() { }
    public void Draw(IScreen screen, int x, int y) { }
    /// <summary>FUN_0216E3D0: vfunc 0x10 with 0x8A000.</summary>
    public int? DrawPrio { get; set; } = 0x8A000;
}
