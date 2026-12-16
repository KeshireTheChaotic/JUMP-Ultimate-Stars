using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov04;

/// <summary>
/// Overlay 4, J Quiz. The scene wrappers 0x0214CE1C/34/4C pass (mode, first dispatch) = (0, 1) / (1, 5) /
/// (2, 9). The controller 0x0214CF9C runs one sub-scene at a time from the dispatch array 0x0216038C
/// (1 top 0x0214CD20 → JQuizTop_Add 0x02150FF0, 2 single start 0x02153120, 3 JQuizMainSinglePlay_Add
/// 0x021592B0, 4 single result 0x0215AB94, 5 JQuizBattleRuleDisp_Add 0x0215DA38, 9 JQuizJGalaxyMode_Add
/// 0x0215A128); when a sub-scene ends it starts entry [+0x14] (index 0 or 10 = none: the scene ends with
/// exit code +0xC, DAT_020AFCB8).
///
/// Translated (logic, sounds, timing, RNG):
/// - Common work JQuizCommonWork_Create 0x0214EFB0 (+0xE = the Copyright secret flag, FUN_02070D54).
/// - Round selection with the game RNG (MT19937 FUN_02031070) through ListRandomMix 0x021531D0:
///   Shuffle_Core 0x0214F380 (top path, 0x02153120) and the story draw 0x0215A128 (see <see cref="JQuizRandom"/>);
///   question counts from table 0x021603E4 by top item (FUN_0214F518), story categories 0x02160520
///   (both data, <see cref="JQuizTables"/>).
/// - Top 0x02150FF0: music 2 (FUN_0214FC10); items linked left/right in a ring (0x02151F9C); input locked
///   (0x021B65BC) until item 0's appear motion ends (keys at 0x10 and 0x18, its event-0x10 end handler
///   0x021B65CC); decide 0x02151FF8 (SE 0x78/0, +0x18 = item + 1, round length = table[item], next 2); back
///   button (Common/button 0x510000 at (256,192), key B, box (−48,−16)–(0,0), FUN_0214E548) 0x02151F0C
///   (SE 0x78/1, next 10); close 0x02152110 (4 frames, fade to black, cleanup).
/// - Single start 0x02153120 → JQuizStartCore_Add 0x021526D8 with {next 3, …}: after the fade-in
///   (0x02152E6C) waits up to 300 frames or until the start button (0x510014 at (256,192), key A, box
///   (−48,−16)–(0,0), FUN_0214E6FC; handler 0x02152E04: SE 0x78/0, 0x021530D4) is pressed, then next = 3 and
///   close 0x02152CC4 (4 frames, fade).
/// - Main 0x021592B0 and its tasks: 0x0215997C (fade-in) → 0x021599A8 (scores reset, total time 0, music 7,
///   question-number display) → 0x021599F8 (answer mix 0x021532F4, question 0x021537A4, answer plate in) →
///   0x02159A5C (timer 0x0215A034 on, answers on 0x02154368) → 0x02159AB8 (outcome) → 0x02159E58/E80/EA8
///   → 0x02159D78 (next question) / 0x02159ED0 (end: 60 frames; story exit 3 if no correct answer else 2,
///   otherwise next 4) → close 0x021597BC (4 frames, fade).
///   Answers 0x021548D8: X/Y/A/B = slot 0/1/2/3, or touch 4 &lt; x &lt; 0xFB and 5 + 47·i ≤ y ≤ 0x2A + 47·i;
///   SE 0x78/0xB. After an answer the timer stops and the game waits 30 frames (FUN_02159900(0x1E)); the
///   last story question is always correct (0x02159AB8). Correct: SE 0x7C/2, +1 correct; wrong: 0x7C/3;
///   timeout (0x0215A070: 600 frames, SE 0x7C/4 on each of the last five seconds; held on the last story
///   question): 0x7C/5. Start (not in story mode) = pause: SE 0x7C/3, then the pause menu.
///   Pause menu JQuizMainSinglePauseClass_Create 0x021588C4: three items, up/down ring (0x0215912C), decide
///   = SE 0x78/0 with the item (0x02159184); B = SE 0x78/1 → 0 (0x0215921C); Start = SE 0x78/0 → 0. Result
///   0x02159F7C: 0 = the question is given up (time 0) and play goes on, 1 = new round, 2 = back to the top.
/// - Waits on the code-built widget motions: question number (JQuizMainQuizNoDisp: belt counter 8
///   frames 0x02155A8C, motion 1 = 8, motion 2/3 = 0x30, motion 4 = 8), answer plate (motion 1 = 8 frames,
///   0x02153BFC), result display (motion 2 = 0x3C, motion 3 = 0x28 frames, 0x02156F10). The one-frame task
///   hand-overs between those steps are not modelled (each step may be a frame later in the game).
///
/// - Single result 0x0215AB94 → 0x0215ABA8: see JQuizScene.Result.cs (J Power slots, best record, music,
///   buttons new round / top).
///
/// Not translated (unknown or not read; nothing is substituted):
/// - Battle mode (dispatch 5): its back button 0x0215E308 plays SE 0x78/1 and calls the communication
///   library FUN_020869EC, whose callbacks end the scene — not ported, so the scene stays.
/// - Touch on the top items and pause items: their ALCollision boxes (0x02160B80, 0x02161214) are empty in
///   the overlay, and ALCollisionImp::vfunc_22 0x021B1398 never hits an empty box; how the game makes them
///   touchable (if at all) is not found. Only the buttons with real boxes accept touch.
/// - Pause decide by A: the items have no key binding; the focused item's A decide comes from the engine's
///   focus group (not read; same as JArenaTopMenu).
/// - Widget graphics (score, time gauge, pause menu, start plate, CommonInfo) and their palette animations.
/// </summary>
public sealed partial class JQuizScene : ISceneTask
{
    private enum Sub { None, Top, Start, Main, Result, Rules }
    private enum Main
    {
        FadeIn, Begin, WaitQuizNo, WaitPlate, Answer, AnswerHold, WaitResult, NextFrame,
        PauseAnim, PauseOpen, PauseMenu, EndWait,
    }

    public const int QuestionFrames = 600;                       // 0x021592B0 / 0x0215A034
    public const int StoryQuestionCount = 10;                    // JQuizJGalaxyMode_Add: FUN_0214F568(10)
    private const int AnswerWaitFrames = 0x1E;                   // 0x02159AB8: FUN_02159900(0x1E)
    private const int EndWaitFrames = 0x3C;                      // 0x02159ED0: FUN_02159900(0x3C)
    private const int CloseWaitFrames = 4;                       // 0x02152110 / 0x021597BC / 0x02152CC4
    private const int StartWaitFrames = 300;                     // 0x02152E6C
    private const int TopInputFrames = 0x18;                     // item 0 Position keys 0x10 → 0x18 (0x02150FF0)
    private const int PlateFrames = 8;                           // 0x02153BFC motion 1 (keys 0, 8)
    private const int ResultMotion2 = 0x3C, ResultMotion3 = 0x28; // 0x02156F10

    private readonly JusGame _game;
    private readonly int _mode;
    private readonly JQuizData _data;
    private readonly JQuizTables _tables;
    private readonly AlftFont _quizFont;
    private readonly ResourceManager _resources;
    private readonly Scenes.Ov06.Mt19937 _rng;
    private short[] _round = [];
    private readonly TextCanvas[] _questionText = new TextCanvas[4];
    private readonly TextCanvas[] _answerText = new TextCanvas[4];
    private int[] _answerOrder = [0, 1, 2, 3];
    private TileBackground? _topBackground, _bottomBackground;
    private JQuizImage? _illustration;
    private readonly List<SpriteActor> _nativeActors = [];
    private bool _nativeActorsOnBottom;

    // controller (0x0214CF9C work)
    private Sub _sub;
    private int _next;                 // +0x14
    private int _exitCode;             // +0xC
    private int _topParam;             // +0x18 (top item + 1)
    private int _roundLength = StoryQuestionCount;   // common work +0x10
    private bool _closing;
    private int _closeWait;
    private bool _fadingIn;

    // top / start
    private int _cursor;
    private int _frames;
    private bool _inputOn;
    private bool _startPressed;

    // main
    private Main _main;
    private int _quizNoLeft = -1;
    private int _plateLeft = -1;
    private int _resultLeft = -1;
    private bool _timerOn, _timeout, _answersOn, _questionVisible;
    private int _answer = -1;
    private int _hold;
    private bool _musicAfterNext;
    private int _pauseFocus;
    private int _pauseSelection = -1;
    private bool _lastCorrect;
    private bool _loggedUntranslated;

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
        _quizFont = AlftFont.Load(game.Platform.Assets, "font/jskfont_q.aft");
        _rng = randomSeed is { } seed ? new Scenes.Ov06.Mt19937((uint)seed) : game.BattleRandom;
        SecretEnabled = game.Globals.Session.Unk00 != 0;         // FUN_02070D54 / 0x0214EFB0 → work +0xE
        Dispatch(InitialDispatch);
    }

    public bool SecretEnabled { get; }
    public bool Finished { get; private set; }
    public int Mode => _mode;
    public int InitialDispatch => _mode switch { 0 => 1, 1 => 5, _ => 9 };
    public int QuestionCount => _round.Length;
    public int QuestionIndex { get; private set; }
    public int CorrectAnswers { get; private set; }
    /// <summary>FUN_0214F9F0: correct answers × 5.</summary>
    public int Score => CorrectAnswers * 5;
    public int TimeLeft { get; private set; } = QuestionFrames;
    /// <summary>Common work +0x1C: the sum of 600 − time left over the answered questions (FUN_0214F968).</summary>
    public int TotalTime { get; private set; }
    public bool Paused => _main is Main.PauseAnim or Main.PauseOpen or Main.PauseMenu && _sub == Sub.Main;
    public int PauseFocus => _pauseFocus;
    public bool AnswersEnabled => _answersOn;
    public string ScreenName => _sub switch { Sub.Main => "Question", Sub.Rules => "Rules", _ => _sub.ToString() };
    public JQuizData.Question? CurrentQuestion =>
        QuestionIndex < _round.Length ? _data.Questions[_round[QuestionIndex]] : null;
    public int[] AnswerPermutation => (int[])_answerOrder.Clone();
    public IReadOnlyList<short> Round => _round;

    // ----------------------------------------------------------------- controller

    private void Dispatch(int index)
    {
        _sub = Sub.None;
        _closing = false;
        _frames = 0;
        _topBackground = _bottomBackground = null;
        _nativeActors.Clear();
        ClearResult();
        _questionVisible = false;
        _illustration = null;
        switch (index)
        {
            case 1: StartTop(); break;
            case 2: StartSingleStart(); break;
            case 3: StartMain(); break;
            case 4: StartResult(); break;
            case 5: StartRules(); break;
            case 9: StartStory(); break;
            default:
                // 0x0214CF9C: no function → the scene ends with +0xC
                _game.Globals.Director.ExitCode = _exitCode;
                Finished = true;
                break;
        }
    }

    /// <summary>Start a sub-scene's close: input lock, 4 frames, fade to black (3, 1), then cleanup
    /// (FUN_0214FB48: FUN_020735E4 scene sound data) and the controller's next dispatch.</summary>
    private void Close(int next)
    {
        _next = next;
        _closing = true;
        _closeWait = CloseWaitFrames;
        _inputOn = false;
    }

    private bool UpdateClose()
    {
        if (!_closing) return false;
        if (_closeWait > 0)
        {
            if (--_closeWait == 0) _game.Fade.Start(FadeKind.ToBlack, 1);
            return true;
        }
        if (!_game.Fade.Step()) return true;
        _game.Platform.Sound.ReleaseSceneSoundData();                     // FUN_0214FB48 → FUN_020735E4
        int next = _next;
        _next = 0;
        Dispatch(next);
        return true;
    }

    private void FadeIn()
    {
        _game.Fade.Start(FadeKind.FromBlack, 1);                   // FUN_02073EBC(2, 1) at the end of each Add
        _fadingIn = true;
    }

    public void Update()
    {
        if (Finished) return;
        bool fadeDone = false;
        if (_fadingIn && _game.Fade.Step()) { _fadingIn = false; fadeDone = true; }
        if (!UpdateClose())
        {
            _frames++;
            switch (_sub)
            {
                case Sub.Top: UpdateTop(); break;
                case Sub.Start: UpdateStart(fadeDone); break;
                case Sub.Main: UpdateMain(fadeDone); break;
                case Sub.Rules: UpdateRules(); break;
                case Sub.Result: UpdateResult(fadeDone); break;
            }
        }
        foreach (var actor in _nativeActors) actor.Update();
        foreach (var actor in _resultActors) actor.Update();
        if (!Finished) Draw();
    }

    // ----------------------------------------------------------------- top (JQuizTop_Add 0x02150FF0)

    private void StartTop()
    {
        _sub = Sub.Top;
        _game.PlayMusic(2, 0);                                     // FUN_0214FC10
        if (_topParam == 0) _topParam = 1;                         // param 0 → 1
        _cursor = _topParam - 1;                                   // focus item param − 1
        _inputOn = false;                                          // 0x021B65BC
        // FUN_0214D208: main engine on the bottom screen; BG2 top00
        _bottomBackground = new TileBackground(DsigImage.Load(_resources, "jquiz/top00.dig"), AltmMap.Load(_resources, "jquiz/top00.atm"));
        _nativeActorsOnBottom = true;
        // items 0x810000 motion 2 + i, final position (0x30 + 0x50·i, 0x61); the appear slide is not drawn
        AddNativeActors("jquiz/top_obj_3d.aar", 0x810000,
            [(0x810002, 0x30, 0x61), (0x810003, 0x80, 0x61), (0x810004, 0xD0, 0x61)]);
        FadeIn();
    }

    private void UpdateTop()
    {
        if (!_inputOn)
        {
            if (_frames >= TopInputFrames) _inputOn = true;         // item 0's event-0x10 end → 0x021B65CC
            return;
        }
        var input = _game.Platform.Input;
        // 0x02151F9C: link bit 8 = previous (ring), bit 4 = next (ring)
        if ((input.Trigger & PadButtons.Left) != 0) _cursor = _cursor < 1 ? 2 : _cursor - 1;
        else if ((input.Trigger & PadButtons.Right) != 0) _cursor = _cursor < 2 ? _cursor + 1 : 0;
        if ((input.Trigger & PadButtons.A) != 0)
        {
            // 0x02151FF8
            _game.Platform.Sound.PlayEffect(0x78, 0);
            _topParam = _cursor + 1;                               // FUN_0214CE94(sel − 0x3F)
            _item = _cursor;                                       // FUN_0214F518: work +0xC
            _roundLength = (ushort)_tables.QuestionCounts[_cursor]; // FUN_0214F518 → FUN_0214F568
            Close(2);                                              // FUN_0214CE74(2), 0x02152110
        }
        else if ((input.Trigger & PadButtons.B) != 0 || BackButtonTouched(input))
        {
            // 0x02151F0C
            _game.Platform.Sound.PlayEffect(0x78, 1);
            Close(10);
        }
    }

    /// <summary>The Common/button widgets at (256, 192) with box (−48, −16)–(0, 0) (FUN_0214E548 /
    /// FUN_0214E6FC), tested half-open as in ALCollisionImp::vfunc_22 0x021B1398. Both sit on the touch
    /// screen in these sub-scenes.</summary>
    private static bool BackButtonTouched(InputState input) =>
        input.TouchTrigger && input.TouchX >= 256 - 48 && input.TouchX < 256 && input.TouchY >= 192 - 16 && input.TouchY < 192;

    // ----------------------------------------------------------------- single start (0x02153120)

    private void StartSingleStart()
    {
        // 0x02153120: Shuffle_Core, question 0, scores 0, total time 0, local player 0, one player
        _round = JQuizRandom.ShuffleCore(_rng, _data, _game.Globals.Save.Image.Data, _roundLength);
        QuestionIndex = 0;
        CorrectAnswers = 0;
        TotalTime = 0;
        _sub = Sub.Start;
        _startPressed = false;
        _inputOn = false;
        // FUN_0214FC90 prepares music 7 without starting it (FUN_020736B4(0x38), not ported)
        FadeIn();
    }

    private void UpdateStart(bool fadeDone)
    {
        if (fadeDone) { _inputOn = true; _frames = 0; return; }   // 0x02152E6C: unlock once the fade is done
        if (!_inputOn) return;
        var input = _game.Platform.Input;
        if (!_startPressed && ((input.Trigger & PadButtons.A) != 0 || BackButtonTouched(input)))
        {
            _game.Platform.Sound.PlayEffect(0x78, 0);             // 0x02152E04
            _startPressed = true;                                  // 0x021530D4: +0xBC = 1
        }
        if (_startPressed || _frames >= StartWaitFrames) Close(3); // next = +0xC4 (3), 0x02152CC4
    }

    // ----------------------------------------------------------------- battle rules (0x0215DA38)

    private void StartRules()
    {
        _sub = Sub.Rules;
        _game.PlayMusic(2, 0);                                     // FUN_0214FC10
        _bottomBackground = new TileBackground(DsigImage.Load(_resources, "jquiz/com_rule00.dig"), AltmMap.Load(_resources, "jquiz/com_rule00.atm"));
        FadeIn();
    }

    private void UpdateRules()
    {
        if ((_game.Platform.Input.Trigger & PadButtons.B) == 0) return;
        _game.Platform.Sound.PlayEffect(0x78, 1);                 // 0x0215E308
        if (!_loggedUntranslated)
            _game.Platform.Log("ov04: battle mode back = communication FUN_020869EC, not translated");
        _loggedUntranslated = true;
    }

    // ----------------------------------------------------------------- story (0x0215A128)

    private void StartStory()
    {
        _roundLength = StoryQuestionCount;
        _round = JQuizRandom.StoryRound(_rng, _data, _tables.StoryCategories);
        QuestionIndex = 0;
        CorrectAnswers = 0;
        TotalTime = 0;
        StartMain();
    }

    // ----------------------------------------------------------------- main (0x021592B0)

    private void StartMain()
    {
        _sub = Sub.Main;
        _main = Main.FadeIn;
        TimeLeft = QuestionFrames;
        _timerOn = _timeout = _answersOn = false;
        _answer = -1;
        _quizNoLeft = _plateLeft = _resultLeft = -1;
        // FUN_0214DCD4: main engine on top; BG2 quiz00 (top) / quiz00_b (bottom)
        _topBackground = new TileBackground(DsigImage.Load(_resources, "jquiz/quiz00.dig"), AltmMap.Load(_resources, "jquiz/quiz00.atm"));
        _bottomBackground = new TileBackground(DsigImage.Load(_resources, "jquiz/quiz00_b.dig"), AltmMap.Load(_resources, "jquiz/quiz00_b.atm"));
        _nativeActorsOnBottom = false;
        AddNativeActors("jquiz/quiz_obj_a_3d.aar", 0x810000, [(0x81003B, 0x18, 0xA8)]);
        FadeIn();
    }

    private void UpdateMain(bool fadeDone)
    {
        var sound = _game.Platform.Sound;
        // widget tasks (created before the main task)
        if (_quizNoLeft > 0) _quizNoLeft--;
        if (_plateLeft > 0) _plateLeft--;
        if (_resultLeft > 0) _resultLeft--;
        PollAnswer();
        PollPause();

        switch (_main)
        {
            case Main.FadeIn:                                       // 0x0215997C
                if (fadeDone || !_fadingIn) _main = Main.Begin;
                break;
            case Main.Begin:                                        // 0x021599A8
                CorrectAnswers = 0;                                // FUN_0214F754
                TotalTime = 0;                                     // FUN_0214F93C
                _game.PlayMusic(7, 0);
                StartQuizNo(0);
                _main = Main.WaitQuizNo;
                break;
            case Main.WaitQuizNo:                                   // 0x021599F8
                if (_quizNoLeft != 0) break;
                _answerOrder = [.. JQuizRandom.ListRandomMix(_rng, 4, [0, 1, 2, 3], 4).Select(x => (int)x)];   // 0x021532F4
                PrepareQuestion();                                 // 0x021537A4
                _plateLeft = PlateFrames;                          // 0x021542E0: event 0x10
                _main = Main.WaitPlate;
                break;
            case Main.WaitPlate:                                    // 0x02159A5C
                if (_plateLeft != 0) break;
                _questionVisible = true;                           // FUN_02153B6C(1)
                _timerOn = true;                                   // 0x0215A034
                _timeout = false;
                TimeLeft = QuestionFrames;
                _answersOn = true;                                 // 0x02154368
                _answer = -1;
                _main = Main.Answer;
                break;
            case Main.Answer:                                       // 0x02159AB8
                if (_answer < 0)
                {
                    if (_timeout)
                    {
                        sound.PlayEffect(0x7C, 5);
                        _lastCorrect = false;
                        _resultLeft = ResultMotion2;               // FUN_02157428
                        _timerOn = false;
                        _main = Main.WaitResult;                   // 0x02159EA8
                    }
                    else if ((_game.Platform.Input.Trigger & PadButtons.Start) != 0 && _mode != 2)
                    {
                        _resultLeft = ResultMotion3;               // FUN_021574B8
                        _answersOn = false;                        // FUN_0215432C
                        _questionVisible = false;                  // FUN_02153B6C(0)
                        sound.PlayEffect(0x7C, 3);
                        _timerOn = false;
                        _main = Main.PauseAnim;                    // 0x02159F38
                    }
                    break;
                }
                _timerOn = false;                                  // timer task → 0x0215A030
                _hold = AnswerWaitFrames;
                _main = Main.AnswerHold;
                break;
            case Main.AnswerHold:
                if (--_hold > 0) break;
                bool correct = _mode == 2 && QuestionIndex == _roundLength - 1
                    ? true                                         // story: the last question always counts
                    : _answerOrder[_answer] == 0;                  // FUN_02153340
                _lastCorrect = correct;
                if (correct)
                {
                    sound.PlayEffect(0x7C, 2);
                    CorrectAnswers++;                              // FUN_0214F79C(1)
                }
                else sound.PlayEffect(0x7C, 3);
                _resultLeft = ResultMotion2;                       // FUN_02157458 / FUN_02157488
                _main = Main.WaitResult;                           // 0x02159E58 / 0x02159E80
                break;
            case Main.WaitResult:
                if (_resultLeft != 0) break;
                NextQuestionA();
                break;
            case Main.NextFrame:
                NextQuestionB();
                break;
            case Main.PauseAnim:                                    // 0x02159F38
                if (_resultLeft != 0) break;
                sound.FadeOutMusic(7);                             // FUN_0207367C(7)
                _main = Main.PauseOpen;                            // FUN_02158F6C (one frame first)
                break;
            case Main.PauseOpen:
                _pauseFocus = 0;
                _pauseSelection = -1;
                _main = Main.PauseMenu;
                break;
            case Main.PauseMenu:                                    // 0x02159F7C
                if (_pauseSelection < 0) break;
                int sel = _pauseSelection;
                _pauseSelection = -1;
                if (sel == 0)
                {
                    TimeLeft = 0;
                    _musicAfterNext = true;
                    NextQuestionA();
                }
                else if (sel == 1)
                {
                    QuestionIndex = 0;                             // FUN_0214F5DC
                    _round = JQuizRandom.ShuffleCore(_rng, _data, _game.Globals.Save.Image.Data, _roundLength);
                    TimeLeft = QuestionFrames;
                    _main = Main.Begin;
                }
                else if (sel == 2)
                {
                    Close(1);                                      // 0x021597BC
                }
                break;
            case Main.EndWait:                                      // 0x02159ED0
                if (--_hold > 0) break;
                if (_mode == 2) { _exitCode = CorrectAnswers == 0 ? 3 : 2; Close(10); }   // FUN_0214CE80
                else Close(4);
                break;
        }

        // the timer task (created after the main task), 0x0215A070
        if (_timerOn && _sub == Sub.Main && !_closing)
        {
            if (!(_mode == 2 && QuestionIndex == _roundLength - 1))
            {
                TimeLeft--;
                if (TimeLeft < 1)
                {
                    _timeout = true;
                    _answersOn = false;                            // FUN_0215438C
                    _timerOn = false;
                }
                else if (TimeLeft % 60 == 0 && TimeLeft / 60 < 5)
                    sound.PlayEffect(0x7C, 4);
            }
        }
    }

    /// <summary>JQuizMainQuizNoDisp: 0x0215687C (mode 0, "start", then question 1), 0x021568B4 (mode 1),
    /// 0x021568F0 (mode 2, last question). SEs at the start of motion 1 (0x02156C48 / 0x02156E7C).</summary>
    private void StartQuizNo(int mode)
    {
        // belt 8 + motion 1 (8) + motion 2 (0x30); mode 0: belt 8 + motion 1 + motion 3 (0x30) + motion 4 (8),
        // then motion 1 + motion 2 for question 1
        _quizNoLeft = mode == 0 ? 8 + 8 + 0x30 + 8 + 8 + 0x30 : 8 + 8 + 0x30;
        _quizNoMode = mode;
        _quizNoTotal = _quizNoLeft;
    }

    private int _quizNoMode, _quizNoTotal;

    private void QuizNoSounds()
    {
        if (_quizNoLeft <= 0) return;
        int elapsed = _quizNoTotal - _quizNoLeft;
        if (_quizNoMode == 0 && elapsed == 8 + 8 + 0x30 + 8) _game.Platform.Sound.PlayEffect(0x7C, 0);
        else if (_quizNoMode != 0 && elapsed == 8) _game.Platform.Sound.PlayEffect(0x7C, _quizNoMode == 1 ? 0 : 1);
    }

    /// <summary>JQuizMainSubScreenPlate 0x021548D8: one answer per question for the local player.</summary>
    private void PollAnswer()
    {
        QuizNoSounds();
        if (!_answersOn || _answer >= 0) return;
        var input = _game.Platform.Input;
        int choice = -1;
        if ((input.Trigger & PadButtons.X) != 0) choice = 0;
        else if ((input.Trigger & PadButtons.Y) != 0) choice = 1;
        else if ((input.Trigger & PadButtons.A) != 0) choice = 2;
        else if ((input.Trigger & PadButtons.B) != 0) choice = 3;
        else if (input.TouchTrigger && input.TouchX > 4 && input.TouchX < 0xFB)
        {
            for (int i = 0; i < 4; i++)
                if (input.TouchY >= i * 0x2F + 5 && input.TouchY <= i * 0x2F + 0x2A) { choice = i; break; }
        }
        if (choice < 0) return;
        _answer = choice;
        _game.Platform.Sound.PlayEffect(0x78, 0xB);
    }

    /// <summary>JQuizMainSinglePause: up/down ring 0x0215912C, decide 0x02159184, B 0x0215921C, Start
    /// (hidden widget, index 0) 0x02159184.</summary>
    private void PollPause()
    {
        if (_main != Main.PauseMenu || _pauseSelection >= 0) return;
        var trg = _game.Platform.Input.Trigger;
        var sound = _game.Platform.Sound;
        if ((trg & PadButtons.Up) != 0) _pauseFocus = _pauseFocus < 1 ? 2 : _pauseFocus - 1;
        else if ((trg & PadButtons.Down) != 0) _pauseFocus = _pauseFocus < 2 ? _pauseFocus + 1 : 0;
        if ((trg & PadButtons.B) != 0) { sound.PlayEffect(0x78, 1); _pauseSelection = 0; }
        else if ((trg & PadButtons.Start) != 0) { sound.PlayEffect(0x78, 0); _pauseSelection = 0; }
        else if ((trg & PadButtons.A) != 0) { sound.PlayEffect(0x78, 0); _pauseSelection = _pauseFocus; }
    }

    /// <summary>0x02159D78 up to its one-frame wait: answers off, question text off.</summary>
    private void NextQuestionA()
    {
        _answersOn = false;
        _questionVisible = false;
        _main = Main.NextFrame;
    }

    /// <summary>0x02159D78 after the wait.</summary>
    private void NextQuestionB()
    {
        TotalTime += QuestionFrames - TimeLeft;                    // FUN_0214F968
        QuestionIndex++;                                           // FUN_0214F65C
        if (QuestionIndex >= _roundLength)                         // FUN_0214F6A0
        {
            _game.Platform.Sound.PlayEffect(0x7C, 6);              // FUN_0215692C
            _game.Platform.Sound.FadeOutMusic(7);                  // FUN_0207367C(7)
            _hold = EndWaitFrames;
            _main = Main.EndWait;
        }
        else
        {
            TimeLeft = QuestionFrames;
            StartQuizNo(QuestionIndex == _roundLength - 1 ? 2 : 1); // FUN_0214F678
            _main = Main.WaitQuizNo;
        }
        if (_musicAfterNext) { _musicAfterNext = false; _game.PlayMusic(7, 0); }   // 0x02159F7C selection 0
    }

    private void PrepareQuestion()
    {
        var question = _data.Questions[_round[QuestionIndex]];
        _illustration = JQuizImage.Load(_resources, question.Image); // 0x021537A4
        for (int i = 0; i < 4; i++)
        {
            var q = new TextCanvas(_quizFont, 224, 16) { PaletteIndex = 6 };
            q.Print(question.Lines[i]);
            _questionText[i] = q;
            var a = new TextCanvas(_quizFont, 224, 32) { PaletteIndex = 6 };
            a.Print(question.Answers[_answerOrder[i]]);
            _answerText[i] = a;
        }
    }

    // ----------------------------------------------------------------- drawing

    private void AddNativeActors(string archivePath, int group, IReadOnlyList<(int Id, int X, int Y)> placements)
    {
        var archive = new AlarArchive(_resources.Read(archivePath));
        var texture = archive.Find(group, (byte)'@') ??
            throw new InvalidDataException($"Missing quiz sprite group 0x{group:X6}");
        var animation = archive.Find(group, (byte)'A') ??
            throw new InvalidDataException($"Missing quiz animation group 0x{group:X6}");
        var bank = new DstxBank(archive.Read(texture));
        var motions = new AlmtMotionSet(archive.Read(animation));
        foreach (var (id, x, y) in placements)
            _nativeActors.Add(new SpriteActor(bank, motions, id) { X = x, Y = y });
    }

    private void Draw()
    {
        var top = _game.Platform.TopScreen;
        var bottom = _game.Platform.BottomScreen;
        top.Clear(0xFF000000);
        bottom.Clear(0xFF000000);
        _topBackground?.Draw(top);
        _bottomBackground?.Draw(bottom);
        foreach (var actor in _nativeActors)
            actor.Draw(_nativeActorsOnBottom ? bottom : top);
        if (_sub == Sub.Result) DrawResult(top, bottom);
        if (_sub == Sub.Main && _questionVisible && CurrentQuestion is not null)
        {
            _illustration?.Draw(top);                               // DTX at (8, 50), 0x021537A4
            for (int i = 0; i < 4; i++)
            {
                _questionText[i]?.Draw(top, _illustration is null ? 16 : 112, 64 + 16 * i);
                _answerText[i]?.Draw(bottom, 24, 16 + 48 * i);
            }
        }
    }
}
