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
/// Background (JGalaxyBack_Create 0x021566E0, table 0x0215C570 by galaxy): BG2 (4bpp, priority 3) the
/// star field, scrolling by a "Position" controller from (0, 0) to (256, −256) over 0x400 frames (flags
/// 2 = wrap; it repeats because jus_TagIPCT::vfunc_42 0x02013A50 returns flags bit 0 clear, and the IPCT
/// update 0x0201383C then wraps the time), with the palette animation &lt;name&gt;.bin; BG3 (8bpp 512×512,
/// priority 2) the galaxy picture. Map names: table 0x0215C570 (<see cref="JGalaxyTables.Backgrounds"/>).
/// The per-galaxy function 0x0215B074[g] is not translated.
/// Header (FUN_021520DC, FUN_0215384C): <see cref="JGalaxyCountHeader"/>.
/// Not translated: the name text widget (+0x20), the Y button, the zoom transition's scale tween.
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
    private readonly TileBackground _bg2;
    private readonly TileBackground? _bg3;
    private readonly List<PaletteAnimation> _bgAnims;
    private int _scrollFrame;

    public bool Zoomed { get; private set; }     // work +0x330 → +0x56 = 1
    public int Focus { get; private set; }       // galaxy-local planet index (+0x35C via FUN_02153808)
    public int StageFocus { get; private set; }  // stage slot on the focused planet (+0x35E)
    private int _zoom=0x999,_zoomFrom=0x999,_zoomTarget=0x999,_zoomFrame=8;
    private int _selectFrame=-1,_bgFrame;
    private readonly SpriteActor _focusArt;
    private readonly PaletteAnimation _focusPulse;
    private readonly AlftFont _font;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _buttons;
    private bool _hideHeader;
    public int Zoom => _zoom;
    public bool IsPlanetVisible(int planet)=>_planets.Any(p=>p.Planet==planet&&p.Unlocked&&p.Stages.Any(s=>s.Icon.Visible));
    public bool IsPlanetUnlocked(int planet)=>_planets.Any(p=>p.Planet==planet&&p.Unlocked);
    public int FocusMotion=>_focusArt.MotionId;
    public (int X,int Y) FocusCamera=>CameraTarget();
    private (int X,int Y) CameraTarget()
    {
        var p=_planets[Focus];var (x,y)=Zoomed?StageOffsets[p.Stages.Count-1][StageFocus]:(0,0);
        return (p.MapX+x,p.MapY+y);
    }
    private void Recenter((int X,int Y) previous)
    {
        var next=CameraTarget();
        _nodeFromX=_nodeX+LinearInterpolator.FxMul((next.X-previous.X)<<12,Zoom);
        _nodeFromY=_nodeY+LinearInterpolator.FxMul((next.Y-previous.Y)<<12,Zoom);
        _nodeX=_nodeFromX;_nodeY=_nodeFromY;_nodeFrame=0;
    }
    private void SetZoom(bool zoomed)
    {
        var previous=CameraTarget();
        Zoomed=zoomed;_zoomFrom=_zoom;_zoomTarget=zoomed?0x1000:0x999;_zoomFrame=0;
        Recenter(previous);
        foreach(var e in _planets)foreach(var st in e.Stages)st.Icon.SetMotion(IconMotion(st,zoomed));
        FocusChanged();
    }
    public void BeginStageSelection(){_selectFrame=0;_hideHeader=true;}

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
        // background
        var (bg2Name, bg3Name) = _tables.Backgrounds[galaxy];                   // 0x0215C570[galaxy]
        var dig2 = DsigImage.Load(res, bg2Name + ".dig");
        _bg2 = new TileBackground(dig2, AltmMap.Load(res, bg2Name + ".atm"));
        _bgAnims = PaletteAnimation.Load(dig2, res.Read(bg2Name + ".bin"));
        if(bg3Name is {} n1)
        {
            var image=DsigImage.Load(res,n1+".dig");_bg3=new TileBackground(image,AltmMap.Load(res,n1+".atm"));
            if(galaxy is >=1 and <=3)_bgAnims.AddRange(PaletteAnimation.Load(image,res.Read(n1+".bin")));
        }
        // initial focus: the cursor planet (FUN_02153808 on +0xD7)
        Focus = Math.Max(0, _planets.FindIndex(e => e.Planet == rules.Planet));
        if(!_planets[Focus].Unlocked)Focus=Math.Max(0,_planets.FindIndex(e=>e.Unlocked));
        _rules.Planet=FocusPlanet;
        StageFocus = 0;
        _header = new JGalaxyCountHeader(res, rules);
        var focusBank=new DstxBank(res.Read(0x11000,(byte)'@'));
        _focusArt=new(focusBank,new AlmtMotionSet(res.Read(0x11000,(byte)'A')),0x1100E);
        _focusPulse=new(focusBank.Texture,0x11,3,5){P16=0x8DF,P18=0,P1A=30,Flags1C=1};
        _font=AlftFont.Load(game.Platform.Assets,"font/jskfont.aft");
        _buttons=(new DstxBank(res.Read(0x510000,(byte)'@')),new AlmtMotionSet(res.Read(0x510000,(byte)'A')));
        FindReveals();                                                        // FUN_0215508C
        if (RevealPending) zoomed = false;                                    // JGalaxyPlanet_Create: +0x364 set -> overview
        if (zoomed && _planets[Focus].Unlocked)
        {
            Zoomed = true;_zoom=_zoomTarget=0x1000;                         // 0x021535B0
            StageFocus = Math.Max(0, _planets[Focus].Stages.FindIndex(x => x.Stage == rules.Stage));   // +0x53
            foreach(var e in _planets)foreach(var st in e.Stages)st.Icon.SetMotion(IconMotion(st,true));
        }
        FocusChanged();                                                       // 0x0215327C / 0x021535B0 focus a widget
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
        _header.Refresh(FocusPlanet, stage, Zoomed);
        _focusArt.SetMotion(Zoomed?0x1100F:0x1100E);                          // FUN_0215384C (+ the icon +0x4C)
    }

    public int FocusPlanet => _planets[Focus].Planet;
    public int FocusStage => _planets[Focus].Stages[StageFocus].Stage;

    /// <summary>Planet layout state, for tests: (scale, x, y) of a planet (20.12, relative to the centre).</summary>
    public (int Scale, int X, int Y) PlanetLayout(int planet)
    {
        var e = _planets.First(p => p.Planet == planet);
        return (e.Scale, e.X, e.Y);
    }

    /// <summary>One frame of input; returns the selected stage (A on a stage) or null.</summary>
    public int? HandleInput(out bool leave)
    {
        leave = false;
        var input=_game.Platform.Input;var t=input.Trigger;
        var sound = _game.Platform.Sound;
        if(input.TouchEdge()&&input.TouchX>=232&&input.TouchY>=176)t|=PadButtons.B;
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
            if(input.TouchEdge()&&input.TouchY>=32)
            {
                int hit=_planets.FindIndex(e=>e.Unlocked&&e.Stages.Any(st=>st.Icon.Visible&&Math.Abs(st.Icon.Actor.X-input.TouchX)<=24&&Math.Abs(st.Icon.Actor.Y-input.TouchY)<=24));
                if(hit==Focus)t|=PadButtons.A;else if(hit>=0)link=hit;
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
            else if (t.HasFlag(PadButtons.B))
            {
                sound.PlayEffect(0x78, 1);                         // 0x02153DA0 (then the dialog 0x7D)
                leave = true;
            }
        }
        else
        {
            var stages = _planets[Focus].Stages;
            int n = stages.Count;
            int dir = t.HasFlag(PadButtons.Left) ? 0 : t.HasFlag(PadButtons.Up) ? 1
                : t.HasFlag(PadButtons.Right) ? 2 : t.HasFlag(PadButtons.Down) ? 3 : -1;
            int next = dir >= 0 && n > 1 ? _tables.StageLink(n, StageFocus, dir) : -1;
            if(input.TouchEdge()&&input.TouchY>=32)
            {
                int hit=stages.FindIndex(st=>st.Icon.Visible&&Math.Abs(st.Icon.Actor.X-input.TouchX)<=24&&Math.Abs(st.Icon.Actor.Y-input.TouchY)<=24);
                if(hit==StageFocus)t|=PadButtons.A;else if(hit>=0)next=hit;
            }   // 0x0215B024
            if (next >= 0)
            {
                sound.PlayEffect(0x78, 3);                        // global key SE 0x30078 (JGalaxy_Add)
                var previous=CameraTarget();StageFocus=next;Recenter(previous);FocusChanged();
            }
            else if (t.HasFlag(PadButtons.A))
            {
                sound.PlayEffect(0x7B, 2);                         // 0x02153EB0
                return stages[StageFocus].Stage;
            }
            else if (t.HasFlag(PadButtons.B))
            {
                sound.PlayEffect(0x7B, 1);                         // 0x02153DE0
                SetZoom(false);
            }
        }
        return null;
    }

    private static int IconMotion((int Stage, SpriteWidget Icon, bool Cleared) s, bool zoomed)
        => (s.Icon.MotionId & ~0xF) + (zoomed ? 1 : 0) + (s.Cleared ? 0 : 2);

    /// <summary>FUN_021543AC / FUN_021539D4: the camera moves to the new planet; the centre node starts at
    /// the old offset and tweens back to 0 over 8 frames ('LI').</summary>
    private void MoveFocus(int index)
    {
        var a = _planets[Focus];
        var b = _planets[index];
        _nodeFromX = _nodeX + LinearInterpolator.FxMul((b.MapX - a.MapX) << 12, Zoom);
        _nodeFromY = _nodeY + LinearInterpolator.FxMul((b.MapY - a.MapY) << 12, Zoom);
        _nodeX = _nodeFromX;
        _nodeY = _nodeFromY;
        _nodeFrame = 0;
        Focus = index;
        StageFocus = 0;
        _rules.Planet = b.Planet;
        FocusChanged();                                                       // FUN_021543AC → FUN_0215384C
    }

    public void Update()
    {
        if(_zoomFrame<8){_zoomFrame++;_zoom=LinearInterpolator.Vector(_zoomFrom,_zoomTarget,_zoomFrame,0,8);}
        if(_selectFrame>=0){_selectFrame=Math.Min(16,_selectFrame+1);_zoom=LinearInterpolator.Vector(0x1000,0x3000,_selectFrame,0,16);}
        _focusArt.Update();_focusPulse.Update();_bgFrame=(_bgFrame+1)%4096;
        if (_nodeFrame < 8)
        {
            _nodeFrame++;
            _nodeX = LinearInterpolator.Vector(_nodeFromX, 0, _nodeFrame, 0, 8);
            _nodeY = LinearInterpolator.Vector(_nodeFromY, 0, _nodeFrame, 0, 8);
        }
        foreach (var e in _planets)
            foreach (var s in e.Stages) s.Icon.Actor.Update();
        foreach (var a in _bgAnims) a.Update();
        foreach (var a in _revealAnims) a.Update();
        _header.Update();
        _scrollFrame = (_scrollFrame + 1) % 0x400;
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
        int zoom = Zoom;
        var f = _planets[Focus];
        // effective camera (20.12 map units): focus − node / zoom (FUN_02154E54: (−n << 6) / (zoom >> 6))
        var target=CameraTarget();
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

    public void Draw(IScreen screen)
    {
        screen.Clear(0xFF000000);
        // BG2 scrolls by (256, −256)·frame / 0x400 (the "Position" controller), BG3 in front of it
        int sx = LinearInterpolator.Integer(0, 256, _scrollFrame, 0, 0x400);
        int sy = LinearInterpolator.Integer(0, -256, _scrollFrame, 0, 0x400);
        for (int oy = -256; oy <= 256; oy += 256)
            for (int ox = -256; ox <= 256; ox += 256)
                _bg2.DrawAt(screen, ox + (sx & 255), oy + (sy & 255));
        if(_bg3 is {} bg)
        {
            // FUN_02156B74 and per-galaxy callbacks: foreground affine map follows the camera;
            // galaxies 1..3 wrap diagonally over 4096 ticks and animate their own palette.
            var c=CameraTarget();
            int pan=_rules.Galaxy is >=1 and <=3?-512*_bgFrame/4096:0;
            short step=(short)Math.Clamp(0x100000/Math.Max(1,Zoom),1,32767);
            int x=(c.X+pan)*256-128*step-(_nodeX>>4),y=(c.Y+pan)*256-96*step-(_nodeY>>4);
            bg.DrawAffine(screen,x,y,step,0,0,step,_rules.Galaxy is >=1 and <=3);
        }
        double zoom = Zoom / 4096.0;
        foreach (var e in _planets.OrderByDescending(p => p.Prio))
        {
            if (!e.Unlocked||e.Alpha==0) continue;
            int n = e.Stages.Count;
            double sc = e.Scale / 4096.0;
            for (int k = 0; k < n; k++)
            {
                if (!e.Stages[k].Icon.Visible) continue;                       // vfunc 0xD8 (reveal hides them)
                var (ox, oy) = StageOffsets[n - 1][k];
                var a = e.Stages[k].Icon.Actor;
                a.X = 128 + ((e.X + _nodeX) >> 12) + (int)(ox * zoom * sc);
                a.Y = 96 + ((e.Y + _nodeY) >> 12) + (int)(oy * zoom * sc);
                a.Scale = sc;
                a.Alpha = e.Alpha / 4096.0;
                a.Draw(screen);
            }
        }
        if(!_hideHeader)
        {
            var e=_planets[Focus];
            if(!RevealPending||RevealFinished)
            {
                _focusArt.X=Zoomed?e.Stages[StageFocus].Icon.Actor.X:128+((e.X+_nodeX)>>12);
                _focusArt.Y=Zoomed?e.Stages[StageFocus].Icon.Actor.Y:96+((e.Y+_nodeY)>>12);
                _focusArt.Scale=Zoomed?1.0:(e.Stages.Count==1?0.6:0.9);
                _focusArt.Draw(screen);
            }
            _header.Draw(screen);
            var name=Zoomed?_rules.Data.Stages[FocusStage].Raw:_rules.Data.Planets[FocusPlanet].Raw;
            var bytes=name.AsSpan(0,0x2C);int end=bytes.IndexOf((byte)0);
            var canvas=new TextCanvas(_font,176,16);canvas.Print(end<0?bytes.ToArray():bytes[..end].ToArray());canvas.Draw(screen,Zoomed?24:8,15);
            var b=new SpriteActor(_buttons.Bank,_buttons.Motions,0x510000){X=256,Y=192};b.Draw(screen);
        }                                                 // DrawPrio 0x43–0x47, in front of the planets (0x84+)
    }
}
