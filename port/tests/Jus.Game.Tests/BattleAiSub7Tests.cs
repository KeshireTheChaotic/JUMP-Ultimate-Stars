using Jus.Game.Scenes.Ov11;

namespace Jus.Game.Tests;

/// <summary>CPU state 7 sub-state 3 (0x02180D9C) on the stack logged in melonDS (BattleAiActions.Sub7Switch).</summary>
public sealed class BattleAiSub7Tests
{
    private static readonly short[] StatusScores = [0, 24, 32, 64, 72, 80, 96, 128];   // 0x0218161C, ids 0..0x22

    [Theory]
    [InlineData(0x0220C3E8u)]   // JUS.nds battle (13 hits)
    [InlineData(0x0220C288u)]   // out.nds J Arena battle, player 1 (slot-1 hit; same in 5 re-battles from slot 2)
    [InlineData(0x0220C248u)]   // the same battles, player 0
    public void BothLoggedStacksPickCandidateTwoForEveryInput(uint taskR4)
    {
        for (int p = 0; p < 4; p++)
        foreach (int hp in new[] { 0, 1, 128, 255, 256 })
        foreach (short st in StatusScores)
        for (int d36 = 0; d36 < 256; d36 += 15)
        for (int d37 = 0; d37 < 256; d37 += 15)
            Assert.Equal(2, BattleAiActions.Sub7Index(taskR4, p, hp, (byte)d36, (byte)d37, st));
    }

    [Fact]
    public void ThePortUsesALoggedValue() => Assert.Equal(0x0220C3E8u, BattleAiActions.StackTaskR4);

    [Fact]
    public void AnObjectWhoseLowHalfOutscoresTheWorkWouldPickCandidateZero()
        => Assert.Equal(0, BattleAiActions.Sub7Index(0x02207000, 1, 256, 0, 0, 0));      // the dependency the logs rule out
}
