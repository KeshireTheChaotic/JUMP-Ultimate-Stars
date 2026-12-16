using Jus.Game.Assets;

namespace Jus.Game.Tests;

public sealed class AlmtTests
{
    private static AlmtMotionSet Load(int id, params string[] aars)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        foreach (var a in aars) res.Mount(a);
        return new AlmtMotionSet(res.Read(id, (byte)'A'));
    }

    [Fact]
    public void LogoBuildUpIsOneKeyedBoundsIndexTrack()
    {
        var m = Load(0x710000, "title/title.aar", "title/logo_copy.aar").Get(0x710000);
        Assert.Equal(16, m.Length);
        Assert.Equal([(0, 0), (4, 1), (8, 2), (12, 3), (14, 4), (16, 4)], m.Keys);
        Assert.False(m.Loop);
    }

    [Fact]
    public void TopMenuButtonHasConstantTextureIdAndKeyedCells()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("topmenu/topmenu.aar");
        res.Mount("topmenu/top_button00.aar");
        byte[] data = res.Read(0x500000, (byte)'A');
        var set = new AlmtMotionSet(data);
        var m0 = set.Get(0x500000);
        Assert.Equal(0x22, m0.Length);
        Assert.Equal((0, 0), m0.Keys[0]);
        Assert.Equal((4, 1), m0.Keys[1]);
        // the block of motion 0: constant TextureID 0x500000, keyed BoundsIndex without an interpolator id
        int o = BitConverter.ToInt32(data, 0x10);
        var tracks = AlmtMotionSet.Tracks(data, o - 0x20 + BitConverter.ToUInt16(data, o + 8));
        Assert.Equal(2, tracks.Count);
        Assert.Equal((AlmtMotionSet.TextureId, false), (tracks[0].Property, tracks[0].Keyed));
        Assert.Equal(0x500000, BitConverter.ToInt32(data, tracks[0].Offset));
        Assert.Equal((AlmtMotionSet.BoundsIndex, true, 0), (tracks[1].Property, tracks[1].Keyed, tracks[1].Interpolator));
    }

    [Fact]
    public void PressStartMotionCarriesTheLoopFlag()
        => Assert.True(Load(0x700000, "title/title.aar", "title/start.aar").Get(0x700000).Loop);
}
