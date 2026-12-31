using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// JGalaxyPlanet.cpp (ov02): the planet view on the bottom screen in modes 0/1 (the main engine is on the
/// bottom while the planet modes run, FUN_02151C64 → FUN_02043264(1)).
///
/// Built by JGalaxyPlanet_Create 0x02151544 / FUN_0215202C:
/// - one focusable widget per planet of the galaxy at its map position (planet +0x2C/+0x2E), with one
///   child per stage at the offsets of table 0x0215C228 (by stage count). That table is .bss filled by the
///   static initializer 0x0215B688 from its own immediates, so <see cref="StageOffsets"/> is a translation
///   of that code: 1 → (0,0); 2 → (−40,16),(40,16); 3 → (0,32),(−40,0),(40,0); 4 → the same plus (0,−32);
/// - each stage shows its world icon from bank 0x30000 + 0x10·i, i = stage +0x2D − 1 (codes 0x30–0x34 use
///   0x2F), found in the `*_planet.aar` archive whose ALAR group is that bank; motion +2 when the stage is
///   not cleared (FUN_0214DF2C), +1 in the zoomed planet view (FUN_02153B54) and +0 in the overview
///   (FUN_02154680);
/// - locked planets (FUN_0214DE0C) are disabled and their stage icons hidden;
/// - draw priority by map y: lower on the map is in front (0x84 + rank, FUN_0215202C);
/// - focus links: planet +0x3D up, +0x3F down, +0x3C left, +0x3E right (galaxy-local planet indices);
///   stages use the link table 0x0215B024 (game data, <see cref="JGalaxyTables.StageLink"/>; only for planets
///   with more than one stage).
///
/// Layout per frame, FUN_021548F0: with the effective camera C = focus − node/zoom (the "Position" node
/// tweens to 0 over 8 frames after each focus move, FUN_021543AC / FUN_021539D4), each planet p gets
/// dy = trunc(C.y − p.y) and, when |dy| ≤ 0x100: in the zoomed view the focused planet (|dy| ≤ 0x20) is
/// drawn at (p − focus)·zoom with scale 1; any other planet uses t = 0x1C0 − dy, scale = t / 448, position
/// C + (p − C)·t / 448 − focus, times zoom, and for planets below (dy &lt; 0) its stage icons fade to
/// (0x1C0 + dy) / 448. Zoom = 0.6 in the overview, 1.0 in the planet view (+0x344).
///
/// Input: d-pad moves the focus along the links. The focus-move SE is the moved-from widget's key sound:
/// the focus handler (ov12 0x021B74BC) calls 0x021B7714 with the key, which looks it up in the widget's
/// key-SE list (0x021B76AC: per-widget list +0x118 set by 0x021B7454, else the global list set by 0x021B7260)
/// and plays it through the scene callback 0x0214D524 (FUN_0207342C(se &amp; 0xFFFF, se &gt;&gt; 16)). Planet
/// widgets carry 0x4007B for the d-pad (FUN_0215202C) → SE 0x7B/4; stage widgets only carry L/R, so the
/// d-pad falls back to JGalaxy_Add's global 0x30078 → SE 0x78/3. A on a planet (0x02153E8C: SE 0x7B/0)
/// zooms into it (0x021535B0); A on a stage (0x02153EB0: SE 0x7B/2) selects it; B in the planet view
/// (0x02153DE0: SE 0x7B/1) zooms out (0x0215327C); B in the overview (0x02153DA0: SE 0x78/1) opens the
/// leave dialog (task 0x02151B38, handled by <see cref="JGalaxyScene"/>).
///
/// Nodes (FUN_02151D4C): root +4 at (0x80, 0x60), +8 below it ("Position", 8 frames back to 0 after a focus move), +0xC below
/// that ("Scale"). +0x344 is the scale of the positions (0x999 overview, 0x1000 planet view). Zooming in (0x021535B0) sets
/// it to 0x1000 at once and runs +0xC from 0x999 to 0x1000 in 8 frames; zooming out (0x0215327C) runs +0xC down to 0x999,
/// and only then (0x0215460C → FUN_02154680) +0x344 = 0x999, the overview motions and +0xC = 1. Choosing a stage runs +0xC to
/// 3.0 in 16 frames (0x02153EB0).
///
/// Focus moves: FUN_021543AC (planet) N = (old − new)·(+0x344); FUN_02154098 (stage) N = −(p + new − old)·(+0x344), p = +8's
/// current position (so a move during the slide adds the rest of it once more); both: +8 = p − N, and the centre of the
/// star picture (+0x358) −= N, so the stars follow the camera.
///
/// Cursors (skins 0x10 / 0x11, bank 0x11000): the planet's (0x02153084, DrawPrio 0xC4, behind the planets) below the focused
/// planet, motion 0x1100E in the overview, 0x1100F else, y = 0x20 (one stage) or 0x30 times +0x344; the stage's (0x021530E0,
/// 0x11010, DrawPrio 0x82) 16 above the focused stage while the stage group is active.
///
/// Background: <see cref="JGalaxyBackground"/> under +0xC, its star picture under +8 (JGalaxyPlanet_Create).
/// Header (FUN_021520DC, FUN_0215384C): <see cref="JGalaxyCountHeader"/>. Buttons: <see cref="JGalaxyButtons"/> (B: 0x02153DA0 /
/// 0x02153DE0, Y: 0x02153D78 → <see cref="JGalaxyMenu"/>, closed by 0x02153E14).
/// </summary>
public sealed class JGalaxyPlanetView
{
    /// <summary>0x0215C228 as built by the static initializer 0x0215B688 (code immediates).</summary>
    private static readonly (int X, int Y)[][] StageOffsets =
    [
        [(0, 0)],
        [(-40, 16), (40, 16)],
        [(0, 32), (-40, 0), (40, 0)],
        [(0, 32), (-40, 0), (40, 0), (0, -32)],
    ];

    private sealed class PlanetEntry
    {
        public int Planet;                       // planet index
        public int MapX, MapY;
        public bool Unlocked;
        public readonly List<(int Stage, SpriteWidget Icon, bool Cleared)> Stages = [];
        public int Scale = 0x1000, Alpha = 0x1000;
        public int X, Y;                         // layout position, 20.12, relative to the centre node
        public int Prio;
    }

    private readonly JGalaxyRules _rules;
    private readonly JGalaxyTables _tables;
    private readonly JusGame _game;
    private readonly List<PlanetEntry> _planets = [];
    private readonly JGalaxyBackground _background;

    public bool Zoomed { get; private set; }     // work +0x330 → +0x56 = 1
    public int Focus { get; private set; }       // galaxy-local planet index (+0x35C via FUN_02153808)
    public int StageFocus { get; private set; }  // stage slot on the focused planet (+0x35E)
    private int _stored = 0x999;                 // +0x344
    private int _nodeScale = 0x1000;             // node +0xC
    private int _zoomFrom = 0x1000, _zoomTo = 0x1000, _zoomFrame = 8, _zoomFrames = 8;
    private bool _overviewPending;               // task 0x0215460C with +0x56 = 0
    private int _cameraX, _cameraY;              // +0x354 / +0x356
    private int _starCentreX, _starCentreY;      // +0x358 / +0x35A
    private readonly SpriteActor _focusArt, _stageArt;
    private readonly PaletteAnimation _focusPulse;
    private int _focusArtY = 0x30000;
    private readonly AlftFont _font;
    private readonly Stage _controls = new();
    private readonly JGalaxyButtons _buttons;
    private bool _locked, _leave, _stageChosen;
    /// <summary>The scale of the planets' distances: +0x344 times node +0xC.</summary>
    public int Zoom => LinearInterpolator.FxMul(_stored, _nodeScale);
    public bool IsPlanetVisible(int planet)=>_planets.Any(p=>p.Planet==planet&&p.Unlocked&&p.Stages.Any(s=>s.Icon.Visible));
    public bool IsPlanetUnlocked(int planet)=>_planets.Any(p=>p.Planet==planet&&p.Unlocked);
    public int FocusMotion=>_focusArt.MotionId;
    public (int X,int Y) FocusCamera=>(_cameraX,_cameraY);
    /// <summary>The star picture's centre (+0x358) and node +8, for tests.</summary>
    public (int X, int Y) StarCentre => (_starCentreX, _starCentreY);
    public (int X, int Y) CentreNode => (_nodeX, _nodeY);
    public JGalaxyBackground Background => _background;
    public JGalaxyMenu Menu { get; }
    public JGalaxyButtons Buttons => _buttons;
    /// <summary>How far 0x02151B38 darkens the display behind the leave question (mask 0x3D: the window on BG1 stays).</summary>
    public int DialogDim { get; set; }
    /// <summary>True once (and cleared) when B's handler 0x02153DA0 asks to leave.</summary>
    public bool TakeLeave() { bool b = _leave; _leave = false; return b; }

    /// <summary>The end of FUN_021543AC / FUN_02154098: FUN_02154390, the star centre and FUN_021539D4.</summary>
    private void MoveCamera(int newX, int newY, int nx, int ny)
    {
        _starCentreX = (short)(((_starCentreX << 12) - nx) / 0x1000);
        _starCentreY = (short)(((_starCentreY << 12) - ny) / 0x1000);
        (_cameraX, _cameraY) = (newX, newY);
        _nodeX = _nodeFromX = _nodeX - nx;
        _nodeY = _nodeFromY = _nodeY - ny;
        _nodeFrame = 0;
    }

    /// <summary>FUN_021543AC, a planet's focus callback.</summary>
    private void PlanetFocused()
    {
        var p = _planets[Focus];
        MoveCamera(p.MapX, p.MapY, LinearInterpolator.FxMul((_cameraX - p.MapX) << 12, _stored),
            LinearInterpolator.FxMul((_cameraY - p.MapY) << 12, _stored));
        _focusArtY = LinearInterpolator.FxMul(p.Stages.Count == 1 ? 0x20000 : 0x30000, _stored);   // 0x0215313C
        FocusChanged();
    }

    /// <summary>FUN_02154098, a stage's focus callback.</summary>
    private void StageFocused()
    {
        var p = _planets[Focus];
        var (ox, oy) = StageOffsets[p.Stages.Count - 1][StageFocus];
        int x = p.MapX + ox, y = p.MapY + oy;
        MoveCamera(x, y, LinearInterpolator.FxMul(_nodeX + ((x - _cameraX) << 12), -_stored),
            LinearInterpolator.FxMul(_nodeY + ((y - _cameraY) << 12), -_stored));
        FocusChanged();
    }

    /// <summary>FUN_021535B0 / FUN_0215327C.</summary>
    private void SetZoom(bool zoomed)
    {
        Zoomed = zoomed;
        _zoomFrame = 0; _zoomFrames = 8;
        (_zoomFrom, _zoomTo) = zoomed ? (0x999, 0x1000) : (0x1000, 0x999);
        _nodeScale = _zoomFrom;
        _overviewPending = !zoomed;
        if (zoomed) StageFocused(); else PlanetFocused();                      // before +0x344 changes
        if (zoomed) _stored = 0x1000;
        SetMotions(true);                                                     // FUN_02153B54
    }

    /// <summary>FUN_02153B54 (<paramref name="planetView"/>) or FUN_02154680: icon and cursor motions.</summary>
    private void SetMotions(bool planetView)
    {
        foreach (var e in _planets) foreach (var st in e.Stages) st.Icon.SetMotion(IconMotion(st, planetView));
        _focusArt.SetMotion(planetView ? 0x1100F : 0x1100E);
        bool one = _planets[Focus].Stages.Count == 1;
        _focusArtY = planetView ? (one ? 0x20000 : 0x30000) : (one ? 0x13333 : 0x1CCCC);
    }

    /// <summary>0x02153EB0: the stage group loses the focus (its cursor goes), node +0xC runs to 3.0 in 16 frames.</summary>
    public void BeginStageSelection()
    {
        _stageChosen = true;
        _zoomFrom = _nodeScale; _zoomTo = 0x3000; _zoomFrame = 0; _zoomFrames = 16;
    }

    private int _nodeX, _nodeY, _nodeFromX, _nodeFromY, _nodeFrame = 8;

    public JGalaxyPlanetView(JusGame game, ResourceManager res, AlarArchive main, JGalaxyRules rules)
        : this(game, res, main, rules, zoomed: false) { }

    /// <summary>JGalaxyPlanet_Create 0x02151544: <paramref name="zoomed"/> = work +0x56 (mode 1, e.g. coming
    /// back from the mission list 0x02150910) starts in the planet view (0x021535B0) with the stage focus on
    /// the cursor stage (+0x53); otherwise the overview (0x0215327C / 0x02154680).</summary>
    public JGalaxyPlanetView(JusGame game, ResourceManager res, AlarArchive main, JGalaxyRules rules, bool zoomed)
    {
        _game = game;
        _rules = rules;
        _tables = rules.Tables ?? throw new InvalidOperationException("JGalaxyPlanetView needs JGalaxyRules with JGalaxyTables");
        var d = rules.Data;
        int galaxy = rules.Galaxy;
        // archives by ALAR group (stage icon banks 0x30000 + 0x10·i)
        var byGroup = new Dictionary<int, string>();
        foreach (var e in main.Entries)
            if (e.Name.EndsWith("_planet.aar"))
            {
                var nested = new AlarArchive(main.Read(e));
                if (nested.Entries.Count > 0) byGroup[nested.Entries[0].Id] = e.Name;
            }
        var mounted = new HashSet<string>();
        // one texture/palette per resource bank, shared by every icon using it, as the engine's resource
        // manager loads a resource once (so the reveal's palette fade reaches all icons of that bank)
        var banks = new Dictionary<int, (DstxBank Bank, AlmtMotionSet Motions)>();
        var g = d.Galaxies[galaxy];
        for (int i = 0; i < g.Planets.Length; i++)
        {
            int p = g.Planets[i];
            var pl = d.Planets[p];
            var entry = new PlanetEntry { Planet = p, MapX = (short)pl.MapX, MapY = (short)pl.MapY, Unlocked = rules.PlanetUnlocked(p) };
            foreach (var s in pl.Stages)
            {
                int code = d.Stages[s].Raw[0x2D];
                int idx = code is > 0x2F and < 0x35 ? 0x2F : code - 1;
                int bank = 0x30000 + idx * 0x10;
                if (byGroup.TryGetValue(bank, out var name) && mounted.Add(name)) res.Mount(name);
                bool cleared = rules.StageCleared(s);
                if (!banks.TryGetValue(bank, out var bm))
                    banks[bank] = bm = (new DstxBank(res.Read(bank, (byte)'@')), new AlmtMotionSet(res.Read(bank, (byte)'A')));
                var icon = new SpriteWidget(bm.Bank, bm.Motions, bank + (cleared ? 0 : 2)) { Visible = entry.Unlocked };
                entry.Stages.Add((s, icon, cleared));
            }
            _planets.Add(entry);
        }
        // draw order: sorted by map y, lowest (largest y) in front
        int rank = 0;
        foreach (var e in _planets.OrderByDescending(e => e.MapY)) e.Prio = 0x84 + rank++;
        _background = new JGalaxyBackground(res, _tables, galaxy);
        // initial focus: the cursor planet (FUN_02153808 on +0xD7)
        Focus = Math.Max(0, _planets.FindIndex(e => e.Planet == rules.Planet));
        if(!_planets[Focus].Unlocked)Focus=Math.Max(0,_planets.FindIndex(e=>e.Unlocked));
        _rules.Planet=FocusPlanet;
        StageFocus = 0;
        _header = new JGalaxyCountHeader(res, rules);
        var focusBank=new DstxBank(res.Read(0x11000,(byte)'@'));
        _focusArt=new(focusBank,new AlmtMotionSet(res.Read(0x11000,(byte)'A')),0x1100E);
        _stageArt=new(focusBank,new AlmtMotionSet(res.Read(0x11000,(byte)'A')),0x11010);
        _focusPulse=new(focusBank.Texture,0x11,0xF,5){P16=0x8DF,P18=0,P1A=30,Dir1B=1,Flags1C=1};
        _font=AlftFont.Load(game.Platform.Assets,"font/jskfont.aft");
        _buttons = new JGalaxyButtons(game, res, _tables, _controls.Add(new Widget()), 0x41, OnB, OnY);
        Menu = new JGalaxyMenu(game, res, waits: false, () => _locked = false);   // +0x33C; 0x02153E14
        FindReveals();                                                        // FUN_0215508C
        if (RevealPending) zoomed = false;                                    // JGalaxyPlanet_Create: +0x364 set -> overview
        if (zoomed && _planets[Focus].Unlocked)
        {
            Zoomed = true;
            _stored = 0x1000;                                                 // FUN_02151804(+0x344, 1.0) → 0x021535B0
            StageFocused();
            int slot = Math.Max(0, _planets[Focus].Stages.FindIndex(x => x.Stage == rules.Stage));     // +0x53
            if (slot != 0) { StageFocus = slot; StageFocused(); }
            SetMotions(true);
        }
        else
        {
            PlanetFocused();                                                  // 0x0215327C
            SetMotions(false);                                                // FUN_02154680
        }
        _nodeX = _nodeY = _nodeFromX = _nodeFromY = 0;                        // FUN_0214F960(+8, 0)
        _nodeFrame = 8;
        Layout();
    }

    private readonly JGalaxyCountHeader _header;

    /// <summary>The header sprites (FUN_0215202C / FUN_021520DC, FUN_0215384C), for tests.</summary>
    public JGalaxyCountHeader Header => _header;

    /// <summary>The focus callbacks' header part: FUN_021543AC (planet focus, the overview) or FUN_02154098 (stage
    /// focus, the zoomed view), with the header motions the zoom functions set (0x0215327C: 0x11000 / 0x11002, badge
    /// x = 0x0215CBF8; 0x021535B0: 0x11001 / 0x11003, badge x = 0x7B).</summary>
    private void FocusChanged()
    {
        int stage = Zoomed ? FocusStage : -1;
        _header.SetZoomed(Zoomed);
        _header.Refresh(FocusPlanet, stage, Zoomed);                          // FUN_0215384C (+ the icon +0x4C)
    }

    public int FocusPlanet => _planets[Focus].Planet;
    public int FocusStage => _planets[Focus].Stages[StageFocus].Stage;

    /// <summary>Planet layout state, for tests: (scale, x, y) of a planet (20.12, relative to the centre).</summary>
    public (int Scale, int X, int Y) PlanetLayout(int planet)
    {
        var e = _planets.First(p => p.Planet == planet);
        return (e.Scale, e.X, e.Y);
    }

    /// <summary>0x02153DA0 (overview: SE 0x78/1, then the leave question) or 0x02153DE0 (planet view: SE 0x7B/1, zoom out).</summary>
    private void OnB()
    {
        AlWidgetState.InputLockAll = false;                                   // FUN_021B65CC (0x02151B38 / 0x02153DE0)
        if (!Zoomed) { _game.Platform.Sound.PlayEffect(0x78, 1); _leave = true; return; }
        _game.Platform.Sound.PlayEffect(0x7B, 1);
        SetZoom(false);
    }

    /// <summary>0x02153D78: lock +0x10, open the menu.</summary>
    private void OnY()
    {
        AlWidgetState.InputLockAll = false;
        _locked = true;
        Menu.Open();
    }

    /// <summary>One frame of input; returns the selected stage (A on a stage) or null.</summary>
    public int? HandleInput()
    {
        if (Menu.Active) { Menu.HandleInput(); return null; }
        if (_locked || AlWidgetState.InputLockAll) return null;               // FUN_021B712C
        var input=_game.Platform.Input;var t=input.Trigger;
        var sound = _game.Platform.Sound;
        if (_buttons.Key((uint)t) || (input.TouchEdge() && _buttons.Touch(input.TouchX, input.TouchY))) return null;
        if (!Zoomed)
        {
            var pl = _rules.Data.Planets[FocusPlanet].Raw;
            int dir=t.HasFlag(PadButtons.Up)?0x3D:t.HasFlag(PadButtons.Down)?0x3F:t.HasFlag(PadButtons.Left)?0x3C:t.HasFlag(PadButtons.Right)?0x3E:-1;
            int link = t.HasFlag(PadButtons.Up) ? (sbyte)pl[0x3D] : t.HasFlag(PadButtons.Down) ? (sbyte)pl[0x3F]
                : t.HasFlag(PadButtons.Left) ? (sbyte)pl[0x3C] : t.HasFlag(PadButtons.Right) ? (sbyte)pl[0x3E] : -1;
            // Native disabled widgets are skipped by focus traversal, not selectable invisible targets.
            var visited=new HashSet<int>{Focus};
            while(link>=0&&link<_planets.Count&&!_planets[link].Unlocked&&visited.Add(link))
                link=(sbyte)_rules.Data.Planets[_planets[link].Planet].Raw[dir];
            if (input.TouchEdge() && TouchedPlanet(input.TouchX, input.TouchY) is >= 0 and var hit)
            {
                if (hit == Focus) t |= PadButtons.A; else link = hit;             // 0x021B6FE4: press when focused, else focus
            }
            if (link >= 0 && link < _planets.Count && link != Focus&&_planets[link].Unlocked)
            {
                sound.PlayEffect(0x7B, 4);
                MoveFocus(link);
            }
            else if (t.HasFlag(PadButtons.A) && _planets[Focus].Unlocked)
            {
                sound.PlayEffect(0x7B, 0);                         // 0x02153E8C
                StageFocus = 0;SetZoom(true);
            }
        }
        else
        {
            var stages = _planets[Focus].Stages;
            int n = stages.Count;
            int dir = t.HasFlag(PadButtons.Left) ? 0 : t.HasFlag(PadButtons.Up) ? 1
                : t.HasFlag(PadButtons.Right) ? 2 : t.HasFlag(PadButtons.Down) ? 3 : -1;
            int next = dir >= 0 && n > 1 ? _tables.StageLink(n, StageFocus, dir) : -1;
            if (input.TouchEdge() && TouchedStage(input.TouchX, input.TouchY) is >= 0 and var hit)
            {
                if (hit == StageFocus) t |= PadButtons.A; else next = hit;        // 0x021B6FE4
            }
            if (next >= 0)
            {
                sound.PlayEffect(0x78, 3);                        // global key SE 0x30078 (JGalaxy_Add)
                StageFocus=next;StageFocused();
            }
            else if (t.HasFlag(PadButtons.A))
            {
                sound.PlayEffect(0x7B, 2);                         // 0x02153EB0
                return stages[StageFocus].Stage;
            }
        }
        return null;
    }

    /// <summary>The planet widgets' boxes by stage count, 0x0215C1B8 (filled in FUN_0215202C); a stage has <see cref="StageBox"/>.</summary>
    private static readonly (int, int, int, int)[] PlanetBoxes = [(-32, -32, 32, 32), (-40, -32, 40, 32), (-40, -32, 40, 40), (-40, -40, 40, 40)];
    private static readonly (int, int, int, int) StageBox = (-32, -32, 32, 32);                    // 0x0215C1B0

    /// <summary>The pen in the overview: of the planets under it the one in front takes it (0x021B67F0; 0x0215327C gives the planets
    /// 0x83 + rank and the stages 0x95 + slot, so no stage comes first). A locked one takes it too and does nothing (state 8).</summary>
    private int TouchedPlanet(int x, int y)
    {
        var hit = _planets.Where(e => e.Alpha != 0 && Widget.InBox(x, y, WorldAt(e, -1), PlanetBoxes[e.Stages.Count - 1])).MinBy(e => e.Prio);
        return hit is { Unlocked: true } ? _planets.IndexOf(hit) : -1;
    }

    /// <summary>The pen in the planet view: only the focused planet's stages have their boxes on (0x02154558), 0x83 + slot
    /// (0x021535B0) in front of the locked planets.</summary>
    private int TouchedStage(int x, int y)
    {
        var e = _planets[Focus];
        return e.Alpha == 0 ? -1 : e.Stages.FindIndex(st => st.Icon.Visible && Widget.InBox(x, y, WorldAt(e, e.Stages.IndexOf(st)), StageBox));
    }

    private static int IconMotion((int Stage, SpriteWidget Icon, bool Cleared) s, bool zoomed)
        => (s.Icon.MotionId & ~0xF) + (zoomed ? 1 : 0) + (s.Cleared ? 0 : 2);

    private void MoveFocus(int index)
    {
        Focus = index;
        StageFocus = 0;
        _rules.Planet = _planets[index].Planet;
        PlanetFocused();
    }

    public void Update()
    {
        if (_zoomFrame < _zoomFrames)
        {
            _nodeScale = LinearInterpolator.Vector(_zoomFrom, _zoomTo, ++_zoomFrame, 0, _zoomFrames);
            if (_zoomFrame == _zoomFrames && _overviewPending)                // 0x0215460C → FUN_02154680
            {
                _overviewPending = false;
                _stored = 0x999;
                _nodeScale = 0x1000;
                SetMotions(false);
            }
        }
        _focusArt.Update();_stageArt.Update();_focusPulse.Update();
        if (_nodeFrame < 8)
        {
            _nodeFrame++;
            _nodeX = LinearInterpolator.Vector(_nodeFromX, 0, _nodeFrame, 0, 8);
            _nodeY = LinearInterpolator.Vector(_nodeFromY, 0, _nodeFrame, 0, 8);
        }
        foreach (var e in _planets)
            foreach (var s in e.Stages) s.Icon.Actor.Update();
        _background.Update();
        foreach (var a in _revealAnims) a.Update();
        _header.Update();
        Menu.Update();                                                        // before the button that opens it
        _controls.Update();
        Layout();
        StepReveal();
    }

    // ---- planet reveal (FUN_0215508C at create, task 0x02154ED8 started by 0x02151AEC) ----

    private readonly List<int> _reveal = [];                 // +0x366 (planet slots), count +0x365
    private readonly List<PaletteAnimation> _revealAnims = [];
    private int _revealStep = -1, _revealIndex, _revealWait, _revealSavedPlanet;

    /// <summary>Work +0x364: newly opened planets wait to be revealed. While true the view starts in the
    /// overview (JGalaxyPlanet_Create) and ignores input (0x02151AEC: 0x021B65D8 sets the root widget's +0xA8
    /// until 0x021B65E0 clears it at the end of the reveal).</summary>
    public bool RevealPending => _reveal.Count > 0;
    /// <summary>The reveal task 0x02154ED8 reached its end: the caller sets work +0x56 to the saved mode
    /// (+0x360) and switches to it (FUN_0214D348).</summary>
    public bool RevealFinished { get; private set; }
    /// <summary>Planets being revealed, in reveal order (for tests).</summary>
    public IReadOnlyList<int> RevealPlanets => [.. _reveal.Select(i => _planets[i].Planet)];
    /// <summary>Whether input is locked by a running reveal.</summary>
    public bool InputLocked => RevealPending && !RevealFinished;

    /// <summary>FUN_0215508C: every enabled planet (widget +0x90 bit 3 clear) with an unlock kind (+0x43 != 0)
    /// whose first stage's first mission (planet +0x38 -> stage +0x31) has no save +0x3DCC bit 6 is marked
    /// (FUN_02071B28 sets that bit), listed, and its stage icons are hidden (vfunc 0xD8(0)). The list is then
    /// ordered by the planet widgets' y (+0x50 -> +0x10, the map y set by FUN_0215202C), largest first, with
    /// the original's exchange sort.</summary>
    private void FindReveals()
    {
        var d = _rules.Data;
        var save = _game.Globals.Save;
        for (int i = 0; i < _planets.Count; i++)
        {
            var e = _planets[i];
            var pl = d.Planets[e.Planet];
            if (!e.Unlocked || pl.UnlockKind == 0) continue;
            int mission = d.Stages[pl.Stages[0]].Raw[0x31];
            if (save.PlanetRevealShown(mission)) continue;
            save.MarkPlanetRevealShown(mission);                                // FUN_02071B28
            _reveal.Add(i);
            foreach (var st in e.Stages) st.Icon.Visible = false;
        }
        // for each slot i, every later j is compared with the current pick; a larger y is exchanged into slot i
        for (int i = 0; i < _reveal.Count - 1; i++)
        {
            int pick = _planets[_reveal[i]].MapY;
            for (int j = i + 1; j < _reveal.Count; j++)
            {
                int yj = _planets[_reveal[j]].MapY;
                if (pick < yj) { (_reveal[i], _reveal[j]) = (_reveal[j], _reveal[i]); pick = yj; }
            }
        }
    }

    /// <summary>Task 0x02154ED8, one engine frame per call. Each FUN_02154068(n) runs n whole frames
    /// (DAT_020A0E18) while the other tasks (layout, controllers, palette animations) keep running; the code
    /// after it continues at the end of the n-th frame. Steps:
    /// - keep the focus bytes (+0x35C, +0x35E), wait 0x2D frames;
    /// - per listed planet: focus its widget (0x021B6214 -> vfunc 0x148(1), which runs the widget's focus
    ///   callback +0xDC = FUN_021543AC, translated as <see cref="MoveFocus"/>; no sound), wait 0x1E frames;
    ///   show each stage icon (vfunc 0xD8(1)) and fade colours 1..n-1 of its palette from white with
    ///   CommonPaletteAnime kind 9 (0x0206AD90(palette, 1, count - 1, 9, 0x80); +0x16 = 0xFFFF, +0x18 = +0x11 =
    ///   0x10, +0x19 = -1); SE 0x7B/5; wait 0x5A frames; destroy the animations (FUN_0206AE98 writes the
    ///   saved colours back);
    /// - restore +0x35C/+0x35E (only the bytes; the camera stays on the last planet), unlock input
    ///   (0x021B65E0) and report <see cref="RevealFinished"/>.
    /// The colour count is the DSIG palette length (the palette object's +8, scanned by FUN_02029DC4).
    /// Not translated: the two header buttons +0x50/+0x54 that 0x0215508C disables (vfunc 0x148(8)) are not
    /// part of the port's view.</summary>
    private void StepReveal()
    {
        if (!RevealPending || RevealFinished) return;
        if (_revealStep < 0)
        {
            _revealSavedPlanet = _rules.Planet;                                 // +0x35C (written to +0x52 by 0x021518E8)
            _revealStep = 0;
            _revealWait = 0x2D;
            return;
        }
        if (--_revealWait > 0) return;
        while (true)
        {
            switch (_revealStep)
            {
                case 0:                                                         // next planet: focus it
                    if (_revealIndex >= _reveal.Count)
                    {
                        _rules.Planet = _revealSavedPlanet;
                        RevealFinished = true;
                        return;
                    }
                    if (_reveal[_revealIndex] != Focus) MoveFocus(_reveal[_revealIndex]);
                    _revealStep = 1;
                    _revealWait = 0x1E;
                    return;
                case 1:                                                         // show the icons
                    foreach (var st in _planets[_reveal[_revealIndex]].Stages)
                    {
                        st.Icon.Visible = true;
                        var tex = st.Icon.Actor.Bank.Texture;
                        _revealAnims.Add(new PaletteAnimation(tex, 1, (tex.Palette555.Length - 1) & 0xFF, 9)
                        {
                            P16 = 0xFFFF, P18 = 0x10, Counter = 0x10, Dir19 = -1,
                        });
                    }
                    _game.Platform.Sound.PlayEffect(0x7B, 5);
                    _revealStep = 2;
                    _revealWait = 0x5A;
                    return;
                case 2:                                                         // FUN_0206AE98 per animation
                    foreach (var a in _revealAnims) a.Restore();
                    _revealAnims.Clear();
                    _revealIndex++;
                    _revealStep = 0;
                    continue;
            }
        }
    }

    /// <summary>FUN_021548F0.</summary>
    private void Layout()
    {
        int zoom = _stored;
        var f = _planets[Focus];
        // effective camera (20.12 map units): focus − node / zoom (FUN_02154E54: (−n << 6) / (zoom >> 6))
        (int X,int Y) target=(_cameraX,_cameraY);
        int cx = ((-_nodeX) << 6) / (zoom >> 6) + (target.X << 12);
        int cy = ((-_nodeY) << 6) / (zoom >> 6) + (target.Y << 12);
        foreach (var e in _planets)
        {
            int v = cy - (e.MapY << 12);
            int dy = v / 4096;                                   // (v + bias) >> 12: rounds toward zero
            if (dy > 0x100 || dy < -0x100){e.Alpha=0;continue;}
            e.Alpha=0x1000;
            bool near = Zoomed && e == f && dy >= -0x20 && dy <= 0x20;
            if (near || dy == 0)
            {
                e.Scale = 0x1000;
                e.Alpha = 0x1000;
                e.X = LinearInterpolator.FxMul((e.MapX - target.X) << 12, zoom);
                e.Y = LinearInterpolator.FxMul((e.MapY - target.Y) << 12, zoom);
                continue;
            }
            int t = 0x1C0 - dy;
            e.Scale = (int)((float)t / 448f * 4096f);
            if (dy < 0) e.Alpha = (int)((float)(dy + 0x1C0) / 448f * 4096f);
            int px = (int)((float)((e.MapX << 12) - cx) * t) / 0x1C0;
            int py = (int)((float)((e.MapY << 12) - cy) * t) / 0x1C0;
            e.X = LinearInterpolator.FxMul(cx + px - (target.X << 12), zoom);
            e.Y = LinearInterpolator.FxMul(cy + py - (target.Y << 12), zoom);
        }
    }

    /// <summary>The node of a stage of planet e (or of the planet itself with slot −1), 20.12: parent +0xC, then the planet's own scale.</summary>
    private (int X, int Y) WorldAt(PlanetEntry e, int slot, int dy = 0)
    {
        static int Fx(int a, int b) => LinearInterpolator.FxMul(a, b);
        var (ox, oy) = slot < 0 ? (0, 0) : StageOffsets[e.Stages.Count - 1][slot];
        int s = Fx(e.Scale, _nodeScale);
        return ((0x80 << 12) + _nodeX + Fx(e.X, _nodeScale) + Fx(Fx(ox << 12, _stored), s),
            (0x60 << 12) + _nodeY + Fx(e.Y, _nodeScale) + Fx(Fx(oy << 12, _stored) + dy, s));
    }

    public void Draw(IScreen screen)
    {
        int nx = (0x80 << 12) + _nodeX, ny = (0x60 << 12) + _nodeY;
        int dim = Math.Max(DialogDim, Menu.Dim);
        _background.Draw(screen, (nx, ny), (_starCentreX, _starCentreY), (nx, ny), Zoom, (_cameraX, _cameraY), blend: dim == 0);
        (int X, int Y, double Scale) Place(PlanetEntry e, int slot, int dy = 0)
        {
            var (x, y) = WorldAt(e, slot, dy);
            return (x >> 12, y >> 12, LinearInterpolator.FxMul(e.Scale, _nodeScale) / 4096.0);
        }
        void Put(SpriteActor a, (int X, int Y, double Scale) at) { (a.X, a.Y, a.Scale) = at; a.Draw(screen); }
        bool cursor = !RevealPending || RevealFinished;
        var focus = _planets[Focus];
        if (cursor) Put(_focusArt, Place(focus, -1, _focusArtY));              // DrawPrio 0xC4
        foreach (var e in _planets.OrderByDescending(p => p.Prio))
        {
            if (!e.Unlocked||e.Alpha==0) continue;
            for (int k = 0; k < e.Stages.Count; k++)
            {
                if (!e.Stages[k].Icon.Visible) continue;                       // vfunc 0xD8 (reveal hides them)
                var a = e.Stages[k].Icon.Actor;
                a.Alpha = e.Alpha / 4096.0;
                Put(a, Place(e, k));
            }
        }
        if (cursor && Zoomed && !_stageChosen) Put(_stageArt, Place(focus, StageFocus, -0x10000));   // DrawPrio 0x82
        _header.Draw(screen);                                                  // DrawPrio 0x43–0x47
        var name=Zoomed?_rules.Data.Stages[FocusStage].Raw:_rules.Data.Planets[FocusPlanet].Raw;
        var bytes=name.AsSpan(0,0x2C);int end=bytes.IndexOf((byte)0);
        var canvas=new TextCanvas(_font,176,16){PaletteIndex=2};               // +0x20, FUN_0214D718: vfunc 0xA8(2), y 15
        canvas.Print(end<0?bytes.ToArray():bytes[..end].ToArray());canvas.Draw(screen,Zoomed?24:8,15);
        _controls.Draw(screen);
        if (DialogDim > 0) DsDisplay.DimGroup(screen, DialogDim);
        Menu.Draw(screen);
    }
}
