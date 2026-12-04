namespace Jus.Game.Engine;

/// <summary>
/// CommonHSV.cpp: a palette's colours kept as integer HSV so that brightness and saturation can be scaled.
/// <list type="bullet">
/// <item>Create: <c>CommonHSV::CommonHSV_Create</c> (main 0x0206D054, work 0x60 bytes).</item>
/// <item>Apply: <c>FUN_0206D4A0</c>, kind 0 of the dispatch table 0x0209E290 that <c>FUN_0206D484</c> calls with
/// work +0x5C. +0x5C is cleared by the create, so kind 0 is the only kind the battle deck uses.</item>
/// </list>
/// <para>Create:</para>
/// <list type="bullet">
/// <item>palettes = min(<c>maxPalettes</c>, palette +8 &gt;&gt; 4), at most 8;</item>
/// <item>for each 16-colour palette p, the 15 colours from index 1 + 16p are copied (0x1E bytes). When the
/// copy's colour 4 (DAT_020AFC82) is 0, only 3 colours are kept, otherwise all 15;</item>
/// <item>each kept colour (r, g, b 5-bit) becomes V = max, S = (max − min)·255 / max (0 when max = 0) and H in
/// degrees. H is computed with the per-channel quotients c' = c·60 / (max − min) (unsigned divide FUN_0200D338):
/// r max → g' − b'; g max → b' − r' + 120; else r' − g' + 240; +360 when negative; H = 0 when S = 0;</item>
/// <item>F = (H·6) mod 360 (FUN_0200D12C remainder).</item>
/// </list>
/// <para>Apply, with v = work +0x4C and s = work +0x50, both percent:</para>
/// <list type="bullet">
/// <item>(100, 100) writes the kept original colours back;</item>
/// <item>otherwise V' = V·v/100 and S' = S·s/100. S' = 0 gives grey (V', V', V'). Else p = V'(255 − S')/255,
/// q = V'(255 − S'F/360)/255, t = V'(255 − S'(360 − F)/360)/255, and the sextant H/60 picks the colour through
/// table 0x0209E29C: 0 (V,t,p) 0x0206D6A4, 1 (q,V,p) 0x0206D6C8, 2 (p,V,t) 0x0206D6EC, 3 (p,q,V) 0x0206D710,
/// 4 (t,p,V) 0x0206D734, 5 (V,p,q) 0x0206D758;</item>
/// <item>the colours are written with FUN_02029C68(pal, colours, 1 + 16p, count).</item>
/// </list>
/// The original applies only when (v, s) changed since the last call (+0x54/+0x58). The resulting colours depend
/// only on (v, s), so <see cref="Apply"/> can run on any frame.
/// </summary>
public sealed class CommonHsv
{
    private readonly ushort[][] _original;
    private readonly (int H, int S, int V, int F)[][] _hsv;

    /// <summary>Work +0x48: the number of palettes handled.</summary>
    public int PaletteCount => _original.Length;

    /// <param name="palette555">The palette as it is when the original calls the create.</param>
    /// <param name="paletteSlots">Palette +8 &gt;&gt; 4: the number of 16-colour palettes.</param>
    /// <param name="maxPalettes">The create's second argument (the battle deck passes 8).</param>
    public CommonHsv(ReadOnlySpan<ushort> palette555, int paletteSlots, int maxPalettes)
    {
        int n = paletteSlots;
        if (maxPalettes < n) n = maxPalettes;
        else if (n > 8) n = 8;
        _original = new ushort[n][];
        _hsv = new (int, int, int, int)[n][];
        Span<ushort> copy = stackalloc ushort[15];
        for (int p = 0, src = 1; p < n; p++, src += 0x10)
        {
            copy.Clear();
            for (int i = 0; i < 15 && src + i < palette555.Length; i++) copy[i] = palette555[src + i];
            int count = copy[3] == 0 ? 3 : 15;
            _original[p] = copy[..count].ToArray();
            _hsv[p] = new (int, int, int, int)[count];
            for (int i = 0; i < count; i++) _hsv[p][i] = ToHsv(_original[p][i]);
        }
    }

    private static (int H, int S, int V, int F) ToHsv(ushort c)
    {
        int r = c & 0x1F, g = c >> 5 & 0x1F, b = c >> 10 & 0x1F;
        int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        int d = max - min;
        int s = max == 0 ? 0 : d * 0xFF / max;
        int h = 0;
        if (s != 0)
        {
            int rq = r * 0x3C / d, gq = g * 0x3C / d, bq = b * 0x3C / d;    // FUN_0200D338
            if (r == max) h = (short)((short)(max - bq) - (short)(max - gq));
            else if (g == max) h = (short)((short)(max - rq + 0x78) - (short)(max - bq));
            else h = (short)((short)(max - gq + 0xF0) - (short)(max - rq));
            if (h < 0) h += 0x168;
        }
        return (h, s, max, h * 6 % 0x168);
    }

    /// <summary>FUN_0206D4A0 for (+0x4C, +0x50) = (<paramref name="value"/>, <paramref name="saturation"/>): writes the
    /// handled colours of <paramref name="palette555"/>.</summary>
    public void Apply(Span<ushort> palette555, int value, int saturation)
    {
        for (int p = 0; p < _original.Length; p++)
        {
            int start = 1 + 0x10 * p;
            for (int i = 0; i < _original[p].Length; i++)
            {
                if (start + i >= palette555.Length) break;
                palette555[start + i] = value == 100 && saturation == 100 ? _original[p][i] : Convert(_hsv[p][i], value, saturation);
            }
        }
    }

    private static ushort Convert((int H, int S, int V, int F) c, int value, int saturation)
    {
        int v = c.V * value / 100, s = c.S * saturation / 100;            // FUN_0200D12C (signed, truncating)
        if (s == 0) return (ushort)(v | v << 5 | v << 10);
        int p = v * (0xFF - s) / 0xFF;
        int q = v * (0xFF - s * c.F / 0x168) / 0xFF;
        int t = v * (0xFF - s * (0x168 - c.F) / 0x168) / 0xFF;
        int R, G, B;
        switch (c.H / 0x3C)
        {
            case 0: R = v; G = t; B = p; break;
            case 1: R = q; G = v; B = p; break;
            case 2: R = p; G = v; B = t; break;
            case 3: R = p; G = q; B = v; break;
            case 4: R = t; G = p; B = v; break;
            default: R = v; G = p; B = q; break;
        }
        return (ushort)((R & 0x1F) | (G & 0x1F) << 5 | (B & 0x1F) << 10);
    }
}
