using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// One 2D engine screen of the result scenes composed natively per pixel (the DS hardware's layer rule, replaced the
/// same way as the battle's <see cref="Ov06.BattleTopCompositor"/>): BG0 = the 3D layer (widgets on display 0x0203B404,
/// opaque), BG1–BG3 = tile maps, OBJ = widgets on display 0x0203B3E4 with priority DrawPrio &gt;&gt; 18
/// (<see cref="Ov06.BattleDrawable.ObjPriority"/>, jus_TagSPD2::vfunc_07 0x0203F5C8). Per pixel the front-most
/// non-transparent layer by (priority, OBJ before BG0 before BG1 … BG3) wins.
/// <para>Colour effect mode 1 (display +0x8F0 = 1, alpha blend FUN_02066048 with EVA = +0x8C0 and EVB = +0x8C4): when the
/// front-most layer is in the first-target mask (+0x8E8; bit n = BGn, 0x10 OBJ, 0x20 backdrop) and the layer right below
/// it is in the second-target mask (+0x8EC), the colour is min(31, (a·EVA + b·EVB) / 16) per 5-bit channel.</para>
/// <para>The backdrop is black: the scenes draw the back-most layer opaque, which shows
/// <see cref="Assets.TileBackground.Backdrop"/> where its colour is 0.</para>
/// </summary>
public sealed class ResultScreenCompositor
{
    /// <summary>A tile layer: BG number 1–3, priority, and its draw into a cleared buffer (0 = transparent).</summary>
    public readonly record struct Bg(int Number, int Priority, Action<IScreen> Draw);

    /// <summary>The display's colour effect fields (+0x8E8, +0x8EC, +0x8F0, +0x8C0, +0x8C4).</summary>
    public readonly record struct Blend(int FirstMask, int SecondMask, int Mode, int Eva, int Evb);

    private readonly DsSurface[] _bg = [new(), new(), new(), new()];
    private readonly DsSurface _obj = new(), _g3 = new(), _scratch = new();

    /// <param name="bg0Priority">FUN_0203B414(0) vfunc 0x10 (the 3D layer's BG0 priority).</param>
    /// <param name="objLayer">The <see cref="Widget.Layer"/> of the OBJ widgets; <paramref name="g3Layer"/> the 3D ones.</param>
    /// <param name="effects">Effects of characters on the 3D display (<see cref="Ov06.CharaDisplay"/>), in one draw list with the
    /// 3D widgets.</param>
    public void Compose(IScreen target, int bg0Priority, IReadOnlyList<Bg> bgs, Stage stage, int objLayer, int g3Layer, Blend blend,
        Ov06.CharaDisplay? effects = null)
    {
        var stack = new LayerStack
        {
            Obj = _obj, G3 = _g3, G3Priority = bg0Priority & 3,
            Mode = blend.Mode == 1 ? 1 : 0, First = blend.FirstMask, Second = blend.SecondMask, Eva = blend.Eva, Evb = blend.Evb,
        };
        foreach (var l in bgs)
        {
            if (l.Number is < 1 or > 3) continue;
            (stack.Bg[l.Number] = _bg[l.Number]).Clear(0);
            stack.Priority.AsSpan(l.Number * IScreen.Height, IScreen.Height).Fill((byte)(l.Priority & 3));
            l.Draw(_bg[l.Number]);
        }
        Ov06.BattleTopCompositor.DrawObjs(_obj, _scratch, stage.DrawOrder(objLayer).Where(w => w.WorldVisible)
            .Select(w => new Ov06.BattleTopCompositor.Drawable(w.DrawPrio, 0xFF, w.Draw)));
        var g3 = stage.DrawOrder(g3Layer).Where(w => w.WorldVisible)
            .Select(w => (Order: w, Drawable: new Ov06.BattleTopCompositor.Drawable(w.DrawPrio, 0xFF, w.Draw)));
        if (effects is not null) g3 = g3.Concat(effects.Drawables());
        Ov06.BattleTopCompositor.Draw3D(_g3, _scratch, g3.OrderByDescending(x => x.Drawable.DrawPrio >> 4).ThenBy(x => x.Order.Sequence)
            .Select(x => x.Drawable));                                                                  // Stage.DrawOrder's rule
        Gfx.Compose(target, stack);
    }
}
