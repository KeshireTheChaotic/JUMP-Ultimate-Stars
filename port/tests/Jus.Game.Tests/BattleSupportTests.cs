using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The support koma objects: Battle_ObjCtrlManCreate 0x02168B88, FUN_02168CF4, the deck callback FUN_021574CC codes
/// 7 / 8, FUN_02157958 / FUN_021579E0 and the chr_s data (FUN_02077CB8).</summary>
public sealed class BattleSupportTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    public BattleSupportTests() => _game = new JusGame(_p, new TestExternals());

    [Fact]
    public void ChrSEntriesFollowFUN_02077CB8()
    {
        var t = BattleChrSTable.Load(RomAssetsForTests.Instance);
        Assert.Equal(193, t.Count);                                     // the support name table 0x02092700
        var raw = t.Raw;
        for (int c = 0; c < t.Count; c++)
            for (int type = 1; type <= 2; type++)
            {
                var e = t.Entry(c, type);
                int o = c * 0x14 + (type - 1) * 8;
                Assert.Equal(raw[o], e.Rank);
                Assert.Equal((sbyte)raw[o + 2], e.Dx);
                Assert.Equal((sbyte)raw[o + 3], e.Dy);
                Assert.Equal(raw[o + 4], e.Kind);
                Assert.Equal(raw[o + 5] << 6, e.Life);
                Assert.InRange(e.Kind, 0, 9);                           // the kind tables 0x021726F8 / 0x02172720 have 10 rows
                Assert.InRange(e.Ground, 1, 2);
            }
    }

    private BattleScene? Create(out int deckNo, Func<BattleDeckKoma, bool>? want = null)
    {
        var chrS = BattleChrSTable.Load(RomAssetsForTests.Instance);
        for (int n = 1; n < 200; n++)
        {
            byte[] d;
            try { d = BattleTests.CpuDeckStatic($"deck/jadv/{n:D3}.bin"); } catch (Exception) { continue; }
            BattleScene s;
            try { s = new BattleScene(_game, new BattleSetup(0, 2, 0, 0, 0, [d, BattleTests.CpuDeckStatic("deck/jadv/002.bin")]), new Ov06Arm9StageTable(Arm9.Value)); }
            catch (NullReferenceException) { continue; }
            if (s.Decks[0]?.Nodes.Any(k => k.Kind == 1 && (want?.Invoke(k) ?? true)) == true && s.Fighters[0]?.Link is not null) { deckNo = n; return s; }
        }
        deckNo = -1;
        return null;
    }

    private InputState _prev;
    private void Step(BattleScene s)
    {
        _prev = InputState.Next(_prev, 0, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    [Fact]
    public void ASupportCallMakesAnObjectThatEndsAndFreesTheDeck()
    {
        var s = Create(out int deckNo);
        Assert.NotNull(s);
        var deck = s!.Decks[0]!;
        var koma = deck.Nodes.First(k => k.Kind == 1);
        var chrS = BattleChrSTable.Load(RomAssetsForTests.Instance);
        var data = chrS.Entry(koma.Character, koma.Node.Koma.ShapeGroup);
        // FUN_02077CB8 on the node
        Assert.Equal(data.Life, koma.MaxHp);
        Assert.Equal(data.Dx, koma.SupportArg0);
        Assert.Equal(data.Dy, koma.SupportArg1);
        for (int i = 0; i < 300 && s.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        for (int i = 0; i < 30; i++) Step(s);                           // land
        Assert.NotNull(s.Supports);
        Assert.Equal(BattleSupportManager.PoolSize, s.Supports!.Free);
        deck.GaugeLevelMax = 4;
        deck.GaugeLevel = 2;
        var link = s.Fighters[0]!.Link!;
        int cat9 = s.Objects!.Category(9).Count;
        Assert.Equal(0, deck.CallSupport(koma));                          // FUN_02078110 → code 7
        var sup = link.SupportObject;
        Assert.True(sup is not null, $"deck {deckNo} koma {koma.Node.Koma.Id}: " + string.Join("|", _p.Logs));
        Assert.Equal(1, deck.GaugeLevel);
        Assert.Same(koma, deck.Support);
        Assert.Equal(cat9 + 1, s.Objects.Category(9).Count);            // +0x38 0x800 → category 9
        var col = sup!.Obj!.Col!;
        Assert.Equal(0x800u, col.Flags38 & 0x800);
        Assert.Equal(data.Kind == 1 ? 0x100u : 1u << 4, col.Flags34);     // the owner's player nibble moved up (kind 1: 0x100)
        Assert.Equal(data.Kind, sup.Kind);
        Assert.Equal(data.Life, sup.Life);
        Assert.NotNull(sup.Notes);
        Assert.Equal(1, deck.CallSupport(koma));                          // the same koma is refused (FUN_02078038)
        // code 8 refuses while the object exists
        var other = deck.Nodes.FirstOrDefault(k => k.Kind == 1 && k != koma);
        if (other is not null) Assert.True(deck.SupportRefused(other));
        int life = 0;
        for (int i = 0; i < 3000 && link.SupportObject is not null; i++) { Step(s); life++; }
        Assert.True(life > 10, $"lived {life} frames");
        Assert.Null(link.SupportObject);                                  // FUN_021579E0
        Assert.Null(deck.Support);                                        // FUN_02078A44
        Assert.Equal(0, koma.Flags & 0x101);
        Assert.Empty(s.Supports.Live);
        Step(s);
        Assert.Equal(BattleSupportManager.PoolSize, s.Supports.Free);     // released → free at the next task frame
        Step(s);
        Assert.Equal(cat9, s.Objects.Category(9).Count);                // the object is gone after the cleanup 0xA3000
    }

    [Fact]
    public void TheVanishShrinksTheNodeOverEightSteps()
    {
        var s = Create(out _);
        Assert.NotNull(s);
        var deck = s!.Decks[0]!;
        var koma = deck.Nodes.First(k => k.Kind == 1);
        for (int i = 0; i < 300 && s.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        for (int i = 0; i < 30; i++) Step(s);
        deck.GaugeLevelMax = 4;
        deck.GaugeLevel = 2;
        Assert.Equal(0, deck.CallSupport(koma));
        var sup = s.Fighters[0]!.Link!.SupportObject!;
        sup.Life = 0;                                                     // the next state call ends it
        for (int i = 0; i < 3000 && sup.End38 == 0; i++) Step(s);
        Assert.Equal(1, sup.End38);
        Assert.True(sup.Node!.Paused);
        Assert.NotEqual(0u, sup.Obj!.Col3C & 0x10000000);                 // FUN_0207CE7C
        Step(s);                                                          // end state 1: effect 0x220007
        Assert.Equal(2, sup.End38);
        Step(s);
        Assert.Equal((0xE66, 0x1066), (sup.Node.ScaleX, sup.Node.ScaleY));   // 0x021694A4 step 1
        for (int i = 0; i < 7; i++) Step(s);
        Assert.Equal(3, sup.End38);
        Assert.False(sup.Node.Visible);
        Step(s);                                                          // 0x02169630
        Assert.Null(s.Fighters[0]!.Link!.SupportObject);
    }

    [Fact]
    public void AFollowingSupportMovesTowardItsOwner()
    {
        var chrS = BattleChrSTable.Load(RomAssetsForTests.Instance);
        bool Follows(BattleDeckKoma k) => k.Node.Koma.ShapeGroup is 1 or 2 && chrS.Entry(k.Character, k.Node.Koma.ShapeGroup).Kind is 5 or 7 or 8 or 9;
        var s = Create(out int deckNo, Follows);
        Assert.True(s is not null, "no story deck with a kind 5/7/8/9 support koma");
        var deck = s!.Decks[0]!;
        var koma = deck.Nodes.First(k => k.Kind == 1 && Follows(k));
        for (int i = 0; i < 300 && s.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        for (int i = 0; i < 30; i++) Step(s);
        deck.GaugeLevelMax = 4;
        deck.GaugeLevel = 2;
        Assert.Equal(0, deck.CallSupport(koma));
        var sup = s.Fighters[0]!.Link!.SupportObject;
        Assert.True(sup is not null, $"deck {deckNo} koma {koma.Node.Koma.Id} char {koma.Character}: " + string.Join("|", _p.Logs.Where(l => l.Contains("upport"))));
        Assert.Equal(0x1E0, sup!.Timer44);                                // the kind setter
        var owner = s.Fighters[0]!;
        owner.Move.X = owner.Move.PrevX = sup.Move!.X + (80 << 8);        // the owner jumps 80 px away
        int d0 = Math.Abs(owner.Move.X - sup.Move.X);
        for (int i = 0; i < 20; i++) Step(s);
        int d1 = Math.Abs(owner.Move.X - sup.Move.X);
        Assert.True(d1 < d0, $"deck {deckNo} kind {sup.Kind} sub {sup.Sub46}: {d0 >> 8} px → {d1 >> 8} px");
    }

    [Fact]
    public void EverySupportKomaLoadsItsCharaData()
    {
        var tables = JusTables.Parse(RomAssetsForTests.Instance.Read(JusTablesExport.FileName));
        var komas = KomaTable.Load(RomAssetsForTests.Instance);
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/ChrBin.aar");
        int n = 0;
        foreach (var k in komas.Records.Where(r => r.Kind == 1).Select(r => (r.Character, r.ShapeGroup)).Distinct())
        {
            var sd = BattleSupportChara.Load(res, tables, k.Character, k.ShapeGroup);
            Assert.NotNull(sd);
            Assert.Contains(sd!.Motions.Motions, m => m.Id == sd.Motion);   // the motion FUN_02168CF4 plays is in the set
            n++;
        }
        Assert.True(n > 150, $"{n} support (character, type) pairs");
    }

    [Fact]
    public void SupportNodeTreesBindTheirGeneratorNodes()
    {
        var tables = JusTables.Parse(RomAssetsForTests.Instance.Read(JusTablesExport.FileName));
        var komas = KomaTable.Load(RomAssetsForTests.Instance);
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/ChrBin.aar");
        int withGn = 0;
        foreach (var k in komas.Records.Where(r => r.Kind == 1).Select(r => (r.Character, r.ShapeGroup)).Distinct())
        {
            var sd = BattleSupportChara.Load(res, tables, k.Character, k.ShapeGroup)!;
            Assert.Contains(sd.Base + sd.Type * 0x20 + 0x60, sd.EffectTemplates);       // FUN_02074CF4's type range
            var g = new BattleGenerators(sd.Motions, sd.Tree);
            // every GN target of the motion set has its node in the tree (FUN_0201EB60 binds them by name)
            foreach (var t in sd.Motions.TargetClasses.Where(c => c.StartsWith("GN")))
                Assert.Contains(g.Nodes, n => n.Name == t);
            if (g.Nodes.Count > 0) withGn++;
        }
        Assert.True(withGn > 50, $"{withGn} supports with GN nodes");
    }

    [Fact]
    public void SupportDisplaySetsHaveNoSp01DrawPrioTrack()
    {
        // The SP01 DrawPrio tracks in the support archives are all in other motion sets than the display set
        // FUN_02074CF4 binds (base + 0x020924A4[type]), so the support node's DrawPrio is never set by its motion; a
        // few display sets do have an SP01 Alpha track (not applied: see BattleScene.Draw.cs).
        var tables = JusTables.Parse(RomAssetsForTests.Instance.Read(JusTablesExport.FileName));
        var komas = KomaTable.Load(RomAssetsForTests.Instance);
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/ChrBin.aar");
        int alpha = 0;
        foreach (var k in komas.Records.Where(r => r.Kind == 1).Select(r => (r.Character, r.ShapeGroup)).Distinct())
        {
            var m = BattleSupportChara.Load(res, tables, k.Character, k.ShapeGroup)!.Motions;
            int sp01 = m.TargetClasses.ToList().IndexOf("SP01");
            int drawPrio = m.PropertyIndex("DrawPrio"), a = m.PropertyIndex("Alpha");
            foreach (var mo in m.Motions)
            {
                var tracks = m.MotionTracks(mo.Id);
                Assert.DoesNotContain(tracks, t => t.Target == sp01 && drawPrio >= 0 && t.Track.Property == drawPrio);
                if (a >= 0 && tracks.Any(t => t.Target == sp01 && t.Track.Property == a)) alpha++;
            }
        }
        Assert.True(alpha > 0, "some support display motions fade SP01");
    }

    [Fact]
    public void HelpKomaHandTheirAbilityToTheKomaTheyPointAt()
    {
        var tables = JusTables.Parse(RomAssetsForTests.Instance.Read(JusTablesExport.FileName));
        var abilities = BattleAbilityTable.Load(RomAssetsForTests.Instance);
        var offsets = tables.ReadRange(0x02092E34, 8);
        int found = 0;
        foreach (var folder in new[] { "jadv", "jarn", "free" })
            for (int n = 1; n < 200; n++)
            {
                BattleDeck deck;
                try { deck = BattleDeck.Load(RomAssetsForTests.Instance, BattleTests.CpuDeckStatic($"deck/{folder}/{n:D3}.bin")); }
                catch (Exception) { continue; }
                foreach (var h in deck.Nodes.Where(k => k.Kind == 2))
                {
                    var t = BattleHelpKoma.Target(deck, h, offsets);
                    int dir = h.Node.Flags & 0xF;
                    if (dir is < 1 or > 4) { Assert.Null(t); continue; }
                    int x = h.Node.X + (sbyte)offsets[(dir - 1) * 2], y = h.Node.Y + (sbyte)offsets[(dir - 1) * 2 + 1];
                    var at = x is >= 0 and < 5 && y is >= 0 and < 4 ? deck.At(x, y) : null;
                    Assert.Equal(at is { Kind: 0 } ? at : null, t);
                    if (t is null) continue;
                    var fx = BattleHelpKoma.Collect(deck, abilities, offsets);
                    if (abilities[h.Character].Type < 2)
                    {
                        Assert.Contains(h.Character, fx.Abilities(t));
                        found++;
                    }
                }
            }
        Assert.True(found > 0, "no help koma with a type-0/1 ability next to a battle koma in the CPU decks");
    }
}
