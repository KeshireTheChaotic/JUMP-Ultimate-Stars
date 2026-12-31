using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov05;

/// <summary>A widget of a Database page (ALWidgetImp::Create through FUN_0215E9E4, or the list box).</summary>
public sealed class DbWidget
{
    public required int Id;                                  // +0x124
    public int X, Y;                                         // position (relative to the page's root)
    public short X0, Y0, X1, Y1;                             // collision box (half-open, relative to the position)
    public SpriteActor? Sprite;
    public int Idle, PressMotion;                            // states 0–3 / 4–7 (func_0x021B3F78 / 0x021B3FC4)
    public int Shortcut;                                     // +0xC0 list (func_0x021B77A8)
    public bool Aa, Ab = true;                               // +0xAA, +0xAB
    public bool LockAll;                                     // +0xB1
    public bool Locked;                                      // +0xA8 (func_0x021B65D8 / 0x021B65E0)
    public bool Focus, Pressed;                              // flags 1, 4
    public int DrawPrio;                                     // FUN_0214D494
    public int Skin;                                         // record +0x20, 0 → DAT_021D5154
    public bool ThreeD;                                      // sprite on display 0x0203B404 (the 3D layer)
    public readonly List<(int Mask, DbWidget? Target)> Links = [];   // vfunc 0x160
    public Action<DbWidget>? Handler;                        // OnStart(4) without a sprite, OnEnd(4) with one
    public Action<DbWidget, int>? OnAnySet;                  // +0xE4
    public Func<DbWidget, uint, DbWidget?, DbWidget?>? LinkOverride;   // +0xEC
    public Action<DbWidget>? OnFocus;                        // +0xDC
    public DbList? List;
}

/// <summary>
/// The list box (ov12 class 0x021D149C, func_0x021ACB3C) as Database sets it up: margin +0x13C = 1, wrap +0x140 = 1,
/// paging +0x141 = 1, +0x144 = 0, row height 0x10 (func_0x021AD6CC), the text in palette 6 and mode 0 (text vfunc
/// 0xA8 / 0xA4). Rows: add func_0x021ACE90(list, text, value), clear func_0x021AD110, replace the text
/// func_0x021ADAF8; the row value is row · 0x24 + list data +0x20 + 0x18 (FUN_021696D4). The mechanics are those of
/// <see cref="KomaList"/>: set cursor vfunc 0x198 FUN_021ACD04, set scroll vfunc 0x1A0 FUN_021AD7C8 (mode 0), page
/// vfunc 0x1A4 FUN_021ADB60, keys FUN_021AD1A4, touch FUN_021ADD64.
/// </summary>
public sealed class DbList(AlftFont font, int x, int y, int width, int height)
{
    public const int RowHeight = 0x10, Margin = 1;
    public int X { get; } = x;
    public int Y { get; } = y;
    public int Width { get; } = width;
    public int Height { get; } = height;
    public int VisibleRows => Height / RowHeight;
    public readonly List<(byte[] Text, int Value)> Rows = [];
    public int Cursor { get; private set; }
    public int Scroll { get; private set; }
    public int ScrollRow => Scroll / RowHeight;
    public Action? CursorCallback;                           // +0x14C
    public Action? CursorMoved;                              // the skin's follow function (vfunc 0x168), at once
    public AlftFont Font => font;

    /// <summary>The scroll bar (FUN_021697D4 with the thumb FUN_02169998; FUN_0216CC74 with FUN_0216CE3C), hidden while all rows
    /// fit. The sprites are 0x800000 / 0x800004 / 0x800002 of database/scroll_obj.aar.</summary>
    public ScrollBar Bar { get; } = new(height, 0xE, 0x20) { Box = (-7, 0, 7, height), ThumbBox = (-7, 0, 7, 0x20) };

    /// <summary>vfunc_31 0x021AC85C. The scene sets no key sound (DAT_021D514C); the skin's follow function plays it.</summary>
    public void Scrolled(ScrollCommand command, int value)
    {
        if (command == ScrollCommand.Row) SetScroll(ScrollRow + value, wrap: true);
        else if (command == ScrollCommand.Page) Page(value);
        else if (command == ScrollCommand.To && value != ScrollRow) SetScroll(value);
    }

    public void Add(byte[] text, int value) => Rows.Add((text, value));
    public void Clear() { Rows.Clear(); Cursor = 0; Scroll = 0; }
    public void Replace(int row, byte[] text) => Rows[row] = (text, Rows[row].Value);

    /// <summary>vfunc 0x198 = FUN_021ACD04.</summary>
    public void SetCursor(int index)
    {
        if (index == Cursor) return;
        Cursor = index;
        int scroll = Scroll * 0x1000, h = Height, rh = RowHeight;
        while (h != 0)
        {
            int below = (Cursor + Margin) * rh * 0x1000 - scroll;
            if (!(h * 0x1000 <= below)) break;
            if ((uint)(rh * Rows.Count - h) < (uint)((scroll >> 12) + rh)) break;
            scroll += rh * 0x1000;
        }
        while (rh * (Cursor - Margin) * 0x1000 - scroll < 0 && scroll - rh * 0x1000 >= 0)
            scroll -= rh * 0x1000;
        Scroll = scroll >> 12;
        CursorCallback?.Invoke();
        CursorMoved?.Invoke();
    }

    /// <summary>vfunc 0x1A0 = FUN_021AD7C8; <paramref name="wrap"/> is its mode 1.</summary>
    public void SetScroll(int row, bool wrap = false)
    {
        row = ScrollBar.Target(row, Rows.Count, VisibleRows, wrap);
        int scroll = row * RowHeight;
        if (scroll == Scroll) return;
        Scroll = scroll;
        if (Cursor < row + Margin) SetCursor(row + Margin);
        else if (row - Margin + VisibleRows - 1 < Cursor) SetCursor(row - Margin + VisibleRows - 1);
        else CursorMoved?.Invoke();
    }

    /// <summary>vfunc 0x1A4 = FUN_021ADB60 (+0x140 wrap = 1, +0x144 = 0).</summary>
    public void Page(int dir)
    {
        int count = Rows.Count, vis = VisibleRows;
        int i1, i2;
        if (dir < 1)
        {
            i1 = Cursor - vis; i2 = ScrollRow - vis;
            if (i1 < 0) { if (Cursor == 0) { i1 = count - 1; i2 = count - vis; } else { i1 = 0; i2 = 0; } }
        }
        else
        {
            i1 = Cursor + vis; i2 = ScrollRow + vis;
            if (count < i1) { if (count - 1 == Cursor) { i1 = 0; i2 = 0; } else { i2 = count - vis; i1 = count - 1; } }
        }
        i1 = Math.Min(i1, count - 1) < 0 ? 0 : count - 1 <= i1 ? count - 1 : i1;
        i2 = Math.Min(i2, count - vis) < 0 ? 0 : count - vis <= i2 ? count - vis : i2;
        if (i1 == Cursor) return;
        SetScroll(i2);
        SetCursor(i1);
    }

    /// <summary>The rows inside the list box, at (ox, oy) = the list's screen position: the text on the 3D layer and
    /// the inline glyph sprites (OBJs, DrawPrio 0x5F).</summary>
    public void Draw(DbScreen screen, int ox, int oy, int palette)
    {
        int left = ox, top = oy, right = ox + Width, bottom = oy + Height;
        for (int r = 0; r <= VisibleRows; r++)
        {
            int i = ScrollRow + r;
            if (i >= Rows.Count) break;
            int y = oy + i * RowHeight - Scroll;
            if (y + RowHeight <= top || y >= bottom) continue;
            var canvas = new TextCanvas(font, Width, RowHeight) { PaletteIndex = palette };
            canvas.Print(Rows[i].Text);
            screen.ThreeD(0x60, s => canvas.DrawClipped(s, ox, y, left, top, right, bottom));
            foreach (var g in canvas.Inline)
                if (g.Node is SpriteActor a)
                {
                    int gx = ox + g.X, gy = y + g.Y;
                    screen.Obj(0x5F, s => { a.X = gx; a.Y = gy; a.DrawClipped(s, left, top, right, bottom); });
                }
        }
    }
}

/// <summary>
/// The widget engine pieces a Database page uses (one root group per page; see <see cref="AlWidgetState"/> and
/// Input's notes): the pad (FUN_021B74BC on the focused widget: A on the trigger presses, otherwise the links with
/// trigger | repeat (FUN_02028F98)), touch (FUN_021B6FE4 on the pen-down edge; the hit test takes the widgets in
/// creation order, then the list), the shortcut keys on the trigger (0x021B54C4), locks (FUN_021B712C: global
/// DAT_021D5160, the 2-frame press lock, the widget and the root group), presses (FUN_021B59A4: +0xB1 locks all
/// input; a widget without a sprite runs its handler at once (OnStart(4)), one with a sprite binds its pressed motion
/// and runs the handler when that motion ends (OnEnd(4))), and the root's show motion.
/// </summary>
public abstract class DbPage
{
    protected readonly DatabaseScene S;
    protected readonly JusGame G;
    protected readonly ResourceManager R;
    protected readonly List<DbWidget> Widgets = [];
    private readonly FocusFollow<DbWidget> _follow = new();
    private readonly Dictionary<int, (DstxBank Bank, AlmtMotionSet Motions)> _banks = [];
    private readonly PadRepeat _pad = new();
    private int _frame, _lockUntil;
    private int _showT = -1, _showX, _showY;
    private Action? _showEnd;
    protected readonly List<PaletteAnimation> PaletteAnims = [];

    public DbWidget? Focus { get; private set; }
    public bool RootLocked { get; protected set; }
    public int RootX { get; protected set; }
    public int RootY { get; protected set; }
    public IReadOnlyList<DbWidget> Buttons => Widgets;

    protected DbPage(DatabaseScene scene)
    {
        S = scene;
        G = scene.Game;
        R = new ResourceManager(G.Platform.Assets);
        AlWidgetState.InputLockAll = true;                                   // func_0x021B65BC
    }

    protected SpriteActor Sprite(int bank, int motion)
    {
        if (!_banks.TryGetValue(bank, out var b)) _banks[bank] = b = VsSceneArt.Bank(R, bank);
        return new SpriteActor(b.Bank, b.Motions, motion);
    }

    protected static TileBackground Bg(ResourceManager r, string dig, string atm)
        => new(DsigImage.Load(r, dig), AltmMap.Load(r, atm));

    /// <summary>FUN_0215E9E4(group, record, sprite, drawPrio, 0): position and box from the record; a shortcut key sets
    /// +0xAA = 1, +0xAB = 0; the record's handler (+0x1C) becomes OnStart(4) or OnEnd(4).</summary>
    protected DbWidget Button(ReadOnlySpan<byte> rec, int id, SpriteActor? sprite, int drawPrio, Action<DbWidget>? handler)
    {
        var w = new DbWidget
        {
            Id = id,
            X = BinaryPrimitives.ReadInt16LittleEndian(rec[0x10..]), Y = BinaryPrimitives.ReadInt16LittleEndian(rec[0x12..]),
            X0 = BinaryPrimitives.ReadInt16LittleEndian(rec[0x14..]), Y0 = BinaryPrimitives.ReadInt16LittleEndian(rec[0x16..]),
            X1 = BinaryPrimitives.ReadInt16LittleEndian(rec[0x18..]), Y1 = BinaryPrimitives.ReadInt16LittleEndian(rec[0x1A..]),
            Shortcut = BinaryPrimitives.ReadInt32LittleEndian(rec[0xC..]),
            Idle = BinaryPrimitives.ReadInt32LittleEndian(rec[4..]), PressMotion = BinaryPrimitives.ReadInt32LittleEndian(rec[8..]),
            Skin = (sbyte)rec[0x20],
            DrawPrio = drawPrio,
            Sprite = sprite,
        };
        if (w.Shortcut != 0) { w.Aa = true; w.Ab = false; }
        if (BinaryPrimitives.ReadInt32LittleEndian(rec[0x1C..]) != 0) w.Handler = handler;
        Widgets.Add(w);
        return w;
    }

    protected static void Link(DbWidget w, int mask, DbWidget? target)
    {
        int i = w.Links.FindIndex(l => l.Mask == mask);
        if (i >= 0) w.Links[i] = (mask, target); else w.Links.Add((mask, target));
    }

    public bool Locked(DbWidget w) => AlWidgetState.InputLockAll || _frame < _lockUntil || w.Locked || RootLocked;

    protected void Unlock() { AlWidgetState.InputLockAll = false; _lockUntil = 0; }   // func_0x021B65CC

    /// <summary>func_0x021B6214(widget, 1).</summary>
    protected void SetFocus(DbWidget w)
    {
        if (w.Focus) return;
        if (Focus is { } old) old.Focus = false;
        w.Focus = true;
        Focus = w;
        w.OnAnySet?.Invoke(w, 1);
        w.OnFocus?.Invoke(w);
        _follow.Request(w);
    }

    protected void Press(DbWidget w)
    {
        if (w.Pressed) return;
        if (w.LockAll) AlWidgetState.InputLockAll = true;
        else if (!AlWidgetState.InputLockAll && _lockUntil <= _frame) _lockUntil = _frame + 2;
        w.Pressed = true;
        w.OnAnySet?.Invoke(w, 4);
        if (w.Sprite is null) w.Handler?.Invoke(w);
        else w.Sprite.SetMotion(w.PressMotion);
    }

    /// <summary>FUN_021B7170.</summary>
    protected static void EndPress(DbWidget w)
    {
        w.Sprite?.JumpToEnd();
        w.Pressed = false;
    }

    /// <summary>Start the root's show motion: position (x, y) → (0, 0) over 8 frames, interpolator 'LI' 0x494C; at the
    /// end (OnEnd(0x10), func_0x021B6760) <paramref name="end"/> runs.</summary>
    protected void Show(int x, int y, Action end)
    {
        _showT = 0; _showX = x; _showY = y;
        RootX = x; RootY = y;
        _showEnd = end;
    }

    public void Update()
    {
        _frame++;
        Dispatch();
        if (_showT >= 0)
        {
            _showT++;
            RootX = _showX - _showX * _showT / 8;
            RootY = _showY - _showY * _showT / 8;
            if (_showT >= 8) { _showT = -1; RootX = RootY = 0; _showEnd?.Invoke(); }
        }
        foreach (var w in Widgets.ToArray())
        {
            if (w.Sprite is not { } s) continue;
            s.Update();
            int want = w.Pressed ? w.PressMotion : w.Idle;
            if (s.MotionId != want) s.SetMotion(want);
            if (w.Pressed && !s.Looping && s.Ended)
            {
                w.Pressed = false;
                w.Handler?.Invoke(w);
            }
        }
        foreach (var a in PaletteAnims) a.Update();
        Task();
    }

    protected virtual void Task() { }

    private void Dispatch()
    {
        var input = G.Platform.Input;
        uint trg = (uint)input.Trigger;
        uint rep = trg | _pad.Update((uint)input.Held);
        var bar = TouchBar(input);
        if (bar.Hit) Widgets.First(w => w.List is not null).List!.Scrolled(bar.Command, bar.Value);
        else if (input.TouchEdge()) Touch(input);
        if (Focus is { } leaf && !Locked(leaf))
        {
            if (leaf.List is { } l) ListKeys(leaf, l, trg, rep);
            else if ((trg & (uint)PadButtons.A) != 0) Press(leaf);
            else Follow(leaf, rep);
        }
        _follow.Update((w, _) => { if (!Locked(w)) S.Sound(3); });          // FUN_021683B0 / 02169760 / 0216BDC8 / 0216CC00
        foreach (var w in Widgets.ToArray())
        {
            if (w.Shortcut == 0 || (trg & (uint)w.Shortcut) != (uint)w.Shortcut || Locked(w)) continue;
            if (!w.Aa && !w.Focus) { SetFocus(w); continue; }
            if (w.Ab) SetFocus(w);
            Press(w);
        }
    }

    private (bool Hit, ScrollCommand Command, int Value) TouchBar(InputState input)
    {
        if (Widgets.FirstOrDefault(w => w.List is not null) is not { List: { } l } listWidget) return default;
        l.Bar.Place(l.ScrollRow, l.Rows.Count, l.VisibleRows);
        (l.Bar.X, l.Bar.Y) = (RootX + l.X + l.Width + 8, RootY + l.Y);
        return l.Bar.Touch(input, Locked(listWidget));
    }

    private SpriteActor[]? _barSprites;

    /// <summary>The page's scroll bar: arrows at its margins, the thumb 0x10 below its node, DrawPrio 0x5F.</summary>
    protected void DrawBar(DbScreen screen, DbList l)
    {
        _barSprites ??= [Sprite(0x800000, 0x800000), Sprite(0x800000, 0x800004), Sprite(0x800000, 0x800002)];
        var bar = l.Bar;
        bar.Place(l.ScrollRow, l.Rows.Count, l.VisibleRows);
        if (!bar.Visible) return;
        int x = RootX + l.X + l.Width + 8, y = RootY + l.Y;
        Put(screen, _barSprites[0], x, y + 0xE, 0x5F);
        Put(screen, _barSprites[1], x, y + bar.Length - 0xE, 0x5F);
        Put(screen, _barSprites[2], x, y + bar.Thumb + 0x10, 0x5F);
    }

    private void Touch(InputState input)
    {
        int x = input.TouchX, y = input.TouchY;
        foreach (var w in Widgets)
        {
            if (w.List is { } l)
            {
                int lx = x - (RootX + l.X), ly = y - (RootY + l.Y);
                if (lx < 0 || ly < 0 || lx >= l.Width || ly >= l.Height) continue;
                if (Locked(w)) return;
                int row = l.ScrollRow + ly / DbList.RowHeight;                  // FUN_021ADD64
                if (row < 0 || row >= l.Rows.Count) return;
                if (row == l.Cursor && w.Focus) { l.SetCursor(row); Press(w); }
                else { SetFocus(w); l.SetCursor(row); }
                return;
            }
            int dx = x - (RootX + w.X), dy = y - (RootY + w.Y);
            if (dx < w.X0 || dx >= w.X1 || dy < w.Y0 || dy >= w.Y1) continue;
            if (NativeTouch.Dispatch(input, true, true, immediate: true, locked: Locked(w)) == TouchDispatch.None) return;
            if (w.Aa || w.Focus)
            {
                if (w.Ab) SetFocus(w);
                Press(w);
            }
            else SetFocus(w);
            return;
        }
    }

    /// <summary>FUN_021AD1A4.</summary>
    private void ListKeys(DbWidget w, DbList l, uint trg, uint rep)
    {
        if ((trg & (uint)PadButtons.A) != 0) { Press(w); return; }
        if (l.Rows.Count == 0) return;
        if ((rep & (uint)PadButtons.Down) != 0) l.SetCursor(l.Cursor < l.Rows.Count - 1 ? l.Cursor + 1 : 0);
        if ((rep & (uint)PadButtons.Up) != 0) l.SetCursor(l.Cursor < 1 ? l.Rows.Count - 1 : l.Cursor - 1);
        if ((rep & (uint)PadButtons.Right) != 0) l.Page(1);
        if ((rep & (uint)PadButtons.Left) != 0) l.Page(-1);
    }

    /// <summary>FUN_021B74BC's link branch (as in Input): every link within the keys is followed, the +0xEC callback
    /// may replace the target; without a matching link the callback alone may give one.</summary>
    private void Follow(DbWidget w, uint keys)
    {
        bool any = false;
        foreach (var (mask, target) in w.Links.ToArray())
        {
            if ((mask & keys) != (uint)mask) continue;
            any = true;
            var t = w.LinkOverride is { } o ? o(w, keys, target) : target;
            if (t is not null) SetFocus(t);
        }
        if (!any && w.LinkOverride?.Invoke(w, keys, null) is { } to) SetFocus(to);
    }

    /// <summary>The page's destroy function: every one ends with func_0x021B65CC.</summary>
    public virtual void Destroy() => AlWidgetState.InputLockAll = false;

    public abstract void Draw(DbScreen top, DbScreen bottom);

    /// <summary>A widget's sprite at its position (OBJ priority from the widget's DrawPrio, FUN_0214D494).</summary>
    protected void DrawWidget(DbScreen screen, DbWidget w)
    {
        if (w.Sprite is not { } s) return;
        int x = RootX + w.X, y = RootY + w.Y;
        Action<IScreen> d = scr => { s.X = x; s.Y = y; s.Draw(scr); };
        if (w.ThreeD) screen.ThreeD(w.DrawPrio, d); else screen.Obj(w.DrawPrio, d);
    }

    protected static void Put(DbScreen screen, SpriteActor s, int x, int y, int drawPrio, bool threeD = false)
    {
        Action<IScreen> d = scr => { s.X = x; s.Y = y; s.Draw(scr); };
        if (threeD) screen.ThreeD(drawPrio, d); else screen.Obj(drawPrio, d);
    }

    protected static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
}

/// <summary>
/// The menu (DatabaseMenu.cpp, Database_MenuCreate 0x0216774C, destroy FUN_02168040): database/top_bg on BG2 (prio
/// 2, x −256), info/bg on BG1 (prio 3), the 3D layer on BG0 (prio 0); archives 0x021715E4 (common/button.aar,
/// database/top_obj.aar). Records 0x021715F8: buttons 0–4 are 3D sprites (display 0x0203B404, DrawPrio 0x7F) with
/// +0xE4 = FUN_021684C0, starting 0xC0 below their place; 5 is the back button (OBJ, DrawPrio 0x1F, handler
/// FUN_0216847C). All have +0xB1. Items 2 / 3 / 4 need progress flags 0x400 / 0x100 / 0x800 (+0x59 / +0x58 / +0x5A,
/// FUN_02168598); a closed one shows 0x800007 (FUN_02168428). Links 0x0216D78C. Skin 1 = 0x800008 on the 3D layer
/// (FUN_02168318, DrawPrio 0x7E) with CommonPaletteAnime (0x21, 0xF, kind 5). 3D sprites 0x800000 (0x80, 0) and,
/// children of top_bg, 0x800001 (0x58, 0x23) / 0x800009 (0xBA, 0x98). Task: FUN_02168164 (top_bg x += 24 until past
/// 0), FUN_021681EC (button i rises over 12 frames starting i frames late: y = y₀ + 0xC0 − c·0xC0 / 12), FUN_021682E0
/// (unlock input and the root).
/// </summary>
public sealed class MenuPage : DbPage
{
    private readonly byte[] _recs, _links;
    private readonly ushort[] _messages = new ushort[6];
    private readonly bool[] _open = new bool[5];
    private readonly DbWidget[] _w = new DbWidget[6];
    private readonly short[] _rise = new short[5];           // +0x4C
    private readonly TileBackground _topBg, _infoBg;
    private readonly SpriteActor _skin, _title, _logo, _deco;
    private int _topX = -0x100000;                           // 20.12
    private int _phase;                                      // 0 FUN_02168164, 1 FUN_021681EC, 2 FUN_021682E0, 3 idle
    private bool _risen;                                     // +0x5B
    private int _cursor;                                     // +0x48
    private Action<int, int>? _cb;

    public int Cursor => _cursor;
    public bool Open(int item) => item is < 0 or > 4 || _open[item];
    public int ButtonY(int i) => _w[i].Y;
    public int TopBgX => _topX >> 12;
    public DbWidget Widget(int i) => _w[i];

    public MenuPage(DatabaseScene s, int cursor) : base(s)
    {
        var t = s.Tables!;
        var block = t.ReadOv05(0x021715ECu, 0x0C + 6 * 0x24)!;
        for (int i = 0; i < 6; i++) _messages[i] = BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(i * 2));
        _recs = block[0x0C..];
        _links = t.ReadOv05(0x0216D78Cu, 20)!;
        _cursor = cursor;
        uint flags = G.Globals.Save.ProgressFlags;                            // 0x020B0B90
        _open[0] = _open[1] = true;
        _open[2] = (flags & 0x400) != 0;
        _open[3] = (flags & 0x100) != 0;
        _open[4] = (flags & 0x800) != 0;
        R.Mount("database/database.aar");
        _topBg = Bg(R, "database/top_bg.dig", "database/top_bg.atm");
        _infoBg = Bg(R, "info/bg.dig", "info/bg.atm");
        R.Mount("Common/button.aar");
        R.Mount("database/top_obj.aar");
        _skin = Sprite(0x800000, 0x800008);
        PaletteAnims.Add(new PaletteAnimation(_skin.Bank.Texture, 0x21, 0xF, 5) { P18 = 0x870, P16 = 0x8DF, P1A = 0x1E, Flags1C = 3, Dir1B = 1 });
        for (int i = 0; i < 6; i++)
        {
            var rec = _recs.AsSpan(i * 0x24, 0x24);
            int bank = BinaryPrimitives.ReadInt32LittleEndian(rec), idle = BinaryPrimitives.ReadInt32LittleEndian(rec[4..]);
            if (i == 5)
                _w[i] = Button(rec, i, Sprite(bank, idle), 0x1F, BackHandler);
            else
            {
                var w = _w[i] = Button(rec, i, Sprite(bank, idle), 0x7F, null);
                w.ThreeD = true;
                w.OnAnySet = ButtonSet;                                       // +0xE4 = FUN_021684C0
                w.Y += 0xC0;
                _rise[i] = (short)-i;
            }
            _w[i].LockAll = true;
        }
        for (int i = 2; i < 5; i++)
            if (!_open[i]) _w[i].Idle = _w[i].PressMotion = 0x800007;       // FUN_02168428
        for (int i = 0; i < 5; i++)
        {
            Link(_w[i], 1, _w[_links[i * 4]]);
            Link(_w[i], 2, _w[_links[i * 4 + 1]]);
            Link(_w[i], 4, _w[_links[i * 4 + 2]]);
            Link(_w[i], 8, _w[_links[i * 4 + 3]]);
        }
        SetFocus(_w[cursor]);
        RootLocked = true;                                                    // func_0x021B65D8(root)
        _title = Sprite(0x800000, 0x800000);
        _logo = Sprite(0x800000, 0x800001);
        _deco = Sprite(0x800000, 0x800009);
    }

    /// <summary>FUN_0216812C: the callback gets event 4 with the message of the cursor at once.</summary>
    public void SetCallback(Action<int, int> cb)
    {
        _cb = cb;
        cb(4, _messages[_cursor]);
    }

    /// <summary>FUN_021684C0.</summary>
    private void ButtonSet(DbWidget w, int state)
    {
        if (state == 1)
        {
            _cursor = w.Id;
            _cb?.Invoke(4, Open(w.Id) ? _messages[_cursor] : 0x4A);
        }
        else if (state == 4)
        {
            if (!Open(w.Id)) { Unlock(); S.Sound(2); return; }
            RootLocked = true;
            _cb?.Invoke(0, w.Id);
            S.Sound(0);
        }
    }

    /// <summary>FUN_0216847C.</summary>
    private void BackHandler(DbWidget w)
    {
        RootLocked = true;
        _cb?.Invoke(0, w.Id);
        S.Sound(1);
    }

    protected override void Task()
    {
        if (_phase == 0)                                                      // FUN_02168164
        {
            _topX += 0x18000;
            if (_topX > 0) { _topX = 0; _phase = 1; }
            Rise();
        }
        else if (_phase == 1) Rise();
        else if (_phase == 2)                                                 // FUN_021682E0
        {
            Unlock();
            RootLocked = false;
            _phase = 3;
        }
    }

    /// <summary>FUN_021681EC.</summary>
    private void Rise()
    {
        if (!_risen)
        {
            bool all = true;
            for (int i = 0; i < 5; i++)
            {
                short c = ++_rise[i];
                if (c < 0) continue;
                int y0 = BinaryPrimitives.ReadInt16LittleEndian(_recs.AsSpan(i * 0x24 + 0x12));
                if (c < 12) { _w[i].Y = y0 + 0xC0 - c * 0xC0 / 12; all = false; }
                else _w[i].Y = y0;
            }
            if (all) _risen = true;
        }
        if (_risen && _phase < 2) _phase = 2;
    }

    public override void Draw(DbScreen top, DbScreen bottom)
    {
        int tx = _topX >> 12;
        bottom.Bg(1, 3, s => _infoBg.DrawWrappedAt(s, 0, 0, 0, IScreen.Height));
        bottom.Bg(2, 2, s => _topBg.DrawWrappedAt(s, tx, 0, 0, IScreen.Height));
        bottom.ThreeDPriority(0);
        Put(bottom, _title, 0x80, 0, 0x80, threeD: true);
        Put(bottom, _logo, tx + 0x58, 0x23, 0x80, threeD: true);
        Put(bottom, _deco, tx + 0xBA, 0x98, 0xE0, threeD: true);
        foreach (var w in _w) DrawWidget(bottom, w);
        if (Focus is { } f && f.Id < 5) Put(bottom, _skin, f.X, f.Y, 0x7E, threeD: true);
        foreach (var a in new[] { _title, _logo, _deco, _skin }) a.Update();
    }
}

/// <summary>
/// The lists (DatabaseList.cpp, Database_ListCreate 0x021685F4(kind, arg), destroy FUN_021691D8): kind 0 manga
/// (PieceData), 1 BGM, 2 demo. database/list_bg&lt;kind&gt; on BG1 (prio 1, a child of the root), database/list on BG2
/// (prio 3, y −0x40, a child of list_bg), database/playing on BG3 (prio 0, hidden) with its text (0x021719D0 "", at
/// (16, 0x58), palette 0), the 3D layer on BG0 (prio 2); archives 0x021717A4 (common/button.aar,
/// common/title_icon_2d.aar, database/scroll_obj.aar) and database/list_obj&lt;kind&gt;.aar. OBJs 0x810000 (0x80, 0)
/// and, kinds 1 / 2, 0x810001 at (0x10 / 0x12, 0x20) (DrawPrio 0x5F, a child of list_bg). Skin 1 = 0x800007 at
/// (0x80, 8) (FUN_021696EC, DrawPrio 0x5F) with CommonPaletteAnime (0x11, 2, kind 5). Buttons 0x021717B0: 0 the back
/// button, 1 the playing panel's close (no sprite, key A, box 0..0xFF × 0..0xC0; DrawPrio 0x1F, x 0x100), both
/// handler FUN_02169A78. Root show motion 0x820001 (y −0xC0 → 0), end FUN_02169A58. Inline glyphs: 0x875F + i →
/// title_icon_2d 0xA01000 + i (box (−12, −8, 8, 8)), 0x8740 → 0x800006 (box (0, −8, 0, 8)). The list at (0, 0x30),
/// 0xEE × 0x70; cursor callback FUN_02169BE0, press FUN_02169C18 (+0xB1); fill 0x02171798[kind] (FUN_02169ECC /
/// FUN_0216A008 / FUN_0216A138): owned entries only, row text = series glyph + (new: 0x8740) + name.
/// BGM preview (FUN_02169C18 kind 1): music released, stopped (FUN_0207367C(0)) and the entry's load id loaded; the
/// playing panel slides in from x 0x100 by 42 px per frame (FUN_021693A0) while the second fader dims the bottom
/// screen except BG3 (FUN_02073F24(9, 0, 0x37)); 51 frames after the press the sequence starts (FUN_0216951C), whose
/// two-frame icon animation writes the playing map (tiles 0x0216D7A0[(n &gt;&gt; 5) &amp; 1] + i at (0x13 + i, 0xE / 0xF),
/// palette 8; layer vfunc 0x60). Closing (FUN_02169A78 id 1) restores music 6, fades back (kind 8) and slides the
/// panel out (FUN_02169438, FUN_021694F8).
/// </summary>
public sealed class ListPage : DbPage
{
    private readonly int _kind;
    private readonly DbList _list;
    private readonly DbWidget _listW, _back, _close;
    private readonly TileBackground _listBg, _listMap, _playing;
    private readonly SpriteActor _title, _skin;
    /// <summary>The "new" mark (32 frames, two pictures): a copy per row, all made in FUN_02169ECC / 0216A008 / 0216A138.</summary>
    private readonly SpriteActor _newMark;
    private readonly SpriteActor? _kindSprite;
    private readonly AlftFont _font;
    private readonly int[] _iconTiles = new int[2];
    private byte[] _playingText = [];
    private bool _playingVisible;
    private int _playingX;                                   // 20.12
    private int _task;                                       // 0 FUN_02169384, 1 FUN_021693A0, 2 FUN_02169438, 3 FUN_021694F8
    private int _cursor;                                     // +0x64
    private int _playId = -1;                                // +0x60
    private bool _pending;                                   // +0x70
    private int _wait;                                       // +0x6C
    private byte _anim;                                      // +0x71
    private Action<int, int>? _cb;

    public DbList Box => _list;
    public int Kind => _kind;
    public int PlayingId => _playId;
    public bool PlayingVisible => _playingVisible;
    public int PlayingX => _playingX >> 12;
    public bool MusicPending => _pending;
    public int RowValue(int row) => _list.Rows[row].Value;
    public DbWidget CloseButton => _close;

    public ListPage(DatabaseScene s, int kind, int arg) : base(s)
    {
        _kind = kind;
        var t = s.Tables!;
        var recs = t.ReadOv05(0x021717B0u, 2 * 0x24)!;
        var tiles = t.ReadOv05(0x0216D7A0u, 8)!;
        _iconTiles[0] = BinaryPrimitives.ReadInt32LittleEndian(tiles);
        _iconTiles[1] = BinaryPrimitives.ReadInt32LittleEndian(tiles.AsSpan(4));
        R.Mount("database/database.aar");
        string digit = ((char)('0' + kind)).ToString();                       // 0x0217246C / 0x02172486
        _listBg = Bg(R, $"database/list_bg{digit}.dig", $"database/list_bg{digit}.atm");
        _listMap = Bg(R, "database/list.dig", "database/list.atm");
        _playing = Bg(R, "database/playing.dig", "database/playing.atm");
        foreach (var a in new[] { "Common/button.aar", "Common/title_icon_2d.aar", "database/scroll_obj.aar" }) R.Mount(a);
        R.Mount($"database/list_obj{digit}.aar");                             // 0x0217178C[kind]
        _title = Sprite(0x810000, 0x810000);
        if (kind != 0) _kindSprite = Sprite(0x810000, 0x810001);
        _skin = Sprite(0x800000, 0x800007);
        PaletteAnims.Add(new PaletteAnimation(_skin.Bank.Texture, 0x11, 2, 5) { P18 = 0x870, P16 = 0x8DF, P1A = 0x1E, Flags1C = 3, Dir1B = 1 });
        _back = Button(recs.AsSpan(0, 0x24), 0, Sprite(0x510000, 0x510000), 0x5F, Handler);
        _close = Button(recs.AsSpan(0x24, 0x24), 1, null, 0x5F, Handler);
        _back.LockAll = _close.LockAll = true;
        _close.DrawPrio = 0x1F;
        _close.X = 0x100;
        Show(0, -0xC0, () => { RootLocked = false; Unlock(); });             // FUN_02169A58
        _font = AlftFont.Load(G.Platform.Assets, "font/jskfont.aft");        // func_0x021CAA0C
        for (int i = 0; i < 0x2A; i++) _font.RegisterInlineGlyph(0x875F + i, Sprite(0xA01000, 0xA01000 + i), -12, -8, 8, 8);
        _newMark = Sprite(0x800000, 0x800006);
        _font.RegisterInlineGlyph(0x8740, _newMark, 0, -8, 0, 8);
        _list = new DbList(_font, 0, 0x30, 0xEE, 0x70);
        _listW = new DbWidget { Id = -1, List = _list, LockAll = true, Handler = ListPress, DrawPrio = 0x60 };
        Widgets.Add(_listW);
        _list.CursorCallback = CursorChanged;                                 // +0x14C = FUN_02169BE0
        _list.CursorMoved = () => { if (!Locked(_listW)) S.Sound(3); };
        Fill(arg);
        Mode(0);                                                              // FUN_02169B3C(work, 0)
        RootLocked = true;
        SetFocus(_listW);
    }

    private DatabaseTable Table => _kind switch { 0 => S.Pieces!, 1 => S.Bgm!, _ => S.Demos! };
    private int Series(int i) => _kind switch { 0 => Table.S16(i, 0x5E), 1 => Table.S8(i, 0x14), _ => Table.S8(i, 0x11) };
    private (int Owned, int New) Bits => _kind switch
    {
        0 => (DatabaseSaveBits.PieceOwned, DatabaseSaveBits.PieceNew),
        1 => (DatabaseSaveBits.BgmOwned, DatabaseSaveBits.BgmNew),
        _ => (DatabaseSaveBits.DemoOwned, DatabaseSaveBits.DemoNew),
    };

    private byte[] RowText(int i, bool withNew)
    {
        int code = (Series(i) + 0x875F) & 0xFFFF;
        var head = new[] { (byte)(code >> 8), (byte)code };
        bool isNew = withNew && DatabaseSaveBits.Bit(G.Globals.Save, Bits.New, i);
        return Concat(head, isNew ? [0x87, 0x40] : [], Table.String(i, 0));
    }

    /// <summary>FUN_02169ECC / FUN_0216A008 / FUN_0216A138.</summary>
    private void Fill(int arg)
    {
        int count = Table.Count, cursor = 0, n = 0;
        for (int i = 0; i < count; i++)
        {
            if (!DatabaseSaveBits.Bit(G.Globals.Save, Bits.Owned, i)) continue;
            _list.Add(RowText(i, true), i);
            if (_kind == 0 && arg == i) cursor = n;
            if (_kind == 2 && arg == Table.S8(i, 0x10)) cursor = n;
            n++;
        }
        if (_kind == 1) cursor = arg;                                          // FUN_0216A008 uses the arg as the row
        _list.SetScroll(cursor);
        _list.SetCursor(cursor);
        _cursor = cursor;
    }

    /// <summary>FUN_02169364: the callback, then FUN_02169624 with +0x64.</summary>
    public void SetCallback(Action<int, int> cb)
    {
        _cb = cb;
        Notify(_cursor);
    }

    /// <summary>FUN_02169624.</summary>
    private void Notify(int cursor)
    {
        if (_kind == 0) _cb?.Invoke(3, 0x56);
        else _cb?.Invoke(4, cursor);
    }

    /// <summary>FUN_02169674(list, cursor, i): the BGM / demo entry's string i.</summary>
    public byte[]? ItemString(int cursor, int i)
    {
        if (cursor < 0 || cursor >= _list.Rows.Count) return null;
        int v = _list.Rows[cursor].Value;
        return _kind is 1 or 2 ? Table.String(v, 4 + 4 * i) : null;
    }

    /// <summary>FUN_02169BE0.</summary>
    private void CursorChanged()
    {
        if (_cursor == _list.Cursor) return;
        _cursor = _list.Cursor;
        Notify(_cursor);
    }

    /// <summary>FUN_02169C18.</summary>
    private void ListPress(DbWidget w)
    {
        if (_list.Rows.Count == 0)
        {
            EndPress(w);                                                      // the +0xB1 lock stays set
            S.Sound(2);
            return;
        }
        int id = _list.Rows[_list.Cursor].Value;
        if (_kind == 0)
        {
            _cb?.Invoke(2, id);
            DatabaseSaveBits.ClearNew(G.Globals.Save, DatabaseSaveBits.PieceOwned, DatabaseSaveBits.PieceNew, id);   // FUN_020716D0
        }
        else if (_kind == 1)
        {
            _playId = id;
            _listW.Locked = true;
            G.Platform.Sound.ReleaseSceneSoundData();                         // FUN_020735E4
            G.Platform.Sound.FadeOutMusic(0);                                 // FUN_0207367C(0)
            G.LoadMusic(Table.U16(id, 0x10));                                 // FUN_020734E0(load id)
            _pending = true;
            _wait = 0;
            _playingText = Concat(S.Tables!.ReadOv05(0x021719F4u, 2)!, Table.String(id, 0));   // 0x021719F4 + name
            _playingVisible = true;
            S.Fade2.Start(9, 0, 0x37);                                        // FUN_02073F24(9, 0, 0x37)
            _playingX = 0x100000;
            _task = 1;
            if (DatabaseSaveBits.Bit(G.Globals.Save, DatabaseSaveBits.BgmNew, id))   // FUN_02169EA8
            {
                DatabaseSaveBits.ClearNew(G.Globals.Save, DatabaseSaveBits.BgmOwned, DatabaseSaveBits.BgmNew, id);   // FUN_020715F4
                _list.Replace(_list.Cursor, RowText(id, false));               // func_0x021ADAF8
            }
        }
        else
        {
            _cb?.Invoke(2, Table.S8(id, 0x10));                               // FUN_0216D4F8
            DatabaseSaveBits.ClearNew(G.Globals.Save, DatabaseSaveBits.DemoOwned, DatabaseSaveBits.DemoNew, id);   // FUN_020714D4
        }
        S.Sound(0);
    }

    /// <summary>FUN_02169A78.</summary>
    private void Handler(DbWidget w)
    {
        if (w.Id == 0)
        {
            _cb?.Invoke(0, 0);
            S.Sound(1);
        }
        else if (w.Id == 1)
        {
            EndPress(w);
            _pending = false;
            G.Platform.Sound.ReleaseSceneSoundData();                         // FUN_020735E4
            G.LoadMusic(6);                                                   // FUN_020734E0(6)
            G.Platform.Sound.FadeOutMusic(0);                                 // FUN_0207367C(0)
            G.Platform.Sound.PlayMusic(6, 0);                                 // FUN_0207361C(6, 0)
            S.Fade2.Start(8, 0, 0x37);                                        // FUN_02073F24(8, 0, 0x37)
            _playingX = 0;
            _task = 2;
            S.Sound(1);
        }
    }

    /// <summary>FUN_02169B3C(work, mode).</summary>
    private void Mode(int mode)
    {
        if (mode == 0)
        {
            _listW.Locked = false;
            SetFocus(_listW);
            EndPress(_listW);
            _back.Locked = false;
            _close.Locked = true;
            _close.X = 0x100;
        }
        else
        {
            _listW.Locked = true;
            _back.Locked = true;
            _close.Locked = false;
            _close.X = 0;
        }
    }

    protected override void Task()
    {
        _newMark.Update();
        switch (_task)
        {
            case 1:                                                           // FUN_021693A0
                _playingX -= 0x2A000;
                if (_playingX < 0) { _playingX = 0; Unlock(); Mode(1); _task = 0; }
                S.Fade2.Step();
                Playing();
                break;
            case 2:                                                           // FUN_02169438
                _playingX -= 0x2A000;
                if (_playingX < -0x100000)
                {
                    _playingX = -0x100000;
                    _playingVisible = false;
                    Mode(0);
                    _task = 3;
                }
                S.Fade2.Step();
                break;
            case 3:                                                           // FUN_021694F8
                Unlock();
                _task = 0;
                S.Fade2.Step();
                break;
            default:                                                          // FUN_02169384
                S.Fade2.Step();
                Playing();
                break;
        }
    }

    /// <summary>FUN_0216951C.</summary>
    private void Playing()
    {
        if (_pending && ++_wait > 0x32)
        {
            _pending = false;
            G.Platform.Sound.PlayMusic(Table.U16(_playId, 0x12), 0);          // FUN_0207361C(FUN_020758E0, 0)
        }
        int b = _iconTiles[(_anim >> 5) & 1];
        var map = _playing.Map;
        for (int i = 0; i < 5; i++)
        {
            Set(map, 0x13 + i, 0xE, b + i);
            Set(map, 0x13 + i, 0xF, b + 0x20 + i);
        }
        _anim++;
    }

    private static void Set(AltmMap map, int x, int y, int tile)
    {
        if (x < map.Width && y < map.Height) map.Entries[y * map.Width + x] = (ushort)(tile & 0x3FF | 8 << 12);
    }

    public override void Destroy()
    {
        base.Destroy();
    }

    public override void Draw(DbScreen top, DbScreen bottom)
    {
        int rx = RootX, ry = RootY, px = _playingX >> 12;
        bottom.Bg(2, 3, s => _listMap.DrawWrappedAt(s, rx, ry - 0x40, 0, IScreen.Height));
        bottom.Bg(1, 1, s => _listBg.DrawWrappedAt(s, rx, ry, 0, IScreen.Height));
        if (_playingVisible)
        {
            var text = new TextCanvas(_font, 0xD8, 0x10, tiles: true) { PaletteIndex = 0, Background = TileBackground.Black };   // FUN_0215E7BC(…, 0xD8, 0)
            text.Print(_playingText);
            bottom.Bg(3, 0, s => { _playing.DrawWrappedAt(s, px, 0, 0, IScreen.Height); text.Draw(s, px + 0x10, 0x58); });
        }
        bottom.ThreeDPriority(2);
        _list.Draw(bottom, rx + _list.X, ry + _list.Y, 6);
        DrawBar(bottom, _list);
        Put(bottom, _title, 0x80, 0, 0x1F);
        if (_kindSprite is not null) Put(bottom, _kindSprite, rx + (_kind == 1 ? 0x10 : 0x12), ry + 0x20, 0x5F);
        DrawWidget(bottom, _back);
        if (_listW.Focus && _list.Rows.Count > 0)
            Put(bottom, _skin, rx + _list.X + 0x80, ry + _list.Y + _list.Cursor * DbList.RowHeight - _list.Scroll + 8, 0x5F);
        _title.Update(); _skin.Update(); _kindSprite?.Update();
    }
}

/// <summary>
/// The manga page (DatabasePiece.cpp, Database_PieceCreate 0x0216A280(id), destroy FUN_0216AAF0). Top (sub engine):
/// database/comic/&lt;series code[id + 1]&gt; (0x0209E840) on BG2 (prio 2, y 0xC0), database/story_bg0 on BG1 (prio 2,
/// x 0x100) with the four title texts FUN_0216D37C(id, 0..3) at (0x80, 0x0216D7A8[i]) (palette 6, width 0x78), OBJ
/// 0x800000 (0x80, 0). Bottom: database/story_bg1 on BG1 (prio 3, a child of the root), the 3D layer on BG0 (prio 1)
/// with min(lines, 0x12) story lines FUN_0216D37C(id, 4 + i) at (8, (i % 9)·0x10 + 0x18) (DrawPrio 0x80, palette 6),
/// page OBJs 0x810002 + page at (0x8A, 0xAE) and 0x810002 + pages at (0x9A, 0xAE) (pages = (lines − 1) / 9, the last
/// index). Buttons 0x02171A04 (DrawPrio 0x9F, handler FUN_0216ADBC): 0 back, 1 next page (key A; no sprite when
/// pages &lt; 1); focus on 1. Root show 0x820001 (y −0xC0 → 0), end FUN_0216ADA4. Task FUN_0216AC4C: comic y −= 24,
/// story_bg0 x −= 32 per frame until the comic is above 0, then both 0. Page FUN_0216AD04.
/// </summary>
public sealed class PiecePage : DbPage
{
    private readonly int _id;
    private readonly TileBackground? _comic;
    private readonly TileBackground _bg0, _bg1;
    private readonly byte[][] _titles = new byte[4][], _lines;
    private readonly short[] _titleY = new short[4];
    private readonly SpriteActor _top, _pageSprite, _pagesSprite;
    private readonly AlftFont _font;
    private readonly DbWidget _back, _next;
    private int _comicY = 0xC0000, _bg0X = 0x100000;          // 20.12
    private bool _moving = true;
    private int _page;                                       // +0x9C
    private Action<int, int>? _cb;

    public int PageIndex => _page;
    public int Pages { get; }                                // +0xA0
    public int Lines => _lines.Length;
    public int ComicY => _comicY >> 12;

    public PiecePage(DatabaseScene s, int id) : base(s)
    {
        _id = id;
        var pieces = s.Pieces!;
        if (!pieces.Check(id)) { s.Halt($"Database: piece {id} is outside bin/piece.bin"); _bg0 = _bg1 = null!; _lines = []; _top = _pageSprite = _pagesSprite = null!; _font = null!; _back = _next = null!; return; }
        var t = s.Tables!;
        var recs = t.ReadOv05(0x02171A04u, 2 * 0x24)!;
        var ys = t.ReadOv05(0x0216D7A8u, 8)!;
        string? code = t.SeriesCodes.Length > id + 1 ? t.SeriesCodes[id + 1] : null;
        if (code is null) { s.Halt($"Database: no series code 0x0209E840[{id + 1}]"); _bg0 = _bg1 = null!; _lines = []; _top = _pageSprite = _pagesSprite = null!; _font = null!; _back = _next = null!; return; }
        var comicRes = new ResourceManager(G.Platform.Assets);
        comicRes.Mount("database/comic/comic.aar");
        _comic = Bg(comicRes, $"database/comic/{code}.dig", $"database/comic/{code}.atm");
        R.Mount("database/database.aar");
        _bg0 = Bg(R, "database/story_bg0.dig", "database/story_bg0.atm");
        for (int i = 0; i < 4; i++)
        {
            _titles[i] = pieces.String(id, 4 + 4 * i);
            _titleY[i] = BinaryPrimitives.ReadInt16LittleEndian(ys.AsSpan(i * 2));
        }
        _bg1 = Bg(R, "database/story_bg1.dig", "database/story_bg1.atm");
        foreach (var a in new[] { "Common/button.aar", "database/story_obj0.aar", "database/story_obj1.aar" }) R.Mount(a);   // 0x021719F8
        _top = Sprite(0x800000, 0x800000);
        _pageSprite = Sprite(0x810000, 0x810002);
        int n = Math.Min(pieces.S16(id, 0x5C), 0x12);
        Pages = (n - 1) / 9;
        _pagesSprite = Sprite(0x810000, 0x810002 + Pages);
        _font = AlftFont.Load(G.Platform.Assets, "font/jskfont.aft");
        _lines = new byte[Math.Max(0, n)][];
        for (int i = 0; i < _lines.Length; i++) _lines[i] = pieces.String(id, 4 + 4 * (i + 4));
        ShowPage(0);
        _back = Button(recs.AsSpan(0, 0x24), 0, Sprite(0x510000, 0x510000), 0x9F, Handler);
        _next = Button(recs.AsSpan(0x24, 0x24), 1, Pages < 1 ? null : Sprite(0x810000, 0x810000), 0x9F, Handler);
        _back.LockAll = _next.LockAll = true;
        SetFocus(_next);
        Show(0, -0xC0, () => { Unlock(); RootLocked = false; });            // FUN_0216ADA4
        RootLocked = true;
    }

    public void SetCallback(Action<int, int> cb) => _cb = cb;               // FUN_0216AC3C

    /// <summary>FUN_0216AD04.</summary>
    private void ShowPage(int page)
    {
        _pageSprite.SetMotion(0x810002 + page);
    }

    /// <summary>FUN_0216ADBC.</summary>
    private void Handler(DbWidget w)
    {
        if (w.Id == 0) { _cb?.Invoke(0, 0); S.Sound(1); return; }
        Unlock();
        if (Pages < 1) return;
        if (++_page > Pages) _page = 0;
        ShowPage(_page);
        S.Sound(0);
    }

    protected override void Task()
    {
        if (!_moving) return;                                                 // FUN_0216AC4C
        _comicY -= 0x18000;
        _bg0X -= 0x20000;
        if (_comicY < 0) { _comicY = 0; _bg0X = 0; _moving = false; }
    }

    public override void Draw(DbScreen top, DbScreen bottom)
    {
        int cy = _comicY >> 12, bx = _bg0X >> 12, rx = RootX, ry = RootY;
        if (_comic is { } comic) top.Bg(2, 2, s => comic.DrawWrappedAt(s, 0, cy, 0, IScreen.Height));
        var titles = _titles.Select(b => { var c = new TextCanvas(_font, 0x78, 0x10, tiles: true) { PaletteIndex = 6, Background = 0xFFFFFFFF }; c.Print(b); return c; }).ToArray();   // FUN_0215E7BC(…, 6, 0, 0x78, 1): white
        top.Bg(1, 2, s =>
        {
            _bg0.DrawWrappedAt(s, bx, 0, 0, IScreen.Height);
            for (int i = 0; i < 4; i++) titles[i].Draw(s, bx + 0x80, _titleY[i]);
        });
        Put(top, _top, 0x80, 0, 0x1F);
        bottom.Bg(1, 3, s => _bg1.DrawWrappedAt(s, rx, ry, 0, IScreen.Height));
        bottom.ThreeDPriority(1);
        for (int i = _page * 9; i < Math.Min(_lines.Length, _page * 9 + 9); i++)
        {
            var c = new TextCanvas(_font, 0xF8, 0x10) { PaletteIndex = 6 };
            c.Print(_lines[i]);
            int y = ry + (i % 9) * 0x10 + 0x18;
            bottom.ThreeD(0x80, s => c.Draw(s, rx + 8, y));
        }
        Put(bottom, _pageSprite, rx + 0x8A, ry + 0xAE, 0x1F);
        Put(bottom, _pagesSprite, rx + 0x9A, ry + 0xAE, 0x1F);
        DrawWidget(bottom, _back);
        DrawWidget(bottom, _next);
        _top.Update(); _pageSprite.Update(); _pagesSprite.Update();
    }
}

/// <summary>
/// The personal page (DatabasePersonal.cpp, Database_PersonalCreate 0x0216AE64(focus), destroy FUN_0216B930):
/// database/personal_bg on BG1 (prio 3, a child of the root), the 3D layer on BG0 (prio 0); archives 0x02171B90
/// (common/button.aar, database/personal_obj.aar); OBJ 0x800000 (0x80, 0). Skins 1 = 0x800017 (FUN_0216BCF8, with
/// CommonPaletteAnime (0x31, 0xF, kind 5)) and 2 = 0x800018 (FUN_0216BD08), DrawPrio 0x5F; default skin 2. Records
/// 0x02171BB0 (12; DrawPrio 0x9F, handler FUN_0216BFB0, +0xEC FUN_0216BE54, +0xDC FUN_0216BF78; only 11, the back
/// button, has a sprite): links 1 ↔ 0 … 3 Up / Down, 4 … 6 and 7 … 10 Left / Right; +0xB1 on 2, 3 and 11. Messages
/// 0x02171B98. Root show 0x810001 (x 0xC0 → 0), end FUN_0216BE3C. Texts 0x0216D7B0 {font, x, y, palette} (DrawPrio
/// 0x7F, children of personal_bg): the save record's name (0x14 bytes, DSFont), the popular name
/// pname[min(save +0x34, count − 1)], the work record's location name (+0x35) and introduction (+0x14). Stat digits
/// 0x0216D7C0 (15 × {count, x, y, motion, leading zeros, frozen}; sprite 0x800000 + motion + digit at x + j·(motion ==
/// 3 ? 7 : 6), DrawPrio 0x1F): FUN_0216BAF4 — hours (frames / 216000 % 100), minutes, seconds, koma count, the six J
/// Power balances, current record +6 / +2 / +4, save +0x8E0 / +0x8E2; the task FUN_0216BADC refreshes the entries
/// whose last byte is 0 every frame.
/// </summary>
public sealed class PersonalPage : DbPage
{
    private readonly DbWidget[] _w = new DbWidget[12];
    private readonly ushort[] _messages = new ushort[12];
    private readonly byte[] _stats;
    private readonly TileBackground _bg;
    private readonly SpriteActor _title, _skin1, _skin2;
    private readonly SpriteActor[][] _digits = new SpriteActor[15][];
    private readonly bool[][] _digitShown = new bool[15][];
    private readonly (TextCanvas Canvas, int X, int Y)[] _texts = new (TextCanvas, int, int)[4];
    private int _focusId;                                    // +0x1A0
    private int _lastMid = 4, _lastBottom = 7;               // +0x1A4, +0x1A8
    private Action<int, int>? _cb;

    public int FocusId => _focusId;
    public byte[] TextBytes(int i) => _textBytes[i];
    private readonly byte[][] _textBytes = new byte[4][];
    public int DigitMotion(int entry, int j) => _digitShown[entry][j] ? _digits[entry][j].MotionId : -1;

    public PersonalPage(DatabaseScene s, int focus) : base(s)
    {
        var t = s.Tables!;
        var block = t.ReadOv05(0x02171B98u, 0x18 + 12 * 0x24)!;
        for (int i = 0; i < 12; i++) _messages[i] = BinaryPrimitives.ReadUInt16LittleEndian(block.AsSpan(i * 2));
        var layout = t.ReadOv05(0x0216D78Cu, 0x9C)!;
        var texts = layout.AsSpan(0x24, 16).ToArray();                        // 0x0216D7B0
        _stats = layout.AsSpan(0x34, 90).ToArray();                           // 0x0216D7C0
        R.Mount("database/database.aar");
        _bg = Bg(R, "database/personal_bg.dig", "database/personal_bg.atm");
        R.Mount("Common/button.aar");
        R.Mount("database/personal_obj.aar");
        _title = Sprite(0x800000, 0x800000);
        _skin1 = Sprite(0x800000, 0x800017);
        _skin2 = Sprite(0x800000, 0x800018);
        PaletteAnims.Add(new PaletteAnimation(_skin1.Bank.Texture, 0x31, 0xF, 5) { P18 = 0x870, P16 = 0x8DF, P1A = 0x1E, Flags1C = 3, Dir1B = 1 });
        for (int i = 0; i < 12; i++)
        {
            var rec = block.AsSpan(0x18 + i * 0x24, 0x24);
            int bank = BinaryPrimitives.ReadInt32LittleEndian(rec);
            var w = _w[i] = Button(rec, i, bank == 0 ? null : Sprite(bank, BinaryPrimitives.ReadInt32LittleEndian(rec[4..])), 0x9F, Handler);
            w.LinkOverride = LinkOverride;                                     // +0xEC = FUN_0216BE54
            w.OnFocus = Focused;                                               // +0xDC = FUN_0216BF78
        }
        for (int i = 0; i < 3; i++) { Link(_w[i + 1], 1, _w[i]); Link(_w[i], 2, _w[i + 1]); }
        for (int i = 4; i < 6; i++) { Link(_w[i + 1], 8, _w[i]); Link(_w[i], 4, _w[i + 1]); }
        for (int i = 7; i < 10; i++) { Link(_w[i + 1], 8, _w[i]); Link(_w[i], 4, _w[i + 1]); }
        SetFocus(_w[focus]);
        _w[11].LockAll = _w[2].LockAll = _w[3].LockAll = true;
        Show(0xC0, 0, () => { Unlock(); RootLocked = false; });              // FUN_0216BE3C
        RootLocked = true;
        var jsk = AlftFont.Load(G.Platform.Assets, "font/jskfont.aft");
        var ds = AlftFont.Load(G.Platform.Assets, "font/DSFont.aft");
        var save = G.Globals.Save.Image.Data.AsSpan(0xAB8, PlayerRecordWork.Size);   // FUN_02071F08
        var work = G.Globals.PlayerRecords.Of(0);                              // FUN_02070CDC(0)
        var names = S.Names!;
        int p = save[0x34];
        if (names.Count - 1 < p) p = names.Count - 1;
        int loc = work[0x35];
        if (!S.Locations!.Check(loc)) { s.Halt($"Database: location {loc} is outside bin/location.bin (FUN_02075678)"); return; }
        _textBytes[0] = save[..0x14].ToArray();                                // UTF-16: FUN_02051890(save, buf, 0x14), vfunc 0x6C(−1)
        _textBytes[1] = Limit(names.String(p, 0), 0xC);                        // FUN_02074178(buf, name, 0xC)
        _textBytes[2] = Limit(S.Locations.String(loc, 0), 0x10);
        _textBytes[3] = Limit(CStr(work.Slice(0x14, 0x20)), 0x10);
        for (int i = 0; i < 4; i++)
        {
            bool small = texts[i * 4] != 0;                                    // coloured (0, 0, 0, 0x1000) by vfunc 0x100
            var c = new TextCanvas(small ? ds : jsk, 0x100, 0x10) { PaletteIndex = texts[i * 4 + 3], Ink = small ? 0xFF000000 : null };
            if (i == 0) c.PrintWide(_textBytes[i]); else c.Print(_textBytes[i]);
            _texts[i] = (c, texts[i * 4 + 1], texts[i * 4 + 2]);
        }
        for (int e = 0; e < 15; e++)
        {
            int count = (sbyte)_stats[e * 6];
            _digits[e] = new SpriteActor[Math.Max(0, count)];
            _digitShown[e] = new bool[_digits[e].Length];
            for (int j = 0; j < _digits[e].Length; j++) { _digits[e][j] = Sprite(0x800000, 0x800000 + _stats[e * 6 + 3]); _digitShown[e][j] = true; }
        }
        Stats(true);
    }

    private static byte[] CStr(ReadOnlySpan<byte> b) { int n = b.IndexOf((byte)0); return (n < 0 ? b : b[..n]).ToArray(); }
    private static byte[] Limit(byte[] b, int chars) => b.Length > chars * 2 ? b[..(chars * 2)] : b;

    /// <summary>FUN_0216BAA0: event 1 with the message of +0x1A0 at once.</summary>
    public void SetCallback(Action<int, int> cb)
    {
        _cb = cb;
        cb(1, _messages[_focusId]);
    }

    /// <summary>FUN_0216BF78.</summary>
    private void Focused(DbWidget w)
    {
        _focusId = w.Id;
        _cb?.Invoke(1, _messages[w.Id]);
    }

    /// <summary>FUN_0216BE54.</summary>
    private DbWidget? LinkOverride(DbWidget w, uint keys, DbWidget? target)
    {
        int id = w.Id;
        if (id is >= 4 and <= 6) { if ((keys & 1) != 0) target = _w[3]; _lastMid = id; }
        else if (id is >= 7 and <= 10) { if ((keys & 2) != 0) target = _w[0]; _lastBottom = id; }
        switch (id)
        {
            case 0: if ((keys & 1) != 0) target = _w[_lastBottom]; break;
            case 3: if ((keys & 2) != 0) target = _w[_lastMid]; break;
            case 4: if ((keys & 2) != 0) target = _w[7]; break;
            case 5: if ((keys & 2) != 0) target = _w[8]; break;
            case 6: if ((keys & 2) != 0) target = _w[9]; break;
            case 7: if ((keys & 1) != 0) target = _w[4]; break;
            case 8: if ((keys & 1) != 0) target = _w[5]; break;
            case 9: case 10: if ((keys & 1) != 0) target = _w[6]; break;
        }
        return target;
    }

    /// <summary>FUN_0216BFB0.</summary>
    private void Handler(DbWidget w)
    {
        if (w.Id is 2 or 3) { S.Sound(0); _cb?.Invoke(0, w.Id); return; }
        if (w.Id == 0xB) { S.Sound(1); _cb?.Invoke(0, 0xB); return; }
        Unlock();
        EndPress(w);
    }

    protected override void Task() => Stats(false);                          // FUN_0216BADC

    /// <summary>FUN_0216BAF4(work, all).</summary>
    private void Stats(bool all)
    {
        var save = G.Globals.Save;
        var img = save.Image.Data;
        int rec = SaveImage.RecordsOffset + save.Image.Record * SaveImage.RecordSize;
        uint frames = save.PlayFrames;                                         // FUN_020726A0
        int[] v = new int[15];
        v[0] = (int)(frames / 0x34BC0 % 100);
        v[1] = (int)(frames / 0xE10 % 0x3C);
        v[2] = (int)(frames / 0x3C % 0x3C);
        v[3] = save.KomaOwnedCount();                                          // FUN_02070F94
        for (int i = 0; i < 6; i++) v[4 + i] = BinaryPrimitives.ReadInt32LittleEndian(img.AsSpan(rec + 8 + i * 4));   // FUN_0207281C
        v[10] = BinaryPrimitives.ReadUInt16LittleEndian(img.AsSpan(rec + 6));   // FUN_020727AC
        v[11] = BinaryPrimitives.ReadUInt16LittleEndian(img.AsSpan(rec + 2));   // FUN_020726BC
        v[12] = BinaryPrimitives.ReadUInt16LittleEndian(img.AsSpan(rec + 4));   // FUN_02072734
        v[13] = BinaryPrimitives.ReadUInt16LittleEndian(img.AsSpan(0x8E0));     // 0x020B0B98
        v[14] = BinaryPrimitives.ReadUInt16LittleEndian(img.AsSpan(0x8E2));     // 0x020B0B9A
        for (int e = 0; e < 15; e++)
        {
            if (!all && _stats[e * 6 + 5] != 0) continue;
            int n = (sbyte)_stats[e * 6];
            bool shown = _stats[e * 6 + 4] != 0;
            int value = v[e];
            var d = new int[Math.Max(0, n)];
            for (int j = n - 1; j >= 0; j--) { d[j] = value % 10; value /= 10; }   // FUN_0200D12C (signed)
            for (int j = 0; j < n; j++)
            {
                if (shown || d[j] != 0 || j == n - 1)
                {
                    shown = true;
                    _digitShown[e][j] = true;
                    _digits[e][j].SetMotion(_stats[e * 6 + 3] + d[j] + 0x800000);
                }
                else _digitShown[e][j] = false;
            }
        }
    }

    public override void Draw(DbScreen top, DbScreen bottom)
    {
        int rx = RootX, ry = RootY;
        bottom.Bg(1, 3, s => _bg.DrawWrappedAt(s, rx, ry, 0, IScreen.Height));
        bottom.ThreeDPriority(0);
        foreach (var (c, x, y) in _texts) if (c is not null) bottom.ThreeD(0x7F, s => c.Draw(s, rx + x, ry + y));
        Put(bottom, _title, 0x80, 0, 0x1F);
        for (int e = 0; e < 15; e++)
            for (int j = 0; j < _digits[e].Length; j++)
                if (_digitShown[e][j])
                    Put(bottom, _digits[e][j], rx + j * (_stats[e * 6 + 3] == 3 ? 7 : 6) + _stats[e * 6 + 1], ry + _stats[e * 6 + 2], 0x1F);
        foreach (var w in _w) DrawWidget(bottom, w);
        if (Focus is { } f)
        {
            int skin = f.Skin != 0 ? f.Skin : 2;                               // DAT_021D5154 = 2
            Put(bottom, skin == 1 ? _skin1 : _skin2, rx + f.X, ry + f.Y, 0x5F);
        }
        _title.Update(); _skin1.Update(); _skin2.Update();
    }
}

/// <summary>
/// The location page (DatabaseLocation.cpp, Database_LocationCreate 0x0216C038, destroy FUN_0216CA74):
/// database/home_bg on BG1 (prio 1, a child of the root), home_bg.dig + home_list.atm on BG2 (prio 3, y −4, a child of
/// home_bg), the 3D layer on BG0 (prio 0); archives 0x02171E64 (common/button.aar, common/title_icon_2d.aar,
/// database/scroll_obj.aar, database/home_obj.aar). OBJs 0x810000 (0x80, 0) and the tab highlight (+0x74, a child of
/// the root; FUN_0216D010: motion 0x810000 + record[group] +4 at the record's position). Skin 1 = 0x81000D at (0x68,
/// 7) (FUN_0216CB80, DrawPrio 0x5F) with CommonPaletteAnime (0x11, 0xF, kind 5). Records 0x02171EE8 (15; DrawPrio
/// 0x5F, +0xAA = 1, handler FUN_0216CF1C): tabs 0–11 (no sprite), 12 / 13 the L / R keys, 14 back (+0xB1). Root show
/// 0x820001 (y −0xC0 → 0), end FUN_0216CEFC. Inline glyphs 0x8740 → 0xA01000 + 0x2A, 0x8741 + i → 0xA01000 + i (box
/// (−12, −8, 8, 8)). The list at (0x10, 0x38), 0xCE × 0x70, press FUN_0216D078 (+0xB1). Fill FUN_0216D108(work,
/// cursor, group): locations whose series is 0, 0x2A or available (0x020B0B9C) and that match the tab group
/// 0x0216D81C[group] (≥ 0: ordinal / 10; −1: series 0; −2: series ≠ 0); row text = glyph 0x8740 + series + name.
/// </summary>
public sealed class LocationPage : DbPage
{
    private readonly byte[] _recs;
    private readonly sbyte[] _groups = new sbyte[12];
    private readonly DbWidget[] _w = new DbWidget[15];
    private readonly DbList _list;
    private readonly DbWidget _listW;
    private readonly TileBackground _homeBg, _homeList;
    private readonly SpriteActor _title, _highlight, _skin;
    private int _hx, _hy;
    private int _group;                                      // +0x80
    private Action<int, int>? _cb;

    public DbList Box => _list;
    public int Group => _group;
    public int RowValue(int row) => _list.Rows[row].Value;
    public DbWidget Tab(int i) => _w[i];

    public LocationPage(DatabaseScene s, int location) : base(s)
    {
        var t = s.Tables!;
        _recs = t.ReadOv05(0x02171EE8u, 15 * 0x24)!;
        var layout = t.ReadOv05(0x0216D78Cu, 0x9C)!;
        for (int i = 0; i < 12; i++) _groups[i] = (sbyte)layout[0x90 + i];   // 0x0216D81C
        R.Mount("database/database.aar");
        _homeBg = Bg(R, "database/home_bg.dig", "database/home_bg.atm");
        _homeList = Bg(R, "database/home_bg.dig", "database/home_list.atm");
        foreach (var a in new[] { "Common/button.aar", "Common/title_icon_2d.aar", "database/scroll_obj.aar", "database/home_obj.aar" }) R.Mount(a);
        _title = Sprite(0x810000, 0x810000);
        _highlight = Sprite(0x810000, 0x810001);
        _skin = Sprite(0x810000, 0x81000D);
        PaletteAnims.Add(new PaletteAnimation(_skin.Bank.Texture, 0x11, 0xF, 5) { P18 = 0x870, P16 = 0x8DF, P1A = 0x1E, Flags1C = 3, Dir1B = 1 });
        for (int i = 0; i < 15; i++)
        {
            var rec = _recs.AsSpan(i * 0x24, 0x24);
            int bank = BinaryPrimitives.ReadInt32LittleEndian(rec);
            _w[i] = Button(rec, i, bank == 0 ? null : Sprite(bank, BinaryPrimitives.ReadInt32LittleEndian(rec[4..])), 0x5F, TabHandler);
            _w[i].Aa = true;
        }
        SetFocus(_w[0]);
        Highlight();
        _w[14].LockAll = true;
        Show(0, -0xC0, () => { Unlock(); RootLocked = false; });             // FUN_0216CEFC
        var font = AlftFont.Load(G.Platform.Assets, "font/jskfont.aft");
        font.RegisterInlineGlyph(0x8740, Sprite(0xA01000, 0xA01000 + 0x2A), -12, -8, 8, 8);
        for (int i = 0; i < 0x2A; i++) font.RegisterInlineGlyph(0x8741 + i, Sprite(0xA01000, 0xA01000 + i), -12, -8, 8, 8);
        _list = new DbList(font, 0x10, 0x38, 0xCE, 0x70);
        _listW = new DbWidget { Id = -1, List = _list, LockAll = true, Handler = ListPress, DrawPrio = 0x60 };
        Widgets.Add(_listW);
        _list.CursorMoved = () => { if (!Locked(_listW)) S.Sound(3); };
        Fill(0, 0);
        RootLocked = true;
        SetFocus(_listW);
    }

    public void SetCallback(Action<int, int> cb) => _cb = cb;                // FUN_0216CB60

    /// <summary>FUN_0216D010.</summary>
    private void Highlight()
    {
        var rec = _recs.AsSpan(_group * 0x24, 0x24);
        _highlight.SetMotion(BinaryPrimitives.ReadInt32LittleEndian(rec[4..]) + 0x810000);
        _hx = BinaryPrimitives.ReadInt16LittleEndian(rec[0x10..]);
        _hy = BinaryPrimitives.ReadInt16LittleEndian(rec[0x12..]);
    }

    /// <summary>FUN_0216D108.</summary>
    private void Fill(int cursor, int group)
    {
        if (_list.Rows.Count != 0) _list.Clear();
        var loc = S.Locations!;
        int g = _groups[group];
        for (int i = 0; i < loc.Count; i++)
        {
            int tens = loc.S16(i, 4) / 10;
            int series = loc.S16(i, 6) & 0xFFFF;
            bool avail = series == 0 || series == 0x2A || series < 0x400 && DatabaseSaveBits.Bit(G.Globals.Save, DatabaseSaveBits.SeriesAvailable, series);
            if (!avail || !(g < 0 || g == tens) || g == -1 && series != 0 || g == -2 && series == 0) continue;
            int code = (series + 0x8740) & 0xFFFF;
            _list.Add(Concat([(byte)(code >> 8), (byte)code], loc.String(i, 0)), i);
        }
        _list.SetScroll(cursor);
        _list.SetCursor(cursor);
    }

    /// <summary>FUN_0216CF1C.</summary>
    private void TabHandler(DbWidget w)
    {
        bool change = true;
        switch (w.Id)
        {
            case 0xC: if (--_group < 0) _group = 0xB; S.Sound(3); break;
            case 0xD: if (++_group > 0xB) _group = 0; S.Sound(3); break;
            case 0xE: _cb?.Invoke(0, 0xE); S.Sound(1); change = false; break;
            default: _group = w.Id; S.Sound(3); break;
        }
        if (!change) return;
        EndPress(w);
        SetFocus(_listW);
        Highlight();
        Fill(0, _group);
    }

    /// <summary>FUN_0216D078.</summary>
    private void ListPress(DbWidget w)
    {
        if (_list.Rows.Count == 0) { Unlock(); EndPress(w); S.Sound(2); return; }
        int v = _list.Rows[_list.Cursor].Value;
        _cb?.Invoke(2, v);
        S.Sound(0);
    }

    public override void Draw(DbScreen top, DbScreen bottom)
    {
        int rx = RootX, ry = RootY;
        bottom.Bg(2, 3, s => _homeList.DrawWrappedAt(s, rx, ry - 4, 0, IScreen.Height));
        bottom.Bg(1, 1, s => _homeBg.DrawWrappedAt(s, rx, ry, 0, IScreen.Height));
        bottom.ThreeDPriority(0);
        _list.Draw(bottom, rx + _list.X, ry + _list.Y, 6);
        DrawBar(bottom, _list);
        Put(bottom, _title, 0x80, 0, 0x1F);
        Put(bottom, _highlight, rx + _hx, ry + _hy, 0x1F);
        foreach (var w in _w) DrawWidget(bottom, w);
        if (_listW.Focus && _list.Rows.Count > 0)
            Put(bottom, _skin, rx + _list.X + 0x68, ry + _list.Y + _list.Cursor * DbList.RowHeight - _list.Scroll + 7, 0x5F);
        _title.Update(); _highlight.Update(); _skin.Update();
    }
}
