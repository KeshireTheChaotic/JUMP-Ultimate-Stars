using Jus.Game.Scenes.Ov04;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>J Quiz flow as read from ov04 (round selection with the game RNG, answer keys, waits, pause).</summary>
public sealed class JQuizFlowTests
{
    private static (JusGame Game, FakePlatform Platform) MakeGame()
    {
        var platform = new FakePlatform();
        return (new JusGame(platform, new TestExternals()), platform);
    }

    private static void Frames(JQuizScene s, int n) { for (int i = 0; i < n; i++) s.Update(); }

    private static void Press(JQuizScene s, FakePlatform p, PadButtons b)
    {
        p.Input = new InputState(b, b, 0, false, false, 0, 0);
        s.Update();
        p.Input = default;
    }

    private static void UntilAnswers(JQuizScene s, int limit = 400)
    {
        for (int i = 0; i < limit && !s.AnswersEnabled; i++) s.Update();
        Assert.True(s.AnswersEnabled);
    }

    [Fact]
    public void TablesComeFromTheOverlayData()
    {
        var t = JQuizTables.Load(RomAssetsForTests.Instance);
        Assert.Equal([10, 30, 50], t.QuestionCounts);
        Assert.Equal(10, t.StoryCategories.Length);
    }

    [Fact]
    public void ListRandomMixPicksDistinctSlotsWithTheGameRng()
    {
        var a = JQuizRandom.ListRandomMix(new Mt19937(5), 4, [0, 1, 2, 3], 4);
        Assert.Equal(4, a.Distinct().Count());
        // the same draws by hand: r = next mod (4 − i), r-th unused slot
        var rng = new Mt19937(5);
        var left = new List<short> { 0, 1, 2, 3 };
        var expect = new short[4];
        for (int i = 0; i < 4; i++) { int r = (int)(rng.Next() % (uint)(4 - i)); expect[i] = left[r]; left.RemoveAt(r); }
        Assert.Equal(expect, a);
    }

    [Fact]
    public void StoryRoundUsesDifficultyZeroRecordsOfTheTableCategories()
    {
        var data = JQuizData.Load(RomAssetsForTests.Instance);
        var t = JQuizTables.Load(RomAssetsForTests.Instance);
        var round = JQuizRandom.StoryRound(new Mt19937(77), data, t.StoryCategories);
        Assert.Equal(10, round.Length);
        Assert.Equal(10, round.Distinct().Count());
        Assert.All(round, i => Assert.Equal(0, data.Questions[i].Difficulty));
        var allowed = t.StoryCategories.Select(c => (byte)c).Append((byte)0xFF).Append((byte)0x17).ToHashSet();
        Assert.All(round, i => Assert.Contains(data.Questions[i].Category, allowed));
    }

    [Fact]
    public void StoryAnswersWaitForTheQuestionDisplayAndUseXyab()
    {
        var (game, p) = MakeGame();
        var s = new JQuizScene(game, SceneId.JQuiz18, randomSeed: 3);
        Frames(s, 20);
        Assert.False(s.AnswersEnabled);                            // fade + question number + plate
        UntilAnswers(s);
        int slot = Array.IndexOf(s.AnswerPermutation, 0);
        var key = new[] { PadButtons.X, PadButtons.Y, PadButtons.A, PadButtons.B }[slot];
        Press(s, p, key);
        Assert.Contains((0x78, 0xB), p.SoundLog.Effects);
        Frames(s, 28);
        Assert.Equal(0, s.CorrectAnswers);                         // 30-frame hold (FUN_02159900(0x1E))
        Frames(s, 2);
        Assert.Equal(1, s.CorrectAnswers);
        Assert.Contains((0x7C, 2), p.SoundLog.Effects);
    }

    [Fact]
    public void StoryLastQuestionAlwaysCountsAndStartDoesNotPause()
    {
        var (game, p) = MakeGame();
        var s = new JQuizScene(game, SceneId.JQuiz18, randomSeed: 11);
        for (int q = 0; q < JQuizScene.StoryQuestionCount; q++)
        {
            UntilAnswers(s);
            Assert.Equal(q, s.QuestionIndex);
            Press(s, p, PadButtons.Start);
            Assert.False(s.Paused);
            int wrong = (Array.IndexOf(s.AnswerPermutation, 0) + 1) % 4;
            Press(s, p, new[] { PadButtons.X, PadButtons.Y, PadButtons.A, PadButtons.B }[wrong]);
            if (q == 0) { Frames(s, 50); CommuFriendPagesTests.Snapshot(p, "quiz_wrong"); }
            for (int i = 0; i < 300 && s.QuestionIndex == q && !s.Finished; i++) s.Update();
        }
        for (int i = 0; i < 200 && !s.Finished; i++) s.Update();
        Assert.True(s.Finished);
        Assert.Equal(1, s.CorrectAnswers);
        Assert.Equal(2, game.Globals.Director.ExitCode);
    }

    [Fact]
    public void TopInputWaitsForTheItemSlideAndItemOneStartsThirtyQuestions()
    {
        var (game, p) = MakeGame();
        var s = new JQuizScene(game, SceneId.JQuiz31, randomSeed: 9);
        Frames(s, 10);
        Press(s, p, PadButtons.B);                                 // still locked
        Assert.Empty(p.SoundLog.Effects);
        Frames(s, 20);
        Press(s, p, PadButtons.Right);
        Press(s, p, PadButtons.A);
        Assert.Contains((0x78, 0), p.SoundLog.Effects);
        for (int i = 0; i < 100 && s.ScreenName != "Start"; i++) s.Update();
        Assert.Equal("Start", s.ScreenName);
        Assert.Equal(30, s.QuestionCount);
        Frames(s, 12);                                             // the start button works after the fade-in
        Press(s, p, PadButtons.A);
        for (int i = 0; i < 100 && s.ScreenName != "Question"; i++) s.Update();
        Assert.Equal("Question", s.ScreenName);
    }

    [Fact]
    public void TopBackLeavesWithNextTen()
    {
        var (game, p) = MakeGame();
        var s = new JQuizScene(game, SceneId.JQuiz31, randomSeed: 9);
        Frames(s, 30);
        Press(s, p, PadButtons.B);
        for (int i = 0; i < 90 && !s.Finished; i++) s.Update();
        Assert.Contains((0x78, 1), p.SoundLog.Effects);            // 0x02151F0C: when the button's motion is over
        Assert.True(s.Finished);
        Assert.Equal(0, game.Globals.Director.ExitCode);
    }

    [Fact]
    public void PauseCancelGivesUpTheQuestion()
    {
        var (game, p) = MakeGame();
        var s = new JQuizScene(game, SceneId.JQuiz31, randomSeed: 21);
        Frames(s, 30);
        Press(s, p, PadButtons.A);
        for (int i = 0; i < 100 && s.ScreenName != "Start"; i++) s.Update();
        Frames(s, 12);
        Press(s, p, PadButtons.A);
        for (int i = 0; i < 100 && s.ScreenName != "Question"; i++) s.Update();
        UntilAnswers(s);
        Press(s, p, PadButtons.Start);
        Assert.True(s.Paused);
        Assert.Contains((0x7C, 3), p.SoundLog.Effects);
        Frames(s, 45);                                             // result motion 3 (0x28) + open
        Press(s, p, PadButtons.B);                                 // 0x0215921C → selection 0
        Frames(s, 2);
        Assert.False(s.Paused);
        Assert.Equal(1, s.QuestionIndex);
        Assert.Equal(QuestionFramesUsed(s), s.TotalTime);
    }

    /// <summary>Top item 0 (10 questions), every answer right → the single result 0x0215ABA8.</summary>
    private static JQuizScene PlayPerfectRound(JusGame game, FakePlatform p)
    {
        var s = new JQuizScene(game, SceneId.JQuiz31, randomSeed: 5);
        Frames(s, 30);
        Press(s, p, PadButtons.A);
        for (int i = 0; i < 100 && s.ScreenName != "Start"; i++) s.Update();
        Frames(s, 12);
        Press(s, p, PadButtons.A);
        for (int i = 0; i < 100 && s.ScreenName != "Question"; i++) s.Update();
        for (int q = 0; q < 10; q++)
        {
            UntilAnswers(s);
            int right = Array.IndexOf(s.AnswerPermutation, 0);
            Press(s, p, new[] { PadButtons.X, PadButtons.Y, PadButtons.A, PadButtons.B }[right]);
            for (int i = 0; i < 300 && s.QuestionIndex == q; i++) s.Update();
        }
        for (int i = 0; i < 200 && s.ScreenName != "Result"; i++) s.Update();
        Assert.Equal("Result", s.ScreenName);
        return s;
    }

    [Fact]
    public void PerfectRoundStoresTheRecordAndJPowerAndButtonZeroStartsANewRound()
    {
        var (game, p) = MakeGame();
        var save = game.Globals.Save;
        var s = PlayPerfectRound(game, p);
        Assert.Equal(10, s.CorrectAnswers);
        Assert.True(s.ResultWin);
        // FUN_0214F9F0: slots 0–2 = 10 × 5, perfect item 0 → slot 4 = 50
        Assert.Equal([50, 50, 50, 0, 50, 0], s.JPowerSlots);
        // FUN_02071B64: a fresh save has best 0 → new record
        Assert.True(s.NewRecord);
        Assert.Equal(0, s.RecordItem);
        Assert.Equal(10, save.Image.Data[JQuizScene.BestCorrectOffset]);
        Assert.Equal((ushort)s.TotalTime, BitConverter.ToUInt16(save.Image.Data, JQuizScene.BestTimeOffset));
        Assert.True(save.AutoSaveRequested);
        int before = p.SoundLog.Effects.Count(e => e == (0x7C, 7));
        for (int i = 0; i < 200 && !s.ResultInputEnabled; i++) s.Update();
        Assert.True(s.ResultInputEnabled);
        Assert.Equal(before + 1, p.SoundLog.Effects.Count(e => e == (0x7C, 7)));   // new-record SE
        Assert.Equal(0, s.ResultFocus);                                // 0x0215BC3C
        Press(s, p, PadButtons.Up);                                    // 0x0215BE00: ring
        Assert.Equal(1, s.ResultFocus);
        Press(s, p, PadButtons.Down);
        Assert.Equal(0, s.ResultFocus);
        int rec = SaveImage.RecordsOffset + save.Image.Record * SaveImage.RecordSize + 8;
        int jp0 = BitConverter.ToInt32(save.Image.Data, rec), jp4 = BitConverter.ToInt32(save.Image.Data, rec + 16);
        Press(s, p, PadButtons.A);                                     // 0x0215BC6C: next 2
        Assert.Equal(Math.Min(99999, jp0 + 50), BitConverter.ToInt32(save.Image.Data, rec));
        Assert.Equal(Math.Min(99999, jp4 + 50), BitConverter.ToInt32(save.Image.Data, rec + 16));
        for (int i = 0; i < 60 && s.ScreenName != "Start"; i++) s.Update();
        Assert.Equal("Start", s.ScreenName);
        Assert.Equal(10, s.QuestionCount);
    }

    [Fact]
    public void ResultButtonOneByTouchGoesBackToTheTopAndAnEqualScoreIsNoRecord()
    {
        var (game, p) = MakeGame();
        var save = game.Globals.Save;
        save.Image.Data[JQuizScene.BestCorrectOffset] = 10;           // best 10 in 0 frames: unbeatable
        BitConverter.TryWriteBytes(save.Image.Data.AsSpan(JQuizScene.BestTimeOffset), (ushort)0);
        var s = PlayPerfectRound(game, p);
        Assert.False(s.NewRecord);
        Assert.Equal(10, save.Image.Data[JQuizScene.BestCorrectOffset]);
        for (int i = 0; i < 200 && !s.ResultInputEnabled; i++) s.Update();
        Assert.DoesNotContain((0x7C, 7), p.SoundLog.Effects);
        // button 1 at (0xA8, 0x70), box (−0x38, −0x10)–(0x38, 0x10): the first touch focuses, the second presses
        void Touch() { p.Input = new InputState(0, 0, 0, true, true, 0xA8, 0x70); s.Update(); p.Input = default; s.Update(); }
        Touch();
        Assert.Equal(1, s.ResultFocus);
        Assert.True(s.ResultInputEnabled);
        Touch();
        Assert.False(s.ResultInputEnabled);
        for (int i = 0; i < 60 && s.ScreenName != "Top"; i++) s.Update();
        Assert.Equal("Top", s.ScreenName);
    }

    private static void Touch(JQuizScene s, FakePlatform p, int x, int y)
    {
        p.Input = new InputState(0, 0, 0, true, true, x, y);
        s.Update();
        p.Input = default;
        s.Update();
    }

    /// <summary>From the top menu to the first question of item 0.</summary>
    private static JQuizScene ToQuestions(JusGame game, FakePlatform p, int seed)
    {
        var s = new JQuizScene(game, SceneId.JQuiz31, randomSeed: seed);
        Frames(s, 30);
        Press(s, p, PadButtons.A);
        for (int i = 0; i < 100 && s.ScreenName != "Start"; i++) s.Update();
        Frames(s, 12);
        Press(s, p, PadButtons.A);
        for (int i = 0; i < 100 && s.ScreenName != "Question"; i++) s.Update();
        UntilAnswers(s);
        return s;
    }

    [Fact]
    public void TopItemsTakeTouchesFirstFocusThenPress()
    {
        var (game, p) = MakeGame();
        var s = new JQuizScene(game, SceneId.JQuiz31, randomSeed: 9);
        Frames(s, 45);                                             // the third item stands from frame 0x28 on
        Touch(s, p, 0xD0, 0x69);                                   // box 0x02160B80 around (0xD0, 0x61 + 8)
        var top = Assert.IsType<JQuizTopPage>(s.Page);
        Assert.Equal((2, 0x40), (top.Focus, top.InfoMessage));
        Assert.Contains((0x78, 3), p.SoundLog.Effects);
        Touch(s, p, 0x80, 0x10);                                   // no item there
        Assert.Equal(2, top.Focus);
        Touch(s, p, 0xD0, 0x69);
        for (int i = 0; i < 100 && s.ScreenName != "Start"; i++) s.Update();
        Assert.Equal(50, s.QuestionCount);
    }

    [Fact]
    public void PauseItemsTakeTouchesAndTheThirdLeadsToTheTop()
    {
        var (game, p) = MakeGame();
        var s = ToQuestions(game, p, 21);
        Press(s, p, PadButtons.Start);
        Frames(s, 45);
        Touch(s, p, 0x80, 0x4E + 0x2C);                            // box 0x02161214
        Assert.Equal((2, true), (s.PauseFocus, s.Paused));
        CommuFriendPagesTests.Snapshot(p, "quiz_pause");
        Touch(s, p, 0x80, 0x4E + 0x2C);
        for (int i = 0; i < 100 && s.ScreenName != "Top"; i++) s.Update();
        Assert.Equal("Top", s.ScreenName);
    }

    [Fact]
    public void PauseNewRoundStartsAgainWithAnotherDraw()
    {
        var (game, p) = MakeGame();
        var s = ToQuestions(game, p, 21);
        Press(s, p, new[] { PadButtons.X, PadButtons.Y, PadButtons.A, PadButtons.B }[Array.IndexOf(s.AnswerPermutation, 0)]);
        Frames(s, 80);
        CommuFriendPagesTests.Snapshot(p, "quiz_right");
        for (int i = 0; i < 300 && s.QuestionIndex == 0; i++) s.Update();
        UntilAnswers(s);
        Assert.Equal((1, 1), (s.QuestionIndex, s.CorrectAnswers));
        var before = s.Round.ToArray();
        Press(s, p, PadButtons.Start);
        Frames(s, 45);
        Press(s, p, PadButtons.Down);
        Assert.Equal(1, s.PauseFocus);
        Press(s, p, PadButtons.A);
        Frames(s, 3);
        Assert.False(s.Paused);
        UntilAnswers(s);
        Assert.Equal((0, 0, 0, 0), (s.QuestionIndex, s.CorrectAnswers, s.TotalTime, s.Single!.ShownScore));
        Assert.Equal(10, s.QuestionCount);
        Assert.NotEqual(before, s.Round);
    }

    [Fact]
    public void ARecordHoldsTheBackPlateUntilItsTextIsGone()
    {
        int FramesToButtons(bool record)
        {
            var (game, p) = MakeGame();
            if (!record) game.Globals.Save.Image.Data[JQuizScene.BestCorrectOffset] = 10;
            var s = PlayPerfectRound(game, p);
            Assert.Equal(record, s.NewRecord);
            int n = 0;
            for (; !s.ResultInputEnabled; n++)
            {
                Assert.True(n < 300);
                s.Update();
                if (record && n == 70) CommuFriendPagesTests.Snapshot(p, "quiz_record");
            }
            CommuFriendPagesTests.Snapshot(p, record ? "quiz_result_record" : "quiz_result");
            return n;
        }
        // 0x0215BFB0 is reached by the text (its last key is 0x5A) instead of the group, whose sign for a full score ends at 0x18
        Assert.Equal(0x5A - 0x18, FramesToButtons(true) - FramesToButtons(false));
    }

    [Fact]
    public void TheTopMenuShowsTheRecordMarkOnce()
    {
        var (game, p) = MakeGame();
        var s = PlayPerfectRound(game, p);
        for (int i = 0; i < 300 && !s.ResultInputEnabled; i++) s.Update();
        Press(s, p, PadButtons.Down);
        Press(s, p, PadButtons.A);
        for (int i = 0; i < 100 && s.ScreenName != "Top"; i++) s.Update();
        Assert.Equal(-1, s.RecordItem);                            // FUN_0214F59C, after the menu has taken it
        Frames(s, 45);
        Assert.Contains(game.Platform.BottomScreen.Pixels.ToArray(), c => (c & 0xFFFFFF) is 0xFFD631 or 0xFFD630);   // 0x1B5F: 10 of 10
    }

    private static int QuestionFramesUsed(JQuizScene s) => JQuizScene.QuestionFrames;   // time set to 0 → 600 used
}
