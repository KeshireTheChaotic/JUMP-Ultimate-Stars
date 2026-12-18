using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Tests;

/// <summary>The facing swap FUN_0207506C (CharaData +0x8E, table word bit 0): flipped, the drawn cell is the cell plus
/// half the bank's cell count (drawable +0x4C, read by the OBJ writer 0x0203F5C8).</summary>
public sealed class BattleFacingSwapTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.Parse(RomAssetsForTests.Instance.Read("jus/arm9tables.json")));

    [Fact]
    public void OnlyTheFourBattleCharactersHaveTheBit()
    {
        var names = Tables.Value.BattleCharaNames!;
        int[] swap = [.. Enumerable.Range(0, names.Length).Where(i => (names[i].Base & 1) != 0)];
        Assert.Equal([14, 23, 36, 45], swap);
    }

    [Fact]
    public void FlippingASwapCharacterOffsetsTheCellByHalfTheBank()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        var (name, raw) = Tables.Value.BattleCharaNames![14];
        int bas = (int)(raw & 0xFFFF00);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/" + name + ".aar");
        res.Mount("chr/" + name + "c.aar");
        var bank = new DstxBank(res.Read(bas, (byte)'@'), t => res.Read(t, (byte)'B'));
        var sprite = new Ov06CharaSprite(bank, new AlmtMotionSet(res.Read(bas, (byte)'A')), bas);
        sprite.SetFacing(true, swap: true);
        Assert.Equal(bank.Cells.Count >> 1, sprite.CellOffset);
        Assert.True(sprite.Flipped);
        sprite.SetFacing(false, swap: true);
        Assert.Equal(0, sprite.CellOffset);
        sprite.SetFacing(true, swap: false);                                   // no +0x8E: +0x4C untouched
        Assert.Equal(0, sprite.CellOffset);
    }
}
