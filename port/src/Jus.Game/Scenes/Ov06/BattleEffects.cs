using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// One effect widget spawned by <see cref="BattleEffects"/>: an 'SP01' sprite node playing one motion.
///
/// Lifetime (main FUN_0201BDEC, the motion step): the motion task (FUN_0201C118, run at 0xA0000) evaluates the motion
/// at time t, then advances t by one frame; when t passes the motion length the owner's +0x58 is read
/// (FUN_0201BF90): −1 (set by vfunc 0xDC = FUN_02025278 with −1, as FUN_0206C7FC and CommonEffect_Init do) destroys
/// the node (FUN_02028868: vfunc 0xC, or the deferred delete FUN_02027560). So the cells at t = 0 … length − 1 are
/// shown, one per frame, and the effect is gone in the frame t would become length + 1. A motion with the ALMT loop
/// flag (+0x32 bit 1, set by the binder 0x0201F11C) takes FUN_0201BDEC's other branch: the time wraps (FUN_02013A3C)
/// and neither vfunc 0x70 nor FUN_0201BF90 runs, so a looping effect lives until it is removed.
/// </summary>
public sealed class BattleEffect
{
    private readonly Ov06CharaSprite _sprite;

    internal BattleEffect(uint id, DstxBank bank, AlmtMotionSet motions, BattleShotNodeLookup? nodes = null)
    {
        Id = id;
        _sprite = new Ov06CharaSprite(bank, motions, (int)id);
        nodes?.BindTexture(_sprite, motions);
        var motion = motions.Get((int)id);
        Length = motion.Length;
        Loops = motion.Loop;
    }

    /// <summary>The motion's loop flag (+0x32 bit 1): the effect never ends by itself.</summary>
    public bool Loops { get; }

    /// <summary>The motion (resource) id.</summary>
    public uint Id { get; }
    /// <summary>The motion length in frames.</summary>
    public int Length { get; }
    /// <summary>Node position +0x50 (+0xC / +0x10) in px: world px under the camera node, or relative to
    /// <see cref="Parent"/>.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>The drawable's h-flip (+0x64 vfunc 0x5C = FUN_02032E80, drawable +0x48), set by callers such as the
    /// hit pass (attacker's flip, FUN_0206CF28).</summary>
    public bool Flipped { get => _sprite.Flipped; set => _sprite.Flipped = value; }
    /// <summary>The drawable's vertex colour (widget vfunc 0x104 = FUN_02023BD8), BGR555.</summary>
    public int Colour { get => _sprite.Colour; set => _sprite.Colour = value; }
    /// <summary>FUN_020235DC(node, scale): the same 20.12 scale on every axis; null = the node has none.</summary>
    public int? Scale { get => _sprite.ScaleX; set => _sprite.ScaleX = _sprite.ScaleY = value; }
    /// <summary>vfunc 0xD8 (show / hide; showing re-inserts the drawable, FUN_02014AE0).</summary>
    public bool Visible { get => _sprite.Visible; set { _sprite.Visible = value; Order.Visible = value; } }
    /// <summary>The parent node's world position (FUN_021544C8 re-parents the effect to a character node), or null for
    /// the camera node (DAT_020AFC44).</summary>
    public Func<(int X, int Y)>? Parent { get; set; }
    /// <summary>+0x58 (vfunc 0xDC): −1 = destroyed at the motion end; otherwise the node stays (its motion holds and
    /// <see cref="Ended"/> is set).</summary>
    public int EndAction { get; set; } = -1;
    /// <summary>The motion's task has priority 0xC1000 instead of 0xC0000 (FUN_0206CA8C gives a generator's effect the priority of its
    /// owner's motion + 0x1000): it is stepped after the other motions, for the first time in the frame it is made.</summary>
    internal bool AfterMotions { get; set; }
    /// <summary>The motion has ended (vfunc 0x68).</summary>
    public bool Ended { get; private set; }
    /// <summary>Destroyed (removed from <see cref="BattleEffects.Active"/>).</summary>
    public bool Dead { get; internal set; }
    /// <summary>Destroy the node now (vfunc 8 / 0xC); it is dropped at the next <see cref="BattleEffects.Step"/>.</summary>
    public void Remove() => Dead = true;
    /// <summary>The widget's update group (vfunc 0x94; the draw walk tests it, see
    /// <see cref="BattleTopCompositor.Drawable.Group"/>): 0x100 for FUN_0206C7FC / CommonEffect_Init's templates, else
    /// what the caller sets; null = not traced.</summary>
    public uint? Group { get; set; }
    /// <summary>FUN_02023894 with the bound motion: the binder 0x0201F11C runs again (vfunc 0xD4) and zeroes the time
    /// (+0x38 / +0x3C); then vfunc 0x6C clears the ended flag.</summary>
    public void Rebind()
    {
        Ended = false;
        _sprite.SetMotion(_sprite.MotionId);
    }
    /// <summary>The motion is paused (node +0x28 bit 1: FUN_020282F4 sets, FUN_02028330 clears).</summary>
    public bool Paused { get; set; }
    /// <summary>The node's own task (FUN_02028384) of an effect that follows a generator's flip, FUN_0206CEAC (0x8C000):
    /// <see cref="BattleEffects.RunTasks"/>.</summary>
    public Action<BattleEffect>? Task { get; set; }
    /// <summary>The owner's callback at the motion end (FUN_0201BDEC: owner vfunc 0x78, event 1).</summary>
    public Action? OnEnd { get; set; }
    /// <summary>The motion time in frames.</summary>
    public int Time => _sprite.Frame;
    public int Cell => _sprite.Cell;
    /// <summary>The drawable's place in the 3D display's draw list (display 0x0203B404): DrawPrio, shown state and the
    /// insertion sequence (FUN_02014DC4 re-inserts on a DrawPrio change, FUN_02014AE0 on show), as
    /// <see cref="Widget"/> keeps them. Not part of any widget tree; <see cref="BattleTopCompositor"/> orders it.</summary>
    internal Widget Order { get; private set; } = new() { Visible = false };
    /// <summary>The same widget starts another motion: while it is still shown it stays where it was in the draw list.</summary>
    internal void Continue(BattleEffect before) { if (before.Visible) Order = before.Order; }
    /// <summary>The draw-list insertion sequence (<see cref="Widget.Sequence"/> of <see cref="Order"/>).</summary>
    public long DrawSequence => Order.Sequence;
    /// <summary>The drawable's value (+0x64 vfunc 0x10 = DrawPrio): 0x80000 from CommonEffect_Init / FUN_0206C7FC, the
    /// template's value for a clone (copy ctor 0x0201476C), and FUN_0206CA8C's GN copy. It orders the effect among the
    /// 3D drawables (<see cref="BattleTopCompositor"/>).</summary>
    public int DrawPrio { get => Order.DrawPrio; set => Order.DrawPrio = value; }
    /// <summary>The drawable colour's stored alpha (+0x14 +0x12, 0…255; 0xFF from the ctor 0x02019490).</summary>
    public int Alpha8 { get; private set; } = 0xFF;
    private bool _translucent;
    /// <summary>The widget vfunc 0xF8 = FUN_020239DC on the effect (its own drawable, link index 0): FUN_02015008
    /// (translucency flag and the DrawPrio nudge), then colour vfunc 0x20 (FUN_02019A74).</summary>
    public void SetAlpha(int alphaFx)
    {
        (int dp, _translucent) = BattleDrawable.SetTranslucent(DrawPrio, _translucent, alphaFx != 0x1000);
        DrawPrio = dp;
        Alpha8 = BattleDrawable.Alpha8(alphaFx);
    }
    /// <summary>The node sits under the display root instead of the camera node (FUN_0206CA8C with EffectFlags bit 8:
    /// position (x + 0x80, y + 0x60), no re-parent): <see cref="X"/> / <see cref="Y"/> are screen pixels.</summary>
    public bool ScreenFixed { get; set; }

    /// <summary>The world position of the node origin.</summary>
    public (int X, int Y) World
    {
        get
        {
            if (Parent is null) return (X, Y);
            var (px, py) = Parent();
            return (px + X, py + Y);
        }
    }

    /// <summary>One run of the motion task (FUN_0201C118 → FUN_0201BDEC).</summary>
    internal void Step()
    {
        if (Dead || Ended || Paused) return;
        _sprite.Update();
        if (!_sprite.Ended) return;
        Ended = true;                                                            // vfunc 0x70
        OnEnd?.Invoke();                                                         // owner vfunc 0x78
        if (EndAction == -1) Dead = true;                                        // FUN_0201BF90 → FUN_02028868
    }

    internal void Draw(IScreen screen, Func<int, int, (int X, int Y)> toScreen, (int X, int Y) fixedOffset = default)
    {
        if (Dead) return;
        var (wx, wy) = World;
        var (sx, sy) = ScreenFixed ? (wx + fixedOffset.X, wy + fixedOffset.Y) : toScreen(wx, wy);
        _sprite.Draw(screen, sx, sy);
    }
}

/// <summary>
/// CommonEffect.cpp (main) for the battle: CommonEffect_Init 0x0206C244 and the spawn FUN_0206C7FC.
///
/// <para>CommonEffect_Init(parent) stores the parent node (DAT_020AFC44; the battle passes camera node A, DAT_02172968
/// +4, from Battle_Add 0x0214D3F8) and for each of the 4 groups i mounts the archive named by the pointer table
/// 0x0209E050[i] ("efc/comm_a.aar", "efc/comm_b.aar", "efc/comm_c.aar", "efc/comm_g.aar"), finds the node resource
/// 0x020923B4[i] (0x210000, 0x220000, 0x230000, 0x240000), makes a template 'SP01' widget with motion = that id,
/// drawable value 0x80000, +0x58 = −1, update group 0x100 (vfunc 0x94), parent = DAT_020AFC44, and registers the
/// creator FUN_02074540 for ids [base, base + 0x400) (FUN_020107F4). Each archive holds one DSTX bank (type 0x83, the
/// texture is the DSIG of the same id), one ALMT motion set (target 'SP01': TextureID constant, BoundsIndex keyed),
/// and an ALOD node.</para>
///
/// <para>FUN_0206C7FC(id, x, y, attach): ids in [0x210000, 0x24FFFF] clone the template of group ((id &amp; 0xF0000)
/// &gt;&gt; 16) − 1 (vfunc 0x18), parent it to DAT_020AFC44, play motion id (FUN_02023924), set position (x, y) &lt;&lt; 12
/// (FUN_0206C9F8 → node +0x50), clear the motion's ended flag (vfunc 0x6C) and show it. Other ids make a new 'SP01'
/// widget (FUN_020329D4; with attach: the creator registered for the id, FUN_02010ADC, and its 'SP01' child), bind
/// motion id from any mounted motion set (FUN_02023894 → FUN_0201C170), position, drawable value 0x80000, +0x58 = −1,
/// show, group 0x100. Both return the widget; callers set its flip (drawable vfunc 0x5C) or re-parent it
/// (FUN_021544C8).</para>
///
/// <para>The motion's TextureID constant track names the DSTX bank (resource '@' of that id) and BoundsIndex picks
/// the cell, as for every 'SP01' node. Banks outside the four groups (stage items 0x40xxxx, shots, characters…) are
/// made known with <see cref="Register"/> (the native stand-in for "mounted").</para>
///
/// The 'GN' generator nodes (CreateImpFunc 0x0206C57C, FUN_0206CA8C) are <see cref="BattleGenerators"/> (2026-11-18); they set
/// <see cref="BattleEffect.DrawPrio"/> / <see cref="BattleEffect.ScreenFixed"/>.
/// The drawable value (vfunc 0x10, 0x80000 here) orders the effects among the 3D layer's drawables, and the alpha
/// (vfunc 0xF8 → <see cref="BattleEffect.SetAlpha"/>) is the polygon alpha: see <see cref="BattleTopCompositor"/>.
/// </summary>
public sealed class BattleEffects
{
    /// <summary>0x0209E050 (4 archive-name pointers) and 0x020923B4 (4 group node ids).</summary>
    public const uint ArchiveTableAddress = 0x0209E050, GroupIdAddress = 0x020923B4;

    private readonly (DstxBank Bank, AlmtMotionSet Motions)?[] _groups = new (DstxBank, AlmtMotionSet)?[4];
    private readonly List<(DstxBank Bank, AlmtMotionSet Motions, int TemplateDrawPrio)> _sources = [];
    private readonly List<BattleEffect> _active = [];
    private BattleShotNodeLookup? _templateNodes;

    /// <summary>The live effects, oldest first.</summary>
    public IReadOnlyList<BattleEffect> Active => _active;

    /// <summary>CommonEffect_Init with the archive names and group ids read from the JUS tables (null when they are
    /// missing: then only <see cref="Register"/>ed banks spawn).</summary>
    public BattleEffects(ResourceManager res, JusTables? tables, Action<string>? log = null)
    {
        if (tables is null) return;
        string[] names;
        uint[] ids;
        try
        {
            names = new string[4];
            ids = new uint[4];
            for (int i = 0; i < 4; i++)
            {
                uint p = BinaryPrimitives.ReadUInt32LittleEndian(tables.ReadRange(ArchiveTableAddress + (uint)i * 4, 4));
                var s = tables.ReadRange(p, 16);
                int n = Array.IndexOf(s, (byte)0);
                names[i] = System.Text.Encoding.ASCII.GetString(s, 0, n < 0 ? s.Length : n);
                ids[i] = BinaryPrimitives.ReadUInt32LittleEndian(tables.ReadRange(GroupIdAddress + (uint)i * 4, 4));
            }
        }
        catch (KeyNotFoundException)
        {
            log?.Invoke("Battle: CommonEffect tables not exported (re-run jus extract); no effects");
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            try
            {
                res.Mount(names[i]);
                int id = (int)ids[i];
                var bank = new DstxBank(res.Read(id, (byte)'@'), t => res.Read(t, (byte)'B'));
                _groups[i] = (bank, new AlmtMotionSet(res.Read(id, (byte)'A')));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException)
            {
                log?.Invoke($"Battle: effect archive {names[i]} not loaded ({e.Message})");
            }
        }
    }

    /// <summary>Make a motion set and its bank known to the generic spawn path (ids outside 0x210000–0x24FFFF): the
    /// stand-in for an archive being mounted (FUN_0201C170 finds the motion in any mounted motion set).</summary>
    /// <para><paramref name="templateDrawPrio"/> is the DrawPrio of the template widget the id's creator clones
    /// (<see cref="Clone"/>): the character templates of FUN_02074728 (FUN_02074C74 → FUN_02010ADC) keep their
    /// drawable's default <see cref="BattleDrawable.DefaultDrawPrio"/>; FUN_0206C7FC sets 0x80000 itself.</para>
    public void Register(DstxBank bank, AlmtMotionSet motions, int templateDrawPrio = BattleDrawable.EffectDrawPrio)
        => _sources.Add((bank, motions, templateDrawPrio));

    /// <summary>
    /// FUN_02074728 / FUN_02074CF4: FUN_02074C74(first) = FUN_02010ADC(0, first), which builds the template from the 'C'
    /// node found by the ranged search FUN_02010644(first | 0x43000000) (FUN_02010990); with none it returns 0 and the range
    /// is not registered (no log: the original is silent). The template's widget then plays the first motion from
    /// <paramref name="resId"/> upward that exists (the FUN_02023894 loop), so its bank is that motion's SP01 TextureID at
    /// frame 0 (<see cref="BattleShotNodeLookup.TextureId"/>; an '@' bank at the id itself when there is one). The range is
    /// then FUN_020107F4(FUN_02074540, first, count).
    /// </summary>
    internal void RegisterTemplate(ResourceManager res, int resId, ref BattleShotNodeLookup? nodes, Action<string> log)
    {
        if (!res.FindRanged(resId, (byte)'C').Any()) return;                    // FUN_02074C74 returned 0
        try
        {
            var (a, e) = res.FindRanged(resId, (byte)'A').First();
            var motions = new AlmtMotionSet(res.Read(a, e));
            int first = motions.Motions.Select(m => m.Id).Where(m => m >= resId).DefaultIfEmpty(-1).Min();
            DstxBank? bank = null;
            try { bank = new DstxBank(res.Read(resId, (byte)'@'), t => res.Read(t, (byte)'B')); }
            catch (FileNotFoundException) { }
            if (bank is null && first >= 0)
            {
                nodes ??= new BattleShotNodeLookup(res, log);
                if (nodes.TextureId(motions, first, 0) is { } tex)
                    bank = new DstxBank(res.Read(tex, (byte)'@'), t => res.Read(t, (byte)'B'));
            }
            if (bank is null) throw new FileNotFoundException("no bank for its first motion");
            // The template supplies the initial bank. Each clone plays its own
            // TextureID track (0x0206CA8C → 0x02023894), including mid-motion changes.
            _templateNodes = nodes ??= new BattleShotNodeLookup(res, log);
            Register(bank, motions, BattleDrawable.DefaultDrawPrio);            // template: the drawable default (FUN_02074C74)
        }
        catch (Exception e) when (e is FileNotFoundException or KeyNotFoundException or IOException or InvalidDataException or NotSupportedException or InvalidOperationException)
        {
            log($"character effect template 0x{resId:X} not loaded ({e.Message})");
        }
    }

    /// <summary>FUN_0206C7FC(id, x, y, attach): an effect at world pixel (x, y). Null when no known motion set has the
    /// id (the original then has a widget with no motion).</summary>
    public BattleEffect? Spawn(uint id, int x, int y, bool attach = false)
    {
        var e = Create(id, out _);
        if (e is null) return null;
        e.X = x; e.Y = y;
        e.DrawPrio = BattleDrawable.EffectDrawPrio;                                // FUN_0206C7FC: drawable vfunc 0x10(0x80000)
        e.Group = 0x100;                                                           // FUN_0206C7FC: vfunc 0x94(0x100)
        e.Visible = true;                                                          // vfunc 0xD8(1)
        return e;
    }

    /// <summary>The creator path of FUN_0206CA8C: FUN_02010ADC(0, id) → FUN_02074540 clones the template registered
    /// for the id (vfunc 0x18; the copy ctor 0x0201476C keeps the template's DrawPrio and alpha) and shows it
    /// (vfunc 0xD8(1)). The four CommonEffect groups' templates have 0x80000 (CommonEffect_Init 0x0206C244).</summary>
    public BattleEffect? Clone(uint id)
    {
        var e = Create(id, out int templatePrio);
        if (e is null) return null;
        e.DrawPrio = templatePrio;
        e.Group = 0x100;                                                           // the template's group (CommonEffect_Init), copied by 0x0202716C
        e.Visible = true;
        return e;
    }

    /// <summary>A widget of a given bank playing motion <paramref name="id"/> of <paramref name="motions"/>
    /// (FUN_020329EC(resource) → FUN_020250F8, then FUN_02023894(widget, id, 0)), added to the live widgets whose motion
    /// task this class steps; not shown, DrawPrio not set (the caller does both, e.g. the KO pop-ups FUN_0215F744).
    /// Null when the motion set has no such motion.</summary>
    public BattleEffect? CreateWidget(DstxBank bank, AlmtMotionSet motions, uint id)
    {
        if (!Has(motions, id)) return null;
        var e = new BattleEffect(id, bank, motions);
        _active.Add(e);
        return e;
    }

    /// <summary>FUN_0206C7FC's path for an id outside the four groups, with the motion set and bank found by the caller
    /// (the 'A' resources that hold the motion, FUN_02023894 → FUN_0201C170, and the motion's TextureID bank): a new
    /// widget at world pixel (x, y), drawable value 0x80000, shown.</summary>
    public BattleEffect? SpawnFrom(DstxBank bank, AlmtMotionSet motions, uint id, int x, int y)
    {
        var e = CreateWidget(bank, motions, id);
        if (e is null) return null;
        e.X = x; e.Y = y;
        e.DrawPrio = BattleDrawable.EffectDrawPrio;
        e.Group = 0x100;                                                           // FUN_0206C7FC: vfunc 0x94(0x100)
        e.Visible = true;
        return e;
    }

    private BattleEffect? Create(uint id, out int templatePrio)
    {
        templatePrio = BattleDrawable.EffectDrawPrio;
        (DstxBank Bank, AlmtMotionSet Motions)? src = null;
        if (id is >= 0x210000 and <= 0x24FFFF)
        {
            int g = (int)((id & 0xF0000) >> 16) - 1;
            if ((uint)g < 4 && _groups[g] is { } grp && Has(grp.Motions, id)) src = grp;
        }
        else
            foreach (var s in _sources)
                if (Has(s.Motions, id)) { src = (s.Bank, s.Motions); templatePrio = s.TemplateDrawPrio; break; }
        if (src is not { } found) return null;
        var e = new BattleEffect(id, found.Bank, found.Motions, id is >= 0x210000 and <= 0x24FFFF ? null : _templateNodes);
        _active.Add(e);
        return e;
    }

    /// <summary>FUN_0215F6E4(chara, id, flag): flag 0 = at the character's move-object position (+0x1A8 → +0x10 →
    /// +0x5C, +0xC / +0x10 &gt;&gt; 8); flag 1 = FUN_0206C7FC(id, 0, 0, 0) re-parented to the character's node
    /// (FUN_021544C8 with *(chara +0x1A0)), so it follows the character where it is shown.</summary>
    public BattleEffect? SpawnOnChara(uint id, BattleMoveObject move, bool attached)
    {
        if (!attached) return Spawn(id, move.X >> 8, move.Y >> 8);
        var e = Spawn(id, 0, 0);
        if (e is not null) e.Parent = () => (move.ShownX >> 8, move.ShownY >> 8);
        return e;
    }

    private static bool Has(AlmtMotionSet m, uint id)
    {
        foreach (var x in m.Motions) if (x.Id == (int)id) return true;
        return false;
    }

    /// <summary>The motions of the effects that are not a generator's (0xC0000), then the dead are removed. <paramref name="runs"/> = the world's group test
    /// (<see cref="BattleHitStop.Runs"/>). The motion list takes a new motion in front of the others (FUN_0201CCA0) and the
    /// runner 0x02012AB8 is already past that place, so an effect started by another motion takes its first step a frame
    /// later: call this before the motions that make effects.</summary>
    public void Step(Func<uint, bool>? runs = null) => Step(false, runs);

    /// <summary>The motions of the generators' effects (<see cref="BattleEffect.AfterMotions"/>, 0xC1000): call this after all other
    /// motions of the frame.</summary>
    public void StepGenerated(Func<uint, bool>? runs = null) => Step(true, runs);

    private void Step(bool generated, Func<uint, bool>? runs)
    {
        for (int i = _active.Count - 1; i >= 0; i--)
            if (_active[i].AfterMotions == generated && (runs is null || _active[i].Group is not { } g || runs(g))) _active[i].Step();
        _active.RemoveAll(e => e.Dead);
    }

    /// <summary>The effects' own tasks FUN_0206CEAC (0x8C000: after the characters, before the camera).</summary>
    public void RunTasks()
    {
        for (int i = _active.Count - 1; i >= 0; i--)
            if (!_active[i].Dead) _active[i].Task?.Invoke(_active[i]);
    }

    /// <summary>Destroy every effect (battle cleanup 0x0214DFFC → FUN_0206C5B4).</summary>
    public void Clear() => _active.Clear();

    /// <summary>Draw the live effects in creation order, ignoring the draw list (tests / tools).</summary>
    public void Draw(IScreen screen, Func<int, int, (int X, int Y)> toScreen)
    {
        foreach (var e in _active) e.Draw(screen, toScreen);
    }

    /// <summary>The live, shown effects as 3D-layer drawables for <see cref="BattleTopCompositor"/>, with their draw-list
    /// entries (<see cref="BattleEffect.Order"/>).</summary>
    internal IEnumerable<(Widget Order, BattleTopCompositor.Drawable Drawable)> Drawables(Func<int, int, (int X, int Y)> toScreen,
        (int X, int Y) fixedOffset = default)
    {
        foreach (var e in _active)
            if (!e.Dead && e.Visible)
                yield return (e.Order, new BattleTopCompositor.Drawable(e.DrawPrio, e.Alpha8, s => e.Draw(s, toScreen, fixedOffset), e.Group));
    }
}
