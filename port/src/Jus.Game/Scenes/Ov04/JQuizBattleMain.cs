using Jus.Game.Assets;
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
public sealed class JQuizBattleMain : INetScene
{
    private enum Step { Wait, Begin, NumberSign, PlateIn, Answer, AnswerSign, TimeUp, Judged, Rolling, NobodyRight, Next, End }

    public const int QuestionFrames = 600, StartFrames = 10, EndFrames = 0x3C;
    private const int Top = 0, Bottom = 1;                                            // widget layers

    private readonly JusGame _game;
    private readonly JQuizData _data;
    private readonly JQuizTables _tables;
    private readonly JQuizWriter _writer;
    [SharedInSnapshots] private readonly short[] _round;
    private readonly int _players, _local;
    private readonly bool _secret;

    private readonly InputState[] _input;
    private Step _step;
    private int _wait;
    private int[] _mix = [0, 1, 2, 3];
    private readonly int[] _answer = [-1, -1, -1, -1], _used = new int[4], _score = new int[4];   // JQuizMainBattleInfo 0x0215EEC8
    private bool _timerOn, _timeout;

    private readonly Stage _stage = new();
    private readonly TileBackground _base, _question;
    private readonly JQuizTimeGauge _gauge;
    private readonly JQuizTimePlate _timePlate;
    private readonly JQuizTimeGlow _glow;
    private readonly JQuizNumberSign _numberSign;
    private readonly JQuizResultSign _resultSign;
    private readonly JQuizAnswerSign _answerSign;
    private readonly JQuizMultiScore _multiScore;
    private readonly JQuizAnswerPlate _plate;
    private readonly JQuizPlayerMarks _marks;
    private readonly SpriteWidget _waitSprite;
    private JQuizQuestionView? _view;
    private bool _viewShown, _questionDark;
    private int? _lightRow;                                                           // the answer mask: this row stays lit, −1 = none
    private int _counter;
    [SharedInSnapshots] private readonly Ov06.BattleLayerBuffer _layer = new();

    public bool Finished { get; private set; }
    public bool CommunicationError { get; set; }
    public int QuestionIndex { get; private set; }
    public int TimeLeft { get; private set; } = QuestionFrames;
    /// <summary>Common work +0x1C.</summary>
    public int TotalTime { get; private set; }
    public int ScoreOf(int player) => _score[player];
    /// <summary>Answers are taken now.</summary>
    public bool TakesAnswers => _step == Step.Answer && _plate.Open;
    public int AnswerOf(int player) => _answer[player];
    /// <summary>The row of the right answer (0x02153368).</summary>
    public int RightRow => Array.IndexOf(_mix, 0);

    public JQuizBattleMain(JusGame game, JQuizData data, JQuizTables tables, JQuizWriter writer, short[] round, int players, int local, bool secret)
    {
        (_game, _data, _tables, _writer, _round, _players, _local, _secret) = (game, data, tables, writer, round, players, local, secret);
        _input = new InputState[players];
        var res = writer.Resources;
        _base = JQuizScene.BaseBackground(res);                                       // JQuizCmn_BaseBG_Create 0x0214E204
        _question = new TileBackground(DsigImage.Load(res, "jquiz/quiz00.dig"), AltmMap.Load(res, "jquiz/quiz00.atm"));
        var answers = new TileBackground(DsigImage.Load(res, "jquiz/quiz00_b.dig"), AltmMap.Load(res, "jquiz/quiz00_b.atm"));
        var a = new JQuizBank(res, "jquiz/quiz_obj_a_3d.aar", 0x810000);
        var b = new JQuizBank(res, "jquiz/quiz_obj_b_2d.aar", 0x820000);
        var c = new JQuizBank(res, "jquiz/com_quiz_obj_3d.aar", 0x818000);
        var root = _stage.Root;
        a.Sprite(root, 0x3C, 0xD4, 0x0D, 0x74);
        _gauge = root.Add(new JQuizTimeGauge(a, tables));
        _timePlate = root.Add(new JQuizTimePlate(a, tables));
        _glow = new JQuizTimeGlow(_question.Image);
        var belt = root.Add(new JQuizBlackBelt(a));
        _numberSign = root.Add(new JQuizNumberSign(game, a, belt));
        root.Add(new JQuizNumberSign.Corner(a, _numberSign, plate: true));
        root.Add(new JQuizNumberSign.Corner(a, _numberSign, plate: false));
        _resultSign = root.Add(new JQuizResultSign(a));
        _answerSign = root.Add(new JQuizAnswerSign(c, tables));
        _multiScore = new JQuizMultiScore(c, tables, players, local, root);
        _plate = new JQuizAnswerPlate(b, tables, answers, root, Bottom);
        _marks = new JQuizPlayerMarks(b, local, root, Bottom);
        _waitSprite = b.Sprite(root, 0xB, 0xC0, 0xB4, 0x20, Bottom, false);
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

    private int Hundredths => TimeLeft * 100 / 60;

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

    /// <summary>0x0215F8EC.</summary>
    private void ShowTime()
    {
        _gauge.Set(Hundredths);
        _timePlate.Set(Hundredths);
        _glow.Set(Hundredths);
    }

    // ----------------------------------------------------------------- what is shown

    /// <summary>What moves by itself; before the machines run in step the scene calls this and <see cref="Draw"/>.</summary>
    public void Animate()
    {
        _counter++;                                                                   // 0x0214E168
        _plate.Update();
        _multiScore.Update();
        _glow.Update();
        _stage.Update();
    }

    /// <summary>FUN_0214DCD4: top BG3 the base, BG2 the question's frame, BG1 its text, BG0 the 3D sprites; bottom the same
    /// with OBJ sprites. The question mask (0x02155410) darkens BG1, BG2 and OBJ inside a window, the answer mask (0x0215561C)
    /// BG1 and BG2 outside the lit row, both by 8 / 16.</summary>
    public void Draw()
    {
        var top = _game.Platform.TopScreen;
        var bottom = _game.Platform.BottomScreen;
        (_base.ScrollX, _base.ScrollY) = (-(_counter >> 2), _counter >> 2);
        _base.Draw(top);
        _layer.Clear(0);
        _question.DrawOver(_layer);
        if (_viewShown) _view!.DrawTop(_layer);
        Merge(top, (x, y) => _questionDark && x is >= 9 and < 0xF7 && y is >= 0x1F and < 0x91);
        _stage.Draw(top, Top);
        if (_viewShown) _view!.DrawSecret(top);

        _base.Draw(bottom);
        _layer.Clear(0);
        _plate.Draw(_layer);
        if (_viewShown) _view!.DrawBottom(_layer);
        Merge(bottom, (_, y) => _lightRow is { } row && (row < 0 || y < row * 0x30 || y >= (row + 1) * 0x30));
        _stage.Draw(bottom, Bottom);
    }

    private void Merge(IScreen screen, Func<int, int, bool> dark)
    {
        var px = screen.Pixels;
        for (int i = 0; i < _layer.Data.Length; i++)
        {
            uint c = _layer.Data[i];
            if (c == 0) continue;
            px[i] = dark(i % IScreen.Width, i / IScreen.Width) ? Half(c) : c;
        }
    }

    /// <summary>The colour effect "darker" with EVY = 8 on 5-bit channels: c − c · 8 / 16.</summary>
    private static uint Half(uint c)
    {
        uint Ch(int s) { uint v = c >> s + 3 & 0x1F; v -= v * 8 >> 4; return v << 3 | v >> 2; }
        return 0xFF000000 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }
}
