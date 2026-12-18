using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

public sealed partial class BattleScene
{
    private BattleMapLayerAnims? _layerAnims;
    private readonly DstxBank?[] _layerBanks = new DstxBank?[3];
    /// <summary>The 64 × 64 BG map each stage layer shows (FUN_0203C5AC), per layer, with the map it streams.</summary>
    private readonly (TileBackground Bg, BattleStageRing Ring)?[] _stageRings = new (TileBackground, BattleStageRing)?[3];

    private static DstxBank? LayerBank(ResourceManager resources, int id)
    {
        try { return new DstxBank(resources.Read(id, (byte)'@')); }
        catch (FileNotFoundException) { return null; }
    }

    private void UpdateLayerAnimations()
    {
        int rank = _flow?.Rules.Rank.ElementAtOrDefault(_setup.LocalPlayer) ?? 0;   // Battle work +0x4C, FUN_020854C4
        _layerAnims?.Update(_camera.NodeAX, _camera.NodeAY, rank, _setup.PlayerCount);
    }

    /// <summary>The scanline origins built by FUN_0204760C, and the animated SPDB blocks of FUN_020854C4.</summary>
    private void DrawStageLayer(IScreen screen, TileBackground bg, int index, int x, int y,
        IReadOnlyList<BattleMapLayerAnims.Anim>? animations)
    {
        var replaced = new Dictionary<int, ushort>();
        if (animations is not null && _layerBanks[index] is { } bank)
            foreach (var anim in animations)
            {
                if (anim.Record.Kind != 5 || !anim.Visible || (uint)anim.Cell >= (uint)bank.Blocks.Count) continue;
                var block = bank.Blocks[anim.Cell];
                var data = bank.BlockData(anim.Cell);
                int tx = anim.Record.S16(4) >> 3, ty = anim.Record.S16(6) >> 3;
                for (int r = 0; r < block.Height; r++)
                    for (int c = 0; c < block.Width; c++)
                    {
                        int mx = tx + c, my = ty + r;
                        if ((uint)mx >= (uint)bg.Map.Width || (uint)my >= (uint)bg.Map.Height) continue;
                        int offset = my * bg.Map.Width + mx;
                        int i = r * block.Width + c;
                        replaced.TryAdd(offset, bg.Map.Entries[offset]);
                        bg.Map.Entries[offset] = (ushort)(block.FirstTile + (data is null ? i : data[i]));
                    }
            }

        if (_stageRings[index] is not { } sr || !ReferenceEquals(sr.Bg, bg))
            _stageRings[index] = sr = (bg, new BattleStageRing(bg.Map.Width, bg.Map.Height));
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
                    if (line >= 2)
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
            if (!streamed) { ring.Update(-sx, -sy); streamed = true; }
            ring.Draw(screen, bg, -sx, -sy, start, end);
        }
    }
}
