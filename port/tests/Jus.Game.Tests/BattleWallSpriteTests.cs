using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>The wall sprites FUN_02167E10 on BG1 (BattleMapWallSprites.cs, jus_TagSPDB::vfunc_07 0x02040250).</summary>
public sealed class BattleWallSpriteTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);

    private sealed record Stage(string Name, BattleStageCollision Col, BattleMapWalls Walls, DstxBank Bank, byte[] BankBytes,
        AltmMap Map, Ov06StageInfo Info, BattleMapWallSprites Sprites);

    private static Stage Load(string name)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("stage/stage.aar");
        res.Mount($"stage/{name}.aar");
        var bin = res.Read($"stage/{name}.bin");
        var info = new Ov06StageInfo(bin);
        var objs = new BattleStageObjects(bin, true);
        var col = new BattleStageCollision(objs.Bin, Tables.Value.BattleCollision!);
        var walls = new BattleMapWalls(col, new Mt19937(1), 64);
        col.Walls = walls;
        var bytes = res.Read(0x400100, (byte)'@');
        var bank = new DstxBank(bytes);
        var map = Ov06PackedMap.Load(res.Read(0x400000, (byte)'F'));
        var sprites = new BattleMapWallSprites(walls, col, bank, map, info.Layers[0].X, info.Layers[0].Y);
        return new Stage(name, col, walls, bank, bytes, map, info, sprites);
    }

    private static IEnumerable<string> WallStages()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        var arc = res.Mount("stage/stage.aar");
        foreach (var e in arc.Entries)
        {
            if (!e.Name.EndsWith(".bin")) continue;
            var bin = arc.Read(e);
            if (bin.Length < 8) continue;
            int info = BinaryPrimitives.ReadInt32LittleEndian(bin.AsSpan(4));
            if (info <= 0 || info + 0x30 > bin.Length || bin[info + 0x2C] == 0) continue;
            yield return e.Name["stage/".Length..^4];
        }
    }

    [Fact]
    public void EveryStageWallSitsOnItsBg1MapGrid()
    {
        var names = WallStages().ToList();
        Assert.True(names.Count >= 30, $"{names.Count} stages with walls");
        foreach (var name in names)
        {
            var s = Load(name);
            Assert.Equal(1, s.Info.Layers[0].Mode);                                   // text BG: writer FUN_02040B3C
            Assert.Equal(6, s.Bank.Type);                                             // per-cell u16 map (+0x64 = 2)
            int count = BinaryPrimitives.ReadUInt16LittleEndian(s.BankBytes.AsSpan(6));
            for (int c = 0; c < count; c++)
            {
                Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(s.BankBytes.AsSpan(0xA + 4 * c)) & ~0x3FF);   // the block's first u16
                Assert.NotNull(s.Bank.BlockData(c));
            }
            foreach (var sp in s.Sprites.Sprites)
            {
                Assert.True(sp.X % 8 == 0 && sp.Y % 8 == 0, $"{name} wall {sp.Wall} piece {sp.Piece} at ({sp.X}, {sp.Y})");
                var b = s.Bank.Blocks[s.Sprites.Cell(sp)];
                Assert.True(sp.X >= 0 && sp.Y >= 0 && sp.X / 8 + b.Width <= s.Map.Width && sp.Y / 8 + b.Height <= s.Map.Height, $"{name} {sp.Wall}/{sp.Piece}");
            }
            // nothing is shown at creation (FUN_02167E10: vfunc 0xD8(0)): the map stays the stage map
            var before = (ushort[])s.Map.Entries.Clone();
            s.Sprites.Sync();
            Assert.Equal(before, s.Map.Entries);
        }
    }

    private static ushort[] Rect(AltmMap map, int x, int y, int w, int h)
    {
        var r = new ushort[w * h];
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++) r[j * w + i] = map.Entries[(y / 8 + j) * map.Width + x / 8 + i];
        return r;
    }

    [Fact]
    public void DamageAndBreakWriteTheWallBlocksIntoBg1()
    {
        var s = Load("bg_cm");
        var stageMap = (ushort[])s.Map.Entries.Clone();
        var w = s.Walls.Walls[0];
        var wall = s.Sprites.Sprites.First(p => p.Wall == 0 && p.Piece == 0);
        Assert.Equal(BattleMapWallSprites.WallDrawPrio, wall.DrawPrio);
        Span<int> box = stackalloc int[4];
        s.Col.RecordBox(w.Record, box);
        Assert.Equal(((box[0] >> 8) - s.Info.Layers[0].X, (box[1] >> 8) - s.Info.Layers[0].Y), (wall.X, wall.Y));
        int x0 = box[0] + 0x100, y0 = box[1] + 0x100, x1 = box[0] + box[2] - 0x100, y1 = box[1] + box[3] - 0x100;

        s.Walls.Hit(x0, y0, x1, y1, w.MaxHp - w.Threshold[0]);                    // state 1: cell +0x2F
        Assert.Equal(1, w.State);
        s.Sprites.Sync();
        var blk = s.Bank.Blocks[w.Image];
        Assert.Equal((8, 8), (blk.Width, blk.Height));
        Assert.Equal(s.Bank.BlockData(w.Image), Rect(s.Map, wall.X, wall.Y, 8, 8));   // FUN_02040B3C: first (0) + data

        s.Walls.Hit(x0, y0, x1, y1, 0x7FFF);                                     // broken: cell +0x30
        Assert.Equal(3, w.State);
        s.Sprites.Sync();
        // FUN_02167A20 showed the bottom piece (+0x38, the record below is a floor): it is in front of the wall's last row
        var bottom = s.Sprites.Sprites.Single(p => p.Wall == 0 && p.Piece == 2);
        Assert.True(bottom.Shown);
        Assert.Equal(s.Bank.BlockData(w.BrokenImage)!.Take(56), Rect(s.Map, wall.X, wall.Y, 8, 7));
        var pb = s.Bank.Blocks[s.Sprites.Cell(bottom)];
        Assert.Equal(s.Bank.BlockData(s.Sprites.Cell(bottom)), Rect(s.Map, bottom.X, bottom.Y, pb.Width, pb.Height));
        // outside the shown blocks the stage map is untouched
        var changed = new HashSet<int>();
        foreach (var sp in s.Sprites.Sprites.Where(p => p.Shown))
        {
            var b = s.Bank.Blocks[s.Sprites.Cell(sp)];
            for (int j = 0; j < b.Height; j++)
                for (int i = 0; i < b.Width; i++) changed.Add((sp.Y / 8 + j) * s.Map.Width + sp.X / 8 + i);
        }
        for (int i = 0; i < stageMap.Length; i++)
            if (!changed.Contains(i)) Assert.Equal(stageMap[i], s.Map.Entries[i]);

        // hiding the sprite removes its region (jus_TagSPDB::vfunc_05 → FUN_0203D764): the stage map comes back
        foreach (var o in s.Walls.Walls) Array.Clear(o.Shown);
        s.Sprites.Sync();
        Assert.Equal(stageMap, s.Map.Entries);
    }

    [Fact]
    public void APieceIsInFrontOfAWall()
    {
        var s = Load("bg_cm");
        // a wall whose top piece lies over the wall above it
        var top = s.Sprites.Sprites.First(p => p.Piece == 1 && s.Sprites.Sprites.Any(q => q.Piece == 0 && q.X == p.X && q.Y == p.Y - 0x30));
        var above = s.Sprites.Sprites.First(q => q.Piece == 0 && q.X == top.X && q.Y == top.Y - 0x30);
        Assert.Equal(BattleMapWallSprites.PieceDrawPrio, top.DrawPrio);
        s.Walls.Walls[top.Wall].Shown[1] = true;                                  // shown first …
        s.Sprites.Sync();
        s.Walls.Walls[above.Wall].Shown[0] = true;                                // … the wall later: still behind (DrawPrio 0x32 > 0x2D)
        s.Sprites.Sync();
        var piece = s.Bank.Blocks[s.Sprites.Cell(top)];
        Assert.Equal(s.Bank.BlockData(s.Sprites.Cell(top)), Rect(s.Map, top.X, top.Y, piece.Width, piece.Height));
        // the rest of the wall above shows its block
        var wallData = s.Bank.BlockData(s.Sprites.Cell(above))!;
        var rows = Rect(s.Map, above.X, above.Y, 8, 6);
        Assert.Equal(wallData.Take(48), rows);
    }
}
