using Jus.Game;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Tests;

public sealed class ResultTests
{
    private static int Run(FakePlatform p, ResultScene scene, Func<int, PadButtons>? f = null, int limit = 230, int touchAt = 0)
    {
        var state = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            state = InputState.Next(state, f?.Invoke(n) ?? 0, n == touchAt, 230, 185);
            p.Input = state;
            scene.Update();
            if (scene.Finished) return n;
        }
        return -1;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SinglePlayerTimelineEnablesTheNextButtonThenAOrATouchExits(bool touch)
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var scene = new ResultScene(game, 0);
        Assert.Equal(0x30, scene.Music);                               // stage work +0x0A[battle +8] == 0
        // the OS-tick waits (0x021660FC / 0x02166140) hold the scene while the clock stands still
        Assert.Equal(-1, Run(p, scene, f => PadButtons.A, limit: 100));
        Assert.False(scene.BadgeRevealed);
        p.Clock += ResultScene.RankDelay + TimeSpan.FromMilliseconds(1);
        Run(p, scene, limit: 1);
        p.Clock += ResultScene.TweenDelay;
        Run(p, scene, limit: 16);                                       // 0x02166250: 14 frames, then badges
        Assert.True(scene.BadgeRevealed);
        Assert.Equal(-1, Run(p, scene, f => f % 2 == 0 ? PadButtons.A : 0, limit: 170));
        Assert.False(scene.NextEnabled);                                // 0x021663B0 counts 180 frames
        Run(p, scene, limit: 20);
        Assert.True(scene.NextEnabled);
        Assert.True(Run(p, scene, f => f == 2 && !touch ? PadButtons.A : 0, limit: 40, touchAt: touch ? 2 : 0) > 2);
        Assert.Contains((0x78, 0), p.SoundLog.Effects);
        Assert.Equal(0, game.Globals.Director.ExitCode);               // +0x95
    }

    [Fact]
    public void Scene45GoesOnAsAHostWithoutASession()
    {
        // jus_Scene45_Create 0x0207037C passes 4; FUN_020876F8 is 1 without a session, so 0x02167644 starts 0x02166558
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var scene = new ResultScene(game, 4);
        Assert.Equal(4, scene.Mode);
        p.Clock += ResultScene.TweenDelay + TimeSpan.FromSeconds(1);
        Assert.Equal(-1, Run(p, scene, limit: 230));
        Assert.True(scene.NextEnabled);
        Assert.InRange(Run(p, scene, n => n == 2 ? PadButtons.A : 0, limit: 60), 3, 60);
        Assert.Equal(0, game.Globals.Director.ExitCode);
    }

    [Fact]
    public void RankOrderScoresPlatesAndCharacterMotionsFollowStageWork()
    {
        // ResultRank_Create 0x02168548 (insertion sort on stage work +0x0A[p], score digits from +0x16 + 2p) and the
        // Result timeline 0x02166140 / 0x02166284 (character motions +0x19 / +0x1A, node +0x4C "Disp" after 4 frames)
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var b = game.Globals.Battle.Raw;
        BitConverter.TryWriteBytes(b.AsSpan(0), 3);                     // DAT_020AFE90: 3 players
        BitConverter.TryWriteBytes(b.AsSpan(8), 0);                     // local player 0
        game.Globals.Stage.Reset();
        var st = game.Globals.Stage.Raw;
        st[0x0A] = 1; st[0x0B] = 0; st[0x0C] = 1;                       // ranks (0 = first); tie 0/2 → player 0 first
        st[0x12] = 0; st[0x13] = 1; st[0x14] = 2;
        BitConverter.TryWriteBytes(st.AsSpan(0x16), (short)7);
        BitConverter.TryWriteBytes(st.AsSpan(0x18), (short)-3);
        BitConverter.TryWriteBytes(st.AsSpan(0x1A), (short)105);
        var scene = new ResultScene(game, 0);
        Assert.Equal(0x31, scene.Music);                                // player 0's flag is 1
        Assert.Equal(new[] { 1, 0, 2, 4, 4 }, scene.Rank.Order);
        var row0 = scene.Rank.Score[0];                                 // player 1: −3
        Assert.Equal(new[] { false, false, true }, row0.Select(d => d.Visible));
        Assert.Equal(0x810013, row0[2].MotionId);
        var row2 = scene.Rank.Score[2];                                 // player 2: 105
        Assert.Equal(new[] { 0x810011, 0x810010, 0x810015 }, row2.Select(d => d.MotionId));
        Assert.True(row2.All(d => d.Visible));
        Assert.Empty(scene.Rank.Score[3]);                              // no fourth player: 0x81000A

        Run(p, scene, limit: 20);
        Assert.False(scene.PlatesShown);
        Assert.Equal(unchecked((int)0xFFF00000), scene.LeftNode.X);
        p.Clock += ResultScene.TweenDelay + TimeSpan.FromMilliseconds(1);
        Run(p, scene, limit: 8);
        Assert.Equal(0, scene.LeftNode.X);                              // 6-frame 'LI' slide
        Assert.Equal(0, scene.RightNode.X);
        Run(p, scene, limit: 9);                                         // 0x02166250: 14 frames
        Assert.True(scene.BadgeRevealed);
        Assert.Equal(new[] { 0x1A, 0x19, 0x1A }, scene.CharaMotions.Select(m => m & 0xFF));
        var effect = Assert.Single(scene.CharaEffects);                  // the winner's: motion 0x5C219 has 0x5C23E at frame 0
        Assert.Equal(0x5C23Eu, effect.Id);
        Assert.True(effect.Visible);
        Assert.False(scene.PlatesShown);
        Run(p, scene, limit: 4);
        Assert.True(scene.PlatesShown);
        CommuFriendPagesTests.Snapshot(p, "rs1");
    }
}
