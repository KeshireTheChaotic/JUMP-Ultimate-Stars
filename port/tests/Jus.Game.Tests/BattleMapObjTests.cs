using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

public sealed class BattleMapObjTests
{
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    /// <summary>The move-floor speed table, arm9 0x02092EA8 (4 × s16), read by the test itself.</summary>
    private static short[] Speeds()
    {
        var a = Arm9.Value;
        return Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadInt16LittleEndian(a.AsSpan(0x92EA8 + i * 2))).ToArray();
    }

    private static ResourceManager Res()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("stage/stage.aar");
        return res;
    }

    private static readonly string[] Stages =
    [
        "bg_bb", "bg_bl", "bg_cg", "bg_ch", "bg_cj", "bg_cm", "bg_cs", "bg_cu", "bg_db", "bg_es", "bg_gt", "bg_hh", "bg_hk",
        "bg_kk", "bg_kn", "bg_na", "bg_oj", "bg_op", "bg_ss", "bg_old_bc", "bg_old_bu", "bg_old_ch", "bg_old_cs", "bg_old_dg",
        "bg_old_dn", "bg_old_ds", "bg_old_ig", "bg_old_jj", "bg_old_pj", "bg_old_rk", "bg_old_sd", "bg_old_sk", "bg_old_to",
        "bg_old_tr", "bg_old_yh", "bg_old_yo",
    ];

    [Fact]
    public void EveryMobFileParsesAndItsBlocksChain()
    {
        var res = Res();
        foreach (var name in Stages)
        {
            var data = res.Read($"stage/{name}.mob");
            var mob = new BattleMobFile(data);
            int Size(int o) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(o + 2));
            Assert.Equal(mob.ItemOffset - mob.MoveFloorOffset, Size(mob.MoveFloorOffset));
            Assert.Equal(mob.GripOffset - mob.ItemOffset, Size(mob.ItemOffset));
            Assert.Equal(mob.GimmickOffset - mob.GripOffset, Size(mob.GripOffset));
            Assert.Equal(Size(mob.MoveFloorOffset) - 4, mob.MoveFloors.Sum(f => f.Size));
            Assert.Equal(data.Length - mob.GimmickOffset - 4, mob.Gimmicks.Sum(g => g.Size));   // the gimmick block's u16 is 0
            Assert.Equal(Size(mob.GripOffset), 4 + 12 * mob.Grips.Count);
            foreach (var f in mob.MoveFloors)
                Assert.True(0x24 + f.Path.Count * 8 + f.Neighbours.Count * 2 <= f.Size, name);
            Assert.Equal(100, mob.Items.Weights.Sum(w => w));            // the item weights are percentages
        }
    }

    [Fact]
    public void StageObjectCountsComeFromTheMapInfo()
    {
        var res = Res();
        foreach (var name in Stages)
        {
            var bin = res.Read($"stage/{name}.bin");
            var s = new BattleStageObjects(bin, gimmicksOn: true);
            int info = BinaryPrimitives.ReadInt32LittleEndian(bin.AsSpan(4));
            Assert.Equal(bin[info + 0x2C], s.Walls.Count);
            Assert.Equal(bin[info + 0x2D], s.Conveyors.Length);
            foreach (var w in s.Walls) Assert.InRange(w.Record, 0, s.RecordCount - 1);
            var mob = new BattleMobFile(res.Read($"stage/{name}.mob"));
            Assert.True(s.FirstMoveFloorRecord + mob.MoveFloors.Count <= s.RecordCount, name);
        }
        var bb = new BattleStageObjects(res.Read("stage/bg_bb.bin"), true);
        Assert.Equal(12, bb.Walls.Count);
        Assert.Equal(2, bb.Conveyors.Length);
        Assert.True(bb.Conveyors.All(c => c.Active));
        Assert.DoesNotContain(new BattleStageObjects(res.Read("stage/bg_bb.bin"), false).Conveyors, c => c.Active);
    }

    [Fact]
    public void BgCgMovingFloorFollowsItsPath()
    {
        var res = Res();
        var mob = new BattleMobFile(res.Read("stage/bg_cg.mob"));
        var stage = new BattleStageObjects(res.Read("stage/bg_cg.bin"), true);
        Assert.Equal(2, mob.MoveFloors.Count);
        var r = mob.MoveFloors[0];
        Assert.Equal((368, 480, 0, -64, -1), (r.HomeX, r.HomeY, (int)r.Mode, (int)r.RecordOffsetX, (int)r.RecordOffsetY));
        Assert.Equal(new BattleMoveFloorRecord.PathPoint(0, 640, 480, 0x01E00280), r.Path[0]);
        Assert.Equal(new short[] { 13 }, r.Neighbours);

        var speeds = Speeds();
        Assert.Equal((short)0x80, speeds[0]);
        var floors = new BattleMapMoveFloors(mob, stage, speeds, gimmicksOn: true);
        var f = floors.Floors[0];
        // 272 px at 0x80/256 px per frame: 544 frames, vx = 0x80, timer 543
        Assert.Equal((short)543, f.Path[0].Frames);
        Assert.Equal((short)0x80, f.Path[0].Vx);
        Assert.Equal((short)543, f.Timer);
        for (int i = 0; i < 543; i++) floors.Update();
        Assert.Equal((368 << 8) + 543 * 0x80, f.Move.X);
        floors.Update();                                           // snap to (640, 480), then back with −0x80
        Assert.Equal((640 << 8) - 0x80, f.Move.X);
        Assert.Equal(480 << 8, f.Move.Y);
        Assert.Equal(f.Move.X + (-64 << 8), stage.RecordX(f.Record));
        Assert.Equal(f.Move.Y + (-1 << 8), stage.RecordY(f.Record));
    }

    [Fact]
    public void WithTheGimmicksOffTheFloorsStayHome()
    {
        var res = Res();
        var floors = new BattleMapMoveFloors(new BattleMobFile(res.Read("stage/bg_cg.mob")),
            new BattleStageObjects(res.Read("stage/bg_cg.bin"), false), Speeds(), gimmicksOn: false);
        for (int i = 0; i < 100; i++) floors.Update();
        Assert.All(floors.Floors, f => Assert.Equal((f.HomeX, f.HomeY), (f.Move.X, f.Move.Y)));
    }

    [Fact]
    public void EveryMoveFloorBuildsAPathOnEveryStage()
    {
        var res = Res();
        var speeds = Speeds();
        int total = 0;
        foreach (var name in Stages)
        {
            var floors = new BattleMapMoveFloors(new BattleMobFile(res.Read($"stage/{name}.mob")),
                new BattleStageObjects(res.Read($"stage/{name}.bin"), true), speeds, true);
            foreach (var f in floors.Floors)
                if (f.Mode is 0 or 3 or 5)
                    Assert.All(f.Path, p => Assert.True(p.Frames >= -1, name));   // a point at the previous place: 0 frames − 1 (bg_na)
            for (int i = 0; i < 600; i++) floors.Update();
            total += floors.Floors.Count;
        }
        Assert.True(total > 20);
    }

    [Fact]
    public void EveryFloorHasASpriteForEachMotionItsModeUses()
    {
        int total = 0;
        foreach (var name in Stages)
        {
            var res = Res();
            var mob = new BattleMobFile(res.Read($"stage/{name}.mob"));
            if (mob.MoveFloors.Count == 0) continue;
            var floors = new BattleMapMoveFloors(mob, new BattleStageObjects(res.Read($"stage/{name}.bin"), true), Speeds(), true);
            res.Mount($"stage/{name}_floor.aar");
            var sprites = new BattleMapFloorSprites(res, floors);
            for (int i = 0; i < floors.Floors.Count; i++)
            {
                var f = floors.Floors[i];
                int[] used = f.Mode switch { 1 => [0, 1], 4 => [0, 1, 2, 3, 4, 5, 6], _ => [0] };   // FUN_02086178, FUN_02086364
                foreach (int m in used)
                {
                    f.CurrentMotion = f.Motion + m;
                    sprites.Sync();
                    Assert.Equal(f.Motion + m, sprites.Actors[i].MotionId);
                }
                f.CurrentMotion = f.Motion;
                sprites.Sync();
                var top = new Jus.Game.Engine.DsSurface();
                sprites.Actors[i].X = 128; sprites.Actors[i].Y = 96;
                sprites.Actors[i].Draw(top);
                Assert.Contains(top.Pixels.ToArray(), p => p >> 24 != 0);
                total++;
            }
        }
        Assert.Equal(47, total);
    }

    [Fact]
    public void BgCmFloorsVanishAndComeBackWithTheirMotions()
    {
        var res = Res();
        var stage = new BattleStageObjects(res.Read("stage/bg_cm.bin"), true);
        var floors = new BattleMapMoveFloors(new BattleMobFile(res.Read("stage/bg_cm.mob")), stage, Speeds(), true);
        res.Mount("stage/bg_cm_floor.aar");
        var sprites = new BattleMapFloorSprites(res, floors);
        var f = floors.Floors[0];
        Assert.Equal(1, f.Mode);
        var changes = new List<(int Frame, int State, bool Solid)>();
        for (int i = 0; i < 2000 && changes.Count < 3; i++)
        {
            int before = f.State;
            floors.Update();
            sprites.Sync();
            sprites.Step();
            if (f.State != before) changes.Add((i, f.State, (stage.RecordFlags(f.Record) & 4) != 0));
        }
        Assert.Equal([(1, false), (0, true), (1, false)], changes.Select(c => (c.State, c.Solid)));   // FUN_02086178
        Assert.Equal(f.Motion + 1, sprites.Actors[0].MotionId);
    }

    [Fact]
    public void LayerAnimationRecordsFillTheirLayerRecords()
    {
        var res = Res();
        var kinds = new int[6];
        foreach (var name in Stages)
        {
            var bin = res.Read($"stage/{name}.bin");
            var all = BattleLayerAnimRecord.ReadAll(bin);
            int o = BinaryPrimitives.ReadInt32LittleEndian(bin);
            for (int l = 0; l < 3; l++)
            {
                int size = BinaryPrimitives.ReadUInt16LittleEndian(bin.AsSpan(o + 4));
                Assert.Equal(size - 12, all[l].Sum(r => r.Size));
                foreach (var r in all[l]) kinds[r.Kind]++;
                o += size;
            }
        }
        Assert.Equal(new[] { 46, 16, 72, 6, 3, 9 }, kinds);
    }

    [Fact]
    public void ScrollBandsMoveAndParallaxFollowsTheCamera()
    {
        var res = Res();
        var bin = res.Read("stage/bg_bl.bin");                    // layer 2 (index 1): two scroll bands
        var anims = new BattleMapLayerAnims(bin, [null, null, null], skipLayer3Tasks: false);
        var band = anims.Layer(1)[0];
        Assert.Equal(2, band.Record.Kind);
        int x0 = band.Split!.X, y0 = band.Split.Y;
        int dx = band.Record.S16(0xC), dy = band.Record.S16(0xE);
        anims.Update(0, 0);
        Assert.Equal((x0 + dx, y0 + dy), (band.Split.X, band.Split.Y));

        var bb = new BattleMapLayerAnims(res.Read("stage/bg_bb.bin"), [null, null, null], false);
        var px = bb.Layer(1)[0];
        Assert.Equal(3, px.Record.Kind);
        var r = px.Record;
        int layerX = new Ov06StageInfo(res.Read("stage/bg_bb.bin")).Layers[1].X;
        // camera far left of the band: offset ox0; far right: ox1
        bb.Update((0x80 - (layerX + r.S16(4) - 100)) << 12, 0);
        Assert.Equal(r.S16(12) << 12, px.Split!.X);
        bb.Update((0x80 - (layerX + r.S16(8) + 100)) << 12, 0);
        Assert.Equal(r.S16(16) << 12, px.Split.X);
    }

    [Fact]
    public void PaletteKindsAnimateTheLayerPalette()
    {
        var res = Res();
        res.Mount("stage/bg_gt.aar");
        var tex = new DstxBank(res.Read(0x400100, (byte)'@')).Texture;
        var anims = new BattleMapLayerAnims(res.Read("stage/bg_gt.bin"), [tex, null, null], false);
        var a = anims.Layer(0)[0];
        Assert.Equal(0, a.Record.Kind);
        Assert.NotNull(a.Palette);
        ushort before = tex!.Palette555[a.Record.U8(0xA)];
        for (int i = 0; i < 4; i++) anims.Update(0, 0);
        Assert.NotEqual(before, tex.Palette555[a.Record.U8(0xA)]);
    }

    [Fact]
    public void ConveyorPauseOnlySleepsTaskKinds()
    {
        var res = Res();
        var bb = new BattleMapLayerAnims(res.Read("stage/bg_bb.bin"), [null, null, null], false);
        var parallax = bb.Layer(1)[0];
        Assert.Equal(3, parallax.Record.Kind);
        bb.SetPaused(1, 0, true);                                   // FUN_02084CB8 ignores kind 3
        Assert.False(parallax.Paused);
        var bl = new BattleMapLayerAnims(res.Read("stage/bg_bl.bin"), [null, null, null], false);
        var band = bl.Layer(1)[0];
        bl.SetPaused(1, 0, true);                                   // kind 2: the record's task goes to sleep
        int x = band.Split!.X;
        bl.Update(0, 0);
        Assert.Equal(x, band.Split.X);
        bl.SetPaused(1, 0, false);                                  // FUN_02084D0C
        bl.Update(0, 0);
        Assert.NotEqual(x, band.Split.X);
    }
}
