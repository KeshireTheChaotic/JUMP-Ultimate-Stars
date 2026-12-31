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
        Director = new SceneDirector(Globals, externals ?? new WindowsExternals(), Comm,
            CreateScene, (d, arg) => new AutoSaveTask(this, arg)) { Game = this, CommuBattleArgs = Tables?.CommuBattleArgs, Log = platform.Log };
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
        // overlay 1
        Register(SceneId.JGalaxyStageInfo, d => new Scenes.Ov01.JGalaxyStageInfoScene(this));                // 0x0214CD20
        Register(SceneId.DeckCheck, d => new Scenes.Ov02.DeckCheckScene(this, d.D.Params[5].Arg));           // jus_Scene05_Create 0x0206EA6C
        Register(SceneId.DeckSelect, d => new Scenes.Ov01.DeckSelectScene(this, d.D.Params[4].Arg & 0xFF));   // jus_Scene04_Create 0x0206E884
        Register(SceneId.StageSelect, d => new Scenes.Ov01.VsStageSelectScene(this, d.D.Params[6].Arg & 0xFF)); // jus_Scene06_Create
        Register(SceneId.RuleSelect, d => new Scenes.Ov01.VsRuleSelectScene(this, d.D.Params[7].Arg & 0xFF));   // jus_Scene07_Create 0x0206EB10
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
        // overlay 5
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
        // overlay 3, J Arena
        Register(SceneId.VsCall, d => new Scenes.Ov03.VsCallScene(this, d.D.Params[15].Arg)); // 0x0215B7D4
        Register(SceneId.JARankLst, d => new Scenes.Ov01.JArenaRankingListScene(this, d.D.Params[28].Arg)); // 0x02154154
        Register(SceneId.JArena21, d => new Scenes.Ov03.JArenaScene(this, d.D.Params[21].Arg));            // jus_Scene21_Create 0x0206F3CC
        Register(SceneId.JArena26, d => new Scenes.Ov03.JArenaScene(this, d.D.Params[26].Arg & 0xFF));     // jus_Scene26_Create 0x0206F9B8
        // jus_Scene23/24/27_Create: job = byte table 0x02092424/28/2C [Arg] (exported JUS tables)
        Register(SceneId.JArena23, d => new Scenes.Ov03.JArenaScene(this, NeedTables.JArenaJob(0, d.D.Params[23].Arg)));
        Register(SceneId.JArena24, d => new Scenes.Ov03.JArenaScene(this, NeedTables.JArenaJob(1, d.D.Params[24].Arg)));
        Register(SceneId.JArena27, d => new Scenes.Ov03.JArenaScene(this, NeedTables.JArenaJob(2, d.D.Params[27].Arg)));
        // overlay 7, communication menus
        Register(SceneId.CommuMenu35, d =>                                                                  // jus_Scene35_Create 0x0206FD54
        {
            if (Globals.Director.SceneChangeRequested)                                                     // FUN_0206E5F4
            {
                Globals.Director.SceneChangeRequested = false;
                ReseedRandom();                                                                            // OS_GetTick + FUN_02030F24
                Globals.Battle.Reset();                                                                    // FUN_020703D8
            }
            return Scenes.Ov07.CommuMenuScene.Create35(this);
        });
        Register(SceneId.CommuMenu38, d => Scenes.Ov07.CommuMenuScene.Create38(this));              // 0x0214DCA8
        Register(SceneId.CommuMenu39, d => Scenes.Ov07.CommuMenuScene.Create39(this));              // 0x0214DCC4
        Register(SceneId.CommuMenuWrlsWatchWait, d => new Scenes.Ov07.CommuWatchWait(this));              // jus_Scene36_Create, 0x02164344
        Register(SceneId.CommuMenuEntryDataEnt, d =>                                                      // jus_Scene37_Create 0x020701F0
        {
            d.D.Unk15 = 1;
            d.RequestScene(false, 4, 0x25, 0x25, 0xC);                                                 // the deck to delete when the list is full
            return new Scenes.Ov07.EntryDataScene(this, d.D.Params[37].Arg);                           // 0x021653CC
        });
        Register(SceneId.CommuMenuWiFiError, d => Comm.WiFi is null ? new Scenes.Ov07.WirelessErrorScene(this) : new Scenes.Ov07.WiFiErrorScene(this));   // 0x02165158
        Register(SceneId.MainCommunication, d => new Scenes.Ov07.MainCommunicationScene(this));           // Main_CommunicationAdd 0x02167FCC (direct)
        Register(SceneId.WiFiConnection, d => new Scenes.Ov08.WiFiConnectionScene(this));                  // WiFi_ConnectionAdd 0x02167960
        // overlay 0, Option and Ending
        Register(SceneId.Option, d => new Scenes.Ov00.OptionScene(this));                                  // Option_Add 0x02157138 (direct)
        Register(SceneId.Ending, d => new Scenes.Ov00.EndingScene(this));                                  // Ending_Add 0x0214E860 (direct)
        // overlay 6, battle. Stage table 0x02092D08 from the exported JUS tables.
        Register(SceneId.Battle11, d =>
        {
            var setup = Scenes.Ov06.BattleSetup.FromGlobals(this, 5);
            return new Scenes.Ov06.BattleLoading(this, () => new Scenes.Ov06.BattleScene(this, setup, StageTable));
        });
        Register(SceneId.Battle12, d => Battle(Scenes.Ov06.BattleSetup.Scene12(this, d.D)));
        Register(SceneId.Battle44, d => Battle(Scenes.Ov06.BattleSetup.FromGlobals(this, 6)));
        // overlay 4, J Quiz
        Register(SceneId.JQuiz31, d => new Scenes.Ov04.JQuizScene(this, SceneId.JQuiz31));
        Register(SceneId.JQuiz40, d => new Scenes.Ov04.JQuizScene(this, SceneId.JQuiz40));
        Register(SceneId.JQuiz18, d => new Scenes.Ov04.JQuizScene(this, SceneId.JQuiz18));
    }

    /// <summary>Battle_Add on this machine alone, or with the machines of the communication session.</summary>
    private ISceneTask Battle(Scenes.Ov06.BattleSetup setup) => new Scenes.Ov06.BattleLoading(this, () =>
        setup.Net ? new Net.NetBattle(this, setup, StageTable) : new Scenes.Ov06.BattleScene(this, setup, StageTable));

    /// <summary>Native host options. Default values retain the original single-console behaviour.</summary>
    public LocalPlay LocalPlay { get; } = new();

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
    /// <summary>The game's random generator (MT19937 FUN_02030F24/02031070 at *(0x020A0DA8)+4). See
    /// <see cref="ReseedRandom"/>.</summary>
    public Scenes.Ov06.Mt19937 BattleRandom { get; } = new();
    /// <summary>FUN_02030F24 with OS_GetTick's low word: at every boot (0x0206DF9C, so after a soft reset too), when the title
    /// leaves for the menu (0x0206E698) and when the communication menu opens after a scene change (0x0206FD54).</summary>
    public void ReseedRandom() => BattleRandom.Seed(OsTicks.LowWord(Platform.Clock));
    /// <summary>The JUS game tables (null when the data predates them).</summary>
    public Assets.JusTables? Tables { get; }
    private Assets.IOv06StageTable? StageTable => Tables is null ? null : new Assets.Ov06JusTablesStageTable(Tables);
    /// <summary>The global screen fade (0x0214BD50).</summary>
    public Engine.ScreenFade Fade { get; private set; }

    /// <summary>The second fader 0x0214BD70, shared by the deck editor's parts (ov05). Other scenes keep their own.</summary>
    public Engine.LayerFade Fade2 { get; private set; } = new();
    public GameGlobals Globals { get; } = new();
    public SceneDirector Director { get; }
    /// <summary>The communication session (CommGame.cpp). The host sets its <see cref="Net.Comm.CommSession.Network"/>;
    /// without one no session can be opened.</summary>
    public Net.Comm.CommSession Comm { get; }

    /// <summary>Makes a connection to the Wi-Fi service (the game's DWC library); set by the host program. Null = no Wi-Fi.</summary>
    public Func<Net.Wfc.IWfcService>? WfcService { get; set; }
    public long FrameCount { get; private set; }

    private Assets.JusTables NeedTables => Tables ?? throw new InvalidDataException("jus/arm9tables.json is missing: run `jus extract` again");

    /// <summary>Say how a scene is made.</summary>
    public void Register(SceneId id, Func<SceneDirector, ISceneTask> factory) => _scenes[id] = factory;

    /// <summary>Boot: load the save (RecordLoad, via the boot autosave/load task in FUN_0206df9c), then
    /// start the scene director.</summary>
    public void Start() => Boot(Director.X.BootedForCommunication);

    /// <param name="communication">0x0206DD30: the parameter of the last reset is not 0.</param>
    private void Boot(bool communication)
    {
        ReseedRandom();                                                               // FUN_0206DF9C
        NewGame.ResetSave(this);                                                      // FUN_02070D64
        Globals.Stage.Reset();                                                        // FUN_020704F4: FUN_020704A8,
        Globals.Battle.Reset();                                                       // FUN_020703D8,
        Globals.Session.ResetSlots();                                                 // FUN_0207062C, 0x020AFE40 = 0
        Globals.Session.Unk00 = 0;
        var result = Globals.Save.Load(Platform.Save);
        Platform.Log($"save: {result} (progress flags 0x{Globals.Save.ProgressFlags:X}, play {Globals.Save.PlayFrames / 60} s)");
        BootTask = BootLoadTask.Needed(result) ? new BootLoadTask(this, result) : null;   // FUN_02075DF0
        _bootForCommunication = communication;
        if (BootTask is null) FinishBoot();
    }

    /// <summary>The message about a damaged save, while the boot waits for it; then no scene runs.</summary>
    public BootLoadTask? BootTask { get; private set; }
    private bool _bootForCommunication;

    /// <summary>The rest of FUN_0206DF9C, then the director's start FUN_0206E134.</summary>
    private void FinishBoot()
    {
        ApplyConsoleSettings();
        Globals.Battle.Raw[0x20] = (byte)(Scenes.Ov05.DeckSaveData.DeckCount(Globals.Save.Image.Data) == 0 ? 1 : 0);   // 0x0206E024
        Globals.Battle.Raw[0x24] = 0;
        Director.Init(_bootForCommunication);
    }

    /// <summary>FUN_02071DAC (boot, after the load in FUN_0206DF9C, and after "erase all data"): the console's owner name goes
    /// into the save's own player record, then the save's sound settings are applied. Left out: the four bytes of the MAC
    /// address at record +0x3C, which the port has only in the save.</summary>
    internal void ApplyConsoleSettings()
    {
        NewGame.SetOwnerName(Globals.Save.Image.Data, Platform.OwnerName);
        ApplySoundSettings();
    }

    /// <summary>The sound part of FUN_02071DAC: FUN_02071E24(save +0x8D8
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
    /// (FUN_0205497C → FUN_02054990 → 0x020AAE04…), calls the user handler 0x020AADF8 only if one is set
    /// (FUN_02054A20; this game never sets one), then spins forever at 0x0205495C / 0x02054960 with IRQs masked
    /// (exception entry). No game task, vblank handler or soft-reset check runs again, so the screens keep their
    /// last image and nothing reacts to input. Only the host can end it.</summary>
    public void Halt(string reason)
    {
        if (Halted) return;
        Halted = true;
        Platform.Log($"ARM9 exception, game frozen (OSi_ExceptionHandler 0x02054908 → loop 0x0205495C): {reason}");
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
        Fade2 = new Engine.LayerFade();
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
        // The sound frame task (FUN_0207330C, made at boot by FUN_02073134), the director (FUN_0206E134) and a scene's task
        // (unless it sets its own, like the battle) have the priority 0x80000, and among equal ones the newest runs first
        // (FUN_0201CCA0): in the original the scene runs, then the director, then the sound. Here a new scene runs in the frame
        // the director makes it in and its end is seen a frame later, so it lasts as many frames as there.
        Platform.Sound.FrameTick();
        if (BootTask is { } boot)
        {
            boot.Update();
            if (boot.Finished)
            {
                BootTask = null;
                FinishBoot();
            }
            FrameCount++;
            return;
        }
        // the objects CommInit creates have the priority 0x2000, so they run before all of these
        Comm.Update();
        Director.Update();
        Director.Current?.Update();
        Comm.Wrappers.Antenna.Update();
        Comm.Wrappers.Antenna.Draw(Platform.TopScreen);
        Comm.Wrappers.Loading.Draw(Platform.TopScreen);
        FrameCount++;
    }

    public bool HasScene(SceneId id) => _scenes.ContainsKey(id);

    private ISceneTask CreateScene(SceneDirector d, SceneId id)
    {
        return _scenes.TryGetValue(id, out var f) ? f(d) : throw new InvalidOperationException($"no scene {(int)id}");
    }
}
