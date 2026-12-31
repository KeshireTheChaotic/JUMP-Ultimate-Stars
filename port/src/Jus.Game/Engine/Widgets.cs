using Jus.Game.Assets;

namespace Jus.Game.Engine;

/// <summary>
/// Native widget layer standing in for the AL engine's ALNode / ALWidgetBaseImp tree (ov12). It is a
/// native replacement, not a copy of the engine's object layout: it keeps the observable behaviour the
/// translated scenes rely on.
///
/// - Positions, scale, opacity and draw priority are 20.12 fixed point, as the engine's properties are
///   ("Position", "Scale", "Alpha", "DrawPrio").
/// - A child's world position is its parent's world position plus its own position times the parent's
///   world scale; scale multiplies down the tree; a hidden parent hides its children (vfunc 0xD8).
///   Opacity is not inherited: widget vfunc 0xF8 = FUN_020239DC sets the alpha of the node's own drawables
///   (vfunc 0xAC count / 0xC0 get; their colour at +0x14, vfunc 0x20) and does not touch child nodes.
/// - "DrawPrio" (jus_Prop_DrawPrio, vtable 0x020989A8) ranges 1.0 (vfunc_02 = 0x1000) … 254.0 (vfunc_03 =
///   0xFE000) and is stored as a float depth (vfunc_09: value · 4096.0f). A higher value is further back:
///   TopMenu's galaxy objects (0xE0) sit behind the menu sprites. Equal priorities: the display's draw list
///   (screen +0x8C; insert FUN_0201CCA0, remove FUN_0201CDB4) is sorted ascending by DrawPrio &gt;&gt; 4 (drawable
///   +6), and a node goes in front of the existing nodes of its key. The draw walk FUN_02031EAC (display base
///   vtable slot 6) starts at the list's tail sentinel (+0x94) and follows the prev links, calling each
///   drawable's vfunc 0x1C, so the highest key is drawn first. The OBJ writer (jus_TagSPD2::vfunc_07
///   0x0203F5C8) takes OAM entries from the top down (count display +0x4A4, starting at 0x80, decremented), and
///   the upload FUN_02041164 copies entry i to OAM slot i, so what is drawn later has a lower OAM index and is
///   in front. Result: a higher DrawPrio is further back, and among equal keys the drawable inserted last is in
///   front. A drawable is (re)inserted when its DrawPrio changes (FUN_02014DC4) and when it becomes visible
///   (FUN_02014AE0); <see cref="Sequence"/> follows those insertions. Not modelled: the order in which a parent's
///   visibility change re-inserts its descendants.
/// - <see cref="Layer"/> is the 2D plane the widget belongs to, so scenes can interleave hardware BG maps
///   (drawn by <see cref="TileBackground"/>) with widgets: <see cref="Stage.Draw(IScreen, int)"/> draws
///   one plane.
/// </summary>
public class Widget
{
    private static long _sequence;
    private readonly List<Widget> _children = [];
    private readonly List<Tween> _controllers = [];
    private int _drawPrio = 0x1000;
    private bool _visible = true;

    /// <summary>Insertion order into the display's draw list, the tie-break for equal draw priority: set at
    /// creation, again when DrawPrio changes (FUN_02014DC4) and when the widget becomes visible (FUN_02014AE0).</summary>
    public long Sequence { get; private set; } = Interlocked.Increment(ref _sequence);
    public Widget? Parent { get; private set; }
    private bool _stepsLast;
    /// <summary>The stage is updated after the logic of the frame (<see cref="SpriteActor.StepsLast"/>); set on its root.</summary>
    public bool StepsLast { get => _stepsLast || Parent is { StepsLast: true }; set => _stepsLast = value; }
    public IReadOnlyList<Widget> Children => _children;
    public IReadOnlyList<Tween> Controllers => _controllers;

    /// <summary>Local position, 20.12.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>For hardware sprites: the ALWidget group (1, 2, … in the order they were made) whose picture this is; a later
    /// group is in front of an earlier one. 0: a plain sprite, or an ALWidget of the first group if it has state motions.
    /// See <see cref="Stage.DrawOrder"/>.</summary>
    public int DrawGroup { get; set; }
    /// <summary>Uniform scale, 20.12 (FUN_020235dc).</summary>
    public int Scale { get; set; } = 0x1000;
    /// <summary>Opacity, 20.12 (widget vfunc 0xF8).</summary>
    public int Alpha { get; set; } = 0x1000;
    public int DrawPrio
    {
        get => _drawPrio;
        set
        {
            if (value == _drawPrio) return;                                         // FUN_02014DC4 returns when equal
            _drawPrio = value;
            if (_visible) Sequence = Interlocked.Increment(ref _sequence);
        }
    }
    public bool Visible
    {
        get => _visible;
        set
        {
            if (value && !_visible) Sequence = Interlocked.Increment(ref _sequence);   // FUN_02014AE0 re-inserts
            _visible = value;
        }
    }
    public int Layer { get; set; }
    /// <summary>Touch box relative to the widget's world position, in pixels: left and top belong to it, right and bottom do not
    /// (ALCollisionImp::vfunc_22 0x021B1398).</summary>
    public (int X0, int Y0, int X1, int Y1)? TouchBox { get; set; }
    /// <summary>Radius of a round touch area in pixels, 0 = none (the circle class of 0x021B0F78, test 0x021B1028).</summary>
    public int TouchRadius { get; set; }
    /// <summary>Per-frame callback (the widget's update function pointer, e.g. TopMenu's galaxy parent 0x02155890).</summary>
    public Action<Widget>? OnUpdate { get; set; }
    /// <summary>Set by <see cref="Destroy"/>; the stage drops the widget at the end of the frame.</summary>
    public bool Destroyed { get; private set; }

    /// <summary>Pixel position helpers (20.12 → integer pixels, floor).</summary>
    public void SetPixelPosition(int x, int y) { X = x << 12; Y = y << 12; }

    public T Add<T>(T child) where T : Widget
    {
        child.Parent?._children.Remove(child);
        child.Parent = this;
        _children.Add(child);
        return child;
    }

    public void Destroy()
    {
        Destroyed = true;
        foreach (var c in _children) c.Destroy();
    }

    public Tween Attach(Tween tween)
    {
        _controllers.Add(tween);
        return tween;
    }

    public void Detach(Tween tween) => _controllers.Remove(tween);

    public int WorldScale => Parent is null ? Scale : LinearInterpolator.FxMul(Parent.WorldScale, Scale);

    public (int X, int Y) WorldPosition
    {
        get
        {
            if (Parent is null) return (X, Y);
            var (px, py) = Parent.WorldPosition;
            int s = Parent.WorldScale;
            return (px + LinearInterpolator.FxMul(X, s), py + LinearInterpolator.FxMul(Y, s));
        }
    }

    public bool WorldVisible => Visible && !Destroyed && (Parent is null || Parent.WorldVisible);

    /// <summary>The ALWidget state machine of this widget (flags, state motions, handlers, messages).</summary>
    public AlWidgetState State { get; } = new();
    /// <summary>The widget's motion player (+0x68): the sprite's ALMT set, or code-built motions
    /// (<see cref="DynamicMotions"/>); null when the widget has none.</summary>
    public virtual IAlMotion? Motion => DynamicMotions;
    /// <summary>Code-built motions (FUN_02023940 makes the motion an ALMotionDynamic).</summary>
    public DynamicMotionSet? DynamicMotions { get; set; }
    /// <summary>A group widget (ALWidgetBase vtable 0x021D37B8): its SetState posts 0x10/0x20 to the children.</summary>
    public bool IsGroup { get; set; }
    /// <summary>Group +0x140: the delay step between the children's 0x80010000/1 messages (negative = reverse order).</summary>
    public int ChildDelay { get; set; }

    /// <summary>One frame, as the task FUN_020284C0 runs a widget: its queued messages whose delay is 0 are
    /// handled first, then (queue not empty) every delay drops by 1; then the update callback, controllers,
    /// the motion step and the update 0x021B54C4; then the children.</summary>
    internal void Tick()
    {
        if (Destroyed) return;
        if (!Asleep)
        {
            State.ProcessMessages(this);
            OnUpdate?.Invoke(this);
            for (int i = 0; i < _controllers.Count; i++)
            {
                var c = _controllers[i];
                if (c.TakeMadeWithScene() && !StepsLast) c.Step();
                c.Step();
                if (c.Destroyed) { _controllers.RemoveAt(i); i--; }
            }
            Step();
            if (DynamicMotions is not null) { DynamicMotions.Step(); DynamicMotions.Apply(this); }
            State.AfterMotionStep(this);
        }
        for (int i = 0; i < _children.Count; i++) _children[i].Tick();
        _children.RemoveAll(c => c.Destroyed);
    }

    protected virtual void Step() { }

    /// <summary>Off the run list (FUN_02027EDC: e.g. its group is outside the world mask): its own task and the motion
    /// controllers on its list +0x1C (FUN_02027E7C) do not run; children are objects of their own and still do.</summary>
    public bool Asleep { get; set; }

    /// <summary>Draw this widget alone (no children); the stage orders the calls.</summary>
    public virtual void Draw(IScreen screen) { }

    public bool Contains(int px, int py)
    {
        if (TouchRadius > 0)
        {
            var (cx, cy) = WorldPosition;
            long dx = ((long)px << 12) - cx, dy = ((long)py << 12) - cy, r = (long)TouchRadius << 12;
            return dx * dx + dy * dy < r * r;
        }
        return TouchBox is { } b && InBox(px, py, WorldPosition, b);
    }

    /// <summary>0x021B1398: the pen (whole pixels) in a box at a 20.12 position, right and bottom edge excluded.</summary>
    public static bool InBox(int px, int py, (int X, int Y) at, (int X0, int Y0, int X1, int Y1) b)
    {
        int x = (px << 12) - at.X, y = (py << 12) - at.Y;
        return x >= b.X0 << 12 && x < b.X1 << 12 && y >= b.Y0 << 12 && y < b.Y1 << 12;
    }
}

/// <summary>A sprite widget ('SP01'): a <see cref="SpriteActor"/> placed by the widget tree.</summary>
public sealed class SpriteWidget(DstxBank bank, AlmtMotionSet motions, int motionId) : Widget
{
    public SpriteActor Actor { get; } = new(bank, motions, motionId);

    public void SetMotion(int id) => Actor.SetMotion(id);
    public int MotionId => Actor.MotionId;
    public int Cell => Actor.Cell;
    public bool AtEnd => Actor.AtEnd;
    /// <summary>A hardware sprite (tiles); linear textures are 3D sprites.</summary>
    public bool IsObj => !Actor.Bank.Texture.IsLinear;

    private SpriteMotionPlayer? _player;
    public override IAlMotion? Motion => (IAlMotion?)DynamicMotions ?? (_player ??= new SpriteMotionPlayer(Actor));

    /// <summary>The motion step (the update 0x021B54C4 follows in <see cref="Widget.Tick"/>).</summary>
    protected override void Step() { Actor.StepsLast = StepsLast; Actor.Update(); }

    public override void Draw(IScreen screen)
    {
        var (x, y) = WorldPosition;
        Actor.X = x >> 12;
        Actor.Y = y >> 12;
        Actor.Scale = WorldScale / 4096.0;
        Actor.Alpha = Alpha / 4096.0;
        Actor.Visible = true;
        Actor.Draw(screen);
    }
}

/// <summary>A widget drawn by a callback (scene-specific drawing that still takes part in the ordering).</summary>
public sealed class CustomWidget(Action<CustomWidget, IScreen> draw) : Widget
{
    public override void Draw(IScreen screen) => draw(this, screen);
}

/// <summary>
/// An interpolation controller with the semantics of jus_TagIPCT (ctor 0x02013264, init 0x02013AEC,
/// update vfunc_22 0x0201383C); <c>ALControllerImp::Create</c> builds one per property binding.
///
/// Fields: duration D (+0x38; the constructor halves it, rounding up, unless flag 2), time (+0x3C,
/// 20.12, here whole frames), flags (+0x40), direction (+0x44, forward when set).
/// - Init: flag 4 starts at the end going backwards, else at 0 going forwards.
/// - Forward step: time + 1; on reaching D: if the controller does not repeat (vfunc 0xA8 = 0) and
///   (flag 2 or flag 4) it finishes at D; otherwise flag 2 wraps (time − D), else it turns round at D.
/// - Backward step: time − 1; on reaching 0: if not repeating and (flag 2 or not flag 4) it finishes at
///   0; otherwise flag 2 wraps (time + D), else it turns round at 0.
/// - Finishing applies the value, stops the controller (vfunc 0x70) and, with flag 8, destroys it.
/// - The value is applied after every step: the curve between <c>from</c> and <c>to</c> at time / D.
/// So without flag 2 a non-repeating controller goes there and back once.
/// </summary>
public sealed class Tween
{
    public const int FlagWrap = 2, FlagReverse = 4, FlagDestroy = 8;

    private readonly int[] _from, _to, _value;
    private readonly Action<int[]> _apply;
    private bool _forward;

    public int Curve { get; }
    public int Duration { get; }
    public int Flags { get; }
    /// <summary>vfunc 0xA8 ≠ 0: never finishes.</summary>
    public bool Repeat { get; }
    public int Time { get; private set; }
    public bool Running { get; private set; } = true;
    public bool Destroyed { get; private set; }
    /// <summary>The integer (1/2-byte) evaluator instead of the vector one (FX_Mul) — for small integer properties.</summary>
    public bool Integer { get; init; }

    public Tween(int curve, int[] from, int[] to, int frames, int flags, bool repeat, Action<int[]> apply)
    {
        Curve = curve;
        _from = from;
        _to = to;
        _value = new int[from.Length];
        Flags = flags;
        Repeat = repeat;
        _apply = apply;
        Duration = (flags & FlagWrap) != 0 ? frames : (frames + 1) / 2;
        bool reverse = (flags & FlagReverse) != 0;
        Time = reverse ? Duration : 0;
        _forward = !reverse;
    }

    /// <summary>A "Scale" controller on a widget (uniform: one component).</summary>
    public static Tween Scale(Widget w, int to, int frames, int flags, bool repeat, int curve = LinearInterpolator.Linear, int? from = null)
        => new(curve, [from ?? w.Scale], [to], frames, flags, repeat, v => w.Scale = v[0]);

    public static Tween Position(Widget w, int toX, int toY, int frames, int flags, bool repeat, int curve = LinearInterpolator.Linear)
        => new(curve, [w.X, w.Y], [toX, toY], frames, flags, repeat, v => { w.X = v[0]; w.Y = v[1]; });

    public static Tween Alpha(Widget w, int to, int frames, int flags, bool repeat, int curve = LinearInterpolator.Linear)
        => new(curve, [w.Alpha], [to], frames, flags, repeat, v => w.Alpha = v[0]);

    public IReadOnlyList<int> Value => _value;

    /// <summary>Set while a scene is created (jus_Scene_Update 0x0206E1DC). A scene's task runs for the first time in the frame after
    /// that, but its controllers (0x020A1094, 0xC0000) already in the same one. The port runs the scene at once, so the controllers made
    /// with it take two steps in its first frame (compared in melonDS, 2026-12-31: the info/bg picture against the signs).</summary>
    [ThreadStatic] internal static bool SceneStarting;
    private bool _madeWithScene = SceneStarting;
    internal bool TakeMadeWithScene() { bool made = _madeWithScene; _madeWithScene = false; return made; }

    public void Step()
    {
        if (!Running || Destroyed) return;
        if (_forward)
        {
            Time++;
            if (Time >= Duration)
            {
                if (!Repeat && ((Flags & FlagWrap) != 0 || (Flags & FlagReverse) != 0)) { Time = Duration; Finish(); return; }
                if ((Flags & FlagWrap) == 0) { _forward = false; Time = Duration; }
                else Time -= Duration;
            }
        }
        else
        {
            Time--;
            if (Time < 1)
            {
                if (!Repeat && ((Flags & FlagWrap) != 0 || (Flags & FlagReverse) == 0)) { Time = 0; Finish(); return; }
                if ((Flags & FlagWrap) == 0) { _forward = true; Time = -Time; }
                else Time += Duration;
            }
        }
        Apply();
    }

    /// <summary>vfunc 0x70: stop where it is (the value stays).</summary>
    public void Stop() => Running = false;
    /// <summary>FUN_02013AEC: back to the start (flag 4: the end), forwards again (flag 4: backwards).</summary>
    public void Restart()
    {
        _forward = (Flags & FlagReverse) == 0;
        Time = _forward ? 0 : Duration;
    }

    private void Finish()
    {
        Apply();
        Running = false;
        if ((Flags & FlagDestroy) != 0) Destroyed = true;
    }

    private void Apply()
    {
        for (int i = 0; i < _value.Length; i++)
            _value[i] = Duration == 0 ? _to[i]
                : Integer ? LinearInterpolator.Integer(_from[i], _to[i], Time, 0, Duration)
                : LinearInterpolator.Vector(Curve, _from[i], _to[i], Time, 0, Duration);
        _apply(_value);
    }
}

/// <summary>A display's widget tree: one root per screen, updated once per frame, drawn back to front.</summary>
public sealed class Stage
{
    public Widget Root { get; } = new();
    /// <summary>Set where <see cref="Update"/> runs after the logic that starts motions (<see cref="SpriteActor.StepsLast"/>).</summary>
    public bool StepsLast { get => Root.StepsLast; init => Root.StepsLast = value; }

    public T Add<T>(T widget) where T : Widget => Root.Add(widget);

    public void Update() => Root.Tick();

    /// <summary>All visible widgets of one plane in drawing order (FUN_02031EAC): higher DrawPrio &gt;&gt; 4 first
    /// (further back), equal keys oldest insertion first (the last inserted is in front). An ALWidget is not in the list of
    /// its picture's display. Its own drawable is in the widget layer's display (the third, after the two screens' displays)
    /// and draws the picture from there (0x021B8128), so among hardware sprites (OBJ) the widgets are in front of all plain
    /// sprites of their plane, whatever the DrawPrio (seen in melonDS: the Start button of the deck check, 0x21000, is in
    /// front of the title, 0x20000). The layer is drawn as a tree: the groups in the order they were made, inside a group the
    /// widgets by DrawPrio (<see cref="Widget.DrawGroup"/>). 3D sprites are sorted by their depth, which is the DrawPrio.
    /// </summary>
    public List<Widget> DrawOrder(int layer)
    {
        var list = new List<Widget>();
        static int Group(Widget w) => w is not SpriteWidget { IsObj: true } ? 0 : w.DrawGroup != 0 ? w.DrawGroup : w.State.HasMotions ? 1 : 0;
        void Walk(Widget w)
        {
            if (!w.Visible || w.Destroyed) return;
            if (w != Root && w.Layer == layer) list.Add(w);
            foreach (var c in w.Children) Walk(c);
        }
        Walk(Root);
        return [.. list.OrderBy(Group).ThenByDescending(w => w.DrawPrio >> 4).ThenBy(w => w.Sequence)];
    }

    public void Draw(IScreen screen, int layer = 0)
    {
        foreach (var w in DrawOrder(layer)) w.Draw(screen);
    }

    /// <summary>The front-most visible widget whose touch box contains the point.</summary>
    public Widget? HitTest(int x, int y, int? layer = null)
    {
        Widget? hit = null;
        void Walk(Widget w)
        {
            if (!w.Visible || w.Destroyed) return;
            if ((layer is null || w.Layer == layer) && w.Contains(x, y)
                && (hit is null || (w.DrawPrio >> 4) < (hit.DrawPrio >> 4) || ((w.DrawPrio >> 4) == (hit.DrawPrio >> 4) && w.Sequence > hit.Sequence)))
                hit = w;
            foreach (var c in w.Children) Walk(c);
        }
        Walk(Root);
        return hit;
    }
}


/// <summary>A widget's motion player (+0x68) as the ALWidget state machine uses it.</summary>
public interface IAlMotion
{
    /// <summary>FUN_021B3E98: the id of the motion currently bound.</summary>
    int CurrentId { get; }
    /// <summary>vfunc 0x68: the "ended" flag (+0x28).</summary>
    bool Ended { get; }
    /// <summary>vfunc 0xA8: the loop flag (+0x32 bit 1).</summary>
    bool Looping { get; }
    /// <summary>FUN_02023924(widget, id, 0): bind motion <paramref name="id"/>; false when there is none.</summary>
    bool Bind(int id);
    /// <summary>vfunc 0xB8(0) + vfunc 0x6C: time 0, ended flag cleared.</summary>
    void Restart();
    /// <summary>vfunc 0x6C: clear the ended flag (FUN_021B3E54 after a re-bind).</summary>
    void ClearEnded();
    /// <summary>FUN_021B7170's motion part: end it and set the time to the length.</summary>
    void JumpToEnd();
}

/// <summary>A sprite widget's ALMT motions (<see cref="SpriteActor"/>) as an <see cref="IAlMotion"/>.</summary>
public sealed class SpriteMotionPlayer(SpriteActor actor) : IAlMotion
{
    public int CurrentId => actor.MotionId;
    public bool Ended => actor.Ended;
    public bool Looping => actor.Looping;
    public bool Bind(int id)
    {
        if (!actor.HasMotion(id)) return false;
        actor.SetMotion(id);
        return true;
    }
    public void Restart() => actor.SetMotion(actor.MotionId);
    public void ClearEnded() { }                        // SetMotion already cleared it
    public void JumpToEnd() => actor.JumpToEnd();
}

/// <summary>
/// Code-built motions (ALMotionDynamic, ov12): FUN_02023940 turns a node's motion into one ('DYNA', ctor
/// 0x021B21E0). Keys are added with FUN_02023C60 = 0x021B2794(motion, binding, frame, value): the key holds
/// the property's value at the time of the call and the motion length (+0x30) grows to the largest key frame.
/// FUN_02023C80 = ALMotionDynamic::SetMotionIPType 0x021B3438 sets the binding's interpolator ('LI' 0x494C);
/// FUN_02023C70 sets the motion's id (+0x44 → +8); FUN_020239A0 = 0x021B2A90 starts the next motion.
/// Time steps like any motion (FUN_0201BDEC): +1 per frame; a non-looping motion ends when the time passes
/// its length and holds there. Only the "Position" binding is ported.
/// </summary>
public sealed class DynamicMotionSet : IAlMotion
{
    private sealed class Motion
    {
        public int Id;
        public int Length;
        public int Curve = LinearInterpolator.Linear;
        public readonly List<(int Frame, int X, int Y)> Position = [];
    }

    private readonly List<Motion> _motions = [new()];
    private Motion _building;
    private Motion? _bound;
    private int _frame;

    public DynamicMotionSet() => _building = _motions[0];

    /// <summary>FUN_02023C60 for "Position": a key at <paramref name="frame"/> with the widget's current position.</summary>
    public void AddPositionKey(Widget w, int frame)
    {
        _building.Position.RemoveAll(k => k.Frame == frame);
        _building.Position.Add((frame, w.X, w.Y));
        _building.Position.Sort((a, b) => a.Frame.CompareTo(b.Frame));
        if (_building.Length < frame) _building.Length = frame;
    }
    /// <summary>FUN_02023C80: the interpolator of the motion being built.</summary>
    public void SetCurve(int curve) => _building.Curve = curve;
    /// <summary>FUN_02023C70: the id of the motion being built.</summary>
    public void SetId(int id) => _building.Id = id;
    /// <summary>FUN_020239A0: start building the next motion.</summary>
    public void NewMotion() { _building = new Motion(); _motions.Add(_building); }

    public int CurrentId => _bound?.Id ?? -1;
    public bool Ended { get; private set; }
    public bool Looping => Loop;
    /// <summary>vfunc 0xAC(1): the motion repeats (the time drops by the length as soon as it reaches it, FUN_02013A3C).</summary>
    public bool Loop { get; init; }
    public int Time => _frame;

    public bool Bind(int id)
    {
        var m = _motions.FirstOrDefault(x => x.Id == id && x.Position.Count > 0);
        if (m is null) return false;
        _bound = m;
        return true;
    }
    public void Restart() { _frame = 0; Ended = false; }
    public void ClearEnded() => Ended = false;
    public void JumpToEnd() { if (Ended) return; Ended = true; if (_bound is not null) _frame = _bound.Length; }

    /// <summary>FUN_0201BDEC.</summary>
    public void Step()
    {
        if (_bound is null || Ended) return;
        if (Loop)
        {
            if (++_frame >= _bound.Length) _frame -= _bound.Length;
            if (_bound.Length == 0) _frame = 0;
            return;
        }
        if (++_frame > _bound.Length) { _frame = _bound.Length; Ended = true; }
    }

    /// <summary>The bound motion's value at the current time (interpolated between the surrounding keys, the
    /// last key after them).</summary>
    public void Apply(Widget w)
    {
        if (_bound is null || _bound.Position.Count == 0) return;
        var keys = _bound.Position;
        int i = keys.FindLastIndex(k => k.Frame <= _frame);
        if (i < 0) i = 0;
        if (i >= keys.Count - 1 || keys[i].Frame == _frame) { w.X = keys[i].X; w.Y = keys[i].Y; return; }
        var (k0, x0, y0) = keys[i];
        var (k1, x1, y1) = keys[i + 1];
        w.X = LinearInterpolator.Vector(_bound.Curve, x0, x1, _frame, k0, k1);
        w.Y = LinearInterpolator.Vector(_bound.Curve, y0, y1, _frame, k0, k1);
    }
}

/// <summary>
/// The ALWidget state machine (ov12, ALWidgetBase vtable 0x021D1124; groups 0x021D37B8). State flags at +0x90:
/// 1 focused, 2 in an active group, 4 pressed, 8 disabled, 0x10 / 0x20 the group "show" / "hide" phases.
/// - Motion table +0x78 (vfunc 0x124 = FUN_021B3EE4; lookup FUN_021B3F54 with the whole flag word, vfunc 0x128):
///   FUN_021B3F78 = states 0/2/1, FUN_021B3FB0 = 3, FUN_021B3FC4 = 4..7, FUN_021B4034 = 0x10..0x13/0x18/0x1A,
///   FUN_021B409C = 0x20..0x23/0x28/0x2A.
/// - SetState = FUN_021B59A4 (vfunc 0x148), see <see cref="SetState"/>; groups add ALObjectImp::PostDelayMessage
///   0x021B7B4C (vfunc 0x148 of 0x021D37B8).
/// - ClearState = FUN_021B5F00 (vfunc 0x14C); groups 0x021B7E34 add: flag 1 cleared → ClearState(2) on each child.
/// - Messages (FUN_02028644 / FUN_02028724 → FUN_0201B4D0, queue +0x38 sorted by delay, FIFO among equals): the
///   widget task FUN_020284C0 first handles every message whose delay is 0 (vfunc 0x7C), then lowers all delays
///   by 1 (FUN_0201B544) and runs the update. So a message posted before the widget's task runs in a frame is
///   handled in that frame when its delay is 0, and d frames later otherwise. The child handler FUN_021B6470:
///   0x80010000 → SetState(0x10) unless flag 4 is set, 0x80010001 → SetState(0x20).
/// - Update 0x021B54C4 (slot 24): <see cref="AfterMotionStep"/>.
/// Not ported: key/touch dispatch (scenes do it), the +0x88 message 0x80011000, the vfunc 0x130/0x154 side calls.
/// </summary>
public sealed class AlWidgetState
{
    private readonly Dictionary<int, int> _motions = [];
    private readonly List<(int Flag, Action Handler)> _start = [], _end = [];
    private readonly List<(int Msg, int Delay)> _queue = [];

    /// <summary>+0x90.</summary>
    public int Flags { get; private set; }
    /// <summary>+0xB1: a press locks all widget input until FUN_021B65CC instead of for 2 frames.</summary>
    public bool LockAllOnPress { get; set; }
    /// <summary>+0xE4: called with every newly set flag (e.g. CommonWindow's FUN_021BBC5C).</summary>
    public Action<int>? OnAnySet { get; set; }
    /// <summary>+0xDC: the focus handler, run when flags 1 and 2 are both set (vfunc 0x13C = FUN_021B62A4).</summary>
    public Action? OnFocus { get; set; }
    /// <summary>+0xE0: run by ClearState when 1 or 2 is cleared (vfunc 0x140).</summary>
    public Action? OnBlur { get; set; }
    /// <summary>Set by a press with <see cref="LockAllOnPress"/> (DAT_021D5160 = −1). One engine global; kept
    /// per thread so parallel test runs of separate games don't share it.</summary>
    public static bool InputLockAll { get => _lockAll; set => _lockAll = value; }
    [ThreadStatic] private static bool _lockAll;

    /// <summary>Messages still queued (for tests).</summary>
    public int QueuedMessages => _queue.Count;

    public void SetStateMotion(int state, int motion) => _motions[state] = motion;
    /// <summary>FUN_021B3F78: states 0, 2, 1.</summary>
    public void SetIdleMotion(int motion) { foreach (int s in new[] { 0, 2, 1 }) _motions[s] = motion; }
    /// <summary>FUN_021B3FC4: states 7, 5, 6, 4.</summary>
    public void SetPressedMotion(int motion) { foreach (int s in new[] { 7, 5, 6, 4 }) _motions[s] = motion; }
    /// <summary>FUN_021B4034: states 0x10..0x13, 0x18, 0x1A.</summary>
    public void SetTouchMotion(int motion) { foreach (int s in new[] { 0x10, 0x11, 0x12, 0x13, 0x18, 0x1A }) _motions[s] = motion; }
    /// <summary>FUN_021B4034 in groups: the "show" (0x10) motion.</summary>
    public void SetShowMotion(int motion) => SetTouchMotion(motion);
    /// <summary>FUN_021B409C: states 0x20..0x23, 0x28, 0x2A (the "hide" motion).</summary>
    public void SetHideMotion(int motion) { foreach (int s in new[] { 0x20, 0x21, 0x22, 0x23, 0x28, 0x2A }) _motions[s] = motion; }
    /// <summary>FUN_021B65E8(widget, flag, handler): run when the flag is set.</summary>
    public void OnStart(int flag, Action handler) => Set(_start, flag, handler);
    /// <summary>FUN_021B6760(widget, flag, handler): run when the flag is cleared.</summary>
    public void OnEnd(int flag, Action handler) => Set(_end, flag, handler);

    /// <summary>One handler per flag: a second one replaces the first.</summary>
    private static void Set(List<(int Flag, Action Handler)> list, int flag, Action handler)
    {
        int i = list.FindIndex(e => e.Flag == flag);
        if (i >= 0) list[i] = (flag, handler);
        else list.Add((flag, handler));
    }

    /// <summary>True for an ALWidget with a picture (a plain sprite has no state motions).</summary>
    public bool HasMotions => _motions.Count > 0;

    private int? MotionFor(int flags) => _motions.TryGetValue(flags, out int m) ? m : null;

    /// <summary>vfunc 0x17C: the group's focused child (setting flag 1 clears it on the previous one, so at most
    /// one child has it).</summary>
    private static Widget? FocusedChild(Widget? group) => group?.Children.FirstOrDefault(c => (c.State.Flags & 1) != 0);

    /// <summary>FUN_021B59A4 (+ 0x021B7B4C for groups). False when the flag was already set. In order: the
    /// conflicting flags are cleared (8 while focused: ClearState(1); 1: the group's other focused child loses 1;
    /// 4 while 0x10: ClearState(0x10); 0x10 while 0x20: ClearState(0x20); 0x20 while 0x10: ClearState(0x10); 0x20
    /// or 8 while 4: ClearState(4); 1 or 2 while 0x20: ClearState(0x20)); a press with +0xB1 locks input; the flag
    /// is set; +0xE4 and the start list run; flags 1|2 complete → the focus handler. Then by flag:
    /// 4: the state motion (if any, and different) is bound and restarted at time 0;
    /// 0x10: the widget becomes visible (vfunc 0xD8(1)); with a state motion: bound when different, and if it
    ///   loops and the widget has no children ClearState(0x10) at once; then restarted at time 0 (also when it was
    ///   already bound). Without one: if the parent is focused with no other focused child, SetState(1); then with
    ///   no children ClearState(0x10);
    /// 0x20: with a state motion: bound when different, and if it loops and there are no children ClearState(0x10)
    ///   (sic: the original clears 0x10 here, asm 0x021B5DB2); then restarted at time 0. Without one: nothing.
    /// Groups then post 0x80010000 (flag 0x10) or 0x80010001 (0x20) to each child with delays 0, k, 2k… (k =
    /// <see cref="Widget.ChildDelay"/>; children in reverse order with step −k when k &lt; 0), or for flag 1
    /// SetState(2) on each child.</summary>
    public bool SetState(Widget w, int flag)
    {
        if ((Flags | flag) == Flags) return false;
        if ((flag & 8) != 0 && (Flags & 1) != 0) ClearState(w, 1);
        if ((flag & 1) != 0 && FocusedChild(w.Parent) is { } other && other != w) other.State.ClearState(other, 1);
        if ((flag & 4) != 0 && (Flags & 0x10) != 0) ClearState(w, 0x10);
        if ((flag & 0x10) != 0 && (Flags & 0x20) != 0) ClearState(w, 0x20);
        if ((flag & 0x20) != 0 && (Flags & 0x10) != 0) ClearState(w, 0x10);
        if ((flag & 0x20) != 0 && (Flags & 4) != 0) ClearState(w, 4);
        if ((flag & 8) != 0 && (Flags & 4) != 0) ClearState(w, 4);
        if ((flag & 3) != 0 && (Flags & 0x20) != 0) ClearState(w, 0x20);
        if ((flag & 4) != 0 && LockAllOnPress) InputLockAll = true;
        Flags |= flag;
        OnAnySet?.Invoke(flag);
        foreach (var (f, h) in _start.ToArray()) if (f == flag) h();
        if ((flag & 3) != 0 && (Flags & 3) == 3) OnFocus?.Invoke();
        var motion = w.Motion;
        int? id = MotionFor(Flags);
        if (flag == 4)
        {
            if (id is int m && motion is not null && m != motion.CurrentId && motion.Bind(m)) motion.Restart();
        }
        else if (flag == 0x10)
        {
            w.Visible = true;
            if (id is int m && motion is not null)
            {
                if (m != motion.CurrentId && motion.Bind(m) && motion.Looping && w.Children.Count == 0) ClearState(w, 0x10);
                motion.Restart();
            }
            else
            {
                if (w.Parent is { } p && (p.State.Flags & 1) != 0 && FocusedChild(p) is var fc && (fc is null || fc == w)) SetState(w, 1);
                if (w.Children.Count == 0) ClearState(w, 0x10);
            }
        }
        else if (flag == 0x20)
        {
            if (id is int m && motion is not null)
            {
                if (m != motion.CurrentId && motion.Bind(m) && motion.Looping && w.Children.Count == 0) ClearState(w, 0x10);
                motion.Restart();
            }
        }
        if (w.IsGroup)                                                          // 0x021B7B4C
        {
            if ((flag & 0x30) != 0)
            {
                int msg = (flag & 0x10) != 0 ? unchecked((int)0x80010000) : unchecked((int)0x80010001);
                var kids = w.Children.ToList();
                if (w.ChildDelay < 0) kids.Reverse();
                int delay = 0, step = Math.Abs(w.ChildDelay);
                foreach (var c in kids) { c.State.Post(msg, delay); delay += step; }
            }
            else if ((flag & 1) != 0)
                foreach (var c in w.Children.ToList()) c.State.SetState(c, 2);
        }
        return true;
    }

    /// <summary>FUN_021B5F00 (+ 0x021B7E34 for groups): clearing 1 or 2 while pressed clears 4 first; the flag is
    /// removed and the end list runs; groups: flag 1 → ClearState(2) on each child.</summary>
    public bool ClearState(Widget w, int flag)
    {
        if ((Flags & ~flag) == Flags) return false;
        if ((flag & 3) != 0 && (Flags & 4) != 0) ClearState(w, 4);
        Flags &= ~flag;
        foreach (var (f, h) in _end.ToArray()) if (f == flag) h();
        if ((flag & 3) != 0 && (Flags & 3) != 3) OnBlur?.Invoke();
        if (w.IsGroup && (flag & 1) != 0)
            foreach (var c in w.Children.ToList()) c.State.ClearState(c, 2);
        return true;
    }

    /// <summary>FUN_021B7170: end the motion (unless ended) at its length, then ClearState(4).</summary>
    public void ForceEnd(Widget w)
    {
        w.Motion?.JumpToEnd();
        ClearState(w, 4);
    }

    /// <summary>FUN_02028644 / FUN_02028724: queue a message (FUN_0201B4D0: sorted by delay, FIFO among equals).</summary>
    public void Post(int msg, int delay)
    {
        int i = _queue.FindLastIndex(q => q.Delay <= delay) + 1;
        _queue.Insert(i, (msg, delay));
    }

    internal void ProcessMessages(Widget w)
    {
        while (_queue.Count > 0 && _queue[0].Delay == 0)                       // FUN_020284C0
        {
            var (msg, _) = _queue[0];
            _queue.RemoveAt(0);
            Handle(w, msg);
        }
        for (int i = 0; i < _queue.Count; i++) _queue[i] = (_queue[i].Msg, _queue[i].Delay - 1);   // FUN_0201B544
    }

    /// <summary>FUN_021B6470's group messages.</summary>
    private void Handle(Widget w, int msg)
    {
        if (msg == unchecked((int)0x80010000)) { if ((Flags & 4) == 0) SetState(w, 0x10); }
        else if (msg == unchecked((int)0x80010001)) SetState(w, 0x20);
    }

    /// <summary>The update 0x021B54C4: FUN_021B3E54 re-binds the current state's motion when it differs (vfunc
    /// 0x6C clears its ended flag); then flag 4: motion not looping and ended → ClearState(4); flag 0x10: the same
    /// → ClearState(0x10), then if the parent is focused with no other focused child SetState(1), then if the
    /// parent has 0x10, its own motion has ended (vfunc 0x68) and no child still has 0x10, the parent's
    /// ClearState(0x10) (vfunc 0x14C = 0x021B7E34 for groups); flag 0x20: the same with 0x20, without the focus step.</summary>
    internal void AfterMotionStep(Widget w)
    {
        var motion = w.Motion;
        if (motion is not null && MotionFor(Flags) is int m && m != motion.CurrentId && motion.Bind(m)) motion.ClearEnded();
        bool done = motion is not null && !motion.Looping && motion.Ended;
        if ((Flags & 4) != 0 && done) ClearState(w, 4);
        if ((Flags & 0x10) != 0 && done)
        {
            ClearState(w, 0x10);
            if (w.Parent is { } p && (p.State.Flags & 1) != 0 && FocusedChild(p) is var fc && (fc is null || fc == w)) SetState(w, 1);
            ParentClear(w, 0x10);
        }
        if ((Flags & 0x20) != 0 && done)
        {
            ClearState(w, 0x20);
            ParentClear(w, 0x20);
        }
    }

    private static void ParentClear(Widget w, int flag)
    {
        if (w.Parent is not { } p || (p.State.Flags & flag) == 0) return;
        if (p.Motion is { Ended: false }) return;   // null = DMOT: ended (+0x28 = 1 from FUN_02012340 in the base ctor 0x0201B988) and looping
        if (p.Children.Any(c => (c.State.Flags & flag) != 0)) return;
        p.State.ClearState(p, flag);
    }
}
