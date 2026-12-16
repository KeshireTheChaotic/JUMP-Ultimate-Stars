using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The top display's colour effects (FUN_0206E468 / FUN_0214E374, <see cref="BattleDisplay"/>) and the character
/// colour work (FUN_0215D6A0 / FUN_0215F0FC, <see cref="BattleCharaColour"/>).</summary>
public sealed class BattleDisplayColourTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);

    [Fact]
    public void TheBrightnessBlendDarkensTheWholeScreen()
    {
        var d = new BattleDisplay();
        var s = new FakeScreen();
        s.Clear(0xFFFFFFFF);
        d.SetBrightnessBlend(0x3F, -16);                         // tutorial fade-out end (kind 7, level −16)
        Assert.Equal(2, d.Mode);
        d.Apply(s);
        Assert.Equal(0xFF000000u, s.Pixels[0]);
        s.Clear(0xFF808080);
        d.SetBrightnessBlend(0x3F, 0);                           // level 0 → mode 0 (BLDCNT = 0)
        Assert.Equal(0, d.Mode);
        d.Apply(s);
        Assert.Equal(0xFF808080u, s.Pixels[0]);
        d.SetBrightnessBlend(0x01, 8);                           // BG0 only: not applied natively
        Assert.Equal(1, d.UnappliedMasks);
        d.Apply(s);
        Assert.Equal(0xFF808080u, s.Pixels[0]);
    }

    private static DsigImage CharaTexture()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/bb_b_01.aar");
        res.Mount("chr/bb_b_01c.aar");
        return new DstxBank(res.Read(0x084100, (byte)'@'), t => res.Read(t, (byte)'B')).Texture;
    }

    private static ushort[] Flash()
    {
        var b = Tables.Value.ReadRange(BattleCharaColour.FlashPaletteAddress, 0x40);
        return [.. Enumerable.Range(0, 0x20).Select(i => BitConverter.ToUInt16(b, 2 * i))];
    }

    [Fact]
    public void FlashCodesReplaceTheFirstPalettesAndTheClearRestoresThem()
    {
        var tex = CharaTexture();
        var original = tex.Palette555.ToArray();
        var c = new BattleCharaColour(tex, Flash());
        c.Update(100, 100);                                       // mode 0, saturation 100: the originals
        Assert.Equal(original, tex.Palette555);
        c.Set(0x10);                                              // auto-guard: palette 0 of 0x020923C4 (white)
        Assert.Equal(1, c.Mode);
        c.Update(100, 100);
        Assert.All(tex.Palette555.Take(16), x => Assert.Equal(0x7FFF, x));
        Assert.Equal(0xFFFFFFFFu, tex.Palette[1]);
        c.Set(0x11);                                              // guard nearly crushed: red
        c.Update(100, 100);
        Assert.Equal(0x001F, tex.Palette555[5]);
        c.Clear();
        c.Update(100, 100);                                       // +0x54 = −1 forces the HSV apply
        Assert.Equal(original.Skip(1).Take(3), tex.Palette555.Skip(1).Take(3));
    }

    [Fact]
    public void LowHpLowersTheSaturation()
    {
        var tex = CharaTexture();
        var original = tex.Palette555.ToArray();
        var c = new BattleCharaColour(tex, Flash());
        c.Update(0x1000, 0x900);                                  // above half: 100
        Assert.Equal(100, c.Saturation);
        c.Update(0x1000, 0x400);                                  // 0x400·100 / 0x800 = 50
        Assert.Equal(50, c.Saturation);
        Assert.NotEqual(original, tex.Palette555);
        c.Update(0x1000, 0);                                      // grey
        Assert.Equal(0, c.Saturation);
        int r = tex.Palette555[1] & 0x1F, g = tex.Palette555[1] >> 5 & 0x1F, b = tex.Palette555[1] >> 10 & 0x1F;
        Assert.True(r == g && g == b);
    }

    [Fact]
    public void TheCoolTransformMatchesFun0206D92C()
    {
        // r 10, g 20, b 4: max 20, min 4 → B = 26, R = G = 26 − ((26 − 10) >> 2) = 22
        ushort c = (ushort)(10 | 20 << 5 | 4 << 10);
        Assert.Equal((ushort)(22 | 22 << 5 | 26 << 10), BattleCharaColour.Cool(c));
    }

    [Fact]
    public void HitStopBrightensTheTopScreenUntilItEnds()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/001.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var arm9 = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary;
        var s = new BattleScene(game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(arm9));
        for (int n = 0; n < 2000 && s.Flow!.Current != BattleFlow.State.Main; n++) s.Update();
        Assert.Equal(BattleFlow.State.Main, s.Flow!.Current);
        s.Flow.StartHitStop(3, 0);                                // FUN_0214E22C: top display +0x8F8 = 6
        Assert.Equal(6, p.TopScreen.Brightness);
        for (int n = 0; n < 6; n++) s.Update();
        Assert.Equal(0, p.TopScreen.Brightness);                  // FUN_0214E374(top, 0) on the last hit-stop frame
    }
}
