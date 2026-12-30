using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov03;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class VsCpuFlowTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ArenaVsStartsARealMatchWithActiveCpuFighters(int cpuCount)
    {
        var platform = new FakePlatform();
        var game = new JusGame(platform, new TestExternals());
        var globals = game.Globals;
        var save = globals.Save.Image.Data;
        BattleSetup.FillCopy(game, 0, 1, 0);
        BattleDeckCopies.Of(globals)[0]!.CopyTo(save, 0xB04);
        save[0xAB4] = 1;                                       // one legal deck in the player's save
        save[0x9DC + 13 / 8] |= 1 << (13 % 8);                  // unlock the Jump stage
        game.BattleRandom.Seed(42);
        game.Director.RequestScene(true, 21, -1, -1, 2 << 8);    // J Arena with the VS CPU cursor remembered

        void Frames(int frames, PadButtons keys = 0)
        {
            for (int n = 0; n < frames; n++)
            {
                platform.Input = InputState.Next(platform.Input, keys, false, 0, 0);
                game.Frame();
            }
        }

        void Press(PadButtons key, int settle = 1)
        {
            Frames(1, key);
            Frames(settle);
        }

        Frames(100);
        Assert.True(Assert.IsType<JArenaTopMenu>(Assert.IsType<JArenaScene>(game.Director.Current).CurrentJob).InputEnabled);
        Press(PadButtons.A, 100);
        Assert.IsType<DeckSelectScene>(game.Director.Current);
        Press(PadButtons.A);
        for (int n = 0; game.Director.Current is not VsStageSelectScene { InputEnabled: true } && n < 400; n++) Frames(1);   // the autosave comes first
        Assert.Equal(6, globals.Director.SceneId);
        Press(PadButtons.A, 30);
        Assert.Equal(7, globals.Director.SceneId);
        Assert.Equal(3, globals.Director.BattleKind);
        Assert.Equal(1, globals.Battle.Raw[0x33]);
        Assert.Equal(3, globals.Battle.Raw[0x35]);

        // RuleSelect widget 2 -> 3 -> 4 (original focus links at 0x0216CEE8).
        Press(PadButtons.Right);
        Press(PadButtons.Right);
        Assert.Equal(4, Assert.IsType<VsRuleSelectScene>(game.Director.Current).Focus);
        for (int count = 1; count < cpuCount; count++) Press(PadButtons.A);
        Press(PadButtons.Start);
        for (int n = 0; game.Director.Current is not BattleLoading && n < 60; n++) Frames(1);
        var loading = game.Comm.Wrappers.Loading;                  // Battle_Add: two frames with the loading icon on black
        Assert.True(loading is { Visible: true, Position: (0xF7, 0xB7) });
        Assert.Equal(0, platform.TopScreen.Brightness);
        var screen = platform.TopScreen.Pixels.ToArray();
        Assert.Contains(screen, p => p != 0xFF000000);
        for (int i = 0; i < screen.Length; i++)
            Assert.True(screen[i] == 0xFF000000 || i % IScreen.Width >= 0xEF && i / IScreen.Width >= 0xAF);
        Frames(1);
        Assert.IsType<BattleLoading>(game.Director.Current);
        Frames(1);
        Assert.False(loading.Visible);
        Frames(20);
        var battle = Assert.IsType<BattleScene>(game.Director.Current);
        Assert.Equal(cpuCount + 1, battle.Fighters.Count);
        Assert.All(battle.Fighters, f => Assert.NotNull(f?.Chara));
        Assert.Equal((1 << (cpuCount + 1)) - 2, battle.Ai!.Flags34);
        int startX = battle.Fighters[1]!.X;
        bool active = false, moved = false, issuedAttack = false;
        for (int frame = 0; frame < 960; frame++)
        {
            Frames(1);
            if (battle.Flow?.Rules.Active != true) continue;
            active = true;
            moved |= battle.Fighters[1]!.X != startX;
            var pad = battle.Ai.Pad(1);
            issuedAttack |= ((pad.Held | pad.Pulse) & (uint)(PadButtons.B | PadButtons.Y | PadButtons.X)) != 0;
            if (moved && issuedAttack) break;
        }
        Assert.True(active && moved && issuedAttack, $"Active={active}, moved={moved}, CPU attack input={issuedAttack}");
    }

    [Fact]
    public void TrainingRuleModeDisablesTypeAndTimeAndRestoresCpuDeckFocus()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        var raw=g.Globals.Battle.Raw;raw[0x33]=2;
        var s=new VsRuleSelectScene(g,4);
        for(int i=0;i<30;i++)s.Update();
        Assert.Equal(4,s.Mode);Assert.Equal(5,s.Focus);
        int rule=g.Globals.Battle.I32(0x10),time=g.Globals.Battle.I32(0x1c);
        p.Input=InputState.Next(default,PadButtons.A,false,0,0);s.Update();
        Assert.Equal(1,raw[0x2b]);Assert.Equal(rule,g.Globals.Battle.I32(0x10));Assert.Equal(time,g.Globals.Battle.I32(0x1c));
        g.Globals.Stage.Set8(1,2);g.Globals.Director.Unk14=1;
        var returned=new VsRuleSelectScene(g,4);
        Assert.Equal(5,returned.Mode);Assert.Equal(15,returned.Focus);Assert.Equal(0,g.Globals.Director.Unk14);
    }

    [Fact]
    public void SmallMapBuildsCollisionRegionsForEveryStage()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        var res=new Jus.Game.Assets.ResourceManager(p.Assets);res.Mount("stage/stage.aar");
        foreach(var st in g.Tables!.Stages)
        {
            var map=StageViewPreview.BuildSmallMap(res.Read($"stage/{st.Name}.bin"));
            Assert.Equal(64,map.Width);Assert.Equal(64,map.Height);
            Assert.Contains(map.Entries,e=>(e&0x3ff)>1);
        }
    }
    private static StageViewPreview Preview(string stage, bool smallMap, bool gimmicks, out JusGame g)
    {
        g = new JusGame(new FakePlatform(), new TestExternals());
        g.Globals.Battle.Raw[0x2C] = (byte)(gimmicks ? 1 : 0);
        int id = g.Tables!.Stages.ToList().FindIndex(s => s.Name == stage);
        Assert.True(id >= 0);
        return new StageViewPreview(g, new Jus.Game.Engine.Stage(), id, smallMap);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePreviewRunsTheBattlesMovingFloors(bool gimmicks)
    {
        var v = Preview("bg_cg", false, gimmicks, out _);
        var f = v.MoveFloors!.Floors[0];
        Assert.Equal(2, v.FloorSprites!.Actors.Count);
        Assert.Equal((368 << 8, 480 << 8), (f.Move.X, f.Move.Y));
        for (int i = 0; i < 100; i++) v.Update(default);
        Assert.Equal((368 << 8) + (gimmicks ? 100 * 0x80 : 0), f.Move.X);   // 0x020AFEBC
    }

    [Fact]
    public void TheSmallMapMovesItsFloorsAlongTheirKeys()
    {
        var v = Preview("bg_cg", true, false, out _);                      // whatever the setting and the mode
        var n = v.SmallFloors[0];
        Assert.Equal((184 << 12, 240 << 12), (n.X, n.Y));
        for (int i = 0; i <= 272; i++) v.Update(default);                  // half of the 544 frames to (640, 480)
        Assert.Equal(((184 + 320) / 2 << 12, 240 << 12), (n.X, n.Y));
    }

    [Fact]
    public void StageSelectTogglesSmallMapAndMovesPreviewToTouchScreen()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        g.Globals.Save.Image.Data[0x9DC+13/8]|=1<<(13%8);
        var s=new VsStageSelectScene(g);
        void Frames(int n,PadButtons k=0){for(int i=0;i<n;i++){p.Input=InputState.Next(p.Input,k,false,0,0);s.Update();}}
        Frames(25);Frames(1,PadButtons.Y);Frames(30);Assert.True(s.SmallMap);
        Frames(1,PadButtons.Start);Frames(60);Assert.True(s.PreviewOnBottom);
        Frames(1,PadButtons.Start);Frames(60);Assert.False(s.PreviewOnBottom);      // START again, not B (melonDS 2026-12-29)
        Frames(1,PadButtons.Y);Frames(30);Assert.False(s.SmallMap);
        Frames(1,PadButtons.A);Frames(60);Assert.True(s.Finished);Assert.Equal(13,g.Globals.Battle.I32(0xC));
    }
    [Fact]
    public void RuleSelectRejectsSingleTeamThenAllowsTwoTeams()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        var raw=g.Globals.Battle.Raw;raw[0x33]=3;raw[0x2D]=1;
        raw.AsSpan(0x2E,4).Clear();
        var s=new VsRuleSelectScene(g);
        void Frames(int n,PadButtons k=0){for(int i=0;i<n;i++){p.Input=InputState.Next(p.Input,k,false,0,0);s.Update();}}
        Frames(25);Frames(1,PadButtons.Start);Frames(30);
        Assert.Equal(0x7C,s.Message);Assert.False(s.Finished);
        Frames(1,PadButtons.A);Frames(30);Assert.Null(s.Message);
        raw[0x2F]=2;Frames(1,PadButtons.Start);Frames(60);
        Assert.True(s.Finished);Assert.Equal(1,raw[0x2F]);
    }
}
