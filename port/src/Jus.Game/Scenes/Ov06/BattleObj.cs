namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The display node of a battle object (object +8, and +0xC for the outer node where the original keeps two): what the
/// object manager and its users need from it. Characters, shots, stage objects and support objects each supply one.
/// </summary>
public interface IBattleObjNode
{
    /// <summary>The motion's node sleeps (FUN_020282F4): its controller is off the run list (FUN_020123D8), so nothing is evaluated and
    /// the time stands still.</summary>
    bool Asleep => false;
    /// <summary>The node's flip flag (node +4 → +0x64 → +0x48), read by FUN_02168F6C / FUN_0216AB3C.</summary>
    bool FacingLeft { get; }
    /// <summary>Node +4 → +0x64 vfunc 0x5C (the flip).</summary>
    void SetFacing(bool left);
    /// <summary>Node +4 vfunc 0xD8 (shown / hidden).</summary>
    bool Visible { get; set; }
    /// <summary>The motion set and motion the collision props read their CollisionType/Enable/Rect tracks from
    /// (null when the node has none), the motion start counter and the frame (the motion binder 0x0201F11C).</summary>
    (Assets.AlmtMotionSet Set, int MotionId, int Starts, int Frame)? CollisionMotion { get; }
    /// <summary>The motion task (FUN_0201C118, run at 0xA0000): advance one frame.</summary>
    void StepMotion();
    /// <summary>Called when the motion's time is set from outside its task (vfunc 0xB8 / 0xBC / 0xEC / 0xFC): the setters 0x0201F9B8
    /// and 0x0201BFF0 end with vfunc 0xCC, which evaluates the keyed tracks at the new time at once (<see cref="BattleObj.Evaluate"/>).</summary>
    Action? TimeSet { get => null; set { } }
    /// <summary>Draw at the screen position of the object's world position.</summary>
    void Draw(IScreen screen, int x, int y);
    /// <summary>The node deletion of FUN_02083DE0 (node vfunc 8).</summary>
    void Delete() { }
    /// <summary>The node drawable's DrawPrio on the 3D display (0x0203B404), where the creating code sets one (null:
    /// not traced; <see cref="BattleTopCompositor"/> then draws the node behind the ordered 3D drawables).</summary>
    int? DrawPrio => null;
    /// <summary>The node's task group (node +4 vfunc 0x94) where the creating code sets one; null = the group copied
    /// from the creator (not traced). During the hit-stop the node's motion runs only while
    /// <see cref="BattleHitStop.Runs"/>.</summary>
    uint? TaskGroup => null;
    /// <summary>Node vfunc 0x94 (ALObjectImp::vfunc_37 0x0202843C: group +0x3C = g | 0x80000000) where a node keeps it;
    /// a no-op for nodes the port does not gate.</summary>
    void SetTaskGroup(uint group) { }
}

/// <summary>
/// One object of the battle object manager (BattleObj.cpp, a 0x40-byte entry of the pool of 0xC0 at manager +0x12D8):
/// +8 display node, +0xC outer node, +0x10 collision object (FUN_0207C988), +0x14 collision props
/// (Battle_CharaPropChrInit 0x0207A744 via FUN_02083A58), +0x18 note track, +0x1C, +0x20 character, +0x24 update
/// callback (default FUN_02083FC8, returns), +0x28 destroy callback (default FUN_02083FC4, returns), +0x2C flags,
/// +0x30 the init callback's result (or a box when +0x2C bit 0x40), +0x38 update list (−1 none), +0x39.
/// </summary>
public sealed class BattleObj
{
    internal BattleObj(BattleObjManager manager) => Manager = manager;

    public BattleObjManager Manager { get; }
    /// <summary>+8 (FUN_020839C0 sets it, with the props, the note track, collision +0x30 and move +8).</summary>
    public IBattleObjNode? Node { get; private set; }
    /// <summary>+0x10: the battle collision object (its +0x5C move object is <see cref="BattleHitObject.Move"/>).</summary>
    public BattleHitObject? Col { get => _hit; internal set { _hit = value; if (value is not null) value.Works = _works; } }
    private BattleHitObject? _hit;
    /// <summary>+0x10 → +0x60: the collision engine object.</summary>
    public BattleColObj? ColObj { get; internal set; }
    /// <summary>+0x14: the collision props (one block of 7 slots, BattleProp.cpp).</summary>
    public BattleColProps? Props { get; internal set; }
    /// <summary>+0x10 → +8: the collision records.</summary>
    public List<BattleHitBox> Records { get; internal set; } = [];
    /// <summary>+0x10 → +0x6C → +0xC: the collision records of types ≥ 0x100 (the owner's chr/col file, FUN_0207D440).</summary>
    public BattleColWorks? Works { get => _works; set { _works = value; if (_hit is not null) _hit.Works = value; } }
    private BattleColWorks? _works;
    /// <summary>+0x10 → +0x3C (characters keep theirs in <see cref="BattleScene.Fighter.Col3C"/>).</summary>
    public uint Col3C
    {
        get => _get3C?.Invoke() ?? _col3C;
        set { if (_set3C is not null) _set3C(value); else _col3C = value; }
    }
    private uint _col3C;
    private Func<uint>? _get3C;
    private Action<uint>? _set3C;
    internal void Bind3C(Func<uint> get, Action<uint> set) { _get3C = get; _set3C = set; }
    /// <summary>+0x18: the note track (characters).</summary>
    public BattleNoteTrack? Notes { get; set; }
    /// <summary>+0x1C (copied to props +0xE0 by FUN_020839C0).</summary>
    public int Value1C { get; set; }
    /// <summary>+0x20: the character (Battle_CharaCreate's work) for character objects; FUN_02083950 passes the facing to
    /// it (FUN_0207506C).</summary>
    public object? Chara { get; set; }
    /// <summary>+0x24: the update callback the tasks 0x9F000 (list 0) / 0x9C000 (list 1) call (FUN_02083B74 sets it).</summary>
    public Action<BattleObj> Update { get; internal set; } = static _ => { };
    /// <summary>+0x28: the destroy callback FUN_02083DE0 calls (the user sets it after creation).</summary>
    public Action<BattleObj> Destroy { get; set; } = static _ => { };
    /// <summary>+0x2C: bit 0 destroy requested (FUN_02083648), bit 3 out (task 0xA3000), 0x40 the box at +0x30 is the
    /// body box, 0x100 in an update list, bits 16–23 the category (FUN_02083CD8).</summary>
    public uint Flags2C { get; set; }
    /// <summary>+0x30: the init callback's result (its user data, e.g. a gimmick's data block).</summary>
    public object? Data30 { get; set; }
    /// <summary>+0x30 as a box when +0x2C bit 0x40 (FUN_020839A8).</summary>
    public BattleBox Box30 { get; set; }
    /// <summary>+0x38: the update list index (0xFF = none).</summary>
    public sbyte UpdateList { get; internal set; } = -1;
    /// <summary>+0x39 (shots copy struct +0x25 into it, FUN_0216E3D0; FUN_0216EE44 passes it on).</summary>
    public byte Byte39 { get; set; }

    public int Category => (sbyte)((Flags2C >> 16) & 0xFF);
    public BattleMoveObject? Move => Col?.Move;
    public bool Destroying => (Flags2C & 1) != 0;
    /// <summary>+0x2C bits 1 | 8: what FUN_0216A944 / FUN_0216E9D0 / the CPU skip.</summary>
    public bool Gone => (Flags2C & 9) != 0;

    /// <summary>FUN_020839A8: +0x2C bit 0x40 ? +0x30 : collision +0x70 (the body node's box).</summary>
    public BattleBox? BodyBox => (Flags2C & 0x40) != 0 ? Box30 : ColObj?.Body?.Cur;

    /// <summary>FUN_02168F6C / FUN_0216AB3C: the node's flip flag, true when there is no node.</summary>
    public bool FacingLeft => Node?.FacingLeft ?? true;

    /// <summary>FUN_02083950(obj, facing): the node's flip (vfunc 0x5C), the props' rects re-flipped (FUN_0207AA20) and the
    /// character's facing (FUN_0207506C, through <see cref="CharaFacing"/>).</summary>
    public void SetFacing(bool left)
    {
        if (Node is null) return;
        Node.SetFacing(left);
        Props?.Reflip();
        if (Chara is not null) CharaFacing?.Invoke(left);
    }
    /// <summary>FUN_0207506C for a character object.</summary>
    public Action<bool>? CharaFacing { get; set; }

    /// <summary>FUN_020839C0(obj, node): +8 = node; props +0xE0 = +0x1C and the props bind to the node; the note track
    /// follows (func_0x021554D0); collision +0x30 = node, move +8 = node, the engine object follows it (FUN_0207B33C).</summary>
    public void SetNode(IBattleObjNode? node)
    {
        Node = node;
        if (node is not null) node.TimeSet = Evaluate;
    }

    /// <summary>What a motion start does to the collision props: FUN_02023894 → controller vfunc 0xD4 = the binder 0x0201F11C
    /// applies the constant tracks at once and ends with vfunc 0xCC (0x0201F734), the keyed tracks at time 0. A motion started
    /// before the collision task (0x9D000) therefore has its boxes in the same frame. Nothing when the node kept its motion
    /// (no set has the id: FUN_02023894 returns 0).</summary>
    public void BindMotion()
    {
        if (Node?.CollisionMotion is { } cm && Props is { } p && !p.Bound(cm.MotionId, cm.Starts))
        {
            Col?.Move.MotionPosition(cm.Set, cm.MotionId, 0, true);
            Evaluate();
        }
    }

    /// <summary>Controller vfunc 0xCC (0x0201F734): the motion's tracks at the current time, the collision props and the GN generators.</summary>
    public void Evaluate()
    {
        if (Node?.CollisionMotion is not { } cm || Props is not { } p) return;
        Col?.Move.MotionPosition(cm.Set, cm.MotionId, cm.Frame, false);
        p.Apply(cm.Set, cm.MotionId, cm.Starts, cm.Frame);
        Manager.Generators?.Invoke(this);
    }

    /// <summary>FUN_0207CFE0(col, bits): +0x3C |= bits, every record +0x1C and its node +0x14 too.</summary>
    public void AddCol3CBits(uint bits)
    {
        _col3C |= bits;
        if (_set3C is not null) _set3C(_get3C!() | bits);
        foreach (var r in Records)
        {
            r.Flags1C |= bits;
            if (r.Node is { } n) n.Mask14 |= bits;
        }
    }

    /// <summary>FUN_0207D020(col, bits): the reverse of <see cref="AddCol3CBits"/>.</summary>
    public void ClearCol3CBits(uint bits)
    {
        _col3C &= ~bits;
        if (_set3C is not null) _set3C(_get3C!() & ~bits);
        foreach (var r in Records)
        {
            r.Flags1C &= ~bits;
            if (r.Node is { } n) n.Mask14 &= ~bits;
        }
    }
}

/// <summary>
/// The battle object manager, Battle_ObjManCreate (main 0x02083204, BattleObj.cpp; battle work +0x108, global
/// DAT_0214BE14), work 0x42D8 bytes:
/// <list type="bullet">
/// <item>+0 task 0xA3000 FUN_02083D70, +4 task 0x9C000 FUN_02083F64, +8 task 0x9F000 FUN_02083F94 (all created asleep with
/// flags 0x800000 by FUN_02026F94 / FUN_02012940).</item>
/// <item>+0xC the live objects, +0x14 the free pool (0xC0 objects of 0x40 bytes at +0x12D8), +0x1C the destroy list.</item>
/// <item>+0x24 + 8·c: ten category lists (FUN_0208369C(c)); +0x74 / +0x7C: update lists 0 / 1; +0x84 the free link
/// nodes (0x180 of 0xC bytes at +0xD8).</item>
/// <item>+0x8C the collision-parameter manager (Battle_ColPrmManCreate over Battle_ColManCreate and Battle_MoveManCreate);
/// Battle_CharaPropInit 0x0207AA7C.</item>
/// </list>
/// Categories (FUN_02083CD8): the first i with +0x38 &amp; 0x0209FF90[i] (only [9] = 0x800 is set), else the first i with
/// +0x34 &amp; 0x0209FFB8[i] = {0x1000, 0x100, 0x200, 0x400, 0x800, 0x82000, 0x4000, 0x8000, 0x10000, 0xFF}; so shots
/// (+0x34 | 0x1000) are category 0 and characters / support koma (player bits) category 9. No match gives −1, whose list
/// address is the destroy list (+0x1C) in the original; no translated creator reaches it, so the port keeps such an
/// object in no category list.
/// </summary>
public sealed class BattleObjManager
{
    public const int PoolSize = 0xC0, LinkPoolSize = 0x180, CategoryCount = 10;
    private static readonly uint[] Table38 = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0x800];                          // 0x0209FF90
    private static readonly uint[] Table34 = [0x1000, 0x100, 0x200, 0x400, 0x800, 0x82000, 0x4000, 0x8000, 0x10000, 0xFF];   // 0x0209FFB8
    /// <summary>0x0209FF80: the categories FUN_02083810 walks, in order (−1 ends it).</summary>
    public static readonly int[] HitStopCategories = [9, 1, 2, 3, 4, 0, 5];

    private readonly BattleColManager _col;
    private readonly BattleMoveManager _moves;
    private readonly List<BattleObj> _live = [];                       // +0xC
    private readonly List<BattleObj> _destroy = [];                    // +0x1C
    private readonly List<BattleObj>[] _categories = [.. Enumerable.Range(0, CategoryCount).Select(_ => new List<BattleObj>())];
    private readonly List<BattleObj>[] _update = [[], []];             // +0x74 / +0x7C
    private readonly List<BattleObj> _hitObjects = [];                 // the collision-parameter manager's list (+0x8C → +0)
    private int _free = PoolSize, _freeLinks = LinkPoolSize;

    public BattleObjManager(BattleColManager col, BattleMoveManager moves)
    {
        _col = col;
        _moves = moves;
    }

    public BattleColManager Collision => _col;
    public BattleMoveManager Moves => _moves;
    /// <summary>Move manager +0x28 bit 0 (FUN_02083810): new move objects start frozen (flag 0x200, FUN_02082C34).</summary>
    public bool MovesFrozen { get; private set; }
    /// <summary>The GN tracks of an object's node (<see cref="BattleObj.Evaluate"/>).</summary>
    public Action<BattleObj>? Generators { get; set; }

    /// <summary>FUN_0208369C(c): the objects of category c, in list order.</summary>
    public IReadOnlyList<BattleObj> Category(int c) => (uint)c < CategoryCount ? _categories[c] : [];
    /// <summary>The live objects (+0xC), in creation order.</summary>
    public IReadOnlyList<BattleObj> Live => _live;
    /// <summary>The collision objects in the order the hit pass FUN_0207F480 walks them (the collision-parameter
    /// manager's list, appended by FUN_0207C988, removed by FUN_0207CB58).</summary>
    public IReadOnlyList<BattleObj> HitObjects => _hitObjects;
    public int FreeObjects => _free;

    /// <summary>
    /// FUN_020834D4(init, args, p34, p38, p3C, p175) (FUN_02083624 is its veneer): take a pool object (none → null), set
    /// the default update / destroy callbacks and +0x38 = 0xFF, +0x30 = <paramref name="init"/>(obj) (which sets the node
    /// with <see cref="BattleObj.SetNode"/>), then the collision object FUN_0207C988 on the node (see
    /// <see cref="CreateCol"/>), the props FUN_02083A58 and FUN_020839C0. When the init, the node, the collision object or
    /// the props is missing the object goes to the destroy list (task 0xA3000 frees it) and null is returned; otherwise
    /// it joins the live list and its category list (FUN_02083CD8).
    /// </summary>
    /// <param name="position">The node's position in 1/256 px (the move object starts there, FUN_0207C988 reads node
    /// +0x50 +0xC / +0x10 &gt;&gt; 4).</param>
    public BattleObj? Create(Func<BattleObj, object?>? init, uint p34, uint p38, uint p3C, byte p175, BattleColWorks? works,
        Func<BattleObj, (int X, int Y)> position)
    {
        if (_free == 0) return null;
        _free--;
        var obj = new BattleObj(this) { Works = works };
        obj.Data30 = init?.Invoke(obj);
        bool ok = init is not null && obj.Node is not null;
        if (ok)
        {
            var (x, y) = position(obj);
            CreateCol(obj, p34, p38, p3C, p175, x, y);
            obj.SetNode(obj.Node);                                                   // FUN_020839C0
        }
        if (!ok || obj.Col is null || obj.Props is null)
        {
            _destroy.Add(obj);
            return null;
        }
        _live.Add(obj);
        AddToCategory(obj, p34, p38);
        return obj;
    }

    /// <summary>
    /// FUN_0207C988(colprm, node, p34, p38, p3C, p175): a move object at the node position (FUN_02082C34: friction x 0x20 /
    /// y 8, max speed 0x20, flags 1 | 8, | 0x200 while the move manager is frozen), the engine object (Battle_ColObjCreate
    /// 0x0207AEDC with the battle callbacks FUN_0207D440 / D858 / D94C), +0x34 = p34, +0x38 = p38,
    /// +0x3C = p3C | 0x20C000 (| 0x23C000 when p34 &amp; 0xFCFFFF) | ((p34 &amp; 0xF) &lt;&lt; 4 | 0x400000 when p34 &amp; 0xF),
    /// +0x175 = 0x3C | p175 &amp; 3, +0x184 / +0x186 = 0x100, +0x90…+0x9A = −1, +0x40 bit 0x200 cleared; then the props
    /// (Battle_CharaPropChrInit 0x0207A744) whose records come from FUN_0207D440 (<see cref="BattleColWorks.MakeRecord"/>;
    /// +0x38 |= record +0x18 &amp; 0x18, 0x0207D760).
    /// </summary>
    private void CreateCol(BattleObj obj, uint p34, uint p38, uint p3C, byte p175, int x, int y)
    {
        var move = new BattleMoveObject { X = x, Y = y, PrevX = x, PrevY = y, ShownX = x, ShownY = y, FrictionX = 0x20, FrictionY = 8, MaxSpeed = 0x20, Flags = 1 | 8 };
        if (MovesFrozen) move.Flags |= 0x200;
        _moves.Add(move);
        uint c3C = p3C | ((p34 & 0xFCFFFF) != 0 ? 0x23C000u : 0x20C000u);
        if ((p34 & 0xF) != 0) c3C |= (p34 & 0xF) << 4 | 0x400000;
        var col = new BattleHitObject { Move = move, Flags34 = p34, Flags38 = p38, Class175 = (byte)(0x3C | (p175 & 3)) };
        col.Flags40 &= ~0x200u;
        obj.Col = col;
        obj.Col3C = c3C;
        var colObj = new BattleColObj { Owner = col, Position = () => (move.ShownX << 4, move.ShownY << 4) };
        _col.Objects.Add(colObj);
        obj.ColObj = colObj;
        _hitObjects.Add(obj);
        obj.Props = new BattleColProps(_col, colObj,
            node =>
            {
                var w = obj.Works ?? throw new InvalidOperationException("collision record without a record table (+0x6C)");
                var rec = w.MakeRecord(node, col, obj.Records, col.Flags34, col.Flags38, obj.Col3C);
                col.Flags38 |= rec.Flags18 & 0x18;                                   // 0x0207D760
                return rec;
            },
            () => (obj.Node?.FacingLeft ?? false, col.FlippedV));                   // +0x48 / +0x49 (shot type 10 sets +0x49)
    }

    /// <summary>A character object (Battle_CharaCreate 0x02156A38 creates it through FUN_02083624 with the callback
    /// FUN_021570EC): the port builds the character's collision parts itself, so they are attached here and the object
    /// joins the live, hit and category lists as FUN_020834D4 would put it.</summary>
    public BattleObj Register(IBattleObjNode node, BattleHitObject col, BattleColObj? colObj, BattleColProps? props,
        List<BattleHitBox> records, Func<uint> get3C, Action<uint> set3C, object? chara, Action<bool>? charaFacing)
    {
        if (_free > 0) _free--;
        var obj = new BattleObj(this) { Col = col, ColObj = colObj, Props = props, Records = records, Chara = chara, CharaFacing = charaFacing };
        obj.Bind3C(get3C, set3C);
        obj.SetNode(node);
        _live.Add(obj);
        _hitObjects.Add(obj);
        AddToCategory(obj, col.Flags34, col.Flags38);
        return obj;
    }

    /// <summary>FUN_02083CD8(man, obj, p34, p38).</summary>
    private void AddToCategory(BattleObj obj, uint p34, uint p38)
    {
        int c = -1;
        for (int i = 0; i < CategoryCount && c < 0; i++) if ((p38 & Table38[i]) != 0) c = i;
        for (int i = 0; i < CategoryCount && c < 0; i++) if ((p34 & Table34[i]) != 0) c = i;
        obj.Flags2C = obj.Flags2C & 0xFF00FFFF | ((uint)c & 0xFF) << 16;
        if (c < 0 || _freeLinks == 0) return;
        _freeLinks--;
        _categories[c].Add(obj);
    }

    /// <summary>FUN_02083B74(obj, callback, list): the object's update callback, run by task 0x9F000 (list 0) or 0x9C000
    /// (list 1); the first call also puts the object into the list (+0x2C bit 0x100). +0x38 = list.</summary>
    public void SetUpdate(BattleObj obj, Action<BattleObj> update, int list)
    {
        if ((obj.Flags2C & 0x100) == 0 && _freeLinks > 0)
        {
            _freeLinks--;
            _update[list].Add(obj);
            obj.Flags2C |= 0x100;
        }
        obj.Update = update;
        obj.UpdateList = (sbyte)list;
    }

    /// <summary>FUN_02083C44: out of its update list (+0x2C bit 0x100 cleared, +0x38 = 0xFF).</summary>
    private void LeaveUpdate(BattleObj obj)
    {
        int l = obj.UpdateList;
        if (l < 0) return;
        if (_update[l].Remove(obj)) _freeLinks++;
        obj.Flags2C &= ~0x100u;
        obj.UpdateList = -1;
    }

    /// <summary>FUN_02083648(obj): +0x2C |= 1, the collision object is released (FUN_0207CB58: +0x40 |= 0x100, out of the
    /// hit lists, the move object FUN_02082D2C and the engine object FUN_0207B000 freed), the object moves from the live
    /// list to the destroy list and leaves its update list. Task 0xA3000 finishes it.</summary>
    public void Remove(BattleObj obj)
    {
        obj.Flags2C |= 1;
        if (obj.Col is { } col)
        {
            col.Flags40 |= 0x100;
            _hitObjects.Remove(obj);
            _moves.Remove(col.Move);
            if (obj.ColObj is { } co) { _col.RemoveObject(co); obj.ColObj = null; }
        }
        if (_live.Remove(obj)) _destroy.Add(obj);
        LeaveUpdate(obj);
    }

    /// <summary>Task 0x9C000 FUN_02083F64: update list 1 in order (the next link is read before the call).</summary>
    public void RunUpdate1() => RunList(_update[1]);
    /// <summary>Task 0x9F000 FUN_02083F94: update list 0.</summary>
    public void RunUpdate0() => RunList(_update[0]);

    private static void RunList(List<BattleObj> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            var o = list[i];
            o.Update(o);
            if (i < list.Count && !ReferenceEquals(list[i], o)) i--;              // the object left the list during its call
        }
    }

    /// <summary>Task 0xA3000 FUN_02083D70: objects of every category but 4, 6, 7 and 8 whose collision +0x40 has bit 0x200
    /// get +0x2C bit 8; then FUN_02083DE0.</summary>
    public void RunCleanup()
    {
        for (int c = 0; c < CategoryCount; c++)
        {
            if (c is 4 or 6 or 7 or 8) continue;
            foreach (var o in _categories[c])
                if (o.Col is { } col && (col.Flags40 & 0x200) != 0) o.Flags2C |= 8;
        }
        FinishDestroyed();
    }

    /// <summary>FUN_02083DE0: per object of the destroy list: its destroy callback, out of its update and category lists,
    /// the props released (FUN_0207A7E0), the note track released, the node deleted when the object is not a character,
    /// then back to the pool.</summary>
    public void FinishDestroyed()
    {
        while (_destroy.Count > 0)
        {
            var o = _destroy[0];
            o.Destroy(o);
            LeaveUpdate(o);
            int c = o.Category;
            if (c >= 0 && c < CategoryCount && _categories[c].Remove(o)) _freeLinks++;
            o.Props = null;
            o.Notes = null;
            if (o.Chara is null) o.Node?.Delete();
            o.SetNode(null);
            _destroy.RemoveAt(0);
            _free++;
        }
    }

    /// <summary>FUN_02083810(on): move manager +0x28 bit 0 = on, and the move object of every object of the categories 9,
    /// 1, 2, 3, 4, 0, 5 (0x0209FF80) without +0x2C bit 0 gets flag 0x200 (frozen) set / cleared.</summary>
    public void FreezeMoves(bool on)
    {
        MovesFrozen = on;
        foreach (int c in HitStopCategories)
            foreach (var o in _categories[c])
            {
                if ((o.Flags2C & 1) != 0 || o.Move is not { } m) continue;
                if (on) m.Flags |= 0x200; else m.Flags &= ~0x200u;
            }
    }
}
