namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The shot node rotations of BattleObjShot.cpp (ov06). Each caller turns a direction or velocity into a 16-bit node angle
/// and hands it to FUN_02023738(node, angle), which swaps the node transform (+0x50) for the rotating class
/// (ALWidgetBase_0209c1e0_Part_0209647c_Derived_02096408, ctor 0x0202A6B8) when it has none and stores the angle with its
/// vfunc 0x5C (0x0204B8DC: +0x30 = angle, flag bit 1). The flag is never cleared again (only bits 4–6 are), so from then on
/// the 3D sprite writer (ITCM 0x01FF804C) draws the node's cells rotated (<see cref="Engine.Ov06CharaSprite.Rotation"/>).
/// <list type="bullet">
/// <item>FUN_0216DE40 (types 16 / 18, from 0x0216D9DC / 0x0216D9F8 and 0x0216DC50 / 0x0216DC70): the direction +0x38 /
/// +0x3A, − 0x8000 when the node faces left (drawable +0x48).</item>
/// <item>0x0216F7AC (type 21, after 0x0216F398): the velocity (move +0x24 / +0x26), − 0x8000 when the node faces left
/// (FUN_02155C9C).</item>
/// <item>FUN_0216C028 (segment shots): the head by its normalised direction (ctx +0x1C / +0x1E), − 0x8000 when ctx +0x35
/// = −1; each following entry takes the head's angle from its path point (history +8 = the head's vfunc 0x60, 0 while
/// the head has no rotating transform, 0x02024E24).</item>
/// <item>0x0216CB04 (segment entry create): record +0x34 · 0x100 (· −0x100 when ctx +0x35 = −1), only when it is not 0.</item>
/// </list>
/// </summary>
public static class BattleShotRotation
{
    /// <summary>
    /// The angle arithmetic shared by FUN_0216DE40, 0x0216F7AC and FUN_0216C028 (all single precision except atan2):
    /// fx = (float)(x &lt;&lt; 12) / 4096f, fy likewise (FUN_0200C954 / FUN_0200C5AC); r = atan2(fy, fx) in double
    /// (FUN_0200C85C, FUN_02009D2C), back to float (FUN_0200B6C4), · 4096f and truncated (FUN_0200C9E4 / FUN_0200C8E0);
    /// a = (int)((float)((r &lt;&lt; 16) / 2) / π) (signed halving, FUN_0200C5AC with 0x40490FDB); then a ± 0x7FF (by its
    /// sign), divided by 0x1000 toward zero, and the low 16 bits (lsl #4, lsr #16).
    /// </summary>
    public static int Angle(short x, short y)
    {
        float fx = (float)(x << 12) / 4096f;
        float fy = (float)(y << 12) / 4096f;
        float r = (float)Math.Atan2(fy, fx);
        int rad = (int)(4096f * r);
        int half = (rad << 16) / 2;
        int a = (int)((float)half / 3.14159274f);
        a = a < 0 ? a - 0x7FF : a + 0x7FF;
        int q = a + (int)((uint)(a >> 11) >> 20);
        return (int)((uint)(q << 4) >> 16);
    }

    /// <summary>FUN_0216DE40 / 0x0216F7AC / FUN_0216C028's head: the angle, − 0x8000 when facing left.</summary>
    public static int Facing(short x, short y, bool left) => left ? Angle(x, y) - 0x8000 : Angle(x, y);
}
