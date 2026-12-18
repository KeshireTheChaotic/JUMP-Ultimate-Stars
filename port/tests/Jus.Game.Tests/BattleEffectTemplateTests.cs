using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>The character effect templates (FUN_02074728 / FUN_02074CF4 → FUN_02074C74 → FUN_02010ADC's ranged 'C' search;
/// the bank of the first motion's SP01 TextureID), for every jadv deck.</summary>
public sealed class BattleEffectTemplateTests
{
    [Fact]
    public void EveryTemplateWithANodeLoads()
    {
        var arm9 = Jus.Nds.NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary;
        var stages = new Ov06Arm9StageTable(arm9);
        var misses = new List<string>();
        int battles = 0;
        for (int i = 1; i < 190; i += 2)
        {
            byte[]? a, b;
            try { a = BattleTests.CpuDeckStatic($"deck/jadv/{i:000}.bin"); b = BattleTests.CpuDeckStatic($"deck/jadv/{i + 1:000}.bin"); }
            catch { continue; }
            var p = new FakePlatform();
            _ = new BattleScene(new JusGame(p, new TestExternals()), new BattleSetup(0, 2, 0, 0, 0, [a, b]), stages);
            battles++;
            misses.AddRange(p.Logs.Where(l => l.Contains("effect template")));
        }
        Assert.True(battles > 50);
        Assert.True(misses.Count == 0, string.Join("\n", misses.Take(10)));
    }
}
