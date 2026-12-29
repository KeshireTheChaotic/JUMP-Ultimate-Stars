using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

public sealed partial class BattleScene
{
    private BattleMapLayerAnims? _layerAnims;
    private readonly BattleStageLayerView _layerView = new();

    private void UpdateLayerAnimations()
    {
        int rank = _flow?.Rules.Rank.ElementAtOrDefault(_setup.LocalPlayer) ?? 0;   // Battle work +0x4C, FUN_020854C4
        _layerAnims?.Update(_camera.NodeAX, _camera.NodeAY, rank, _setup.PlayerCount);
    }
}
