using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>Draws the three stage BG layers BattleMapBG_Create 0x02083FCC makes, with their animations
/// (<see cref="BattleMapLayerAnims"/>): the battle's and the StageView preview's (ov12 0x021C3BA8).</summary>
public sealed class BattleStageLayerView
{
    /// <summary>Each layer's cell bank (0x400100 + i), which kind 5 takes its cells from.</summary>
    public DstxBank?[] Banks { get; } = new DstxBank?[3];
    /// <summary>The 64 × 64 BG map each stage layer shows (FUN_0203C5AC), per layer, with the map it streams.</summary>
    private readonly (TileBackground Bg, BattleStageRing Ring)?[] _rings = new (TileBackground, BattleStageRing)?[3];

    /// <summary>The cell bank <paramref name="id"/>, or null.</summary>
    public static DstxBank? Bank(ResourceManager resources, int id)
    {
        try { return new DstxBank(resources.Read(id, (byte)'@')); }
        catch (FileNotFoundException) { return null; }
    }

    /// <summary>The scanline origins built by FUN_0204760C, and the animated SPDB blocks of FUN_020854C4.</summary>
    public void Draw(IScreen screen, TileBackground bg, int index, int x, int y,
        IReadOnlyList<BattleMapLayerAnims.Anim>? animations, bool sharedView = false, int clipLeft = 0, int clipRight = IScreen.Width)
    {
        var replaced = new Dictionary<int, ushort>();
        if (animations is not null && Banks[index] is { } bank)
            foreach (var anim in animations)
            {
                if (anim.Record.Kind != 5 || !anim.Visible || (uint)anim.Cell >= (uint)bank.Blocks.Count) continue;
                var block = bank.Blocks[anim.Cell];
                var data = bank.BlockData(anim.Cell);
                int first = block.FirstTile + ((bank.Texture?.FirstPalette ?? 0) << 12);    // jus_TagSPDB::vfunc_07 0x02040250: +0x60
                int tx = anim.Record.S16(4) >> 3, ty = anim.Record.S16(6) >> 3;
                for (int r = 0; r < block.Height; r++)
                    for (int c = 0; c < block.Width; c++)
                    {
                        int mx = tx + c, my = ty + r;
                        if ((uint)mx >= (uint)bg.Map.Width || (uint)my >= (uint)bg.Map.Height) continue;
                        int offset = my * bg.Map.Width + mx;
                        int i = r * block.Width + c;
                        replaced.TryAdd(offset, bg.Map.Entries[offset]);
                        bg.Map.Entries[offset] = (ushort)(first + (data is null ? i : data[i]));   // FUN_02040B3C / FUN_02040E94
                    }
            }

        if (_rings[index] is not { } sr || !ReferenceEquals(sr.Bg, bg))
            _rings[index] = sr = (bg, new BattleStageRing(bg.Map.Width, bg.Map.Height));
        var ring = sr.Ring;
        bool streamed = false;
        var splits = animations?.Where(a => a.Split is not null).Select(a => a.Split!).OrderBy(s => s.Line);
        int start = 0;
        int sx = x, sy = y;
        try
        {
            if (splits is not null)
                foreach (var split in splits)
                {
                    int line = y + split.Line;
                    if (line >= IScreen.Height) break;
                    if (line >= (sharedView ? 1 : 2))
                    {
                        DrawBand(line);
                        start = line;
                    }
                    sx = x - (split.X >> 12);
                    sy = y + split.Line - (split.Y >> 12);
                }
            DrawBand(IScreen.Height);
        }
        finally
        {
            foreach (var (offset, entry) in replaced) bg.Map.Entries[offset] = entry;
        }

        // every band samples the same ring (area overflow on: BattleMapBG_Create vfunc 0x94(1))
        // the streamer runs on the layer's scroll +0x8E8 / +0x8EC (BGxHOFS / VOFS = -placement), which is the first
        // band's: FUN_0204760C hands the split with the highest start line below 2 to FUN_0203D658 (+0x918 → +0x8E8);
        // splits from line 2 on only reprogram the scroll by HBlank (FUN_020424EC / FUN_020425EC)
        void DrawBand(int end)
        {
            // FUN_0203C5AC streams one DS viewport at a time. With a wider camera, using
            // that same 64x64 ring for successive tiles replays stale columns at map edges.
            // Read the source map while the animated replacements are still installed.
            if (sharedView)
            {
                if (index == 0)
                {
                    if (clipRight > clipLeft) bg.DrawAt(screen, sx, sy, start, end, clipLeft, clipRight);
                }
                else if (bg.Visible)
                    Gfx.Tiles(screen, bg.Layer(bg.Map.Entries, bg.Map.Width, bg.Map.Height) with
                    {
                        RefX = -sx << 8, RefY = -sy << 8, Wrap = true, Top = start, Bottom = end
                    });
                return;
            }
            if (!streamed) { ring.Update(-sx, -sy); streamed = true; }
            ring.Draw(screen, bg, -sx, -sy, start, end);
        }
    }
}
