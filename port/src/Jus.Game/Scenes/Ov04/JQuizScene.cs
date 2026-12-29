using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov04;

/// <summary>
/// Overlay 4, J Quiz. The scene wrappers 0x0214CE1C/34/4C pass (mode, first dispatch) = (0, 1) / (1, 5) /
/// (2, 9). The controller 0x0214CF9C runs one sub-scene at a time from the dispatch array 0x0216038C; when a sub-scene ends
/// it starts entry [+0x14] (index 0 or 10 = none: the scene ends with exit code +0xC, DAT_020AFCB8):
/// <list type="bullet">
/// <item>1 top 0x0214CD20 → JQuizTop_Add 0x02150FF0: <see cref="JQuizTopPage"/>;</item>
/// <item>2 single start 0x02153120 → JQuizStartCore_Add 0x021526D8: <see cref="JQuizStartPage"/>;</item>
/// <item>3 JQuizMainSinglePlay_Add 0x021592B0: <see cref="JQuizSingleMain"/>;</item>
/// <item>4 single result 0x0215AB94 → 0x0215ABA8: <see cref="JQuizSingleResultPage"/> (JQuizScene.Result.cs);</item>
/// <item>5–8 the battle: rules, start, questions, result (JQuizScene.Battle.cs);</item>
/// <item>9 JQuizJGalaxyMode_Add 0x0215A128, the story: ten questions of 3 without the menus.</item>
/// </list>
/// The common work JQuizCommonWork_Create 0x0214EFB0 lives here: the Copyright secret flag +0xE (FUN_02070D54), the item +0xC,
/// the round length +0x10, the J Power slots +0x20 and the round +0x50, which is drawn with the game RNG (MT19937 FUN_02031070)
/// by Shuffle_Core 0x0214F380 or, for the story, by 0x0215A128 (<see cref="JQuizRandom"/>). Question counts (0x021603E4) and
/// story categories (0x02160520) are data (<see cref="JQuizTables"/>).
/// </summary>
public sealed partial class JQuizScene : ISceneTask
{
    private enum Sub { None, Top, Start, Main, Result, Rules }

    public const int QuestionFrames = JQuizQuestions.QuestionFrames;
    public const int StoryQuestionCount = 10;                    // JQuizJGalaxyMode_Add: FUN_0214F568(10)
    private const int CloseWaitFrames = 4;                       // 0x021597BC

    private readonly JusGame _game;
    private readonly int _mode;
    private readonly JQuizData _data;
    private readonly JQuizTables _tables;
    private readonly ResourceManager _resources;
    private readonly Scenes.Ov06.Mt19937 _rng;
    private short[] _round = [];
    /// <summary>The questions of single play or the story; kept after their end for the result.</summary>
    private JQuizSingleMain? _single;

    // controller (0x0214CF9C work)
    private Sub _sub;
    private int _next;                 // +0x14
    private int _exitCode;             // +0xC
    private int _topParam;             // +0x18 (top item + 1)
    private int _roundLength = StoryQuestionCount;   // common work +0x10
    private bool _closing;
    private int _closeWait;
    private bool _fadingIn;

    public JQuizScene(JusGame game, SceneId scene, int? randomSeed = null)
    {
        if (scene is not (SceneId.JQuiz18 or SceneId.JQuiz31 or SceneId.JQuiz40))
            throw new ArgumentOutOfRangeException(nameof(scene));
        _game = game;
        _mode = scene == SceneId.JQuiz31 ? 0 : scene == SceneId.JQuiz40 ? 1 : 2;
        _resources = new ResourceManager(game.Platform.Assets);
        _resources.Mount("jquiz/jquiz_pack.aar");
        _resources.Mount("JArena/JArena.aar");                   // JQuizCommonWork_Create 0x0214EFB0 (FUN_020101f4)
        _data = new JQuizData(_resources.Read("jquiz/jquiz.bin"));
        _tables = JQuizTables.Load(game.Platform.Assets);
        _rng = randomSeed is { } seed ? new Scenes.Ov06.Mt19937((uint)seed) : game.BattleRandom;
        SecretEnabled = game.Globals.Session.Unk00 != 0;         // FUN_02070D54 / 0x0214EFB0 → work +0xE
        Dispatch(InitialDispatch);
    }

    public bool SecretEnabled { get; }
    public bool Finished { get; private set; }
    public int Mode => _mode;
    public int InitialDispatch => _mode switch { 0 => 1, 1 => 5, _ => 9 };
    public IReadOnlyList<short> Round => _single?.Round ?? _round;
    public int QuestionCount => Round.Count;
    public int QuestionIndex => _single?.QuestionIndex ?? 0;
    public int CorrectAnswers => _single?.CorrectAnswers ?? 0;
    public int TimeLeft => _single?.TimeLeft ?? QuestionFrames;
    /// <summary>Common work +0x1C: the sum of 600 − time left over the answered questions (FUN_0214F968).</summary>
    public int TotalTime => _battle?.TotalTime ?? _single?.TotalTime ?? 0;
    /// <summary>The questions of single play.</summary>
    public JQuizSingleMain? Single => _single;
    public bool Paused => _single?.Paused ?? false;
    public int PauseFocus => _single?.PauseMenu.Focus ?? 0;
    public bool AnswersEnabled => _single?.TakesAnswers ?? false;
    public string ScreenName => _sub switch { Sub.Main => "Question", Sub.Rules => "Rules", _ => _sub.ToString() };
    public JQuizData.Question? CurrentQuestion => QuestionIndex < QuestionCount ? _data.Questions[Round[QuestionIndex]] : null;
    public int[] AnswerPermutation => _single?.Mix ?? [0, 1, 2, 3];

    // ----------------------------------------------------------------- controller

    private void Dispatch(int index)
    {
        _sub = Sub.None;
        _closing = false;
        ClearBattle();
        switch (index)
        {
            case 1: StartTop(); break;
            case 2: StartSingleStart(); break;
            case 3: StartMain(); break;
            case 4: StartResult(); break;
            case 5: StartRules(); break;
            case 6: StartBattleStart(); break;
            case 7: StartBattleMain(); break;
            case 8: StartBattleResult(); break;
            case 9: StartStory(); break;
            default:
                // 0x0214CF9C: no function → the scene ends with +0xC
                _game.Globals.Director.ExitCode = _exitCode;
                Finished = true;
                break;
        }
    }

    /// <summary>The end of the questions (0x021597BC): 4 frames, fade to black (3, 1), then the cleanup (FUN_0214FB48:
    /// FUN_020735E4 scene sound data) and the controller's next dispatch.</summary>
    private void Close(int next)
    {
        _next = next;
        _closing = true;
        _closeWait = CloseWaitFrames;
    }

    private void UpdateClose()
    {
        if (!_closing) return;
        if (_closeWait > 0)
        {
            if (--_closeWait == 0) _game.Fade.Start(FadeKind.ToBlack, 1);
            return;
        }
        if (!_game.Fade.Step()) return;
        _game.Platform.Sound.ReleaseSceneSoundData();                     // FUN_0214FB48 → FUN_020735E4
        int next = _next;
        _next = 0;
        if (_battle is not null)
        {
            _game.Comm.Wrappers.SetWindow(null);                           // 0x0215F6FC
            _game.Comm.Wrappers.Antenna.ResetPosition();                   // FUN_020879F8
            if (_game.Comm.Wrappers.HasError) next = 0;
        }
        Dispatch(next);
    }

    private void FadeIn()
    {
        _game.Fade.Start(FadeKind.FromBlack, 1);                   // FUN_02073EBC(2, 1) at the end of each Add
        _fadingIn = true;
    }

    public void Update()
    {
        if (Finished) return;
        if (_page is not null) UpdatePage();
        else if (_battle is not null) UpdateBattle();
        else UpdateSingle();
    }

    // ----------------------------------------------------------------- top (0x02150FF0)

    private void StartTop()
    {
        _sub = Sub.Top;
        _single = null;
        _game.PlayMusic(2, 0);                                     // FUN_0214FC10
        if (_topParam == 0) _topParam = 1;                         // param 0 → 1
        _page = new JQuizTopPage(_game, _tables, _topParam - 1, RecordItem);
        RecordItem = -1;                                           // FUN_0214F59C
    }

    /// <summary>0x02151FF8: the item of the next round.</summary>
    private void TakeItem(int item)
    {
        _topParam = item + 1;                                      // FUN_0214CE94
        _item = item;                                              // FUN_0214F518: work +0xC
        _roundLength = (ushort)_tables.QuestionCounts[item];       // FUN_0214F518 → FUN_0214F568
    }

    // ----------------------------------------------------------------- single start (0x02153120)

    private void StartSingleStart()
    {
        // 0x02153120: Shuffle_Core, question 0, scores 0, total time 0, local player 0, one player
        _round = Shuffle();
        _single = null;
        _sub = Sub.Start;
        _page = new JQuizStartPage(_game, next: 3, plate: 0, motion: _item + 1, message: _item + 0x41, group: false);
    }

    private short[] Shuffle() => JQuizRandom.ShuffleCore(_rng, _data, _game.Globals.Save.Image.Data, _roundLength);

    // ----------------------------------------------------------------- the questions (0x021592B0, story 0x0215A128)

    private void StartStory()
    {
        _roundLength = StoryQuestionCount;
        _round = JQuizRandom.StoryRound(_rng, _data, _tables.StoryCategories);
        StartMain();
    }

    private void StartMain()
    {
        _sub = Sub.Main;
        _single = new JQuizSingleMain(_game, _data, _tables, new JQuizWriter(_resources, _game.Platform.Assets), _rng, _round, Shuffle,
            story: _mode == 2, SecretEnabled);
        FadeIn();
    }

    private void UpdateSingle()
    {
        var single = _single!;
        if (_fadingIn && _game.Fade.Step())
        {
            _fadingIn = false;
            single.Start();
        }
        single.Update();
        single.Draw();
        if (!_closing && single.Next is { } next)
        {
            _exitCode = single.ExitCode;
            Close(next);
        }
        else UpdateClose();
    }
}
