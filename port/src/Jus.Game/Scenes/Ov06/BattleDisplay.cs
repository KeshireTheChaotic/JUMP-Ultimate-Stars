namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The battle's writes to the top display object's colour-effect fields (display 0x0203B3E4 +0x88 → +4), applied
/// natively to the composed screen instead of the 2D engine's registers.
///
/// <para>Fields (written by the setters, committed by the display's vfunc 23 when +0x902 is set; the sub display's is
/// jus_HwDisplaySub::vfunc_23 0x0203B8D0, which writes the same fields to 0x04001050 / 0x04001054 / 0x0400106C):
/// +0x8E8 first-target layer mask, +0x8EC second-target mask, +0x8F0 mode (0 off: BLDCNT = 0; 1 alpha blend
/// FUN_02066048 with EVA/EVB from +0x8C0 / +0x8C4; 2 brightness FUN_0206602C: BLDCNT = mask | 0x80 and BLDY = level,
/// or mask | 0xC0 and BLDY = −level when the level is negative), +0x8F4 level, +0x8F8 master brightness
/// (FUN_02064E00: 0 off, &gt; 0 up | 0x4000, &lt; 0 down | 0x8000).</para>
///
/// <para>Setters: FUN_0206E468(display, mask, level) (+0x8E8 = mask, +0x8EC = 0, +0x8F4 = level, +0x8F0 = level ≠ 0 ?
/// 2 : 0) — the battle tutorial's fade; FUN_0214DA28(display, first, second) (+0x8F0 = 1) — FUN_0214D9C8 at the fade-in
/// end with (1, 0x3E); FUN_0214E374(display, v) (+0x8F8 = v) — 6 at the hit-stop start (FUN_0214E22C) and 0 on the
/// hit-stop's last frame (FUN_0214DBCC at 0x0214DD2A).</para>
///
/// <para>Native application: the brightness effect is the hardware's per-channel I + (31 − I)·EVY/16 (up) or
/// I − I·EVY/16 (down), EVY capped at 16, on the pixels whose top layer is in the first-target mask
/// (<see cref="Brightness.Apply"/>, the same formula the host uses for the master brightness). Since 2026-11-26 the
/// battle's top screen is composed per layer (<see cref="BattleTopCompositor"/>), which applies the mask per pixel,
/// including the status masks 0xE / 0x2E (FUN_0214E330 / FUN_0214E35C) that select only BG1–BG3 (and OBJ).
/// Mode 1 with BG0 the first target (FUN_0214DA28(1, 0x3E)) is the 3D layer blending with its polygon alpha, also
/// done by the compositor; EVA/EVB (+0x8C0 / +0x8C4) are not traced and only matter for 2D first targets, which the
/// battle never selects. The master brightness is <see cref="IScreen.Brightness"/>, shared with the screen fade as in
/// the original (both write +0x8F8).</para>
/// </summary>
public sealed class BattleDisplay
{
    /// <summary>+0x8E8 / +0x8EC / +0x8F0 / +0x8F4.</summary>
    public int FirstMask { get; private set; }
    public int SecondMask { get; private set; }
    public int Mode { get; private set; }
    public int Level { get; private set; }
    /// <summary>Brightness-blend calls whose mask did not cover the whole screen (applied per layer by the compositor;
    /// <see cref="Apply"/> alone does not handle them).</summary>
    public int UnappliedMasks { get; private set; }

    /// <summary>FUN_0206E468(display, mask, level).</summary>
    public void SetBrightnessBlend(int mask, int level)
    {
        FirstMask = mask;
        SecondMask = 0;
        Level = level;
        Mode = level != 0 ? 2 : 0;
        if (Mode == 2 && (mask & 0x3F) != 0x3F) UnappliedMasks++;
    }

    /// <summary>FUN_0214DA28(display, first, second): alpha blend (mode 1; BG0 first = the 3D layer's polygon alpha,
    /// <see cref="BattleTopCompositor"/>).</summary>
    public void SetAlphaBlend(int first, int second)
    {
        FirstMask = first;
        SecondMask = second;
        Mode = 1;
    }

    /// <summary>FUN_0214E374(display, v): +0x8F8, the master brightness.</summary>
    public static void SetMasterBrightness(IScreen screen, int value) => screen.Brightness = value;

    /// <summary>The brightness effect on an already composed screen (mode 2 with the whole-screen mask only; the battle
    /// uses <see cref="BattleTopCompositor"/>).</summary>
    public void Apply(IScreen screen)
    {
        if (Mode != 2 || (FirstMask & 0x3F) != 0x3F || Level == 0) return;
        var px = screen.Pixels;
        for (int i = 0; i < px.Length; i++) px[i] = Brightness.Apply(px[i], Level);
    }
}
