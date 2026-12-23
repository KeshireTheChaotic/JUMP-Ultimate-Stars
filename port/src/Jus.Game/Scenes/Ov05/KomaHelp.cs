using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// KomaHelp (KomaHelp.cpp, ov05): the explanation cursor DeckMake opens on Select. Translation of KomaHelp_Create
/// 0x0215D144(mode) and its code 0x0215DE50…0x0215E098.
/// <list type="bullet">
/// <item>Work 0xF4 bytes: +0 the CommonInfo (func_0x021BCF1C(0x15, −1, 0, 0)), +8 the task, +0xC the widget group
/// (skinned, r3 = 1 at 0x0215D348), +0x10 the close widget (record 0x021701A4: shortcut B, plus Select through
/// 0x021B77A8; +0xB1; handler 0x0215E068), +0xEC the mode, +0xF0 done (FUN_0215DEB8).</item>
/// <item>Mode 0 (the list): 14 widgets 0x02170474, 5 at the bottom 0x021702C4, 3 at the right 0x021701C8; mode 1 (the
/// editor): 4 tool widgets 0x02170234, 7 reserve widgets 0x02170378 and 5 × 4 cells from the template 0x02170180 at
/// (24 + 48x, 24 + 48y). Every widget's id (+0x124) is its record's first word, a CommonInfo message; links as
/// KomaHelp_Create sets them (rows 0x0216D690 / 0x0216D698, 0x02170674). Boxes from the static initializer
/// 0x0216E0EC.</item>
/// <item>+0xE4 FUN_0215E098: event 1 shows the widget's message (func_0x021BD730(info, id, 0)); event 4 on message
/// 0x7D closes (FUN_0215DEEC, SE 0x78/1), on any other unlocks input (func_0x021B65CC).</item>
/// <item>Skin FUN_0215DF34 (sprite 0x840000, prio 0x1F) / follow FUN_0215DFFC: the skin jumps to the focused widget
/// and plays SE 0x78/3 when that widget is not locked.</item>
/// <item>Close (B or Select through the close widget, or message 0x7D): FUN_02073EF0(7, 0) starts the second
/// fade channel (0x0214BD70); FUN_0215DF14 steps it each frame (FUN_02073840 = FUN_0207387C: +4, level = counter
/// &gt;&gt; 0, done at 16) and sets done on the frame after it finished, i.e. five frames after the press.</item>
/// </list>
/// Not translated: the visuals of the fade-channel kinds 6 (open, 0x02073BA0) and 7 (close, 0x02073BC4); the open
/// state is only the channel's timing here.
/// </summary>
public sealed class KomaHelp
{
    private sealed class W
    {
        public required int Message;
        public int X, Y, X0, Y0, X1, Y1;
        public readonly List<(int Mask, W Target)> Links = [];
        public bool Close;
    }

    private const uint Base = 0x0217017C, TblBase = 0x0216D66C;
    private readonly JusGame _game;
    private readonly byte[] _rec, _tbl;
    private readonly CommonInfo _info;
    private readonly SpriteActor _skin;
    private readonly FocusFollow<W> _follow = new();
    private readonly PaletteAnimation _pulse;
    private readonly List<W> _items = [];
    private readonly W _close;
    private W _focus;
    private readonly PadRepeat _pad = new();
    private Action? _task;
    private int _fade, _frame, _lockUntil;
    private bool _fadeDone;

    public int Mode { get; }
    /// <summary>+0xF0 (FUN_0215DEB8).</summary>
    public bool Finished { get; private set; }
    /// <summary>The focused widget's message id.</summary>
    public int Message => _focus.Message;
    /// <summary>Index of the focused widget in creation order.</summary>
    public int FocusIndex => _items.IndexOf(_focus);
    public bool Ready => !AlWidgetState.InputLockAll && _frame >= _lockUntil && _task == Running;

    public KomaHelp(JusGame game, int mode)
    {
        _game = game;
        Mode = mode;
        var t = game.Tables ?? throw new InvalidDataException("KomaHelp needs the JUS tables (re-run jus extract)");
        _rec = t.ReadOv05(Base, 0x514) ?? throw new InvalidDataException("ov05 0x0217017C not exported (re-run jus extract)");
        _tbl = t.ReadOv05(TblBase, 0x34) ?? throw new InvalidDataException("ov05 0x0216D66C not exported (re-run jus extract)");
        AlWidgetState.InputLockAll = true;                                     // func_0x021B65BC
        var res = new ResourceManager(game.Platform.Assets);
        res.Mount("deckmake/deckmake.aar");
        res.Mount(Str(U32(0x0217017Cu)));                                      // DAT_0217017C
        _info = new CommonInfo(game, 0x15, -1, 0, engine: 0);
        var bank = VsSceneArt.Bank(res, 0x840000);
        _skin = new SpriteActor(bank.Item1, bank.Item2, 0x840000);
        // CommonPaletteAnime_Create(palette, 1, 2, 5, 0x80); +0x16 = +0x18 = 0x7400, +0x1A = 0x20, +0x1C = 3, +0x1B = 1
        _pulse = new PaletteAnimation(bank.Item1.Texture, 1, 2, 5) { P16 = 0x7400, P18 = 0x7400, P1A = 32, Flags1C = 3 };
        _close = Make(0x021701A4u);
        _close.Close = true;

        if (mode == 0)
        {
            var a = Range(0x02170474u, 14);
            var b = Range(0x021702C4u, 5);
            var c = Range(0x021701C8u, 3);
            for (int i = 0; i < 7; i++) { Link(a[i + 1], 8, a[i]); Link(a[i], 4, a[i + 1]); }
            for (int i = 8; i < 13; i++) { Link(a[i + 1], 8, a[i]); Link(a[i], 4, a[i + 1]); }
            for (int i = 0; i < 4; i++) { Link(b[i + 1], 4, b[i]); Link(b[i], 8, b[i + 1]); }
            for (int i = 0; i < 2; i++) { Link(c[i + 1], 1, c[i]); Link(c[i], 2, c[i + 1]); }
            for (int i = 0; i < 6; i++)
            {
                Link(a[i], 2, a[i + 8]);
                Link(a[i + 8], 1, a[i]);
                Link(a[i + 8], 2, b[(sbyte)_tbl[(int)(0x0216D698u - TblBase) + i]]);
            }
            for (int i = 0; i < 5; i++) Link(b[i], 1, a[(sbyte)_tbl[(int)(0x0216D690u - TblBase) + i]]);
            Link(a[6], 2, a[13]);
            Link(a[7], 2, c[0]);
            Link(a[13], 4, c[0]);
            Link(c[0], 1, a[7]);
            Link(c[2], 2, b[0]);
            for (int i = 0; i < 3; i++) Link(c[i], 8, a[13]);
            _focus = a[0];
        }
        else
        {
            var r = Range(0x02170234u, 4);
            for (int i = 0; i < 3; i++) { Link(r[i + 1], 1, r[i]); Link(r[i], 2, r[i + 1]); }
            var s = Range(0x02170378u, 7);
            for (int i = 0; i < 6; i++) { Link(s[i + 1], 1, s[i]); Link(s[i], 2, s[i + 1]); }
            var g = new W[20];
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 5; x++)
                {
                    var w = Make(0x02170180u);                                 // copied to 0x02172328 with x / y set
                    w.X = x * 0x30 + 0x18; w.Y = y * 0x30 + 0x18;
                    g[y * 5 + x] = w;
                }
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++) { Link(g[y * 5 + x + 1], 8, g[y * 5 + x]); Link(g[y * 5 + x], 4, g[y * 5 + x + 1]); }
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 5; x++) { Link(g[y * 5 + x + 5], 1, g[y * 5 + x]); Link(g[y * 5 + x], 2, g[y * 5 + x + 5]); }
            for (int i = 0; i < 4; i++) Link(r[i], 8, i < 3 ? g[4] : g[9]);
            Link(g[4], 4, r[0]);
            Link(g[9], 4, r[3]);
            for (int i = 0; i < 7; i++) Link(s[i], 8, g[_rec[(int)(0x02170674u - Base) + i] * 5 + 4]);
            Link(g[14], 4, s[0]);
            Link(g[19], 4, s[3]);
            Link(r[3], 2, s[0]);
            Link(s[0], 1, r[3]);
            _focus = g[0];
        }
        _task = FirstFrame;                                                    // FUN_0215DEC0
        _fade = 0; _fadeDone = false;                                          // FUN_02073EF0(6, 0)
    }

    private uint U32(uint a) => BinaryPrimitives.ReadUInt32LittleEndian(_rec.AsSpan((int)(a - Base)));
    private short S16(uint a) => BinaryPrimitives.ReadInt16LittleEndian(_rec.AsSpan((int)(a - Base)));
    private string Str(uint a)
    {
        var t = _game.Tables!.ReadOv05(a, 0x20);
        if (t is null) throw new InvalidDataException($"ov05 0x{a:X8} not exported");
        return System.Text.Encoding.ASCII.GetString(t, 0, Array.IndexOf(t, (byte)0));
    }

    /// <summary>FUN_0215E9E4: position +0x10, box +0x14; id = the record's first word.</summary>
    private W Make(uint rec)
    {
        var w = new W
        {
            Message = (int)U32(rec), X = S16(rec + 0x10), Y = S16(rec + 0x12),
            X0 = S16(rec + 0x14), Y0 = S16(rec + 0x16), X1 = S16(rec + 0x18), Y1 = S16(rec + 0x1A),
        };
        _items.Add(w);
        return w;
    }

    private W[] Range(uint rec, int n) => Enumerable.Range(0, n).Select(i => Make(rec + (uint)i * 0x24)).ToArray();

    private static void Link(W w, int mask, W target)
    {
        int i = w.Links.FindIndex(l => l.Mask == mask);
        if (i >= 0) w.Links[i] = (mask, target); else w.Links.Add((mask, target));
    }

    private bool Locked => AlWidgetState.InputLockAll || _frame < _lockUntil;
    private void Sound(int n) => _game.Platform.Sound.PlayEffect(0x78, n);

    /// <summary>FUN_0207387C on the second fade channel: +4 a step, done at 16; returns whether it had finished.</summary>
    private bool FadeStep()
    {
        if (_fadeDone) return true;
        _fade += 4;
        if (_fade > 0xF) _fadeDone = true;
        return false;
    }

    /// <summary>FUN_0215DEC0: unlock input, then FUN_02073840 every frame.</summary>
    private void FirstFrame()
    {
        AlWidgetState.InputLockAll = false;
        _lockUntil = 0;
        _task = Running;
        Focus(_focus, true);
    }

    private void Running() => FadeStep();

    /// <summary>SetState(1) with +0xE4 event 1; the skin follow FUN_0215DFFC (SE 0x78/3 when not locked) comes after the
    /// frame's input (<see cref="FocusFollow{T}"/>).</summary>
    private void Focus(W w, bool force = false)
    {
        if (w == _focus && !force) return;
        _focus = w;
        _info.Show(w.Message);                                                 // FUN_0215E098 event 1
        _follow.Request(w);
    }

    /// <summary>+0xE4 event 4 / the close widget's handler 0x0215E068.</summary>
    private void Press(W w)
    {
        AlWidgetState.InputLockAll = true;                                     // +0xB1
        if (w.Close || w.Message == 0x7D)
        {
            _fade = 0; _fadeDone = false;                                      // FUN_0215DEEC: FUN_02073EF0(7, 0)
            _task = Closing;
            Sound(1);
            return;
        }
        AlWidgetState.InputLockAll = false;                                    // func_0x021B65CC
    }

    /// <summary>FUN_0215DF14.</summary>
    private void Closing()
    {
        if (FadeStep()) Finished = true;
    }

    public void Update(InputState input)
    {
        if (Finished) return;
        _frame++;
        _info.Update();
        _skin.Update();
        _pulse.Update();
        if (_task == Running && !Locked)
        {
            uint trg = (uint)input.Trigger;
            uint rep = trg | _pad.Update((uint)input.Held);
            if (input.TouchEdge())
            {
                foreach (var w in _items)
                {
                    if (w.Close) continue;
                    int dx = input.TouchX - w.X, dy = input.TouchY - w.Y;
                    if (dx < w.X0 || dx >= w.X1 || dy < w.Y0 || dy >= w.Y1) continue;
                    if (w == _focus) Press(w); else Focus(w);                  // FUN_021B6FE4 (+0xAA = 0)
                    break;
                }
            }
            if (_task == Running && !Locked)
            {
                if ((trg & 0x10) != 0) Press(_focus);
                else
                    foreach (var (mask, target) in _focus.Links.ToArray())
                        if ((mask & rep) == mask) Focus(target);
            }
            if (_task == Running && !Locked && (trg & (0x20 | 0x4000)) != 0) Press(_close);   // shortcuts B / Select
        }
        _follow.Update((_, _) => { if (!Locked) Sound(3); });
        _task?.Invoke();
    }

    /// <summary>FUN_0215DE50: the widgets, skin and CommonInfo are destroyed and input is unlocked (func_0x021B65CC).</summary>
    public void Destroy() => AlWidgetState.InputLockAll = false;

    public void Draw(IScreen top, IScreen bottom)
    {
        _info.Draw(top);
        _skin.X = _focus.X; _skin.Y = _focus.Y;
        _skin.Draw(bottom);
    }
}
