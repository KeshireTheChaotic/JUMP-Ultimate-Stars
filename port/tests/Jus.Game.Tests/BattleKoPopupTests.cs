using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The KO pop-ups FUN_0215F744 (BattleKoPopup.cs, BattleScene.KoPopups.cs).</summary>
public sealed class BattleKoPopupTests
{
    private static BattleKoPopups Popups(BattleEffects effects, string archive = "battle/marker_b.aar")
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount(archive);
        var bank = new DstxBank(res.Read(0x500000, (byte)'@'), t => res.Read(t, (byte)'B'));
        return new BattleKoPopups(effects, bank, new AlmtMotionSet(res.Read(0x500000, (byte)'A')));
    }

    [Fact]
    public void TheMarkerArchivesHoldThePopupMotions()
    {
        foreach (var name in new[] { "battle/marker_b.aar", "battle/marker_t.aar" })
        {
            var res = new ResourceManager(RomAssetsForTests.Instance);
            res.Mount(name);
            var set = new AlmtMotionSet(res.Read(0x500000, (byte)'A'));
            foreach (int kind in new[] { 0, 1, 2, 6 })                              // the kinds FUN_0215F744's callers pass
                Assert.Contains(set.Motions, m => m.Id == 0x500044 + kind);
        }
    }

    [Fact]
    public void PopupsTakeThreeSlotsAndFreeThemAtTheMotionEnd()
    {
        var effects = new BattleEffects(new ResourceManager(RomAssetsForTests.Instance), null);
        var k = Popups(effects);
        Assert.Null(k.Show(1, followed: 0, 100 << 8, 200 << 8, 2));              // chara +0x1E0 ≠ camera +0x30
        Assert.Empty(effects.Active);

        var a = k.Show(0, 0, (100 << 8) + 0x80, 200 << 8, 2)!;
        Assert.Equal(0x500046u, a.Id);                                            // 0x500044 + kind
        Assert.Equal((100, 184), (a.X, a.Y));                                     // slot +0x1E2: (x, y − 16)
        Assert.Equal(0x4C000, a.DrawPrio);
        Assert.True(a.Visible);
        Assert.Equal(-1, a.EndAction);
        Assert.True(k.SlotTaken(0, 0));
        var b = k.Show(0, 0, 100 << 8, 200 << 8, 0)!;
        Assert.Equal((76, 184), (b.X, b.Y));                                      // +0x1E3: x − 0x18
        var c = k.Show(0, 0, 100 << 8, 200 << 8, 1)!;
        Assert.Equal((124, 184), (c.X, c.Y));                                     // +0x1E4: x + 0x18
        var d = k.Show(0, 0, 100 << 8, 200 << 8, 6)!;
        Assert.Equal((100, 184), (d.X, d.Y));                                     // all taken: (x, y − 16), no slot
        Assert.True(k.SlotTaken(0, 1) && k.SlotTaken(0, 2));
        Assert.False(k.SlotTaken(1, 0));

        for (int i = 0; i < a.Length; i++) effects.Step();
        Assert.False(a.Dead);
        Assert.True(k.SlotTaken(0, 0));
        effects.Step();                                                           // t passes the length: event 1, destroyed
        Assert.True(a.Dead);
        Assert.False(k.SlotTaken(0, 0));
        for (int i = 0; i < 200; i++) effects.Step();
        Assert.Empty(effects.Active);
        Assert.False(k.SlotTaken(0, 1) || k.SlotTaken(0, 2));
        var again = k.Show(0, 0, 100 << 8, 200 << 8, 2)!;
        Assert.Equal(100, again.X);                                               // slot +0x1E2 is free again
    }

    [Fact]
    public void AKoByTheFollowedPlayerShowsItsPopup()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var arm9 = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary;
        var s = new BattleScene(game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(arm9));
        Assert.NotNull(s.KoPopups);
        var prev = default(InputState);
        void Step(PadButtons held) { prev = InputState.Next(prev, held, false, 0, 0); p.Input = prev; s.Update(); }
        for (int n = 0; n < 2000 && s.Flow!.Current != BattleFlow.State.Main; n++) Step(0);
        for (int n = 0; n < 30; n++) Step(0);
        Assert.True(s.Flow!.Rules.KoPopupsShown, "rule 0 sets +0xCB (0x0214FA70)");
        var me = s.Fighters[0]!; var foe = s.Fighters[1]!;
        me.Move.X = me.Move.PrevX = foe.X - (24 << 8);
        for (int n = 0; n < 10; n++) Step(0);
        s.Decks[1]!.Current!.Hp = 1;
        BattleEffect? mine = null, theirs = null;
        for (int n = 0; n < 400 && mine is null; n++)
        {
            Step(n < 2 ? PadButtons.B : 0);
            mine ??= s.Effects.Active.FirstOrDefault(e => e.Id is 0x500044 or 0x500045);
            theirs ??= s.Effects.Active.FirstOrDefault(e => e.Id == 0x500046);
        }
        Assert.NotNull(mine);                                                     // FUN_0215CE28: the attacker (player 0, followed)
        Assert.Null(theirs);                                                      // the victim is not followed: no −1
        Assert.Equal(BattleKoPopups.DrawPrio, mine!.DrawPrio);
    }
}
