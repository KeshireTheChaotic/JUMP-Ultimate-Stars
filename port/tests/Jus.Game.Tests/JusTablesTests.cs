using Jus.Game.Assets;

namespace Jus.Game.Tests;

/// <summary>The JUS game tables exported from the ROM (Jus.Nds.JusTablesExport → jus/arm9tables.json).</summary>
public sealed class JusTablesTests
{
    private static JusTables Tables => JusTables.TryLoad(RomAssetsForTests.Instance) ?? throw new InvalidOperationException("no tables");

    [Fact]
    public void TablesExportFromTheRom()
    {
        var t = Tables;
        Assert.Equal(43, t.SeriesCodes.Length);
        Assert.Equal(["", "es", "is"], t.SeriesCodes.Take(3));
        Assert.Equal("dt", t.SeriesCodes[42]);
        Assert.Equal(Enumerable.Range(0, 43), t.SeriesSort);
        Assert.Equal(36, t.Stages.Length);
        Assert.Equal(("bg_es", 25, 25), t.Stages[0]);
        Assert.Equal(["", "smpl", "", "priv", "jadv", "play", "test", "jard", "jarg"], t.DeckFolders);
        Assert.Equal([5, 6, 7, 8], t.JArenaJobs[0]);
        Assert.Equal(0x1B, t.JArenaJob(2, 0));
        Assert.Equal("デッキ", t.DefaultDeckName);
        Assert.NotEqual("", t.CommonInfoRandom);
        Assert.NotEqual("", t.OptionClose);
    }

    [Fact]
    public void SeriesCodesMatchThePlanetArchivesAndStageNamesExist()
    {
        var t = Tables;
        var res = new ResourceManager(RomAssetsForTests.Instance);
        var main = res.Mount("jgalaxy/jgalaxy.aar");
        // jgalaxy/<code>_planet.aar exists for every series code 1..41 (FUN_0214E008 below 0x2B)
        for (int i = 1; i <= 41; i++)
            Assert.NotNull(main.Find($"jgalaxy/{t.SeriesCodes[i]}_planet.aar"));
        Assert.All(t.Stages, s => Assert.StartsWith("bg_", s.Name));
    }

    [Fact]
    public void TheGameLoadsTheTables()
    {
        var game = new JusGame(new FakePlatform(), new TestExternals());
        Assert.NotNull(game.Tables);
        Assert.Equal("es", Scenes.Ov00.CommonInfo.SeriesCode(1));
    }

    [Fact]
    public void BattleTablesAreExported()
    {
        var t = Tables;
        Assert.Equal(new short[] { 130, 118, 107, 96, 85, 74, 62, 51 }, t.BattleWalkSpeeds);
        Assert.Equal(8, t.BattleJumpSpeeds!.Length);
        var hit = Scenes.Ov06.BattleHitTables.FromArm9(t.ReadRange);
        Assert.Equal(5, hit.CritMask.Length);                         // + the word after the table (FUN_020823E4 at full HP)
        Assert.Equal(32, hit.Affinity.Length);
        Assert.Equal(18 * 12, t.ReadRange(0x021712B8, 18 * 12).Length);
        Assert.NotNull(t.BattleHud);
        Assert.Equal(["battle/get.aar", "battle/set.aar"], t.BattleRules!.Demo.Select(d => d.Archive).Distinct().Where(a => a.Length > 0).Take(2));
    }
}
