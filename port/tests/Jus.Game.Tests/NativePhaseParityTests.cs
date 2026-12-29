using Jus.Game.Assets;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov03;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov11;

namespace Jus.Game.Tests;

public sealed class NativePhaseParityTests
{
    private static (BattleAi Ai, BattleAiPlayer Cpu) MakeCpu()
    {
        var tables = JusTables.TryLoad(RomAssetsForTests.Instance)!;
        var ai = new BattleAi(new BattleAiReactTests.ReactWorld(), BattleAiTables.From(tables), null, 2, new Mt19937(3));
        ai.Bind(0, false);
        var cpu = ai.Bind(1, true);
        BattleAi.SetMode(cpu, 1);
        cpu.Action = 5;
        return (ai, cpu);
    }

    [Fact]
    public void FieldSelectionKeepsFirstEqualPositiveInterestAndClearsRemovedTarget()
    {
        var (ai, cpu) = MakeCpu();
        var first = new AiFieldInterest { Object = new AiFieldObject(), Category = 1 };
        var second = new AiFieldInterest { Object = new AiFieldObject(), Category = 1 };
        first.Interest[1] = second.Interest[1] = 100;
        ai.FieldList.Add(first); ai.FieldList.Add(second);
        // FUN_0217F904: strictly greater interest replaces the incumbent.
        Assert.True(ai.Actions.Run(cpu));
        Assert.Same(first.Object, ai.Actions.Fields(cpu).Obj88);
        Assert.Equal(1, cpu.F94);
        // FUN_0217F7D4: an object absent from the field list invalidates the target.
        ai.FieldList.Remove(first);
        ai.Actions.Run(cpu);
        Assert.Equal(1, cpu.Action);
        Assert.Equal(0, cpu.F88);
        Assert.Null(ai.Actions.Fields(cpu).Obj88);
    }

    [Fact]
    public void FieldSelectionRejectsNonPositiveInterest()
    {
        var (ai, cpu) = MakeCpu();
        var entry = new AiFieldInterest { Object = new AiFieldObject(), Category = 1 };
        entry.Interest[1] = -1;
        ai.FieldList.Add(entry);
        ai.Actions.Run(cpu); // FUN_0217F904
        Assert.Equal(1, cpu.Action);
        Assert.Equal(0, cpu.F88);
    }

    [Fact]
    public void FieldWaitUsesPreIncrementCounter()
    {
        var (ai, cpu) = MakeCpu();
        cpu.F94 = 2;
        cpu.F95 = 0x77;
        ai.Actions.Run(cpu); // FUN_0217FBA0
        Assert.Equal(5, cpu.Action);
        Assert.Equal(0x78, cpu.F95);
        ai.Actions.Run(cpu);
        Assert.Equal(1, cpu.Action);
        Assert.Equal(0, cpu.F95);
    }

    [Fact]
    public void ArenaTrainingStartsActualTrainingBattle()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        var globals = g.Globals;
        BattleSetup.FillCopy(g, 0, 1, 0);
        BattleDeckCopies.Of(globals)[0]!.CopyTo(globals.Save.Image.Data, 0xB04);
        globals.Save.Image.Data[0xAB4] = 1;
        globals.Save.Image.Data[0x9DC + 13 / 8] |= 1 << (13 % 8);
        g.BattleRandom.Seed(42);
        // FUN_0206F3E4: training path, scene 4 -> 6 -> 7 -> 12.
        g.Director.RequestScene(true, 21, -1, -1, 3 << 8);
        void Frames(int count, PadButtons keys = 0)
        {
            for (int i=0; i<count; i++)
            {
                p.Input=InputState.Next(p.Input, keys, false, 0, 0);
                g.Frame();
            }
        }
        void Press(PadButtons key, int settle) { Frames(1,key); Frames(settle); }
        Frames(100);
        Assert.True(Assert.IsType<JArenaTopMenu>(Assert.IsType<JArenaScene>(g.Director.Current).CurrentJob).InputEnabled);
        Press(PadButtons.A,100);
        Assert.IsType<DeckSelectScene>(g.Director.Current);
        Press(PadButtons.A,1);
        for (int n = 0; g.Director.Current is not VsStageSelectScene { InputEnabled: true } && n < 400; n++) Frames(1);   // the autosave comes first
        Assert.Equal(6,globals.Director.SceneId);
        Press(PadButtons.A,30);
        Assert.Equal(4, Assert.IsType<VsRuleSelectScene>(g.Director.Current).Mode);
        Assert.Equal(4,globals.Director.BattleKind);
        Press(PadButtons.Start,30);
        var battle=Assert.IsType<BattleScene>(g.Director.Current);
        Assert.Equal(2,battle.Fighters.Count);
        Assert.All(battle.Fighters,f=>Assert.NotNull(f?.Chara));
        Assert.Equal(8,battle.Flow!.Rules.Rule);
        for(int i=0;i<960 && !battle.Flow.Rules.Active;i++) Frames(1);
        Assert.True(battle.Flow.Rules.Active);
    }
    [Fact]
    public void EndingVisitsAllUnlockedSeriesInNativeTitleOrder()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        var res = new ResourceManager(p.Assets);
        res.Mount("ending/ending.aar");
        var order = res.Read("ending/TitleOrder.bin");
        var expected = new List<int>();
        var save = g.Globals.Save.Image.Data;
        Array.Clear(save, 0x8E4, 8);
        for (int i=0; i+0x58<=order.Length; i+=0x58)
        {
            int id=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(order.AsSpan(i));
            if (id==0) break;
            Assert.InRange(id,1,63);
            save[0x8E4+id/8] |= (byte)(1 << (id%8));
            expected.Add(id);
        }
        Assert.NotEmpty(expected);
        var piece = new EndingPiece(g);
        Assert.Equal(expected.Count,piece.SeriesCount);
        piece.Start();
        var visited = new List<int>();
        for (int i=0; i<200_000 && !piece.RequestStaffRoll; i++)
        {
            int id=piece.CurrentSeries;
            if (id!=0 && (visited.Count==0 || visited[^1]!=id))     // 0 until the first page is built
            {
                visited.Add(id);
                piece.Draw(p.TopScreen,p.BottomScreen);
            }
            piece.Update();
        }
        // FUN_0215B084 / FUN_0215C628: original title order and unlocked series.
        // This checks functional progression, not the current approximate frame timing.
        Assert.Equal(expected,visited);
        Assert.True(piece.RequestStaffRoll);
    }
}

