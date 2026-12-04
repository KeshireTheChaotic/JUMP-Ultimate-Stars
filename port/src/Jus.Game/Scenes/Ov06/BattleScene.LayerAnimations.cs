using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

public sealed partial class BattleScene
{
    private BattleMapLayerAnims? _layerAnims;
    private readonly DstxBank?[] _layerBanks = new DstxBank?[3];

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

        var splits = animations?.Where(a => a.Split is not null).Select(a => a.Split!).OrderBy(s => s.Line);
        int start = 0;
        int sx = x, sy = y;
        bool wrap = false;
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
                    wrap = true;
                }
            DrawBand(IScreen.Height);
        }
        finally
        {
            foreach (var (offset, entry) in replaced) bg.Map.Entries[offset] = entry;
        }

        void DrawBand(int end)
        {
            if (wrap) bg.DrawWrappedAt(screen, sx, sy, start, end);
            else bg.DrawAt(screen, sx, sy, start, end);
        }
    }
}
