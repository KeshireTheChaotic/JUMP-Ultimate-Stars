using Jus.Game.Scenes;

namespace Jus.Game;

/// <summary>The game: owns the global state and the scene director and runs one frame at a time.
/// Hosts call <see cref="Frame"/> at the original refresh rate (~59.83 Hz).</summary>
public sealed class JusGame
{
    private readonly Dictionary<SceneId, Func<SceneDirector, ISceneTask>> _scenes = [];

    public JusGame(IPlatform platform, ISceneExternals? externals = null)
    {
        Platform = platform;
        Engine.AlWidgetState.InputLockAll = false;        // a fresh boot: .bss DAT_021D5160 = 0 (the port keeps it per thread)
        // the JUS game tables exported from the player's ROM (jus extract → Data/jus/arm9tables.json)
        Tables = Assets.JusTables.TryLoad(platform.Assets);
        Comm = new Net.Comm.CommSession(this);
        Director = new SceneDirector(Globals, externals ?? new UntranslatedExternals(platform.Log), Comm,
            CreateScene, (d, arg) => new AutoSaveTask(this, arg)) { CommuBattleArgs = Tables?.CommuBattleArgs, Log = platform.Log };
        Director.SceneCreated += id => platform.Log(id is { } s
            ? $"scene {(int)s:D2} {s} (overlay {SceneTable.All[(int)s].Overlay})"
            : $"autosave (arg {Globals.Director.AutoSaveArg})");
        // jus_Scene_Update before an exit: brightness -16 on both displays, display reset (FUN_0206e064)
        Director.SceneExiting += () =>
        {
            foreach (var s in new[] { platform.TopScreen, platform.BottomScreen })
            {
                s.Brightness = -16;
                s.Clear(0xFF000000);
            }
        };
        Fade = new Engine.ScreenFade(platform);
        if (Tables is null) platform.Log("JUS tables (jus/arm9tables.json) not found: re-run `jus extract`; scenes that need them use stand-ins");
        else
        {
            Scenes.Ov00.CommonInfo.SeriesCode = c => (uint)c < (uint)Tables.SeriesCodes.Length ? Tables.SeriesCodes[c] : null;
            Scenes.Ov00.CommonInfo.RandomName = Tables.CommonInfoRandom;
            Scenes.Ov00.CommonInfo.CloseName = Tables.OptionClose;
            if (Tables.PasswordAlphabet is { } alphabet) Scenes.Ov05.DeckPassword.Alphabet = alphabet;   // ov12 0x021D4324
        }
        Register(SceneId.Copyright, d => new Scenes.Ov00.CopyrightScene(this));
        Register(SceneId.Title, d => new Scenes.Ov00.TitleScene(this));
        Register(SceneId.Opening, d => new Scenes.Ov00.OpeningScene(this));
        Register(SceneId.TopMenu, d => new Scenes.Ov00.TopMenuScene(this, d.D.MenuCursor));     // jus_Scene03_Create
        Register(SceneId.JGalaxy, d =>
        {
            Globals.Stage.Reset();                                                              // jus_Scene16_Create: FUN_020704a8
            return new Scenes.Ov02.JGalaxyScene(this, d.D.Params[16].Arg);
        });
        // overlay 1 (subagent translation, merged 2026-11-10; artwork still stand-in text panels)
        Register(SceneId.JGalaxyStageInfo, d => new Scenes.Ov01.JGalaxyStageInfoScene(this));                // 0x0214CD20
        Register(SceneId.DeckCheck, d => new Scenes.Ov02.DeckCheckScene(this, d.D.Params[5].Arg));           // jus_Scene05_Create 0x0206EA6C
        Register(SceneId.DeckSelect, d => new Scenes.Ov01.DeckSelectScene(this, d.D.Params[4].Arg & 0xFF));   // jus_Scene04_Create 0x0206E884
        Register(SceneId.StageSelect, d => (d.D.Params[6].Arg & 0xFF) is <= 3                              // jus_Scene06_Create
            ? new Scenes.Ov01.VsStageSelectScene(this, d.D.Params[6].Arg & 0xFF)
            : new PlaceholderScene(this, SceneId.StageSelect));
        Register(SceneId.RuleSelect, d => (d.D.Params[7].Arg & 0xFF) is <= 8                         // jus_Scene07_Create 0x0206EB10
            ? new Scenes.Ov01.VsRuleSelectScene(this, d.D.Params[7].Arg & 0xFF)
            : new PlaceholderScene(this, SceneId.RuleSelect));
        Register(SceneId.JAMisnResult, d =>
        {
            Scenes.Ov01.ArenaMissionRecords.BeforeResult(Globals); // jus_Scene25_Create 0x0206F734
            return new Scenes.Ov01.JArenaMissionResultScene(this);
        });
        Register(SceneId.JAMissionTry, d =>
        {
            Globals.Stage.Reset(); // jus_Scene22_Create 0x0206F654
            return new Scenes.Ov01.JArenaMissionTryScene(this, d.D.Params[22].Arg);
        });
        Register(SceneId.Result13, d => new Scenes.Ov01.ResultScene(this, d.D.Params[13].Arg & 0xFF));        // jus_Scene13_Create 0x0206EFF0
        Register(SceneId.JGalaxyResult, d => new Scenes.Ov01.JGalaxyResultScene(this));                      // 0x0214DCB0
        Register(SceneId.Result45, d => new Scenes.Ov01.ResultScene(this, 4));                               // jus_Scene45_Create 0x0207037C
        // overlay 5 (subagent translation, merged 2026-11-10; deck rules translated, editing UI a stand-in)
        Register(SceneId.DeckMakeTutorial, d => new Scenes.Ov05.DeckMakeTutorialScene(this)); // 0x02161184
        Register(SceneId.Demo, d => new Scenes.Ov02.DemoScene(this, d.D.Params[14].Arg)); // 0x02157220
        Register(SceneId.Input, d => new Scenes.Ov05.InputScene(this, d.D.Params[8].Arg)); // 0x0215F41C
        Register(SceneId.DeckMake, d =>                                                                      // jus_Scene09_Create 0x0206EC18
        {
            if (d.D.Unk17 == 0) d.G.Session.ResetSlots();                                                    // FUN_0207062c
            return new Scenes.Ov05.DeckMakeScene(this, d.D.Params[9].Arg);
        });
        Register(SceneId.Database, d => new Scenes.Ov05.DatabaseScene(this,d.D.Params[32].Arg));
        Register(SceneId.JPower, d => { d.D.Unk17=1; return Scenes.Ov05.JPowerScene.Create(this,d.D.Params[30].Arg); });
        Register(SceneId.JPowerKomaList, d => new Scenes.Ov05.JPowerKomaListScene(this,d.D.Params[29].Arg));
        Register(SceneId.KomaBook, d => { d.G.Session.ResetSlots(); return new Scenes.Ov05.KomaBookScene(this); });   // jus_Scene33_Create 0x0206FCA8
        // overlay 3, J Arena (subagent translation, merged 2026-11-10; the menu, job 0, is translated, other jobs are stand-ins).
        Register(SceneId.VsCall, d => new Scenes.Ov03.VsCallScene(this, d.D.Params[15].Arg)); // 0x0215B7D4
        Register(SceneId.JARankLst, d => new Scenes.Ov01.JArenaRankingListScene(this, d.D.Params[28].Arg)); // 0x02154154
        Register(SceneId.JArena21, d => new Scenes.Ov03.JArenaScene(this, d.D.Params[21].Arg));            // jus_Scene21_Create 0x0206F3CC
        Register(SceneId.JArena26, d => new Scenes.Ov03.JArenaScene(this, d.D.Params[26].Arg & 0xFF));     // jus_Scene26_Create 0x0206F9B8
        if (Tables is { } jt)
        {
            // jus_Scene23/24/27_Create: job = byte table 0x02092424/28/2C [Arg] (exported JUS tables)
            Register(SceneId.JArena23, d => new Scenes.Ov03.JArenaScene(this, jt.JArenaJob(0, d.D.Params[23].Arg)));
            Register(SceneId.JArena24, d => new Scenes.Ov03.JArenaScene(this, jt.JArenaJob(1, d.D.Params[24].Arg)));
            Register(SceneId.JArena27, d => new Scenes.Ov03.JArenaScene(this, jt.JArenaJob(2, d.D.Params[27].Arg)));
        }
        // overlay 7, communication menus
        Register(SceneId.CommuMenu35, d =>                                                                  // jus_Scene35_Create 0x0206FD54
        {
            if (Globals.Director.SceneChangeRequested)                                                     // FUN_0206E5F4
            {
                Globals.Director.SceneChangeRequested = false;
                d.X.ReseedRandom();                                                                        // OS_GetTick + FUN_02030F24
                Globals.Battle.Reset();                                                                    // FUN_020703D8
            }
            return Scenes.Ov07.CommuMenuScene.Create35(this);
        });
        Register(SceneId.CommuMenu38, d => Scenes.Ov07.CommuMenuScene.Create38(this));              // 0x0214DCA8
        Register(SceneId.CommuMenu39, d => Scenes.Ov07.CommuMenuScene.Create39(this));              // 0x0214DCC4
        Register(SceneId.CommuMenuWrlsWatchWait, d => new Scenes.Ov07.CommuWatchWait(this));              // jus_Scene36_Create, 0x02164344
        Register(SceneId.CommuMenuEntryDataEnt, d => new Scenes.Ov07.EntryDataScene(this, d.D.Params[37].Arg));   // jus_Scene37_Create, 0x021653CC
        Register(SceneId.CommuMenuWiFiError, d => Comm.WiFi is null ? new Scenes.Ov07.WirelessErrorScene(this) : new Scenes.Ov07.WiFiErrorScene(this));   // 0x02165158
        Register(SceneId.WiFiConnection, d => new Scenes.Ov08.WiFiConnectionScene(this));                  // WiFi_ConnectionAdd 0x02167960
        // overlay 0, Option and Ending (subagent translation, merged 2026-11-10; Option nearly complete, Ending's first two parts stand-ins)
        Register(SceneId.Option, d => new Scenes.Ov00.OptionScene(this));                                  // Option_Add 0x02157138 (direct)
        Register(SceneId.Ending, d => new Scenes.Ov00.EndingScene(this));                                  // Ending_Add 0x0214E860 (direct)
        // overlay 6, battle (subagent translation, merged 2026-11-10; a shell: stage, characters idle, camera, exit codes on
        // stand-in keys). Stage table 0x02092D08 from the exported JUS tables.
        Register(SceneId.Battle11, d => new Scenes.Ov06.BattleScene(this, Scenes.Ov06.BattleSetup.FromGlobals(this, 5), StageTable));
        Register(SceneId.Battle12, d => Battle(Scenes.Ov06.BattleSetup.Scene12(this, d.D)));
        Register(SceneId.Battle44, d => Battle(Scenes.Ov06.BattleSetup.FromGlobals(this, 6)));
        // overlay 4, J Quiz (subagent translation, merged 2026-11-10; partial, see TODO.md)
        Register(SceneId.JQuiz31, d => new Scenes.Ov04.JQuizScene(this, SceneId.JQuiz31));
        Register(SceneId.JQuiz40, d => new Scenes.Ov04.JQuizScene(this, SceneId.JQuiz40));
        Register(SceneId.JQuiz18, d => new Scenes.Ov04.JQuizScene(this, SceneId.JQuiz18));
    }

    /// <summary>Battle_Add on this machine alone, or with the machines of the communication session.</summary>
    private ISceneTask Battle(Scenes.Ov06.BattleSetup setup) =>
        setup.Net ? new Net.NetBattle(this, setup, StageTable) : new Scenes.Ov06.BattleScene(this, setup, StageTable);

    public IPlatform Platform { get; private set; }

    /// <summary>Run with another platform object until the result is disposed (a network battle's
    /// <see cref="Net.RollbackPlatform"/>).</summary>
    internal IDisposable UsePlatform(IPlatform platform)
    {
        var restore = new PlatformRestore(this, Platform);
        Platform = platform;
        return restore;
    }

    private sealed class PlatformRestore(JusGame game, IPlatform old) : IDisposable
    {
        public void Dispose() => game.Platform = old;
    }

    /// <summary>DAT_0214BC1C, for the rollback state.</summary>
    internal int LoadedMusic { get => _music; set => _music = value; }

    // jus_Scene21_Exit 0x0206F3E4, next job 3: local J Arena VS CPU chain.
    private static bool IsArenaVs(SceneDirector d) => d.D.BattleKind == 3 && d.D.Params[12].Back == (int)SceneId.JArena21;
    /// <summary>The game's random generator (MT19937 FUN_02030F24/02031070 at *(0x020A0DA8)+4), seeded with the OS tick
    /// at boot (FUN_0206DF9C); here from the clock.</summary>
    public Scenes.Ov06.Mt19937 BattleRandom { get; } = new((uint)Environment.TickCount);
    /// <summary>The JUS game tables (null when the data predates them).</summary>
    public Assets.JusTables? Tables { get; }
    private Assets.IOv06StageTable? StageTable => Tables is null ? null : new Assets.Ov06JusTablesStageTable(Tables);
    /// <summary>The global screen fade (0x0214BD50).</summary>
    public Engine.ScreenFade Fade { get; private set; }
    public GameGlobals Globals { get; } = new();
    public SceneDirector Director { get; }
    /// <summary>The communication session (CommGame.cpp). The host sets its <see cref="Net.Comm.CommSession.Network"/>;
    /// without one no session can be opened.</summary>
    public Net.Comm.CommSession Comm { get; }

    /// <summary>Makes a connection to the Wi-Fi service (the game's DWC library); set by the host program. Null = no Wi-Fi.</summary>
    public Func<Net.Wfc.IWfcService>? WfcService { get; set; }
    public long FrameCount { get; private set; }

    /// <summary>Register a translated scene. Unregistered scenes run as <see cref="PlaceholderScene"/>.</summary>
    public void Register(SceneId id, Func<SceneDirector, ISceneTask> factory) => _scenes[id] = factory;

    /// <summary>Boot: load the save (RecordLoad, via the boot autosave/load task in FUN_0206df9c), then
    /// start the scene director.</summary>
    public void Start() => Boot(Director.X.BootedForCommunication);

    /// <param name="communication">0x0206DD30: the parameter of the last reset is not 0.</param>
    private void Boot(bool communication)
    {
        var result = Globals.Save.Load(Platform.Save);
        Platform.Log($"save: {result} (progress flags 0x{Globals.Save.ProgressFlags:X}, play {Globals.Save.PlayFrames / 60} s)");
        ApplySoundSettings();
        Director.Init(communication);
    }

    /// <summary>The sound part of FUN_02071DAC (boot, after the load in FUN_0206DF9C): FUN_02071E24(save +0x8D8
    /// bit 0x100000) → mono, FUN_02071EA8(+0x8DC) → music volume, FUN_02071ED8(+0x8DD) → effect volume. They
    /// write the save only when the value differs, which it never does here.</summary>
    private void ApplySoundSettings()
    {
        if (Platform.Sound is not Scenes.Ov00.IOptionSoundSettings s) return;
        var save = Globals.Save;
        s.SetMono((save.ProgressFlags & 0x100000) != 0);
        s.SetMusicVolume(save.Image.Data[0x8DC]);
        s.SetEffectVolume(save.Image.Data[0x8DD]);
    }

    private Engine.BgmData? _bgm;
    private int _music = -1;                 // DAT_0214bc1c: the music id last requested

    /// <summary>FUN_020734e0(id) + FUN_0207361c(id, arg): start background music. A new id is looked up in
    /// the BGM table and marked as heard in the save (FUN_02071514); the sequence then starts.</summary>
    public void PlayMusic(int id, int arg)
    {
        LoadMusic(id);
        Platform.Sound.PlayMusic(id, arg);
    }

    /// <summary>The bookkeeping half of <see cref="PlayMusic"/> (FUN_020734E0: the heard flag); the sequence is
    /// started separately by FUN_0207361C (<c>Platform.Sound.PlayMusic</c>).</summary>
    public void LoadMusic(int id)
    {
        if (_music != id)
        {
            _music = id;
            try
            {
                _bgm ??= new Engine.BgmData(Assets.Dscp.Unpack(Platform.Assets.Read("bin/bgm.bin")));
                int index = _bgm.IndexOf(id);
                if (index >= 0) Globals.Save.MarkBgmHeard(index);
            }
            catch (IOException) { }          // no table: only the heard flag is skipped
        }
    }

    private bool _resetRequested;

    /// <summary>The ARM9 has stopped in the exception handler (see <see cref="Halt"/>).</summary>
    public bool Halted { get; private set; }

    /// <summary>A CPU exception on the ARM9 (data abort etc.): OSi_ExceptionHandler 0x02054908 (installed by
    /// OS_InitException 0x02054A8C) calls the hook at 0x020AAE00 only if it is set, saves the registers
    /// (FUN_0205497C â†’ FUN_02054990 â†’ 0x020AAE04â€¦), calls the user handler 0x020AADF8 only if one is set
    /// (FUN_02054A20; this game never sets one), then spins forever at 0x0205495C / 0x02054960 with IRQs masked
    /// (exception entry). No game task, vblank handler or soft-reset check runs again, so the screens keep their
    /// last image and nothing reacts to input. Only the host can end it.</summary>
    public void Halt(string reason)
    {
        if (Halted) return;
        Halted = true;
        Platform.Log($"ARM9 exception, game frozen (OSi_ExceptionHandler 0x02054908 â†’ loop 0x0205495C): {reason}");
    }

    /// <summary>L+R+Select+Start while soft reset is allowed: FUN_0206dcec(0), run at the start of the
    /// next frame.</summary>
    /// <param name="parameter">OS_ResetSystem's parameter: 1 starts in the communication menu (0x0206DD30).</param>
    public void RequestSoftReset(int parameter = 0) => (_resetRequested, _resetParameter) = (true, parameter);
    private int _resetParameter;

    /// <summary>FUN_0206dcec(param): shut down communication (FUN_0208b784(1)), stop all sound
    /// (FUN_02073410), switch off every BG layer on both engines (DISPCNT &amp;= ~0x1F00), then
    /// OS_ResetSystem(param) (FUN_020552d0: stops DMA, masks IRQs, reboots). The reboot clears .bss and
    /// runs the boot path again, which reloads the save from backup memory and starts at scene 0.</summary>
    private void SoftReset()
    {
        Platform.Log("soft reset (OS_ResetSystem)");
        (Director.Current as IDisposable)?.Dispose();                                 // a network battle runs on its own platform object
        Comm.Reboot();
        Platform.Sound.StopAll();
        foreach (var s in new[] { Platform.TopScreen, Platform.BottomScreen }) s.Clear(0xFF000000);
        Globals.Reboot();
        Engine.AlWidgetState.InputLockAll = false;        // .bss cleared by the reboot (DAT_021D5160)
        _music = -1;
        Fade = new Engine.ScreenFade(Platform);
        Boot(_resetParameter != 0);
    }

    /// <summary>One frame: the director runs first (it is the first task the original registers),
    /// then the current scene.</summary>
    public void Frame()
    {
        if (Halted) return;
        if (_resetRequested)
        {
            _resetRequested = false;
            SoftReset();
        }
        // The sound frame task (FUN_0207330c) is registered at boot before the director (FUN_0206DDB4 runs
        // FUN_0206DF9C → FUN_02073134, then FUN_0206E134); its run order relative to the director and the
        // scene tasks (task priorities) is not traced. It runs first here.
        Platform.Sound.FrameTick();
        // the objects CommInit creates with priority 0x2000; their order among the tasks is not traced either
        Comm.Update();
        Director.Update();
        Director.Current?.Update();
        FrameCount++;
    }

    private ISceneTask CreateScene(SceneDirector d, SceneId id)
    {
        if (_scenes.TryGetValue(id, out var f)) return f(d);
        Platform.TopScreen.Brightness = Platform.BottomScreen.Brightness = 0;
        Platform.Log($"Scene {(int)id:D2} {id} is unavailable in this build.");
        return new PlaceholderScene(this, id);
    }
}

/// <summary>Reports an unavailable scene without sending an exit code to the scene director.</summary>
public sealed class PlaceholderScene(JusGame game, SceneId id) : ISceneTask
{
    public bool Finished => false;

    public void Update()
    {
        var top = game.Platform.TopScreen;
        top.Clear(0xFF101828);
        top.DrawText(8, 8, $"Scene {(int)id:D2}  {id}");
        top.DrawText(8, 28, "Unavailable in this build.");
        game.Platform.BottomScreen.Clear(0xFF0B1220);
    }
}

/// <summary>AutoSaveLoad::AutoSave_Add 0x02075A84 (main module, AutoSaveLoad.cpp; work 0x1C, +0x18 = arg == 1):
/// soft reset off (FUN_0206dcdc(0)), a CommonWindow (0x021BA49C(1, 1, 1)) with message 0x10 in wait mode
/// (0x021BAD88(w, 1)), Secret_Create, fade from black (2, 1).
/// - Task 0x02075BC0, once the fade is done: Record::RecordSave, close the window (0x021BACE0, waited for
///   synchronously), soft reset on. Save failed: message 0x11, 20 frames, FUN_0206dd40 (stop sound, end
///   communication, halt). Otherwise, arg â‰  1: fade to black (3, 1) â†’ task 0x02075D64; arg = 1: message
///   0x7B, task 0x02075D00 (SE 0x78/0xB after 8 frames; when the window reports its end, fade to black).
/// - Task 0x02075D64, once the fade is done: destroy Secret and the window, end the task.
/// RecordSave is <see cref="SaveWork.Save"/>: the task waits one frame per chunk it wrote (FUN_02034C94 runs a
/// whole engine frame after each write). Not translated (unknown): the failure halt FUN_0206DD40 (the port's
/// storage only fails when too small; the task then shows message 0x11 and stops), CommonWindow (drawn as text;
/// its end condition is not read, so the arg = 1 path continues right after the SE) and Secret.</summary>
public sealed class AutoSaveTask : ISceneTask
{
    private enum Step { FadeIn, Saving, Failed, Message, FadeOut }

    private readonly JusGame _game;
    private readonly bool _boot;             // +0x18
    private Step _step = Step.FadeIn;
    private int _counter;                    // +0x14
    private int _message = 0x10;

    public AutoSaveTask(JusGame game, int arg)
    {
        _game = game;
        _boot = arg == 1;
        game.Globals.SoftResetEnabled = false;                   // FUN_0206dcdc(0)
        game.Fade.Start(Engine.FadeKind.FromBlack, 1);           // FUN_02073ebc(2, 1)
    }

    public bool Finished { get; private set; }

    public void Update()
    {
        if (Finished) return;
        bool fadeDone = _game.Fade.Step();
        switch (_step)
        {
            case Step.FadeIn:                                    // 0x02075BC0
                if (!fadeDone) break;
                var (ok, frames) = _game.Globals.Save.Save(_game.Platform.Save);    // Record::RecordSave
                if (!ok) { _message = 0x11; _step = Step.Failed; break; }
                _counter = frames;                               // the frames RecordSave spends in FUN_02034C94
                _step = Step.Saving;
                if (_counter > 0) break;
                goto case Step.Saving;
            case Step.Saving:
                if (_counter > 0 && --_counter > 0) break;
                _game.Globals.SoftResetEnabled = true;           // FUN_0206dcdc(1)
                if (!_boot)
                {
                    _game.Fade.Start(Engine.FadeKind.ToBlack, 1);
                    _step = Step.FadeOut;
                }
                else
                {
                    _counter = 8;
                    _message = 0x7B;
                    _step = Step.Message;
                }
                break;
            case Step.Message:                                   // 0x02075D00
                if (_counter != 0 && --_counter == 0)
                {
                    _game.Platform.Sound.PlayEffect(0x78, 0xB);
                    _game.Fade.Start(Engine.FadeKind.ToBlack, 1);    // window end: unknown (see summary)
                    _step = Step.FadeOut;
                }
                break;
            case Step.FadeOut:                                   // 0x02075D64
                if (fadeDone) Finished = true;
                break;
            case Step.Failed:                                    // message 0x11, then FUN_0206DD40 (not translated)
                break;
        }
        var bottom = _game.Platform.BottomScreen;
        bottom.Clear(0xFF000000);
        bottom.DrawText(8, 88, $"CommonWindow message 0x{_message:X2}");
    }
}


