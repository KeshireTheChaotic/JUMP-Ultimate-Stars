using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Tests;

public sealed class FormatTests
{
    [Fact]
    public void KomaCardIsATypeFourBlockOfSixBySixTiles()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("koma/koma.aar");
        var bank = new DstxBank(res.Read("koma/bb_00.dtx"));
        Assert.Equal(4, bank.Type);
        Assert.Equal([new DstxBlock(1, 6, 6)], bank.Blocks);
        // FUN_02043C7C: each row = a 32x8 part and a 16x8 part, tiles running on (1, 5, 7, 11, …)
        var parts = Assert.Single(bank.Cells);
        Assert.Equal(12, parts.Length);
        Assert.Equal(new SpritePart(1, 0, 0, 5, 0), parts[0]);
        Assert.Equal(new SpritePart(5, 32, 0, 4, 0), parts[1]);
        Assert.Equal(new SpritePart(7, 0, 8, 5, 0), parts[2]);
        Assert.Equal(new SpritePart(31 + 4, 32, 40, 4, 0), parts[11]);
        // a BG-style entry: palette 3, v-flip, tile 0x25, 3 tiles wide
        Assert.Equal([new SpritePart(0x25, 0, 0, 0x24, 3), new SpritePart(0x27, 16, 0, 0x20, 3)], DstxBank.BlockParts(0x3825, 3, 1));
        Assert.Equal((8, 296, 0x10), (bank.Texture.Width, bank.Texture.Height, bank.Texture.Format));   // a strip of 37 tiles
    }

    [Fact]
    public void TypeFiveAndSixBlocksTakeTheirTilesFromAMap()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("deckmake/deckmake.aar");
        // type 5: one byte per tile. Block 0 is 3x3 with tiles 25, 1, 2 / 32, 33, 34 / 64, 65, 66
        var list01 = new DstxBank(res.Read("deckmake/list01.dtx"));
        Assert.Equal((5, 20), (list01.Type, list01.Blocks.Count));
        Assert.Equal([25, 1, 2, 32, 33, 34, 64, 65, 66], list01.Cells[0].Select(p => p.Tile));
        Assert.Equal((16, 8), (list01.Cells[0][5].X, list01.Cells[0][5].Y));
        // type 6: a u16 BG-style entry per tile (tile, flips, palette). Block 0 is 8x20 = 160 tiles, palette 1
        var list02 = new DstxBank(res.Read("deckmake/list02.dtx"));
        Assert.Equal((6, 13), (list02.Type, list02.Blocks.Count));
        Assert.Equal(new DstxBlock(0, 8, 20), list02.Blocks[0]);
        Assert.Equal(160, list02.Cells[0].Length);
        Assert.Equal(new SpritePart(64, 0, 0, 0, 1), list02.Cells[0][0]);
    }

    [Fact]
    public void Version2BanksAre3DSpritesAndType0x83ReferencesItsTexture()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/bb_b_01.aar");
        // embedded LZ77 texture; parts read as 2bpp (flag 0x40) on a 32-column 8 px grid
        var fx = new DstxBank(res.Read(0x084141, (byte)'@'));
        Assert.Equal((2, 3, 5), (fx.Version, fx.Type, fx.Cells.Count));
        Assert.All(fx.Cells.SelectMany(c => c), p => Assert.True((p.Size & 0x40) != 0));
        Assert.Equal((7, 13), (fx.Cells[0][0].Tile & 31, fx.Cells[0][0].Tile >> 5));   // S 56, T 104 in the 64x112 atlas
        // type 0x83: the trailing u32 names the texture resource
        var hud = new DstxBank(res.Read(0x084140, (byte)'@'), id => res.Read(id, (byte)'B'));
        Assert.Equal((0x83, 0x084140, 0x20, 72), (hud.Type, hud.TextureId, hud.Texture.Format, hud.Cells.Count));
        res.Mount("title/title.aar");
        res.Mount("title/logo_copy.aar");
        var anyMotions = new AlmtMotionSet(res.Read(0x710000, (byte)'A'));
        var screen = new FakeScreen();
        screen.Clear(0xFF000000);
        new Jus.Game.Engine.SpriteActor(fx, anyMotions, 0x710000) { X = 60, Y = 120, FixedCell = 0 }.Draw(screen);
        Assert.True(screen.Pixels.ToArray().Count(p => p != 0xFF000000) > 200);
    }

    [Fact]
    public void BattleCharacterUsesStreamedFfl4Frames()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/bb_b_01.aar");
        res.Mount("chr/bb_b_01c.aar");                     // CharaData loads chr/<name>c.aar for the texture
        var bank = new DstxBank(res.Read(0x084100, (byte)'@'), id => res.Read(id, (byte)'B'));
        Assert.Equal((0x83, 0x084100, 0x40), (bank.Type, bank.TextureId, bank.Texture.Format));
        Assert.Equal((150, 8, 150), (bank.Texture.FrameCount, bank.Texture.PaletteCount, bank.Cells.Count));
        // cell i shows frame i; its parts' 4bpp tiles fill the decompressed frame one after another
        var frame = bank.Texture.Frame(0);
        int tiles = bank.Cells[0].Sum(p => DstxBank.Sizes[p.Size & 0xF].W * DstxBank.Sizes[p.Size & 0xF].H / 64);
        Assert.Equal(tiles * 32, frame.Length);
        res.Mount("title/title.aar");
        res.Mount("title/logo_copy.aar");
        var screen = new FakeScreen();
        screen.Clear(0xFF000000);
        new Jus.Game.Engine.SpriteActor(bank, new AlmtMotionSet(res.Read(0x710000, (byte)'A')), 0x710000) { X = 128, Y = 120, FixedCell = 0 }.Draw(screen);
        Assert.True(screen.Pixels.ToArray().Count(p => p != 0xFF000000) > 1000);
    }

    [Fact]
    public void CharacterMotionsHaveSeveralTargetsAndAnAlodTree()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/bb_b_01.aar");
        var m = new AlmtMotionSet(res.Read(0x084100, (byte)'A'));
        Assert.Equal(["SP01", "GN01", "GN02", "GN03"], m.TargetClasses);
        Assert.Equal(48, m.Motions.Count);
        var idle = m.Get(0x084100);
        Assert.True(idle.Loop);
        Assert.Equal([(0, 0), (7, 1), (14, 2), (21, 3), (28, 2), (35, 1), (42, 1)], idle.Keys);
        var tree = new AlodFile(res.Read(0x084100, (byte)'C'));
        Assert.Equal(new AlodNode("SP01", "SP  ", null), tree.Nodes[0]);
        Assert.All(tree.Nodes.Skip(1), n => Assert.Equal(("GN  ", "SP01"), (n.Type, n.Parent)));
    }

    [Fact]
    public void Format0x50IsLz77CompressedLinear4bpp()
    {
        // the first type 3 bank in chr/ChrArc.aar whose embedded texture is format 0x50
        byte[]? tex = null;
        void Visit(byte[] d, int depth)
        {
            if (tex is not null || d.Length < 12 || depth > 4) return;
            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(d);
            if (magic == 0x52414C41)
            {
                var a = new AlarArchive(d);
                foreach (var e in a.Entries) Visit(a.Read(e), depth + 1);
            }
            else if (magic == 0x58545344 && d[5] == 3)
            {
                int t = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(8));
                if (d[t + 5] == 0x50) tex = d.AsSpan(t).ToArray();
            }
        }
        Visit(Dscp.Unpack(RomAssetsForTests.Instance.Read("chr/ChrArc.aar")), 0);
        var img = new DsigImage(tex!);
        Assert.True(img.IsLinear);
        Assert.Equal(img.Width * img.Height / 2, img.Tiles.Length);   // the LZ77 size field is exactly the 4bpp bitmap
    }
}
