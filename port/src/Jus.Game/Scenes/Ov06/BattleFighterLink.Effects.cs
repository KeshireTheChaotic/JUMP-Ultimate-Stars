namespace Jus.Game.Scenes.Ov06;

/// <summary>The fighter's effects: FUN_0215F6E4(chara, id, flag) on the scene's <see cref="BattleEffects"/>.</summary>
public sealed partial class BattleFighterLink
{
    /// <summary>The scene's CommonEffect system (null in tests without effects).</summary>
    public BattleEffects? Effects { get; set; }

    /// <summary>FUN_0215F6E4(chara, id, attached ? 1 : 0).</summary>
    public BattleEffect? SpawnEffect(uint id, bool attached) => Effects?.SpawnOnChara(id, _f.Move, attached);

    /// <summary>FUN_02159B8C(chara, id): the chara +0xAC widget (made by FUN_021586D0, parented to the chara +0x1BC node (the
    /// camera node), hidden) plays motion id (FUN_02023894 + vfunc 0x6C), is shown where it is, and gets the task FUN_02159BEC
    /// (<see cref="CharaWidgetTask"/>). The KO down state uses it with 0x21000F. Modelled as an effect that is only hidden at
    /// its motion end.</summary>
    public BattleEffect? PlayCharaWidget(uint id)
    {
        var before = _charaWidget;
        before?.Remove();
        var e = Effects?.Spawn(id, _widgetX, _widgetY);
        if (e is null) return null;
        if (before is not null) e.Continue(before);                              // vfunc 0xD8(1) on a shown widget changes nothing
        e.EndAction = 0;                                                         // +0xAC is never destroyed, only hidden
        e.Group = 1u << Player;                                                  // FUN_021586D0: vfunc 0x94(1 << player)
        _charaWidget = e;
        return e;
    }
    private BattleEffect? _charaWidget;
    private int _widgetX, _widgetY;

    /// <summary>The +0xAC widget's task (a sprite node's default priority 0x80000, group 1 &lt;&lt; player), so with the position the
    /// character was shown at in the frame before. Until the widget plays for the first time it is FUN_02159A60, which gives it
    /// only a y (0x40 above the character; the x goes to the status icon +0x84). After that it is FUN_02159BEC: the character
    /// node's position, and hidden when the motion has ended (vfunc 0x68).</summary>
    public void CharaWidgetTask()
    {
        int y = _f.Move.ShownY >> 8;
        if (_charaWidget is not { } e) { _widgetY = y - 0x40; return; }
        e.X = _widgetX = _f.Move.ShownX >> 8;
        e.Y = _widgetY = y;
        if (e.Ended) e.Visible = false;
    }
}
