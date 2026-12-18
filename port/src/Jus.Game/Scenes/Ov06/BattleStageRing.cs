using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The 64 × 64-tile BG map a stage layer actually shows: BattleMapBG_Create 0x02083FCC sizes each stage layer
/// 0x40 × 0x40 (FUN_0203CFBC → +0x8C8 / +0x8CA, shift +0x8CC / +0x8D0 = 6, +0x8D4 / +0x8D8 = 64) and turns on area
/// overflow (vfunc 0x94(1)), and the map node (jus_Class_0209b5d4, writer FUN_02047D5C) streams the larger stage map
/// into it through the layer's region streamer FUN_0203C5AC:
/// <list type="bullet">
/// <item>FUN_0203CFBC → FUN_0203D1B0: window +0x97C = (0, 0, 64, 64), written window +0x984 = empty;
/// FUN_0203D288: the ring is filled with 0 (+0x8E0 = 0 on the main engine; only the sub engine's 0x0203E544 sets it).</item>
/// <item>Per frame, from the scroll +0x8E8 / +0x8EC (= BGxHOFS / VOFS, FUN_0203D31C / FUN_0203D36C):
/// a = (hofs / 128)·16 and b = (vofs / 128)·16 tiles (division toward zero; a 32-tile-high ring uses (vofs / 32)·4
/// and 32 rows). The window moves by the least amount that keeps [a, a + 48) (only when the ring is wider than 32) and
/// [b, b + 48) inside it; its size stays 64 × 64.</item>
/// <item>The newly covered part is intersected with each source's rectangle (the map node: (0, 0, map width, map
/// height), 0x0204781C) and added to its pending region (a new source starts with its whole rectangle); the pending
/// region is clipped to the window (source +0x3E = 0), to the window rows only (bit 0: map width = ring width), to the
/// window columns only (bit 1: map height = ring height) or not at all (both), and written: FUN_02047D5C writes map
/// tile (x, y) to ring cell (x &amp; 63, y &amp; 63) (rows split at the +0x8D4 = 64 boundary, DAT_020A2460).</item>
/// </list>
/// Ring cells whose window tile lies outside the map are never written, so they keep the cleared entry 0 or the map
/// tile last streamed into them. The ring stores which map tile each cell holds (−1 = cleared) rather than the entry,
/// so the map rewrites of the layer animations (FUN_020854C4) show through.
/// </summary>
public sealed class BattleStageRing
{
    public const int Size = 64;
    private readonly int[] _cells = new int[Size * Size];
    private readonly int _mapW, _mapH;
    private readonly byte _flags;                         // source +0x3E (0x0204781C)
    private int _left, _top;                              // +0x97C / +0x97E (right / bottom = + 64)
    private bool _written;

    public BattleStageRing(int mapWidth, int mapHeight)
    {
        _mapW = mapWidth;
        _mapH = mapHeight;
        if (mapWidth == Size) _flags |= 1;
        if (mapHeight == Size) _flags |= 2;
        Array.Fill(_cells, -1);                           // FUN_0203D288
    }

    /// <summary>The map tile index (y·width + x) ring cell (<paramref name="x"/>, <paramref name="y"/>) holds, or −1.</summary>
    public int Cell(int x, int y) => _cells[(y & (Size - 1)) * Size + (x & (Size - 1))];

    /// <summary>The streamer pass for scroll (<paramref name="hofs"/>, <paramref name="vofs"/>).</summary>
    public void Update(int hofs, int vofs)
    {
        int a = hofs / 128 * 16, b = vofs / 128 * 16;
        int left = _left, top = _top;
        if (b < top) top = b;                              // 0x0203C5AC: move the window up / down
        else if (top + Size < b + 48) top = b + 48 - Size;
        if (a < left) left = a;                            // ring wider than 32: left / right
        else if (left + Size < a + 48) left = a + 48 - Size;
        if (_written && left == _left && top == _top) return;
        _left = left;
        _top = top;
        _written = true;
        // window ∩ map, clipped as the flags say; every tile of it is (re)written, which leaves the same cells as
        // writing only the newly covered part: the window is as large as the ring, so each cell has one window tile
        int x0 = (_flags & 1) != 0 ? 0 : Math.Max(0, left);
        int x1 = (_flags & 1) != 0 ? _mapW : Math.Min(_mapW, left + Size);
        int y0 = (_flags & 2) != 0 ? 0 : Math.Max(0, top);
        int y1 = (_flags & 2) != 0 ? _mapH : Math.Min(_mapH, top + Size);
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                _cells[(y & (Size - 1)) * Size + (x & (Size - 1))] = y * _mapW + x;
    }

    /// <summary>Draw screen lines <paramref name="y0"/> ≤ y &lt; <paramref name="y1"/> with the ring at scroll
    /// (<paramref name="hofs"/>, <paramref name="vofs"/>); colour 0 leaves what is below.</summary>
    public void Draw(IScreen screen, TileBackground bg, int hofs, int vofs, int y0, int y1)
    {
        if (!bg.Visible) return;
        var px = screen.Pixels;
        var entries = bg.Map.Entries;
        for (int y = Math.Max(0, y0); y < Math.Min(IScreen.Height, y1); y++)
        {
            int by = y + vofs;
            for (int x = 0; x < IScreen.Width; x++)
            {
                int bx = x + hofs;
                int cell = Cell(bx >> 3, by >> 3);
                ushort e = cell < 0 ? (ushort)0 : entries[cell];
                if (bg.SampleEntry(e, bx & 7, by & 7, out uint colour)) px[y * IScreen.Width + x] = colour;
            }
        }
    }
}
