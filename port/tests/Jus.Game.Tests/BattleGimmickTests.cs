using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>Stage gimmicks (BattleMapGimmick.cpp), grips (BattleMapGripLoad / FUN_020826A0 / kind-2 joints) and the
/// trampoline bounce (FUN_020805E8 → state 0xF).</summary>
public sealed class BattleGimmickTests
{
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);

    private static BattleMobFile Mob(string name)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("stage/stage.aar");
        return new BattleMobFile(res.Read($"stage/{name}.mob"));
    }

    private sealed class Host : IBattleGimmickHost
    {
        public readonly List<(int Motion, bool Left, int X, int Y, byte P6, ushort Speed)> Shots = [];
        public readonly List<(int, int)> Se = [];
        public readonly List<(short, byte, byte)> Quakes = [];
        public readonly List<(int, bool)> Conveyors = [], Floors = [];
        public readonly List<uint> Effects = [];
        public BattleStageObjNode? CreateNode() => new([]);
        public void Fire(BattleObj shooter, BattleShotData data, BattleShotRecord rec, bool facingLeft, int x, int y, byte p6) =>
            Shots.Add((rec.Motion, facingLeft, x, y, p6, rec.Speed));
        public void PlaySe(int arc, int n) => Se.Add((arc, n));
        public void Effect(uint id, int x, int y, bool flip) => Effects.Add(id);
        public void Quake(short frames, byte ax, byte ay) => Quakes.Add((frames, ax, ay));
        public uint MapFlags { get; set; }
        public void SetConveyor(int i, bool on) => Conveyors.Add((i, on));
        public void SetFloorSolid(int i, bool on) => Floors.Add((i, on));
        public IBattleRandom Random { get; } = new Fixed();
        private sealed class Fixed : IBattleRandom { public uint Next() => 7; }
    }

    private static (BattleMapGimmicks G, Host H, BattleObjManager M) Make(string stage, bool on = true)
    {
        var m = new BattleObjManager(new BattleColManager(), new BattleMoveManager());
        var h = new Host();
        var g = BattleMapGimmicks.Create(on, Mob(stage), m, h, new BattleColWorks(Tables.Value, null), Tables.Value.ReadRange);
        return (g!, h, m);
    }

    [Fact]
    public void GimmicksNeedTheSettingAndABlock()
    {
        var m = new BattleObjManager(new BattleColManager(), new BattleMoveManager());
        Assert.Null(BattleMapGimmicks.Create(false, Mob("bg_na"), m, new Host(), null, Tables.Value.ReadRange));   // 0x020AFEBC off
        Assert.Null(BattleMapGimmicks.Create(true, Mob("bg_bl"), m, new Host(), null, Tables.Value.ReadRange));    // no gimmicks
    }

    [Fact]
    public void ObjectsAreCategoryFiveWithTheirKind()
    {
        var (g, _, m) = Make("bg_na");
        Assert.Equal(10, g.Entries.Count);
        Assert.Equal(0xC, g.Shooter!.Byte39);
        foreach (var e in g.Entries)
        {
            if (e.Type == 7) { Assert.Null(e.Obj); continue; }                     // 0x02163A1C makes no object
            Assert.NotNull(e.Obj);
            Assert.Equal(e.Type, e.Obj!.Byte39);
            Assert.Equal(5, e.Obj.Category);                                         // p34 0x2000 → 0x0209FFB8[5] = 0x82000
            Assert.Equal(e.Record.X, e.Obj.Move!.X);
            Assert.NotEqual(0u, e.Obj.Move.Flags & BattleMoveObject.FlagNoGravity);
            Assert.NotEqual(0u, e.Obj.Col!.Flags40 & 0x40000000);
            Assert.Equal(0x2100u | 0x20C000, e.Obj.Col3C & 0x20FFFF);
        }
        Assert.Contains(g.Shooter, m.Category(5));
        // the kind-7 init patched the shot records' motions (0x021724E4 / 0x02172504 = 0x401200 / 0x401201 + image)
        var p = g.Entries.First(e => e.Type == 7);
        Assert.Equal(0x401200 + p.Image, g.ShotData[5]!.Motion);
        Assert.Equal(0x401201 + p.Image, g.ShotData[6]!.Motion);
    }

    [Fact]
    public void AShotSwitchFiresFromItsPointsWhenHit()
    {
        var (g, h, _) = Make("bg_na");
        var sw = g.Entries[0];
        Assert.Equal(8, sw.Type);
        sw.Obj!.Col!.Flags40 |= 0x10;                                                // hit last hit pass (FUN_02163D18)
        g.Task();
        Assert.Equal(3, h.Shots.Count);                                              // data: count 3, entries 3, 4, 9
        int[] k = [3, 4, 9];
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal((g.Entries[k[i]].Record.X, g.Entries[k[i]].Record.Y, (byte)7), (h.Shots[i].X, h.Shots[i].Y, h.Shots[i].P6));
            Assert.Equal(g.ShotData[5]!.Motion, h.Shots[i].Motion);                // record 0x021724D8
        }
    }

    [Fact]
    public void AFloorSwitchHidesItsFloorsAndBringsThemBack()
    {
        var (g, h, _) = Make("bg_na");
        var sw = g.Entries[6];
        Assert.Equal(9, sw.Type);
        sw.Obj!.Col!.Flags40 |= 0x10;
        g.Task();
        Assert.Equal((1, false), h.Floors[^1]);                                       // FUN_02085C40(…, 1, 0)
        // a node without motions never ends, so the switch stays in state 0 (the reset needs the motion's end)
        Assert.Equal(0, sw.State);
    }

    [Fact]
    public void TheQuakeShakesThenSetsTheMapBit()
    {
        var (g, h, _) = Make("bg_kn");
        var q = g.Entries.Single();
        Assert.Equal(10, q.Type);
        Assert.Null(q.Obj);
        int wait = q.Data[0] | q.Data[1] << 8, len = q.Data[2] | q.Data[3] << 8;       // 0x258 / 0x32
        Assert.Equal((0x258, 0x32), (wait, len));
        for (int i = 0; i < wait - 0x3C; i++) g.Task();
        Assert.Empty(h.Quakes);
        g.Task();                                                                     // timer 0x3C
        Assert.Equal((8, 8, 8), ((int)h.Quakes[0].Item1, (int)h.Quakes[0].Item2, (int)h.Quakes[0].Item3));
        Assert.Equal((0x7A, 0x4A), h.Se[0]);
        for (int i = 0; i < 0x3C - 0x1E; i++) g.Task();
        Assert.Equal(2, h.Quakes.Count);
        for (int i = 0; i < 0x1E; i++) g.Task();
        Assert.Equal(3, h.Quakes.Count);
        Assert.Equal((short)0x32, h.Quakes[2].Item1);
        Assert.Equal(4u, h.MapFlags & 4);
        Assert.Equal((0x7A, 0x4B), h.Se[^1]);
        for (int i = 0; i < len; i++) g.Task();
        Assert.Equal(0u, h.MapFlags & 4);
    }

    [Fact]
    public void TheDropperFiresAtARandomPointEvery0x79Frames()
    {
        var (g, h, _) = Make("bg_es");
        var d = g.Entries.Single();
        Assert.Equal(4, d.Type);
        for (int i = 0; i < 0x78; i++) g.Task();
        Assert.Empty(h.Shots);
        g.Task();
        Assert.Single(h.Shots);
        uint n = BitConverter.ToUInt32(d.Data, 0);
        int pick = (int)(7 % n);
        int x = BitConverter.ToInt32(d.Data, 4 + pick * 8), y = BitConverter.ToInt32(d.Data, 8 + pick * 8);
        Assert.Equal((x, y, x > 0x20000, (byte)4), (h.Shots[0].X, h.Shots[0].Y, h.Shots[0].Left, h.Shots[0].P6));
        Assert.Equal(0x401200 + d.Image, h.Shots[0].Motion);                        // record 0 patched by 0x02163954
        for (int i = 0; i < 0x78; i++) g.Task();
        Assert.Single(h.Shots);
        g.Task();
        Assert.Equal(2, h.Shots.Count);
    }

    [Fact]
    public void AConveyorSwitchTogglesItsConveyors()
    {
        var (g, h, _) = Make("bg_bb");
        var sw = g.Entries.Single(e => e.Type == 2);
        sw.Obj!.Col!.Flags40 |= 0x10;
        g.Task();
        Assert.Equal([(0, false), (1, false)], h.Conveyors);
        Assert.Equal(1, sw.State);
        sw.Obj.Col.Flags40 |= 0x10;
        g.Task();
        Assert.Equal((1, true), h.Conveyors[^1]);
        Assert.Equal(0, sw.State);
    }

    [Fact]
    public void GripsAreCategoryEightObjectsAndTheWallsSwitchThem()
    {
        var m = new BattleObjManager(new BattleColManager(), new BattleMoveManager());
        var mob = Mob("bg_bl");
        var grips = BattleMapGrips.Load(mob, m, [], null)!;
        Assert.Equal(16, grips.Objects.Count);
        foreach (var o in grips.Objects)
        {
            Assert.Equal(8, o!.Category);                                            // p34 0x10000
            Assert.DoesNotContain(o.Move!, m.Moves.Objects);                         // FUN_02083A90
            Assert.Equal(0x30000u, o.Col!.Flags78 & 0x30000);
            Assert.NotEqual(0u, o.Col.Flags40 & 8);
        }
        Assert.Equal(mob.Grips[3].X, grips.Objects[3]!.Move!.X);
    }

    [Fact]
    public void AGripHoldsACharacterAtItsRectAndLetsGo()
    {
        var man = new BattleColManager();
        var m = new BattleObjManager(man, new BattleMoveManager());
        var grips = BattleMapGrips.Load(Mob("bg_bl"), m, [], null)!;
        var g = grips.Objects[0]!;
        var chara = new BattleHitObject { Move = new BattleMoveObject { X = 0x10000, Y = 0x10000, Vx = 0x300 } };
        var cObj = new BattleColObj { Owner = chara, Position = () => (0, 0) };
        var gNode = new BattleColNode { Obj = g.ColObj!, Type = 7, Count = 1, Flags18 = 1 };
        gNode.Rects[0] = new BattleBox(2, -6, 4, 4);
        var cNode = new BattleColNode { Obj = cObj, Type = 9, Count = 1, Flags18 = 1 };
        cNode.Rects[0] = new BattleBox(0, -20, 4, 4);
        cObj.Works.Add(cNode);
        var ra = new BattleHitBox { Owner = chara, Node = cNode, Flags14 = 0x20000 };
        var rb = new BattleHitBox { Owner = g.Col!, Node = gNode, Flags14 = 0x10000 };
        cNode.Record = ra; gNode.Record = rb;
        // the dispatch routes the pair to list +0xA0
        var lists = BattleHitResolver.Dispatch([new BattleHitPair(ra, rb)]);
        Assert.Single(lists.Grip);
        uint effect = 0;
        grips.Effect = (id, _, _) => effect = id;
        grips.HangPass(lists.Grip, _ => cObj);
        Assert.Equal(0x230003u, effect);
        Assert.Equal(2u, chara.Flags40 & 6);                                         // node type 7 → bit 2
        Assert.True(grips.Holds(chara) && grips.Holds(g.Col!));
        Assert.Equal(0x400u, chara.Move.Flags & 0x400);
        Assert.Equal(0, chara.Move.Vx);
        Assert.NotEqual(0, cNode.Flags18 & 0x40);
        grips.Step();
        // +0x18 = −(−4) = 4 (the grip's node is not flipped), +0x1A = 4
        Assert.Equal(g.Move!.X + (2 + 4) * 0x100, chara.Move.X);
        Assert.Equal(g.Move.Y + (-6 + 4) * 0x100 - (-20) * 0x100, chara.Move.Y);
        grips.Detach(chara);                                                          // FUN_0207D180
        Assert.Equal(0u, chara.Flags40 & 6);
        Assert.Equal(0u, chara.Move.Flags & 0x400);
        Assert.False(grips.Holds(g.Col!));
        Assert.Equal(0, cNode.Flags18 & 0x40);
    }

    [Fact]
    public void BattlesOnGimmickStagesRun()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var table = new Ov06Arm9StageTable(Arm9.Value);
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        foreach (var name in new[] { "bg_bb", "bg_es", "bg_gt", "bg_hh", "bg_kn", "bg_na", "bg_oj", "bg_op" })
        {
            int id = Enumerable.Range(0, 64).First(i => table.Name(i) == name);
            game.Globals.Battle.Raw[0x2C] = 1;                                        // gimmicks on (0x020AFEBC)
            var s = new BattleScene(game, new BattleSetup(0, 2, 0, id, 0, decks), table);
            Assert.NotNull(s.Gimmicks);
            Assert.NotNull(s.Grips);
            Assert.All(s.Gimmicks!.Entries.Where(e => e.Type is not (4 or 5 or 6 or 7 or 10)), e => Assert.True(e.Obj?.Node is not null, $"{name} kind {e.Type}"));
            var prev = default(InputState);
            for (int i = 0; i < 400; i++)
            {
                prev = InputState.Next(prev, i % 40 < 20 ? PadButtons.B : 0, false, 0, 0);
                p.Input = prev;
                s.Update();
            }
        }
    }

    [Fact]
    public void ATrampolineBouncesACharacter()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var table = new Ov06Arm9StageTable(Arm9.Value);
        int id = Enumerable.Range(0, 64).First(i => table.Name(i) == "bg_hh");
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        game.Globals.Battle.Raw[0x2C] = 1;
        var s = new BattleScene(game, new BattleSetup(0, 2, 0, id, 0, decks), table);
        var prev = default(InputState);
        void Step() { prev = InputState.Next(prev, 0, false, 0, 0); p.Input = prev; s.Update(); }
        for (int i = 0; i < 600 && s.Flow!.Current != BattleFlow.State.Main; i++) Step();
        var t = s.Gimmicks!.Entries.First(e => e.Type == 0);
        var f = s.Fighters[0]!;
        f.Move.X = f.Move.PrevX = t.Record.X;
        f.Move.Y = f.Move.PrevY = t.Record.Y - 0x3000;
        f.Move.Vx = f.Move.Vy = 0;
        bool bounced = false;
        for (int i = 0; i < 90 && !bounced; i++)
        {
            Step();
            bounced = f.Chara!.Slot.Id == 0xF;
        }
        Assert.True(bounced, "the character falls onto the trampoline and state 0xF launches it");
    }

    [Fact]
    public void AFallingCharacterCatchesAGrip()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var table = new Ov06Arm9StageTable(Arm9.Value);
        int id = Enumerable.Range(0, 64).First(i => table.Name(i) == "bg_db");
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var s = new BattleScene(game, new BattleSetup(0, 2, 0, id, 0, decks), table);
        var prev = default(InputState);
        void Step() { prev = InputState.Next(prev, 0, false, 0, 0); p.Input = prev; s.Update(); }
        for (int i = 0; i < 600 && s.Flow!.Current != BattleFlow.State.Main; i++) Step();
        // every grip of bg_db sits behind a wall (BattleMapInitWall turned them off); turn grip 0 on as a broken wall does
        Assert.Equal(0x300044, s.Grips!.MotionOf(0));
        s.Grips.SetEnabled(0, true);
        Assert.Equal(0x300042, s.Grips.MotionOf(0));
        Step();
        var grip = s.Grips.Objects[0]!;
        var f = s.Fighters[0]!;
        bool hung = false;
        // drop the character past the grip at a few horizontal offsets until its grip box meets the grip's
        for (int dx = -0x1800; dx <= 0x1800 && !hung; dx += 0x400)
        {
            f.Move.X = f.Move.PrevX = grip.Move!.X + dx;
            f.Move.Y = f.Move.PrevY = grip.Move.Y - 0x3000;
            f.Move.Vx = f.Move.Vy = 0;
            for (int i = 0; i < 40 && !hung; i++)
            {
                Step();
                hung = f.Chara!.Slot.Id == 0x10;
            }
        }
        Assert.True(hung, "FUN_020826A0 hangs the character and FUN_0215E534 starts state 0x10");
        Assert.True(s.Grips.Holds(f.Col!));
        int x = f.Move.X;
        for (int i = 0; i < 5; i++) Step();
        Assert.Equal(x, f.Move.X);                                                   // the kind-2 joint holds it
    }
}
