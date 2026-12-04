using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// JGalaxyWarp.cpp (ov02), mode 3: JGalaxyWarp_Create 0x0215528C. The picture that zooms in while the galaxy changes.
///
/// Set-up FUN_0215559C: FUN_02043264(1) (the main engine drives the bottom screen); main BG3 becomes an affine
/// layer (FUN_0203D0B4(3), FUN_0203D478(8) = 8bpp, FUN_0203CFBC(0x20, 0x20) = 256×256, priority 3, area overflow
/// off: jus_HwBgLayerMain::vfunc_37 0x0203E264 stores 0 at +0x970, the BGxCNT bit 13 FUN_0203E138 writes); both
/// backdrops black (FUN_02155808(display, 0, 0, 0) on 0x0203B3E4 and 0x0203B3F4).
///
/// The picture: FUN_02156D08("jgalaxy/warp00") on main BG3 (the .dig / .atm pair), its widget at (128, 96)
/// (FUN_0214D4C0), its centre (vfunc 0x124 = 0x020496B4: +0x74 / +0x78) at (128, 96) (FUN_02155884), scale 0x28
/// (FUN_02151858 → FUN_020235DC: uniform node scale), and the palette file 0x0215C3A4[target galaxy +0x51]
/// (jgalaxy/warp0N.ncl) loaded into the picture's palette by FUN_0201710C (read as
/// <see cref="ResultScene.ApplyNcl"/> reads .ncl files).
///
/// Node scale → BG3 affine registers (the BG drawable's update jus_Class_0209b79c::vfunc_07 = FUN_0204781C, for
/// layer types 2/3): the node's local matrix (transform vfunc 0x4C = FUN_0202A7C0: [0] = scale x, [3] = scale y,
/// no rotation, [4]/[5] = the position, unscaled) gives PA = FX_Inv(m[0]), PB = PC = 0, PD = FX_Inv(m[3])
/// (FUN_02050954: the divider in 64/32 mode, (0x1000 &lt;&lt; 32) / x, rounded: (q + 0x80000) &gt;&gt; 20); the centre
/// (+0x920 / +0x924) = (pivot x &gt;&gt; 12, pivot y &gt;&gt; 12); the scroll (FUN_0203D658 → +0x918 / +0x91C) =
/// trunc((pivot x &amp; ~0xFFF) − m[4]) / 0x1000 and trunc(((pivot y &gt;&gt; 12) · 0x1000) − m[5]) / 0x1000. At V-blank
/// FUN_0203D36C writes PA..PD as (v &lt;&lt; 12) &gt;&gt; 16 and the reference point
/// X = (PA·(sx − cx) + PB·(sy − cy) + cx·0x1000) &gt;&gt; 4, Y = (PC·(sx − cx) + PD·(sy − cy) + cy·0x1000) &gt;&gt; 4 with
/// the 20.12 parameters (32-bit products).
///
/// Task 0x021558BC (resumed by 0x02155578 after SE 0x7B/3): speed +0x14 += 0x1C, scale +0x10 += speed, applied
/// with FUN_02151858; above 0x14000 the scene switches to the mode at +0x1C (0 for JGalaxyWarp_Create).
///
/// Not modelled: the one-frame delay between the task and the registers (the update copies them for the next
/// V-blank, FUN_0203D31C); the port draws the current scale. Main BG0–BG2 are configured by FUN_0215559C but get no
/// picture from this mode, so they are not drawn.
/// </summary>
public sealed class JGalaxyWarp
{
    public const int CentreX = 128, CentreY = 96;

    private readonly TileBackground _picture;

    /// <summary>Work +0x10 (20.12; starts at 0x28).</summary>
    public int Scale { get; set; } = 0x28;

    public JGalaxyWarp(ResourceManager res, JGalaxyTables tables, int targetGalaxy)
    {
        var dig = DsigImage.Load(res, "jgalaxy/warp00.dig");                              // FUN_02156D08
        if ((uint)targetGalaxy < (uint)tables.WarpPalettes.Length)
            ResultScene.ApplyNcl(dig, res.Read(tables.WarpPalettes[targetGalaxy]));      // 0x0215C3A4 → FUN_0201710C
        _picture = new TileBackground(dig, AltmMap.Load(res, "jgalaxy/warp00.atm"));
    }

    /// <summary>The picture's map, for tests.</summary>
    public TileBackground Picture => _picture;

    /// <summary>FUN_02050954 (FX_Inv).</summary>
    public static int FxInv(int x)
    {
        if (x == 0) return 0;                                                              // not reached: the scale starts at 0x28
        long q = (0x1000L << 32) / x;
        return (int)((q + 0x80000) >> 20);
    }

    /// <summary>The BG3 registers FUN_0204781C / FUN_0203D36C produce for a node at (<paramref name="posX"/>,
    /// <paramref name="posY"/>) (20.12) with centre (<paramref name="pivotX"/>, <paramref name="pivotY"/>) (20.12) and
    /// uniform scale <paramref name="scale"/>: (BG3X, BG3Y, PA, PB, PC, PD).</summary>
    public static (int RefX, int RefY, short Pa, short Pb, short Pc, short Pd) Registers(int posX, int posY, int pivotX, int pivotY, int scale)
    {
        int a = FxInv(scale), d = FxInv(scale);                                           // m[0], m[3]
        int sx = ((int)((uint)pivotX & 0xFFFFF000) - posX) / 0x1000;                      // +0x918 (rounds toward zero)
        int sy = ((pivotY / 0x1000) * 0x1000 - posY) / 0x1000;                            // +0x91C
        int cx = pivotX >> 12, cy = pivotY >> 12;                                          // +0x920 / +0x924
        int refX = (a * (sx - cx) + 0 * (sy - cy) + cx * 0x1000) >> 4;
        int refY = (0 * (sx - cx) + d * (sy - cy) + cy * 0x1000) >> 4;
        return (refX, refY, (short)((a << 12) >> 16), 0, 0, (short)((d << 12) >> 16));
    }

    /// <summary>The bottom screen: black backdrop (FUN_02155808), BG3 = the picture.</summary>
    public void Draw(IScreen screen)
    {
        screen.Clear(0xFF000000);
        var r = Registers(CentreX << 12, CentreY << 12, CentreX << 12, CentreY << 12, Scale);
        _picture.DrawAffine(screen, r.RefX, r.RefY, r.Pa, r.Pb, r.Pc, r.Pd, wrap: false);
    }
}
