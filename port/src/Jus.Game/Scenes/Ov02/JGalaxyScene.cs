using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// Scene 16, JGalaxy.cpp (overlay 2): JGalaxy_Add 0x0214CD20, reached through jus_Scene16_Create with the
/// scene's Arg (low byte = mode, work +0x56; byte 1 = +0x59).
///
/// Translated: the data load (jgalaxy.aar, jgalaxy.bin), the cursor from the save, the music per galaxy
/// (FUN_0214D394, table 0x0215AFE0 from <see cref="JGalaxyTables"/>), the global d-pad/decide key SE 0x30078
/// (JGalaxy_Add → 0x021B7260), the fade in (FUN_02073EBC(2, 1)) and the mode machine:
/// - FUN_0214D348 (switch): +0x57 = next, then the current mode's leave function (table 0x0215BD2C):
///   mode 0 0x0214E1C4 (fade 7 when the next mode is 0, else 3), mode 1 0x0214E158 (next 3: fade 7 and map
///   Hide; next 1: fade 7; else fade 3), modes 2/6 0x0214E1FC (fade 3), modes 3/4 0x0214E21C (fade 5),
///   mode 5 none; all speed 1;
/// - task 0x0214D060: waits for the fade (FUN_0214E028), destroys the mode object (0x0215BD64), runs the
///   next mode's enter function (0x0215BCF4), waits two frames, creates (0x0215BD10), +0x56 = +0x57, and
///   runs the after function (0x0215BD80);
/// - enter: modes 0/1 0x0214E058 (map created with fade 2 when missing, else fade 4 after a warp / 6),
///   mode 2 0x0214E0C4 (map destroyed, fade 2), modes 3/4 0x0214E104 (fade 6, music fade-out
///   FUN_0214D410 → FUN_0207367C(8)), mode 5 0x0214E12C (map destroyed, music fade-out), mode 6
///   0x0214D11C (the cleanup: cursor fixups, FUN_02071AFC, music stop, exit code);
/// - create: modes 0/1 JGalaxyPlanet_Create 0x02151544 (<see cref="JGalaxyPlanetView"/>; plays the galaxy
///   music), mode 2 JGalaxyBattle_Create 0x0214E3BC (<see cref="JGalaxyMissionList"/>), mode 3
///   JGalaxyWarp_Create 0x0215528C;
/// - after: modes 0/1 0x0214E248 (map Show), modes 3/4 0x02155578 (SE 0x7B/3, start the warp task).
/// - A on a stage (0x02153EB0): a warp stage (+0x2F ≠ −1) sets the previous galaxy +0x50, the galaxy +0x51 of
///   the target planet, the planet +0x52 and switches to mode 3; any other stage becomes the cursor stage
///   (+0x53) and switches to mode 2, or to mode 5 (JGalaxyDemo) when its demo flag (stage +0x2E, bit in save
///   +0xA1C, 0x020B0CD4) is set and not yet seen.
/// - B in the overview (0x02153DA0, SE 0x78/1) → task 0x02151B38: CommonWindow message 0x7D; answer 0 →
///   +0x58 = 0, mode 6 (leave to the menu); otherwise the planet view continues.
/// - Warp (task 0x021558BC): scale s = 0x28, speed v = 0; each frame v += 0x1C, s += v; when s &gt; 0x14000
///   switch to the mode at warp +0x1C (0 = the overview).
///
/// - A on a stage waits 4 whole frames after its SE (0x02153EB0: FUN_02154068(4)) before the switch.
/// - Planet reveal: when JGalaxyPlanet_Create finds newly opened planets (FUN_0215508C, see
///   <see cref="JGalaxyPlanetView.RevealPending"/>) it keeps the mode in +0x360, sets +0x56 = 0 and builds the
///   overview; 0x0214E248 → 0x02151AEC then runs the reveal task 0x02154ED8 instead of input, and at its end
///   +0x56 = +0x360 and FUN_0214D348(+0x56) switches to that mode (rebuilding the view).
/// - Mode 5: JGalaxyDemo_Create 0x021565C8 starts the embedded MDF player; completion marks the demo seen
///   and switches to mode 2 through 0x021566A4.
///
/// - Warp picture (modes 3/4): <see cref="JGalaxyWarp"/> (FUN_0215559C, warp00 + the .ncl of table 0x0215C3A4,
///   node scale → BG3 affine registers via FUN_0204781C / FUN_0203D36C).
/// - Mode 2 art: <see cref="JGalaxyMissionList"/> (bottom list and header, top markers and stage picture).
/// - Planet-view header (ga_sel_obj / ba_m_obj00, FUN_0215384C): <see cref="JGalaxyCountHeader"/>.
///
/// Mode 4 (JGalaxyWarp_CreatePlanetIn 0x02155408) is unreachable: the FUN_0214D348 callers pass 1, 2, 3, 5,
/// 6, +0x360 (0/1) or the warp's +0x1C (0 from JGalaxyWarp_Create), and scene 16's Arg is only ever 0–2
/// (exit 0x0206F088 / table 0x02092430 indexed by modes 0–2); the constructor rejects it. Also not
/// translated: the fade-done test variant FUN_02073840 used before the first fade (+0x54 = 0), and the
/// stage-select visuals of 0x02153EB0 (hiding the menu groups, the 'IPMV' scale tween to 3.0 on +0xC).
/// </summary>
public sealed class JGalaxyScene : ISceneTask
{
    private enum Phase { FadeIn, Run, Dialog, Switch, Closed }

    private readonly JusGame _game;
    private readonly JGalaxyRules _rules;
    private readonly JGalaxyTables _tables;
    private JGalaxyMap? _map;
    private JGalaxyPlanetView? _view;
    private JGalaxyMissionList? _list;
    private JGalaxyWarp? _warp;
    private readonly ResourceManager _res;
    private readonly AlarArchive _main;
    private readonly AlftFont _font;
    private readonly Ov05MessageWindow _window;
    private int _mode, _next;
    private int _extra;
    private Phase _phase = Phase.FadeIn;
    private DemoScene? _demo;
    public DemoScene? ActiveDemo=>_demo;
    private int _action, _switchWait;
    private bool _warpActive;
    private int _warpScale, _warpSpeed, _warpTarget;
    private int _revealReturnMode;                                   // planet view +0x360
    private int _stageDelay = -1, _stageDelayStage;                  // 0x02153EB0: FUN_02154068(4)

    public JGalaxyScene(JusGame game, int arg)
    {
        _game = game;
        _mode = arg & 0xFF;                                         // +0x56
        _extra = (arg >> 8) & 0xFF;                                 // +0x59
        var p = game.Platform;
        _tables = JGalaxyTables.Load(p.Assets);
        _res = new ResourceManager(p.Assets);
        _main = _res.Mount("jgalaxy/jgalaxy.aar");
        // JGalaxy_Add 0x0214CD20 mounts the archives of table 0x0215BD48 (jgalaxy.aar above; map_obj.aar is
        // mounted by JGalaxyMap): the header/list objects and the stage icons
        foreach (var a in new[] { "jgalaxy/ga_sel_obj.aar", "jgalaxy/ga_map_obj.aar", "jgalaxy/ba_m_obj00.aar",
                                  "Common/button.aar", "Common/title_icon_2d.aar" })
            _res.Mount(a);
        _font = AlftFont.Load(p.Assets, "font/jskfont.aft");
        // FUN_021BAD80(window, 0): +0xA5 = 0, no darkening of its own (0x02151B38 darkens the display)
        _window = new Ov05MessageWindow(game, CommWinMessages.Load(p.Assets), _font) { DimBackground = false };
        _rules = new JGalaxyRules(JGalaxyData.Load(_res), game.Globals.Save, _tables);
        _rules.StartFromSave();
        game.PlayMusic(_rules.Music(_rules.Galaxy), 0);              // FUN_0214D394
        if (_mode is 4 or > 6)
            throw new NotSupportedException($"JGalaxy start mode {_mode} is not translated");
        Enter(_mode, previousMode: _mode, initial: true);           // 0x0215BCF4[mode]
        Create(_mode);                                              // 0x0215BD10[mode]
        After(_mode);                                               // 0x0215BD80[mode]
        game.Fade.Start(FadeKind.FromBlack, 1);                     // FUN_02073EBC(2, 1)
    }

    public bool Finished { get; private set; }
    public JGalaxyRules Rules => _rules;
    public JGalaxyMap? Map => _map;
    public JGalaxyPlanetView? View => _view;
    public JGalaxyMissionList? MissionList => _list;
    public JGalaxyWarp? Warp => _warp;
    /// <summary>Work +0x56.</summary>
    public int Mode => _mode;
    public bool DialogOpen => _phase == Phase.Dialog;

    public void Update()
    {
        if (Finished) return;
        // JGalaxyDemo_Create (021565C8) runs Demo_Add as a child, not a director scene.
        if(_mode==5&&_demo is {} demo&&_phase!=Phase.Switch)
        {
            demo.Update();
            if(demo.Finished)Switch(2);
            return;
        }
        switch (_phase)
        {
            case Phase.FadeIn:                                      // task 0x0214D034: input waits for the fade
                StepWarp();
                if (_game.Fade.Step()) _phase = Phase.Run;
                break;
            case Phase.Run:
                StepWarp();
                if (_phase == Phase.Run) RunMode();
                break;
            case Phase.Dialog:
                _window.Update();
                if (_window.Closed)
                {
                    if (_window.Answer == 0) { _action = 0; Switch(6); }        // 0x02151B38
                    else { _phase = Phase.Run; if (_view is not null) _view.DialogDim = 0; }     // FUN_0214E270
                }
                break;
            case Phase.Switch:
                StepSwitch();
                break;
        }
        if (Finished) return;
        _map?.Update();
        _view?.Update();
        _list?.Update();
        if (_list is not null && _list.TakeBack()) Switch(1);   // B button handler 0x02150910 → FUN_0214D348(…, 1)
        if (_phase == Phase.Run && _view is not null)
        {
            _mode = _view.Zoomed ? 1 : 0;                           // 0x021535B0 / 0x02153DE0
            if (_view.TakeLeave())
            {
                _window.Show(0x7D);                                 // 0x02153DA0 → 0x02151B38
                _view.DialogDim = 8;
                _phase = Phase.Dialog;
            }
        }
        if ((_view?.Menu ?? _list?.Menu) is { } menu && _phase == Phase.Run)
        {
            if (menu.Extra is { } extra) _extra = extra;            // +0x59
            if (menu.Action is { } action) { _action = action; Switch(6); }   // +0x58, FUN_0214D348(…, 6)
        }
        if (_view is { RevealFinished: true } && _phase is Phase.Run or Phase.FadeIn)
        {
            _mode = _revealReturnMode;                              // 0x02154ED8: +0x56 = +0x360
            Switch(_mode);                                          // FUN_0214D348(+0x56)
        }
        Draw();
    }

    private void RunMode()
    {
        if (_mode is 0 or 1 && _view is not null)
        {
            if (_stageDelay >= 0)
            {
                // 0x02153EB0 waits 4 whole frames (FUN_02154068(4)) after the SE before switching
                if (--_stageDelay < 0) SelectStage(_stageDelayStage);
                return;
            }
            if (_view.InputLocked) return;                          // planet reveal running (0x02151AEC)
            int? stage = _view.HandleInput();
            if (stage is { } s) { _view.BeginStageSelection();_stageDelayStage = s; _stageDelay = 3; }
        }
        else if (_mode == 2 && _list is not null)
        {
            if (_list.HandleInput() > 0) { _action = 3; Switch(6); }   // 0x02150A3C
        }
    }

    /// <summary>Warp task 0x021558BC (its own task, not gated by the fade).</summary>
    private void StepWarp()
    {
        if (_mode != 3 || !_warpActive) return;
        _warpSpeed += 0x1C;
        _warpScale += _warpSpeed;
        if (_warp is not null) _warp.Scale = _warpScale;            // FUN_02151858
        if (_warpScale >= 0x14001) { _warpActive = false; Switch(_warpTarget); }
    }

    /// <summary>0x02153EB0 (after its SE).</summary>
    private void SelectStage(int stage)
    {
        var d = _rules.Data;
        var raw = d.Stages[stage].Raw;
        int warp = (sbyte)raw[0x2F];
        if (warp == -1)
        {
            _rules.Stage = stage;                                   // +0x53
            int demo = (sbyte)raw[0x2E];
            bool seen = demo == -1 || _game.Globals.Save.DemoSeen(demo);   // 0x020B0CD4 bit array
            Switch(seen ? 2 : 5);
        }
        else
        {
            PreviousGalaxy = _rules.Galaxy;                         // +0x50
            _rules.Galaxy = d.Planets[warp].Galaxy;                 // +0x51
            _rules.Planet = warp;                                   // +0x52 / +0x35C
            Switch(3);
        }
    }

    /// <summary>Work +0x50 (set by a warp).</summary>
    public int PreviousGalaxy { get; private set; }

    /// <summary>FUN_0214D348: the current mode's leave function, then the task 0x0214D060.</summary>
    private void Switch(int next)
    {
        _next = next;                                               // +0x57
        switch (_mode)                                              // 0x0215BD2C
        {
            case 0: _game.Fade.Start(next == 0 ? FadeKind.TopToBlack : FadeKind.ToBlack, 1); break;   // 0x0214E1C4
            case 1:                                                                                   // 0x0214E158
                if (next == 3) { _game.Fade.Start(FadeKind.TopToBlack, 1); _map?.Hide(); }
                else _game.Fade.Start(next == 1 ? FadeKind.TopToBlack : FadeKind.ToBlack, 1);
                break;
            case 2: case 6: _game.Fade.Start(FadeKind.ToBlack, 1); break;                             // 0x0214E1FC
            case 3: case 4: _game.Fade.Start(FadeKind.TopToWhite, 1); break;                          // 0x0214E21C
        }
        _switchWait = -1;
        _phase = Phase.Switch;
    }

    /// <summary>Task 0x0214D060.</summary>
    private void StepSwitch()
    {
        if (_switchWait < 0)
        {
            if (_mode is not 5 && !_game.Fade.Step()) return;       // FUN_0214E028
            Destroy(_mode);                                         // 0x0215BD64
            Enter(_next, _mode, initial: false);                    // 0x0215BCF4
            if (Finished) return;
            _switchWait = 2;                                        // DAT_020A0E18 twice
            return;
        }
        if (--_switchWait > 0) return;
        _mode = _next;                                              // +0x56 = +0x57
        Create(_mode);                                              // 0x0215BD10
        After(_mode);                                               // 0x0215BD80
        _phase = Phase.FadeIn;                                      // 0x0214D034 again

    }

    private void Destroy(int mode)
    {
        if (mode is 0 or 1) _view = null;                           // 0x021518E8
        else if(mode==5)_demo=null;
        else if (mode == 2) { _list?.Dispose();_list = null; }                           // 0x0214EB40
        else if (mode is 3 or 4) { _warpActive = false; _warp = null; }   // 0x02155520
    }

    private void Enter(int mode, int previousMode, bool initial)
    {
        switch (mode)
        {
            case 0: case 1:                                         // 0x0214E058
                if (_map is null)
                {
                    _map = new JGalaxyMap(_res, _rules, _tables);
                    if (!initial) _game.Fade.Start(FadeKind.FromBlack, 1);
                }
                else _game.Fade.Start(previousMode == 3 ? FadeKind.TopFromWhite : FadeKind.TopFromBlack, 1);
                break;
            case 2:                                                 // 0x0214E0C4
                _map = null;
                if (!initial) _game.Fade.Start(FadeKind.FromBlack, 1);
                break;
            case 3: case 4:                                         // 0x0214E104
                if (!initial) _game.Fade.Start(FadeKind.TopFromBlack, 1);
                _game.Platform.Sound.FadeOutMusic(8);               // FUN_0214D410 → FUN_0207367C(8)
                break;
            case 5:                                                 // 0x0214E12C
                _map = null;
                _game.Platform.Sound.FadeOutMusic(8);
                break;
            case 6:
                Close();                                            // 0x0214D11C
                break;
        }
    }

    private void Create(int mode)
    {
        switch (mode)
        {
            case 0: case 1:                                         // JGalaxyPlanet_Create 0x02151544
                _game.PlayMusic(_rules.Music(_rules.Galaxy), 0);    // FUN_0214D394
                _view = new JGalaxyPlanetView(_game, _res, _main, _rules, zoomed: mode == 1);
                if (_view.RevealPending)
                {
                    _revealReturnMode = mode;                       // +0x360 = +0x56
                    _mode = 0;                                      // FUN_021517FC(work, 0)
                }
                break;
            case 2:                                                 // JGalaxyBattle_Create 0x0214E3BC
                _game.PlayMusic(_rules.Music(_rules.Galaxy), 0);    // FUN_0214D394
                _list = new JGalaxyMissionList(_game, _res, _rules, _font);
                break;
            case 5:                                                 // JGalaxyDemo_Create 021565C8
                _demo=new DemoScene(_game,(sbyte)_rules.Data.Stages[_rules.Stage].Raw[0x2E],embedded:true);
                break;
            case 3:                                                 // JGalaxyWarp_Create 0x0215528C
                _warpScale = 0x28;
                _warpSpeed = 0;
                _warpTarget = 0;
                _warp = new JGalaxyWarp(_res, _tables, _rules.Galaxy) { Scale = _warpScale };   // +0x51
                break;
        }
    }

    private void After(int mode)
    {
        switch (mode)
        {
            case 0: case 1: _map?.Show(); break;                    // 0x0214E248
            case 2: _list?.StartSlideIn(); break;                   // FUN_0214ED0C
            case 3:                                                 // 0x02155578
                _game.Platform.Sound.PlayEffect(0x7B, 3);
                _warpActive = true;
                break;
        }
    }

    /// <summary>FUN_0214D11C.</summary>
    private void Close()
    {
        _rules.Settle(requestSave: _action == 0);
        _game.Platform.Sound.ReleaseSceneSoundData();                       // FUN_020735E4
        _game.Globals.Director.ExitCode = JGalaxyRules.ExitCode(_action, _mode, _extra);
        _phase = Phase.Closed;
        Finished = true;
    }

    private void Draw()
    {
        if(_mode==5&&_demo is not null)return;
        var p = _game.Platform;
        if (_map is not null) _map.Draw(p.TopScreen);
        else if (_list is not null) _list.DrawTop(p.TopScreen);     // mode 2: FUN_02043264(0), main on top
        else p.TopScreen.Clear(0xFF000000);
        if (_view is not null) _view.Draw(p.BottomScreen);
        else if (_list is not null) _list.Draw(p.BottomScreen);
        else if (_warp is not null) _warp.Draw(p.BottomScreen);     // mode 3 (FUN_0215559C: main engine on the bottom)
        else p.BottomScreen.Clear(0xFF000000);
        if (_phase == Phase.Dialog) _window.Draw(p.BottomScreen);
    }
}
