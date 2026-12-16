using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>The battle's draw order and translucency (BattleDrawOrder.cs, BattleScene.Draw.cs, the GN Alpha track).</summary>
public sealed class BattleDrawOrderTests
{
    private static IAssetSource Assets => RomAssetsForTests.Instance;
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.Parse(Assets.Read(JusTables.FileName)));

    [Fact]
    public void DrawableFieldsFollowTheEngine()
    {
        Assert.Equal(0xC4000, BattleDrawable.DefaultDrawPrio);                    // DAT_02093BC6
        Assert.Equal(255, BattleDrawable.Alpha8(0x1000));                         // FUN_02019A74
        Assert.Equal(127, BattleDrawable.Alpha8(0x800));
        Assert.Equal(0x1000, BattleDrawable.AlphaFx(255));                        // FUN_0202534C
        Assert.Equal(2039, BattleDrawable.AlphaFx(127));
        Assert.Equal(31, BattleDrawable.PolygonAlpha(255));                       // ITCM 0x01FF804C
        Assert.Equal(15, BattleDrawable.PolygonAlpha(127));
        Assert.Equal(0, BattleDrawable.PolygonAlpha(0));
        Assert.Equal(2, BattleDrawable.ObjPriority(0xA2000));                     // 0x0203F5C8: battle koma
        Assert.Equal(3, BattleDrawable.ObjPriority(0xC4000));
        // FUN_02015008: 0xC1000…0xC7000 moves forward when translucent, 0xB9000…0xBF000 back when opaque again
        Assert.Equal((0xBC000, true), BattleDrawable.SetTranslucent(0xC4000, false, true));
        Assert.Equal((0xC4000, false), BattleDrawable.SetTranslucent(0xBC000, true, false));
        Assert.Equal((0x80000, true), BattleDrawable.SetTranslucent(0x80000, false, true));
        Assert.Equal((0xBC000, true), BattleDrawable.SetTranslucent(0xBC000, true, true));   // no change of state
    }

    private const uint Red = 0xFFFF0000, Green = 0xFF00FF00, Blue = 0xFF0000FF, Back = 0xFF101010;

    private static Action<IScreen> Fill(uint c, int x0, int x1) => s =>
    {
        for (int y = 0; y < IScreen.Height; y++)
            for (int x = x0; x < x1; x++) s.Pixels[y * IScreen.Width + x] = c;
    };

    [Fact]
    public void LayersComposeByPriorityAnd3DBlendsWithItsAlpha()
    {
        var c = new BattleTopCompositor();
        var top = new BattleLayerBuffer();
        var display = new BattleDisplay();
        display.SetAlphaBlend(1, 0x3E);
        // BG3 prio 3 everywhere, BG1 prio 2 on x 0..9; a character (OBJ prio 2) on x 0..19; 3D: opaque blue on x 30..39,
        // half-transparent blue on x 10..19 and 40..49
        var layers = new List<BattleTopCompositor.BgLayer> { new(3, 3, Fill(Red, 0, 256)), new(1, 2, Fill(Back, 0, 10)) };
        var objs = new[] { new BattleTopCompositor.Drawable(0xA2000, 0xFF, Fill(Green, 0, 20)) };
        var gfx = new[]
        {
            new BattleTopCompositor.Drawable(0x80000, 0xFF, Fill(Blue, 30, 40)),
            new BattleTopCompositor.Drawable(0x80000, 127, s => { Fill(Blue, 10, 20)(s); Fill(Blue, 40, 50)(s); }),
        };
        c.Compose(top, 0xFF000000, layers, objs, gfx, display);
        uint At(int x) => top.Data[50 * IScreen.Width + x];
        Assert.Equal(Green, At(5));                                               // OBJ prio 2 in front of BG1 prio 2
        Assert.Equal(Red, At(25));                                                // BG3
        Assert.Equal(Blue, At(35));                                               // BG0 prio 1 in front
        Assert.Equal(BattleTopCompositor.Blend(Blue, Red, 15), At(45));           // 3D alpha 15 over BG3
        // BG0 prio 1 is in front of the OBJ: the translucent cell over the character blends with it
        c.Compose(top, 0xFF000000, layers, objs, [gfx[1]], display);
        Assert.Equal(BattleTopCompositor.Blend(Blue, Green, 15), At(15));
    }

    [Fact]
    public void BrightnessMaskSelectsLayers()
    {
        var c = new BattleTopCompositor();
        var top = new BattleLayerBuffer();
        var display = new BattleDisplay();
        display.SetBrightnessBlend(0xE, -0x10);                                   // FUN_0214E35C(−0x10): BG1–BG3 to black
        var layers = new List<BattleTopCompositor.BgLayer> { new(2, 3, Fill(Red, 0, 256)) };
        var objs = new[] { new BattleTopCompositor.Drawable(0xA2000, 0xFF, Fill(Green, 0, 10)) };
        c.Compose(top, 0xFF000000, layers, objs, [], display);
        Assert.Equal(Green, top.Data[5]);                                         // OBJ (0x10) not in the mask
        Assert.Equal(0xFF000000, top.Data[20]);                                   // BG2 fully darkened
    }

    [Fact]
    public void GeneratorNodesStartAtTheDrawableDefaultAndTheirAlphaTrackFadesLinkedEffects()
    {
        var res = new ResourceManager(Assets);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/hk_b_01.aar");
        var set = new AlmtMotionSet(res.Read(0x80100, (byte)'A'));
        var gen = new BattleGenerators(set, new AlodFile(res.Read(0x80100, (byte)'C')));
        var gn = gen.Nodes.First(n => n.Name == "GN01");
        Assert.Equal(0xC4000, gn.DrawPrio);                                       // factory FUN_02024A30 → 0x02014604
        var effects = new BattleEffects(res, Tables.Value);
        var e = Assert.IsType<BattleEffect>(effects.Spawn(0x230000, 0, 0));
        Assert.Equal(0x80000, e.DrawPrio);                                        // FUN_0206C7FC
        gn.Links.Add(e);
        // motion 0x80131: GN01 has a keyed Alpha track (step evaluator)
        var seen = new HashSet<int>();
        int len = set.Get(0x80131).Length;
        for (int f = 0; f <= len; f++)
        {
            gen.Evaluate(0x80131, 1, f, (_, _) => { });
            seen.Add(gn.Alpha8);
            Assert.Equal(gn.Alpha8, e.Alpha8);                                    // FUN_020239DC reaches the links
        }
        Assert.True(seen.Count > 1);
        Assert.Contains(seen, a => a < 0xFF);
    }

    [Fact]
    public void AnEffectsAlphaNudgesItsDrawPrioAndReinsertsIt()
    {
        var res = new ResourceManager(Assets);
        var effects = new BattleEffects(res, Tables.Value);
        var a = Assert.IsType<BattleEffect>(effects.Spawn(0x230000, 0, 0));
        var b = Assert.IsType<BattleEffect>(effects.Spawn(0x230000, 0, 0));
        a.DrawPrio = 0xC4000;
        b.DrawPrio = 0xBC000;
        a.SetAlpha(0x800);                                                        // translucent: 0xC4000 → 0xBC000
        Assert.Equal(0xBC000, a.DrawPrio);
        Assert.Equal(127, a.Alpha8);
        Assert.True(a.DrawSequence > b.DrawSequence);                        // re-inserted last: in front among equals
    }
}
