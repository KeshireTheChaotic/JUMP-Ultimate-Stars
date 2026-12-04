using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// The planet view's header (JGalaxyPlanet.cpp, ov02), built by FUN_021520DC (called from FUN_0215202C) on the main
/// engine (the bottom screen in modes 0/1), and kept up to date by FUN_0215384C:
/// - +0x28: bank 0x11000 (ga_sel_obj.aar) motion 0x11000 on the 3D display 0x0203B404 at (0x80, 0), DrawPrio 0x47;
/// - +0x2C..+0x44: bank 0x12000 (ba_m_obj00.aar) on the OBJ display, motion 0x12001, DrawPrio 0x44, at the
///   positions of table 0x0215CBA4 (.bss written by the static initializer FUN_0215B0A0 from its immediates, so
///   <see cref="Positions"/> is a translation of that code): [0] (0x80, 0) unused here, [1..3] the cleared count's
///   tens/ones/single digit, [4..6] the total's, [7] = +0x44 the "complete" badge (motion 0x12014);
/// - +0x48: bank 0x11000 motion 0x11002 on the 3D display at (0x80, 0), DrawPrio 0x46;
/// - +0x4C: the stage icon, bank 0xA01000 (title_icon_2d.aar) on the OBJ display at (0xE, 0x16), DrawPrio 0x43,
///   hidden until a stage is focused.
/// The zoom functions switch the bars: 0x021535B0 (planet view) 0x11001 / 0x11003 and the badge x = 0x7B; 0x0215327C
/// (overview) 0x11000 / 0x11002 and the badge x = DAT_0215CBF8 (0x87).
///
/// FUN_0215384C: when every stage of the focused planet (+0x35C; planet +0x38 ids, count +0x44) has warp byte +0x2F
/// = −1, the counts are FUN_0214DC3C (the planet's sum, total −1 when a stage has a locked mission) in the overview
/// (+0x56 = 0), else FUN_0214DB0C for the focused stage (+0x35E); FUN_0214DCD8 shows the cleared count on [1..3]
/// and the total on [4..6] (base 0x12001), the badge is shown iff (byte)cleared = (sbyte)total, and +0x48 is shown.
/// Otherwise [1..7] and +0x48 are hidden. Stage focus (FUN_02154098) shows +0x4C with motion FUN_0214DFA8(stage);
/// planet focus (FUN_021543AC) hides it.
///
/// Not translated: the name text widget +0x20 (FUN_0214D718, its x set to 8 / 0x18 by the focus callbacks), the
/// buttons +0x50 / +0x54. The 3D-display bars are ordered with the OBJ sprites by DrawPrio only (how the engine
/// composites its 3D layer against OBJ is not traced).
/// </summary>
public sealed class JGalaxyCountHeader
{
    /// <summary>0x0215CBA4 as written by FUN_0215B0A0.</summary>
    private static readonly (int X, int Y)[] Positions =
        [(0x80, 0), (0xD4, 0xB), (0xDC, 0xB), (0xD8, 0xB), (0xEC, 0xB), (0xF4, 0xB), (0xF0, 0xB), (0x87, 7)];

    private const int DigitBase = 0x12001;

    private readonly JGalaxyRules _rules;
    private readonly Stage _stage = new();
    private readonly SpriteWidget _bar, _bar2, _icon;
    private readonly SpriteWidget[] _objs = new SpriteWidget[8];   // +0x28 + 4·i; [0] = _bar

    public JGalaxyCountHeader(ResourceManager res, JGalaxyRules rules)
    {
        _rules = rules;
        var sel = (new DstxBank(res.Read(0x11000, (byte)'@')), new AlmtMotionSet(res.Read(0x11000, (byte)'A')));
        var obj = (new DstxBank(res.Read(0x12000, (byte)'@')), new AlmtMotionSet(res.Read(0x12000, (byte)'A')));
        var ico = (new DstxBank(res.Read(0xA01000, (byte)'@')), new AlmtMotionSet(res.Read(0xA01000, (byte)'A')));
        _bar = Sprite(sel, 0x11000, 0x80, 0, 0x47);
        _objs[0] = _bar;
        for (int i = 1; i < 8; i++)
            _objs[i] = Sprite(obj, i == 7 ? 0x12014 : DigitBase, Positions[i].X, Positions[i].Y, 0x44);
        _bar2 = Sprite(sel, 0x11002, 0x80, 0, 0x46);
        _icon = Sprite(ico, 0xA01000, 0xE, 0x16, 0x43);
        _icon.Visible = false;
    }

    private SpriteWidget Sprite((DstxBank B, AlmtMotionSet M) bank, int motion, int x, int y, int prio)
    {
        var w = _stage.Add(new SpriteWidget(bank.B, bank.M, motion));   // FUN_0214D53C
        w.SetPixelPosition(x, y);
        w.DrawPrio = prio << 12;
        return w;
    }

    /// <summary>The header widgets, for tests: [0] +0x28, [1..7] +0x2C..+0x44, then +0x48 and +0x4C.</summary>
    public IReadOnlyList<SpriteWidget> Widgets => [.. _objs, _bar2, _icon];

    /// <summary>0x021535B0 (<paramref name="zoomed"/>) / 0x0215327C.</summary>
    public void SetZoomed(bool zoomed)
    {
        int m = zoomed ? 1 : 0;
        if (_bar.MotionId != 0x11000 + m) _bar.SetMotion(0x11000 + m);
        if (_bar2.MotionId != 0x11002 + m) _bar2.SetMotion(0x11002 + m);
        _objs[7].X = (zoomed ? 0x7B : Positions[7].X) << 12;                       // DAT_0215CBF8 = 0x87
    }

    /// <summary>FUN_0215384C plus the +0x4C part of the focus callbacks; <paramref name="stage"/> is the focused
    /// stage (+0x35E) in the planet view, −1 in the overview.</summary>
    public void Refresh(int planet, int stage, bool zoomed)
    {
        var d = _rules.Data;
        var pl = d.Planets[planet];
        if (zoomed && stage >= 0)
        {
            _icon.Visible = true;                                                   // FUN_02154098
            _icon.SetMotion(IconMotion(d.Stages[stage].Raw));                       // FUN_0214DFA8 → FUN_02023894
        }
        else _icon.Visible = false;                                                 // FUN_021543AC
        bool all = pl.Stages.All(s => (sbyte)d.Stages[s].Raw[0x2F] == -1);
        if (all)
        {
            var (cleared, total) = zoomed ? StageCounts(stage) : PlanetCounts(planet);
            Digits((sbyte)cleared, _objs[1], _objs[2], _objs[3], DigitBase);
            Digits(total, _objs[4], _objs[5], _objs[6], DigitBase);
            _objs[7].Visible = cleared == total;
            _bar2.Visible = true;
        }
        else
        {
            for (int i = 1; i < 8; i++) _objs[i].Visible = false;
            _bar2.Visible = false;
        }
    }

    /// <summary>FUN_0214DCD8(v, a, b, c, base): tens = v / 10 (FUN_0200D12C, toward zero), ones = v − tens·10 (0xC
    /// when v = −1); a always gets base + tens; tens = 0 shows only c (base + ones), else a and b (base + ones).</summary>
    internal static void Digits(int v, SpriteWidget a, SpriteWidget b, SpriteWidget c, int digitBase)
    {
        int tens = v / 10;
        a.SetMotion(digitBase + tens);
        int ones = v == -1 ? 0xC : v - tens * 10;
        if (tens == 0)
        {
            a.Visible = false;
            b.Visible = false;
            c.Visible = true;
            c.SetMotion(digitBase + ones);
        }
        else
        {
            c.Visible = false;
            a.Visible = true;
            b.Visible = true;
            b.SetMotion(digitBase + ones);
        }
    }

    /// <summary>FUN_0214DB0C(stage): the cleared missions (every objective j &lt; 5 with mission s16 +0x10 + j·0x14
    /// ≠ −1 has save +0x3DCC bit j, FUN_0214DC1C) and the total (stage +0x30, 0xFF when a mission's prerequisite
    /// +4 is not cleared).</summary>
    public (byte Cleared, sbyte Total) StageCounts(int stage) => StageCounts(_rules, stage);

    /// <inheritdoc cref="StageCounts(int)"/>
    public static (byte Cleared, sbyte Total) StageCounts(JGalaxyRules rules, int stage)
    {
        var d = rules.Data;
        var st = d.Stages[stage].Raw;
        var save = rules.Save;
        bool locked = false;
        byte cleared = 0;
        int count = st[0x30];
        for (int i = 0; i < count; i++)
        {
            var mr = d.Missions[st[0x31 + i]].Raw;
            int pre = (sbyte)mr[4];
            if (pre != -1 && (save.Image.Data[0x3DCC + st[0x31 + pre]] & 1) == 0) locked = true;
            bool done = true;
            for (int j = 0; j < 5; j++)
                if (BitConverter.ToInt16(mr, 0x10 + j * 0x14) != -1 && (save.Image.Data[0x3DCC + st[0x31 + i]] & (1 << j)) == 0)
                { done = false; break; }
            if (done) cleared++;
        }
        return (cleared, (sbyte)(locked ? 0xFF : count));
    }

    /// <summary>FUN_0214DC3C(planet): the sums of FUN_0214DB0C over the planet's stages; the total is −1 when any
    /// stage's total is −1.</summary>
    public (byte Cleared, sbyte Total) PlanetCounts(int planet)
    {
        byte cleared = 0;
        sbyte total = 0;
        bool locked = false;
        foreach (int s in _rules.Data.Planets[planet].Stages)
        {
            var (c, t) = StageCounts(s);
            cleared += c;
            total += t;
            if (t == -1) locked = true;
        }
        return (cleared, locked ? (sbyte)-1 : total);
    }

    /// <summary>FUN_0214DFA8: the title_icon_2d motion of a stage (code = stage +0x2D).</summary>
    public static int IconMotion(byte[] stage)
    {
        int code = stage[0x2D];
        if (code < 0x2B) return code + 0xA00FFF;
        int c = code - 0x2B;
        if (c == 0xE) return 0xA01029;
        if (c > 9) return 0xA01032;
        if (c > 4) return 0xA01037;
        return code == 0x2B ? 0xA01029 : code + 0xA01007;
    }

    public void Update() => _stage.Update();

    public void Draw(IScreen screen) => _stage.Draw(screen);
}
