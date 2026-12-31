using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov07;

/// <summary>A sprite button of the ov12 widget engine with a shortcut key (FUN_021B77A8). It is pressed by its key or by a
/// touch without having the focus (+0xAA = 1); <see cref="AlWidgetState"/> plays the motions.</summary>
public sealed class CommuButton(SpriteWidget widget, PadButtons key)
{
    public SpriteWidget Widget => widget;
    public PadButtons Key => key;
    /// <summary>+0xA8 (func_0x021B65D8 / func_0x021B65E0).</summary>
    public bool Locked { get; set; }
    /// <summary>Message 0x80011000 / 0x80011001 with flag 4.</summary>
    public Action? Pressed { set => widget.State.OnStart(4, value!); }
    public Action? Released { set => widget.State.OnEnd(4, value!); }
    public bool Enabled => widget.Visible && !Locked && (widget.State.Flags & 0x0C) == 0;
    public bool Disabled
    {
        get => (widget.State.Flags & 8) != 0;
        set { if (value) widget.State.SetState(widget, 8); else widget.State.ClearState(widget, 8); }
    }
}

/// <summary>
/// What the wireless pages of overlay 7 share (CommuMenuCommon.cpp): the scrolling background (0x021509AC), the title
/// sprite (FUN_02150B7C), the back button (FUN_02150BDC), CommonInfo on the top screen, CommonWindow, the fades and the
/// engine input switch (func_0x021B65BC / func_0x021B65CC). The original's task functions, which wait inside by running
/// whole engine frames, are iterators here (<see cref="Run"/>).
/// </summary>
public abstract class CommuPage : ISceneTask
{
    protected readonly JusGame Game;
    protected readonly ResourceManager Res;
    protected readonly Stage Stage = new();
    protected readonly Ov05.Ov05MessageWindow Window;               // func_0x021BA49C(0, 1, 1): the main engine, here the bottom
    protected readonly PadRepeat Pad = new();
    protected readonly List<CommuButton> Buttons = [];
    protected readonly List<PaletteAnimation> Glows = [];
    protected CommonInfo? Info;
    /// <summary>func_0x021B65CC / func_0x021B65BC.</summary>
    protected bool InputOn;
    /// <summary>+0xA8 of the page's root (func_0x021B65D8 / func_0x021B65E0): it covers every widget (FUN_021B712C).</summary>
    protected bool Locked;
    protected CommuButton Back = null!;
    private readonly TileBackground _baseBg;
    /// <summary>"info/bg.dig", which the page's <see cref="Ov00.CommonInfo"/> shares.</summary>
    protected DsigImage BaseImage { get; }
    private readonly Dictionary<int, (DstxBank, AlmtMotionSet)> _banks = [];
    private readonly List<IEnumerator<int>> _tasks = [];
    private int _baseCounter;

    public bool Finished { get; protected set; }
    public int? Message => Window.Open ? Window.MessageId : null;
    /// <summary>The message CommonInfo shows.</summary>
    public int InfoMessage => Info?.Message ?? -1;
    public bool AcceptsInput => InputOn;

    protected CommuPage(JusGame game, params string[] archives)
        : this(game, ["Commu/commu_pack.aar"], "Commu/com_bg.ncl", archives) { }      // CMMenuCmn_PackArc_InitLoad 0x02150D44

    /// <summary>For the pages of other overlays that are built the same way (J Quiz).</summary>
    protected CommuPage(JusGame game, string[] packs, string basePalette, string[] archives)
    {
        Game = game;
        var assets = game.Platform.Assets;
        Res = new ResourceManager(assets);
        foreach (string p in packs) Res.Mount(p);
        var image = DsigImage.Load(Res, "info/bg.dig");
        CommuMenuTopPage.ApplyNcl(image, Res.Read(basePalette));
        BaseImage = image;
        _baseBg = new TileBackground(image, AltmMap.Load(Res, "info/bg.atm"));
        foreach (string a in archives) Res.Mount(a);
        Window = new Ov05.Ov05MessageWindow(game, CommWinMessages.Load(assets), AlftFont.Load(assets, "font/jskfont.aft"));
    }

    /// <summary>FUN_021510F0(display, resource, motion, priority).</summary>
    protected SpriteWidget Sprite(int resource, int motion, int prio)
    {
        var (bank, motions) = Bank(resource);
        return new(bank, motions, resource | motion) { DrawPrio = prio << 12 };
    }

    protected (DstxBank Bank, AlmtMotionSet Motions) Bank(int resource)
    {
        if (!_banks.TryGetValue(resource, out var b))
            _banks[resource] = b = (new DstxBank(Res.Read(resource, (byte)'@')), new AlmtMotionSet(Res.Read(resource, (byte)'A')));
        return b;
    }

    protected T Place<T>(Widget? parent, T w, int x, int y) where T : Widget
    {
        w.SetPixelPosition(x, y);
        return parent is null ? Stage.Add(w) : parent.Add(w);
    }

    /// <summary>FUN_02150B7C: the title at the top of the page.</summary>
    protected void AddTitle(int resource) => Place(null, Sprite(resource, 0, 0x70), 0x80, 0);

    /// <summary>FUN_02150BDC: 0x510000 at (256, 192), box (-48, -16)-(0, 0), key B; motions 0x510001 pressed, 0x51002C
    /// disabled. A press switches the engine's input off (+0xB1 = 1).</summary>
    protected void AddBack(Action released)
    {
        var w = Place(null, Sprite(0x510000, 0, 0x70), 0x100, 0xC0);
        w.TouchBox = (-48, -16, 0, 0);
        w.State.SetIdleMotion(0x510000);
        w.State.SetPressedMotion(0x510001);
        w.State.SetStateMotion(8, 0x51002C);
        Back = new(w, PadButtons.B) { Pressed = () => InputOn = false, Released = released };
        Buttons.Add(Back);
    }

    /// <summary>CommonPaletteAnime kind 5 towards 0x8DF in 0x1E steps, as every glow of these pages.</summary>
    protected void AddGlow(int resource, int start, int count) =>
        Glows.Add(new PaletteAnimation(Bank(resource).Bank.Texture, start, count, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 });

    protected static void Effect(JusGame game, int n) => game.Platform.Sound.PlayEffect(0x78, n);

    // ---- tasks ----

    /// <summary>Start a task; its first part runs at once.</summary>
    protected IEnumerator<int> Run(IEnumerable<int> task)
    {
        var e = task.GetEnumerator();
        _tasks.Add(e);
        if (!e.MoveNext()) _tasks.Remove(e);
        return e;
    }

    /// <summary>FUN_02028384 gives the task another function (or FUN_020282F4 puts it to sleep for good).</summary>
    protected void Stop(IEnumerator<int>? task) => _tasks.Remove(task!);

    protected static IEnumerable<int> Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return 0;
    }

    protected IEnumerable<int> Fade()
    {
        while (!Game.Fade.Step()) yield return 0;                                      // FUN_0207382C
    }

    /// <summary>func_0x021BAC28, then frames until func_0x021BAD2C.</summary>
    protected IEnumerable<int> ShowAndWait(int message)
    {
        Window.Show(message);
        while (!Window.Closed) yield return 0;
    }

    // ---- the frame ----

    public void Update()
    {
        if (Finished) return;
        var input = Game.Platform.Input;
        _baseCounter++;                                                                // 0x0215095C
        Pad.Update(input);                                                             // FUN_02028F98
        foreach (var t in _tasks.ToArray())
            if (_tasks.Contains(t) && !t.MoveNext()) _tasks.Remove(t);
        if (Finished) return;
        bool takesInput = InputOn && !Locked && !Window.Open;
        var bar = ListBar?.Touch(input, !takesInput) ?? default;
        if (takesInput) HandleInput(input, bar);
        Step();
        Stage.Update();
        foreach (var g in Glows) g.Update();
        Window.Update();
        Info?.Update();
        Draw();
    }

    /// <summary>What moves besides the widgets.</summary>
    protected virtual void Step() { }

    /// <summary>The page's scroll bar, if its list has one.</summary>
    public ScrollBarWidget? ListBar { get; private set; }

    /// <summary>The bar of a list of these pages: a clone of the skin's bar at the list's node, with its arrows and thumb
    /// (motions of <paramref name="resource"/>), all at <paramref name="x"/>.</summary>
    protected void AddScrollBar(Widget list, int resource, ScrollBar bar, int x, (int Motion, int Y) up, (int Motion, int Y) down, int thumb)
    {
        SpriteWidget At(int motion, int y)
        {
            var w = Sprite(resource, motion, 0x60);
            w.SetPixelPosition(x, y);
            return w;
        }
        ListBar = list.Add(new ScrollBarWidget(bar, At(thumb, 0x10), At(up.Motion, up.Y), At(down.Motion, down.Y)));
    }

    /// <summary>The list's message handler vfunc_31 0x021AC85C.</summary>
    private void Scroll(ScrollCommand command, int value)
    {
        if (command != ScrollCommand.None) Scrolled(command, value);
    }

    protected virtual void Scrolled(ScrollCommand command, int value) { }

    private void HandleInput(InputState input, (bool Hit, ScrollCommand Command, int Value) bar)
    {
        if (bar.Hit) Scroll(bar.Command, bar.Value);
        else if (input.TouchTrigger)
        {
            foreach (var b in Buttons)
                if (b.Enabled && b.Widget.Contains(input.TouchX, input.TouchY)) { Press(b); return; }
            if (Touch(input.TouchX, input.TouchY)) return;
        }
        uint keys = (uint)input.Trigger | Pad.Repeat;                                  // message 0x80000002
        foreach (var b in Buttons)
            if (b.Enabled && ((uint)input.Trigger & (uint)b.Key) != 0) { Press(b); return; }   // 0x021B54C4: no repeat
        Keys((uint)input.Trigger, keys);
    }

    private static void Press(CommuButton b) => b.Widget.State.SetState(b.Widget, 4);

    /// <summary>A touch that hit no button.</summary>
    protected virtual bool Touch(int x, int y) => false;
    protected virtual void Keys(uint trigger, uint repeated) { }

    private void Draw()
    {
        var bottom = Game.Platform.BottomScreen;                                       // FUN_02043264(1): the main engine
        var top = Game.Platform.TopScreen;
        DrawBase(bottom);
        DrawBottom(bottom);
        Stage.Draw(bottom);
        top.Clear(0xFF000000);
        DrawTop(top);
        Window.Draw(bottom);
    }

    protected virtual void DrawBase(IScreen screen)
    {
        int s = _baseCounter >> 2;
        _baseBg.ScrollX = -s;
        _baseBg.ScrollY = s;
        _baseBg.Draw(screen);
    }

    protected virtual void DrawBottom(IScreen screen) { }
    protected virtual void DrawTop(IScreen screen) => Info?.Draw(screen);

    /// <summary>A BG map that hangs on a widget (FUN_02150F80).</summary>
    protected static void DrawMap(IScreen screen, TileBackground map, Widget at)
    {
        var (x, y) = at.WorldPosition;
        map.ScrollX = -(x / 0x1000);
        map.ScrollY = -(y / 0x1000);
        map.DrawOver(screen);
    }

    /// <summary>A name text (FUN_02151178) on the 3D layer.</summary>
    protected NameWidget NameText(int colour, int prio) =>
        new(_nameFont ??= AlftFont.Load(Game.Platform.Assets, "font/DSFont.aft"), colour) { DrawPrio = prio << 12 };
    private AlftFont? _nameFont;
}

/// <summary>A player name on the 3D layer: font/DSFont.aft (UTF-16), text node FUN_02151178 with the vertex colour of table
/// 0x02169810 (0-5 white, 6 and 7 black).</summary>
public sealed class NameWidget(AlftFont font, int colour) : Widget
{
    private readonly TextCanvas _canvas = new(font, 0x80, 0x10) { Ink = colour < 6 ? 0xFFFFFFFF : 0xFF000000 };
    public string Text { get; private set; } = "";

    /// <summary>FUN_021513B8(text, name, 10): clear, then at most ten characters; an empty name only clears.</summary>
    public void Set(ReadOnlySpan<byte> utf16)
    {
        utf16 = utf16[..Math.Min(utf16.Length, 20)];
        _canvas.Clear();
        _canvas.PrintWide(utf16);
        Text = System.Text.Encoding.Unicode.GetString(utf16).Split('\0')[0];
    }

    public override void Draw(IScreen screen)
    {
        var (x, y) = WorldPosition;
        _canvas.Draw(screen, x >> 12, y >> 12);
    }
}
