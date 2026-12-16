using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>Breakable walls (BattleMapWall.cpp) and the moving floors as collision objects (BattleMapFloorCol.cs).</summary>
public sealed class BattleStageObjectTests
{
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);

    private static ResourceManager Res()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("stage/stage.aar");
        return res;
    }

    private static (BattleStageCollision Stage, BattleStageObjects Objects, ResourceManager Res) Load(string name)
    {
        var res = Res();
        var objs = new BattleStageObjects(res.Read($"stage/{name}.bin"), true);
        return (new BattleStageCollision(objs.Bin, Tables.Value.BattleCollision!), objs, res);
    }

    [Fact]
    public void WallsTakeDamageThroughTheirStatesAndBreak()
    {
        var (stage, _, _) = Load("bg_cm");
        var se = new List<(int, int)>();
        var walls = new BattleMapWalls(stage, new Mt19937(1), 16) { PlaySe = (a, n) => se.Add((a, n)) };
        stage.Walls = walls;
        Assert.Equal(16, walls.Walls.Count);
        var w = walls.Walls[0];
        int wi = 0;
        Assert.Equal(w.MaxHp / 2, w.Threshold[0]);
        Assert.Equal(0, w.State);
        Span<int> box = stackalloc int[4];
        Assert.Equal(2, stage.RecordBox(w.Record, box));                         // a wall record has kind 2
        Assert.Equal(wi, stage.RecordS16(w.Record, 0x16));
        Assert.False(stage.RecordTableKind3(w.Record));
        int x0 = box[0] + 0x100, y0 = box[1] + 0x100, x1 = box[0] + box[2] - 0x100, y1 = box[1] + box[3] - 0x100;

        // map +0x3C bit 0 (the rule inits): no damage, SE 0x2B
        stage.MapFlags |= 1;
        Assert.Equal(w.Record, walls.Hit(x0, y0, x1, y1, 1000));
        Assert.Equal(w.MaxHp, w.Hp);
        Assert.Equal((0x7A, 0x2B), se[^1]);
        stage.MapFlags &= ~1u;

        // half the strength → state 1 (threshold +0x1C = max / 2 is no longer below +0x22)
        walls.Hit(x0, y0, x1, y1, w.MaxHp - w.Threshold[0]);
        Assert.Equal(1, w.State);
        Assert.Equal((0x7A, 0xF), se[^1]);
        int kindBefore = stage.KindAt(box[0] + 0x800, box[1] + 0x800);
        Assert.Equal(2, kindBefore);
        walls.Hit(x0, y0, x1, y1, 0x7FFF);
        Assert.Equal(3, w.State);
        Assert.Contains((0x7A, 0x37), se);
        Assert.True(stage.RecordTableKind3(w.Record));                          // FUN_0207E338 case 8
        Assert.Equal(1, walls.BrokenCount);
        Assert.Equal(0, stage.KindAt(box[0] + 0x800, box[1] + 0x800));           // FUN_02162BA4 emptied the cells
        Assert.Equal(-1, stage.Record(BattleStageCollision.CellIndex(box[0] + 0x800, box[1] + 0x800)));
        Assert.Equal(-1, walls.Hit(x0, y0, x1, y1, 10));                         // nothing left there

        // break every wall → map +0x3C bit 1 (rule 0xF's goal), then hits are ignored
        foreach (var o in walls.Walls)
        {
            if (o.State == 3) continue;
            stage.RecordBox(o.Record, box);
            walls.Hit(box[0] + 0x100, box[1] + 0x100, box[0] + box[2] - 0x100, box[1] + box[3] - 0x100, 0x7FFF);
        }
        Assert.All(walls.Walls, o => Assert.Equal(3, o.State));
        Assert.NotEqual(0u, stage.MapFlags & 2);
        Assert.Equal(-1, walls.Hit(0, 0, 0x3FF00, 0x3FF00, 10));
    }

    [Fact]
    public void AnAttackBoxBreaksAWallThroughTheCollisionPass()
    {
        var (stage, _, _) = Load("bg_cm");
        var se = new List<(int, int)>();
        var walls = new BattleMapWalls(stage, new Mt19937(1), 16) { PlaySe = (a, n) => se.Add((a, n)) };
        stage.Walls = walls;
        var w = walls.Walls[0];
        Span<int> box = stackalloc int[4];
        stage.RecordBox(w.Record, box);
        var owner = new BattleHitObject();
        owner.Move.X = box[0] + box[2] / 2;
        owner.Move.Y = box[1] + box[3] / 2;
        var obj = new BattleColObj { Owner = owner, Position = () => (0, 0) };
        var node = new BattleColNode { Obj = obj, Type = 0x20, Count = 1 };
        node.Rects[0] = new BattleBox(0, 0, 8, 8);
        var data = new byte[BattleAttackData.Size];
        data[4] = 30;                                                             // power (data +4)
        var rec = new BattleHitBox { Owner = owner, Node = node, Flags14 = 0x10000000, Data = BattleAttackData.Parse(data) };
        // FUN_0207E664: damage = (+0x184 · power · 0x100) >> 16 = 30 with the default rate 0x100
        walls.CollectAttacks(owner, [rec]);
        walls.DamagePass([0, 0, 0, 0, 0], null);
        Assert.Equal(w.MaxHp - 30, w.Hp);
        Assert.Equal(1, w.State);                                                // 20 ≤ 25 (= +0x1C)
        Assert.Equal(1, rec.Flags2A & 1);                                        // the record is spent
        Assert.NotEqual(0u, owner.Flags40 & 0x40000);
        walls.CollectAttacks(owner, [rec]);                                       // +0x2A bit 0 keeps it off list +0x70
        walls.DamagePass([0, 0, 0, 0, 0], null);
        Assert.Equal(w.MaxHp - 30, w.Hp);
        rec.Flags2A = 0;
        walls.CollectAttacks(owner, [rec]);
        walls.DamagePass([0, 0, 0, 0, 0], null);
        Assert.Equal(3, w.State);
    }

    [Fact]
    public void AWallWithStrengthMinusOneTakesNoDamage()
    {
        var (stage, _, _) = Load("bg_bl");
        var se = new List<(int, int)>();
        var walls = new BattleMapWalls(stage, new Mt19937(1), 16) { PlaySe = (a, n) => se.Add((a, n)) };
        var w = walls.Walls[6];
        Assert.Equal(-1, w.MaxHp);                                               // bin +2 = −1: +0x22 = −1 (FUN_02167740 skips it)
        Span<int> box = stackalloc int[4];
        stage.RecordBox(w.Record, box);
        Assert.Equal(w.Record, walls.Hit(box[0] + 0x100, box[1] + 0x100, box[0] + box[2] - 0x100, box[1] + box[3] - 0x100, 0x7FFF));
        Assert.Equal(0, w.State);
        Assert.Equal((0x7A, 0x2B), se[^1]);
    }

    [Fact]
    public void EveryStageWallRecordIsAWallCell()
    {
        Span<int> box = stackalloc int[4];
        foreach (var name in new[] { "bg_bb", "bg_bl", "bg_cg", "bg_ch", "bg_cm", "bg_es", "bg_op", "bg_old_bc" })
        {
            var (stage, _, _) = Load(name);
            var walls = new BattleMapWalls(stage, new Mt19937(1), 32);
            for (int i = 0; i < walls.Walls.Count; i++)
            {
                var w = walls.Walls[i];
                Assert.Equal(2, stage.RecordBox(w.Record, box));
                Assert.Equal(i, stage.RecordS16(w.Record, 0x16));
                Assert.Equal(2, stage.KindAt(box[0] + 0x800, box[1] + 0x800));
            }
        }
    }

    private static short[] Speeds()
    {
        var a = Arm9.Value;
        return Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadInt16LittleEndian(a.AsSpan(0x92EA8 + i * 2))).ToArray();
    }

    [Fact]
    public void MovingFloorsBecomeObjectFloorsFromTheirMotionRects()
    {
        var (stage, objs, res) = Load("bg_ch");
        var floors = new BattleMapMoveFloors(new BattleMobFile(res.Read("stage/bg_ch.mob")), objs, Speeds(), true);
        res.Mount("stage/bg_ch_floor.aar");
        var man = new BattleColManager();
        var col = new BattleMapFloorCollision(floors, man, new BattleColWorks(Tables.Value, null),
            id => { try { return new AlmtMotionSet(res.Read(id, (byte)'A')); } catch (FileNotFoundException) { return null; } });
        col.ApplyMotions();                                                       // the props build the nodes
        man.Step();
        col.BeginHitPass([]);
        int found = 0;
        foreach (var o in col.Floors)
        {
            Assert.Single(o.Records);
            Assert.NotEqual(0u, o.Records[0].Flags14 & 0x800);                    // +0x14 = object +0x34 (0x800) | table
            if (o.Obj.BodyNode is not { Count: > 0 } n) continue;
            int cx = o.Floor.Move.X + n.Cur.X * 0x100;
            int top = o.Floor.Move.Y + (n.Cur.Y - n.Cur.HalfHeight) * 0x100;
            Assert.Equal(top, o.Top);
            int qy = top - 0x2000;                                                // 32 px above the floor
            var grid = stage.FloorUnder(cx, qy);
            var r = col.FloorUnder(cx, qy, grid);
            if (grid.Record != -1 && top < grid.FloorY)
            {
                Assert.Equal((o.Floor.Record, (sbyte)0xC, top), r);
                Assert.Equal(o.Floor.Record, col.RecordUnder(cx, qy, stage.RecordBelow(cx, qy), rec =>
                {
                    Span<int> b = stackalloc int[4]; stage.RecordBox(rec, b); return b[1];
                }));
                found++;
            }
        }
        Assert.True(found > 0);
        // FUN_02085D00 → 0x02162D38: no pit under a floor that is present
        stage.MoveFloorAt = floors.OnFloor;
        var f0 = col.Floors[0];
        int x = objs.RecordX(f0.Floor.Record) + 0x100, y = objs.RecordY(f0.Floor.Record) - 0x100;
        if ((objs.RecordFlags(f0.Floor.Record) & 4) != 0) Assert.False(stage.PitBelow(x, y));
    }

    /// <summary>A battle on a stage in its main state, with fighter 0 dropped 24 px above a chosen moving floor.</summary>
    private static (BattleScene S, BattleMapFloorCollision.FloorObject Floor, BattleScene.Fighter F, Action Step) OnFloor(string stage,
        Func<BattleMapFloorCollision.FloorObject, bool> pick)
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var table = new Ov06Arm9StageTable(Arm9.Value);
        int stageId = Enumerable.Range(0, 64).First(i => table.Name(i) == stage);
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        game.Globals.Battle.Raw[0x2C] = 1;                                        // gimmicks on (0x020AFEBC)
        var s = new BattleScene(game, new BattleSetup(0, 2, 0, stageId, 0, decks), table);
        var fc = s.FloorCollision!;
        Assert.NotNull(fc);
        var prev = default(InputState);
        void Step() { prev = InputState.Next(prev, 0, false, 0, 0); p.Input = prev; s.Update(); }
        for (int i = 0; i < 600 && s.Flow!.Current != BattleFlow.State.Main; i++) Step();
        Step();
        var floor = fc.Floors.First(o => o.Obj.BodyNode is { Count: > 0 } && pick(o));
        var f = s.Fighters[0]!;
        var n = floor.Obj.BodyNode!;
        f.Move.X = f.Move.PrevX = floor.Floor.Move.X + n.Cur.X * 0x100;
        f.Move.Y = f.Move.PrevY = floor.Top - 0x1800;
        f.Move.Vx = f.Move.Vy = 0;
        bool landed = false;
        for (int i = 0; i < 120 && !landed; i++)
        {
            Step();
            landed = floor.StoodOn;
        }
        Assert.True(landed, "the character lands on the floor (FUN_020802D0 sets the floor's +0x78 bit 0)");
        return (s, floor, f, Step);
    }

    [Fact]
    public void ACharacterRidesAMovingFloor()
    {
        // bg_cg: mode-0 floors moving sideways
        var (_, floor, f, step) = OnFloor("bg_cg", o => o.Floor.Mode == 0 && o.Floor.Path.Any(q => q.Vx != 0));
        int fx0 = floor.Floor.Move.X, cx0 = f.Move.X;
        for (int i = 0; i < 30; i++)
        {
            step();
            var b = f.Box!.Value;
            int bottom = f.Move.Y + (b.Y + b.HalfHeight) * 0x100;
            Assert.InRange(bottom - floor.Top, -0x400, 0x400);                   // stands on the floor's top
        }
        Assert.NotEqual(fx0, floor.Floor.Move.X);
        Assert.Equal(floor.Floor.Move.X - fx0, f.Move.X - cx0);                   // the kind-0 joints carried it
    }

    [Fact]
    public void AnItemThatLandsOnAMovingFloorIsGrounded()
    {
        // bg_cm: a box (category 2) drops onto the floor object over the gap at x 480. FUN_020802D0 sets the landed
        // object's +0x78 |= 0x202 for any object of list +0x80; the stage contact then keeps it on the floor
        // the box spawn points are random (the game RNG is seeded from the clock, FUN_0206DF9C): fixed seeds are tried
        // until one drops a box onto a moving floor
        var table = new Ov06Arm9StageTable(Arm9.Value);
        int stageId = Enumerable.Range(0, 64).First(i => table.Name(i) == "bg_cm");
        BattleScene? s = null;
        List<BattleObj> riders = [];
        for (uint seed = 1; seed <= 64 && riders.Count == 0; seed++)
        {
            var game = new JusGame(new FakePlatform(), new TestExternals());
            game.BattleRandom.Seed(seed);
            var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
            game.Globals.Battle.Raw[0x2B] = 1; game.Globals.Battle.Raw[0x2C] = 1;
            s = new BattleScene(game, new BattleSetup(0, 2, 0, stageId, 0, decks), table);
            for (int i = 0; i < 120; i++) s.Update();
            var floors = s.FloorCollision!.Floors;
            riders = s.Objects!.Category(2).Where(o => o.Col is { } c
                && floors.Any(f => f.Obj.BodyNode is { Count: > 0 } n && Math.Abs(c.Move.X - (f.Floor.Move.X + n.Cur.X * 0x100)) < 0x800
                    && Math.Abs(c.Move.Y - f.Top) < 0x1000)).ToList();
        }
        Assert.NotEmpty(riders);
        foreach (var o in riders)
        {
            int y = o.Col!.Move.Y;
            Assert.NotEqual(0u, o.Col.Flags78 & 2);
            for (int i = 0; i < 30; i++) s!.Update();
            Assert.Equal(y, o.Col.Move.Y);                                        // it stays on the floor
        }
    }

    [Fact]
    public void StandingOnACrumblingFloorAdvancesIt()
    {
        // bg_ch: mode-4 floors (FUN_02086364) advance a state every 0x78 frames while stood on
        var (_, floor, _, step) = OnFloor("bg_ch", o => o.Floor.Mode == 4);
        Assert.Equal(0, floor.Floor.State);
        for (int i = 0; i < 0x7A; i++) step();
        Assert.Equal(1, floor.Floor.State);
    }

    [Fact]
    public void BattlesWithStageObjectsRun()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var table = new Ov06Arm9StageTable(Arm9.Value);
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        foreach (var name in new[] { "bg_bl", "bg_cm", "bg_hk" })
        {
            int id = Enumerable.Range(0, 64).First(i => table.Name(i) == name);
            game.Globals.Battle.Raw[0x2C] = 1;
            var s = new BattleScene(game, new BattleSetup(0, 2, 0, id, 0, decks), table);
            Assert.NotNull(s.Walls);
            var prev = default(InputState);
            for (int i = 0; i < 200; i++)
            {
                prev = InputState.Next(prev, i % 40 < 20 ? PadButtons.B : 0, false, 0, 0);
                p.Input = prev;
                s.Update();
            }
        }
    }
}
