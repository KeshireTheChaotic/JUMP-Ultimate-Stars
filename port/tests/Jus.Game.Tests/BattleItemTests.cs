using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The battle items (BattleMapItem.cpp, Scenes/Ov06/BattleMapItem.cs) and the pick-up pass FUN_02081DDC
/// (BattleDirectContact.cs).</summary>
public sealed class BattleItemTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);

    private sealed class Host : IBattleItemHost
    {
        public Mt19937 Mt = new(5);
        public IBattleRandom Random => new BattleMtRandom(Mt);
        public List<(int, int)> Se = [];
        public List<(uint Id, int X, int Y)> Effects = [];
        public List<(int, uint)> CharaEffects = [];
        public int[] Score = new int[4];
        public void PlaySe(int arc, int n) => Se.Add((arc, n));
        public void Effect(uint id, int x, int y) => Effects.Add((id, x, y));
        public void CharaEffect(int player, uint id) => CharaEffects.Add((player, id));
        public int PlayerCount => 2;
        public int Rank(int player) => 0;
        public bool RulesActive { get; set; }
        public int RuleMode { get; set; }
        public void BumpScore(int player) { if (player >= 0) Score[player]++; }
        public int RemainingTarget { get; set; }
    }

    private static (BattleMapItems Items, BattleObjManager Man, Host Host) Load(string stage, bool itemsOn = true, bool jpower = false,
        Action<int, int>? jp = null)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("stage/stage.aar");
        res.Mount("chr/ChrBin.aar");
        var mob = new BattleMobFile(res.Read($"stage/{stage}.mob"));
        res.Mount("item/item.aar");
        var srcs = new List<(DstxBank, AlmtMotionSet)>();
        foreach (var (arc, id) in new[] { ("item/item01.aar", 0x300000), ("item/J_Power.aar", 0x3000A0) })
        {
            res.Mount(arc);
            srcs.Add((new DstxBank(res.Read(id, (byte)'@'), t => res.Read(t, (byte)'B')), new AlmtMotionSet(res.Read(id, (byte)'A'))));
        }
        var man = new BattleObjManager(new BattleColManager(), new BattleMoveManager());
        var host = new Host();
        var t = Tables.Value;
        var items = new BattleMapItems(man, host, new BattleColWorks(t, res.Read("chr/col/item.bin")), mob.Data, mob.ItemOffset,
            jpower, false, itemsOn, 0, 0, res.Read("item/itemprob.ipf"), t.ReadRange(BattleMapItems.TableAddress, 0x4C),
            t.ReadRange(BattleMapItems.TutorialBoxTableAddress, 12), srcs, jpowerAdd: jp);
        return (items, man, host);
    }

    [Fact]
    public void LoadPlacesFourBoxesAndBuildsTheWeights()
    {
        var (items, man, _) = Load("bg_es");
        Assert.Equal(7, items.SpawnCount);
        Assert.Equal(4, items.Boxes);
        Assert.Equal(4, man.Category(2).Count);                                  // boxes: +0x34 0x200 → category 2
        Assert.Equal(4, System.Numerics.BitOperations.PopCount(items.Busy148));
        foreach (var o in man.Category(2))
        {
            var it = Assert.IsType<BattleItem>(o.Data30);
            Assert.InRange(it.Kind22, 0, 2);
            Assert.Equal(0x300000 + it.Kind22 * 2, it.Motion1C);
            Assert.Equal(1, it.Step27);
            Assert.Equal(0x40000008u, o.Col!.Flags40 & 0x40000008);
            Assert.Equal(0x14, o.Move!.FrictionX);
        }
        for (int r = 0; r < 4; r++)                                              // rate·A + (100 − rate)·ipf, ×100 (no J Power)
        {
            int sum = 0;
            for (int i = 0; i < 12; i++) sum += items.Weights[r, i];
            Assert.Equal(1_000_000, sum);
            for (int i = 6; i < 12; i++) Assert.Equal(0, items.Weights[r, i]);
        }
        Assert.Equal(400, items.Interval);
        Assert.Equal(-1, items.ForcedKind);
        Assert.Equal(BattleMapItems.PoolSize - 4, items.FreeData);

        var (off, man2, _) = Load("bg_es", itemsOn: false);                      // 0x020AFEBB clear: no spawn points
        Assert.Equal(0, off.SpawnCount);
        Assert.Empty(man2.Category(2));
    }

    [Fact]
    public void JPowerSharesTheWeights()
    {
        var (items, _, _) = Load("bg_es", jpower: true);
        for (int r = 0; r < 4; r++)
        {
            long sum = 0;
            for (int i = 0; i < 12; i++) sum += items.Weights[r, i];
            Assert.True(sum > 0);
            Assert.Contains(Enumerable.Range(6, 6), i => items.Weights[r, i] != 0);
        }
    }

    [Fact]
    public void AnItemLandsWaitsAndVanishes()
    {
        var (items, man, _) = Load("bg_es");
        Assert.True(items.Spawn(0x0A, 0x8000, 0x4000, 0x100, -0x500));
        var o = man.Category(1).Single();
        var it = (BattleItem)o.Data30!;
        Assert.Equal(0x10000000u, o.Col3C & 0x10000000);                        // FUN_0207CE7C: attacks pass through while falling
        Assert.Equal((short)0x100, o.Move!.Ax);
        Assert.Equal((short)-0x500, o.Move.Ay);
        Assert.Equal(300, it.Timer20);
        man.RunUpdate1();                                                        // airborne: FUN_02165578 waits
        Assert.Equal(0x10000000u, o.Col3C & 0x10000000);
        o.Col!.Flags78 |= 2;                                                     // grounded
        man.RunUpdate1();                                                        // → FUN_021655E4, hurt / body bits cleared
        Assert.Equal(0u, o.Col3C & 0x30000000);
        for (int i = 0; i < 301; i++) man.RunUpdate1();                          // the call that finds the timer at 0 acts
        Assert.Equal(0x30000B, it.Motion1C);
        var node = (BattleItemNode)o.Node!;
        Assert.Equal(0x30000B, node.MotionId);
        man.RunUpdate1();
        Assert.False(o.Destroying);                                              // the vanish motion still runs
        for (int i = 0; i < 200 && !node.Ended; i++) node.StepMotion();
        Assert.True(node.Ended);
        man.RunUpdate1();                                                        // FUN_02165660 → FUN_02165D50: destroyed
        Assert.True(o.Destroying);
        man.FinishDestroyed();
        Assert.Equal(BattleMapItems.PoolSize - 4, items.FreeData);              // FUN_02165528 returned the data block
    }

    [Fact]
    public void PickingUpAJPowerItemRaisesTheStat()
    {
        var stats = new int[8];
        var (items, man, host) = Load("bg_es", jpower: true, jp: (i, a) => stats[i] += a);
        Assert.True(items.Spawn(0xA2, 0x8000, 0x4000, 0, 0));                   // 0x02171608[1] = {0, 0x14, 0xB2}
        var o = man.Category(1).Single();
        var col = o.Col!;
        col.Flags40 |= 0x10 | 0x800;                                             // touched (FUN_02081DDC) and "hit"
        col.Dealt158 = 1;                                                        // by player 0
        man.RunUpdate1();                                                        // FUN_021656AC → +0x14 = FUN_02165D50
        Assert.True(o.Destroying);
        Assert.Equal(0x14, stats[0]);
        Assert.Equal((0x3000B2u, 0x80, 0x40), host.Effects.Single());
        Assert.Contains((0x7A, 0x53), host.Se);
    }

    [Fact]
    public void ABoxDropsItemsWhenHit()
    {
        var (items, man, host) = Load("bg_es");
        var box = man.Category(2)[0];
        var it = (BattleItem)box.Data30!;
        int drops = new[] { 3, 1, 1 }[it.Kind22];                               // bg_es box table counts (+1 of each entry)
        box.Col!.Flags40 |= 0x10;                                                // hit, no 0x10000 → +0x14 = FUN_02165944
        man.RunUpdate1();
        Assert.Equal(drops, man.Category(1).Count + man.Category(3).Count);
        Assert.Contains((0x7A, 0x38), host.Se);
        Assert.Equal(4, items.Boxes);
        var node = (BattleItemNode)box.Node!;
        for (int i = 0; i < 300 && !node.Ended; i++) node.StepMotion();
        man.RunUpdate1();                                                        // FUN_02165660 → FUN_02165C00
        Assert.True(box.Destroying);
        Assert.Equal(3, items.Boxes);
        Assert.Equal(3, System.Numerics.BitOperations.PopCount(items.Busy148));
    }

    [Fact]
    public void DirectContactsHealThePickerOnce()
    {
        var t = Tables.Value;
        var resolver = new BattleHitResolver(BattleHitTables.FromArm9(t.ReadRange), new BattleMtRandom(new Mt19937(3)));
        var chara = new BattleHitObject { Flags34 = 1, Flags44 = 0x200 };
        var chara2 = new BattleHitObject { Flags34 = 2 };
        var item = new BattleHitObject { Flags34 = 0x100, Flags38 = 0x4000 };
        var rec = new byte[BattleAttackData.Size];
        rec[4] = unchecked((byte)-40);                                            // data +4: −40 (a heal)
        rec[5] = 3;
        var itemBox = new BattleHitBox { Owner = item, Flags14 = 0x10000100, Data = BattleAttackData.Parse(rec) };
        var hurt = new BattleHitBox { Owner = chara, Flags14 = 0x20000001 };
        var hurt2 = new BattleHitBox { Owner = chara2, Flags14 = 0x20000002 };
        var list = new List<BattleHitPair> { new(hurt, itemBox), new(hurt2, itemBox) };
        resolver.DirectContacts(list);
        Assert.Single(list);                                                     // same B: one picker at random
        var winner = list[0].A.Owner;
        Assert.Equal(0x800u, winner.Flags40 & 0x800);
        Assert.Equal(0x800u, item.Flags40 & 0x800);
        int expectHeal = winner == chara ? (-40 * 0x180) >> 2 : (-40 * 0x100) >> 2;   // +0x44 bit 0x200 with +0x38 0x4000: ×1.5
        Assert.Equal(expectHeal, winner.Direct0E8);
        Assert.Equal(3 * 0x100, winner.Direct130);
        Assert.Equal(winner == chara ? 1u : 2u, item.Dealt158);
        Assert.Equal(0x20u, winner.Flags40 & 0x20);                              // the item is not flipped
        winner.BeginFrame();
        Assert.Equal(0, winner.Direct0E8);
    }

    [Fact]
    public void ABattleWithItemsOnPlacesBoxesAndRuns()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        game.Globals.Battle.Raw[0x2B] = 1;                                       // 0x020AFEBB: items on
        var arm9 = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary;
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var s = new BattleScene(game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(arm9));
        Assert.Equal("bg_es", s.StageName);
        Assert.NotNull(s.Items);
        Assert.Equal(4, s.Items!.Boxes);
        Assert.Equal(4, s.Objects!.Category(2).Count);
        var prev = default(InputState);
        for (int n = 0; n < 600 && !s.Finished; n++)
        {
            prev = InputState.Next(prev, 0, false, 0, 0);
            p.Input = prev;
            s.Update();
        }
        Assert.All(s.Objects.Category(2), o => Assert.Equal(0x300000 + ((BattleItem)o.Data30!).Kind22 * 2, ((BattleItemNode)o.Node!).MotionId));
        Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count() > 16);
    }

    [Fact]
    public void RealCollisionConsumesJPowerItemExactlyOnce()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        g.Globals.Battle.Raw[0x2B]=1;
        var arm9=NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(),"JUS.nds")).Arm9Binary;
        var decks=new byte[]?[]{BattleTests.CpuDeckStatic("deck/jadv/001.bin"),BattleTests.CpuDeckStatic("deck/jadv/002.bin")};
        var scene=new BattleScene(g,new BattleSetup(0,2,0,0,0,decks),new Ov06Arm9StageTable(arm9));
        for(int n=0;n<240;n++)scene.Update();
        var fighter=scene.Fighters[0]!;
        int baseline=BitConverter.ToInt16(g.Globals.Stage.Raw,0x60);
        Assert.True(scene.Items!.Spawn(0xA2,fighter.X,fighter.Y-0x100,0,0));
        var item=scene.Objects!.Category(1).Single(o=>((BattleItem)o.Data30!).Kind22==0xA2);
        // Actual item ALMT/ALCM contact records, not manually injected collision flags.
        for(int n=0;n<180&&!item.Destroying;n++)scene.Update();
        Assert.True(item.Destroying,$"item pos={item.Move?.X},{item.Move?.Y}, fighter={fighter.X},{fighter.Y}, flags={item.Col?.Flags40:X}/{item.Col?.Flags78:X}, record flags={string.Join(",",item.Records.Select(r=>$"{r.Flags14:X}/{r.Flags18:X}"))}");
        Assert.Equal(baseline+0x14,BitConverter.ToInt16(g.Globals.Stage.Raw,0x60));
        for(int n=0;n<30;n++)scene.Update();
        Assert.Equal(baseline+0x14,BitConverter.ToInt16(g.Globals.Stage.Raw,0x60));
    }

    [Fact]
    public void AiFieldObjectsKeepIdentityAndRefreshPositionAndLifetime()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        g.Globals.Battle.Raw[0x2B]=1;g.Globals.Battle.Raw[0x32]=2;
        var arm9=NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(),"JUS.nds")).Arm9Binary;
        var decks=new byte[]?[]{BattleTests.CpuDeckStatic("deck/jadv/001.bin"),BattleTests.CpuDeckStatic("deck/jadv/002.bin")};
        var scene=new BattleScene(g,new BattleSetup(0,2,0,0,0,decks),new Ov06Arm9StageTable(arm9));
        Assert.True(scene.Items!.Spawn(0x08,0x8000,0x4000,0,0));
        var obj=scene.Objects!.Category(1).Single();
        scene.Ai!.RunTasks();
        var entry=Assert.Single(scene.Ai.FieldList,e=>e.Category==1).Object;
        obj.Move!.X+=0x200;obj.Move.Y+=0x300;
        scene.Ai.RunTasks();var next=Assert.Single(scene.Ai.FieldList,e=>e.Category==1).Object;
        Assert.Same(entry,next);Assert.Equal(obj.Move.X,entry.X);Assert.Equal(obj.Move.Y,entry.Y);
        scene.Objects.Remove(obj);scene.Ai.RunTasks();Assert.DoesNotContain(scene.Ai.FieldList,e=>e.Category==1);
        Assert.NotEqual(0u,entry.Flags2C&1);
    }

    public static IEnumerable<object[]> PickupKinds()
    {
        var table = Tables.Value.ReadRange(BattleMapItems.TableAddress, 0x4C);
        for(int row=0;row<12;row++)
            for(int variant=0;variant<table[0x40+row];variant++)
            {
                int kind=table[0x34+row]+variant*2;
                if(kind!=0x3D) yield return new object[]{kind};
            }
    }

    [Theory]
    [MemberData(nameof(PickupKinds))]
    public void AuthoredPickupContactsConsumeItems(int kind)
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        g.Globals.Battle.Raw[0x2B]=1;
        var arm9=NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(),"JUS.nds")).Arm9Binary;
        var decks=new byte[]?[]{BattleTests.CpuDeckStatic("deck/jadv/001.bin"),BattleTests.CpuDeckStatic("deck/jadv/002.bin")};
        var scene=new BattleScene(g,new BattleSetup(0,2,0,0,0,decks),new Ov06Arm9StageTable(arm9));
        for(int n=0;n<240;n++)scene.Update();
        var fighter=scene.Fighters[0]!;
        Assert.True(scene.Items!.Spawn(kind,fighter.X,fighter.Y-0x100,0,0));
        var item=scene.Objects!.Category(1).Single(o=>((BattleItem)o.Data30!).Kind22==kind);
        Assert.Equal(0x300000+kind,((BattleItemNode)item.Node!).MotionId);
        bool collected=false;
        for(int n=0;n<180&&!item.Destroying;n++)
        {
            scene.Update();
            collected|=(item.Col!.Flags40&0x800)!=0;
        }
        Assert.True(collected && item.Destroying,$"Kind {kind:X}: collected={collected}, removed={item.Destroying}, position={item.Move?.X},{item.Move?.Y}, contact={item.Col?.Flags40:X}/{item.Col?.Flags78:X}");
    }

    [Fact]
    public void NativeItemMarkerLoopReleasesAtMarkerNext()
    {
        var (items,man,_) = Load("bg_es");
        var node=(BattleItemNode)man.Category(2)[0].Node!;
        // Verify the original box animation has the FF8n -> FF0n loop.
        var cm=node.CollisionMotion!.Value;
        var markerProp=cm.Set.PropertyIndex("Marker");
        Assert.True(markerProp>=0);
        for(int n=0;n<600;n++)node.StepMotion();
        Assert.False(node.Ended);
        node.MarkerNext();
        for(int n=0;n<300&&!node.Ended;n++)node.StepMotion();
        Assert.True(node.Ended);
    }

    [Fact]
    public void NativeBombExpiresAndExplodes()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        g.Globals.Battle.Raw[0x2B]=1;
        var arm9=NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(),"JUS.nds")).Arm9Binary;
        var decks=new byte[]?[]{BattleTests.CpuDeckStatic("deck/jadv/001.bin"),BattleTests.CpuDeckStatic("deck/jadv/002.bin")};
        var scene=new BattleScene(g,new BattleSetup(0,2,0,0,0,decks),new Ov06Arm9StageTable(arm9));
        for(int n=0;n<240;n++)scene.Update();
        var fighter=scene.Fighters[0]!;
        Assert.True(scene.Items!.Spawn(0x3D,fighter.X+0x1800,fighter.Y-0x100,0,0));
        var item=scene.Objects!.Category(3).Single(o=>((BattleItem)o.Data30!).Kind22==0x3D);
        bool exploded=false;
        for(int n=0;n<500&&!item.Destroying;n++)
        {
            scene.Update();
            exploded|=item.Node is BattleItemNode node && node.MotionId==0x300041;
        }
        Assert.True(exploded && item.Destroying,$"Explosion={exploded}, removal={item.Destroying}, motion={(item.Node as BattleItemNode)?.MotionId:X}");
    }

    [Fact]
    public void NativeSymbolCoinIncrementsScoreOnce()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        g.Globals.Battle.Raw[0x2B]=1;
        BitConverter.TryWriteBytes(g.Globals.Battle.Raw.AsSpan(0x10),2);
        BitConverter.TryWriteBytes(g.Globals.Battle.Raw.AsSpan(0x1C),18000);
        var arm9=NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(),"JUS.nds")).Arm9Binary;
        var decks=new byte[]?[]{BattleTests.CpuDeckStatic("deck/jadv/001.bin"),BattleTests.CpuDeckStatic("deck/jadv/002.bin")};
        var scene=new BattleScene(g,new BattleSetup(3,2,0,0,2,decks),new Ov06Arm9StageTable(arm9));
        for(int n=0;n<240;n++)scene.Update();
        Assert.True(scene.Items!.Symbol);
        Assert.Equal(1,scene.Flow!.Rules.Mode);
        var fighter=scene.Fighters[0]!;
        int baseline=scene.Flow.Rules.Score[0];
        var before=scene.Objects!.Category(1).ToHashSet();
        Assert.True(scene.Items.Spawn(0xC0,fighter.X,fighter.Y-0x100,0,0));
        var item=scene.Objects.Category(1).Single(o=>!before.Contains(o));
        for(int n=0;n<180&&!item.Destroying;n++)scene.Update();
        Assert.True(item.Destroying,$"coin={item.Move?.X:X},{item.Move?.Y:X} fighter={fighter.X:X},{fighter.Y:X} flags={item.Col?.Flags40:X}/{item.Col?.Flags78:X} motion={(item.Node as BattleItemNode)?.MotionId:X} active={scene.Flow.Rules.Active} score={scene.Flow.Rules.Score[0]} records={string.Join(",",item.Records.Select(r=>$"{r.Flags14:X}/{r.Flags18:X}"))}");
        Assert.Equal(baseline+1,scene.Flow.Rules.Score[0]);
        for(int n=0;n<30;n++)scene.Update();
        Assert.Equal(baseline+1,scene.Flow.Rules.Score[0]);
    }
}
