using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// DeckSelectPassword (DeckSelectPassword_Create 0x0215D724, mode 10 of the deck select): the password of the chosen
/// deck, 128 characters in eight rows, on the bottom screen.
/// <list type="bullet">
/// <item>Open (end of 0x0215DD9C): the bottom fades out (FUN_02073EF0(0x10, 1)), the list's node +0x150 is hidden, then the
/// page fades in (0xF, speed 1) while password_00 (BG1) and password_01 (BG2) slide in from x = −256 to 0 and −3 in 8
/// frames (jus_TagIPMV, linear). Rows: 16 characters each, after every 4 the glyph 0xF0A2 (an empty 8 × 8 box); text
/// nodes 0xE0 × 0x10 at (0x10, 0x20 + 0x18·i) on password_01, palette 6 − (i &amp; 1). BG0's priority becomes 2.</item>
/// <item>Window 1 = 0x0216C988 (1, 0x14)–(0xFF, 0xB0); outside it only BG1, BG3 and the OBJs are shown (display +0x8D4 =
/// 0x1A, FUN_02158580), so it clips the rows and their text.</item>
/// <item>Task 0x0215E545: Up / Down (trigger or repeat) move password_01 by 0x18 (FUN_0215E7F4 / FUN_0215E87C), from one end
/// to the other, range +0x84 = ((128 + 15 &gt;&gt; 4) − 6) · −0x18 = −0x30. The thumb is at 0x38 + y · 0x56 / +0x84
/// (FUN_0215E4F4). A new or repeated touch in the thumb's column (box 0x0216C9A0) between the arrows and beside the thumb
/// jumps to that end; on the thumb it starts a drag (+0x88), which ends with the touch. Dragging gives SE 3 every 8 px,
/// counted from the touch's y at first, as in the original.</item>
/// <item>The arrows are widgets (0x0216C990 / 0x0216C998, +0xAA = 1, +0xA5 = 1: a held touch repeats), dead during a drag.</item>
/// <item>B (record 0x0216C5B0) → 0x0215E780: fade out, FUN_0215E30C: page hidden, SE 0x78/1, list shown, fade in.</item>
/// </list>
/// The loops "while FUN_02073840() == 0 run a frame" take one step at once and one per later frame.
/// </summary>
internal sealed class DeckPasswordPage
{
    private enum Phase { Closed, ListOut, In, Idle, Out, ListIn }

    private const int Range = -0x30, Up = 0x28, Down = 0x9E, ThumbTop = 0x38, ThumbTravel = 0x56, BarX = 0xF3;

    private readonly JusGame _game;
    private readonly TileBackground _frame, _rows;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _art;
    private readonly TextCanvas[] _text = new TextCanvas[8];
    private readonly Stage _stage = new();
    private readonly SpriteWidget _back;
    private readonly PadRepeat _touchRepeat = new(1);
    private Phase _phase;
    private int _slide, _y, _thumb;
    private bool _dragging;                                                    // +0x88
    private int _dragTouch, _dragThumb, _last, _moved;                         // +0x70, +0x7C, +0x68, +0x64

    public DeckPasswordPage(JusGame game, ResourceManager res, AlftFont font, SpriteWidget back)
    {
        _game = game;
        _frame = VsSceneArt.Background(res, "deckselect/password_00");
        _rows = VsSceneArt.Background(res, "deckselect/password_01");
        _art = VsSceneArt.Bank(res, 0x883000);
        font.RegisterInlineGlyph(0xF0A2, null, 0, 0, 8, 8);
        for (int i = 0; i < 8; i++) _text[i] = new TextCanvas(font, 0xE0, 0x10) { PaletteIndex = 6 - (i & 1) };
        _back = back;
        _back.State.OnEnd(4, Close);                                           // FUN_021B6760(…, 4, 0x0215E780)
        _stage.Add(_back);
    }

    public byte[]? Password { get; private set; }
    /// <summary>password_01's y, 0 to −0x30.</summary>
    public int Y => _y;
    public int ThumbY => _thumb;
    public bool Active => _phase != Phase.Closed;
    /// <summary>The page is on the screen, not the list.</summary>
    public bool Shown => _phase is Phase.In or Phase.Idle or Phase.Out;
    public bool Ready => _phase == Phase.Idle;

    public void Open(byte[] password)
    {
        Password = password;
        for (int row = 0; row < 8; row++)
        {
            var line = new List<byte>();
            for (int g = 0; g < 4; g++)
            {
                line.AddRange(password.AsSpan(row * 32 + g * 8, 8));
                line.Add(0xF0); line.Add(0xA2);
            }
            _text[row].Clear();
            _text[row].Print(line.ToArray());
        }
        _game.Fade2.Start(0x10, 1);
        _phase = Phase.ListOut;
        Fade();
    }

    public void Update(InputState input, uint keys)
    {
        if (Shown && _slide < 8) _slide++;                                     // the two controllers
        bool touch = _touchRepeat.Update(input.Touching ? 1u : 0u) != 0 || input.TouchTrigger;
        if (_phase == Phase.Idle) Idle(input, keys, touch); else Fade();
        _stage.Update();
    }

    private void Fade()
    {
        if (!_game.Fade2.Step()) return;
        switch (_phase)
        {
            case Phase.ListOut:
                _game.Fade2.Start(0xF, 1);
                _slide = 0;
                Move(0);
                _phase = Phase.In;
                Fade();
                break;
            case Phase.In:
                _dragging = false;
                _phase = Phase.Idle;
                break;
            case Phase.Out:                                                    // FUN_0215E30C
                Password = null;
                _game.Platform.Sound.PlayEffect(0x78, 1);
                _game.Fade2.Start(0xF, 1);
                _phase = Phase.ListIn;
                Fade();
                break;
            case Phase.ListIn:
                AlWidgetState.InputLockAll = false;                            // func_0x021B65CC
                _phase = Phase.Closed;
                break;
        }
    }

    /// <summary>0x0215E780.</summary>
    private void Close()
    {
        _game.Fade2.Start(0x10, 1);
        _phase = Phase.Out;
    }

    /// <summary>0x0215E545, then the widgets.</summary>
    private void Idle(InputState input, uint keys, bool touch)
    {
        int x = input.TouchX - BarX, y = input.TouchY;
        if (!input.Touching) _dragging = false;
        if (touch && x is >= -8 and <= 8)
        {
            if (y > Up && y < _thumb - 0x10) Jump(0);
            else if (y > _thumb + 0x10) { if (y < Down) Jump(Range); }
            else if (y >= _thumb - 0x10 && !_dragging)
            {
                _dragging = true;
                (_dragTouch, _dragThumb, _last, _moved) = (y, _thumb, y, 0);
            }
        }
        if (_dragging)
        {
            int thumb = Math.Clamp(_dragThumb + y - _dragTouch, ThumbTop, ThumbTop + ThumbTravel);
            _moved += thumb - _last;
            _last = thumb;
            if (_moved is < -8 or > 8)
            {
                _game.Platform.Sound.PlayEffect(0x78, 3);
                _moved += _moved < 1 ? 8 : -8;
            }
            _thumb = thumb;
            _y = (thumb - ThumbTop) * Range / ThumbTravel;
        }
        if ((keys & (uint)PadButtons.Up) != 0) Step(1);
        else if ((keys & (uint)PadButtons.Down) != 0) Step(-1);

        bool press = (_back.State.Flags & (4 | 8)) == 0;
        if (press && ((keys & (uint)PadButtons.B) != 0 || input.TouchTrigger && _back.Contains(input.TouchX, input.TouchY))) _back.State.SetState(_back, 4);
        if (!touch || _dragging || x is < -8 or >= 8) return;
        if (y is >= Up - 12 and < Up) Step(1);                                 // 0x0216C990 (−8, −12)–(8, 0): 0x0215E7B5
        else if (y is >= Down and < Down + 12) Step(-1);                       // 0x0216C998 (−8, 0)–(8, 12): 0x0215E7D5
    }

    private void Step(int direction)
    {
        _game.Platform.Sound.PlayEffect(0x78, 3);
        Move(direction > 0 ? _y == 0 ? Range : Math.Min(0, _y + 0x18) : _y == Range ? 0 : Math.Max(Range, _y - 0x18));
    }

    private void Jump(int y)
    {
        Move(y);
        _game.Platform.Sound.PlayEffect(0x78, 3);
    }

    private void Move(int y) => (_y, _thumb) = (y, ThumbTop + y * ThumbTravel / Range);

    /// <summary>The bottom screen over the backdrop map (BG3).</summary>
    public void Draw(IScreen screen)
    {
        int t = _slide * 0x200;                                                // LI: time / 8 in 4.12
        int x0 = -0x100000 + LinearInterpolator.FxMul(0x100000, t) >> 12;
        int x1 = -0x100000 + LinearInterpolator.FxMul(0x100000 - 0x3000, t) >> 12;
        Span<uint> left = stackalloc uint[IScreen.Height], right = stackalloc uint[IScreen.Height];
        for (int y = 0; y < IScreen.Height; y++) (left[y], right[y]) = (screen.Pixels[y * 256], screen.Pixels[y * 256 + 255]);
        _rows.DrawAt(screen, x1, _y, 0x14, 0xB0);                              // BG2, then BG0, both priority 2
        for (int i = 0; i < 8; i++) _text[i].DrawClipped(screen, x1 + 0x10, _y + 0x20 + 0x18 * i, 0, 0x14, 256, 0xB0);
        for (int y = 0; y < IScreen.Height; y++) (screen.Pixels[y * 256], screen.Pixels[y * 256 + 255]) = (left[y], right[y]);
        VsSceneArt.Draw(_art, 0x883000, 0x80, 0, screen);                      // DrawPrio 0xA1: priority 2, behind BG1
        _frame.DrawAt(screen, x0, 0);                                          // BG1, priority 1
        VsSceneArt.Draw(_art, 0x883002, x0 + BarX, Up, screen);                // 0x6F
        VsSceneArt.Draw(_art, 0x883005, x0 + BarX, _thumb, screen);
        VsSceneArt.Draw(_art, 0x883007, x0 + BarX, Down, screen);
        _stage.Draw(screen);                                                   // 0x66
        VsSceneArt.Draw(_art, 0x883001, x0 + 0x2C, 0x19, screen);              // 0x65
    }
}
