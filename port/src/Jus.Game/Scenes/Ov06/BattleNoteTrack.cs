using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>One note record of a motion's NoteTrack: {u8 subtype, u8 type, args…} at <see cref="Offset"/> in
/// the motion set file.</summary>
public readonly record struct BattleNote(int Frame, int Offset, byte[] Data)
{
    public int Subtype => Data[Offset];
    public int Type => Data[Offset + 1];
    public sbyte S8(int i) => (sbyte)Data[Offset + i];
    public byte U8(int i) => Data[Offset + i];
    public short S16(int i) => BinaryPrimitives.ReadInt16LittleEndian(Data.AsSpan(Offset + i));
}

/// <summary>
/// BattleNoteTrack.cpp (ov06): the per-motion note events of a battle object.
///
/// Data: the ALMT keyed track whose property is named "NoteTrack" (looked up by name, FUN_0201EB60). A key
/// is {u16 frame, u16 v}; the group at key + v halfwords is {u16 count, u16 offsets[count]}; note i is at
/// key + (v + offsets[i]) halfwords (FUN_02020064 / FUN_02020258).
///
/// Dispatch (update FUN_02155688): the notes passed since the last frame go through the table 0x0217200C
/// by type (byte 1), then that type's sub-table by subtype (byte 0). **Type 1 (0x02172020) is translated here**
/// (movement); the other types (0, 2, 3, 4: effects, sounds, attacks…) are raised through <see cref="Note"/>.
/// The held velocity (+0x9C/+0x9E, frames +0xA0) is written into the move object's input velocity once per
/// new motion frame while it counts down.
/// </summary>
public sealed class BattleNoteTrack
{
    /// <summary>All notes of a motion, by key frame.</summary>
    public static List<BattleNote> Read(AlmtMotionSet set, int motionId)
    {
        var list = new List<BattleNote>();
        int prop = set.PropertyIndex("NoteTrack");
        if (prop < 0) return list;
        var d = set.Data;
        foreach (var (_, t) in set.MotionTracks(motionId))
        {
            if (!t.Keyed || t.Property != prop) continue;
            for (int p = t.Offset; ; p += 4)
            {
                int frame = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p));
                if (frame == 0xFFFF) break;
                int v = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p + 2));
                int g = p + v * 2;
                int count = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(g));
                for (int i = 0; i < count; i++)
                {
                    int rel = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(g + 2 + 2 * i));
                    list.Add(new BattleNote(frame, p + 2 * (v + rel), d));
                }
            }
        }
        return list;
    }

    /// <summary>
    /// The body box of a motion at a frame from its "CollisionRect0" track (target 0): {s16 left, top, right,
    /// bottom} in px, converted to the {x, y, half-width, half-height} box the stage contact uses as FUN_02079E40 does:
    /// x = (left + right) / 2 negated when the node is flipped (+0x48), y = (top + bottom) / 2 negated when node +0x49
    /// is set, half sizes (right − left) / 2 and (bottom − top) / 2 (C division). Null when the motion has no such
    /// track.
    /// </summary>
    public static BattleBox? BodyBox(AlmtMotionSet set, int motionId, int frame, bool flipX = false, bool flipY = false)
    {
        int prop = set.PropertyIndex("CollisionRect0");
        if (prop < 0) return null;
        var d = set.Data;
        foreach (var (target, t) in set.MotionTracks(motionId))
        {
            if (target != 0 || t.Property != prop) continue;
            int at = t.Offset;
            if (t.Keyed)
            {
                // keys {u16 frame, 4 × s16}; the last key at or before the frame (step)
                int best = -1;
                for (int p = t.Offset; ; p += 10)
                {
                    int f = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p));
                    if (f == 0xFFFF || f > frame) break;
                    best = p + 2;
                }
                if (best < 0) return null;
                at = best;
            }
            short l = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at)), top = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at + 2));
            short r = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at + 4)), b = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at + 6));
            int cx = (l + r) / 2, cy = (top + b) / 2;
            return new BattleBox((short)(flipX ? -cx : cx), (short)(flipY ? -cy : cy), (short)((r - l) / 2), (short)((b - top) / 2));
        }
        return null;
    }

    private readonly AlmtMotionSet _set;
    private List<BattleNote> _notes = [];
    private int _lastFrame = -1;
    private short _holdVx, _holdVy;      // +0x9C, +0x9E
    private byte _holdFrames;            // +0xA0

    public BattleNoteTrack(AlmtMotionSet set) => _set = set;

    public int MotionId { get; private set; } = -1;
    /// <summary>+0x90 flags set by the notes (0x200000 gravity-off note seen, 0x1000000 sub 2, 0x800000 sub 6,
    /// 0x10000 / 0x40000 contact watches).</summary>
    public uint Flags { get; set; }
    /// <summary>+0xA4 / +0xA6: the sound archives of note type 4 subs 1 / 2 (FUN_02157114: deck entry +0x2E / +0x30; 0 = silent,
    /// the handlers' own zero test).</summary>
    public short SeArcA4 { get; set; }
    public short SeArcA6 { get; set; }
    /// <summary>The notes of types 0, 2, 3 and 4 (<see cref="BattleNoteActions"/>, <see cref="BattleNoteCommands"/>).</summary>
    public event Action<BattleNote>? Note;
    /// <summary>FUN_021554E0 on a motion change, with the old +0x90: bit 0x100000 shows the sprite again (vfunc 0xD8(1)),
    /// 0x200000 clears the move object's no-gravity bit 2, 0x400000 FUN_0207CEC8(col, 0x20000000). The track
    /// itself undoes 0x1000000 (FUN_02155604) and 0x800000 (FUN_0207D11C) on its object's collision.</summary>
    public event Action<uint>? Reset;
    /// <summary>+0x90 bit 0x10000000: the motion is over for the note track (set at the motion end, or by note type 3
    /// sub 1, FUN_0215693C); FUN_02155620 reads it.</summary>
    public const uint MotionStopped = 0x10000000;
    /// <summary>The track's task (+0x8C, 0x86000) sleeps: FUN_02155674 = FUN_020282F4(track +0x8C +4) (from FUN_02156FB4,
    /// sudden death); nothing wakes it again (no FUN_02028330 on +0x8C). The scene skips <see cref="Update"/> then.</summary>
    public bool Asleep { get; set; }

    /// <summary>Note type 0 (the motion branches, <see cref="BattleNoteBranch"/>); with <see cref="BranchWorld"/> set,
    /// type-0 notes arm its slots instead of being raised through <see cref="Note"/>.</summary>
    public BattleNoteBranch? Branch { get; set; }
    public IBattleNoteBranchWorld? BranchWorld { get; set; }
    /// <summary>The motion controller's vfunc 0xEC(target) (track +0x88 → +4 → +0x68): moves the sprite's motion time
    /// and returns the jump, or null when the time does not change (<see cref="BattleNoteBranch.MarkerJump"/>).</summary>
    public Func<int, BattleMotionJump?>? JumpToMarker { get; set; }
    /// <summary>Track +0x7C, the object the type-1 sub 5 / sub 7 watches read (FUN_02155688 runs them only when it is
    /// set); null = no watches.</summary>
    public BattleNoteWatchHost? Watch { get; set; }

    /// <summary>FUN_02155604(object, on): collision +0x78 bit 0x4000000, stop at the edge of the floor
    /// (<see cref="BattleStageEdge"/>).</summary>
    private void EdgeStop(bool on)
    {
        if (Watch?.Collision?.Invoke() is not { } col) return;
        if (on) col.Flags78 |= 0x4000000; else col.Flags78 &= 0xFBFFFFFF;
    }

    /// <summary>FUN_021554E0 on a motion change: load its notes and restart.</summary>
    public void SetMotion(int motionId)
    {
        // FUN_021554E0: undo what the old motion's notes left on (the scene's part, <see cref="Reset"/>), then
        // +0x90 = 0 and the held velocity off
        uint old = Flags;
        Flags = 0;
        _holdFrames = 0; _holdVx = _holdVy = 0;
        Reset?.Invoke(old);
        if ((old & 0x1000000) != 0) EdgeStop(false);
        if ((old & 0x800000) != 0) Watch?.Collision?.Invoke()?.PassFloors(false);
        Branch?.Reset();                                                         // slots +1 = −1, +0xA2 = 0, +0xA1 = 0
        MotionId = motionId;
        _notes = Read(_set, motionId);
        _lastFrame = -1;
    }

    /// <summary>
    /// One update on the sprite's motion time: the notes in it (<see cref="Update(int, int, BattleMoveObject, bool)"/>), then
    /// the end flag: a finished motion (vfunc 0x68) sets +0x90 bit 0x10000000, which the states, whose task runs before this
    /// one, see a frame later.
    /// </summary>
    public void Update(Engine.Ov06CharaSprite sprite, bool ended, BattleMoveObject move, Func<bool> facingLeft)
    {
        if ((Flags & MotionStopped) != 0) return;
        Update(sprite.Frame, sprite.PreviousFrame, move, facingLeft);
        if (ended) Flags |= MotionStopped;
    }

    /// <summary>The same with only a frame number: the time before is the one of the last call.</summary>
    public void Update(int frame, BattleMoveObject move, bool facingLeft) => Update(frame, _lastFrame, move, () => facingLeft);

    /// <summary>
    /// The notes at motion time <paramref name="frame"/> with the time before the last step <paramref name="prev"/>
    /// (controller +0x38 / +0x3C, FUN_02020258 / FUN_02020064): the keys after prev up to the time; the keys at the time when
    /// both are equal (a jump or a loop); those from the time up to before prev, newest first, when it went back. Then the
    /// held velocity when the time changed. <paramref name="facingLeft"/> mirrors the x velocities; each note reads it
    /// anew (FUN_02155C80 / FUN_02155C9C), so a movement note after a turn in the same frame goes the new way.
    /// </summary>
    public void Update(int frame, int prev, BattleMoveObject move, bool facingLeft) => Update(frame, prev, move, () => facingLeft);
    public void Update(int frame, int prev, BattleMoveObject move, Func<bool> facingLeft)
    {
        if ((Flags & MotionStopped) != 0) return;                                  // FUN_02155688: nothing while +0x90 bit 0x10000000
        // the slot pass, then the jump through vfunc 0xEC (before the notes are read, so they come from the new time)
        BattleMotionJump? jump = null;
        if (Branch is { } b && BranchWorld is { } w)
        {
            int target = b.Evaluate(Flags, w);
            if (target != -1) jump = JumpToMarker?.Invoke(target);
        }
        if (jump is { } j && j.Frame != frame)                                     // (0x0201F9B8: the same time changes nothing)
        {
            if (!j.CurrentOnly) prev = j.Frame;                                    // vfunc 0xB8 / 0xBC
            frame = j.Frame;
        }
        // the notes are read only when the time differs from +0x98 · 0x1000 (FUN_02155998)
        if (frame == _lastFrame) return;
        if (frame < prev)
        {
            for (int i = _notes.Count - 1; i >= 0; i--)
                if (_notes[i].Frame >= frame && _notes[i].Frame < prev) Dispatch(_notes[i], move, facingLeft);
        }
        else
            foreach (var n in _notes)
                if (n.Frame == frame || n.Frame > prev && n.Frame < frame) Dispatch(n, move, facingLeft);
        _lastFrame = frame;
        if (Watch is { } h)
        {
            // FUN_02155688 after the notes: sub 5's watch on the wall bits (+0x78 bits 4 / 8), sub 7's on the floor edge
            // (FUN_020838C4(object, 0x400)); each fires FUN_021567E8 once until its condition goes away
            if ((Flags & 0x10000) != 0)
            {
                uint c = h.Contact78();
                if ((c & 4) == 0 && (c & 8) == 0) Flags &= 0xFFFDFFFF;
                else if ((Flags & 0x20000) == 0) { Flags |= 0x20000; Turn(move, facingLeft, h); }
            }
            if ((Flags & 0x40000) != 0)
            {
                if (!h.EdgeWithin(0x400)) Flags &= 0xFFF7FFFF;
                else if ((Flags & 0x80000) == 0) { Flags |= 0x80000; Turn(move, facingLeft, h); }
            }
        }
        if (_holdFrames != 0)
        {
            _holdFrames--;
            if (_holdVx != 0) move.InVx = _holdVx;
            if (_holdVy != 0) move.InVy = _holdVy;
        }
    }

    /// <summary>FUN_021567E8: the object's velocity +0x24 / +0x26 = 0, the held vx +0x9C negated, and the facing turned
    /// round (FUN_02155C80 = the node's flip → FUN_02083950(object, flip == 0)).</summary>
    private void Turn(BattleMoveObject move, Func<bool> facingLeft, BattleNoteWatchHost h)
    {
        move.Vx = move.Vy = 0;
        _holdVx = (short)-_holdVx;
        h.SetFacing(!facingLeft());
    }

    private void Dispatch(BattleNote n, BattleMoveObject move, Func<bool> facingLeft)
    {
        if (n.Type == 0 && Branch is { } b && BranchWorld is { } w) { b.Arm(n, w); return; }   // FUN_02156188
        if (n.Type != 1) { Note?.Invoke(n); return; }
        switch (n.Subtype)
        {
            case 0:                                              // 0x021565C0
                _holdFrames = 0; _holdVx = _holdVy = 0;
                move.Vx = move.Vy = 0;
                move.Flags |= 0x1000;
                break;
            case 1:                                              // 0x021565F4
                if (n.S16(2) != 0) Flags |= 0x200000;
                if (n.S16(2) == 0) move.Flags &= ~BattleMoveObject.FlagNoGravity;
                else move.Flags |= BattleMoveObject.FlagNoGravity;
                break;
            case 2:                                              // 0x02156630
                if (n.S16(2) != 0) Flags |= 0x1000000;
                EdgeStop(n.S16(2) != 0);
                break;
            case 3:                                              // 0x0215669C
                if (n.S8(2) != 0)
                {
                    short vx = (short)((n.S8(2) << 0x15) >> 0x10);
                    move.InVx = facingLeft() ? (short)-vx : vx;
                }
                if (n.S8(3) != 0) move.InVy = (short)(n.S8(3) * -0x7E);
                break;
            case 4:                                              // 0x02156710
                _holdFrames = n.U8(4);
                if (n.S8(2) != 0)
                {
                    _holdVx = (short)(n.S8(2) << 5);
                    if (facingLeft()) _holdVx = (short)-_holdVx;
                }
                if (n.S8(3) != 0) _holdVy = (short)(n.S8(3) * -0x7E);
                break;
            case 5:                                              // 0x0215676C
                Flags = n.S16(2) == 0 ? Flags | 0x10000 : Flags & ~0x10000u;
                Flags &= ~0x20000u;
                break;
            case 6:                                              // 0x02156664
                if (n.S16(2) != 0) Flags |= 0x800000;
                Watch?.Collision?.Invoke()?.PassFloors(n.S16(2) != 0);
                break;
            case 7:                                              // 0x02156794
                Flags = n.S16(2) == 0 ? Flags | 0x40000 : Flags & ~0x40000u;
                Flags &= ~0x80000u;
                break;
        }
    }
}

/// <summary>The note track's object (+0x7C) as the type-1 notes and watches see it: collision +0x78, FUN_020838C4,
/// FUN_02083950 and the collision itself (+0x10; null while it has none).</summary>
public sealed class BattleNoteWatchHost(Func<uint> contact78, Func<uint, bool> edgeWithin, Action<bool> setFacing,
    Func<BattleHitObject?>? collision = null)
{
    public Func<BattleHitObject?>? Collision { get; } = collision;
    public Func<uint> Contact78 { get; } = contact78;
    public Func<uint, bool> EdgeWithin { get; } = edgeWithin;
    public Action<bool> SetFacing { get; } = setFacing;
}
