using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net;

namespace Jus.Game.Scenes.Ov04;

/// <summary>
/// The question screen that single play (JQuizMainSinglePlay_Add 0x021592B0) and the battle (JQuizMainMultiPlay_Add
/// 0x0215F194) build in the same way: FUN_0214DCD4's layers, the time displays, the signs, the question and the answer plate.
/// It holds no reference to the scene, so a rollback can save it.
/// </summary>
public abstract class JQuizQuestions
{
    public const int QuestionFrames = 600;
    protected const int Top = 0, Bottom = 1;                                          // widget layers

    protected readonly JusGame _game;
    protected readonly JQuizWriter _writer;
    protected readonly JQuizTables _tables;
    protected readonly Stage _stage = new();
    protected readonly JQuizBank _bankA, _bankB;
    protected readonly JQuizNumberSign _numberSign;
    protected readonly JQuizResultSign _resultSign;
    protected readonly JQuizTimeGlow _glow;
    protected readonly JQuizAnswerPlate _plate;
    protected JQuizQuestionView? _view;
    protected bool _viewShown, _questionDark;
    protected int? _lightRow;                                                         // the answer mask: this row stays lit, −1 = none
    private readonly TileBackground _base, _question;
    private readonly JQuizTimeGauge _gauge;
    private readonly JQuizTimePlate _timePlate;
    private int _counter;
    private readonly DsSurface _layer = new();

    protected JQuizQuestions(JusGame game, JQuizTables tables, JQuizWriter writer)
    {
        (_game, _tables, _writer) = (game, tables, writer);
        var res = writer.Resources;
        _base = JQuizScene.BaseBackground(res);                                       // JQuizCmn_BaseBG_Create 0x0214E204
        _question = new TileBackground(DsigImage.Load(res, "jquiz/quiz00.dig"), AltmMap.Load(res, "jquiz/quiz00.atm"));
        var answers = new TileBackground(DsigImage.Load(res, "jquiz/quiz00_b.dig"), AltmMap.Load(res, "jquiz/quiz00_b.atm"));
        _bankA = new JQuizBank(res, "jquiz/quiz_obj_a_3d.aar", 0x810000);
        _bankB = new JQuizBank(res, "jquiz/quiz_obj_b_2d.aar", 0x820000);
        var root = _stage.Root;
        _gauge = root.Add(new JQuizTimeGauge(_bankA, tables));
        _timePlate = root.Add(new JQuizTimePlate(_bankA, tables));
        _glow = new JQuizTimeGlow(_question.Image);
        var belt = root.Add(new JQuizBlackBelt(_bankA));
        _numberSign = root.Add(new JQuizNumberSign(game, _bankA, belt));
        root.Add(new JQuizNumberSign.Corner(_bankA, _numberSign, plate: true));
        root.Add(new JQuizNumberSign.Corner(_bankA, _numberSign, plate: false));
        _resultSign = root.Add(new JQuizResultSign(_bankA));
        _plate = new JQuizAnswerPlate(_bankB, tables, answers, root, Bottom);
    }

    public int TimeLeft { get; protected set; } = QuestionFrames;
    protected int Hundredths => TimeLeft * 100 / 60;

    /// <summary>0x02159930 / 0x0215F8EC.</summary>
    protected void ShowTime()
    {
        _gauge.Set(Hundredths);
        _timePlate.Set(Hundredths);
        _glow.Set(Hundredths);
    }

    /// <summary>What moves by itself; in the battle the scene calls this and <see cref="Draw"/> before the machines run in
    /// step.</summary>
    public virtual void Animate()
    {
        _counter++;                                                                   // 0x0214E168
        _plate.Update();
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
        Merge(top, _questionDark ? y => y is >= 0x1F and < 0x91 ? (9, 0xF7) : (0, 0) : null);
        _stage.Draw(top, Top);
        if (_viewShown) _view!.DrawSecret(top);

        _base.Draw(bottom);
        _layer.Clear(0);
        _plate.Draw(_layer);
        if (_viewShown) _view!.DrawBottom(_layer);
        Merge(bottom, _lightRow is { } row ? y => row < 0 || y < row * 0x30 || y >= (row + 1) * 0x30 ? (0, IScreen.Width) : (0, 0) : null);
        _stage.Draw(bottom, Bottom);
    }

    /// <summary>The layer over the screen; the colour effect "darker" with EVY = 8 applies to the columns [left, right) that
    /// <paramref name="dark"/> gives for a line.</summary>
    private void Merge(IScreen screen, Func<int, (int Left, int Right)>? dark)
    {
        if (dark is not null)
        {
            var bright = new uint[IScreen.Height * 4];
            for (int y = 0; y < IScreen.Height; y++)
            {
                var (left, right) = dark(y);
                (bright[y * 4], bright[y * 4 + 1]) = ((uint)left << 16, (uint)right | (uint)IScreen.Width << 16);
            }
            Gfx.Shade(_layer, Gfx.BlendLut(-8), except: bright);
        }
        Gfx.Merge(screen, _layer);
    }
}
