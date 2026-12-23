using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// JGalaxyBackground.cpp, JGalaxyBack_Create 0x021566E0(parent node, galaxy): the main engine's two pictures, used by the
/// planet view (bottom) and the mission list (top). Names: table 0x0215C570 (<see cref="JGalaxyTables.Backgrounds"/>).
/// <list type="bullet">
/// <item>BG2 (4bpp text map 256×256, priority 3, wraps): the star field. Its "Position" runs from (0, 0) to (256, −256) in
/// 0x400 frames ('LI', flags 2 = wrap, repeats), with the palette animation &lt;name&gt;.bin.</item>
/// <item>BG3 (8bpp affine map 512×512, priority 2): the galaxy picture. Per galaxy (table 0x0215B074): 0 (0x02156E7C)
/// stands at (0xF8, 0); 1–3 (0x02156ED8, 0x02156FF0, 0x02157108) wrap, their "Position" runs from (0, 0) to (−512, −512) in
/// 0x1000 frames (flags 2), with a palette animation; 4 (0x02156E78) has no picture.</item>
/// <item>Registers FUN_0204781C / FUN_0203D36C from the picture node's world position, world scale and centre
/// (+0x74 / +0x78, vfunc 0x124; 0 from the constructor 0x02036AD0): map point centre + (pixel − position) / scale.</item>
/// <item>Blending FUN_0214E270: none in galaxy 0; elsewhere BG0 (3D, whose opaque pixels stay) and BG3 over everything
/// behind them with EVA 11, EVB 5. A brightness effect on the display replaces it.</item>
/// </list>
/// </summary>
public sealed class JGalaxyBackground
{
    private readonly int _galaxy;
    private readonly TileBackground _stars;
    private readonly TileBackground? _picture;
    private readonly List<PaletteAnimation> _anims;
    private readonly List<Tween> _moves = [];
    private readonly DsSurface _layer = new();

    public JGalaxyBackground(ResourceManager res, JGalaxyTables tables, int galaxy)
    {
        _galaxy = galaxy;
        var (bg2, bg3) = tables.Backgrounds[galaxy];
        var stars = DsigImage.Load(res, bg2 + ".dig");
        _stars = new TileBackground(stars, AltmMap.Load(res, bg2 + ".atm"));
        _anims = PaletteAnimation.Load(stars, res.Read(bg2 + ".bin"));
        _moves.Add(new Tween(LinearInterpolator.Linear, [0, 0], [256 << 12, -256 << 12], 0x400, Tween.FlagWrap, true,
            v => StarPosition = (v[0], v[1])));
        if (bg3 is null) return;
        var picture = DsigImage.Load(res, bg3 + ".dig");
        _picture = new TileBackground(picture, AltmMap.Load(res, bg3 + ".atm"));
        if (galaxy == 0) PicturePosition = (0xF8 << 12, 0);
        else if (galaxy is >= 1 and <= 3)
        {
            _moves.Add(new Tween(LinearInterpolator.Linear, [0, 0], [-512 << 12, -512 << 12], 0x1000, Tween.FlagWrap, true,
                v => PicturePosition = (v[0], v[1])));
            _anims.AddRange(PaletteAnimation.Load(picture, res.Read(bg3 + ".bin")));
        }
    }

    /// <summary>The BG2 / BG3 picture nodes' own positions (20.12).</summary>
    public (int X, int Y) StarPosition { get; private set; }
    public (int X, int Y) PicturePosition { get; private set; }

    public void Update()
    {
        foreach (var m in _moves) m.Step();
        foreach (var a in _anims) a.Update();
    }

    /// <summary>BG2's scroll for a parent node at <paramref name="parent"/> (20.12, scale 1) and a centre in pixels.</summary>
    public (int X, int Y) StarScroll((int X, int Y) parent, (int X, int Y) centre)
        => (((centre.X << 12) - (parent.X + StarPosition.X)) / 0x1000, ((centre.Y << 12) - (parent.Y + StarPosition.Y)) / 0x1000);

    /// <summary>BG3's registers for a parent node at <paramref name="parent"/> with world scale <paramref name="scale"/> and
    /// a centre in pixels.</summary>
    public (int RefX, int RefY, short Pa, short Pb, short Pc, short Pd) PictureRegisters((int X, int Y) parent, int scale, (int X, int Y) centre)
        => JGalaxyWarp.Registers(parent.X + LinearInterpolator.FxMul(PicturePosition.X, scale),
            parent.Y + LinearInterpolator.FxMul(PicturePosition.Y, scale), centre.X << 12, centre.Y << 12, scale);

    /// <summary>Backdrop, BG2 and BG3. <paramref name="blend"/>: the display's effect is FUN_0214E270's (no brightness).</summary>
    public void Draw(IScreen screen, (int X, int Y) starParent, (int X, int Y) starCentre,
        (int X, int Y) pictureParent, int pictureScale, (int X, int Y) pictureCentre, bool blend)
    {
        screen.Clear(0xFF000000);
        (_stars.ScrollX, _stars.ScrollY) = StarScroll(starParent, starCentre);
        _stars.DrawOver(screen);
        if (_picture is null) return;
        var r = PictureRegisters(pictureParent, pictureScale, pictureCentre);
        bool wrap = _galaxy is >= 1 and <= 3;                                         // BG3CNT bit 13 (vfunc 0x94)
        if (!blend || _galaxy == 0) { _picture.DrawAffine(screen, r.RefX, r.RefY, r.Pa, r.Pb, r.Pc, r.Pd, wrap); return; }
        _layer.Clear(0);
        _picture.DrawAffine(_layer, r.RefX, r.RefY, r.Pa, r.Pb, r.Pc, r.Pd, wrap);
        var src = _layer.Pixels;
        var dst = screen.Pixels;
        for (int i = 0; i < src.Length; i++)
            if ((src[i] >> 24) != 0) dst[i] = DsDisplay.Color(src[i], dst[i], DsBlendMode.Alpha, 0xB, 5, 0);
    }
}
