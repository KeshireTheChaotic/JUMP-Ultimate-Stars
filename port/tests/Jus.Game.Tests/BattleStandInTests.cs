using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Xunit.Abstractions;

namespace Jus.Game.Tests;

/// <summary>Checks for the battle pieces translated in place of earlier stand-ins.</summary>
public sealed class BattleStandInTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("battle/get.aar", 0x510100)]
    [InlineData("battle/get.aar", 0x510101)]
    [InlineData("battle/set.aar", 0x510200)]
    public void DemoMotionsHaveALength(string archive, int id)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        var a = res.Mount(archive);
        foreach (var e in a.Entries) output.WriteLine($"{e.Kind:X2} {(char)e.Kind} 0x{e.Id:X6} {e.Name}");
        int n = BattleDemo.MotionFrames(a, id);
        output.WriteLine($"0x{id:X6}: {n}");
        Assert.True(n > 0);
    }

    [Fact]
    public void Fill0758CopiesTheSaveDeckAndTheArchiveDeck()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        if (g.Tables is null) return;                                         // needs Data/jus/arm9tables.json
        g.Globals.Battle.Reset();                                             // FUN_020703D8: +0x21.. = source 1, index 0
        BattleSetup.Fill0758(g);
        Assert.Equal(2, g.Globals.Battle.I32(0));                             // (+0x33 = 0 → 1) + 1
        Assert.Equal(0, g.Globals.Battle.I32(8));
        Assert.Equal(2, g.Globals.Battle.Raw[0x32]);
        var copies = BattleDeckCopies.Of(g.Globals);
        Assert.Equal(g.Globals.Save.Image.Data.AsSpan(0xB04, 0x5C).ToArray(), copies[0]);
        var expect = BattleTests.CpuDeckStatic("deck/" + g.Tables.DeckFolders[1] + "/000.bin").AsSpan(0, 0x5C).ToArray();
        Assert.Equal(expect, copies[1]);
        var setup = BattleSetup.FromGlobals(g, 4);
        Assert.Equal(2, setup.PlayerCount);
        Assert.Equal(expect, setup.Decks[1]);
    }

    [Fact]
    public void DeckPathPutsTheIndexDigitsAtOffsetsTenToTwelve()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        if (g.Tables is null) return;
        BattleSetup.FillCopy(g, 2, 7, 12);
        var expect = BattleTests.CpuDeckStatic("deck/" + g.Tables.DeckFolders[7] + "/012.bin").AsSpan(0, 0x5C).ToArray();
        Assert.Equal(expect, BattleDeckCopies.Of(g.Globals)[2]);
    }

    [Fact]
    public void TypeOffsetEqualsTheArm9Table()
    {
        var a9 = Jus.Nds.NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary;
        for (int t = 0; t < 8; t++) Assert.Equal(a9[0x0209249C - 0x02000000 + t], Ov06KomaTable.TypeOffset(t));
    }

    private sealed class RollHooks : IBattleFighterHooks
    {
        public List<uint> Motions { get; } = [];
        public bool First = true, Playing = true, Stood;
        public bool? Left;
        public int FacingValue;
        public List<(uint Bits, bool On)> ObjectFlags { get; } = [];
        public void RequestState(BattleFighterCombat c, byte id, BattleFighterState state) { }
        public void RestartState(BattleFighterCombat c) { }
        public bool FirstFrame(BattleFighterCombat c) { bool f = First; First = false; return f; }
        public void SetMotion(BattleFighterCombat c, uint motion) => Motions.Add(motion);
        public bool MotionEnded(BattleFighterCombat c) => false;
        public bool MotionPlaying(BattleFighterCombat c) => Playing;
        public bool TryFall(BattleFighterCombat c) => false;
        public void Stand(BattleFighterCombat c) => Stood = true;
        public void Walk(BattleFighterCombat c) { }
        public void SetFacing(BattleFighterCombat c, bool left) { Left = left; FacingValue = left ? 1 : 0; }
        public int Facing(BattleFighterCombat c) => FacingValue;
        public void SetVisible(BattleFighterCombat c, bool visible) { }
        public int HelpType(BattleFighterCombat c) => 3;
        public bool DeckCanUseHelp(BattleFighterCombat c) => true;
        public bool DeckDamage(BattleFighterCombat c, int damage) => true;
        public void DeckGauge(BattleFighterCombat c, int delta) { }
        public void PlaySe(int arc, int n) { }
        public void Effect(BattleFighterCombat c, uint id) { }
        public void SetObjectFlags(BattleFighterCombat c, uint bits, bool on) => ObjectFlags.Add((bits, on));
    }

    /// <summary>Reaction 4 → lie down → get up with Left held: 0x0215BC8C faces left (Right not held), then the roll
    /// 0x0215BD18 / 0x0215BD50 / 0x0215BDBC.</summary>
    [Fact]
    public void GetUpRollFollowsTheOriginalHandlers()
    {
        var h = new RollHooks();
        var rx = new BattleHitReaction(h, new sbyte[32], new uint[64], Enumerable.Repeat((sbyte)-1, 16).ToArray());
        var c = new BattleFighterCombat { Col = new BattleHitObject { Move = new BattleMoveObject() } };
        c.Reaction = 4;
        c.Input = 4;                                                            // Left
        int guard = 0;
        while (!h.Motions.Contains(0x16) && guard++ < 40) rx.RunDamage(c);
        Assert.Equal([0xCu, 0xFu, 0x17u, 0x16u], h.Motions);
        Assert.True(h.Left);
        Assert.NotEqual(0u, c.Col.Flags78 & 0x4000000);
        for (int i = 0; i < 15; i++)
        {
            rx.RunDamage(c);
            Assert.Equal(unchecked((short)0xFF60), c.Move.InVx);               // facing left
        }
        rx.RunDamage(c);                                                        // +0x118 = 0: motion 8
        Assert.Equal(8u, h.Motions[^1]);
        rx.RunDamage(c);
        Assert.False(h.Stood);                                                  // motion still playing
        h.Playing = false;
        rx.RunDamage(c);
        Assert.Equal((BattleFighterLink.NoHurt, false), h.ObjectFlags[^1]);
        Assert.True(h.Stood);
    }
}
