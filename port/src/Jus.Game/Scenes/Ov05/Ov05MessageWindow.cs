using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// The ov12 CommonWindow (CommonWindow.cpp, CommonWindow_Create 0x021BA49C) as DeckMake uses it
/// (created with (1, 0, 0): bottom screen). Messages come from bin/commwin.bin (<see cref="CommWinMessages"/>).
///
/// Translated:
/// - FUN_021bac28 (<see cref="Show"/>): +0xA3 = 1, +0xA1 = 0xFF. FUN_021bad2c (<see cref="Closed"/>):
///   +0xA7 while +0xA3 is clear. FUN_021bad10 (<see cref="Answer"/>): +0xA0.
/// - Window task, one step per frame: FUN_021bad90 (build; +0xA7 = +0xA6 = 0; +0xA0 = 2 for kind 2 else 1;
///   layout) → FUN_021bb6dc (button setup, FUN_021bbe54) → FUN_021bb7f4 ×8 (slides in from the right,
///   0x20 px per frame; the input lock DAT_021d5160 set by FUN_021b65bc is cleared by FUN_021b65cc at the end)
///   → kinds 1/2: FUN_021bbb18 (one frame) then FUN_021bbb48 waits for +0xA6; kinds 5/6: FUN_021bb9bc waits
///   for +0xA6; others: FUN_021bba0c waits for +0xA6 → FUN_021bbccc (one frame) → FUN_021bbd28 ×8 (slides
///   out to the left) → +0xA7 = 1.
/// - Buttons (kinds 1/2; three ALWidgets, Create links button i+1 Left(8) → i and i Right(4) → i+1; kind 1
///   hides button 2, FUN_021bbe54): initial focus +0xA0; decide mask 0x10 = A (DAT_021d28e8, ALWidgetBaseImp
///   key handler FUN_021b74bc); Left/Right follow the links, skipping a disabled target; a focus change is
///   event 1 of FUN_021bbc5c (highlight, SE 0x78/3 when not locked, FUN_021b712c); A is event 4 (+0xA0 = the
///   button index +0x124, +0xA6 = 1, SE 0x78/0); the key handler FUN_021bbc20 gives B: +0xA0 = 1 for kind 1,
///   else 2, +0xA6 = 1, SE 0x78/1 (r1 = 1 in the assembly at 0x021BBC38).
/// - Message kinds: the full-screen widget (+0x44, touch box 0xFF×0xC0, +0xAA = 1) is decided by A or by a
///   touch (FUN_021b6fe4): FUN_021bbaec sets +0xA6 = 1 and plays SE 0x78/0; +0xA0 keeps its value 1.
/// - Layout (FUN_021bad90): width = max(+1, 0x12 for kinds 1/2 else 8)·0xC + 0x10 rounded up to 8; height =
///   lines·0x10 + 0x10, +0x18 for kinds 1/2, +8 for kinds 3/4/6..9; centred on (0x80, 0x60); line i at
///   (8, (kinds 3/4/6..9 ? 0x10 : 8) + 0x10·i); buttons 0x40×0x18 at x = 0x38 + 0x50·i (kind 1) or
///   0x18 + 0x48·i (kind 2), y = height − 0x20 (FUN_021bbe54).
///
/// Not translated (unknown here): the window art (common/win_c00.dig/.atm), button labels (FUN_021bcc28),
/// the palette glows and the screen effect FUN_02073f24 (+0xA5); touch on the buttons (+0xAA = 0: focus
/// first, then decide, FUN_021b6fe4); which touch phase (press 0x10000 or release 0x20000) decides the message
/// widget — the port uses the touch-down frame. Whether keys reach the buttons during the slide-in is not
/// resolved; the port takes input only once the window waits. The order of the window task and the scene
/// task within a frame is the caller's update order.
/// </summary>
public sealed class Ov05MessageWindow
{
    private enum State { Idle, Build, Setup, SlideIn, PreWait, Wait, PreClose, SlideOut }

    private readonly JusGame _game;
    private readonly CommWinMessages _messages;
    private readonly AlftFont _font;
    private State _state = State.Idle;
    private int _id = -1;
    private bool _requested;   // +0xA3
    private bool _decided;     // +0xA6
    private bool _closed;      // +0xA7
    private int _step;         // +0x9D

    /// <summary>FUN_021BACE0 (ov12): +0xA6 = 1, the same flag a decide sets; the window then closes as after a
    /// decide (used by callers that close a kind-5 message themselves, e.g. ov07 FUN_021516F0).</summary>
    public void RequestClose() => _decided = true;

    public Ov05MessageWindow(JusGame game, CommWinMessages messages, AlftFont font)
    {
        _game = game;
        _messages = messages;
        _font = font;
    }

    /// <summary>A message is requested or on screen.</summary>
    public bool Open => _requested || _state != State.Idle;
    /// <summary>+0xA0.</summary>
    public int Answer { get; private set; }
    /// <summary>+0x98 → +0x64: the message id.</summary>
    public int MessageId => _id;
    /// <summary>The focused button (+0xA0 while the window waits).</summary>
    public int Focus => Answer;
    /// <summary>+0x9C.</summary>
    public int Kind => _id < 0 ? 0 : _messages.Kind(_id);
    /// <summary>Usable buttons: kind 1 → 2, kind 2 → 3, otherwise none (FUN_021bb6dc / FUN_021bbe54).</summary>
    public int Buttons => Kind switch { 1 => 2, 2 => 3, _ => 0 };
    /// <summary>The window waits for input (FUN_021bbb48 / FUN_021bba0c / FUN_021bb9bc).</summary>
    public bool Waiting => _state == State.Wait;

    /// <summary>FUN_021bac28.</summary>
    public void Show(int id)
    {
        _id = id;
        _requested = true;
    }

    /// <summary>FUN_021bad2c: +0xA7 once the window has slid out, 0 while a request is pending.</summary>
    public bool Closed => !_requested && _closed;

    /// <summary>One frame of the window task.</summary>
    public void Update()
    {
        switch (_state)
        {
            case State.Idle:                                     // FUN_021bad90 waits for +0xA3
                if (!_requested) return;
                _requested = false;
                _closed = false;
                _decided = false;
                Answer = Kind == 2 ? 2 : 1;
                _step = 0;
                _state = State.Setup;
                break;
            case State.Setup:                                    // FUN_021bb6dc
                _state = State.SlideIn;
                break;
            case State.SlideIn:                                  // FUN_021bb7f4
                if (++_step < 8) return;
                _step = 0;
                _state = Kind is 1 or 2 ? State.PreWait : State.Wait;
                break;
            case State.PreWait:                                  // FUN_021bbb18
                _state = State.Wait;
                break;
            case State.Wait:                                     // FUN_021bbb48 / FUN_021bba0c / FUN_021bb9bc
                Input();
                if (_decided) _state = State.PreClose;
                break;
            case State.PreClose:                                 // FUN_021bbccc
                _state = State.SlideOut;
                break;
            case State.SlideOut:                                 // FUN_021bbd28
                if (++_step <= 7) return;
                _step = 0;
                _closed = true;
                _state = State.Idle;
                break;
        }
    }

    private void Input()
    {
        var input = _game.Platform.Input;
        uint trg = (uint)input.Trigger;
        int kind = Kind;
        if (kind is 5 or 6) return;                              // set from outside only
        var snd = _game.Platform.Sound;
        if (kind is not (1 or 2))
        {
            if ((trg & 0x10) != 0 || input.TouchTrigger)         // FUN_021bbaec
            {
                _decided = true;
                snd.PlayEffect(0x78, 0);
            }
            return;
        }
        if ((trg & 0x10) != 0)                                   // decide mask DAT_021d28e8 → FUN_021bbc5c event 4
        {
            _decided = true;
            snd.PlayEffect(0x78, 0);
            return;
        }
        if (trg == 0) return;
        // FUN_021b74bc: the links of the focused button, then the key handler FUN_021bbc20
        int target = -1;
        if ((trg & 0x8) != 0 && Answer > 0) target = Answer - 1;
        if ((trg & 0x4) != 0 && Answer < Buttons - 1) target = Answer + 1;
        if ((trg & 0x20) != 0)
        {
            Answer = kind == 1 ? 1 : 2;
            _decided = true;
            snd.PlayEffect(0x78, 1);
        }
        if (target >= 0 && !_decided)
        {
            Answer = target;                                     // FUN_021bbc5c event 1
            snd.PlayEffect(0x78, 3);
        }
    }

    /// <summary>Placeholder drawing (the window art is not ported): the translated layout as a plain panel.</summary>
    public void Draw(IScreen screen)
    {
        if (_state is State.Idle or State.Setup) return;
        int kind = Kind;
        bool buttons = kind is 1 or 2;
        bool tall = kind is 3 or 4 or >= 6 and <= 9;
        int w = Math.Max(_messages.Width(_id), buttons ? 0x12 : 8) * 0xC + 0x10;
        w = (w + 7) & ~7;
        int lines = _messages.LineCount(_id);
        int h = lines * 0x10 + 0x10 + (buttons ? 0x18 : 0) + (tall ? 8 : 0);
        int x0 = 0x80 - w / 2, y0 = 0x60 - h / 2;
        if (_state == State.SlideIn) x0 += 0x100 - _step * 0x20;
        else if (_state == State.SlideOut) x0 -= _step * 0x20;
        Fill(screen, x0, y0, w, h, 0xFF101830);
        var canvas = new TextCanvas(_font, w, 16 * Math.Max(1, lines));
        for (int i = 0; i < lines; i++)
        {
            canvas.CursorX = 0;
            canvas.CursorY = i * 16;
            canvas.Print(_messages.Line(_id, i));
        }
        canvas.Draw(screen, x0 + 8, y0 + (tall ? 0x10 : 8));
        for (int i = 0; i < Buttons; i++)
        {
            int bx = x0 + (kind == 1 ? 0x38 + i * 0x50 : 0x18 + i * 0x48);
            Fill(screen, bx, y0 + h - 0x20, 0x40, 0x18, i == Answer ? 0xFF6070C0 : 0xFF303850);
        }
    }

    private static void Fill(IScreen s, int x, int y, int w, int h, uint c)
    {
        var px = s.Pixels;
        for (int yy = Math.Max(0, y); yy < Math.Min(IScreen.Height, y + h); yy++)
            for (int xx = Math.Max(0, x); xx < Math.Min(IScreen.Width, x + w); xx++)
                px[yy * IScreen.Width + xx] = c;
    }
}
