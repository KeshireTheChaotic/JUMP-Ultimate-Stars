using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Tests;

public sealed class JGalaxyStageInfoTests
{
    private static int Run(FakePlatform p, JGalaxyStageInfoScene s, Func<int, PadButtons>? inputs = null, int limit = 100)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, inputs?.Invoke(n) ?? 0, false, 0, 0);
            p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    [Fact]
    public void SceneLoadsCurrentMissionAndNativeDataFiles()
    {
        var platform = new FakePlatform();
        var game = new JusGame(platform, new TestExternals());
        var s = new JGalaxyStageInfoScene(game);
        Assert.Equal(game.Globals.Save.CurrentMission, s.MissionId);
        Assert.Equal(0, s.StageId);
        Assert.Equal(0, s.PlanetId);
        Assert.Equal(0, s.GalaxyId);
        Assert.InRange(s.MissionDataKind, 0, 1);
        Assert.Equal(-1, Run(platform, s, limit: 12));
        Assert.Contains(platform.TopScreen.Pixels.ToArray(), c => c != 0xFF000000u);
    }

    [Fact]
    public void CancelUsesNativeExitTwoAndDoesNotModifyStageState()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var before = game.Globals.Stage.Raw.ToArray();
        var s = new JGalaxyStageInfoScene(game);
        Assert.True(Run(p, s, n => n == 12 ? PadButtons.B : 0) > 12);
        Assert.Equal(2, game.Globals.Director.ExitCode);
        Assert.Equal(before, game.Globals.Stage.Raw);
        Assert.Contains((0x78, 1), p.SoundLog.Effects);
    }

    /// <summary>The boxes of the static initializer FUN_0216A140, 48 × 16 up-left of (256 / 206 / 156, 192).</summary>
    [Theory]
    [InlineData(230, 2)]
    [InlineData(180, 0)]
    public void TheButtonsTakeTouch(int x, int exit)
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        game.Globals.Stage.Reset();
        var s = new JGalaxyStageInfoScene(game);
        Run(p, s, limit: 40);
        if (exit == 2) CommuFriendPagesTests.Snapshot(p, "si1");
        Touch(p, s, 140, 185, 40);                                      // Start: the clear list page
        Assert.True(s.ClearListPage);
        if (exit == 2) CommuFriendPagesTests.Snapshot(p, "si2");
        Assert.NotEqual(p.BottomScreen.Pixels[186 * 256 + 140], p.BottomScreen.Pixels[186 * 256 + 60]);   // its own Start button
        Touch(p, s, x, 185, 40);                                        // the first page's buttons are hidden
        Assert.False(s.Finished);
        Touch(p, s, 140, 185, 40);
        Assert.False(s.ClearListPage);
        Touch(p, s, x, 170, 40);                                        // above the box
        Assert.False(s.Finished);
        Touch(p, s, x, 185, 60);
        Assert.True(s.Finished);
        Assert.Equal(exit, game.Globals.Director.ExitCode);
    }

    private static void Touch(FakePlatform p, JGalaxyStageInfoScene s, int x, int y, int frames)
    {
        var prev = default(InputState);
        for (int n = 1; n <= frames && !s.Finished; n++)
        {
            prev = InputState.Next(prev, 0, n == 2, x, y);
            p.Input = prev;
            s.Update();
        }
    }

    [Fact]
    public void ConfirmCopiesMissionFieldsAndReturnsFlagDrivenExit()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        game.Globals.Stage.Reset();
        var res = new ResourceManager(p.Assets);
        res.Mount("jgalaxy/jgalaxy.aar");
        var m = JGalaxyData.Load(res).Missions[0].Raw;
        var s = new JGalaxyStageInfoScene(game);
        Assert.True(Run(p, s, n => n == 12 ? PadButtons.A : 0) > 12);
        Assert.Equal((m[0x0C] & 8) == 0 ? 0 : 1, game.Globals.Director.ExitCode);
        Assert.Equal(m[0x0B], game.Globals.Stage.Raw[0x4B]);
        Assert.Equal(m[0x07], game.Globals.Stage.Raw[5] == 0xFF ? (byte)0xFF : game.Globals.Stage.Raw[5]);
        Assert.Contains((0x78, 0), p.SoundLog.Effects);
    }

    [Fact]
    public void ClearListHasTwoFadedPagesWithoutLeavingScene()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyStageInfoScene(game);
        Assert.False(s.PageButtonHidden);
        // Start = the page button's shortcut key 0x8000 (records 0x0216BA7C +0x24; 0x0214D50C / 0x0214D594)
        Run(p, s, n => n == 12 ? PadButtons.Start : 0, limit: 39);
        Assert.True(s.ClearListPage);
        Assert.False(s.Finished);
        Run(p, s, n => n == 2 ? PadButtons.B : 0, limit: 35);
        Assert.True(s.ClearListPage);                                  // B belongs to the hidden first page
        Run(p, s, n => n == 2 ? PadButtons.Start : 0, limit: 35);
        Assert.False(s.ClearListPage);
        Assert.False(s.Finished);
    }

    [Fact]
    public void FirstStoryPathCarriesMissionAndDeckIntoBothResultScenes()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        Assert.Equal(SaveLoadResult.Ok, game.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));
        var resources = new ResourceManager(p.Assets);
        resources.Mount("jgalaxy/jgalaxy.aar");
        var missionData = JGalaxyData.Load(resources);
        int id = Enumerable.Range(0, missionData.Missions.Count).First(i =>
            missionData.Missions[i].Raw[0x0B] > 0 &&
            (missionData.Missions[i].Raw[0x0C] & 8) == 0);
        game.Globals.Save.SetCurrentMission(id, false);
        game.Globals.Stage.Reset();

        var info = new JGalaxyStageInfoScene(game);
        Assert.True(Run(p, info, n => n == 12 ? PadButtons.A : 0) > 12);
        Assert.Equal(0, game.Globals.Director.ExitCode);
        Assert.Equal(missionData.Missions[id].Raw[0x0B], game.Globals.Stage.Raw[0x4B]);

        var deck = new DeckSelectScene(game, 5);
        // Native FUN_0215C4D0 restores the previous deck category. Explicitly choose a user deck.
        var tabKey = deck.Tab == 1 ? PadButtons.L : deck.Tab == 2 ? PadButtons.R : (PadButtons)0;
        Assert.True(RunTask(p, deck, n => n == 12 ? tabKey : n == 24 ? PadButtons.A : 0) > 24);
        Assert.Equal(0, game.Globals.Director.ExitCode);
        Assert.Equal(0, game.Globals.Battle.Raw[0x20]);

        var result = new ResultScene(game, 0);
        p.Clock += ResultScene.TweenDelay + TimeSpan.FromSeconds(1);   // the OS-tick waits 0x021660FC / 0x02166140
        Assert.True(RunTask(p, result, n => n == 250 ? PadButtons.A : 0, limit: 300) > 250);
        Assert.Equal(0, game.Globals.Director.ExitCode);

        game.Globals.Save.Image.Data[0x3DCC + id] = 0;
        game.Globals.Stage.Raw[0x4C] = 1;  // simulated objective completion by scene 12
        var storyResult = new JGalaxyResultScene(game);
        p.Clock += ResultMissionPanel.BannerDelay + TimeSpan.FromSeconds(1);   // the banner wait 0x021682A0
        Assert.True(RunTask(p, storyResult, n => n > 16 && n % 8 == 0 ? PadButtons.A : 0, limit: 600) > 16);   // A closes the reward windows, then the button
        Assert.True(game.Globals.Save.MissionCleared(id));
        Assert.Equal(0, game.Globals.Director.ExitCode);
        Assert.True(game.Globals.Save.AutoSaveRequested);
    }

    private static (FakePlatform P, JusGame Game, JGalaxyData Data) Setup(Func<JGalaxyData, int>? mission = null)
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var res = new ResourceManager(p.Assets);
        res.Mount("jgalaxy/jgalaxy.aar");
        var data = JGalaxyData.Load(res);
        if (mission is not null) game.Globals.Save.SetCurrentMission(mission(data), false);
        return (p, game, data);
    }

    [Fact]
    public void BWaitsForThePressedMotionBeforeTheHandler()
    {
        var (p, game, _) = Setup();
        var s = new JGalaxyStageInfoScene(game);
        Run(p, s, limit: 12);                                          // fade 2 done (0x0214D184)
        Run(p, s, n => n == 1 ? PadButtons.B : 0, limit: 1);
        Assert.Empty(p.SoundLog.Effects);                              // 0x0214D3A4 runs at the end of 0x510001 (10 frames)
        Assert.True(Jus.Game.Engine.AlWidgetState.InputLockAll);       // +0xB1: the press locks all input
        int n = Run(p, s, limit: 40);
        Assert.Equal([(0x78, 1)], p.SoundLog.Effects);
        Assert.InRange(n, 10 + 8, 10 + 11);                            // motion, then fade 3 at speed 1
        Assert.Equal(2, game.Globals.Director.ExitCode);
        Assert.False(Jus.Game.Engine.AlWidgetState.InputLockAll);
    }

    [Fact]
    public void ClearListSlidesInAfterTheFadeAndRevealsTheFirstOpenObjective()
    {
        var (p, game, data) = Setup(d => Enumerable.Range(0, d.Missions.Count).First(i => d.Missions[i].Raw[0x0B] >= 3));
        var s = new JGalaxyStageInfoScene(game);
        var cl = s.ClearList;
        Assert.Equal(unchecked((int)0xFFF00000), cl.Root.X);            // x = −256, motion stopped (vfunc 0x70)
        Run(p, s, limit: 8);
        Assert.Equal(unchecked((int)0xFFF00000), cl.Root.X);            // still waiting for FUN_0214F538
        Run(p, s, limit: 12);
        Assert.Equal(0, cl.Root.X);                                    // 'LI' to 0 at frame 8
        Assert.Equal(JGalaxyClearList.FrameX << 12, cl.Frame.X);       // the frame is only linked: it never moved
        // fresh save: nothing cleared, objective 0 revealed, the rest "？？？" (0x0216BCE4)
        Assert.Equal(1, cl.Flags >> 9 & 0x3F);
        Assert.Equal("？？？", cl.Texts[1]);
        Assert.All(cl.Checks, c => Assert.False(c.Visible));
        for (int i = 0; i < cl.Count; i++) Assert.Equal((JGalaxyClearList.IconY0 + i * JGalaxyClearList.RowStep) << 12, cl.Icons[i].Y);
        Assert.NotEqual("？？？", cl.Texts[0]);
    }

    [Fact]
    public void ClearListMarksTheMissionWhenItsUnlockBitIsSet()
    {
        var (p, game, data) = Setup(d => Enumerable.Range(0, d.Missions.Count).First(i =>
            BitConverter.ToInt16(d.Missions[i].Raw, 0x74) != -1 && BitConverter.ToInt16(d.Missions[i].Raw, 0x76) != -1));
        int id = game.Globals.Save.CurrentMission;
        int bit = BitConverter.ToInt16(data.Missions[id].Raw, 0x76);
        var img = game.Globals.Save.Image.Data;
        img[0x8F4 + (bit >> 3)] |= (byte)(1 << (bit & 7));             // 0x020B0BAC bit array
        _ = new JGalaxyStageInfoScene(game);
        Assert.Equal(0x20, img[0x3DCC + id] & 0x20);                   // asm 0x0214EA0C
        Assert.Contains((0x3DCC + id, 1), game.Globals.Save.Dirty);    // FUN_02073114
    }

    [Fact]
    public void StageViewPanelSlidesInAndShowsTheStageName()
    {
        var (p, game, data) = Setup(d => Enumerable.Range(0, d.Missions.Count).First(i => (d.Missions[i].Raw[0x0C] & 8) == 0));
        var s = new JGalaxyStageInfoScene(game);
        Assert.Equal(StageViewPanel.SlideFrom, s.View.Node.X);
        Run(p, s, limit: 8);
        Assert.Equal(0, s.View.Node.X);                                // motion 1: 256 → 0 over 8 frames, playing from FUN_021C3718
        Assert.Equal(0x810000, s.View.Bar.MotionId);
        Assert.InRange(s.View.Panel.MotionId, 0x810003, 0x810006);
        Assert.False(string.IsNullOrEmpty(s.View.Title));
        Assert.Contains(s.View.Lines.Count, new[] { 4, 6 });            // name, [two descriptions (FUN_021C38B8)], three rule lines
        // the second page hides the panel (FUN_021C35FC) and swaps the screens; the way back replays the slide
        Run(p, s, limit: 4);
        Run(p, s, n => n == 1 ? PadButtons.Start : 0, limit: 40);
        Assert.True(s.ClearListPage);
        Assert.False(s.View.Node.Visible);
        Assert.Equal(0x510008, s.PageButtonIdleMotion);
        Run(p, s, n => n == 1 ? PadButtons.Start : 0, limit: 26);
        Assert.False(s.ClearListPage);
        Assert.True(s.View.Node.Visible);
        Assert.Equal(0x510006, s.PageButtonIdleMotion);
    }

    [Fact]
    public void StagePreviewFollowsTheCameraPathAndScrollsOnPageTwo()
    {
        var (p, game, data) = Setup(d => Enumerable.Range(0, d.Missions.Count).First(i => (d.Missions[i].Raw[0x0C] & 8) == 0));
        var s = new JGalaxyStageInfoScene(game);
        var v = s.View.Preview;
        Assert.NotNull(v);                                             // mode 0: ALNodeImp::Create 0x021C3BA8
        Assert.True(v!.LayerCount > 0);                                // BattleMapBG_Create's shown layers
        Assert.InRange(v.Items.Count, 0, 4);                           // at most 4 item icons
        Assert.True(v.CameraRunning);
        Assert.Equal(0, v.PointIndex);
        // FUN_021C4D68: node +4 starts at point 0 + (0x80, 0x60) and moves by the velocity each frame (task 0x021C4E40)
        int x0 = v.Node.X, y0 = v.Node.Y, vx = v.Vx, vy = v.Vy;
        Assert.True(v.Frames > 0);
        Run(p, s, limit: 3);
        Assert.Equal(x0 + 3 * vx, v.Node.X);
        Assert.Equal(y0 + 3 * vy, v.Node.Y);
        int frames = v.Frames;
        Run(p, s, limit: frames - 2);                                  // counter reaches frames + 1 → next point
        Assert.Equal(1, v.PointIndex);
        Assert.Equal(0, v.Counter);
        // page 2 (FUN_021C35FC): camera paused, the pad scrolls 2 px per frame within the bounds (FUN_021C3488)
        Run(p, s, n => n == 1 ? PadButtons.Start : 0, limit: 40);
        Assert.True(s.ClearListPage);
        Assert.False(v.CameraRunning);
        Assert.True(v.ScrollRunning);
        int x1 = v.Node.X;
        Run(p, s, _ => PadButtons.Right, limit: 2000);
        Assert.Equal(v.Bounds.MinX << 12, v.Node.X);                   // Right → dx − 2 until x min
        Assert.True(x1 >= v.Node.X);
        Run(p, s, _ => PadButtons.Up, limit: 2000);
        Assert.Equal(v.Bounds.MaxY << 12, v.Node.Y);                   // Up → dy + 2 until y max
        // back (FUN_021C3564 → FUN_021C3538): the path restarts from point 0
        Run(p, s, n => n == 1 ? PadButtons.Start : 0, limit: 26);
        Assert.False(s.ClearListPage);
        Assert.True(v.CameraRunning);
        Assert.False(v.ScrollRunning);
    }

    /// <summary>BattleMapBG_Create runs the layers' animations in the preview too: with the camera standing still the
    /// picture of a stage with animations changes, that of one without does not. The stages cover every record kind.</summary>
    [Theory]
    [InlineData(1, true)]                                              // bg_gt: palettes (0, 1) and scrolling bands (2)
    [InlineData(3, true)]                                              // bg_kk: parallax (3) and an animated cell (5)
    [InlineData(8, true)]                                              // bg_hh: palettes and a cell on layer 3
    [InlineData(16, true)]                                             // bg_cu: priority bands (4)
    [InlineData(19, false)]                                            // bg_old_ig: none
    public void ThePreviewsBackgroundsAreAnimated(int stage, bool animated)
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var v = new StageViewPreview(game, new Engine.Stage(), stage);
        v.EnterScroll();                                               // the camera path stops
        v.DrawLayers(p.TopScreen);
        var first = p.TopScreen.Pixels.ToArray();
        CommuFriendPagesTests.Snapshot(p, $"pv{stage}a");
        for (int i = 0; i < 90; i++) v.Update(default);
        v.DrawLayers(p.TopScreen);
        CommuFriendPagesTests.Snapshot(p, $"pv{stage}b");
        Assert.Equal(!animated, p.TopScreen.Pixels.SequenceEqual(first));
        Assert.Equal(0, v.LayerAnims!.Layer(1).Count(a => a.Record.Kind == 5 && !a.Visible));   // no player filter here
    }

    /// <summary>FUN_02085314 in the preview: below its line 7 bg_cu's layer 2 has priority 2 instead of 3, so it is drawn
    /// in front of the parts of layer 3 it was behind.</summary>
    [Fact]
    public void ThePreviewsPriorityBandsReorderTheLayers()
    {
        var p = new FakePlatform();
        var v = new StageViewPreview(new JusGame(p, new TestExternals()), new Engine.Stage(), 16);
        v.EnterScroll();
        v.MoveBy(0, 1000);                                             // the top of the stage
        v.Update(default);
        var band = v.LayerAnims!.Layer(1).Single(a => a.Record.Kind == 4);
        int? line = null;
        for (int i = 0; i < 1000 && line is null; i++)
        {
            v.MoveBy(0, -1);
            v.Update(default);
            if (band.PriorityLines.Count == 1 && band.PriorityLines[0].Line == 0x60) line = i;
        }
        Assert.NotNull(line);
        Assert.Equal((3, 2), ((int)band.Priority, (int)band.PriorityLines[0].Priority));
        v.DrawLayers(p.TopScreen);
        CommuFriendPagesTests.Snapshot(p, "pvband");
        var split = p.TopScreen.Pixels.ToArray();
        band.PriorityLines.Clear();                                    // the same picture without the change
        v.DrawLayers(p.TopScreen);
        var flat = p.TopScreen.Pixels.ToArray();
        Assert.Equal(flat[..(0x60 * 256)], split[..(0x60 * 256)]);
        Assert.NotEqual(flat[(0x60 * 256)..], split[(0x60 * 256)..]);
    }

    /// <summary>An animated cell's palettes count from its bank's first used one (0x02040250): the standing frame of
    /// bg_kk's and bg_ss's cells is the picture that is in the map there.</summary>
    [Theory]
    [InlineData("bg_kk", 0, 0)]
    [InlineData("bg_ss", 1, 5)]
    public void AnimatedCellsUseTheirBanksPalettes(string stage, int which, int cell)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("stage/stage.aar");
        res.Mount($"stage/{stage}.aar");
        var r = Scenes.Ov06.BattleLayerAnimRecord.ReadAll(res.Read($"stage/{stage}.bin"))[1].Where(a => a.Kind == 5).ElementAt(which);
        var bank = Scenes.Ov06.BattleStageLayerView.Bank(res, 0x400101)!;
        var map = Ov06PackedMap.Load(res.Read(0x400001, (byte)'F'));
        int first = map.Entries[(r.S16(6) >> 3) * map.Width + (r.S16(4) >> 3)];
        Assert.Equal(first, bank.Blocks[cell].FirstTile + bank.BlockData(cell)![0] + (bank.Texture!.FirstPalette << 12));
    }

    [Fact]
    public void FixedDeckMissionsHaveNoStagePreview()
    {
        var (p, game, data) = Setup(d => Enumerable.Range(0, d.Missions.Count).First(i => (d.Missions[i].Raw[0x0C] & 8) != 0));
        var s = new JGalaxyStageInfoScene(game);
        Assert.Null(s.View.Preview);                                   // mode 3 skips ALNodeImp::Create
    }

    [Fact]
    public void FixedDeckMissionsUseStageViewModeThree()
    {
        var (p, game, data) = Setup(d => Enumerable.Range(0, d.Missions.Count).First(i => (d.Missions[i].Raw[0x0C] & 8) != 0));
        var s = new JGalaxyStageInfoScene(game);
        Assert.True(s.PageButtonHidden);
        Assert.Equal(0xA01029, s.View.Icon.MotionId);                  // mode 3 (StageView_Create)
        Assert.Equal(ShiftJis.Decode(game.Tables!.ReadRange(0x021D450C, 0x1C)), s.View.Title);
        Run(p, s, limit: 12);
        Run(p, s, n => n == 1 ? PadButtons.Start : 0, limit: 40);
        Assert.False(s.ClearListPage);                                 // the page button is disabled
    }

    private static int RunTask(FakePlatform p, ISceneTask task, Func<int, PadButtons> input, int limit = 80)
    {
        var state = default(InputState);
        for (int frame = 1; frame <= limit; frame++)
        {
            state = InputState.Next(state, input(frame), false, 0, 0);
            p.Input = state;
            task.Update();
            if (task.Finished) return frame;
        }
        return -1;
    }
}
