using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// One 'GN' generator node of a battle character (class CommonEffect_0209e114, made by CommonEffect::CreateImpFunc
/// 0x0206C57C for the ALOD type 'GN  ', registered by FUN_02015BE8): a child of the character's sprite node named
/// GN01…GN09 in the character's ALOD tree. The character motion set's targets GN01–GN04 are bound to it by name
/// (FUN_0201EB60: node vfunc 0xB0(target class)), so its tracks run on the character's motion time.
/// Fields (offsets of the node): position +0x50 (+0xC / +0x10, 20.12) = 2DPos (2 × s16 px, jus_Class_02098c48 vfunc_09
/// 0x02024D64), +0x78 ParentLink (u8 ≠ 0, 0x02016348; 0 from the ctor 0x02015D0C), +0x80 EffectFlags (u16; 0 from the
/// ctor 0x0206CA4C), the drawable value = DrawPrio (s32 20.12, jus_Prop_DrawPrio vfunc_09 0x020252A8), and the link
/// list (vfunc 0xAC / 0xC0 / 0xB4: index 0 is the node itself, 1… the effects it spawned).
/// </summary>
public sealed class BattleGeneratorNode(string name)
{
    public string Name { get; } = name;
    public short X, Y;
    public bool ParentLink;
    public ushort EffectFlags;
    /// <summary>The node drawable's value (+0x64; DrawPrio): the drawable comes from the factory FUN_02024A30 that
    /// CreateImpFunc 0x0206C57C passes to the base ctor (ALWidgetBase 0x02021848: +0x64 = factory(node)), i.e.
    /// jus_Class_02095a08 0x02014604 → <see cref="BattleDrawable.DefaultDrawPrio"/> (0xC4000); a DrawPrio track sets it
    /// (vfunc 0x10), and FUN_02015008 nudges it when its alpha changes.</summary>
    public int DrawPrio = BattleDrawable.DefaultDrawPrio;
    /// <summary>The node drawable's stored alpha (colour +0x12, 0xFF from 0x02019490), set by the Alpha track.</summary>
    public int Alpha8 = 0xFF;
    internal bool Translucent;
    /// <summary>FUN_0206CE84: the node's alpha as 20.12 (a8 &lt;&lt; 18 / 0x3FC0).</summary>
    public int AlphaFx => BattleDrawable.AlphaFx(Alpha8);
    /// <summary>The effects in the link list (vfunc 0xB4), oldest first.</summary>
    public List<BattleEffect> Links { get; } = [];
}

/// <summary>
/// The GN generator nodes of one character and their motion tracks.
///
/// <para>Tracks: the binder 0x0201F11C applies the constant tracks when the motion starts (vfunc 0x24) and evaluates
/// the keyed tracks in their order on every evaluation (vfunc 0xCC = 0x0201F734, once per motion time: at the bind and
/// in the motion task FUN_0201C118 before the step). 2DPos, ParentLink, DrawPrio and EffectFlags have no interpolator
/// (property +4 = 0 from the base ctor 0x0202C4AC) and use the step evaluator FUN_0201E1E4 (the last key at or before
/// the time; keys of (size + 1) / 2 + 1 halfwords). GenerateID (jus_Prop_GenerateID, evaluator FUN_02016220, keys
/// {u16 frame, u32 id}) calls the node's vfunc 0x124 = FUN_0206CA8C(node, id) when the time equals a key's frame and
/// the id is not 0.</para>
///
/// <para>FUN_0206CA8C(node, id) (when 0x020AFC41 is 0): the effect from the creator of the id (FUN_02010ADC → the
/// CommonEffect / CharaData templates, <see cref="BattleEffects.Spawn"/>), linked to the node (vfunc 0xB4), plays
/// motion id; x / y = the node's 2DPos, x negated when the character's sprite is flipped unless EffectFlags bit 1; the
/// effect takes the character's flip unless bit 2. ParentLink 0: bit 8 clear → under the camera node at the
/// character's position + (x, y); bit 8 set → (x + 0x80, y + 0x60) under the display root. ParentLink set: under the
/// character's node at (x, y); bit 0x10 → task FUN_0206CEAC (follow the character's flip, mirroring x). Drawable value:
/// bit 8 clear → the node's DrawPrio when ≠ 0x80000; set → DrawPrio − 0x33000. +0x58 = −1 (destroyed at its end).</para>
///
/// <para>Commands of the character note callback FUN_02157A44: 4 → FUN_0206C650 (for GN01…GN09 until one is missing:
/// every live linked effect is destroyed, newest first), 5 → FUN_0206C760 (the oldest live linked effect of the first
/// GN node that has one is destroyed).</para>
///
/// <para>Alpha (2026-11-26): the "Alpha" track (jus_Prop_Alpha, same base 0x020985B8 as DrawPrio, so the step
/// evaluator; vfunc_09 0x020253AC: the s32 20.12 value through the float pair FUN_020252F4 / ×4096.0f, then node
/// vfunc 0xF8) runs the GN node's vfunc 0xF8 = FUN_020239DC (vtable 0x0209E114 +0xF8): for every entry of the link
/// list (count vfunc 0xAC = FUN_0201542C: +0x74 + 1; entry vfunc 0xC0 = FUN_02015410, 0 = the node itself) the entry's
/// drawable gets FUN_02015008 (translucency flag, DrawPrio nudge) and the colour alpha. So it fades the node and the
/// live effects it spawned. FUN_0206CA8C gives a new effect the node's alpha (FUN_0206CE84) when it is not 0x1000.
/// (Where a clone has a separate 'SP01' child — FUN_0206CA8C's r8 ≠ r4 — FUN_020239DC reaches the clone's root
/// drawable; the port's effects are one node.)</para>
///
/// <para>The 0x020AFC41 switch: written only by TopMenu_CharaCreate (ov00 0x02155CB4, = 1, so the top menu's
/// character display spawns no GN effects) and its cleanup 0x0215608C (= 0); in battle it is 0.</para>
///
/// Not translated: the ParentLink path's vfunc 0xA0(0x8C000) = FUN_02012964 (the effect node's own task priority,
/// re-inserted in the run list: its task FUN_0206CEAC runs at 0x8C000 instead of with the motions; it only reads the
/// character's flip, which the characters' task 0x85000 has already set, so the port runs it in the motion step) and
/// its vfunc 0x24 (traced 2026-12-16: the task callback's user value at object +0x10 — the way Battle_CharaCreate hands
/// the chara to FUN_02156DDC — here the value from the character motion's vfunc 0xD0 / 0x14C / 0x20; the callback
/// FUN_0206CEAC reads +0x44 / +0x50 / +0x64 only, and FUN_0206C650 / C760 / CE84 / CA28 / 0x020239DC never read +0x10, so
/// nothing in the effect code uses it).
/// </summary>
public sealed class BattleGenerators
{
    private readonly AlmtMotionSet _set;
    private readonly BattleGeneratorNode?[] _byTarget;
    private readonly List<BattleGeneratorNode> _nodes = [];
    private readonly int _p2DPos, _pParentLink, _pDrawPrio, _pEffectFlags, _pGenerateId, _pAlpha;
    private int _evalStarts = -1, _evalFrame = -1;

    /// <summary>The GN nodes from the ALOD tree (type 'GN  '), bound to the motion set's targets with the same class.</summary>
    public BattleGenerators(AlmtMotionSet set, AlodFile? tree)
        : this(set, tree?.Nodes.Where(n => n.Type == "GN  ").Select(n => n.Id) ?? []) { }

    internal static BattleGenerators Item(AlmtMotionSet set) => new(set, ["GN01"]); // FUN_021652D8

    private BattleGenerators(AlmtMotionSet set, IEnumerable<string> names)
    {
        _set = set;
        _byTarget = new BattleGeneratorNode?[set.TargetClasses.Count];
        foreach (string name in names) _nodes.Add(new BattleGeneratorNode(name));
        for (int t = 0; t < _byTarget.Length; t++)
            _byTarget[t] = _nodes.FirstOrDefault(n => n.Name == set.TargetClasses[t]);
        _p2DPos = set.PropertyIndex("2DPos");
        _pParentLink = set.PropertyIndex("ParentLink");
        _pDrawPrio = set.PropertyIndex("DrawPrio");
        _pEffectFlags = set.PropertyIndex("EffectFlags");
        _pGenerateId = set.PropertyIndex("GenerateID");
        _pAlpha = set.PropertyIndex("Alpha");
    }

    public IReadOnlyList<BattleGeneratorNode> Nodes => _nodes;

    /// <summary>
    /// The evaluation at motion time <paramref name="frame"/> (once per time: a new motion start or a new frame);
    /// <paramref name="spawn"/> is FUN_0206CA8C.
    /// </summary>
    public void Evaluate(int motionId, int motionStarts, int frame, Action<BattleGeneratorNode, uint> spawn)
    {
        bool start = motionStarts != _evalStarts;
        if (!start && frame == _evalFrame) return;
        _evalStarts = motionStarts;
        _evalFrame = frame;
        var tracks = _set.MotionTracks(motionId);
        var d = _set.Data;
        if (start)                                                                    // the binder's constant tracks
            foreach (var (t, tr) in tracks)
                if (!tr.Keyed && Node(t) is { } n) Apply(n, tr.Property, d, tr.Offset);
        foreach (var (t, tr) in tracks)
        {
            if (!tr.Keyed || Node(t) is not { } n) continue;
            if (tr.Property == _pGenerateId)
            {
                for (int p = tr.Offset; ; p += 6)                                       // FUN_02016220
                {
                    int f = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p));
                    if (f == 0xFFFF || f > frame) break;
                    uint id = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p + 2));
                    if (f == frame && id != 0) spawn(n, id);
                }
                continue;
            }
            int size = Size(tr.Property);
            if (size == 0) continue;
            int stride = ((size + 1) >> 1) * 2 + 2, at = -1;                            // FUN_0201E1E4
            for (int p = tr.Offset; ; p += stride)
            {
                int f = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p));
                if (f == 0xFFFF || f > frame) break;
                at = p + 2;
            }
            if (at < 0) at = tr.Offset + 2;                                             // (the first key, as the walk back stops there)
            Apply(n, tr.Property, d, at);
        }
    }

    private BattleGeneratorNode? Node(int target) => target < _byTarget.Length ? _byTarget[target] : null;

    private int Size(int prop) =>
        prop == _p2DPos ? 4 : prop == _pDrawPrio ? 4 : prop == _pAlpha ? 4 : prop == _pEffectFlags ? 2 : prop == _pParentLink ? 1 : 0;

    private void Apply(BattleGeneratorNode n, int prop, byte[] d, int at)
    {
        if (prop == _p2DPos)
        {
            n.X = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at));
            n.Y = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at + 2));
        }
        else if (prop == _pParentLink) n.ParentLink = d[at] != 0;
        else if (prop == _pDrawPrio) n.DrawPrio = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(at));
        else if (prop == _pEffectFlags) n.EffectFlags = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(at));
        else if (prop == _pAlpha) SetAlpha(n, BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(at)));
    }

    /// <summary>The GN node's vfunc 0xF8 = FUN_020239DC: the node's own drawable, then each live linked effect.</summary>
    public static void SetAlpha(BattleGeneratorNode n, int alphaFx)
    {
        (n.DrawPrio, n.Translucent) = BattleDrawable.SetTranslucent(n.DrawPrio, n.Translucent, alphaFx != 0x1000);
        n.Alpha8 = BattleDrawable.Alpha8(alphaFx);
        n.Links.RemoveAll(x => x.Dead);
        foreach (var e in n.Links) e.SetAlpha(alphaFx);
    }

    /// <summary>FUN_0206CA8C(node, id) for a character at world pixel (<paramref name="charaX"/>, <paramref name="charaY"/>).</summary>
    public static BattleEffect? Spawn(BattleEffects effects, BattleGeneratorNode node, uint id, Func<(int X, int Y)> chara,
        Func<bool> charaFlipped, uint? group)
    {
        var e = effects.Clone(id);                                                      // FUN_02010ADC → the creator's clone
        if (e is null) return null;
        e.Group = group;                                                                // vfunc 0x94(the owner node's +0x3C)
        e.AfterMotions = true;                                                          // 0x0206CE0C: the owner's motion priority + 0x1000
        node.Links.RemoveAll(x => x.Dead);
        node.Links.Add(e);                                                              // vfunc 0xB4
        bool flip = charaFlipped();
        int x = node.X, y = node.Y;
        ushort fl = node.EffectFlags;
        if ((fl & 1) == 0 && flip) x = -x;
        if ((fl & 2) == 0) e.Flipped = flip;
        if (!node.ParentLink)
        {
            if ((fl & 8) == 0)
            {
                var (cx, cy) = chara();
                e.X = cx + x; e.Y = cy + y;
            }
            else
            {
                e.ScreenFixed = true;
                e.X = x + 0x80; e.Y = y + 0x60;
            }
        }
        else
        {
            e.Parent = chara;
            e.X = x; e.Y = y;
            if ((fl & 0x10) != 0)
                e.Task = ef =>                                                          // FUN_0206CEAC
                {
                    bool pf = charaFlipped();
                    if (pf == ef.Flipped) return;
                    ef.Flipped = pf;
                    ef.X = -ef.X;
                };
        }
        if ((fl & 8) == 0) { if (node.DrawPrio != 0x80000) e.DrawPrio = node.DrawPrio; }
        else e.DrawPrio = node.DrawPrio - 0x33000;
        if (node.AlphaFx != 0x1000) e.SetAlpha(node.AlphaFx);                           // FUN_0206CE84 → vfunc 0xF8
        e.EndAction = -1;
        e.Visible = true;                                                               // vfunc 0xD8(1)
        return e;
    }

    /// <summary>The nodes GN01, GN02 … in name order, stopping at the first missing one (FUN_0206C6F0 searches).</summary>
    private IEnumerable<BattleGeneratorNode> Numbered()
    {
        for (int k = 1; k <= 9; k++)
        {
            var n = _nodes.FirstOrDefault(x => x.Name == "GN0" + k);
            if (n is null) yield break;
            yield return n;
        }
    }

    /// <summary>FUN_0206C650: every live linked effect of every GN node is destroyed (newest first).</summary>
    public void RemoveAll()
    {
        foreach (var n in Numbered())
        {
            for (int i = n.Links.Count - 1; i >= 0; i--)
                if (!n.Links[i].Dead) n.Links[i].Remove();
            n.Links.RemoveAll(x => x.Dead);
        }
    }

    /// <summary>FUN_0206C760: the oldest live linked effect of the first GN node that has one is destroyed.</summary>
    public void RemoveOldest()
    {
        foreach (var n in Numbered())
            foreach (var e in n.Links)
                if (!e.Dead) { e.Remove(); return; }
    }
}
