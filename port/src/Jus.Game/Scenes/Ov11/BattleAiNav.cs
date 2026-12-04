namespace Jus.Game.Scenes.Ov11;

/// <summary>
/// One navigation floor (0x20 bytes at nav root +0x3C + 0x20·record): +8 flags, +0xC the floor record's box
/// {x, y, w, h} (1/256 px, FUN_02083760 → stage record +0..+0xF via FUN_02162980), +0x1C the record index (−1 when
/// its kind is not standable, FUN_02083ACC), +0x1E the record kind.
/// Flags (+8): bit 0 the record is active (FUN_02083AEC), bit 1 has a left link, bit 2 has a right link, bit 3 the
/// record's state flag (FUN_02083B2C, set once for kind 2), bits 20..25 the left link, bits 26..31 the right link
/// (0x3F = none; FUN_02083B0C).
/// </summary>
public sealed class AiNavFloor
{
    public int X, Y, W, H;
    public short Record = -1;
    public sbyte Kind;
    public uint Flags;

    public bool Active => (Flags & 1) != 0;
    public int LeftLink => (int)((Flags & 0x3FFFFFF) >> 20);
    public int RightLink => (int)(Flags >> 26);
    public int Right => X + W;

    internal void SetBox(ReadOnlySpan<int> b) { X = b[0]; Y = b[1]; W = b[2]; H = b[3]; }
}

/// <summary>
/// The navigation root of BattleAI_Move.cpp (0x0217693C's file; root at 0x02183A3C, pointer 0x02183A38), built by
/// FUN_02176518 at the end of BattleAI_Create 0x02172A60 and updated by its task FUN_021771D0 (priority 0x8E000).
/// +0 / +0x10: the active / inactive floor lists, +8: the obstacle boxes (<see cref="BattleAi.Obstacles"/>, rebuilt by
/// the root task), +0x3C: <see cref="Floors"/>. The node / link / path pools (+0x18 / +0x28 / +0x20) are plain lists in
/// the port. Which list a floor is in only decides the iteration in FUN_021771D0; each floor's result depends on its own
/// record (and, for the link bits, on its neighbours' bit 3, which the earlier loops set), so the port keeps the floors
/// in record order and reproduces the per-floor effects.
/// </summary>
public sealed class BattleAiNav
{
    private readonly IBattleAiWorld _w;
    /// <summary>+0x3C + 0x20·record, one per stage floor record (FUN_0207D2A8 count).</summary>
    public AiNavFloor[] Floors { get; }
    /// <summary>+8: the obstacle boxes (the same list as <see cref="BattleAi.Obstacles"/>).</summary>
    public List<AiObstacle> Obstacles { get; }

    /// <summary>FUN_02176518 (without the pool set-up).</summary>
    public BattleAiNav(IBattleAiWorld world, List<AiObstacle> obstacles)
    {
        _w = world;
        Obstacles = obstacles;
        int count = world.NavRecordCount;                                    // FUN_0207D2A8(FUN_02083AB8())
        Floors = new AiNavFloor[Math.Max(count, 0)];
        Span<int> box = stackalloc int[4];
        for (int i = 0; i < Floors.Length; i++)
        {
            var f = Floors[i] = new AiNavFloor();
            box.Clear();
            f.Kind = world.NavRecordBox(i, box);                             // FUN_02083760(i, +0xC)
            f.SetBox(box);
            if (!world.FloorKindUsable(f.Kind)) { f.Record = -1; continue; } // FUN_02083ACC
            f.Record = (short)i;
            if (!world.NavRecordActive(i)) f.Flags &= ~1u;                   // FUN_02083AEC → inactive list (+0x10)
            else f.Flags = (f.Flags & 0xFFF00000) | 1;                       // active list (+0)
        }
        for (int i = 0; i < Floors.Length; i++)
        {
            var f = Floors[i];
            int links = world.NavRecordLinks(i);                             // FUN_02083B0C: lo16 left, hi16 right
            f.Flags = (f.Flags & 0xFFFFF) | 0xFFF00000;
            int left = (short)links;
            if (left >= 0 && left < Floors.Length)
                f.Flags = (f.Flags & 0xFC000000) | (f.Flags & 0xFFFFF) | 2 | (uint)(left & 0x3F) << 20;
            int right = links >> 16;
            if (right >= 0 && right < Floors.Length)
                f.Flags = (f.Flags & 0x3F00000) | (f.Flags & 0xFFFFF) | 4 | (uint)right << 26;
        }
    }

    /// <summary>The floor of a record index (the original indexes +0x3C + 0x20·record without a range check).</summary>
    public AiNavFloor? Floor(int record) => record >= 0 && record < Floors.Length ? Floors[record] : null;

    /// <summary>FUN_021771D0 (task 0x8E000).</summary>
    public void Update()
    {
        foreach (var f in Floors)
        {
            if (f.Record < 0) continue;                                      // not in either list
            if (_w.NavRecordActive(f.Record)) f.Flags |= 1;                  // FUN_02083AEC: list moves
            else f.Flags &= ~1u;
            if (f.Kind == 2 && (f.Flags & 8) == 0 && _w.NavRecordFlag8(f.Record))   // FUN_02083B2C
                f.Flags |= 8;
        }
        Span<int> box = stackalloc int[4];
        foreach (var f in Floors)
        {
            if (f.Record < 0 || !f.Active) continue;                         // the active list
            int l = f.LeftLink;
            if (l != 0x3F && l < Floors.Length && (Floors[l].Flags & 8) != 0) f.Flags &= ~2u;
            int r = f.RightLink;
            if (r != 0x3F && r < Floors.Length && (Floors[r].Flags & 8) != 0) f.Flags &= ~4u;
            if (f.Kind == 0xC)                                               // moving floor: refresh the box
            {
                box[0] = f.X; box[1] = f.Y; box[2] = f.W; box[3] = f.H;
                _w.NavRecordBox(f.Record, box);
                f.SetBox(box);
            }
        }
    }
}
