using System.Buffers.Binary;
using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public sealed class BattleMissionTests
{
    private sealed class RuleWorld : IBattleRuleWorld
    {
        public bool HasKomaLeft(int player) => true;
        public int CharaState(int player) => 0;
        public int CharaStateArg(int player) => 0;
        public int CurrentKomaByte41(int player) => 0;
        public int DeckResult(int player) => 0;
        public uint MapFlags { get; set; }
        public bool TutorialFinished => false;
        public int TrainingDamage(int which) => 0;
        public void RefillDeck(int player) { }
        public void SetCharaFlag11D(int player, bool set) { }
        public void MissionClearCheck() { }
        public void TutorialCpuSetup() { }
    }

    private sealed class ClearWorld : IMissionClearWorld
    {
        public bool HasCharaInfo { get; set; } = true;
        public int[] Counters = new int[0x20];
        public int CharaInfoCounter(int id) => Counters[id];
        public bool CharaInfoCountersKept { get; set; } = true;
        public (int Hp, int MaxHp) CurrentKomaHp { get; set; } = (100, 100);
        public List<MissionKoma> Koma = [];
        public IReadOnlyList<MissionKoma> DeckKoma => Koma;
        public int DeckCount => Koma.Count;
        public int DeckBattleCount => Koma.Count(k => k.Kind == 0);
        public int DeckSupportCount => Koma.Count(k => k.Kind == 1);
        public int DeckHelpCount => Koma.Count(k => k.Kind == 2);
        public int GaugeLevelMax { get; set; }
        public int GaugeLevel { get; set; }
    }

    private static (JusGame Game, ResourceManager Res) NewGame()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var res = new ResourceManager(p.Assets);
        res.Mount("jgalaxy/jgalaxy.aar");
        return (game, res);
    }

    [Fact]
    public void EveryJGalaxyMissionConfiguresTheBattleAsTheRecordSays()
    {
        var (game, res) = NewGame();
        var missions = JGalaxyData.Load(res).Missions;
        var rules = RuleMessData.Load(res);
        var files = new[] { MissionDataFile.Load(res, 0), MissionDataFile.Load(res, 1) };
        Assert.Equal(142, missions.Count);
        foreach (var m in missions)
        {
            var file = files[(m.Raw[0x0C] & 4) == 0 ? 1 : 0];                       // JGalaxyStageInfo_Add's kind choice
            int index = m.Raw[8];
            game.Globals.Battle.Reset();
            game.Globals.Stage.Reset();
            BattleMission.Apply(game, file, index, rules);
            var r = file.Record(index);
            var b = game.Globals.Battle;
            Assert.Equal(r[0x79] + 1, b.I32(0));
            Assert.InRange(b.I32(0), 1, 4);
            Assert.Equal(r[0x75], b.I32(0xC));
            Assert.Equal(r[0x76], b.I32(0x10));
            int t = BinaryPrimitives.ReadUInt16LittleEndian(r[0x7A..]);
            Assert.Equal(rules.TimeKind(r[0x76]) == 1 ? t * 60 : (t + 1) * 0x90 - 1, b.I32(0x1C));
            Assert.Equal(file.Kind == 0 ? index : 0xFF, game.Globals.Stage.Raw[0]);
            for (int i = 1; i <= r[0x79]; i++)
            {
                bool present = (sbyte)r[0x80 + (i - 1) * 0xC + 8] != -1;
                Assert.Equal(present, (b.Raw[0x32] & (1 << i)) != 0);
                if (present)
                {
                    Assert.Equal(3, b.Raw[0x34 + i]);
                    Assert.Equal(4, b.Raw[0x20 + i]);
                    Assert.Equal(r[0x80 + (i - 1) * 0xC + 2], game.Globals.PlayerRecords.Of(i)[0x34]);
                }
            }
            // the mission's objectives point into clear.bin and use kinds of the handler table
            var clear = res.Read("bin/clear.bin");
            for (int i = 0; i < m.Raw[0x0B]; i++)
            {
                int c = m.Raw[0x10 + i * 0x14];
                Assert.True(c * 4 + 4 <= clear.Length);
                Assert.InRange(clear[c * 4], 0, 31);
            }
        }
    }

    [Fact]
    public void AStoryDeckIsCopiedForTheLocalPlayer()
    {
        var (game, res) = NewGame();
        var rules = RuleMessData.Load(res);
        foreach (int kind in new[] { 0, 1 })
        {
            var file = MissionDataFile.Load(res, kind);
            for (int i = 0; i < file.Count; i++)
            {
                if ((sbyte)file.Record(i)[0x77] == -1) continue;
                game.Globals.Battle.Reset();
                BattleMission.Apply(game, file, i, rules);
                Assert.Equal(3, game.Globals.Battle.Raw[0x20]);
                Assert.Equal((sbyte)file.Record(i)[0x77], game.Globals.Stage.S8(2));
                Assert.NotNull(BattleDeckCopies.Of(game.Globals)[0]);                 // deck/<folder 3>/NNN.bin
                return;
            }
        }
        Assert.Fail("no mission with a fixed player deck");
    }

    [Fact]
    public void ClearCheckSetsTheBitsOfPassedObjectivesOnly()
    {
        var (game, _) = NewGame();
        var g = game.Globals;
        var rules = new BattleRules(g, new RuleWorld(), (_, _) => { });
        rules.Setup(9, 2);
        rules.Score[0] = 3; rules.Score[1] = 1;
        // clear.bin: 0 always, 1 score ≥ 3, 2 score ≥ 4, 3 KO lead ≥ 2
        byte[] clear = [0, 0, 0, 0, 18, 0, 3, 0, 18, 0, 4, 0, 16, 0, 2, 0];
        var check = new MissionClearCheck(clear);
        g.Save.SetCurrentMission(5, false);
        g.Save.Image.Data[0x3DCC + 5] = 1;                                              // objective 0 already cleared
        g.Stage.Raw[0x4B] = 4;
        g.Stage.Raw[0x4D] = 0; g.Stage.Raw[0x4E] = 1; g.Stage.Raw[0x4F] = 2; g.Stage.Raw[0x50] = 3;
        check.Run(g, rules, 2, new ClearWorld());
        Assert.Equal(0b1010, g.Stage.Raw[0x4C]);
        g.Stage.Raw[0x4C] = 0xFF;
        check.Run(g, rules, 2, new ClearWorld { HasCharaInfo = false });                // FUN_02160A48(0) returns at once
        Assert.Equal(0xFF, g.Stage.Raw[0x4C]);
    }

    [Fact]
    public void DeckConditionsFollowTheDeckListFunctions()
    {
        var (game, _) = NewGame();
        var rules = new BattleRules(game.Globals, new RuleWorld(), (_, _) => { });
        rules.Setup(9, 2);
        var w = new ClearWorld { Koma = [new(0, 50, 100, 2, 1), new(0, 80, 100, 2, 3), new(1, 0, 1, 9, 0)] };
        Assert.True(MissionClearCheck.Test(6, 0, 50, rules, 2, w));                    // all battle koma ≥ 50 %
        Assert.False(MissionClearCheck.Test(6, 0, 51, rules, 2, w));
        Assert.True(MissionClearCheck.Test(7, 0, 80, rules, 2, w));                    // all ≤ 80 %
        Assert.True(MissionClearCheck.Test(9, 0, 2, rules, 2, w));                     // every battle koma rank 2
        Assert.False(MissionClearCheck.Test(10, 0, 2, rules, 2, w));                   // a koma of type 1 (= v − 1)
        Assert.True(MissionClearCheck.Test(10, 0, 3, rules, 2, w));
        Assert.True(MissionClearCheck.Test(13, 0, 2, rules, 2, w));
        Assert.False(MissionClearCheck.Test(6, 0, 0, rules, 2, new ClearWorld()));     // empty list → 0
        rules.ScoreB[0] = -2;
        Assert.True(MissionClearCheck.Test(26, 0, 2, rules, 2, w));
        Assert.False(MissionClearCheck.Test(26, 0, 1, rules, 2, w));
    }

    [Fact]
    public void BattleCountSaturatesAndMissionBitsAreMarkedOnce()
    {
        var (game, _) = NewGame();
        var save = game.Globals.Save;
        int o = SaveImage.RecordsOffset + save.Image.Record * SaveImage.RecordSize + 6;
        BinaryPrimitives.WriteUInt16LittleEndian(save.Image.Data.AsSpan(o), 0x270E);
        BattleMission.CountBattle(save);
        Assert.Equal(0x270F, BinaryPrimitives.ReadUInt16LittleEndian(save.Image.Data.AsSpan(o)));
        BattleMission.CountBattle(save);
        Assert.Equal(0x270F, BinaryPrimitives.ReadUInt16LittleEndian(save.Image.Data.AsSpan(o)));
        BinaryPrimitives.WriteUInt32LittleEndian(save.Image.Data.AsSpan(0xA84), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(save.Image.Data.AsSpan(0xA8C), 0);
        BattleMission.MarkMissionDataCleared(save, 33);
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32LittleEndian(save.Image.Data.AsSpan(0xA84)));
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32LittleEndian(save.Image.Data.AsSpan(0xA8C)));
    }
}
