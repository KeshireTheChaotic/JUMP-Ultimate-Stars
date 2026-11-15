using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// A widget motion recorded at run time, as CommuMenuTop builds them: FUN_02023940 starts a recording,
/// FUN_02023C60(widget, property, frame) stores the property's current value as a key at that frame
/// ("Position" and "Disp", handles from FUN_0214F2A4), FUN_02023C80 gives the "Position" track an
/// interpolator (0x494C 'LI'), FUN_02023C70(widget, id) ends it as motion <c>id</c>, and
/// FUN_02023894(widget, id, 0) + vfunc 0x6C plays it. Without an interpolator a track steps (holds the
/// last key); "Disp" (visibility, vfunc 0xD8) always steps.
/// The recording player is ALMotionDynamic (vtable 0x021D266C, made by FUN_02023940 → ctor 0x021B21E0).
/// Its length (+0x30) is the highest key frame stored (key store 0x021B2794). FUN_0214F1BC reads player
/// vfunc 0x68 = ALMotionDynamic::vfunc_26 0x021B355C, the "stopped" byte +0x28: play (vfunc 0x6C,
/// FUN_02012354) clears it, stop (vfunc 0x70, FUN_02012340) sets it. Each update (FUN_0201C118) first
/// evaluates the tracks at the current time (vfunc 0xCC 0x021B2570), then advances (vfunc 0xC8,
/// FUN_0201BDEC): time += step (+0x34 = 0x1000, ctor of jus_Class_0209cef8); when the time passes the
/// length the motion stops and the time is clamped to the length. Starting a motion
/// (FUN_02023894 → FUN_0201C170 / FUN_020239B0, start 0) does not evaluate it.
/// </summary>
public sealed class RecordedMotion
{
    private readonly (int Frame, int X, int Y)[] _pos;
    private readonly (int Frame, bool On)[] _disp;
    private readonly bool _linear;

    public int Id { get; }
    public int Length { get; }

    public RecordedMotion(int id, (int Frame, int X, int Y)[] pos, (int Frame, bool On)[] disp, bool linear)
    {
        Id = id;
        _pos = pos;
        _disp = disp;
        _linear = linear;
        Length = Math.Max(pos.Length == 0 ? 0 : pos.Max(k => k.Frame), disp.Length == 0 ? 0 : disp.Max(k => k.Frame));
    }

    public void Apply(Widget w, int frame)
    {
        if (_pos.Length > 0)
        {
            int i = 0;
            while (i + 1 < _pos.Length && _pos[i + 1].Frame <= frame) i++;
            var a = _pos[i];
            if (_linear && i + 1 < _pos.Length && frame > a.Frame)
            {
                var b = _pos[i + 1];
                w.X = LinearInterpolator.Vector(LinearInterpolator.Linear, a.X, b.X, frame, a.Frame, b.Frame);
                w.Y = LinearInterpolator.Vector(LinearInterpolator.Linear, a.Y, b.Y, frame, a.Frame, b.Frame);
            }
            else
            {
                w.X = a.X;
                w.Y = a.Y;
            }
        }
        if (_disp.Length > 0)
        {
            int i = 0;
            while (i + 1 < _disp.Length && _disp[i + 1].Frame <= frame) i++;
            w.Visible = _disp[i].On;
        }
    }
}

/// <summary>The motions recorded on one widget and the one playing.</summary>
public sealed class RecordedMotionPlayer(Widget widget)
{
    private readonly Dictionary<int, RecordedMotion> _motions = [];
    private RecordedMotion? _current;
    private bool _stopped = true;                               // ALMotionDynamic +0x28

    public Widget Widget => widget;
    /// <summary>The motion time in frames (+0x38 >> 12).</summary>
    public int Frame { get; private set; }
    public int? Current => _current?.Id;
    /// <summary>Not stopped: FUN_0214F1BC (vfunc 0x68 = +0x28) is false.</summary>
    public bool Playing => _current is not null && !_stopped;

    public void Add(RecordedMotion m) => _motions[m.Id] = m;

    /// <summary>FUN_02023894(widget, id, 0) + vfunc 0x6C: time 0, not stopped; nothing is evaluated yet.</summary>
    public void Play(int id)
    {
        _current = _motions[id];
        Frame = 0;
        _stopped = false;
    }

    /// <summary>One update, FUN_0201C118: evaluate at the current time, then FUN_0201BDEC advances and
    /// stops past the length (time clamped to the length).</summary>
    public void Step()
    {
        if (!Playing) return;
        _current!.Apply(widget, Frame);
        Frame++;
        if (Frame > _current.Length)
        {
            Frame = _current.Length;
            _stopped = true;                                    // vfunc 0x70, FUN_02012340
        }
    }
}
