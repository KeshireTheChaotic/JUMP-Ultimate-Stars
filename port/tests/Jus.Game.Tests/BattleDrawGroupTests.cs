using Jus.Game.Scenes.Ov06;
using Xunit;

namespace Jus.Game.Tests;

/// <summary>The draw walk 0x02031EAC's group test with FUN_0214E284's mask (battle +0x14C &amp; +0x150) | 0x800.</summary>
public sealed class BattleDrawGroupTests
{
    [Fact]
    public void TheBattleMaskDrawsEveryPlayerAndTheHud()
    {
        for (int p = 0; p < 4; p++) Assert.True(BattleScene.DrawGroupVisible(0x1FFF, 0x1FFF, 1u << p));
        Assert.True(BattleScene.DrawGroupVisible(0x1FFF, 0x1FFF, 0x100));        // effects
        Assert.True(BattleScene.DrawGroupVisible(0x1FFF, 0x1FFF, null));         // not traced
    }

    [Fact]
    public void Status11HidesThePlayerFromTheOthers()
    {
        uint m14C = 0x1FFF & ~(1u << 2);                                            // FUN_0214E2D8(1 << 2)
        Assert.False(BattleScene.DrawGroupVisible(m14C, 0x1FFF, 1u << 2));
        Assert.True(BattleScene.DrawGroupVisible(m14C, 0x1FFF, 1u << 1));
    }

    [Fact]
    public void Status1CShowsOnlyTheLocalPlayerAndGroup800()
    {
        uint m150 = 1u << 0;                                                        // FUN_0214E2F4(1 << local)
        Assert.True(BattleScene.DrawGroupVisible(0x1FFF, m150, 1u << 0));
        Assert.False(BattleScene.DrawGroupVisible(0x1FFF, m150, 1u << 1));
        Assert.False(BattleScene.DrawGroupVisible(0x1FFF, m150, 0x100));          // effects hidden
        Assert.True(BattleScene.DrawGroupVisible(0x1FFF, m150, 0x800));           // the +0xB0 picture
    }
}
