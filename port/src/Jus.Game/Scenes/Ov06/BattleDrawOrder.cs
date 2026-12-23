using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The draw-relevant fields of an AL drawable (class jus_Class_02095a08, the base of the sprite drawables
/// jus_TagSPD2 / jus_TagSPD3 through 0x02095C74 / 0x02095D50) that the battle's draw order depends on.
///
/// <list type="bullet">
/// <item>DrawPrio (drawable +6 = value &gt;&gt; 4, read back by FUN_02011990 as +6 &lt;&lt; 4): every constructor
/// (0x0201456C, 0x02014604, 0x020146B8) passes 0x80000 to the base 0x0201CA1C and then sets
/// DAT_02093BC6 &lt;&lt; 12 through vfunc 0x10; DAT_02093BC6 is 0xC4 in the ROM and has no writer (its neighbours
/// 0x02093BC0…BC5 are the mosaic sizes written by 0x0203EE48 / 0x0203E29C), so a new drawable is at
/// <see cref="DefaultDrawPrio"/>. The copy constructor 0x0201476C (used by the clone vfunc 0x54, e.g.
/// jus_TagSPD3::vfunc_21 0x0204A24C) copies the source's DrawPrio, flags +0x10 and colour (FUN_02019D4C).</item>
/// <item>Alpha: the colour object at +0x14 (jus_Class_02094C34, ctor 0x02019490: +0x12 = 0xFF). Its vfunc 0x20
/// (FUN_02019A74) stores (int)(alpha · 255.0f) &gt;&gt; 12; FUN_0202534C / FUN_0202537C read it back as
/// a8 · 0x40000 / 0x3FC0 (= a8 · 4096 / 255, truncated).</item>
/// <item>The translucency flag +0x11 bit 2 and FUN_02015008 (called by FUN_020239DC, the widget vfunc 0xF8): when the
/// combined state (bit 2 | bit 1) changes, a drawable becoming translucent with DrawPrio in 0xC1000…0xC7000 moves
/// 0x8000 forward, one becoming opaque (bit 1 clear) with DrawPrio in 0xB9000…0xBF000 moves 0x8000 back. Bit 1 is
/// 0 after every constructor (+0x10 = 0x7E | n | n &lt;&lt; 7).</item>
/// </list>
/// </summary>
public static class BattleDrawable
{
    /// <summary>DAT_02093BC6 (0xC4) &lt;&lt; 12.</summary>
    public const int DefaultDrawPrio = 0xC4 << 12;
    /// <summary>The value CommonEffect_Init 0x0206C244 and the spawn FUN_0206C7FC give their widgets.</summary>
    public const int EffectDrawPrio = 0x80000;

    /// <summary>FUN_02019A74: the colour's stored alpha (0…255) for a 20.12 alpha.</summary>
    public static int Alpha8(int alphaFx) => (int)(alphaFx * 255.0f) >> 12;

    /// <summary>FUN_0202534C → FUN_0202537C: the 20.12 alpha of a stored alpha.</summary>
    public static int AlphaFx(int alpha8) => (alpha8 << 12 << 6) / 0x3FC0;

    /// <summary>jus_TagSPD3::vfunc_07 (ITCM 0x01FF804C): the polygon alpha (0…31) of a 3D cell, alpha · 31 &gt;&gt; 12;
    /// 0 = the cell is not drawn.</summary>
    public static int PolygonAlpha(int alpha8) => (int)((uint)(AlphaFx(alpha8) * 31) >> 12);

    /// <summary>jus_TagSPD2::vfunc_07 0x0203F5C8: the OAM priority bits of a 2D OBJ drawable, (FUN_02011990 value)
    /// &gt;&gt; 0x12 &amp; 3.</summary>
    public static int ObjPriority(int drawPrio)
    {
        int v = (drawPrio >> 4) << 4;
        return ((v + (int)((uint)(v >> 0xB) >> 0x14)) >> 0x12) & 3;
    }

    /// <summary>FUN_02015008(drawable, translucent) with bit 1 = 0: the new DrawPrio and flag.</summary>
    public static (int DrawPrio, bool Translucent) SetTranslucent(int drawPrio, bool flag, bool translucent)
    {
        if (flag == translucent) return (drawPrio, flag);
        if (translucent && drawPrio >= 0xC1000 && drawPrio <= 0xC7000) drawPrio -= 0x8000;
        else if (!translucent && drawPrio >= 0xB9000 && drawPrio <= 0xBF000) drawPrio += 0x8000;
        return (drawPrio, translucent);
    }
}

/// <summary>An offscreen 256×192 buffer; 0 = nothing drawn (every palette colour has alpha 0xFF, Bgr555).</summary>
public sealed class BattleLayerBuffer : IScreen
{
    public uint[] Data { get; } = new uint[IScreen.Width * IScreen.Height];
    public Span<uint> Pixels => Data;
    public int Brightness { get; set; }
    public void Clear(uint bgra) => Array.Fill(Data, bgra);
    public void DrawText(int x, int y, string text, uint bgra = 0xFFFFFFFF) { }
}

/// <summary>
/// The battle's top screen as the main 2D engine composes it, done natively per pixel.
///
/// <para>Layers (main engine, top LCD): BG0 = the 3D layer (display 0x0203B404: the effects, HUD window / markers,
/// shots, items, gimmicks — every battle widget created with FUN_0203B404 current), priority 1 (Battle_Add 0x0214CD20:
/// FUN_0203B414(0) vfunc 0x10 with 0x1000 → jus_HwBgLayerMain::vfunc_04 0x0203E164 → FUN_0203E1F4, BG0CNT bits 0–1;
/// nothing else sets it); BG1–BG3 = the stage layers with the stage record's +6 priority (BattleMapBG_Create
/// 0x02083FCC → FUN_02084EEC, 2 or 3 in every stage); OBJ = the characters' 2D sprites (display 0x0203B3E4, passed by
/// Battle_CharaCreate to CharaData_Create; jus_TagSPD2), priority = DrawPrio &gt;&gt; 18 (0x0203F5C8), the CharaData
/// SP01 DrawPrio being the entry's +0x14 &lt;&lt; 12 (FUN_0215F578): 0xA2 battle koma, 0xA1 support koma
/// (FUN_0215F3E0) → OBJ priority 2.</para>
///
/// <para>Per pixel (the 2D engine's rule): the front-most of the non-transparent layers by (priority, OBJ before BG0
/// before BG1 … BG3), the backdrop last; the OBJ pixel is the front-most OBJ in OAM order, carrying its own priority.
/// Within OBJ and within the 3D layer the drawables are in draw-list order (<see cref="Stage.DrawOrder"/>: higher
/// DrawPrio &gt;&gt; 4 further back, equal keys newest in front; the OBJ writer fills OAM top down, the 3D writer steps
/// the depth counter +0x4BC along the walk).</para>
///
/// <para>3D translucency: a cell's polygon alpha a (1…30, <see cref="BattleDrawable.PolygonAlpha"/>) blends with what
/// the 3D layer already holds as (src·(a+1) + dst·(31−a)) / 32, and the 3D layer's pixel blends the same way with
/// the 2D pixel below it (display mode 1 with BG0 the first target: FUN_0214DA28(display, 1, 0x3E) at the fade-in
/// end, FUN_0214D9C8; 3D pixels blend with their own alpha, not EVA/EVB — the same as Title's glows). These are the
/// DS hardware's blending rules, replaced natively; on a pixel where nothing was drawn below in the 3D layer the
/// cell's colour is written with its alpha.</para>
///
/// <para>Brightness (display mode 2, FUN_0206E468 / FUN_0214E330: +0x8E8 first-target mask): applied to the pixels
/// whose front-most layer is in the mask (bit n = BGn, 0x10 OBJ, 0x20 backdrop); a translucent 3D pixel takes the
/// alpha blend instead, as on the hardware.</para>
/// </summary>
public sealed class BattleTopCompositor
{
    private const int N = IScreen.Width * IScreen.Height;

    /// <summary>One stage BG layer: number 1…3, priority, and its draw call into a buffer.</summary>
    public readonly record struct BgLayer(int Number, int Priority, Action<IScreen> Draw,
        IReadOnlyList<(int Line, byte Priority)>? PriorityLines = null);

    /// <summary>A drawable of the OBJ list or the 3D list, already in draw order (back to front). For 3D entries
    /// <paramref name="Alpha8"/> is the drawable's stored alpha (255 = opaque). <paramref name="Group"/> is the owning
    /// widget's update group (+0x3C, without bit 31) that the draw walk 0x02031EAC tests against the display's +0x4C;
    /// null = not traced (always drawn).</summary>
    public readonly record struct Drawable(int DrawPrio, int Alpha8, Action<IScreen> Draw, uint? Group = null);

    // working buffers, rebuilt by every Compose
    [Net.SharedInSnapshots] private readonly BattleLayerBuffer[] _bg = [new(), new(), new(), new()];
    [Net.SharedInSnapshots] private readonly BattleLayerBuffer _obj = new(), _g3 = new(), _scratch = new();
    [Net.SharedInSnapshots] private readonly byte[] _objPrio = new byte[N], _g3Alpha = new byte[N];

    /// <summary>The BG0 (3D layer) priority: Battle_Add 0x0214CD20.</summary>
    public int Bg0Priority { get; set; } = 1;

    public void Compose(IScreen top, uint backdrop, IReadOnlyList<BgLayer> layers, IEnumerable<Drawable> objs,
        IEnumerable<Drawable> gfx, BattleDisplay display)
    {
        var scanlinePriority = new int[4, IScreen.Height];
        var bgOn = new bool[4];
        for (int i = 1; i < 4; i++) _bg[i].Clear(0);
        foreach (var l in layers)
        {
            if (l.Number is < 1 or > 3) continue;
            bgOn[l.Number] = true;
            int next = 0;
            int priority = l.Priority;
            var changes = l.PriorityLines;
            for (int y = 0; y < IScreen.Height; y++)
            {
                while (changes is not null && next < changes.Count && changes[next].Line <= y)
                    priority = changes[next++].Priority;
                scanlinePriority[l.Number, y] = priority & 3;
            }
            l.Draw(_bg[l.Number]);
        }

        _obj.Clear(0);
        foreach (var o in objs)
        {
            _scratch.Clear(0);
            o.Draw(_scratch);
            byte p = (byte)BattleDrawable.ObjPriority(o.DrawPrio);
            var s = _scratch.Data;
            for (int i = 0; i < N; i++)
                if (s[i] != 0) { _obj.Data[i] = s[i]; _objPrio[i] = p; }
        }

        _g3.Clear(0);
        Array.Clear(_g3Alpha);
        foreach (var g in gfx)
        {
            int a = BattleDrawable.PolygonAlpha(g.Alpha8);
            if (a == 0) continue;                                             // ITCM 0x01FF804C: alpha 0 → not drawn
            _scratch.Clear(0);
            g.Draw(_scratch);
            var s = _scratch.Data;
            var d = _g3.Data;
            for (int i = 0; i < N; i++)
            {
                if (s[i] == 0) continue;
                if (a >= 31) { d[i] = s[i]; _g3Alpha[i] = 31; }
                else if (_g3Alpha[i] == 0) { d[i] = s[i]; _g3Alpha[i] = (byte)a; }
                else { d[i] = Blend(s[i], d[i], a); _g3Alpha[i] = (byte)Math.Max(a, (int)_g3Alpha[i]); }
            }
        }

        var px = top.Pixels;
        bool bright = display.Mode == 2 && display.Level != 0;
        for (int i = 0; i < N; i++)
        {
            // candidates: (key, colour, layer bit); key = priority * 8 + rank (OBJ 0, BGn n + 1), backdrop last
            int k1 = int.MaxValue, k2 = int.MaxValue, l1 = 0x20, l2 = 0x20;
            uint c1 = backdrop, c2 = backdrop;
            void Offer(int key, uint c, int bit)
            {
                if (key < k1) { k2 = k1; c2 = c1; l2 = l1; k1 = key; c1 = c; l1 = bit; }
                else if (key < k2) { k2 = key; c2 = c; l2 = bit; }
            }
            if (_obj.Data[i] != 0) Offer(_objPrio[i] * 8, _obj.Data[i], 0x10);
            if (_g3Alpha[i] != 0) Offer(Bg0Priority * 8 + 1, _g3.Data[i], 1);
            for (int b = 1; b < 4; b++)
                if (bgOn[b] && _bg[b].Data[i] != 0) Offer(scanlinePriority[b, i / IScreen.Width] * 8 + b + 1, _bg[b].Data[i], 1 << b);
            uint c = c1;
            if (l1 == 1 && _g3Alpha[i] < 31) c = Blend(c1, c2, _g3Alpha[i]);
            else if (bright && (display.FirstMask & l1) != 0) c = Brightness.Apply(c, display.Level);
            px[i] = c;
        }
    }

    /// <summary>(src·(a+1) + dst·(31−a)) / 32 per channel.</summary>
    public static uint Blend(uint src, uint dst, int a)
    {
        uint Ch(int sh) => (uint)((((src >> sh) & 0xFF) * (a + 1) + ((dst >> sh) & 0xFF) * (31 - a)) >> 5);
        return 0xFF000000 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }
}
