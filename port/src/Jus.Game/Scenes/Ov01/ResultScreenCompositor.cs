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
    private const int N = IScreen.Width * IScreen.Height;

    /// <summary>A tile layer: BG number 1–3, priority, and its draw into a cleared buffer (0 = transparent).</summary>
    public readonly record struct Bg(int Number, int Priority, Action<IScreen> Draw);

    /// <summary>The display's colour effect fields (+0x8E8, +0x8EC, +0x8F0, +0x8C0, +0x8C4).</summary>
    public readonly record struct Blend(int FirstMask, int SecondMask, int Mode, int Eva, int Evb);

    private readonly Ov06.BattleLayerBuffer[] _bg = [new(), new(), new(), new()];
    private readonly Ov06.BattleLayerBuffer _obj = new(), _g3 = new(), _scratch = new();
    private readonly byte[] _objPrio = new byte[N], _g3Alpha = new byte[N];

    /// <param name="bg0Priority">FUN_0203B414(0) vfunc 0x10 (the 3D layer's BG0 priority).</param>
    /// <param name="objLayer">The <see cref="Widget.Layer"/> of the OBJ widgets; <paramref name="g3Layer"/> the 3D ones.</param>
    /// <param name="effects">Effects of characters on the 3D display (<see cref="Ov06.CharaDisplay"/>), in one draw list with the
    /// 3D widgets.</param>
    public void Compose(IScreen target, int bg0Priority, IReadOnlyList<Bg> bgs, Stage stage, int objLayer, int g3Layer, Blend blend,
        Ov06.CharaDisplay? effects = null)
    {
        var bgPrio = new int[4];
        var bgOn = new bool[4];
        bgPrio[0] = bg0Priority & 3;
        bgOn[0] = true;
        foreach (var l in bgs)
        {
            if (l.Number is < 1 or > 3) continue;
            _bg[l.Number].Clear(0);
            bgOn[l.Number] = true;
            bgPrio[l.Number] = l.Priority & 3;
            l.Draw(_bg[l.Number]);
        }

        _obj.Clear(0);
        foreach (var w in stage.DrawOrder(objLayer))
        {
            if (!w.WorldVisible) continue;
            _scratch.Clear(0);
            w.Draw(_scratch);
            byte p = (byte)Ov06.BattleDrawable.ObjPriority(w.DrawPrio);
            var s = _scratch.Data;
            for (int i = 0; i < N; i++)
                if (s[i] != 0) { _obj.Data[i] = s[i]; _objPrio[i] = p; }
        }

        _g3.Clear(0);
        Array.Clear(_g3Alpha);
        var g3 = stage.DrawOrder(g3Layer).Where(w => w.WorldVisible)
            .Select(w => (Order: w, Drawable: new Ov06.BattleTopCompositor.Drawable(w.DrawPrio, 0xFF, w.Draw)));
        if (effects is not null) g3 = g3.Concat(effects.Drawables());
        foreach (var (_, g) in g3.OrderByDescending(x => x.Drawable.DrawPrio >> 4).ThenBy(x => x.Order.Sequence))   // Stage.DrawOrder's rule
        {
            int a = Ov06.BattleDrawable.PolygonAlpha(g.Alpha8);
            if (a == 0) continue;
            _scratch.Clear(0);
            g.Draw(_scratch);
            var s = _scratch.Data;
            for (int i = 0; i < N; i++)
            {
                if (s[i] == 0) continue;
                bool over = a < 31 && _g3Alpha[i] != 0;
                _g3.Data[i] = over ? Ov06.BattleTopCompositor.Blend(s[i], _g3.Data[i], a) : s[i];
                _g3Alpha[i] = (byte)(over ? Math.Max(a, (int)_g3Alpha[i]) : a);
            }
        }

        var px = target.Pixels;
        for (int i = 0; i < N; i++)
        {
            int k1 = int.MaxValue, k2 = int.MaxValue, l1 = 0x20, l2 = 0x20;
            uint c1 = 0xFF000000, c2 = 0xFF000000;
            void Offer(int key, uint c, int bit)
            {
                if (key < k1) { k2 = k1; c2 = c1; l2 = l1; k1 = key; c1 = c; l1 = bit; }
                else if (key < k2) { k2 = key; c2 = c; l2 = bit; }
            }
            if (_obj.Data[i] != 0) Offer(_objPrio[i] * 8, _obj.Data[i], 0x10);
            if (_g3Alpha[i] != 0) Offer(bgPrio[0] * 8 + 1, _g3.Data[i], 1);
            for (int b = 1; b < 4; b++)
                if (bgOn[b] && _bg[b].Data[i] != 0) Offer(bgPrio[b] * 8 + b + 1, _bg[b].Data[i], 1 << b);
            uint c = c1;
            if (l1 == 1 && _g3Alpha[i] < 31) c = Ov06.BattleTopCompositor.Blend(c1, c2, _g3Alpha[i]);
            else if (blend.Mode == 1 && (blend.FirstMask & l1) != 0 && (blend.SecondMask & l2) != 0)
                c = AlphaBlend(c1, c2, blend.Eva, blend.Evb);
            px[i] = c;
        }
    }

    /// <summary>The 2D engine's alpha blend on 5-bit channels: min(31, (a·EVA + b·EVB) &gt;&gt; 4).</summary>
    public static uint AlphaBlend(uint a, uint b, int eva, int evb)
    {
        uint Ch(int sh)
        {
            int x = (int)((a >> sh) & 0xFF) >> 3, y = (int)((b >> sh) & 0xFF) >> 3;
            int v = Math.Min(31, (x * eva + y * evb) >> 4);
            return (uint)(v << 3 | v >> 2);
        }
        return 0xFF000000 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }
}
