using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// Scene 17, JGalaxyStageInfo.cpp (ov01): JGalaxyStageInfo_Add 0x0214CD20.
/// Work +0x34 takes the mission id from save +0x3E5C; the mission entry is 0x88 bytes from
/// jgalaxy/jgalaxy.bin, and +0x08 selects the entry in jgalaxy/{battle,mission}.bin (MissionData_Create(1) when mission
/// +0xC bit 2 is clear, else (0)). FUN_02043264(0): the main engine drives the top screen.
/// <para>Presentation: the bottom (sub engine) shows <see cref="JGalaxyClearList"/> (JGalaxyClearList_Create(mission, 0)
/// 0x0214E6E8); the top (main engine) shows <see cref="StageViewPanel"/> (StageView_Create 0x021C2B58(MissionData +0x75,
/// mode 0 or 3 when mission +0xC bit 3, 1) and FUN_021C3718(view, MissionData, mission +8)).</para>
/// <para>Buttons: ALWidgetImp::Create 0x0214D77C with the records at ov01 0x0216BA7C (3 × 0x28: +0 idle motion, +4 pressed
/// motion, +8 bank, +0xC/+0x10/+0x14 position, +0x18 collision box, +0x20 end handler for flag 4, +0x24 shortcut key
/// FUN_021B77A8; +0xB1 = 1, +0xAB = 0), bank 0x510000 (common/button.aar), DrawPrio 0x20000, in group +0x24 on display
/// 0x0203B3F4. The static initializer FUN_0216A140 fills in the positions, B (0x100, 0xC0), A (0xCE, 0xC0) and Start
/// (0x9C, 0xC0), and the boxes (−0x30, −0x10, 0, 0). +0xAA = 1: a touch presses at once.</para>
/// <list type="bullet">
/// <item>B (0x20): idle 0x510000, pressed 0x510001 → 0x0214D3A4: SE 0x78/1, +0x3C = 2, 0x021B65CC, 0x0214D318.</item>
/// <item>A (0x10): idle 0x510014, pressed 0x510015 → 0x0214D3D4: FUN_0207538C (<see cref="Ov06.BattleMission.Apply"/>) and
/// the stage-work tail (<see cref="Ov06.BattleMission.ApplyJGalaxyConfirm"/>), +0x3C = mission +0xC bit 3, SE 0x78/0,
/// 0x021B65CC, 0x0214D318.</item>
/// <item>Start (0x8000): idle 0x510006, pressed 0x510007 → 0x0214D50C: fade 3 at speed 1, SE 0x78/0, task 0x0214D61C,
/// 0x021B65CC, idle motion 0x510008 on both page buttons (+0x2C/+0x30), groups +0x28/+0x24 locked. When mission +0xC bit
/// 3 is set it is disabled (vfunc 0x148(8)), locked and hidden (0x0214CD20).</item>
/// <item>Group +0x28 (hidden, locked) on display 0x0203B3E4 holds the second page's button: record 0x0216BACC again
/// (Start) with idle/state-3 motion 0x510008, pressed 0x510009 and end handler 0x0214D594: fade 3, task 0x0214D6CC, SE
/// 0x78/0, idle 0x510006 on both page buttons, 0x021B65CC, both groups locked.</item>
/// </list>
/// <para>Tasks: 0x0214D184 (fade 2 step; done: StageView node +8 vfunc 0x6C, FUN_0214F538 (the clear list slides in),
/// 0x021B65CC, group +0x24 unlocked); 0x0214D61C (fade step; done: FUN_021C35FC hides the StageView panel, FUN_02043264(1)
/// swaps the screens, fade 2, group +0x24 hidden, +0x28 shown, task 0x0214D698: after the fade group +0x28 unlocked);
/// 0x0214D6CC (the same back: FUN_021C3564, FUN_02043264(0), +0x24 shown, +0x28 hidden, 0x0214D748 unlocks +0x24);
/// 0x0214D318 (fade 3, task 0x0214D1E0, 0x021B65BC); 0x0214D1E0 (fade step; done: exit code DAT_020AFCB8 = +0x3C,
/// FUN_020735E4, everything released, 0x021B65CC).</para>
/// <para>Music: table ov01 0x02169CE0 indexed by the mission's galaxy (JGalaxyTables.StageInfoMusic), played with
/// FUN_020734E0 / FUN_0207361C.</para>
/// Port notes: a key press puts the button into state 4 (the ov12 key dispatch 0x021B7950 is replaced by the scenes'
/// usual trigger check; buttons in record order when several keys come at once); the end handler runs when the pressed
/// motion ends (FUN_021B6760). The StageView stage preview: <see cref="StageViewPreview"/>.
/// </summary>
public sealed class JGalaxyStageInfoScene : ISceneTask
{
    private enum Phase { FadeIn, Viewing, FadeToOtherPage, FadeFromOtherPage, FadeOut }

    private readonly JusGame _game;
    private readonly JGalaxyData _data;
    private readonly byte[] _missionRecord;
    private readonly byte[] _battleRecord;
    private readonly int _missionId, _stageId, _planetId, _galaxyId;
    private readonly int _sourceKind;
    private readonly Stage _main = new(), _sub = new();
    private readonly SpriteWidget _bButton, _aButton, _pageButton, _backButton;
    private Phase _phase = Phase.FadeIn;
    private bool _clearListPage, _group1Locked = true, _group2Locked = true;
    private int _exitCode = -1;                                       // +0x3C

    public JGalaxyStageInfoScene(JusGame game)
    {
        _game = game;
        var p = game.Platform;
        var res = new ResourceManager(p.Assets);
        res.Mount("Common/button.aar");                                   // JGalaxyStageInfo_Add ("common/button.aar"; NitroFS spelling)
        res.Mount("jgalaxy/jgalaxy.aar");
        _data = JGalaxyData.Load(res);
        _missionId = game.Globals.Save.CurrentMission;                    // DAT_020B4114
        if ((uint)_missionId >= (uint)_data.Missions.Count)
            throw new InvalidDataException($"mission id {_missionId} outside jgalaxy.bin");
        _missionRecord = _data.Missions[_missionId].Raw;
        _stageId = _data.Missions[_missionId].Stage;
        _planetId = _data.Stages[_stageId].Planet;
        _galaxyId = _data.Planets[_planetId].Galaxy;
        _sourceKind = (_missionRecord[0x0C] & 4) == 0 ? 1 : 0;           // MissionData_Create(1 / 0)
        byte[] source = res.Read(_sourceKind == 1 ? "jgalaxy/battle.bin" : "jgalaxy/mission.bin");
        int count = BinaryPrimitives.ReadInt32LittleEndian(source);
        int index = _missionRecord[8];                                    // FUN_0207538C index
        if (index >= count || 4 + (index + 1) * 0xA4 > source.Length)
            throw new InvalidDataException($"mission-data entry {index} outside jgalaxy/{(_sourceKind == 1 ? "battle" : "mission")}.bin");
        _battleRecord = source.AsSpan(4 + index * 0xA4, 0xA4).ToArray();

        // the buttons (records 0x0216BA7C; position and box zero)
        var bank = new DstxBank(res.Read(0x510000, (byte)'@'));
        var motions = new AlmtMotionSet(res.Read(0x510000, (byte)'A'));
        SpriteWidget Button(Stage s, int x, int idle, int pressed, Action end)
        {
            var w = s.Add(new SpriteWidget(bank, motions, idle) { DrawPrio = 0x20000 });
            w.SetPixelPosition(x, 0xC0);                                   // FUN_0216A140
            w.TouchBox = (-0x30, -0x10, 0, 0);
            w.State.SetIdleMotion(idle);                                   // 0x021B3F78
            w.State.SetPressedMotion(pressed);                             // 0x021B3FC4
            w.State.SetStateMotion(3, idle);                               // 0x021B3FB0
            w.State.LockAllOnPress = true;                                 // +0xB1 = 1
            w.State.OnEnd(4, end);                                         // 0x021B6760(…, 4, handler)
            return w;
        }
        _bButton = Button(_sub, 0x100, 0x510000, 0x510001, Cancel);              // 0x0214D3A4
        _aButton = Button(_sub, 0xCE, 0x510014, 0x510015, Confirm);             // 0x0214D3D4
        _pageButton = Button(_sub, 0x9C, 0x510006, 0x510007, () => ChangePage(0x510008));   // 0x0214D50C
        _backButton = Button(_main, 0x9C, 0x510008, 0x510009, () => ChangePage(0x510006));  // 0x0214D594
        _backButton.Visible = false;                                      // group +0x28 hidden
        if (PageButtonHidden)
        {
            _pageButton.State.SetState(_pageButton, 8);                    // vfunc 0x148(8), 0x021B65D8, vfunc 0xD8(0)
            _pageButton.Visible = false;
        }

        ClearList = new JGalaxyClearList(game, res, _data, _missionId, false, _sub);              // 0x0214E6E8(mission, 0)
        View = new StageViewPanel(game, _main, _battleRecord[0x75], PageButtonHidden ? 3 : 0, _battleRecord, res);   // 0x021C2B58 + 0x021C3718

        int music = Scenes.Ov02.JGalaxyTables.Load(p.Assets).StageInfoMusic[_galaxyId];   // 0x02169CE0
        game.PlayMusic(music, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);                           // FUN_02073EBC(2,1)
        AlWidgetState.InputLockAll = true;                                // 0x021B65BC
    }

    public bool Finished { get; private set; }
    public int MissionId => _missionId;
    public int StageId => _stageId;
    public int PlanetId => _planetId;
    public int GalaxyId => _galaxyId;
    /// <summary>True on the second page (group +0x28, reached with Start from the first page; screens swapped).</summary>
    public bool ClearListPage => _clearListPage;
    /// <summary>Mission +0xC bit 3: the first page's Start button is disabled and hidden (0x0214CD20).</summary>
    public bool PageButtonHidden => (_missionRecord[0x0C] & 8) != 0;
    public int MissionDataKind => _sourceKind;
    public JGalaxyClearList ClearList { get; }
    public StageViewPanel View { get; }
    /// <summary>The page buttons' idle motion (+0x2C / +0x30), switched by 0x0214D50C / 0x0214D594.</summary>
    public int PageButtonIdleMotion { get; private set; } = 0x510006;

    public void Update()
    {
        if (Finished) return;
        switch (_phase)
        {
            case Phase.FadeIn:
                if (_game.Fade.Step())                                        // 0x0214D184
                {
                    ClearList.Start();                                        // FUN_0214F538
                    AlWidgetState.InputLockAll = false;                       // 0x021B65CC
                    _group1Locked = false;                                    // 0x021B65E0(+0x24)
                    _phase = Phase.Viewing;
                }
                break;
            case Phase.Viewing:
                HandleInput();
                break;
            case Phase.FadeToOtherPage:
                if (_game.Fade.Step())
                {
                    _clearListPage = !_clearListPage;
                    if (_clearListPage) View.Leave();                         // 0x0214D61C: FUN_021C35FC
                    else View.Return();                                       // 0x0214D6CC: FUN_021C3564
                    _bButton.Visible = _aButton.Visible = !_clearListPage;    // the groups' vfunc 0xD8: +0x24, +0x28
                    _pageButton.Visible = !_clearListPage && !PageButtonHidden;
                    _backButton.Visible = _clearListPage;
                    _game.Fade.Start(FadeKind.FromBlack, 1);
                    _phase = Phase.FadeFromOtherPage;
                }
                break;
            case Phase.FadeFromOtherPage:
                if (_game.Fade.Step())                                        // 0x0214D698 / 0x0214D748
                {
                    if (_clearListPage) _group2Locked = false; else _group1Locked = false;
                    _phase = Phase.Viewing;
                }
                break;
            case Phase.FadeOut:
                if (_game.Fade.Step()) { Finish(); return; }                  // 0x0214D1E0
                break;
        }
        View.Preview?.Update(_game.Platform.Input);                           // tasks 0x021C4E40 / 0x021C3AA8
        _main.Update();
        _sub.Update();
        Draw();
    }

    private void HandleInput()
    {
        if (AlWidgetState.InputLockAll) return;
        var input = _game.Platform.Input;
        var trigger = input.Trigger;
        bool Touched(SpriteWidget w) => input.TouchTrigger && w.Contains(input.TouchX, input.TouchY);   // +0xAA = 1
        if (_clearListPage)
        {
            if (!_group2Locked && (trigger.HasFlag(PadButtons.Start) || Touched(_backButton))) Press(_backButton);
            return;
        }
        if (_group1Locked) return;
        if (trigger.HasFlag(PadButtons.B)) Press(_bButton);                   // key 0x20
        else if (trigger.HasFlag(PadButtons.A)) Press(_aButton);              // key 0x10
        else if (trigger.HasFlag(PadButtons.Start) && !PageButtonHidden) Press(_pageButton);   // key 0x8000
        else if (Touched(_bButton)) Press(_bButton);
        else if (Touched(_aButton)) Press(_aButton);
        else if (!PageButtonHidden && Touched(_pageButton)) Press(_pageButton);
    }

    private static void Press(SpriteWidget w) => w.State.SetState(w, 4);

    /// <summary>0x0214D50C / 0x0214D594.</summary>
    private void ChangePage(int idle)
    {
        _game.Fade.Start(FadeKind.ToBlack, 1);
        _game.Platform.Sound.PlayEffect(0x78, 0);
        AlWidgetState.InputLockAll = false;                                   // 0x021B65CC
        PageButtonIdleMotion = idle;
        _pageButton.State.SetIdleMotion(idle);                                 // 0x021B3F78 on +0x30 and +0x2C
        _backButton.State.SetIdleMotion(idle);
        _group1Locked = _group2Locked = true;                                  // 0x021B65D8 on +0x28 / +0x24
        _phase = Phase.FadeToOtherPage;
    }

    /// <summary>0x0214D3A4.</summary>
    private void Cancel()
    {
        _game.Platform.Sound.PlayEffect(0x78, 1);
        Leave(2);
    }

    /// <summary>0x0214D3D4.</summary>
    private void Confirm()
    {
        CopyMissionToStage();
        _game.Platform.Sound.PlayEffect(0x78, 0);
        Leave((_missionRecord[0x0C] & 8) == 0 ? 0 : 1);
    }

    /// <summary>0x021B65CC, then 0x0214D318: fade 3 at speed 1, task 0x0214D1E0, 0x021B65BC.</summary>
    private void Leave(int code)
    {
        _exitCode = code;
        _game.Fade.Start(FadeKind.ToBlack, 1);
        AlWidgetState.InputLockAll = true;
        _phase = Phase.FadeOut;
    }

    /// <summary>0x0214D3D4: FUN_0207538C(MissionData, mission +8) (<see cref="Ov06.BattleMission.Apply"/>), then the
    /// stage-work tail (<see cref="Ov06.BattleMission.ApplyJGalaxyConfirm"/>).</summary>
    private void CopyMissionToStage()
    {
        var res = new ResourceManager(_game.Platform.Assets);
        res.Mount("jgalaxy/jgalaxy.aar");                                // the archive JGalaxyStageInfo_Add mounted
        Ov06.BattleMission.Apply(_game, Ov06.MissionDataFile.Load(res, _sourceKind), _missionRecord[8], Ov06.RuleMessData.Load(res));
        Ov06.BattleMission.ApplyJGalaxyConfirm(_game.Globals, _missionRecord, _missionId);
    }

    private void Finish()
    {
        _game.Globals.Director.ExitCode = _exitCode;                  // DAT_020AFCB8 = +0x3C
        _game.Platform.Sound.ReleaseSceneSoundData();                         // FUN_020735E4
        AlWidgetState.InputLockAll = false;                           // 0x021B65CC
        Finished = true;
    }

    private void Draw()
    {
        var p = _game.Platform;
        // FUN_02043264: page 1 = main engine on top; the second page swaps the engines
        var mainScreen = _clearListPage ? p.BottomScreen : p.TopScreen;
        var subScreen = _clearListPage ? p.TopScreen : p.BottomScreen;
        if (View.Preview is { } preview) preview.DrawLayers(mainScreen);  // StageView stage layers (BG1–BG3)
        else mainScreen.Clear(0xFF000000);
        _main.Draw(mainScreen);
        ClearList.DrawLayers(subScreen);
        _sub.Draw(subScreen);
    }
}
