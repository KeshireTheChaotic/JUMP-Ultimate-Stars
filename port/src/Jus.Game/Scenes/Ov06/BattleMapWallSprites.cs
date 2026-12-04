using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The wall sprites of BattleMapInitWall 0x021671E8 (FUN_02167E10) drawn on the stage's BG1.
///
/// <para>Creation (FUN_02167E10(BG work +0x18, cell, x, y, BG work +0xC, depth), called with DAT_020A0DD0 = BG layer 1's
/// root, FUN_0203B414(1) +0x88 +4): FUN_02032A4C makes a widget whose drawable binds the BG1 texture (BG work +0x18 =
/// the texture FUN_02084F10 made for 0x400100 in BattleMapBG_Create 0x02083FCC); cell = drawable +0x4A (FUN_02167A10);
/// position (x, y) px in node +0x50 +0xC / +0x10; DrawPrio = depth &lt;&lt; 12 (drawable vfunc 0x10); hidden (vfunc
/// 0xD8(0)); parent = BG work +0xC, the BG1 map node (placed at the bin's layer-0 (x, y) by FUN_0206C9F8). The position
/// is the record's pixel position minus the map node's (FUN_021536C4 / FUN_0214F068 read node +0x50 +0xC / +0x10):
/// piece 0 (the wall, cell 0, depth 0x32) at the record, pieces 1–4 (cells bin +0xE..+0x11 when ≠ −1, depth 0x2D) at
/// (0, −16), (0, +0x38), (−16, 0), (+0x40, 0) from it. No task or motion is attached: the only changes are the cell
/// and the visibility, which BattleMapWalls sets (FUN_021679E0 / FUN_02167A20).</para>
///
/// <para>Drawing on a 2D layer: the bank (0x400100, DSTX type 6) gives the texture a jus_TagBBDS block table and a
/// per-cell map (FUN_020433EC: +0x5C = the region after the cells, +0x64 = 2). The drawable's draw jus_TagSPDB::vfunc_07
/// 0x02040250 takes the block {first, width, height} of cell +0x4A (FUN_02044E78), the node's tile position
/// ((matrix + layer fine scroll +0x928 / +0x92C) &gt;&gt; 15), and registers a region in the layer's list +0x4AC
/// (FUN_0203D6E8 → FUN_0201CCA0: ordered by DrawPrio (FUN_02011990: drawable +6 &lt;&lt; 4), a new region in front of
/// older ones with the same key) with a writer: the per-cell map exists (FUN_02045220 ≠ 0) and the layer is mode 1
/// (+0x8E4 = 1, text BG) → FUN_02040B3C: map entry = +0x60 + u16 data[row · width + column], +0x60 = the block's first
/// u16 + the texture's tile and palette bases; without a per-cell map FUN_02040E94 writes consecutive entries
/// (+0x60 + row · width + column). The layer compositor FUN_0203C5AC walks the regions front to back and each writes
/// only where no region in front of it has written, so a region replaces the stage map's entries (map region
/// FUN_0204781C, the map widget's default DrawPrio 0xC4000, DAT_02093BC6) in its rectangle, transparent colour 0
/// included. Hiding the drawable (jus_TagSPDB::vfunc_05 0x020406A8 → FUN_0203D764) removes its region; showing it again
/// registers a new one at the next draw; a cell change redraws the same region (+0x5E).</para>
///
/// <para>Port: the BG1 map's entries are rebuilt from the stage map with the shown sprites' blocks written back to
/// front (higher DrawPrio first; equal DrawPrio: the earlier shown first). The tile position is the map-local pixel
/// position / 8: every wall of the ROM's stages sits on the 8-pixel grid of its map (BattleWallSpriteTests), so the
/// fine scroll never moves a block off the map's tiles. Every stage with walls has BG1 in mode 1 (bin layer +7),
/// i.e. the FUN_02040B3C writer. Regions shown in the same frame are ordered by sprite index here; the original
/// orders them by its draw walk (not read) — FUN_02167A20's show/hide pairs never leave two equal-DrawPrio pieces
/// overlapping, so this has no visible effect.</para>
/// </summary>
public sealed class BattleMapWallSprites
{
    /// <summary>FUN_02167E10's depth argument: the wall (piece 0) and the edge pieces.</summary>
    public const int WallDrawPrio = 0x32 << 12, PieceDrawPrio = 0x2D << 12;
    /// <summary>The pieces' offsets from the record (BattleMapInitWall): wall, +0xE above, +0xF below, +0x10 left, +0x11 right.</summary>
    public static readonly (int Dx, int Dy)[] PieceOffsets = [(0, 0), (0, -0x10), (0, 0x38), (-0x10, 0), (0x40, 0)];

    public sealed class Sprite
    {
        public int Wall { get; init; }
        public int Piece { get; init; }
        /// <summary>Node +0x50 +0xC / +0x10: px relative to the BG1 map node.</summary>
        public int X { get; init; }
        public int Y { get; init; }
        public int DrawPrio { get; init; }
        public bool Shown { get; internal set; }
        /// <summary>The order the region was registered in (newer = in front among equal DrawPrio).</summary>
        public long Registered { get; internal set; }
    }

    private readonly BattleMapWalls _walls;
    private readonly DstxBank _bank;
    private readonly AltmMap _map;
    private readonly ushort[] _base;
    private readonly List<Sprite> _sprites = [];
    private long _seq;

    public IReadOnlyList<Sprite> Sprites => _sprites;

    /// <param name="walls">Map +0x1C.</param>
    /// <param name="stage">The records (record +0 / +4 = x / y, 24.8 px).</param>
    /// <param name="bank">DSTX 0x400100.</param>
    /// <param name="map">The BG1 map whose entries are rewritten (its current entries are the stage map).</param>
    /// <param name="layerX">The BG1 map node's position (bin layer 0 +0 / +2, px).</param>
    public BattleMapWallSprites(BattleMapWalls walls, BattleStageCollision stage, DstxBank bank, AltmMap map, int layerX, int layerY)
    {
        _walls = walls;
        _bank = bank;
        _map = map;
        _base = (ushort[])map.Entries.Clone();
        Span<int> box = stackalloc int[4];
        for (int i = 0; i < walls.Walls.Count; i++)
        {
            var w = walls.Walls[i];
            stage.RecordBox(w.Record, box);
            int rx = box[0] >> 8, ry = box[1] >> 8;                                // (*piVar10 >> 8), (piVar10[1] >> 8)
            for (int k = 0; k < 5; k++)
            {
                if (!w.Present[k]) continue;
                _sprites.Add(new Sprite
                {
                    Wall = i, Piece = k,
                    X = rx + PieceOffsets[k].Dx - layerX,
                    Y = ry + PieceOffsets[k].Dy - layerY,
                    DrawPrio = k == 0 ? WallDrawPrio : PieceDrawPrio,
                });
            }
        }
    }

    /// <summary>The cell of a sprite: the wall's +0x4A (FUN_02167A10), or the piece's bin cell.</summary>
    public int Cell(Sprite s) => s.Piece == 0 ? _walls.Walls[s.Wall].Cell : _walls.Walls[s.Wall].PieceCell[s.Piece - 1];

    /// <summary>Take the sprites' visibility from the walls (a newly shown one registers a new region) and rewrite the BG1
    /// map: the stage map, then the shown blocks back to front.</summary>
    public void Sync()
    {
        foreach (var s in _sprites)
        {
            bool shown = _walls.Walls[s.Wall].Shown[s.Piece];
            if (shown && !s.Shown) s.Registered = ++_seq;                           // FUN_0203D6E8 at the next draw
            s.Shown = shown;
        }
        Array.Copy(_base, _map.Entries, _base.Length);
        foreach (var s in _sprites.Where(s => s.Shown).OrderByDescending(s => s.DrawPrio >> 12).ThenBy(s => s.Registered))
            Write(s);
    }

    private void Write(Sprite s)
    {
        int cell = Cell(s);
        if ((uint)cell >= (uint)_bank.Blocks.Count) return;
        var b = _bank.Blocks[cell];
        var data = _bank.BlockData(cell);                                           // FUN_02045220
        int tx = s.X >> 3, ty = s.Y >> 3;
        for (int r = 0; r < b.Height; r++)
            for (int c = 0; c < b.Width; c++)
            {
                int mx = tx + c, my = ty + r;
                if ((uint)mx >= (uint)_map.Width || (uint)my >= (uint)_map.Height) continue;
                int i = r * b.Width + c;
                _map.Entries[my * _map.Width + mx] = (ushort)(b.FirstTile + (data is not null ? data[i] : i));   // FUN_02040B3C / FUN_02040E94
            }
    }
}
