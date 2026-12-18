namespace Jus.Game.Scenes.Ov06;

/// <summary>The fighter's effects: FUN_0215F6E4(chara, id, flag) on the scene's <see cref="BattleEffects"/>.</summary>
public sealed partial class BattleFighterLink
{
    /// <summary>The scene's CommonEffect system (null in tests without effects).</summary>
    public BattleEffects? Effects { get; set; }

    /// <summary>The character's position in world px: the move object's +0xC / +0x10 &gt;&gt; 8 (FUN_0215F6E4 flag 0); the
    /// character node it re-parents to with flag 1 gets the same position from FUN_0208317C.</summary>
    private (int X, int Y) CharaPosition() => (_f.X >> 8, _f.Y >> 8);

    /// <summary>FUN_0215F6E4(chara, id, attached ? 1 : 0).</summary>
    public BattleEffect? SpawnEffect(uint id, bool attached) => Effects?.SpawnOnChara(id, CharaPosition, attached);

    /// <summary>FUN_02159B8C(chara, id): the chara +0xAC widget (made by FUN_021586D0, parented to the chara +0x1BC node,
    /// hidden) plays motion id (FUN_02023894 + vfunc 0x6C), is shown, and its task FUN_02159BEC copies the character
    /// node's position into it each frame and hides it when the motion has ended (vfunc 0x68). The KO down state uses
    /// it with 0x21000F. Modelled as an effect that follows the character and is hidden at its motion end.</summary>
    public BattleEffect? PlayCharaWidget(uint id)
    {
        _charaWidget?.Remove();
        var e = Effects?.Spawn(id, 0, 0);
        if (e is null) return null;
        e.EndAction = 0;                                                         // +0xAC is never destroyed, only hidden
        e.Group = 1u << Player;                                                  // FUN_021586D0: vfunc 0x94(1 << player)
        e.Parent = CharaPosition;
        e.Task = static w => { if (w.Ended) w.Visible = false; };                // FUN_02159BEC
        _charaWidget = e;
        return e;
    }
    private BattleEffect? _charaWidget;
}
