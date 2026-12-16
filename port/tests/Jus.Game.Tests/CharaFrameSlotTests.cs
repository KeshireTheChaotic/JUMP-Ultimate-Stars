using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>FFL4 character frames (0x0203F5C8): each part's OAM tile is r11 &gt;&gt; 6 with r11 advancing by the part's bytes
/// rounded up to 0x40, so the parts sit on 64-byte slots of the frame uploaded by FUN_0203F440
/// (<see cref="CharaFrameSlots"/>, used by both sprite drawers).</summary>
public sealed class CharaFrameSlotTests
{
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    private static DstxBank LuffyBank()
    {
        var g = new JusGame(new FakePlatform(), new TestExternals());
        var s = new BattleScene(g, new BattleSetup(0, 2, 0, 0, 0, [BattleTests.CpuDeckStatic("deck/jadv/003.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin")]),
            new Ov06Arm9StageTable(Arm9.Value));
        Assert.Equal("chr/op_b_01.aar", s.Fighters[0]!.Archive);
        return s.Fighters[0]!.Sprite.Bank;
    }

    /// <summary>Every frame of op_b_01 ends exactly where its last part's 64-byte slot ends.</summary>
    [Fact]
    public void FramePartsFillSixtyFourByteSlots()
    {
        var bank = LuffyBank();
        Assert.True(bank.Texture.IsFrames);
        int frames = 0;
        foreach (var cell in bank.Cells)
        {
            if (cell.Length == 0) continue;
            var offsets = CharaFrameSlots.TileOffsets(cell);
            var (w, h) = DstxBank.Sizes[cell[^1].Size & 0xF];
            int end = offsets[^1] * 0x20 + ((w * h / 2 + 0x3F) & ~0x3F);
            Assert.Equal(bank.Texture.Frame(cell[0].Tile).Length, end);
            frames++;
        }
        Assert.True(frames > 100);
    }

    /// <summary>Cell 110 (the up punch): the part after the 8x8 part starts 64 bytes later, not 32.</summary>
    [Fact]
    public void ThePartAfterAnEightByEightPartUsesTheNextSlot()
    {
        var parts = LuffyBank().Cells[110];
        Assert.Equal([7, 2, 0, 6], parts.Take(4).Select(p => p.Size & 0xF));
        var offsets = CharaFrameSlots.TileOffsets(parts);
        Assert.Equal(0x20 + 0x10, offsets[2]);                 // 64x32 = 0x20 tiles, 32x32 = 0x10 tiles
        Assert.Equal(offsets[2] + 2, offsets[3]);               // the 8x8 part owns two tiles
    }
}
