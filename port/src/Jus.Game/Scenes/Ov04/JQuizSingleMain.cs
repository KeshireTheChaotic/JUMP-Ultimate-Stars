using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov04;

/// <summary>
/// The questions of single play and of the story, JQuizMainSinglePlay_Add 0x021592B0 (overlay 4, dispatch 3 and, through
/// JQuizJGalaxyMode_Add 0x0215A128, dispatch 9).
/// <para>Order of a frame: the answer plate (0x021548D8) and the pause menu, the main task, the timer (0x0215A070), then the
/// displays. The main task's functions follow each other as in the original: a function that hands over to the next one runs it
/// in the next frame.</para>
/// <list type="bullet">
/// <item>An answer (0x02159AB8): the own row stays lit, the score plate shines, the timer stops; after 0x1E frames the
/// judgement. The last question of the story always counts as right.</item>
/// <item>Timeout (0x0215A070, 600 frames; SE 0x7C/4 on each of the last five seconds; held on the last question of the
/// story).</item>
/// <item>Start = pause, not in the story: the wrong sign for 0x28 frames, then <see cref="JQuizPauseMenu"/>; 0x02159F7C: 0 =
/// the question is given up (time 0), 1 = a new round, 2 = back to the top.</item>
/// <item>The end (0x02159ED0): after 0x3C frames the result (dispatch 4), or in the story the exit code 3 (no right answer) /
/// 2.</item>
/// </list>
/// </summary>
public sealed class JQuizSingleMain : JQuizQuestions
{
    private readonly JQuizData _data;
    private readonly Ov06.Mt19937 _rng;
    private readonly Func<short[]> _shuffle;
    private readonly bool _story, _secret;
    private readonly JQuizSingleScore _score;
    private readonly JQuizPauseMenu _pause;
    private readonly PadRepeat _pad = new();
    private readonly IEnumerator<int> _task;
    private int[] _mix = [0, 1, 2, 3];
    private bool _started, _answering, _timerOn, _timeout;

    /// <param name="shuffle">Quiz_Shuffle_Core, for a new round from the pause menu.</param>
    public JQuizSingleMain(JusGame game, JQuizData data, JQuizTables tables, JQuizWriter writer, Ov06.Mt19937 rng, short[] round,
        Func<short[]> shuffle, bool story, bool secret) : base(game, tables, writer)
    {
        (_data, _rng, Round, _shuffle, _story, _secret) = (data, rng, round, shuffle, story, secret);
        var root = _stage.Root;
        int icon = round.Length switch { 10 => 0x31, 0x1E => 0x32, 0x32 => 0x33, _ => -1 };
        if (icon >= 0) _bankA.Sprite(root, icon, 0xD4, 0x0D, 0x74);
        _score = new JQuizSingleScore(_bankA, writer.Small, game.Globals.Save.Image.Data.AsSpan(0xAB8, 20), root);
        _bankA.Sprite(root, 0x3B, 0x18, 0xA8, 0x78);
        _pause = new JQuizPauseMenu(game, writer.Resources, root, Bottom);
        ShowTime();
        _task = Play().GetEnumerator();
    }

    public short[] Round { get; private set; }
    public int QuestionIndex { get; private set; }
    public int CorrectAnswers { get; private set; }
    /// <summary>Common work +0x1C: the sum of 600 − time left over the questions (FUN_0214F968).</summary>
    public int TotalTime { get; private set; }
    /// <summary>What comes next: 4 the result, 1 the top; in the story 0 with <see cref="ExitCode"/>. Null while it runs.</summary>
    public int? Next { get; private set; }
    public int ExitCode { get; private set; }

    public bool TakesAnswers => _answering && _plate.Open;
    public int[] Mix => (int[])_mix.Clone();
    public bool Paused { get; private set; }
    public JQuizPauseMenu PauseMenu => _pause;
    public int ShownScore => _score.Shown;
    private bool LastQuestion => QuestionIndex == Round.Length - 1;                   // FUN_0214F678

    /// <summary>0x0215997C: the fade is over.</summary>
    public void Start() => _started = true;

    public void Update()
    {
        var input = _game.Platform.Input;
        uint repeated = (uint)input.Trigger | _pad.Update((uint)input.Held);
        if (_plate.Take(0, input))
        {
            _game.Platform.Sound.PlayEffect(0x78, 0xB);
            _plate.Mark(_plate.AnswerOf(0));
        }
        _pause.Input(input, repeated);
        if (Next is null) _task.MoveNext();
        if (_timerOn) Timer();
        Animate();
    }

    public override void Animate()
    {
        _score.Update();
        _pause.Update();
        base.Animate();
    }

    private IEnumerable<int> Play()
    {
        var sound = _game.Platform.Sound;
        while (!_started) yield return 0;
        yield return 0;
        bool again;
        do
        {
            again = false;
            CorrectAnswers = 0;                                                       // 0x021599A8
            _score.SetNow(0);
            TotalTime = 0;
            _game.PlayMusic(7, 0);
            _numberSign.Start(0, 0);
            for (; ; )
            {
                do yield return 0; while (!_numberSign.Done);                         // 0x021599F8
                _mix = [.. JQuizRandom.ListRandomMix(_rng, 4, [0, 1, 2, 3], 4).Select(x => (int)x)];   // 0x021532F4
                _view = new JQuizQuestionView(_writer, _data.Questions[Round[QuestionIndex]], _mix, _secret);
                _plate.Enter();
                do yield return 0; while (!_plate.Done);                              // 0x02159A5C
                _viewShown = true;
                (_timerOn, _timeout, TimeLeft) = (true, false, QuestionFrames);       // 0x0215A034
                _plate.OpenAnswers();
                _answering = true;

                bool paused = false;
                for (; ; )                                                            // 0x02159AB8
                {
                    yield return 0;
                    if (_plate.AnswerOf(0) is >= 0 and var row)
                    {
                        _lightRow = row;
                        _score.Answered();
                        StopTimer();
                        for (int i = 0; i < 0x1E; i++) yield return 0;                // 0x02159900
                        Judge(row);
                        break;
                    }
                    if (_timeout)
                    {
                        _resultSign.Show(JQuizResultSign.TimeUp);
                        sound.PlayEffect(0x7C, 5);
                        _questionDark = true;
                        _lightRow = RightRow;
                        _plate.ShowRightRow(RightRow);
                        StopTimer();
                        break;
                    }
                    if ((_game.Platform.Input.Trigger & PadButtons.Start) == 0 || _story) continue;
                    _resultSign.Show(JQuizResultSign.Wrong, 0x28);                    // 0x021574B8
                    _questionDark = true;
                    _plate.Leave();
                    _viewShown = false;
                    _lightRow = null;
                    sound.PlayEffect(0x7C, 3);
                    _score.EffectsOff();
                    StopTimer();
                    paused = Paused = true;
                    break;
                }
                _answering = false;
                do yield return 0; while (!_resultSign.Done);                         // 0x02159E58 / E80 / EA8 / F38

                int selection = 0;
                if (paused)
                {
                    sound.FadeOutMusic(7);
                    yield return 0;                                                   // 0x02158F6C
                    _pause.Open();
                    do yield return 0; while (_pause.Selection < 0);                  // 0x02159F7C
                    selection = _pause.Selection;
                    Paused = false;
                    if (selection == 0) TimeLeft = 0;
                }
                if (selection == 2)
                {
                    Next = 1;
                    yield break;
                }
                if (selection == 1)
                {
                    QuestionIndex = 0;                                                // FUN_0214F5DC
                    Round = _shuffle();
                    _questionDark = false;
                    TimeLeft = QuestionFrames;
                    ShowTime();
                    again = true;
                    yield return 0;
                    break;
                }

                _plate.Leave();                                                       // 0x02159D78
                _viewShown = false;
                yield return 0;
                _lightRow = null;
                TotalTime += QuestionFrames - TimeLeft;
                QuestionIndex++;
                bool over = QuestionIndex >= Round.Length;                            // FUN_0214F6A0
                if (over)
                {
                    _numberSign.ShowEnd();
                    sound.FadeOutMusic(7);
                }
                else
                {
                    _questionDark = false;
                    TimeLeft = QuestionFrames;
                    ShowTime();
                    _numberSign.Start(LastQuestion ? 2 : 1, QuestionIndex);
                }
                if (paused) _game.PlayMusic(7, 0);
                if (over) break;
            }
        } while (again);

        yield return 0;
        for (int i = 0; i < 0x3C; i++) yield return 0;                                // 0x02159ED0
        if (_story) ExitCode = CorrectAnswers == 0 ? 3 : 2;                           // FUN_0214CE80
        Next = _story ? 0 : 4;
    }

    private int RightRow => Array.IndexOf(_mix, 0);                                   // 0x02153368

    private void StopTimer()
    {
        _timerOn = false;                                                             // 0x0215A030
        _glow.Off();
    }

    private void Judge(int row)
    {
        var sound = _game.Platform.Sound;
        _questionDark = true;
        if (!(_story && LastQuestion) && row != RightRow)                             // 0x02153340
        {
            _resultSign.Show(JQuizResultSign.Wrong);                                  // 0x02157488
            sound.PlayEffect(0x7C, 3);
            _score.EffectsOff();
            _lightRow = RightRow;
            _plate.MarkWrong();
            _plate.ShowRowSign(row, 1);
            return;
        }
        _resultSign.Show(JQuizResultSign.Right);                                      // 0x02157458
        sound.PlayEffect(0x7C, 2);
        _score.Right(2);
        CorrectAnswers++;                                                             // FUN_0214F79C(1)
        _score.SetTarget(CorrectAnswers);
        _plate.BlinkMarker();
        _plate.ShowRowSign(row, 2);
    }

    /// <summary>0x0215A070.</summary>
    private void Timer()
    {
        if (!(_story && LastQuestion))
        {
            if (--TimeLeft < 1)
            {
                (_timeout, _timerOn) = (true, false);
                _plate.CloseAnswers();
            }
            else if (TimeLeft % 60 == 0 && TimeLeft / 60 < 5) _game.Platform.Sound.PlayEffect(0x7C, 4);
        }
        ShowTime();
    }
}
