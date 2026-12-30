using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu page 2, CommuMenuWrlsLeaderSel.cpp (overlay 7): CommuMenuWrlsLeaderSel_Add 0x0215A2BC, the list of the hosts
/// that were found. Everything is on the touch screen (screens swapped); CommonInfo (icon 10, message 0x62) is on the top.
///
/// <para>Layout: map Commu/leader_wireless01.atm (BG2) and the list hang on a container that slides in from y = 0xC0
/// (frames 0x10-0x18, 'LI'). The list is at (0x20, 0x48), 18 rows of 0xA8 x 0x10, six of them on screen. A row is a block
/// cell of Commu/leader_wireless00.dtx on BG2, the host's name, and two touch areas: join (0x0216A200) and watch (0x0216A210).
/// The rows are the hosts (0x0215BFD0), "become the host" (cell 4, id 0x4FF0), and empty ones (cell 5, id | 0x8000).</para>
///
/// <para>Items are focused with the pad (links 0x0215B294) or by touch and pressed with A or a touch while focused (0x0215B11C).
/// Joining opens page 4, watching ends the menu with 3, the host row opens page 3. The back button (0x0215B688, 0x0215B060)
/// ends the session and returns to page 1.</para>
///
/// <para>The scroll bar (<see cref="ScrollBar"/>, 0x0215B6E0) has margin 0xB and is hidden while the visible rows fit (+0x148 counts
/// those only: the hosts, the row to become one and the empty rows up to the sixth).</para>
/// </summary>
public sealed class CommuLeaderSelPage : CommuPage
{
    private const int Hosts = CommuEntryObj.PartnerCount, Rows = Hosts + 6, Shown = 6;
    private const int HostRow = 0x4FF0, JoinItem = 0x1000, WatchItem = 0x2000, Unusable = 0x8000;
    private const int RowHeight = 0x10, JoinWidth = 0x80, RowWidth = 0xA8;             // 0x0216A200 / 0x0216A210 / 0x0216A208

    private struct Row
    {
        public int Cell, Id, WatchId;
        public bool Visible, Watch;
    }

    private readonly CommuMenuScene _menu;
    private readonly CommuEntryObj _entry;
    private readonly TileBackground _map;
    private readonly DstxBank _cells;
    private readonly int[] _cellEntries;
    private readonly Widget _container, _list;
    private readonly RecordedMotionPlayer _slide;
    private readonly SpriteWidget _cursor;
    private readonly Row[] _rows = new Row[Rows];
    private readonly NameWidget[] _names = new NameWidget[Rows];
    private int _hostRow;                                   // +0x5C
    private readonly ListCursor _cursorRow = new(Shown) { Wrap = false };
    private bool _watchFocused, _focused;
    private int _lastItem;                                  // +0x6C
    private bool _busy, _refocus;                           // +0x71
    private bool _endEntry, _endSession;                    // +0x72, +0x73

    public CommuLeaderSelPage(JusGame game, CommuMenuScene menu) : base(game, "Common/button.aar", "Commu/leader_obj_3d.aar")
    {
        _menu = menu;
        game.Globals.Battle.SetDefaults();                                             // FUN_02070414
        game.Comm.Wrappers.ClearRecords();                                             // FUN_02087688
        _entry = menu.Entry = CommuEntryObj.Init(game, menu.Entry);
        _entry.Search(0);                                                              // 0x02158E40
        game.Comm.ClearStarted();                                                      // FUN_020883B0

        byte[] raw = Res.Read("Commu/leader_wireless00.dtx");
        _cells = new DstxBank(raw);
        _cellEntries = [.. Enumerable.Range(0, _cells.Blocks.Count).Select(i => DstxBgBlock.ReadEntry(raw, i))];
        _map = new TileBackground(_cells.Texture, AltmMap.Load(Res, "Commu/leader_wireless01.atm"));
        AddTitle(0x8E0000);
        AddBack(BackReleased);

        _container = Stage.Add(new Widget());
        _slide = new RecordedMotionPlayer(_container);
        _slide.Add(new RecordedMotion(1, [(0, 0, 0xC0000), (0x10, 0, 0xC0000), (0x18, 0, 0)], [(0, true)], linear: true));
        _container.Y = 0xC0000;
        _list = Place(_container, new Widget(), 0x20, 0x48);
        for (int i = 0; i < Rows; i++)
        {
            _names[i] = Place(_list, NameText(6, 0xA0), 0xA, i * RowHeight);
            _names[i].Visible = false;
        }
        AddScrollBar(_list, 0x8E0000, new ScrollBar(Shown * RowHeight, 0xB, 0x20)       // 0x0215B6E0, thumb 0x0215B820
            { Box = (0xAB, 0, 0xBB, 0x60), ThumbBox = (0xAB, 0, 0xBB, 0x20) }, 0xB3, (5, 0xB), (9, 0x55), 7);
        // the focus decoration 0x0215BAF0 / 0x0215BB4C
        _cursor = Place(_list, Sprite(0x8E0000, 4, 0x7F), 0x54, 8);
        _cursor.Visible = false;
        AddGlow(0x8E0000, 0x11, 4);

        // the first refresh, if hosts are known already; the rows are filled in any case (0x0215BCD4 through +0x10 = 0)
        Refresh();
        Info = new CommonInfo(game, 10, title: 0, background: BaseImage);                                     // CommonInfo_Create(10, 0, 1, -1)
        Info.Show(0x62);
        Back.Disabled = true;                                                          // SetState(8)
        _slide.Play(1);
        game.PlayMusic(5, 0);                                                          // FUN_020734E0(5), FUN_0207361C(5, 0)
        game.Fade.Start(FadeKind.FromBlack, 1);                                        // FUN_02073EBC(2, 1)
        Run(Fade());                                                                   // 0x0215B048
        Select(0);                                                                     // 0x0215B3D8
        _focused = true;
    }

    public int Selected => _cursorRow.Row;
    public int Scroll => _cursorRow.Top;
    public bool WatchFocused => _watchFocused;
    public int HostRowIndex => _hostRow;
    public string RowName(int i) => _names[i].Text;
    public int RowCell(int i) => _rows[i].Cell;

    protected override void Step()
    {
        bool playing = _slide.Playing;
        _slide.Step();
        if (playing && !_slide.Playing)                                                // 0x0215B454
        {
            Back.Disabled = false;
            InputOn = true;
        }
        // 0x0215BE6C, the frame after a refresh
        if (_refocus)
        {
            _refocus = false;
            AfterRefresh();
        }
        else if (!_busy && _entry.PartnersChanged >= 0)                                // 0x0215BE88 (0x0215BCAC)
        {
            Refresh();
            _refocus = true;
        }
        ListBar!.Place(Scroll, _cursorRow.Count, Shown);                               // vfunc 0x178 = 0x021AEAE8
        _cursor.Visible = _focused && InView(Selected);
        if (!_cursor.Visible) return;
        // 0x0215BB4C: the cell by the size of the focused area
        bool whole = Selected >= _hostRow;
        _cursor.SetMotion(0x8E0000 | (whole ? 4 : _watchFocused ? 3 : 1));
        _cursor.SetPixelPosition(whole ? 0x54 : _watchFocused ? 0x95 : 0x42, (Selected - Scroll) * RowHeight + 8);
    }

    private bool InView(int row) => row >= Scroll && row < Scroll + Shown;

    // ---- rows ----

    /// <summary>0x0215BCD4: the hosts, the row to become one, and empty rows.</summary>
    private void Refresh()
    {
        int i = 0;
        var partners = _entry.Partners;
        for (; i < Hosts && partners[i].Valid; i++)
        {
            var info = partners[i].Info!;                                              // LeaderState 0x02159AF4
            int players = info.Players, watchers = info.Machines - info.Players;
            bool join = players < 4, watch = watchers < 4;                             // 0x0215BFD0
            _rows[i] = new()
            {
                Cell = (join ? 0 : 2) + (watch ? 0 : 1),
                Id = i | (join ? JoinItem : JoinItem | Unusable),
                WatchId = i | (watch ? WatchItem : WatchItem | Unusable),
                Watch = true,
                Visible = true,
            };
            SetRowName(i, info.NameBytes);
        }
        _entry.PartnersChanged = -1;                                                   // 0x021596E8
        _hostRow = i;
        SetRow(i++, 4, HostRow, true);
        for (; i < Rows; i++) SetRow(i, 5, i | Unusable, i < Shown);
        _cursorRow.Count = Math.Max(_hostRow + 1, Shown);
    }

    /// <summary>0x0215BF08.</summary>
    private void SetRow(int i, int cell, int id, bool visible)
    {
        _rows[i] = new() { Cell = cell, Id = id, Visible = visible };
        SetRowName(i, []);
    }

    private void SetRowName(int i, ReadOnlySpan<byte> name) => _names[i].Set(name);

    /// <summary>0x0215BD4C.</summary>
    private void AfterRefresh()
    {
        if (Scroll != 0 && Scroll + Shown > _hostRow) _cursorRow.SetTop(ScrollBar.Target(_hostRow - 5, _cursorRow.Count, Shown, wrap: false));
        if (Selected > _hostRow && Selected >= Shown) { Select(_hostRow); return; }
        if (Selected < 0) return;
        Focus(Selected, Selected < _hostRow && (_lastItem & WatchItem) != 0);
    }

    /// <summary>vfunc 0x198 = 0x021AE228 with margin 1.</summary>
    private void Select(int row)
    {
        _cursorRow.SetRow(row);
        _watchFocused &= _rows[row].Watch;
    }

    /// <summary>The focus handler 0x0215B08C.</summary>
    private void Focus(int row, bool watch)
    {
        Select(row);
        _watchFocused = watch && _rows[row].Watch;
        int id = _watchFocused ? _rows[row].WatchId : _rows[row].Id;
        if (id != HostRow && (id & (JoinItem | WatchItem)) != 0) _lastItem = id;
        if (InputOn) Effect(Game, 3);
    }

    // ---- input ----

    protected override void Scrolled(ScrollCommand command, int value)
    {
        int row = Selected;
        _cursorRow.Scrolled(command, value);
        if (Selected != row) Focus(Selected, _watchFocused);
    }

    protected override void Keys(uint trigger, uint repeated)
    {
        // 0x0215B294
        int n = Selected;
        int id = _watchFocused ? _rows[n].WatchId : _rows[n].Id, kind = id & 0xF000;
        bool up = (repeated & (uint)PadButtons.Up) != 0, down = (repeated & (uint)PadButtons.Down) != 0;
        bool right = (repeated & (uint)PadButtons.Right) != 0, left = (repeated & (uint)PadButtons.Left) != 0;
        if (up || down || right || left)
        {
            if (id == HostRow)
            {
                if (up) { if (n > 0) Focus(n - 1, (_lastItem & WatchItem) != 0); }
                else if (down && n < 5) Focus(n + 1, false);
            }
            else if (kind == Unusable)
            {
                if (up) Focus(n - 1, false);
                else if (down && n < 5) Focus(n + 1, false);
            }
            else if ((kind & JoinItem) != 0)
            {
                if (right) Focus(n, true);
                else if (up) { if (n > 0) Focus(n - 1, false); }
                else if (down) Focus(n + 1, false);
            }
            else if ((kind & WatchItem) != 0)
            {
                if (left) Focus(n, false);
                else if (up) { if (n > 0) Focus(n - 1, true); }
                else if (down) Focus(n + 1, _rows[n + 1].Id != HostRow);
            }
            return;
        }
        if ((trigger & (uint)PadButtons.A) != 0) Press();                              // the engine's decide mask 0x10
    }

    protected override bool Touch(int x, int y)
    {
        var (lx, ly) = _list.WorldPosition;
        int dx = x - (lx >> 12), dy = y - (ly >> 12);
        if (dx < 0 || dx > RowWidth || dy < 0 || dy >= Shown * RowHeight) return false;
        int row = Scroll + dy / RowHeight;
        if (row >= Rows || !_rows[row].Visible) return false;
        bool watch = _rows[row].Watch && dx >= JoinWidth;
        if (row == Selected && watch == _watchFocused) Press();                       // focused already
        else Focus(row, watch);
        return true;
    }

    /// <summary>0x0215B11C.</summary>
    private void Press()
    {
        int id = _watchFocused ? _rows[Selected].WatchId : _rows[Selected].Id;
        if ((id & Unusable) != 0) { Effect(Game, 2); return; }
        _busy = true;
        InputOn = false;
        if (id == HostRow) _menu.Page = 3;
        else
        {
            bool watch = (id & JoinItem) == 0;
            _entry.Join(id & 0xFFF, watch);                                            // 0x02159700
            if (watch)
            {
                _menu.EndWith(3);
                _endEntry = true;
                _endSession = false;
            }
            else _menu.Page = 4;
        }
        Effect(Game, 0);
        Run(Leave());
    }

    /// <summary>0x0215B688.</summary>
    private void BackReleased()
    {
        Effect(Game, 1);
        _busy = true;
        InputOn = false;
        // 0x0215B060
        _endEntry = _endSession = true;
        Game.Comm.Disconnect();                                                        // FUN_0208C17C
        _menu.Page = 1;
        Run(Leave());
    }

    /// <summary>0x0215B478. Joining (FUN_0208BB00) has the original stand still until it is decided; that wait comes first
    /// here.</summary>
    private IEnumerable<int> Leave()
    {
        while (_entry.Joining) yield return 0;
        foreach (int f in Frames(4)) yield return f;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        foreach (int f in Fade()) yield return f;
        if (_endEntry)
        {
            _entry.End(_endSession);                                                   // 0x02158D24
            _menu.Entry = null;
            if (_endSession) Game.Comm.Wrappers.SleepAllowed = true;                   // FUN_02086C24
        }
        Game.Platform.Sound.ReleaseSceneSoundData();                                   // FUN_020735E4
        Finished = true;
    }

    // ---- drawing ----

    protected override void DrawBottom(IScreen screen)
    {
        DrawMap(screen, _map, _container);
        var (lx, ly) = _list.WorldPosition;
        for (int i = 0; i < Rows; i++)
        {
            bool shown = _rows[i].Visible && InView(i);
            _names[i].Visible = shown;
            _names[i].SetPixelPosition(0xA, (i - Scroll) * RowHeight);
            if (shown)
                DstxBgBlock.Draw(screen, _cells, _rows[i].Cell, _cellEntries[_rows[i].Cell], lx >> 12, (ly >> 12) + (i - Scroll) * RowHeight,
                    _cells.Texture.Palette);
        }
    }
}
