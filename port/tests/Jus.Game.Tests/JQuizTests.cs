using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov04;

namespace Jus.Game.Tests;

public sealed class JQuizTests
{
    private static IAssetSource Assets => Environment.GetEnvironmentVariable("JUS_PORT_DATA") is { Length: > 0 } root
        ? new DirectoryAssets(root)
        : RomAssetsForTests.Instance;

    private static (JusGame Game, FakePlatform Platform) MakeGame()
    {
        var platform = new FakePlatform { Assets = Assets };
        return (new JusGame(platform, new TestExternals()), platform);
    }

    private static void Frames(JQuizScene scene, int count = 12)
    {
        for (int i = 0; i < count; i++) scene.Update();
    }

    private static void Press(JQuizScene scene, FakePlatform platform, PadButtons button)
    {
        platform.Input = new InputState(button, button, 0, false, false, 0, 0);
        scene.Update();
        platform.Input = default;
    }

    [Fact]
    public void ArchiveLoadsRelativePointerStringsNotEmbeddedQuestionTables()
    {
        var data = JQuizData.Load(Assets);
        Assert.True(data.Questions.Count > 1000);
        Assert.Equal(4, data.Questions[1].Answers.Count);
        Assert.False(string.IsNullOrEmpty(data.Questions[1].Prompt));
        Assert.All(data.Questions[1].Answers, s => Assert.False(string.IsNullOrEmpty(s)));
        Assert.All(data.Questions, q => Assert.InRange((int)q.Difficulty, 0, 2));
    }

    [Fact]
    public void CategoryGateUsesSaveBitsAndHidesCategoryFF()
    {
        var data = JQuizData.Load(Assets);
        var save = new byte[0x7558];
        var eligible = data.Eligible(save);
        Assert.NotEmpty(eligible);
        Assert.All(eligible, q => Assert.Equal((byte)0, q.Category));

        // Unlock every category for the purposes of this isolated parser test.
        Array.Fill(save, (byte)0xFF, 0x8E4, 0x20);
        Array.Fill(save, (byte)0xFF, 0xA68, 0x20);
        var unlocked = data.Eligible(save);
        Assert.True(unlocked.Count > eligible.Count);
        Assert.DoesNotContain(unlocked, q => q.Category == 0xFF);
    }

    [Theory]
    [InlineData(SceneId.JQuiz31, 0, 1, "Top")]
    [InlineData(SceneId.JQuiz40, 1, 5, "Rules")]
    [InlineData(SceneId.JQuiz18, 2, 9, "Question")]
    public void SceneWrappersHaveDifferentModesAndInitialTask(
        SceneId id, int mode, int initialTask, string firstScreen)
    {
        var (game, _) = MakeGame();
        var scene = new JQuizScene(game, id, randomSeed: 12);
        Assert.Equal(mode, scene.Mode);
        Assert.Equal(initialTask, scene.InitialDispatch);
        Assert.Equal(firstScreen, scene.ScreenName);
        Assert.False(scene.Finished);
        if (id == SceneId.JQuiz18)
        {
            Assert.Equal(JQuizScene.StoryQuestionCount, scene.QuestionCount);
            Assert.NotNull(scene.CurrentQuestion);
            Assert.All(scene.AnswerPermutation, i => Assert.InRange(i, 0, 3));
            Assert.Equal(4, scene.AnswerPermutation.Distinct().Count());
        }
    }

    [Fact]
    public void HiddenFlagIsExposedFromSessionWork()
    {
        var (game, _) = MakeGame();
        game.Globals.Session.Unk00 = 1;
        var scene = new JQuizScene(game, SceneId.JQuiz18, randomSeed: 4);
        Assert.True(scene.SecretEnabled);
    }

    [Fact]
    public void ArchiveIllustrationsDecodeFromNativeDtxAssets()
    {
        var data = JQuizData.Load(Assets);
        var withImage = data.Questions.First(q => !string.IsNullOrEmpty(q.Image));
        var resources = new ResourceManager(Assets);
        resources.Mount("jquiz/jquiz_pack.aar");
        var illustration = JQuizImage.Load(resources, withImage.Image);
        Assert.NotNull(illustration);
        var screen = new FakeScreen();
        illustration.Draw(screen);
        Assert.Contains(screen.Pixels.ToArray(), pixel => pixel != 0);
    }

}
