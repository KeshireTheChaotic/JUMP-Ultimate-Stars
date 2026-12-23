using Jus.Game.Engine;
using Jus.Game.Net;

namespace Jus.Game.Scenes.Ov04;

/// <summary>
/// The questions of the J Quiz battle, JQuizMainMultiPlay_Add 0x0215F194 (overlay 4, dispatch 7), from the moment every
/// machine runs in step: tasks 0x0215FA28 … 0x02160210 and the timer 0x02160250. <see cref="JQuizScene"/> does what comes
/// before (seed, start signal) and after (points to the stage work).
/// <para>It runs under a <see cref="RollbackSession"/> in place of the original's lockstep, so it refers to nothing that must
/// not be rolled back: not to the scene, the session or the platform.</para>
/// <para>Order of a frame: the answers of the players (0x021548D8), the main task (prio 0x80000), the timer (0x81000), then
/// the displays.</para>
/// </summary>
public sealed class JQuizBattleMain : JQuizQuestions, INetScene
{
    private enum Step { Wait, Begin, NumberSign, PlateIn, Answer, AnswerSign, TimeUp, Judged, Rolling, NobodyRight, Next, End }

    public const int StartFrames = 10, EndFrames = 0x3C;

    private readonly JQuizData _data;
    [SharedInSnapshots] private readonly short[] _round;
    private readonly int _players, _local;
    private readonly bool _secret;

    private readonly InputState[] _input;
    private Step _step;
    private int _wait;
    private int[] _mix = [0, 1, 2, 3];
    private readonly int[] _answer = [-1, -1, -1, -1], _used = new int[4], _score = new int[4];   // JQuizMainBattleInfo 0x0215EEC8
    private bool _timerOn, _timeout;

    private readonly JQuizAnswerSign _answerSign;
    private readonly JQuizMultiScore _multiScore;
    private readonly JQuizPlayerMarks _marks;
    private readonly SpriteWidget _waitSprite;

    public bool Finished { get; private set; }
    public bool CommunicationError { get; set; }
    public int QuestionIndex { get; private set; }
    /// <summary>Common work +0x1C.</summary>
    public int TotalTime { get; private set; }
    public int ScoreOf(int player) => _score[player];
    /// <summary>Answers are taken now.</summary>
    public bool TakesAnswers => _step == Step.Answer && _plate.Open;
    public int AnswerOf(int player) => _answer[player];
    /// <summary>The row of the right answer (0x02153368).</summary>
    public int RightRow => Array.IndexOf(_mix, 0);

    public JQuizBattleMain(JusGame game, JQuizData data, JQuizTables tables, JQuizWriter writer, short[] round, int players, int local, bool secret)
        : base(game, tables, writer)
    {
        (_data, _round, _players, _local, _secret) = (data, round, players, local, secret);
        _input = new InputState[players];
        var c = new JQuizBank(writer.Resources, "jquiz/com_quiz_obj_3d.aar", 0x818000);
        var root = _stage.Root;
        _bankA.Sprite(root, 0x3C, 0xD4, 0x0D, 0x74);
        _answerSign = root.Add(new JQuizAnswerSign(c, tables));
        _multiScore = new JQuizMultiScore(c, tables, players, local, root);
        _marks = new JQuizPlayerMarks(_bankB, local, root, Bottom);
        _waitSprite = _bankB.Sprite(root, 0xB, 0xC0, 0xB4, 0x20, Bottom, false);
    }

    // ----------------------------------------------------------------- INetScene

    public void RunNetFrame(ReadOnlySpan<NetInput> inputs, bool draw)
    {
        if (CommunicationError) Finished = true;                                      // 0x0216035C, message 0x70000007
        for (int p = 0; p < _players; p++) _input[p] = inputs[p].After(_input[p]);
        if (!Finished) Update();
        Animate();
        if (draw) Draw();
    }

    public ulong SyncHash()
    {
        ulong h = 0xCBF29CE484222325;
        void Add(ulong v) { h = (h ^ v) * 0x9E3779B97F4A7C15; h ^= h >> 29; }
        Add(_game.BattleRandom.StateWord);
        Add((ulong)_step);
        Add((ulong)_wait);
        Add((ulong)QuestionIndex);
        Add((ulong)(ushort)_round[Math.Min(QuestionIndex, _round.Length - 1)]);       // the round came from the host as messages
        Add((ulong)TimeLeft);
        Add((ulong)TotalTime);
        for (int p = 0; p < _players; p++) { Add((uint)_answer[p]); Add((uint)_used[p]); Add((uint)_score[p]); }
        return h;
    }

    // ----------------------------------------------------------------- the tasks

    private void Update()
    {
        var sound = _game.Platform.Sound;
        for (int p = 0; p < _players; p++)
            if (_plate.Take(p, _input[p]) && p == _local)
            {
                sound.PlayEffect(0x78, 0xB);
                _plate.Mark(_plate.AnswerOf(p));
            }

        switch (_step)
        {
            case Step.Wait:                                                           // 0x0215FA28
                if (++_wait >= StartFrames) _step = Step.Begin;
                break;
            case Step.Begin:
                Array.Clear(_score);                                                  // FUN_0214F754
                _multiScore.Clear();
                _multiScore.Normal();
                TotalTime = 0;
                _game.PlayMusic(7, 0);
                _numberSign.Start(0, 0);
                _step = Step.NumberSign;
                break;
            case Step.NumberSign:                                                     // 0x0215FA88
                if (!_numberSign.Done) break;
                _mix = [.. JQuizRandom.ListRandomMix(_game.BattleRandom, 4, [0, 1, 2, 3], 4).Select(x => (int)x)];   // 0x021532F4
                _view = new JQuizQuestionView(_writer, _data.Questions[_round[QuestionIndex]], _mix, _secret);
                Array.Fill(_answer, -1);                                              // 0x0215EF24
                _plate.Enter();
                _step = Step.PlateIn;
                break;
            case Step.PlateIn:                                                        // 0x0215FAF4
                if (!_plate.Done) break;
                _viewShown = true;
                (_timerOn, _timeout, TimeLeft) = (true, false, QuestionFrames);
                _plate.OpenAnswers();
                _step = Step.Answer;
                break;
            case Step.Answer: Answers(); break;                                       // 0x0215FB94
            case Step.AnswerSign: if (_answerSign.Done) Judge(); break;               // 0x021601C0
            case Step.TimeUp: if (_resultSign.Done) Judge(); break;                   // 0x021601E8
            case Step.Judged:                                                         // 0x0216011C
                for (int p = 0; p < _players; p++)
                    if (_multiScore.Bubble(p).Up) _multiScore.SetScore(p, _score[p]);
                if (Enumerable.Range(0, _players).All(p => _multiScore.Bubble(p).Done) && _resultSign.Done) Leave();
                break;
            case Step.NobodyRight: if (_resultSign.Done) Leave(); break;              // 0x02160198
            case Step.Next: Next(); break;
            case Step.End:                                                            // 0x02160210
                if (++_wait >= EndFrames) Finished = true;
                break;
        }

        if (_timerOn) Timer();
    }

    private void Answers()
    {
        for (int p = 0; p < _players; p++)
        {
            if (_answer[p] >= 0 || _plate.AnswerOf(p) is not (>= 0 and var row)) continue;
            (_answer[p], _used[p]) = (row, 999 - Hundredths);                         // 0x0215EF48
            _multiScore.Answered(p);
            _marks.Add(p, row);
            if (p != _local) continue;
            _lightRow = row;
            _waitSprite.Visible = true;                                               // 0x0215EE78
        }
        if (_answer.AsSpan(0, _players).IndexOf(-1) < 0)                              // 0x0215EF58
        {
            _answerSign.Start();
            _waitSprite.Visible = false;
            _questionDark = true;
            StopAnswers();
            _step = Step.AnswerSign;
        }
        else if (_timeout)
        {
            _resultSign.Show(JQuizResultSign.TimeUp);
            _game.Platform.Sound.PlayEffect(0x7C, 5);
            _questionDark = true;
            StopAnswers();
            for (int p = 0; p < _players; p++) if (_answer[p] < 0) _multiScore.Wrong(p);
            _waitSprite.Visible = false;
            if (_answer[_local] < 0) _lightRow = -1;
            _step = Step.TimeUp;
        }
    }

    private void StopAnswers()
    {
        for (int p = 0; p < _players; p++) if (_answer[p] >= 0) _multiScore.Waiting(p);   // 0x0215FB50
        _timerOn = false;
        _glow.Off();
    }

    /// <summary>0x0215FEC4.</summary>
    private void Judge()
    {
        var sound = _game.Platform.Sound;
        int right = RightRow;
        _marks.ShowOthers();
        var winners = Enumerable.Range(0, _players).Where(p => _answer[p] == right).OrderBy(p => _used[p]).ToArray();
        if (winners.Length == 0)
        {
            _resultSign.Show(JQuizResultSign.Wrong);
            _questionDark = true;
            sound.PlayEffect(0x7C, 3);
            for (int p = 0; p < _players; p++) _multiScore.Wrong(p);
            _lightRow = right;
            _plate.ShowRightRow(right);
            _step = Step.NobodyRight;
            return;
        }
        bool mine = _answer[_local] == right;
        _resultSign.Show(mine ? JQuizResultSign.Right : JQuizResultSign.Wrong);
        sound.PlayEffect(0x7C, mine ? 2 : 3);
        for (int p = 0; p < _players; p++)
        {
            if (_answer[p] != right) { _multiScore.Wrong(p); continue; }
            int rank = winners.Count(q => _used[q] < _used[p]);                       // 0x0215EFC0: equal times share a rank
            _score[p] += _tables.Points[rank];                                        // FUN_0214F7E0
            _multiScore.Right(p, 2);
            _multiScore.Bubble(p).Start(rank, _used[p]);
        }
        for (int row = 0; row < 4; row++)
            if (Array.IndexOf(_answer, row, 0, _players) >= 0) _plate.ShowRowSign(row, row == right ? 2 : 1);
        if (mine) _plate.BlinkMarker();
        else
        {
            _lightRow = right;
            _plate.ShowRightRow(right);
        }
        _step = Step.Judged;
    }

    /// <summary>0x0215FDCC up to its wait of one frame.</summary>
    private void Leave()
    {
        _plate.Leave();
        _viewShown = false;
        _marks.Clear();
        _step = Step.Next;
    }

    private void Next()
    {
        _lightRow = null;
        TotalTime += QuestionFrames - TimeLeft;                                       // FUN_0214F968
        QuestionIndex++;
        if (QuestionIndex >= _round.Length)
        {
            _numberSign.ShowEnd();
            _game.Platform.Sound.FadeOutMusic(7);
            (_wait, _step) = (0, Step.End);
            return;
        }
        _questionDark = false;
        TimeLeft = QuestionFrames;
        ShowTime();
        _multiScore.Normal();
        _numberSign.Start(QuestionIndex == _round.Length - 1 ? 2 : 1, QuestionIndex);
        _step = Step.NumberSign;
    }

    /// <summary>0x02160250.</summary>
    private void Timer()
    {
        if (--TimeLeft < 1)
        {
            (_timeout, _timerOn) = (true, false);
            _plate.CloseAnswers();
        }
        else if (TimeLeft % 60 == 0 && TimeLeft / 60 < 5) _game.Platform.Sound.PlayEffect(0x7C, 4);
        ShowTime();
    }

    public override void Animate()
    {
        _multiScore.Update();
        base.Animate();
    }
}
