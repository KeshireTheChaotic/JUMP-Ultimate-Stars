using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenuCmnLeaderSel.cpp (CommuMenuCmnLeaderSel_Add 0x0215656C): the plain list of hosts, used by the Wi-Fi friends
/// (page 16), the data exchange (page 7) and the quiz (page 11). A row is a block cell of Commu/leader00.dtx (0 = can be
/// joined, 1 = become the host, 2 = full or empty) and the host's name. The list is at (0x30, 0x48), rows of 0x90 x 0x10
/// (0x02169E00), six on screen; the map and the list slide in together.
///
/// <para>The list (ov12 0x021AE114) moves with Up / Down (0x021AE8DC) among the rows that are visible and stops at both ends
/// (+0x140 = 0); there is no paging by key (+0x141 = 0). Its scroll bar (<see cref="ScrollBar"/>, 0x021575BC) has margin 0xB and
/// is hidden while all rows fit.</para>
/// </summary>
public abstract class CommuHostListPage : CommuPage
{
    protected const int HostRow = 0x7FF0;
    private const int Unusable = 0x8000, Shown = 6, RowHeight = 0x10, RowWidth = 0x90;

    /// <summary>What the page knows of a host (0x1C bytes, argument +8).</summary>
    protected struct Entry
    {
        public bool Valid, Open, Changed;                   // +0, +1, +2
        public byte[] Name;                                 // +4
        public int Players, OnTheWay;                       // +0x19, +0x1A
    }

    private struct Row
    {
        public int Cell, Id;
        public bool Visible;
    }

    private readonly DstxBank _cells;
    private readonly int[] _cellEntries;
    private readonly TileBackground _map;
    private readonly Widget _container, _list;
    private readonly RecordedMotionPlayer _slide;
    private readonly SpriteWidget _cursor;
    private readonly Row[] _rows;
    private readonly NameWidget[] _names;
    private readonly bool _pairs, _openCounts;              // argument +2, +1
    private int _hostRow, _selected = -1, _scroll;          // +0x58; list +0x138, +0x18C
    private bool _busy = true, _slid, _refocus, _closing;   // +0x6D, +0x6C

    protected readonly Entry[] Entries;
    /// <summary>Argument +0xC: the first entry that changed, or -1.</summary>
    protected int ChangedFrom;

    /// <param name="pairs">Two machines make a group instead of four.</param>
    /// <param name="openCounts">A host whose <see cref="Entry.Open"/> is set can be joined too.</param>
    protected CommuHostListPage(JusGame game, int count, bool pairs, bool openCounts) : base(game, "Common/button.aar", "Commu/leader_obj_3d.aar")
    {
        _pairs = pairs;
        _openCounts = openCounts;
        Entries = new Entry[count];
        for (int i = 0; i < count; i++) Entries[i].Name = new byte[0x14];
        _rows = new Row[count + Shown];
        _names = new NameWidget[_rows.Length];
        game.Comm.Wrappers.ClearRecords();                                             // FUN_02087688

        byte[] raw = Res.Read("Commu/leader00.dtx");
        _cells = new DstxBank(raw);
        _cellEntries = [.. Enumerable.Range(0, _cells.Blocks.Count).Select(i => DstxBgBlock.ReadEntry(raw, i))];
        _map = new TileBackground(_cells.Texture, AltmMap.Load(Res, "Commu/leader01.atm"));
        AddTitle(0x8E0000);
        AddBack(BackReleased);                                                         // 0x0215749C
        Back.Disabled = true;                                                          // SetState(8)
        _container = Stage.Add(new Widget { Y = 0xC0000, Visible = false });
        _slide = new RecordedMotionPlayer(_container);
        _slide.Add(new RecordedMotion(1, [(0, 0, 0xC0000), (0x10, 0, 0xC0000), (0x18, 0, 0)], [(0, true)], linear: true));
        _list = Place(_container, new Widget(), 0x30, 0x48);
        for (int i = 0; i < _names.Length; i++)
        {
            _names[i] = Place(_list, NameText(6, 0xA0), 0x12, i * RowHeight);
            _names[i].Visible = false;
            ShowRow(i, 2, i | Unusable, i < Shown);
        }
        AddScrollBar(_list, 0x8E0000, new ScrollBar(Shown * RowHeight, 0xB, 0x20)       // 0x021575BC, thumb 0x021576FC
            { Box = (0x93, 0, 0xA3, 0x60), ThumbBox = (0x93, 0, 0xA3, 0x20) }, 0x9B, (5, 0xB), (9, 0x55), 7);
        _cursor = Place(_list, Sprite(0x8E0000, 2, 0x7F), 0x4A, 8);                    // 0x0215775C
        _cursor.Visible = false;
        AddGlow(0x8E0000, 0x11, 4);

        Info = new CommonInfo(game, 10, title: 0, background: BaseImage);                                     // CommonInfo_Create(10, 0, 1, -1)
        Info.Show(pairs ? 0x63 : 0x62);
        game.PlayMusic(5, 0);                                                          // FUN_020734E0(5), FUN_0207361C(5, 0)
        game.Fade.Start(FadeKind.FromBlack, 1);
    }

    /// <summary>The page's own part is ready: 0x02157148.</summary>
    protected void Start() => Run(Main());

    public int Selected => _selected;
    public int Scroll => _scroll;
    public int HostRowIndex => _hostRow;
    public string RowName(int i) => _names[i].Text;
    public bool CanJoin(int i) => _rows[i].Id == i;

    // ---- the page's callbacks ----

    /// <summary>+0x30: the list does not come yet.</summary>
    protected virtual bool Waiting => false;
    /// <summary>+0x1C: the page goes on.</summary>
    protected abstract bool Alive { get; }
    /// <summary>+0x20: an entry's number, or <see cref="HostRow"/>.</summary>
    protected abstract void Choose(int id);
    /// <summary>+0x24.</summary>
    protected abstract void ChooseBack();
    /// <summary>+0x2C: the screen is dark.</summary>
    protected virtual void Dark() { }
    /// <summary>The page's own end, after this screen's.</summary>
    protected abstract void Next();
    /// <summary>The page's own end, when it is over.</summary>
    protected virtual void Ended() { }
    /// <summary>What <see cref="Choose"/> began is not decided yet: the original stands still in it.</summary>
    protected virtual bool Settling => false;
    /// <summary>Each frame once the fade is over.</summary>
    protected virtual void UpdateEntries() { }

    // ---- tasks ----

    private IEnumerable<int> Main()
    {
        foreach (int f in Fade()) yield return f;
        while (Waiting) yield return 0;                                                // 0x0215717C
        _slide.Play(1);                                                                // SetState(0x10)
        while (_slide.Playing) yield return 0;
        Select(0);                                                                     // 0x021573E4
        _busy = false;                                                                 // 0x02157454
        _slid = true;
        Back.Disabled = false;
        InputOn = true;
        for (; ; )
        {
            yield return 0;                                                            // 0x021571B4
            if (_closing) yield break;
            if (_busy || Alive) continue;
            Close();
            yield break;
        }
    }

    /// <summary>0x02157480, 0x021571F8.</summary>
    private void Close()
    {
        if (_closing) return;
        _closing = _busy = true;
        InputOn = false;
        Run(End());
    }

    private IEnumerable<int> End()
    {
        while (Settling) yield return 0;
        foreach (int f in Frames(4)) yield return f;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        foreach (int f in Fade()) yield return f;
        Game.Platform.Sound.ReleaseSceneSoundData();                                   // FUN_020735E4
        Dark();
        Next();
        foreach (int f in Frames(4)) yield return f;
        Ended();
        Finished = true;
    }

    protected override void Step()
    {
        _slide.Step();
        if (Game.Fade.Done && !_closing) UpdateEntries();
        if (_refocus)                                                                  // 0x02157854
        {
            _refocus = false;
            if (_scroll != 0 && _hostRow < _scroll + Shown) _scroll = Math.Clamp(_hostRow - 5, 0, Math.Max(0, Count - Shown));
            if (_hostRow < _selected && _selected > 5) Select(_hostRow);
        }
        else if (!_busy && ChangedFrom >= 0) Refresh();                                // 0x021578DC
        ListBar!.Place(_scroll, Count, Shown);                                         // vfunc 0x178 = 0x021AEAE8
        _cursor.Visible = _slid && _selected >= _scroll && _selected < _scroll + Shown;
        if (_cursor.Visible) _cursor.SetPixelPosition(0x4A, (_selected - _scroll) * RowHeight + 8);
    }

    // ---- rows ----

    /// <summary>List +0x148: the visible rows.</summary>
    private int Count => _rows.Count(r => r.Visible);

    private void Refresh()
    {
        int i = 0;
        for (; i < ChangedFrom; i++) if (Entries[i].Changed) ShowEntry(i);             // 0x021579AC
        for (; i < Entries.Length && Entries[i].Valid; i++) ShowEntry(i);
        ChangedFrom = -1;
        ShowRow(i, 1, HostRow, true);
        _hostRow = i;
        while (++i < _rows.Length) ShowRow(i, 2, i | Unusable, i < Shown);
        _refocus = true;
    }

    /// <summary>0x02157A3C.</summary>
    private void ShowEntry(int i)
    {
        ref var e = ref Entries[i];
        bool join = e.Players + e.OnTheWay < (_pairs ? 2 : 4) && (!e.Open || _openCounts);
        _names[i].Set(e.Name);
        _rows[i] = new() { Cell = join ? 0 : 2, Id = join ? i : i | Unusable, Visible = true };
        e.Changed = false;
    }

    /// <summary>0x021579D8.</summary>
    private void ShowRow(int i, int cell, int id, bool visible)
    {
        _rows[i] = new() { Cell = cell, Id = id, Visible = visible };
        _names[i].Set([]);
    }

    /// <summary>0x021AE228 with a margin of one row (+0x13C).</summary>
    private void Select(int row)
    {
        if (_selected == row) return;
        _selected = row;
        while (row + 1 >= _scroll + Shown && _scroll + Shown < Count) _scroll++;
        while (row - 1 < _scroll && _scroll > 0) _scroll--;
        if (InputOn) Effect(Game, 3);                                                  // 0x021577B8
    }

    // ---- input ----

    /// <summary>Scrolling by touch (vfunc 0x1A0 = 0x021AEBD4, vfunc 0x1A4 = FUN_021AEDA4, no wrap); the cursor stays one row
    /// inside the view.</summary>
    protected override void Scrolled(ScrollCommand command, int value)
    {
        int n = Count, row = _selected, scroll;
        if (command == ScrollCommand.Page)
        {
            (row, scroll) = value < 1 ? (_selected - Shown, _scroll - Shown) : (_selected + Shown, _scroll + Shown);
            if (row < 0) { if (_selected == 0) return; (row, scroll) = (0, 0); }
            else if (n < row) { if (_selected == n - 1) return; (row, scroll) = (n - 1, n - Shown); }
            row = Math.Clamp(row, 0, n - 1);
            if (row == _selected) return;
            scroll = Math.Clamp(scroll, 0, Math.Max(0, n - Shown));
        }
        else scroll = ScrollBar.Target(command == ScrollCommand.Row ? _scroll + value : value, n, Shown, wrap: false);
        if (scroll != _scroll)
        {
            _scroll = scroll;
            int inside = Math.Clamp(_selected, scroll + 1, scroll + Shown - 2);
            if (inside != _selected) Select(inside);
            else Effect(Game, 3);                                                      // vfunc 0x168 → 0x021577B8
        }
        if (command == ScrollCommand.Page) Select(row);
    }

    protected override void Keys(uint trigger, uint repeated)
    {
        if ((repeated & (uint)PadButtons.Down) != 0 && _selected < Count - 1) Select(_selected + 1);
        if ((repeated & (uint)PadButtons.Up) != 0 && _selected > 0) Select(_selected - 1);
        if ((trigger & (uint)PadButtons.A) != 0) Press();
    }

    protected override bool Touch(int x, int y)
    {
        var (lx, ly) = _list.WorldPosition;
        int dx = x - (lx >> 12), dy = y - (ly >> 12);
        if (dx < 0 || dx >= RowWidth || dy < 0 || dy >= Shown * RowHeight) return false;
        int row = _scroll + dy / RowHeight;
        if (row >= _rows.Length || !_rows[row].Visible) return false;
        if (row == _selected) Press();                                                 // focused already
        else Select(row);
        return true;
    }

    /// <summary>0x021574F0.</summary>
    private void Press()
    {
        int id = _rows[_selected].Id;
        if ((id & Unusable) != 0) { Effect(Game, 2); return; }
        Effect(Game, 0);
        Choose(id);
        Close();
    }

    /// <summary>0x0215749C, 0x021571DC.</summary>
    private void BackReleased()
    {
        if (_closing) return;
        Effect(Game, 1);
        ChooseBack();
        Close();
    }

    // ---- drawing ----

    protected override void DrawBottom(IScreen screen)
    {
        if (!_container.Visible) return;
        DrawMap(screen, _map, _container);
        var (lx, ly) = _list.WorldPosition;
        for (int i = 0; i < _rows.Length; i++)
        {
            bool shown = _rows[i].Visible && i >= _scroll && i < _scroll + Shown;
            _names[i].Visible = shown;
            _names[i].SetPixelPosition(0x12, (i - _scroll) * RowHeight);
            if (shown)
                DstxBgBlock.Draw(screen, _cells, _rows[i].Cell, _cellEntries[_rows[i].Cell], lx >> 12, (ly >> 12) + (i - _scroll) * RowHeight,
                    _cells.Texture.Palette);
        }
    }
}
