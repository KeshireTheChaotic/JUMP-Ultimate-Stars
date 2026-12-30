using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov02;

namespace Jus.Game.Tests;

public sealed class JGalaxyTests
{
    private static JGalaxyData Data()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("jgalaxy/jgalaxy.aar");
        return JGalaxyData.Load(res);
    }

    [Fact]
    public void TablesFollowTheHeaderCounts()
    {
        var d = Data();
        Assert.Equal((5, 36, 65, 142), (d.Galaxies.Count, d.Planets.Count, d.Stages.Count, d.Missions.Count));
        Assert.Equal(["Earth", "J-SPACE", "J-GALAXY", "J-BLACKHOLE"], d.Galaxies.Take(4).Select(g => g.Name));
        Assert.Equal("Planet Earth", d.Planets[0].Name);
        // every planet listed by a galaxy points back at it, and every stage at its planet
        for (int g = 0; g < d.Galaxies.Count; g++)
            foreach (var p in d.Galaxies[g].Planets) Assert.Equal(g, d.Planets[p].Galaxy);
        for (int p = 0; p < d.Planets.Count; p++)
            foreach (var s in d.Planets[p].Stages) Assert.Equal(p, d.Stages[s].Planet);
        for (int s = 0; s < d.Stages.Count; s++)
            foreach (var m in d.Stages[s].Missions) Assert.Equal(s, d.Missions[m].Stage);
        Assert.All(d.Planets, p => Assert.InRange(p.UnlockKind, 0, 3));
    }

    [Fact]
    public void AFreshSaveStartsOnEarthWithOnlyTheFirstGalaxy()
    {
        var save = new SaveWork();
        var rules = new JGalaxyRules(Data(), save);
        rules.StartFromSave();                                         // mission 0 → stage → planet → galaxy
        Assert.Equal(0, rules.Galaxy);
        Assert.True(rules.PlanetUnlocked(0));
        // Earth's Warp Gate (planet 1, unlock kind 1) waits for planet 0 (Earth) to be cleared: its one stage
        // has missions 0–3, none cleared on a fresh save, so nothing beyond Earth is reachable (jgalaxy/map00)
        var d = rules.Data;
        Assert.Equal((0, 1), (d.Planets[1].Galaxy, d.Planets[1].UnlockKind));
        Assert.Equal(new short[] { 0, -1, -1, -1 }, d.Planets[1].UnlockArgs);
        Assert.Equal(new byte[] { 0, 1, 2, 3 }, d.Stages[d.Planets[0].Stages.Single()].Missions);
        Assert.False(rules.PlanetUnlocked(1));
        Assert.Equal(0, rules.ReachableGalaxies());
        Assert.Equal(8, JGalaxyTables.Load(RomAssetsForTests.Instance).Music[rules.Galaxy]);   // ov02 0x0215AFE0
    }

    [Fact]
    public void SettleMakesTheCursorConsistentAndStoresTheMission()
    {
        var d = Data();
        var save = new SaveWork();
        var rules = new JGalaxyRules(d, save) { Galaxy = 1, Planet = 0, Stage = 0, Mission = 0 };
        rules.Settle(requestSave: true);
        Assert.Equal(d.Galaxies[1].Planets[0], rules.Planet);
        Assert.Equal(d.Planets[rules.Planet].Stages[0], rules.Stage);
        Assert.Equal(d.Stages[rules.Stage].Raw[0x31], rules.Mission);
        Assert.Equal(rules.Mission, save.CurrentMission);
        Assert.Equal(rules.Mission != 0, save.AutoSaveRequested);
        Assert.Equal(0x123, JGalaxyRules.ExitCode(3, 2, 1));
    }

    [Fact]
    public void TheRealSaveHasAConsistentCursor()
    {
        var save = new SaveWork();
        save.Load(new BytesSave(SaveTests.RealSave()));
        var d = Data();
        var rules = new JGalaxyRules(d, save);
        rules.StartFromSave();
        Assert.InRange(rules.Mission, 0, d.Missions.Count - 1);
        Assert.True(rules.PlanetUnlocked(rules.Planet));
        Assert.InRange(rules.ReachableGalaxies(), 0, 3);
    }

    private static int Run(FakePlatform p, JGalaxyScene s, Func<int, PadButtons>? input = null, int limit = 300)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, input?.Invoke(n) ?? 0, false, 0, 0);
            p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    [Fact]
    public void TheMapShowsTheCurrentGalaxyAndTheTitleSlidesIn()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 0);
        Assert.NotNull(s.Map);
        Assert.Equal("jgalaxy/map00", s.Map!.MapName);                              // fresh save: jgalaxy/map00
        Assert.Single(s.Map.Dots);
        Assert.Equal(JGalaxyMap.TitleHiddenX << 12, s.Map.Title.X);
        Run(p, s, limit: 8);
        Assert.Equal(0, s.Map.Title.X);                                // "Position" IPMV: 8 frames, then held
        Assert.Contains(p.TopScreen.Pixels.ToArray(), c => c != 0xFF000000u);
    }

    [Fact]
    public void AStageGoesThroughTheMissionListToStageInfo()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 0x100);
        Run(p, s, k => k == 20 ? PadButtons.A : 0, limit: 21);         // A on the focused planet zooms in
        Assert.True(s.View!.Zoomed);
        Assert.Contains((0x7B, 0), p.SoundLog.Effects);
        Run(p, s, k => k == 2 ? PadButtons.A : 0, limit: 3);           // A on the stage (Earth: not a warp)
        Assert.Contains((0x7B, 2), p.SoundLog.Effects);
        Assert.Equal(-1, Run(p, s, limit: 80));                         // fade out, mode 2 (or 5 → 2), fade in
        Assert.Equal(2, s.Mode);
        Assert.NotNull(s.MissionList);
        Assert.NotEmpty(s.MissionList!.Entries);
        int mission = s.MissionList.Entries[s.MissionList.Selected].Mission;
        int n = Run(p, s, k => k == 2 ? PadButtons.A : 0);              // 0x02150A3C: choose → action 3, mode 6
        Assert.True(n > 2);
        Assert.Contains((0x78, 0), p.SoundLog.Effects);
        Assert.Equal(0x123, game.Globals.Director.ExitCode);           // action 3 | mode 2 << 4 | +0x59 = 1
        Assert.Equal(mission, game.Globals.Save.CurrentMission);
    }

    [Fact]
    public void BInTheMissionListReturnsToThePlanetView()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 2);                              // scene 16 Arg 2 (after stage info, B)
        Assert.Equal(2, s.Mode);
        Run(p, s, limit: 20);
        Run(p, s, k => k == 2 ? PadButtons.B : 0, limit: 60);           // 0x02150910
        Assert.Equal(1, s.Mode);
        Assert.True(s.View!.Zoomed);
        Assert.Contains((0x78, 1), p.SoundLog.Effects);
    }

    [Fact]
    public void BInTheOverviewAsksBeforeLeaving()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 0);
        Run(p, s, k => k == 20 ? PadButtons.B : 0, limit: 50);          // 0x02153DA0 (after the pressed motion) → dialog 0x7D
        Assert.True(s.DialogOpen);
        Assert.False(s.Finished);
        // answer 0 = leave (0x02151B38): Left to the first button, then A
        int n = Run(p, s, k => k == 40 ? PadButtons.Left : k == 44 ? PadButtons.A : 0);
        Assert.True(n > 0);
        Assert.Equal(0, game.Globals.Director.ExitCode);               // back to the menu
    }

    /// <summary>Earth cleared: the Warp Gate (planet 1, unlock kind 1) opens and is revealed once.</summary>
    private static JusGame EarthClearedGame(FakePlatform p)
    {
        var game = new JusGame(p, new TestExternals());
        var data = game.Globals.Save.Image.Data;
        for (int m = 0; m < 4; m++) data[0x3DCC + m] |= 1;            // Earth's missions 0-3 cleared
        return game;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ANewlyOpenedPlanetIsRevealedOnceThenTheModeResumes(int mode)
    {
        var p = new FakePlatform();
        var game = EarthClearedGame(p);
        var s = new JGalaxyScene(game, mode);
        var v = s.View!;
        var d = s.Rules.Data;
        int first = d.Stages[d.Planets[1].Stages[0]].Raw[0x31];
        // FUN_0215508C: listed, its save bit 6 set at once, icons hidden; JGalaxyPlanet_Create: overview, mode 0
        Assert.True(v.RevealPending);
        Assert.Contains(1, v.RevealPlanets);
        var ys = v.RevealPlanets.Select(q => d.Planets[q].MapY).ToArray();
        Assert.Equal(ys.OrderByDescending(y => y), ys);               // largest map y first
        Assert.True(game.Globals.Save.PlanetRevealShown(first));
        Assert.True(game.Globals.Save.AutoSaveRequested);
        Assert.False(v.Zoomed);
        Assert.Equal(0, s.Mode);
        // input is locked while the task 0x02154ED8 runs: B does not open the leave dialog
        Run(p, s, k => k == 30 ? PadButtons.B : 0, limit: 0x2D + 0x1E);
        Assert.False(s.DialogOpen);
        Assert.Equal(v.RevealPlanets[0], v.FocusPlanet);               // focused on the first revealed planet
        Run(p, s, limit: 2);
        Assert.Contains((0x7B, 5), p.SoundLog.Effects);
        Run(p, s, limit: (0x1E + 0x5A) * v.RevealPlanets.Count + 40);  // reveal ends, switch to +0x360, fade in
        Assert.NotSame(v, s.View);
        Assert.Equal(mode, s.Mode);
        Assert.False(s.View!.RevealPending);                           // shown once
        Assert.Equal(mode == 1, s.View.Zoomed);
        Assert.Equal(0, s.Rules.Planet);                               // +0x35C restored: back on Earth
    }

    [Fact]
    public void KindNinePaletteFadeStartsWhiteAndStopsAtTheSavedColours()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("jgalaxy/jgalaxy.aar");
        var img = DsigImage.Load(res, "jgalaxy/map00.dig");
        var before = img.Palette555.ToArray();
        var a = new Engine.PaletteAnimation(img, 1, 15, 9) { P16 = 0xFFFF, P18 = 0x10, Counter = 0x10, Dir19 = -1 };
        a.Update();                                                    // counter 16 of 16: white
        Assert.All(img.Palette555.AsSpan(1, 15).ToArray(), c => Assert.Equal(0x7FFF, c & 0x7FFF));
        for (int i = 0; i < 16; i++) a.Update();
        Assert.True(a.Stopped);
        Assert.Equal(before.Select(c => c & 0x7FFF), img.Palette555.Select(c => c & 0x7FFF));
        a.Restore();                                                   // FUN_0206AE98
        Assert.Equal(before, img.Palette555);
    }

    [Fact]
    public void ThePlanetViewCentresTheFocusAndShrinksPlanetsAbove()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 0);
        var v = s.View!;
        var d = s.Rules.Data;
        Assert.Equal(0, v.FocusPlanet);                                // Earth on a fresh save
        Assert.Equal((0x1000, 0, 0), v.PlanetLayout(0));               // the focus sits at the centre
        // the Warp Gate is 122 map px above Earth: t = 448 − 122, scale t/448, pulled toward the centre
        var (scale, x, y) = v.PlanetLayout(1);
        Assert.Equal((int)(326f / 448f * 4096f), scale);
        Assert.InRange(y >> 12, -122 * 6 / 10, -40);
        Run(p, s, limit: 12);
        Assert.Contains(p.BottomScreen.Pixels.ToArray(), c => c != 0xFF000000u);
        Run(p, s, k => k == 1 ? PadButtons.A : k == 3 ? PadButtons.B : 0, limit: 30);   // B: after its pressed motion
        Assert.False(v.Zoomed);                                        // B in the planet view zooms out
        Assert.Contains((0x7B, 1), p.SoundLog.Effects);
    }

    [Fact]
    public void TheHeaderShowsThePlanetCountsAndTheStageIconWhenZoomed()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 0);
        var v = s.View!;
        var h = v.Header;
        var w = h.Widgets;                                             // [0..7] +0x28..+0x44, [8] +0x48, [9] +0x4C
        var (cleared, total) = h.PlanetCounts(0);                      // FUN_0214DC3C
        Assert.Equal(0, cleared);
        // FUN_0214DCD8: single digits → only c shown (base 0x12001 + ones; 0xC for −1)
        Assert.False(w[1].Visible);
        Assert.False(w[2].Visible);
        Assert.True(w[3].Visible);
        Assert.Equal(0x12001, w[3].MotionId);
        Assert.True(w[6].Visible);
        Assert.Equal(0x12001 + (total == -1 ? 0xC : total), w[6].MotionId);
        Assert.False(w[7].Visible);                                    // badge: cleared ≠ total
        Assert.True(w[8].Visible);
        Assert.False(w[9].Visible);                                    // no stage focused in the overview
        Assert.Equal(0x11000, w[0].MotionId);
        Run(p, s, k => k == 20 ? PadButtons.A : 0, limit: 21);         // zoom in (0x021535B0)
        Assert.True(v.Zoomed);
        Assert.Equal(0x11001, w[0].MotionId);
        Assert.Equal(0x11003, w[8].MotionId);
        Assert.Equal(0x7B << 12, w[7].X);
        Assert.True(w[9].Visible);                                     // FUN_02154098
        Assert.Equal(JGalaxyCountHeader.IconMotion(s.Rules.Data.Stages[v.FocusStage].Raw), w[9].MotionId);
    }

    [Fact]
    public void AllObjectivesClearedShowTheCompleteBadge()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 0);
        var d = s.Rules.Data;
        var data = game.Globals.Save.Image.Data;
        foreach (int st in d.Planets[0].Stages)
            for (int i = 0; i < d.Stages[st].Raw[0x30]; i++) data[0x3DCC + d.Stages[st].Raw[0x31 + i]] |= 0x1F;
        var h = s.View!.Header;
        var (cleared, total) = h.PlanetCounts(0);
        Assert.Equal(d.Planets[0].Stages.Sum(st => d.Stages[st].Raw[0x30]), cleared);
        Assert.Equal(cleared, (byte)total);
        h.Refresh(0, -1, zoomed: false);                               // FUN_0215384C
        Assert.True(h.Widgets[7].Visible);
    }

    [Fact]
    public void TheWarpScaleBecomesTheBgAffineRegisters()
    {
        Assert.Equal(0x1000, JGalaxyWarp.FxInv(0x1000));               // FUN_02050954
        Assert.Equal(0x800, JGalaxyWarp.FxInv(0x2000));
        Assert.Equal(0x66666, JGalaxyWarp.FxInv(0x28));
        int c = 128 << 12, m = 96 << 12;
        Assert.Equal((0, 0, (short)0x100, (short)0, (short)0, (short)0x100), JGalaxyWarp.Registers(c, m, c, m, 0x1000));
        // twice as large, centred: the reference point moves to (64, 48) px (8.8), PA = PD = 0.5
        Assert.Equal((64 << 8, 48 << 8, (short)0x80, (short)0, (short)0, (short)0x80), JGalaxyWarp.Registers(c, m, c, m, 0x2000));
    }

    [Fact]
    public void TheWarpDrawsThePictureAndReturnsToTheOverview()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 3);                              // JGalaxyWarp_Create 0x0215528C
        Assert.NotNull(s.Warp);
        Run(p, s, limit: 40);
        Assert.Equal(3, s.Mode);
        Assert.Contains(p.BottomScreen.Pixels.ToArray(), c => c != 0xFF000000u);
        Run(p, s, limit: 120);
        Assert.Equal(0, s.Mode);                                       // scale > 0x14000 → warp +0x1C = 0
        Assert.Null(s.Warp);
    }

    [Fact]
    public void TheMissionListSlidesInAndMarksTheSelectedMission()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 2);
        var l = s.MissionList!;
        var d = s.Rules.Data;
        var stage = d.Stages[s.Rules.Stage].Raw;
        Assert.Equal(0, l.Scroll);
        Assert.Equal(l.Entries.Count, l.Markers.Count(m => m!.Visible));   // locked missions' markers hidden
        int Marker(int slot) => (d.Missions[stage[0x31 + slot]].Raw[0xC] & 4) != 0 ? 0x10006 : 0x10005;
        Assert.Equal(Marker(0) + 2, l.Markers[0]!.MotionId);             // FUN_02150970 on entry 0
        Run(p, s, limit: 4);
        Assert.InRange(l.RootX, 1, 0xFFFFF);                              // FUN_0214ED0C: sliding in
        Run(p, s, limit: 8);
        Assert.Equal(0, l.RootX);                                        // 8 frames, 'LI'
        Assert.Contains(p.TopScreen.Pixels.ToArray(), c => c != 0xFF000000u);
        Assert.Contains(p.BottomScreen.Pixels.ToArray(), c => c != 0xFF000000u);
        var (cleared, total) = JGalaxyCountHeader.StageCounts(s.Rules, s.Rules.Stage);
        Assert.Equal(cleared == (byte)total && total != -1, l.HeaderSprites[7].Visible);
    }

    /// <summary>All missions unlocked, the current mission on the stage with the most missions (more than 4 rows).</summary>
    private static JGalaxyScene LongListScene(FakePlatform p, out JusGame game, bool yUnlocked = true)
    {
        game = new JusGame(p, new TestExternals());
        var save = game.Globals.Save;
        for (int m = 0; m < Data().Missions.Count; m++) save.Image.Data[0x3DCC + m] |= 1;
        if (yUnlocked) save.ProgressFlags |= 0x10;
        var st = Data().Stages.OrderByDescending(x => x.Missions.Length).First();
        save.SetCurrentMission(st.Missions[0], false);
        return new JGalaxyScene(game, 2);
    }

    [Fact]
    public void TheMissionListFocusDecorationFollowsTheCursorAndScroll()
    {
        var p = new FakePlatform();
        var s = LongListScene(p, out _);
        var l = s.MissionList!;
        Assert.True(l.Entries.Count > JGalaxyMissionList.VisibleRows);
        Run(p, s, limit: 20);
        Assert.True(l.Focus.Visible);                                    // FUN_0214ED0C focused the list
        Assert.True(l.Arrows.Visible);                                   // 0x021AD944: count > visible rows
        Assert.Equal(0, l.Focus.Y);
        // Down five times (one trigger each, 0x80000002): the scroll follows with margin 1 (FUN_021ACD04)
        Run(p, s, k => k % 4 == 1 && k <= 20 ? PadButtons.Down : 0, limit: 21);
        Assert.Equal(5, l.Selected);
        Assert.Equal(3 * JGalaxyMissionList.RowHeight, l.Scroll);
        Assert.Equal((5 * JGalaxyMissionList.RowHeight - l.Scroll) << 12, l.Focus.Y);   // FUN_021AD6E0 → FUN_0215074C
        Assert.Equal(5, p.SoundLog.Effects.Count(e => e == (0x78, 3)));
    }

    [Fact]
    public void HoldingDownRepeatsAndRightPages()
    {
        var p = new FakePlatform();
        var s = LongListScene(p, out _);
        var l = s.MissionList!;
        Run(p, s, limit: 20);
        Run(p, s, k => PadButtons.Down, limit: 0xF + 4);                // trigger, then repeat after 0xF frames + every 4
        Assert.Equal(3, l.Selected);
        Run(p, s, limit: 2);
        Run(p, s, k => k == 1 ? PadButtons.Right : 0, limit: 2);        // FUN_021ADB60: one page (4 rows)
        Assert.Equal(Math.Min(7, l.Entries.Count - 1), l.Selected);
    }

    [Fact]
    public void ShortListsHideTheScrollArrows()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 2);                              // fresh save: Earth, at most 4 missions
        Run(p, s, limit: 2);
        Assert.False(s.MissionList!.Arrows.Visible);
    }

    [Fact]
    public void TheYButtonIsDisabledWithoutProgressFlag10()
    {
        var p = new FakePlatform();
        var s = LongListScene(p, out _, yUnlocked: false);
        Assert.NotEqual(0, s.MissionList!.Buttons[1].State.Flags & 8);  // vfunc 0x148(8)
        var p2 = new FakePlatform();
        var s2 = LongListScene(p2, out _);
        Assert.Equal(0, s2.MissionList!.Buttons[1].State.Flags & 8);
    }

    [Fact]
    public void TouchingAnotherRowMovesTheCursorAndTheCursorRowChooses()
    {
        var p = new FakePlatform();
        var s = LongListScene(p, out var game);
        var l = s.MissionList!;
        Run(p, s, limit: 20);
        var prev = p.Input;
        int y = JGalaxyMissionList.ListY + 2 * JGalaxyMissionList.RowHeight + 4;
        void Touch(bool down)
        {
            prev = InputState.Next(prev, 0, down, 0x40, y);
            p.Input = prev;
            s.Update();
        }
        Touch(true); Touch(false);                                       // FUN_021ADD64: another row → cursor
        Assert.Equal(2, l.Selected);
        Assert.Contains((0x78, 3), p.SoundLog.Effects);
        Assert.DoesNotContain((0x78, 0), p.SoundLog.Effects);
        Touch(true);                                                     // the cursor row → press → 0x02150A3C
        Assert.Contains((0x78, 0), p.SoundLog.Effects);
        Assert.Equal(l.Entries[2].Mission, s.Rules.Mission);
    }

    [Fact]
    public void ThePlanetNameAndPlateSlideOutAfter0x78Frames()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new JGalaxyScene(game, 2);
        var l = s.MissionList!;
        var d = s.Rules.Data;
        var stage = d.Stages[s.Rules.Stage].Raw;
        var name = d.Planets[stage[0x2C]].Raw;
        int bytes = Array.IndexOf(name, (byte)0, 0, 0x2C);
        int len = (bytes < 0 ? 0x2C : bytes) >> 1;
        Assert.Equal(0x170 - Math.Max(6, len) * 0xC, l.Plate.X >> 12);   // FUN_0214F264, 0x0215BEF4
        Assert.Equal(0xFC - (len < 7 ? 0x48 - (6 - len) * 6 : len * 0xC), l.PlanetNameText.X >> 12);   // FUN_0214FD34
        int x0 = l.Plate.X;
        Run(p, s, limit: 0x70);
        Assert.Equal(x0, l.Plate.X);                                     // jus_TagDLST 0x78
        Run(p, s, limit: 0x20);
        Assert.Equal(x0 + 0x100000, l.Plate.X);                          // IPMV 'LI', 8 frames
    }

    [Fact]
    public void EmbeddedStoryDemoRunsBeforeMissionListAndMarksSeenOnlyOnFinish()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        var scene=new JGalaxyScene(g,2);
        int stage=scene.Rules.Data.Stages.ToList().FindIndex(s=>(sbyte)s.Raw[0x2e]>=0&&(sbyte)s.Raw[0x2f]==-1);
        Assert.True(stage>=0);
        int id=(sbyte)scene.Rules.Data.Stages[stage].Raw[0x2e];
        scene.Rules.Stage=stage;
        var select=typeof(JGalaxyScene).GetMethod("SelectStage",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
        select.Invoke(scene,[stage]);
        for(int i=0;i<100&&scene.ActiveDemo is null;i++)scene.Update();
        var demo=Assert.IsType<DemoScene>(scene.ActiveDemo);Assert.Equal(5,scene.Mode);
        Assert.False(g.Globals.Save.DemoSeen(id));
        for(int i=0;i<30;i++)scene.Update();
        Assert.True(demo.Player.Frame>0);Assert.False(g.Globals.Save.DemoSeen(id));
        for(int i=0;i<30000&&scene.Mode!=2;i++)scene.Update();
        Assert.Equal(2,scene.Mode);Assert.Null(scene.ActiveDemo);Assert.NotNull(scene.MissionList);
        Assert.True(g.Globals.Save.DemoSeen(id));
    }

    [Fact]
    public void DGrayManFirstMissionRespectsSavedProgressAndCanBeSelected()
    {
        var p=new FakePlatform();var game=new JusGame(p,new TestExternals());
        game.Globals.Save.SetCurrentMission(27,false);
        int demo=(sbyte)Data().Stages[13].Raw[0x2E];
        if(demo>=0)game.Globals.Save.MarkDemoSeen(demo); // reproduce the user's already-seen world demo
        var scene=new JGalaxyScene(game,1);var view=scene.View!;
        Assert.Equal(5,scene.Rules.Planet);Assert.Equal(13,view.FocusStage);
        Assert.Equal(1,scene.Rules.Galaxy);
        Assert.True(view.IsPlanetVisible(5));Assert.False(view.IsPlanetVisible(6));
        Assert.False(view.IsPlanetUnlocked(8));Assert.False(view.IsPlanetVisible(18));
        Run(p,scene,limit:20);
        Run(p,scene,n=>n==1?PadButtons.A:0,limit:80);
        Assert.Equal(2,scene.Mode);
        Assert.Equal(new[]{27},scene.MissionList!.Entries.Select(e=>e.Mission));
        Assert.Equal(0,scene.MissionList.Entries[0].Cleared);
        Assert.True(Run(p,scene,n=>n==1?PadButtons.A:0,limit:60)>0);
        Assert.Equal(27,game.Globals.Save.CurrentMission);
    }
    [Fact]
    public void LockedPlanetCannotBecomeFocusAndZoomInterpolates()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        var s=new JGalaxyScene(g,0);var view=s.View!;
        Run(p,s,limit:20);
        foreach(var key in new[]{PadButtons.Up,PadButtons.Right,PadButtons.Down,PadButtons.Left})
        {
            Run(p,s,n=>n==1?key:0,limit:12);
            Assert.Equal(0,view.FocusPlanet);
        }
        Run(p,s,n=>n==1?PadButtons.A:0,limit:1);
        Assert.True(view.Zoomed);Assert.InRange(view.Zoom,0x99A,0xFFF);
        Assert.Equal(0x1100F,view.FocusMotion);
        Run(p,s,limit:8);Assert.Equal(0x1000,view.Zoom);
        Run(p,s,n=>n==1?PadButtons.B:0,limit:30);Assert.Equal(0x999,view.Zoom);
        Assert.Equal(0x1100E,view.FocusMotion);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void GalaxyBackgroundAndFocusArtAnimate(int galaxy)
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        var d=Data();int planet=d.Galaxies[galaxy].Planets[0];
        int mission=d.Stages[d.Planets[planet].Stages[0]].Missions[0];
        g.Globals.Save.SetCurrentMission(mission,false);
        var s=new JGalaxyScene(g,0);
        Run(p,s,limit:24);
        var before=p.BottomScreen.Pixels.ToArray();
        Run(p,s,limit:32);
        Assert.False(before.SequenceEqual(p.BottomScreen.Pixels.ToArray()));
        Assert.True(s.View!.IsPlanetUnlocked(s.View.FocusPlanet));
    }

    // ---- JGalaxyMenu, JGalaxyBackground, planet view nodes ----

    private static JGalaxyScene PlanetScene(FakePlatform p, out JusGame game, int mode, int galaxy = 0)
    {
        game = new JusGame(p, new TestExternals());
        var d = Data();
        var save = game.Globals.Save;
        for (int m = 0; m < d.Missions.Count; m++) save.Image.Data[0x3DCC + m] |= 0x41;    // cleared, reveal shown
        save.ProgressFlags |= 0x10;
        save.SetCurrentMission(d.Stages[d.Planets[d.Galaxies[galaxy].Planets[0]].Stages[0]].Missions[0], false);
        var s = new JGalaxyScene(game, mode);
        Run(p, s, limit: 20);
        return s;
    }

    private static JGalaxyMenu Menu(JGalaxyScene s) => (s.View?.Menu ?? s.MissionList?.Menu)!;

    [Theory]
    [InlineData(0)]                                                    // overview (+0x25 = 0: dark at once)
    [InlineData(1)]                                                    // planet view
    [InlineData(2)]                                                    // mission list (+0x25 = 1: through the fader)
    public void TheYButtonOpensAndClosesTheMenu(int mode)
    {
        var p = new FakePlatform();
        var s = PlanetScene(p, out _, mode);
        var menu = Menu(s);
        Assert.False(menu.Active);
        int opened = -1, bright = 0;
        for (int i = 0; i < 60 && opened < 0; i++)
        {
            Run(p, s, k => i == 0 ? PadButtons.Y : 0, limit: 1);
            if (menu.Active) { opened = i; bright = menu.Dim; }
        }
        Assert.InRange(opened, 1, 59);                                 // after the pressed motion
        Assert.Equal(mode == 2 ? 1 : 8, bright);                       // FUN_02073F24(0x12, 1) steps −1 per frame
        Assert.False(menu.WindowOpen);
        Run(p, s, limit: 14);
        Assert.Equal((8, true, 0, 0), (menu.Dim, menu.WindowOpen, menu.X, menu.Cursor));
        Assert.Contains((0x78, 4), p.SoundLog.Effects);
        Run(p, s, k => k == 1 ? PadButtons.Up : 0, limit: 3);
        Assert.Equal(2, menu.Cursor);                                  // the links are a circle
        Run(p, s, k => k == 1 ? PadButtons.B : 0, limit: 3);           // 0x0215642C
        Assert.Contains((0x78, 5), p.SoundLog.Effects);
        Assert.False(menu.WindowOpen);
        Run(p, s, limit: 30);
        Assert.Equal((false, 0), (menu.Active, menu.Dim));
        Assert.Equal(mode, s.Mode);
        Assert.False(s.Finished);
        // the owner takes input again, and the menu opens a second time
        Run(p, s, k => k == 1 ? PadButtons.Y : 0, limit: 40);
        Assert.True(menu.AcceptsInput);
        Assert.Equal(0, menu.Cursor);
        Run(p, s, k => k == 1 ? PadButtons.Down : k == 3 ? PadButtons.Down : k == 5 ? PadButtons.A : 0, limit: 40);
        Assert.False(menu.Active);                                     // entry 2 = back
        Assert.False(s.Finished);
    }

    [Theory]
    [InlineData(0, 0, 2, 1)]                                           // 0x0215638C: decks
    [InlineData(1, 1, 1, 2)]                                           // 0x021563CC: J Power
    [InlineData(2, 1, 1, 2)]
    public void AMenuEntryLeavesTheSceneWithItsCode(int mode, int entry, int action, int extra)
    {
        var p = new FakePlatform();
        var s = PlanetScene(p, out var game, mode);
        Run(p, s, k => k == 1 ? PadButtons.Y : 0, limit: 40);
        Assert.True(Menu(s).AcceptsInput);
        Run(p, s, k => k == 1 && entry == 1 ? PadButtons.Down : k == 4 ? PadButtons.A : 0, limit: 60);
        Assert.True(s.Finished);
        Assert.Equal(JGalaxyRules.ExitCode(action, mode, extra), game.Globals.Director.ExitCode);
    }

    [Fact]
    public void TheMenuIsDrawnUndimmedOverTheDarkenedList()
    {
        var p = new FakePlatform();
        var s = PlanetScene(p, out _, 2);
        var before = p.BottomScreen.Pixels.ToArray();
        Run(p, s, k => k == 1 ? PadButtons.Y : 0, limit: 40);
        var after = p.BottomScreen.Pixels.ToArray();
        long Sum(uint[] px, Func<int, int, bool> where)
        {
            long t = 0;
            for (int i = 0; i < px.Length; i++)
                if (where(i % 256, i / 256)) t += (px[i] & 0xFF) + (px[i] >> 8 & 0xFF) + (px[i] >> 16 & 0xFF);
            return t;
        }
        bool Left(int x, int y) => x < 0x90 && y < 0x90;
        Assert.InRange(Sum(after, Left), Sum(before, Left) * 4 / 10, Sum(before, Left) * 6 / 10);   // half as bright
        // BG1 is not a target of the effect: the picture keeps its own colours (the cursor covers one entry)
        var picture = new DsSurface();
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("jgalaxy/jgalaxy.aar");
        new TileBackground(DsigImage.Load(res, "jgalaxy/win_sel.dig"), AltmMap.Load(res, "jgalaxy/win_sel.atm")).DrawAt(picture, 0, 0);
        int solid = 0, same = 0;
        for (int i = 0; i < after.Length; i++)
        {
            if (picture.Pixels[i] >> 24 == 0) continue;
            solid++;
            if ((picture.Pixels[i] & 0xFFFFFF) == (after[i] & 0xFFFFFF)) same++;
        }
        Assert.True(solid > 500 && same > solid * 6 / 10, $"{same} of {solid}");
    }

    [Fact]
    public void TheBackgroundPicturesFollowTheirNodes()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("jgalaxy/jgalaxy.aar");
        var tables = JGalaxyTables.Load(RomAssetsForTests.Instance);
        var b = new JGalaxyBackground(res, tables, 0);
        Assert.Equal((0xF8 << 12, 0), b.PicturePosition);              // 0x02156E7C
        // scale 1, centre 0: the map point under pixel 0 is minus the node's position
        var r = b.PictureRegisters((-40 << 12, -30 << 12), 0x1000, (0, 0));
        Assert.Equal(((40 - 0xF8) << 8, 30 << 8, 0x100), (r.RefX, r.RefY, (int)r.Pa));
        for (int i = 0; i < 0x200; i++) b.Update();
        Assert.Equal((128 << 12, -128 << 12), b.StarPosition);
        Assert.Equal((-128, 128), b.StarScroll((0, 0), (0, 0)));
        for (int i = 0; i < 0x200; i++) b.Update();
        Assert.Equal((0, 0), b.StarPosition);                          // wraps
        var g = new JGalaxyBackground(res, tables, 1);
        for (int i = 0; i < 0x800; i++) g.Update();
        Assert.Equal((-256 << 12, -256 << 12), g.PicturePosition);     // 0x02156ED8
    }

    [Fact]
    public void OtherGalaxiesBlendTheirPictureOverTheStars()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("jgalaxy/jgalaxy.aar");
        var tables = JGalaxyTables.Load(RomAssetsForTests.Instance);
        var b = new JGalaxyBackground(res, tables, 1);
        DsSurface plain = new(), mixed = new();
        b.Draw(plain, (0, 0), (0, 0), (0, 0), 0x1000, (0, 0), blend: false);
        b.Draw(mixed, (0, 0), (0, 0), (0, 0), 0x1000, (0, 0), blend: true);
        Assert.False(plain.Pixels.SequenceEqual(mixed.Pixels));        // FUN_0214E270: EVA 11, EVB 5
        var earth = new JGalaxyBackground(res, tables, 0);
        earth.Draw(plain, (0, 0), (0, 0), (0, 0), 0x1000, (0, 0), blend: false);
        earth.Draw(mixed, (0, 0), (0, 0), (0, 0), 0x1000, (0, 0), blend: true);
        Assert.True(plain.Pixels.SequenceEqual(mixed.Pixels));
    }

    [Fact]
    public void AFocusMoveShiftsTheStarCentreWithTheCamera()
    {
        var p = new FakePlatform();
        var s = PlanetScene(p, out _, 0);
        var v = s.View!;
        var d = s.Rules.Data;
        int a = v.FocusPlanet;
        var start = v.StarCentre;
        foreach (var key in new[] { PadButtons.Up, PadButtons.Right, PadButtons.Left, PadButtons.Down })
        {
            Run(p, s, k => k == 1 ? key : 0, limit: 2);
            if (v.FocusPlanet != a) break;
        }
        Assert.NotEqual(a, v.FocusPlanet);
        int dx = d.Planets[v.FocusPlanet].MapX - d.Planets[a].MapX, dy = d.Planets[v.FocusPlanet].MapY - d.Planets[a].MapY;
        // FUN_021543AC: N = (old − new)·0.6; the centre moves by −N
        Assert.InRange(v.StarCentre.X - start.X, dx * 0x999 / 4096 - 1, dx * 0x999 / 4096 + 1);
        Assert.InRange(v.StarCentre.Y - start.Y, dy * 0x999 / 4096 - 1, dy * 0x999 / 4096 + 1);
        Run(p, s, limit: 10);
        Assert.Equal((0, 0), v.CentreNode);
    }

    [Fact]
    public void TheSecondFaderHasTheSubDisplaysKinds()
    {
        var f = new LayerFade();
        f.Start(0x12, 1, 0x3D);
        for (int i = 1; i <= 8; i++) { Assert.False(f.Step()); Assert.Equal((0x3D, -i), f.Sub); }
        Assert.True(f.Step());
        Assert.Equal((0x3F, 0), f.Main);
        f.Start(0x11, 1, 0x3D);
        Assert.Equal((0x3D, -8), f.Sub);
        while (!f.Step()) { }
        Assert.Equal((0x3D, 0), f.Sub);
        f.Start(0xF, 0);
        Assert.Equal((0x3F, -16), f.Sub);
        f.Start(0x10, 0);
        while (!f.Step()) { }
        Assert.Equal((0x3F, -16), f.Sub);
        f.Reset();                                                     // FUN_02073778
        Assert.Equal(((0x3F, 0), (0x3F, 0)), (f.Main, f.Sub));
    }
}
