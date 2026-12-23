using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov04;

/// <summary>The top screen that the results of single play (0x0215ABA8) and of the battle (0x0215CF24) share: the frame
/// jquiz/result00, which comes in from the left in 8 frames, and a group that follows from the right with the win / lose plate
/// (JQuizResultWinLosePlate 0x0215A400), the score (0x0215A8A0) and the J Power graph (0x0215AACC).</summary>
public abstract class JQuizResultPage : JQuizPage
{
    protected readonly Stage Top = new();
    protected readonly JQuizBank Sprites;
    protected readonly Widget Group;                                                  // +0x50
    protected bool Started;
    private readonly TileBackground _frame, _plate;
    private readonly JQuizBank _plateBank;
    private readonly PaletteAnimation[] _colours;
    private readonly SpriteWidget? _full;                                             // every point there is
    private readonly Ov06.BattleLayerBuffer _bg1 = new(), _sprite = new();
    private JQuizSlide _frameSlide = new(-0x100, 0, 8), _groupSlide = new(0x100, 0, 8, 8), _fullKeys = new(0, 0, 0, 0x18);

    public int Score { get; }

    protected JQuizResultPage(JusGame game, JQuizTables tables, bool win, int score, bool full, IReadOnlyList<int> jpower, int graphY, params string[] archives)
        : base(game, archives)
    {
        Score = score;
        _frame = new TileBackground(DsigImage.Load(Res, "jquiz/result00.dig"), AltmMap.Load(Res, "jquiz/result00.atm"));
        string name = win ? "jquiz/q_win00" : "jquiz/q_loss00";
        _plate = new TileBackground(DsigImage.Load(Res, name + ".dig"), AltmMap.Load(Res, name + ".atm"));
        _plateBank = new JQuizBank(Res, win ? "jquiz/q_win_obj_3d.aar" : "jquiz/q_loss_obj_3d.aar", 0x880000);
        _colours = win
            ? [new(_plate.Image, 1, 2, 0) { P17 = 0x10, P16 = 1 }, new(_plateBank.Bank.Texture, 1, 0xB, 0) { P17 = 8, P16 = 2 }]
            : [new(_plateBank.Bank.Texture, 1, 6, 0) { P17 = 8, P16 = 1 }];

        Sprites = new JQuizBank(Res, "jquiz/result_obj_a_3d.aar", 0x830000);
        Group = Top.Add(new Widget { X = 0x100 << 12, Visible = false });
        Sprites.Sprite(Group, 3, 0x80, 0x3B, 0x80);
        var number = Group.Add(new JQuizScoreDisplay(Sprites, 3, 4, 0x10, 0x18) { DrawPrio = 0x6E << 12 });
        number.SetPixelPosition(0xC0, 0x70);
        number.SetTarget(score);
        number.SetUnit(0xE, 0x20, 0x10, 0, 0);
        if (full) _full = Sprites.Sprite(Group, 0xF, 0xD0, 0x50, 0x6D, visible: false);
        var graph = Sprites.Sprite(Group, 0x10, 0xA0, graphY, 0x80);
        for (int i = 0; i < tables.JPowerGraph.Length; i++)
        {
            var n = graph.Add(new JQuizScoreDisplay(Sprites, 3, 0x11, 0xB, 0xE) { DrawPrio = 0x7F << 12 });
            n.SetPixelPosition(tables.JPowerGraph[i].X, tables.JPowerGraph[i].Y);
            n.SetTarget(jpower[i]);
        }
    }

    /// <summary>The end handler of the group's flag 0x10. A group keeps the flag until the motions of its children are over,
    /// so the sign for a full score (its "Disp" key is at 0x18) holds it back.</summary>
    protected bool GroupEnded => _groupSlide.Ended && (_full is null || _fullKeys.Ended);

    protected override void Step()
    {
        if (Started)
        {
            _frameSlide.Step();
            _groupSlide.Step();
            (Group.X, Group.Visible) = (_groupSlide.Value, _groupSlide.Shown);
            if (_full is not null)
            {
                _fullKeys.Step();
                _full.Visible = _fullKeys.Shown;
            }
        }
        foreach (var c in _colours) c.Update();
        Top.Update();
    }

    /// <summary>Base, result00, the win / lose map (BG1) and the 3D sprites. The big sprite of the plate has alpha 0x800 and
    /// is mixed with BG1 only (0x0215A7DC: second target BG1).</summary>
    protected override void DrawTop(IScreen screen)
    {
        base.DrawBase(screen);
        if (Started) _frame.DrawAt(screen, _frameSlide.Pixel, 0x10);
        if (Group.Visible)
        {
            int x = Group.X >> 12;
            _bg1.Clear(0);
            _plate.DrawAt(_bg1, x, 0);
            _sprite.Clear(0);
            _plateBank.Draw(_sprite, 0, x + 0x80, 0x38);
            var px = screen.Pixels;
            for (int i = 0; i < _bg1.Data.Length; i++)
            {
                uint map = _bg1.Data[i], sprite = _sprite.Data[i];
                if (sprite != 0) px[i] = map != 0 ? ResultScreenCompositor.AlphaBlend(sprite, map, 8, 8) : sprite;
                else if (map != 0) px[i] = map;
            }
        }
        Top.Draw(screen);
    }
}

/// <summary>
/// Dispatch 4, JQuizResultSinglePlay_Add_Core 0x0215ABA8 (JQuizResultSinglePlay.cpp; ARM code, not a function in the export):
/// right answers, J Power and time on the top screen, the buttons "new round" and "top" on the touch screen.
/// <para>Task 0x0215BFC4: the fade, then the frame and the group come in. With a new record the banner 0x28 opens at frame
/// 0x1E and the text 0x29 runs through it; SE 0x7C/7 after 0x22 frames. The next step waits for +0xB6, which the group sets
/// when it has arrived (0x0215BFB0), or with a record the text when it has left the screen (the group's handler is
/// 0x0215BFAC then, which does nothing). Then the back plate comes in (picture table 0x0216055C) and after it the buttons,
/// whose end handler 0x0215BC3C focuses the first one.</para>
/// </summary>
public sealed class JQuizSingleResultPage : JQuizResultPage
{
    public const int RecordWait = 0x22;
    private static readonly (int Frame, int Value)[] BannerScale = [(0x1E, 0), (0x22, 0x1000), (0x5A, 0x1000), (0x5E, 0)];
    private static readonly (int Frame, int Value)[] TextX = [(0x22, -0x38000), (0x26, 0x80000), (0x56, 0x80000), (0x5A, 0x138000)];

    private readonly Action _addJPower;
    private readonly JQuizBackPlate _back;
    private readonly Widget _buttonGroup;                                             // +0x54
    private readonly SpriteWidget[] _buttons = new SpriteWidget[2];
    private readonly SpriteWidget _cursor;
    private readonly SpriteWidget? _banner, _text;
    private readonly FocusFollow<SpriteWidget> _follow = new();
    private JQuizSlide _buttonSlide = new(0x100, 0, 8);
    private int _time;

    /// <param name="jpower">The six J Power slots (common work +0x20).</param>
    /// <param name="addJPower">FUN_0214F984.</param>
    public JQuizSingleResultPage(JusGame game, JQuizTables tables, int item, int correct, int time, bool record, IReadOnlyList<int> jpower, Action addJPower)
        : base(game, tables, correct != 0, correct, correct == (tables.QuestionCounts[item] & 0xFF), jpower, 0x90)
    {
        _addJPower = addJPower;
        Sprites.Sprite(Top.Root, item, 0x80, 0, 0x70);                                // 0x0214E4E8
        var name = NameText(0, 0x6E);
        name.SetPixelPosition(0x18, 0x5C);
        name.Set(game.Globals.Save.Image.Data.AsSpan(0xAB8, 20));                     // FUN_02071F08
        Group.Add(name);
        Sprites.Sprite(Group, 0x27, 0x58, 0x6A, 0x80);
        var total = Sprites.Sprite(Group, 0x1B, 0xA0, 0xB0, 0x80).Add(new JQuizTime(Sprites, 0x1C, -1, 0x26, 10, 0xC, 5) { DrawPrio = 0x6F << 12 });
        total.SetPixelPosition(0x43, 6);
        total.Set(time);
        if (record)
        {
            _banner = Sprites.Sprite(Group, 0x28, 0x80, 0x3C, 2, visible: false);
            _text = Sprites.Sprite(Group, 0x29, 0x80, 0x3C, 1, visible: false);
        }

        _back = Stage.Add(new JQuizBackPlate(Res, tables.ResultPictures[item]));
        _buttonGroup = Stage.Add(new Widget { X = _buttonSlide.Value, Visible = false });
        for (int i = 0; i < 2; i++)
        {
            _buttons[i] = _back.Bank.Sprite(_buttonGroup, 0xB + i, 0xA8, 0x50 + 0x20 * i, 0x80);
            _buttons[i].TouchBox = (-0x38, -0x10, 0x38, 0x10);
        }
        _cursor = _back.Bank.Sprite(Stage.Root, 0xD, 0, 0, 0x7F, visible: false);     // the focus skin 0x0215BE78
        Glows.Add(new PaletteAnimation(_back.Bank.Bank.Texture, 0x21, 2, 5) { P16 = 0x7FFF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 });
        Game.Fade.Start(FadeKind.FromBlack, 1);
        Run(Main(record));
    }

    /// <summary>The focused button, −1 = none yet.</summary>
    public int Focus { get; private set; } = -1;
    public bool TakesButtons => InputOn && Focus >= 0;

    private bool Arrived => _text is null ? GroupEnded : _time > TextX[^1].Frame;     // +0xB6

    /// <summary>0x0215BFC4.</summary>
    private IEnumerable<int> Main(bool record)
    {
        foreach (int f in Fade()) yield return f;
        InputOn = true;
        Started = true;
        if (record)
        {
            foreach (int f in Frames(RecordWait)) yield return f;
            Game.Platform.Sound.PlayEffect(0x7C, 7);
        }
        while (!Arrived) yield return 0;
        _back.Start();
        while (!_back.Done) yield return 0;
        _buttonGroup.Visible = true;
        while (!_buttonSlide.Ended) yield return 0;
        SetFocus(0);                                                                  // 0x0215BC3C
    }

    private void SetFocus(int button)
    {
        Focus = button;
        _follow.Request(_buttons[button]);
    }

    protected override void Step()
    {
        base.Step();
        if (Started) StepRecord();
        if (_buttonGroup.Visible)
        {
            _buttonSlide.Step();
            _buttonGroup.X = _buttonSlide.Value;
        }
        _follow.Update((button, _) =>                                                 // 0x0215BED0
        {
            if (_cursor.Visible) Effect(Game, 3);
            (_cursor.X, _cursor.Y) = button.WorldPosition;
            _cursor.Visible = true;                                                   // 0x0215BF4C
        });
    }

    private void StepRecord()
    {
        _time++;
        if (_banner is null || _text is null) return;
        _banner.Visible = _time >= BannerScale[0].Frame && _time < BannerScale[^1].Frame;
        _banner.Actor.ScaleY = At(BannerScale, _time) / 4096.0;                       // "Scale.y"
        _text.Visible = _time >= TextX[0].Frame && _time < TextX[^1].Frame;
        _text.X = At(TextX, _time);                                                   // "Position.x"
    }

    private static int At((int Frame, int Value)[] keys, int time)
    {
        if (time <= keys[0].Frame) return keys[0].Value;
        for (int i = 1; i < keys.Length; i++)
            if (time < keys[i].Frame) return LinearInterpolator.Vector(keys[i - 1].Value, keys[i].Value, time, keys[i - 1].Frame, keys[i].Frame);
        return keys[^1].Value;
    }

    protected override bool Touch(int x, int y)
    {
        if (Focus < 0) return false;
        int hit = Array.FindIndex(_buttons, b => b.Contains(x, y));
        if (hit < 0) return false;
        if (hit == Focus) Press();
        else SetFocus(hit);
        return true;
    }

    protected override void Keys(uint trigger, uint repeated)
    {
        if (Focus < 0) return;
        if ((repeated & (uint)PadButtons.Down) != 0) SetFocus(Focus < 1 ? Focus + 1 : 0);    // 0x0215BE00
        else if ((repeated & (uint)PadButtons.Up) != 0) SetFocus(Focus > 0 ? Focus - 1 : 1);
        else if ((trigger & (uint)PadButtons.A) != 0) Press();
    }

    /// <summary>0x0215BC6C.</summary>
    private void Press()
    {
        Effect(Game, 0);
        _addJPower();
        Close(Focus == 0 ? 2 : 1);
    }

    protected override void DrawBottom(IScreen screen) => _back.DrawMap(screen);
    public override void OnCommMessage(CommMessage message) { }
}

/// <summary>
/// Dispatch 8, JQuizResultMultiPlay_Add 0x0215CF24: this player's place, points and J Power on the top screen, the table of
/// all players (<see cref="ResultRankPanel"/> with 2) on the bottom one. The OK button of any player takes everybody back to
/// the rules (message 0x3F3F, task 0x0215D988, next = 5).
/// </summary>
public sealed class JQuizBattleResultPage : JQuizResultPage
{
    private readonly Action _addJPower;
    private bool _ok;                                                                 // +0xD0

    public ResultRankPanel Rank { get; }

    /// <param name="jpower">The six J Power slots (common work +0x20).</param>
    /// <param name="addJPower">FUN_0214F984, when the screen ends.</param>
    public JQuizBattleResultPage(JusGame game, JQuizTables tables, int local, IReadOnlyList<int> jpower, Action addJPower)
        : base(game, tables, RankOf(game, local) == 0, PointsOf(game, local), PointsOf(game, local) == 100, jpower, 0xA4, "Common/button.aar")
    {
        _addJPower = addJPower;
        var b = new JQuizBank(Res, "jquiz/com_result_obj_a_3d.aar", 0x838000);
        b.Sprite(Top.Root, 0, 0x80, 0, 0x70);                                         // 0x0214E4E8
        b.Sprite(Group, local + 1, 0x30, 0x64, 0x80);
        b.Sprite(Group, RankOf(game, local) + 5, 0x60, 0x64, 0x80);
        b.Sprite(Group, 0xA, 0x84, 0x64, 0x80);
        b.Sprite(Group, 9, 0x85, 0x88, 0x80);

        Rank = new ResultRankPanel(game, 2, _ => (int)Comm.Role);                     // ResultRank_Create(2) 0x0215C0C0
        AddOk(() =>                                                                   // 0x0215D824
        {
            Effect(Game, 0);
            if (Comm.IsHost) _ok = true;
            Comm.SendCustom(0x3F3F, new byte[2]);
        });
        Comm.SetWindow(this);
        Game.Fade.Start(FadeKind.FromBlack, 1);
        Run(Main());
    }

    private static int RankOf(JusGame game, int player) => game.Globals.Stage.S8(0x0A + player);
    private static int PointsOf(JusGame game, int player) => game.Globals.Stage.Raw[0x16 + 2 * player];

    /// <summary>0x0215D988.</summary>
    private IEnumerable<int> Main()
    {
        foreach (int f in Fade()) yield return f;
        InputOn = true;
        Started = true;
        Rank.Play();                                                                  // 0x0215CBAC
        while (!GroupEnded) yield return 0;                                           // +0xB5, 0x0215D974
        while (!_ok) yield return 0;
        Close(5);
    }

    /// <summary>0x0215D8E8.</summary>
    public override void OnCommMessage(CommMessage m)
    {
        if (m.Id == CommMessageId.Error) Abort();
        if (m.Id != CommMessageId.Custom || m.Code != 0x3F3F) return;
        _ok = true;
        if (Comm.IsHost) Comm.SendCustom(0x3F3F, new byte[2]);
    }

    protected override void Step()
    {
        if (Game.Comm.IsDisconnected)                                                 // 0x0215D8A8
        {
            Game.Comm.ClearDisconnected();
            Comm.RaiseError();
            Abort();
        }
        base.Step();
        Rank.Update();
    }

    protected override void DrawBase(IScreen screen) => Rank.Draw(screen);

    protected override IEnumerable<int> BeforeFade()
    {
        _addJPower();                                                                 // 0x0215D738
        return Frames(4);
    }

    protected override IEnumerable<int> BeforeAbort() => BeforeFade();
    protected override void End() => Comm.SetWindow(null);
}
