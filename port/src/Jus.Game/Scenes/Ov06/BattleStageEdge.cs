namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The floor-edge pass: the collision manager's +0x100 callback in battle, 0x0207F050 (battle table ov06 0x02161C68[1],
/// set by FUN_02161BBC; run by the manager task FUN_0207FB60 at 0xA5000 after the walls +0xFC and before the stage
/// contact +0x104), and its reader FUN_020838C4. Translated from the assembly 0x0207F050…0x0207F2C8.
/// <para>List +0x90 (built by FUN_0207F480 at 0x0207F64C from the +0x78 value before that frame's rebuild): objects
/// without +0x40 &amp; 0x300, without +0x78 bit 0x10000, with +0x78 bit 0x20 (the grounded bit 2 of the frame before,
/// moved up by the rebuild &amp; 0xECBFC800 | (&amp; 0x30F) &lt;&lt; 4) and without +0x34 bit 0x800 (not a moving floor).</para>
/// <para>+0x8C = +0x88 = −1, then for i = 0, 1: the record r = +0x94[i] (last frame's floor), else +0x90[i]; none →
/// next object. Its box (FUN_0216293C) and flags +0x15:
/// <list type="bullet">
/// <item>left: bit 0 (linked on the left) → +0x88 = x − the left neighbour's left (0x02162DC4); else +0x88 = x − box x,
/// and when ≤ 0x400: +0x78 |= 0x8000000; with +0x78 bit 0x4000000 (the "stop at edges" bit FUN_02155604 / FUN_02159EDC
/// … set) and the move object going left (vx +0x24 &lt; 0 or last extra x +0x3A &lt; 0): beyond the edge (+0x88 &lt; 0) the
/// object is put on it (x = FUN_0207E538(record, 1) x, +0x90[i] = +0x94[i], +0x88 = 0), then move +0x34 |= 0x40 (the
/// next move step adds only a rightward input vx, FUN_02082E10). That ends the object.</item>
/// <item>right, the same with bit 1, 0x02162E0C, box x + w − x, vx / +0x3A &gt; 0, x = x + w and move flag 0x80.</item>
/// </list></para>
/// <para>+0x78 bit 0x8000000 is never cleared: the rebuild keeps it (0xECBFC800) and no code clears it (searched for the
/// bit in the exports), so <see cref="EdgeWithin"/>(0) stays true once an object has been near an edge.</para>
/// <para>Not modelled: a neighbour link that resolves to −1 (a kind-2 record whose wall has no neighbour, 0x02162DC4)
/// makes FUN_0216293C return without writing, and the original then reads a stale stack slot; +0x88 / +0x8C keep −1
/// here in that case.</para>
/// </summary>
public static class BattleStageEdge
{
    /// <summary>FUN_0207F480's membership test for list +0x90, on +0x78 before the rebuild.</summary>
    public static bool InList90(BattleHitObject col) =>
        (col.Flags40 & 0x300) == 0 && (col.Flags78 & 0x10000) == 0 && (col.Flags78 & 0x20) != 0 && (col.Flags34 & 0x800) == 0;

    /// <param name="floorPredict">FUN_020855DC(floors, index, x, y, frames) for kind-0xC records (map +0x30 = the moving
    /// floors, record +0x16 = the floor index); null when the stage has none.</param>
    public static void Pass(BattleStageCollision map, IEnumerable<BattleHitObject> list90,
        Func<int, int, int, int, (int X, int Y)>? floorPredict)
    {
        Span<int> box = stackalloc int[4], nb = stackalloc int[4];
        foreach (var col in list90)
        {
            var m = col.Move;
            int last3A = m.LastExtraX;                                            // 0x0207F074 (s16 +0x3A)
            col.Edge8C = col.Edge88 = -1;
            for (int i = 0; i < 2; i++)
            {
                int r = col.FloorRec94[i];
                if (r < 0)
                {
                    if (col.FloorRec90[i] < 0) break;
                    r = col.FloorRec90[i];
                }
                map.RecordBox(r, box);
                byte flags = map.RecordByte(r, 0x15);
                if ((flags & 1) != 0)
                {
                    int n = map.RecordLink(r, false);                               // 0x02162DC4
                    if (InRange(map, n)) { map.RecordBox(n, nb); col.Edge88 = m.X - nb[0]; }
                }
                else
                {
                    col.Edge88 = m.X - box[0];
                    if (col.Edge88 <= 0x400)
                    {
                        col.Flags78 |= 0x8000000;
                        if ((col.Flags78 & 0x4000000) != 0 && (m.Vx < 0 || last3A < 0))
                        {
                            if (col.Edge88 < 0)
                            {
                                var (ex, _) = EdgeBox(map, r, floorPredict);
                                col.FloorRec90[i] = col.FloorRec94[i];
                                m.X = ex;
                                col.Edge88 = 0;
                            }
                            m.Flags |= BattleMoveObject.FlagOneSideX;             // 0x40
                        }
                        break;
                    }
                }
                if ((flags & 2) != 0)
                {
                    int n = map.RecordLink(r, true);                                // 0x02162E0C
                    if (InRange(map, n)) { map.RecordBox(n, nb); col.Edge8C = nb[0] + nb[2] - m.X; }
                }
                else
                {
                    col.Edge8C = box[0] + box[2] - m.X;
                    if (col.Edge8C <= 0x400)
                    {
                        col.Flags78 |= 0x8000000;
                        if ((col.Flags78 & 0x4000000) != 0 && (m.Vx > 0 || last3A > 0))
                        {
                            if (col.Edge8C < 0)
                            {
                                var (ex, ew) = EdgeBox(map, r, floorPredict);
                                col.FloorRec90[i] = col.FloorRec94[i];
                                m.X = ex + ew;
                                col.Edge8C = 0;
                            }
                            m.Flags |= BattleMoveObject.FlagOtherSideX;           // 0x80
                        }
                        break;
                    }
                }
            }
        }
    }

    private static bool InRange(BattleStageCollision map, int rec) => rec >= 0 && rec < map.RecordCount;

    /// <summary>FUN_0207E538(out, map, record, 1) → FUN_0207E594: a kind-0xC record's box is the moving floor's position
    /// one frame ahead (FUN_020855DC with frames 1), any other record its own box. Returns x and width.</summary>
    private static (int X, int W) EdgeBox(BattleStageCollision map, int r, Func<int, int, int, int, (int X, int Y)>? floorPredict)
    {
        Span<int> b = stackalloc int[4];
        sbyte kind = map.RecordBox(r, b);
        if (kind == 0xC && floorPredict is not null)
            return (floorPredict(map.RecordS16(r, 0x16), b[0], b[1], 1).X, b[2]);
        return (b[0], b[2]);
    }

    /// <summary>FUN_020838C4(object, distance): false when +0x88 and +0x8C are both 0; distance 0 → +0x78 bit 0x8000000;
    /// else true when 0 ≤ +0x88 &lt; distance (unsigned) and vx &lt; 0, or 0 ≤ +0x8C &lt; distance and vx &gt; 0.</summary>
    public static bool EdgeWithin(BattleHitObject col, uint distance)
    {
        if (col.Edge88 == 0 && col.Edge8C == 0) return false;
        if (distance == 0) return (col.Flags78 & 0x8000000) != 0;
        if (col.Edge88 >= 0 && (uint)col.Edge88 < distance && col.Move.Vx < 0) return true;
        return col.Edge8C >= 0 && distance > (uint)col.Edge8C && col.Move.Vx >= 1;
    }
}
