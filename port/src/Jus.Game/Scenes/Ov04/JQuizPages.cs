using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Scenes.Ov04;

/// <summary>What the quiz's screens around the questions share: the pack archives, info/bg with jquiz/quiz_bg.ncl
/// (JQuizCmn_BaseBG_Create 0x0214E204), the fade in at the end of each *_Add and the end of the screen (input off, frames,
/// fade to black, the dispatch index of what comes next). A lost group ends the screen without a next one.</summary>
public abstract class JQuizPage : CommuPage, ICommWindow
{
    private IEnumerator<int>? _close;
    private bool _dark, _aborted;

    protected JQuizPage(JusGame game, params string[] archives)
        : base(game, ["jquiz/jquiz_pack.aar", "JArena/JArena.aar"], "jquiz/quiz_bg.ncl", archives) { }

    /// <summary>Controller +0x14 (FUN_0214CE74).</summary>
    public int Next { get; private set; }
    protected bool Closing => _close is not null || _aborted;
    protected CommWrappers Comm => Game.Comm.Wrappers;

    protected void Close(int next)
    {
        if (Closing) return;
        Next = next;
        InputOn = false;                                                              // 0x021B65BC
        _close = Run(CloseTask());
    }

    /// <summary>The group is lost: message 0x70000007, or a disconnect that the screen's watch task finds.</summary>
    protected void Abort()
    {
        if (_aborted) return;
        _aborted = true;
        Next = 0;
        InputOn = false;
        Stop(_close);
        Run(AbortTask());
    }

    /// <summary>What a normal end waits for before it fades.</summary>
    protected virtual IEnumerable<int> BeforeFade() => Frames(4);
    /// <summary>The screen is dark and goes away.</summary>
    protected virtual void End() { }

    private IEnumerable<int> CloseTask()
    {
        foreach (int f in BeforeFade()) yield return f;
        foreach (int f in Leave()) yield return f;
    }

    private IEnumerable<int> AbortTask()
    {
        foreach (int f in BeforeAbort()) yield return f;
        foreach (int f in Leave()) yield return f;
    }

    protected virtual IEnumerable<int> BeforeAbort() => Frames(4);

    private IEnumerable<int> Leave()
    {
        if (!_dark) Game.Fade.Start(FadeKind.ToBlack, 1);                             // FUN_02073EBC(3, 1)
        _dark = true;
        foreach (int f in Fade()) yield return f;
        End();
        Finished = true;
    }

    public abstract void OnCommMessage(CommMessage message);

    /// <summary>FUN_0214E6FC: 0x510014 at (256, 192), key A.</summary>
    protected void AddOk(Action released)
    {
        var w = Place(null, Sprite(0x510000, 0x14, 0x70), 0x100, 0xC0);
        w.TouchBox = (-48, -16, 0, 0);
        w.State.SetIdleMotion(0x510014);
        w.State.SetPressedMotion(0x510015);
        Buttons.Add(new CommuButton(w, PadButtons.A) { Pressed = () => InputOn = false, Released = released });   // +0xB1 = 1
    }
}

/// <summary>
/// Dispatch 5, JQuizBattleRuleDisp_Add 0x0215DA38: the rules for the number of players. The host draws the round from its own
/// save (Quiz_Shuffle_Core) and sends it after 0x14 frames in four messages 0x1E00 + i of 12 bytes (0x0215E484); its Start
/// button sends 0x1F1F, and everybody goes on to the start screen (0x0215E43C, next = 6). The back button asks whether to
/// leave the group (<see cref="CommWrapDisconnect"/>).
/// </summary>
public sealed class JQuizRulesPage : JQuizPage
{
    public const int RoundLength = 0x14;                                              // FUN_0214F568(0x14)
    private const int Pieces = 4, PieceSize = 0xC;

    private readonly TileBackground _panel;
    private readonly TextCanvas[] _lines = [];
    private readonly CommWrapDisconnect _leave;
    private readonly byte[] _list = new byte[Pieces * PieceSize];                     // common work +0x50
    private JQuizSlide _slide = new(0xC0, 0, 8);
    private bool _shown, _go, _pressed;                                               // +0xBA = 1 / 0xFF

    /// <param name="players">FUN_02086D80.</param>
    /// <param name="shuffle">The host's draw.</param>
    public JQuizRulesPage(JusGame game, JQuizTables tables, int players, Func<short[]> shuffle)
        : base(game, "ruleselect/ruleselect.aar", "Common/button.aar", "jquiz/com_rule_obj_3d.aar", "ruleselect/rule_button.aar")
    {
        bool host = Comm.LocalSlot == 0;                                              // +0xB9
        Info = new CommonInfo(game, 0x13, title: 2);                                  // CommonInfo_Create(0x13, 2, 1, -1)
        Info.Show(host ? 0x74 : 0x75);
        _leave = new CommWrapDisconnect(game, Window, () => Close(10), () => Locked = true, () => (Locked, InputOn) = (false, true));
        _panel = new TileBackground(DsigImage.Load(Res, "jquiz/com_rule00.dig"), AltmMap.Load(Res, "jquiz/com_rule00.atm"));
        AddTitle(0x810000);                                                           // 0x0214E4E8
        AddBack(() => { Effect(Game, 1); _leave.Ask(); });                            // 0x0215E308
        if (players is >= 2 and <= 4)
        {
            var font = AlftFont.Load(game.Platform.Assets, "font/jskfont_q.aft");
            _lines = [.. tables.Rules[players - 2].Select((text, i) =>
            {
                var c = new TextCanvas(font, 0xE0, 0x10) { PaletteIndex = i == 0 ? 6 : 0 };
                c.Print(text);
                return c;
            })];
        }
        if (host)
        {
            var ok = Place(null, Sprite(0x850000, 2, 0x20), 0xFF, 0x0F);
            ok.TouchBox = (-0x80, 0, 0, 0x18);
            ok.State.SetIdleMotion(0x850002);
            ok.State.SetPressedMotion(0x850004);
            Buttons.Add(new CommuButton(ok, PadButtons.Start) { Pressed = OkPressed });
        }
        Comm.SetWindow(this);
        Game.Fade.Start(FadeKind.FromBlack, 1);
        Run(Main());
        if (host)
        {
            var round = shuffle();
            for (int i = 0; i < round.Length; i++) BitConverter.TryWriteBytes(_list.AsSpan(i * 2), round[i]);
            Run(Host());
        }
    }

    public short[] Round => [.. Enumerable.Range(0, RoundLength).Select(i => BitConverter.ToInt16(_list, i * 2))];

    /// <summary>0x0215E3DC, 0x0215E43C.</summary>
    private IEnumerable<int> Main()
    {
        foreach (int f in Fade()) yield return f;
        InputOn = true;
        _shown = true;
        do yield return 0; while (!_go);
        Close(6);
    }

    /// <summary>0x0215E484, 0x0215E500.</summary>
    private IEnumerable<int> Host()
    {
        foreach (int f in Frames(0x14)) yield return f;
        for (int i = 0; i < Pieces; i++)
        {
            Comm.SendCustom(0x1E00 | i, _list.AsSpan(i * PieceSize, PieceSize));
            yield return 0;
        }
        do yield return 0; while (_leave.Triggered || !_pressed);
        _leave.Ignore = true;
        Comm.SendCustom(0x1F1F, new byte[2]);
        _go = true;
    }

    /// <summary>0x0215E36C.</summary>
    private void OkPressed()
    {
        Locked = true;
        _pressed = true;
        Effect(Game, 0);
    }

    /// <summary>0x0215E56C.</summary>
    public override void OnCommMessage(CommMessage m)
    {
        if (m.Id == CommMessageId.Error) Close(0);
        if (m.Id != CommMessageId.Custom) return;
        int piece = m.Code & 0xFF;
        if ((m.Code & 0xFF00) == 0x1E00 && piece < Pieces && m.Data.Length >= PieceSize)
            m.Data.AsSpan(0, PieceSize).CopyTo(_list.AsSpan(piece * PieceSize));
        else if (m.Code == 0x1F1F) (Locked, _go) = (true, true);
    }

    protected override void Step()
    {
        if (!Finished) _leave.Update();
        if (_shown) _slide.Step();
    }

    protected override void DrawBottom(IScreen screen)
    {
        if (!_shown) return;
        int y = _slide.Pixel;
        _panel.DrawAt(screen, 0, y);
        for (int i = 0; i < _lines.Length; i++) _lines[i].Draw(screen, i == 0 ? 0x1C : 0x18, y + (i == 0 ? 0x1C : 0x2F + 0x10 * (i - 1)));
    }

    protected override void End() => _leave.End();                                    // FUN_02086838
}

/// <summary>
/// JQuizStartCore_Add 0x021526D8 (JQuizStartSinglePlay.cpp): the "start" screen before the questions, for single play
/// (dispatch 2) and the battle (dispatch 6). It goes on after 300 frames or with the OK button. In a group the button works
/// for everybody (message 0x2F2F, 0x021530D4), and the machines wait for each other (Ready, Proceed; 0x02152CC4).
/// </summary>
public sealed class JQuizStartPage : JQuizPage
{
    public const int WaitFrames = 300;                                                // 0x02152E6C
    private readonly bool _group;                                                     // +0xD4
    private readonly int _next;                                                       // +0xC4
    private readonly JQuizBackPlate _plate;
    private readonly SpriteWidget[] _signs = new SpriteWidget[2];                     // +0x70, +0x74
    private readonly JQuizSlide[] _slides = [new(0x148, 0xA8, 8, 8), new(0x148, 0xB0, 8, 0x10)];
    private readonly IEnumerator<int> _main;
    private bool _started, _go, _proceed, _asked;                                     // +0xBC, +0xBE
    private int _ready;                                                               // +0xBF

    public JQuizStartPage(JusGame game, int next, int plate, int motion, int message, bool group) : base(game, "Common/button.aar", "jquiz/dir_obj_2d.aar")
    {
        (_group, _next) = (group, next);
        AddOk(() => { Effect(Game, 0); Ok(); });                                      // 0x02152E04
        _plate = Stage.Add(new JQuizBackPlate(Res, plate));
        for (int i = 0; i < 2; i++)
        {
            _signs[i] = Place(null, Sprite(0x820000, i == 0 ? 5 : motion, 0xA0), 0x148, i == 0 ? 0x44 : 0x60);
            _signs[i].Visible = false;
        }
        Info = new CommonInfo(game, 0x14, title: 2, engine: 0);                       // CommonInfo_Create(0x14, 2, 0, -1)
        Info.Show(message);
        if (group) Comm.SetWindow(this);
        Game.Fade.Start(FadeKind.FromBlack, 1);
        _main = Run(Main());
        Game.Platform.Sound.PlayAuxiliarySequence(0x38);                              // FUN_020736E4(0x38, 0)
    }

    /// <summary>0x02152E6C.</summary>
    private IEnumerable<int> Main()
    {
        foreach (int f in Fade()) yield return f;
        InputOn = true;
        _plate.Start();
        _started = true;
        for (int i = 0; i < WaitFrames && !_go; i++) yield return 0;
        Close(_next);
    }

    /// <summary>0x021530D4.</summary>
    private void Ok()
    {
        if (_group) Comm.SendCustom(0x2F2F, new byte[2]);
        if (!_group || Comm.IsHost) _go = true;
    }

    /// <summary>0x02152CC4 with 1.</summary>
    protected override IEnumerable<int> BeforeFade()
    {
        Game.Platform.Sound.FadeOutAuxiliary(0x38);                                   // FUN_0207372C(0x38)
        if (!_group)
        {
            foreach (int f in Frames(4)) yield return f;
            yield break;
        }
        Comm.SendReady(Comm.LocalSlot);
        if (Comm.IsHost) IsReady(Comm.LocalSlot);
        while (!_proceed) yield return 0;
        Game.Comm.ClearReady();
        Game.Comm.ClearProceed();
    }

    /// <summary>0x02152CC4 with 0: no waiting.</summary>
    protected override IEnumerable<int> BeforeAbort()
    {
        Game.Platform.Sound.FadeOutAuxiliary(0x38);
        return [];
    }

    private void IsReady(int slot)
    {
        _ready |= 1 << slot;
        if (_ready == (1 << Comm.PlayerCount) - 1 && !_asked) Run(Proceed());         // 0x0215308C
    }

    private IEnumerable<int> Proceed()
    {
        _asked = true;
        yield return 0;
        Comm.SendProceed();
        _proceed = true;
    }

    /// <summary>0x02152F70.</summary>
    public override void OnCommMessage(CommMessage m)
    {
        switch (m.Id)
        {
            case CommMessageId.Data when m.Code == (int)CommCode.Proceed: _proceed = true; break;
            case CommMessageId.Data when m.Code == (int)CommCode.Ready && Comm.IsHost: IsReady(m.Value); break;
            case CommMessageId.Custom when m.Code == 0x2F2F:
                _go = true;
                if (Comm.IsHost) Ok();
                break;
            case CommMessageId.Error: GroupLost(); break;
        }
    }

    private void GroupLost()
    {
        Stop(_main);
        Abort();
    }

    protected override void Step()
    {
        if (_group && Game.Comm.IsDisconnected)                                       // 0x02152F0C
        {
            Game.Comm.ClearDisconnected();
            Comm.RaiseError();
            GroupLost();
        }
        if (!_started) return;
        for (int i = 0; i < 2; i++)
        {
            _slides[i].Step();
            _signs[i].X = _slides[i].Value;
            _signs[i].Visible = _slides[i].Shown;
        }
    }

    protected override void DrawBottom(IScreen screen) => _plate.DrawMap(screen);
    protected override void End() { if (_group) Comm.SetWindow(null); }
}

/// <summary>JQuizStartBackPlate 0x021521E4: the map JArena/direction in the colours of jquiz/q_direction00.ncl comes in from
/// the left in eight frames, with a picture (motion parameter + 6) and a sign that turns once in 0x78 frames ("2DRot" keys
/// every 0x1E frames).</summary>
public sealed class JQuizBackPlate : Widget
{
    private readonly TileBackground _map;
    private readonly SpriteWidget _turning;
    private JQuizSlide _slide = new(-0x100, 0, 8);
    private bool _started;
    private int _turn;

    public JQuizBackPlate(ResourceManager resources, int picture)
    {
        var image = DsigImage.Load(resources, "JArena/direction.dig");
        CommuMenuTopPage.ApplyNcl(image, resources.Read("jquiz/q_direction00.ncl"));
        _map = new TileBackground(image, AltmMap.Load(resources, "JArena/direction.atm"));
        var bank = new JQuizBank(resources, "jquiz/dir_obj_2d.aar", 0x820000);
        bank.Sprite(this, picture + 6, 0xA8, 0x88, 0xA0);
        _turning = bank.Sprite(this, 0, 0x3B, 0x60, 0xA0);
        X = _slide.Value;
        Visible = false;
    }

    /// <summary>0x021526BC.</summary>
    public bool Done => _slide.Ended;
    /// <summary>0x02152694.</summary>
    public void Start() => _started = Visible = true;

    protected override void Step()
    {
        _turn = (_turn + 1) % 0x78;
        _turning.Actor.Rotation = LinearInterpolator.Vector(0, 0x10000, _turn, 0, 0x78);
        if (!_started) return;
        _slide.Step();
        X = _slide.Value;
    }

    public void DrawMap(IScreen screen) { if (Visible) _map.DrawAt(screen, X >> 12, 0); }
}

/// <summary>
/// Dispatch 8, JQuizResultMultiPlay_Add 0x0215CF24: this player's place, points and J Power on the top screen, the table of
/// all players (<see cref="ResultRankPanel"/> with 2) on the bottom one. The OK button of any player takes everybody back to
/// the rules (message 0x3F3F, task 0x0215D988, next = 5).
/// </summary>
public sealed class JQuizBattleResultPage : JQuizPage
{
    private readonly Stage _top = new();
    private readonly TileBackground _frame, _plate;
    private readonly JQuizBank _plateBank;
    private readonly PaletteAnimation[] _colours;
    private readonly Widget _group;                                                   // +0x50
    private readonly SpriteWidget? _full;                                             // 100 points
    private readonly Action _addJPower;
    private readonly Ov06.BattleLayerBuffer _bg1 = new(), _sprite = new();
    private JQuizSlide _frameSlide = new(-0x100, 0, 8), _groupSlide = new(0x100, 0, 8, 8);
    private bool _started, _ok;                                                       // +0xD0
    private int _time;

    public ResultRankPanel Rank { get; }
    public int Score { get; }

    /// <param name="jpower">The six J Power slots (common work +0x20).</param>
    /// <param name="addJPower">FUN_0214F984, when the screen ends.</param>
    public JQuizBattleResultPage(JusGame game, JQuizTables tables, int local, IReadOnlyList<int> jpower, Action addJPower)
        : base(game, "Common/button.aar")
    {
        _addJPower = addJPower;
        var stage = game.Globals.Stage;
        int rank = stage.S8(0x0A + local);
        Score = stage.Raw[0x16 + 2 * local];
        bool win = rank == 0;                                                         // +0xB4

        _frame = new TileBackground(DsigImage.Load(Res, "jquiz/result00.dig"), AltmMap.Load(Res, "jquiz/result00.atm"));
        // JQuizResultWinLosePlate 0x0215A400
        string name = win ? "jquiz/q_win00" : "jquiz/q_loss00";
        _plate = new TileBackground(DsigImage.Load(Res, name + ".dig"), AltmMap.Load(Res, name + ".atm"));
        _plateBank = new JQuizBank(Res, win ? "jquiz/q_win_obj_3d.aar" : "jquiz/q_loss_obj_3d.aar", 0x880000);
        _colours = win
            ? [new(_plate.Image, 1, 2, 0) { P17 = 0x10, P16 = 1 }, new(_plateBank.Bank.Texture, 1, 0xB, 0) { P17 = 8, P16 = 2 }]
            : [new(_plateBank.Bank.Texture, 1, 6, 0) { P17 = 8, P16 = 1 }];

        var a = new JQuizBank(Res, "jquiz/result_obj_a_3d.aar", 0x830000);
        var b = new JQuizBank(Res, "jquiz/com_result_obj_a_3d.aar", 0x838000);
        b.Sprite(_top.Root, 0, 0x80, 0, 0x70);                                        // 0x0214E4E8
        _group = _top.Add(new Widget { X = 0x100 << 12, Visible = false });
        a.Sprite(_group, 3, 0x80, 0x3B, 0x80);
        b.Sprite(_group, local + 1, 0x30, 0x64, 0x80);
        b.Sprite(_group, rank + 5, 0x60, 0x64, 0x80);
        b.Sprite(_group, 0xA, 0x84, 0x64, 0x80);
        b.Sprite(_group, 9, 0x85, 0x88, 0x80);
        var score = _group.Add(new JQuizScoreDisplay(a, 3, 4, 0x10, 0x18) { DrawPrio = 0x6E << 12 });   // 0x0215A8A0
        score.SetPixelPosition(0xC0, 0x70);
        score.SetTarget(Score);
        score.SetUnit(0xE, 0x20, 0x10, 0, 0);
        if (Score == 100) _full = a.Sprite(_group, 0xF, 0xD0, 0x50, 0x6D, visible: false);
        var graph = a.Sprite(_group, 0x10, 0xA0, 0xA4, 0x80);                         // 0x0215AACC
        for (int i = 0; i < tables.JPowerGraph.Length; i++)
        {
            var n = graph.Add(new JQuizScoreDisplay(a, 3, 0x11, 0xB, 0xE) { DrawPrio = 0x7F << 12 });
            n.SetPixelPosition(tables.JPowerGraph[i].X, tables.JPowerGraph[i].Y);
            n.SetTarget(jpower[i]);
        }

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

    /// <summary>0x0215D988.</summary>
    private IEnumerable<int> Main()
    {
        foreach (int f in Fade()) yield return f;
        InputOn = true;
        _started = true;
        Rank.Play();                                                                  // 0x0215CBAC
        while (!_groupSlide.Ended) yield return 0;                                    // +0xB5, 0x0215D974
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
        if (_started)
        {
            _frameSlide.Step();
            _groupSlide.Step();
            _group.X = _groupSlide.Value;
            _group.Visible = _groupSlide.Shown;
            if (_time++ == 0x18 && _full is not null) _full.Visible = true;
        }
        foreach (var c in _colours) c.Update();
        Rank.Update();
        _top.Update();
    }

    protected override void DrawBase(IScreen screen) => Rank.Draw(screen);

    /// <summary>Base, result00, the win / lose map (BG1) and the 3D sprites. The big sprite of the plate has alpha 0x800 and
    /// is mixed with BG1 only (0x0215A7DC: second target BG1).</summary>
    protected override void DrawTop(IScreen screen)
    {
        base.DrawBase(screen);
        if (_started) _frame.DrawAt(screen, _frameSlide.Pixel, 0x10);
        if (_group.Visible)
        {
            int x = _group.X >> 12;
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
        _top.Draw(screen);
    }

    protected override IEnumerable<int> BeforeFade()
    {
        _addJPower();                                                                 // 0x0215D738
        return Frames(4);
    }

    protected override IEnumerable<int> BeforeAbort() => BeforeFade();
    protected override void End() => Comm.SetWindow(null);
}
