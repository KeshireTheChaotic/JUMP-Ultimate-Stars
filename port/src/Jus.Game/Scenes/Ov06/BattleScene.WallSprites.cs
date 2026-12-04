using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The wall sprites (<see cref="BattleMapWallSprites"/>, FUN_02167E10) wired into the battle: made after the walls
/// (BattleMapInitWall 0x021671E8) from the stage's DSTX 0x400100 and the BG1 map; their blocks are written into the BG1
/// map before each top-screen draw (BattleScene.Draw.cs).
/// </summary>
public sealed partial class BattleScene
{
    private BattleMapWallSprites? _wallSprites;

    /// <summary>The wall sprites (null without walls or without a BG1 layer).</summary>
    public BattleMapWallSprites? WallSprites => _wallSprites;

    private void InitWallSprites(ResourceManager res)
    {
        if (_stage?.Walls is not { } walls) return;
        var bg1 = _layers.FirstOrDefault(l => l.Index == 1);                        // BG work +0xC (FUN_02084F10 on layer 1)
        if (bg1.Bg is null) return;                                                 // bin layer 0 +9 = 0: no BG1 map node
        try
        {
            var bank = new DstxBank(res.Read(0x400100, (byte)'@'));
            _wallSprites = new BattleMapWallSprites(walls, _stage, bank, bg1.Bg.Map, bg1.X, bg1.Y);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException)
        {
            _game.Platform.Log($"Battle: wall sprites not made ({e.Message})");
        }
    }
}
