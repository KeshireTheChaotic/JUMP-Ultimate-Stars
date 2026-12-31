using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// Scene 5, DeckCheck.cpp (overlay 2): jus_Scene05_Create 0x0206EA6C calls DeckCheck::DeckCheck_Add 0x0215A038 with the
/// scene's Arg (director 0x020AFCB0 +0x48 = params[5].Arg), kept at work +0x50 (the mode). J Galaxy's stage-info exit
/// passes 0 for a mission with a fixed deck (scene 17 code 0 with stage +2 set); scene 22 passes 1.
/// <para>DeckCheck_Add (work 0x5C bytes):</para>
/// <list type="bullet">
/// <item>Input locked (0x021B65BC); screens swapped (FUN_02043264(1): the main engine drives the bottom screen); the scene
/// task (priority 8) starts at 0x0215AC14.</item>
/// <item>The deck: ComicDeckCreate(1, 1) (main 0x02075FBC), deck object FUN_02076908 loaded by FUN_020769CC from the
/// battle deck copy 0x020B0134 (FUN_02070CA4(0), <see cref="BattleDeckCopies"/>; J Galaxy fills it from the mission's
/// deck, FUN_020708E4 source 3). ComicDeck_DispCreate(1, 0, 3, 1, 1) shows it on the sub engine's BG0 (the top screen)
/// at (8, 0) (FUN_0207903C), OBJ priorities FUN_02079C30(disp, 0x60), FUN_02079094 (panels <see cref="ComicDeckDisp"/>,
/// seal and help OBJs <see cref="ComicDeckDispObjs"/>). The sub display's +0x8B8 = 0xFFFF with +0x8FC = 1: the backdrop
/// (BG palette 0) is white (BGR555 0x7FFF).</item>
/// <item><c>deckcheck/deckcheck.aar</c> mounted. Main BG2 (priority 3, 32×32 tiles): <c>info/bg.dig/.atm</c> at (0, 0).
/// Main BG1 (priority 2, 64×32 tiles): <c>deckcheck/win.dig</c> with <c>deckcheck/win_g.atm</c>, or <c>win_a.atm</c> in
/// mode 1 (FUN_0207424C copies "a" over the 'g' without a terminator), at (−256, 0).</item>
/// <item>The deck name: ALTextDS::Create(0xA0, 0x10, "font/jskfont.aft", 0, 0) 0x021CA3A4, vfunc_41(0) (default mode),
/// vfunc_42(0), Print(deck +0x5FE), at (8, 0x68), DrawPrio 0x20000, a child of the window.</item>
/// <item><c>deckcheck/obj.aar</c> on the main display 0x0203B3E4: five widgets from 0x0215B090 ({motion − 0x800000, x, y}),
/// DrawPrio 0x20000; all but the first are children of the window. Mode 1: the first shows 0x800001. Widgets 2–4 show
/// 0x800006 + the deck's battle / support / help counts (deck +0x5E0..+0x5E2).</item>
/// <item><c>Common/button.aar</c>; widget group 0x021B7950 (+0x18, DrawPrio 0x20000, locked by 0x021B65D8) with three
/// children: OK (+0x1C: sprite 0x800000 bank, DrawPrio 0x21000, key 0x8000 = Start, box (−0x74, −10)–(0, 10), at
/// (254, 15), motions 0x800002 for states 0/1/2/3 and 0x800003 for 4..7, +0x124 = 1, +0xB1 = 1), back (+0x20: sprite
/// 0x510000, DrawPrio 0x20000, key 0x20 = B, box (−0x31, −0x11)–(0, 0), at (255, 192), motions 0x510000 / 0x510001,
/// +0x124 = 0, +0xB1 = 1) and an empty widget (+0x24, box (0, 0)–(0, 0), no key or handler). Both buttons end their
/// press (flag 4 cleared) in 0x0215AF88. The group and the empty widget are focused (0x021B6214(…, 1)).</item>
/// <item>Music 0x2F (FUN_020734E0 / FUN_0207361C(0x2F, 0)); fade 2 (from black) at speed 1.</item>
/// </list>
/// <para>Tasks:</para>
/// <list type="bullet">
/// <item>0x0215AC14: window x += 0x20000 (32 px); when it is then above 0 (the 9th frame): x = 0, input unlocked (0x021B65CC, 0x021B65E0 on the
/// group), task → 0x0215ACB0. Then 0x0215ACB0.</item>
/// <item>0x0215ACB0: counter +0x58 + 1, the info background at (n &gt;&gt; 2, −(n &gt;&gt; 2)), fade step FUN_0207382C.</item>
/// <item>0x0215AF88 (button handler): group locked (0x021B65D8), +0x54 = the button's +0x124, SE 0x78/0 when it is 1 else
/// 0x78/1, task → 0x0215AD08 (the background stops scrolling).</item>
/// <item>0x0215AD08: fade 3 (to black) at speed 1, task → 0x0215AD30.</item>
/// <item>0x0215AD30: fade step; when done: FUN_0207367C(8) (music fade-out), everything released, exit code
/// DAT_020AFCB8 = +0x54, input unlocked (0x021B65CC). The exit 0x0206EA84 goes to Next for 1, else Back.</item>
/// </list>
/// Port notes: buttons are pressed by their key (Start / B) or a touch-down in their box, as the other translated scenes
/// do (the ov12 key/touch dispatch 0x021B7950 callback 0x0214D8A8 is not translated); when both keys come in one frame
/// the OK button (created first) wins. The empty widget is not hit-tested (no handler, nothing visible). Not modelled:
/// the layer set-up
/// calls without a visible effect (FUN_0203D0B4 / FUN_0203D478 / vfunc 0x90 / 0x94), and how ALTextDS's bitmap is put on
/// a layer (it is drawn above the window, below the OBJs).
/// </summary>
public sealed class DeckCheckScene : ISceneTask
{
    public enum Phase { Slide, Ready, Pressed, FadeStart, FadeOut }

    /// <summary>The window's start x (20.12) and slide step (0x0215AC14).</summary>
    public const int WindowStartX = unchecked((int)0xFFF00000), WindowStep = 0x20000;
    public const int OkX = 254, OkY = 15, BackX = 255, BackY = 192;

    private readonly JusGame _game;
    private readonly Stage _top = new(), _bottom = new();
    private readonly TileBackground _bg, _win;
    private readonly ComicDeckDisp _panels;
    private readonly Widget _window, _group;
    private readonly SpriteWidget _ok, _back;
    private readonly SpriteWidget[] _objs = new SpriteWidget[5];
    private int _counter;                      // +0x58
    private int _exitCode;                     // +0x54

    public DeckCheckScene(JusGame game, int mode)
    {
        _game = game;
        Mode = mode;                                                                 // +0x50
        var p = game.Platform;
        var tables = game.Tables ?? throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");

        // the deck (FUN_02076908 + FUN_020769CC(FUN_02070CA4(0)))
        var record = BattleDeckCopies.Of(game.Globals)[0];
        if (record is null)
        {
            p.Log("DeckCheck: battle deck copy 0 (0x020B0134) not filled by translated code; showing the cleared .bss record");
            record = new byte[ComicDeck.RecordSize];
        }
        Page = new ComicDeck(KomaTable.Load(p.Assets), KomaShapes.Load(p.Assets));
        Page.Load(record);
        if (game.Globals.Battle.Raw[0x20] == 0)
            game.LocalPlay.SealBook.Restore(game.Globals.Battle.Raw[0x24], record, Page.Seals, Page.Placed);
        Deck = new BattleDeck(Page);
        string? Series(int c) => (uint)c < (uint)tables.SeriesCodes.Length ? tables.SeriesCodes[c] : null;
        _panels = new ComicDeckDisp(p.Assets, Deck, Series, deckMake: true, originX: 8);   // ComicDeckCreate(1, 1), ComicDeck_DispCreate(1, 0, 3, 1, 1), FUN_0207903C(disp, 8, 0)
        Objs = new ComicDeckDispObjs(p.Assets, _top, Page, Deck, BattleAbilityTable.Load(p.Assets),
            tables.ReadRange(0x02092E34, 8), tables.ReadRange(0x02092E3C, 8), 0x60, p.Log);   // FUN_02079C30(disp, 0x60)

        var res = new ResourceManager(p.Assets);
        res.Mount("deckcheck/deckcheck.aar");
        _bg = new TileBackground(DsigImage.Load(res, "info/bg.dig"), AltmMap.Load(res, "info/bg.atm"));
        _win = new TileBackground(DsigImage.Load(res, "deckcheck/win.dig"),
            AltmMap.Load(res, Mode == 1 ? "deckcheck/win_a.atm" : "deckcheck/win_g.atm"));
        _window = _bottom.Add(new Widget { X = WindowStartX });

        // deck name (ALTextDS 0xA0 × 0x10, child of the window)
        var canvas = new TextCanvas(AlftFont.Load(p.Assets, "font/jskfont.aft"), 0xA0, 0x10, tiles: true) { Background = TileBackground.Black };   // vfunc 0xA4(0)
        canvas.Print(Page.Name);                                                      // Print stops at the terminator
        var text = _window.Add(new TextWidget(canvas) { DrawPrio = 0x20000 });
        text.SetPixelPosition(8, 0x68);

        res.Mount("deckcheck/obj.aar");
        var bank = new DstxBank(res.Read(0x800000, (byte)'@'));
        var motions = new AlmtMotionSet(res.Read(0x800000, (byte)'A'));
        var layout = tables.ReadRange(0x0215B090, 15);
        for (int i = 0; i < 5; i++)
        {
            int motion = 0x800000 + layout[i * 3];
            if (i == 0 && Mode == 1) motion = 0x800001;
            if (i >= 2) motion = 0x800006 + (i switch { 2 => Page.BattleCount, 3 => Page.SupportCount, _ => Page.HelpCount });
            var w = new SpriteWidget(bank, motions, motion) { DrawPrio = 0x20000 };
            w.SetPixelPosition(layout[i * 3 + 1], layout[i * 3 + 2]);
            _objs[i] = i == 0 ? _bottom.Add(w) : _window.Add(w);
        }

        res.Mount("Common/button.aar");
        _group = _bottom.Add(new Widget { IsGroup = true, DrawPrio = 0x20000 });
        _ok = _group.Add(new SpriteWidget(bank, motions, 0x800002) { DrawPrio = 0x21000, TouchBox = (-0x74, -10, 0, 10) });
        _ok.SetPixelPosition(OkX, OkY);
        _ok.State.SetIdleMotion(0x800002);                                            // 0x021B3F78
        _ok.State.SetStateMotion(3, 0x800002);                                        // 0x021B3FB0
        _ok.State.SetPressedMotion(0x800003);                                         // 0x021B3FC4
        _ok.State.LockAllOnPress = true;                                              // +0xB1 = 1
        _ok.State.OnEnd(4, () => Pressed(1));                                         // 0x021B6760(…, 4, 0x0215AF88), +0x124 = 1
        _back = _group.Add(new SpriteWidget(new DstxBank(res.Read(0x510000, (byte)'@')), new AlmtMotionSet(res.Read(0x510000, (byte)'A')), 0x510000)
            { DrawPrio = 0x20000, TouchBox = (-0x31, -0x11, 0, 0) });
        _back.SetPixelPosition(BackX, BackY);
        _back.State.SetIdleMotion(0x510000);
        _back.State.SetStateMotion(3, 0x510000);
        _back.State.SetPressedMotion(0x510001);
        _back.State.LockAllOnPress = true;
        _back.State.OnEnd(4, () => Pressed(0));                                       // +0x124 = 0
        var empty = _group.Add(new Widget { DrawPrio = 0x20000 });                    // +0x24
        _group.State.SetState(_group, 1);                                             // 0x021B6214(group, 1)
        empty.State.SetState(empty, 1);                                               // 0x021B6214(+0x24, 1)

        game.PlayMusic(0x2F, 0);                                                      // FUN_020734E0 / FUN_0207361C(0x2F, 0)
        game.Fade.Start(FadeKind.FromBlack, 1);                                       // FUN_02073EBC(2, 1)
    }

    public bool Finished { get; private set; }
    public int Mode { get; }
    public Phase State { get; private set; } = Phase.Slide;
    public ComicDeck Page { get; }
    public BattleDeck Deck { get; }
    public ComicDeckDispObjs Objs { get; }
    /// <summary>The window's x (20.12).</summary>
    public int WindowX => _window.X;
    /// <summary>+0x58.</summary>
    public int Counter => _counter;
    public int ExitCode => _exitCode;
    /// <summary>The motions of the five obj.aar widgets (0x0215B090 order).</summary>
    public IEnumerable<int> ObjMotions => _objs.Select(o => o.MotionId);
    public bool InputEnabled => State == Phase.Ready;

    public void Update()
    {
        if (Finished) return;
        switch (State)                                                                // the scene task
        {
            case Phase.Slide:
                SlideStep();                                                          // 0x0215AC14
                ScrollStep();
                break;
            case Phase.Ready:
            case Phase.Pressed:
                ScrollStep();                                                         // 0x0215ACB0
                break;
            case Phase.FadeStart:
                _game.Fade.Start(FadeKind.ToBlack, 1);                                // 0x0215AD08: FUN_02073EBC(3, 1)
                State = Phase.FadeOut;
                break;
            case Phase.FadeOut:
                if (_game.Fade.Step()) { Finish(); return; }                          // 0x0215AD30
                break;
        }
        if (State == Phase.Ready && !AlWidgetState.InputLockAll) HandleInput();
        _top.Update();
        _bottom.Update();
        Draw();
    }

    /// <summary>0x0215AC14.</summary>
    private void SlideStep()
    {
        _window.X += WindowStep;
        if (_window.X > 0)
        {
            _window.X = 0;
            AlWidgetState.InputLockAll = false;                                       // 0x021B65CC
            State = Phase.Ready;                                                      // 0x021B65E0(group), task → 0x0215ACB0
        }
    }

    /// <summary>0x0215ACB0.</summary>
    private void ScrollStep()
    {
        _counter++;
        _game.Fade.Step();                                                            // FUN_0207382C
    }

    private void HandleInput()
    {
        var input = _game.Platform.Input;
        if (input.Trigger.HasFlag(PadButtons.Start)) { Press(_ok); return; }         // key 0x8000
        if (input.Trigger.HasFlag(PadButtons.B)) { Press(_back); return; }           // key 0x20
        if (input.TouchTrigger && _bottom.HitTest(input.TouchX, input.TouchY) is SpriteWidget w && (w == _ok || w == _back)) Press(w);
    }

    private void Press(SpriteWidget w)
    {
        w.State.SetState(w, 4);
        State = Phase.Pressed;
    }

    /// <summary>0x0215AF88.</summary>
    private void Pressed(int value)
    {
        _exitCode = value;                                                            // +0x54 = widget +0x124
        _game.Platform.Sound.PlayEffect(0x78, value == 1 ? 0 : 1);
        State = Phase.FadeStart;                                                      // task → 0x0215AD08
    }

    /// <summary>0x0215AD30 once the fade is done.</summary>
    private void Finish()
    {
        _game.Platform.Sound.FadeOutMusic(8);                                         // FUN_0207367C(8)
        _game.Platform.Sound.ReleaseSceneSoundData();                                 // FUN_020735E4
        _game.Globals.Director.ExitCode = _exitCode;                                  // DAT_020AFCB8 = +0x54
        AlWidgetState.InputLockAll = false;                                           // 0x021B65CC
        Finished = true;
    }

    private void Draw()
    {
        var p = _game.Platform;
        // top: sub engine — white backdrop, the panels (BG0, priority 3), then the cdeck_obj OBJs (priority 1)
        var top = p.TopScreen;
        top.Clear(0xFFFFFFFF);
        _panels.Draw(top);
        _top.Draw(top);
        // bottom: main engine — info/bg (BG2, priority 3), the window (BG1, priority 2), then the widgets
        var bottom = p.BottomScreen;
        _bg.ScrollX = -(_counter >> 2);                                               // position (n >> 2, −(n >> 2))
        _bg.ScrollY = _counter >> 2;
        _bg.Draw(bottom);
        _win.DrawAt(bottom, _window.X >> 12, 0);
        _bottom.Draw(bottom);
    }
}
