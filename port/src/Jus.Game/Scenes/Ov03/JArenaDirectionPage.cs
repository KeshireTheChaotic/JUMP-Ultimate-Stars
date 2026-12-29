using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov03;

/// <summary>
/// What jobs 5..8 (JARankBtlBef_Add 0x021503E0), 9..0xC (JARankBtlAft_Add 0x021517CC) and 0x11..0x13 (JARBAftSel_AddSub
/// 0x02158ABC) build alike, read from the code 2026-12-29:
/// - Menu on the touch screen (FUN_02043264(1)); layers BG0 = sprites (priority 0), BG1 = info/bg (3, scrolled by (n / 4, −n / 4)),
///   BG2 = JArena/direction (2); OBJ sprites (the button, DrawPrio 0xA0) at priority 2.
/// - Group +0x24 (id 0x101): the direction plate slides from (−256, 0) to (0, 0) over 8 frames ('LI', motion 1); the emblem at
///   (59, 96) [0x80] has it as transform parent. Its "2DRot" motion (keys 0 / 0x4000 / 0x8000 / 0xC000 / 0x10000 at frames
///   0 / 0x1E / 0x3C / 0x5A / 0x78, 'LI', looping) is built stopped (base constructor 0x0201B988, vfunc 0x70) and played by the
///   plate's end handler (0x021516BC, 0x02152518, 0x02159A18), which also sends 0x10 to the group +0x28.
/// - Group +0x28 (id 0x102): the page's own plates or items.
/// - Fade from black (2, 1); leaving: 4 frames, fade to black (3, 1), then the job's end.
/// </summary>
public abstract class JArenaDirectionPage : IJArenaJob
{
    protected const int SpritePlane = 0, ObjPlane = 1, SlideFrames = 8, SlideOffset = 0xC0, TurnFrames = 0x78;

    private readonly TileBackground _bg, _direction;
    private readonly Widget _directionWidget;                                 // +0x34 / +0x38
    private readonly HashSet<Widget> _inputOff = [];                          // +0xA8 set (FUN_021B65D8)
    private bool _fadingIn = true, _fadingOut;
    private int _waitFrames, _scroll, _turn = -1;

    protected JArenaScene Host { get; }
    protected JusGame Game { get; }
    protected Stage Stage { get; } = new();
    protected ResourceManager Resources { get; }
    protected (DstxBank Bank, AlmtMotionSet Motions) Art { get; }             // 0x820000
    protected Widget Root { get; }                                            // +0x20
    protected Widget SlideGroup { get; }                                      // +0x24
    protected Widget Plates { get; }                                          // +0x28
    protected SpriteWidget Emblem { get; }
    public CommonInfo Info { get; }

    /// <summary>The direction plate's x (−256..0).</summary>
    public int DirectionX => _directionWidget.X >> 12;
    /// <summary>The emblem's angle (0x10000 = one turn); null before it turns.</summary>
    public int? EmblemAngle => Emblem.Actor.Rotation;

    protected JArenaDirectionPage(JArenaScene host, int emblemMotion, int info)
    {
        Host = host;
        Game = host.Game;
        Resources = new ResourceManager(Game.Platform.Assets);
        foreach (string path in new[] { "JArena/JArena.aar", "JArena/dir_obj00.aar", "JArena/dir_obj01.aar", "Common/button.aar" })
            Resources.Mount(path);
        _bg = VsSceneArt.Background(Resources, "info/bg");
        _direction = VsSceneArt.Background(Resources, "JArena/direction");
        Art = VsSceneArt.Bank(Resources, 0x820000);
        var emblem = VsSceneArt.Bank(Resources, 0x830000);

        Root = Stage.Add(new Widget { IsGroup = true });
        SlideGroup = Stage.Add(new Widget { IsGroup = true });
        _directionWidget = SlideGroup.Add(new Widget());
        var slide = new DynamicMotionSet();                                   // FUN_02023940
        _directionWidget.DynamicMotions = slide;
        _directionWidget.SetPixelPosition(-0x100, 0);
        slide.AddPositionKey(_directionWidget, 0);
        _directionWidget.SetPixelPosition(0, 0);
        slide.AddPositionKey(_directionWidget, SlideFrames);
        slide.SetCurve(LinearInterpolator.Linear);
        slide.SetId(1);
        _directionWidget.State.SetShowMotion(1);
        _directionWidget.State.OnEnd(0x10, DirectionShown);
        _directionWidget.SetPixelPosition(-0x100, 0);
        Emblem = _directionWidget.Add(new SpriteWidget(emblem.Item1, emblem.Item2, 0x830000 + emblemMotion) { Layer = SpritePlane, DrawPrio = 0x80 << 12 });
        Emblem.SetPixelPosition(0x3B, 0x60);
        Plates = Stage.Add(new Widget { IsGroup = true });
        Info = new CommonInfo(Game, info, -1, title: 1);                      // FUN_021BCF1C(info, 1, 1, -1)
        Game.Fade.Start(FadeKind.FromBlack, 1);                               // FUN_02073EBC(2, 1)
    }

    /// <summary>The end of Add: SetState(0x10) on +0x24.</summary>
    protected void Open() => SlideGroup.State.SetState(SlideGroup, 0x10);

    protected virtual void DirectionShown()
    {
        _turn = 0;
        Plates.State.SetState(Plates, 0x10);
    }

    /// <summary>A sprite that slides in from x + 0xC0 over 8 frames ('LI', show motion 1).</summary>
    protected SpriteWidget AddSliding(int motion, int x, int y, int drawPrio)
    {
        var w = Plates.Add(new SpriteWidget(Art.Bank, Art.Motions, 0x820000 + motion) { Layer = SpritePlane, DrawPrio = drawPrio << 12 });
        var slide = new DynamicMotionSet();
        w.DynamicMotions = slide;
        w.SetPixelPosition(x + SlideOffset, y);
        slide.AddPositionKey(w, 0);
        w.SetPixelPosition(x, y);
        slide.AddPositionKey(w, SlideFrames);
        slide.SetCurve(LinearInterpolator.Linear);
        slide.SetId(1);
        w.State.SetShowMotion(1);
        w.SetPixelPosition(x + SlideOffset, y);
        return w;
    }

    protected void SetInput(Widget w, bool on)
    {
        if (on) _inputOff.Remove(w); else _inputOff.Add(w);                   // FUN_021B65E0 / FUN_021B65D8
    }

    protected bool Allowed(Widget w)
    {
        if (AlWidgetState.InputLockAll) return false;
        for (Widget? x = w; x is not null; x = x.Parent) if (_inputOff.Contains(x)) return false;
        return true;
    }

    /// <summary>Four frames (DAT_020A0E18), then the fade to black, then <see cref="Finish"/>.</summary>
    protected void Leave() => _waitFrames = 4;

    protected abstract void HandleInput(InputState input);
    protected abstract void Finish();
    protected virtual void AfterStage() { }

    /// <summary>The "2DRot" motion at frame <paramref name="frame"/> of its 0x78.</summary>
    public static int Turn(int frame)
    {
        int quarter = frame / 0x1E, k = quarter * 0x1E;
        return LinearInterpolator.Vector(quarter * 0x4000, (quarter + 1) * 0x4000, frame, k, k + 0x1E);
    }

    public void Update()
    {
        if (_fadingOut)
        {
            if (Game.Fade.Step())
            {
                AlWidgetState.InputLockAll = false;                           // FUN_021B65CC
                Finish();
                return;
            }
        }
        else if (_fadingIn && Game.Fade.Step()) _fadingIn = false;
        if (_waitFrames > 0)
        {
            if (--_waitFrames == 0)
            {
                Game.Fade.Start(FadeKind.ToBlack, 1);                         // FUN_02073EBC(3, 1)
                _fadingOut = true;
            }
        }
        else if (!_fadingOut) HandleInput(Game.Platform.Input);
        Stage.Update();
        if (_turn >= 0)
        {
            Emblem.Actor.Rotation = Turn(_turn);
            _turn = (_turn + 1) % TurnFrames;
        }
        AfterStage();
        _scroll++;                                                            // 0x0215173C, 0x021524A0, 0x021599A0
        Info.Update();

        var p = Game.Platform;
        var menu = p.BottomScreen;
        _bg.ScrollX = -(_scroll >> 2); _bg.ScrollY = _scroll >> 2;
        _bg.Draw(menu);
        _direction.DrawAt(menu, _directionWidget.X >> 12, 0);
        Stage.Draw(menu, ObjPlane);
        Stage.Draw(menu, SpritePlane);
        Info.Draw(p.TopScreen);
    }
}

/// <summary>Jobs 5..8 and 9..0xC: a page with the "A" button 0x510014 at (256, 192) (key A, box 0x0215DE50 / 0x0215DFF4). A press
/// plays SE 0x78/0 and locks all input (0x0215160C / 0x02152598); when its motion 0x510015 has ended, the page leaves.</summary>
public abstract class JArenaNoticePage : JArenaDirectionPage
{
    private readonly PadRepeat _pad = new();
    private readonly SpriteWidget _button;                                    // +0x34

    protected JArenaNoticePage(JArenaScene host, int emblemMotion, int info) : base(host, emblemMotion, info)
    {
        var buttons = VsSceneArt.Bank(Resources, 0x510000);
        _button = Root.Add(new SpriteWidget(buttons.Item1, buttons.Item2, 0x510014) { Layer = ObjPlane, DrawPrio = 0xA0 << 12 });
        _button.SetPixelPosition(0x100, 0xC0);
        _button.State.SetIdleMotion(0x510014);
        _button.State.SetPressedMotion(0x510015);
        _button.State.OnStart(4, () => { Game.Platform.Sound.PlayEffect(0x78, 0); AlWidgetState.InputLockAll = true; });
        _button.State.OnEnd(4, Leave);
        SetInput(_button, false);
    }

    /// <summary>The button takes input.</summary>
    public bool Ready => Allowed(_button) && (_button.State.Flags & 4) == 0;

    protected void EnableButton() => SetInput(_button, true);

    protected override void HandleInput(InputState input)
    {
        uint keys = (uint)input.Trigger | _pad.Update((uint)input.Held);
        if (Ready && ((keys & 0x10) != 0 || JArenaScene.TouchesButton(input))) _button.State.SetState(_button, 4);
    }
}
