using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;
using Jus.Game.Net.Wfc;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu page 20 (Add 0x0215197C, rows 0x02152A40): the friend list. A row is a block cell of Commu/friend_list02.dtx
/// (0 = empty, 1 = a code that was typed in, 2 = a name, 3 = a name and the last meeting) with the battles, the wins and a
/// sign for friends who have each other on their lists. Choosing a friend asks whether to delete them (message 0x37). Back
/// returns to page 19.
///
/// <para>The list (ov12 0x021AE114) is at (8, 0x10): rows of 0xD8 x 0x20, five on screen, margin 1, it wraps (+0x140) and
/// Left / Right turn a page less one row (+0x141, +0x144 = 1; FUN_021AEDA4). Its scroll bar (<see cref="ScrollBar"/>,
/// 0x02152794, boxes from the static initializer 0x02168CA0) has margin 0x13 and is hidden while all rows fit.</para>
/// </summary>
public sealed class CommuFriendListPage : CommuPage
{
    private const int Shown = 5, RowHeight = 0x20, RowWidth = 0xD8, Overlap = 1;

    /// <summary>The widgets of a place on the screen.</summary>
    private sealed class Row
    {
        public required Widget Holder;
        public required NameWidget Name;
        public required SpriteWidget Sign;
        public readonly List<SpriteWidget> Digits = [];
        public int Cell;
    }

    private readonly CommuMenuScene _menu;
    private readonly DstxBank _cells;
    private readonly int[] _cellEntries;
    private readonly TileBackground _map;
    private readonly Widget _container, _list;
    private readonly RecordedMotionPlayer _slide;
    private readonly Row[] _rows = new Row[Shown];
    private readonly SpriteWidget _cursor;
    private readonly int[] _friends = new int[WiFiGame.FriendCount];                   // +0x640
    private int _count, _selected, _top;                    // +0x708; list +0x138, +0x18C
    private bool _leaving;

    public CommuFriendListPage(JusGame game, CommuMenuScene menu) : base(game, "Common/button.aar", "Commu/friend_obj_3d.aar")
    {
        _menu = menu;
        WiFiGame.MeetRecordOwners(game);
        Collect();
        byte[] raw = Res.Read("Commu/friend_list02.dtx");
        _cells = new DstxBank(raw);
        _cellEntries = [.. Enumerable.Range(0, _cells.Blocks.Count).Select(i => DstxBgBlock.ReadEntry(raw, i))];
        _map = new TileBackground(_cells.Texture, AltmMap.Load(Res, "Commu/friend_list03.atm"));
        AddTitle(0x810000);
        AddBack(BackReleased);                                                         // 0x02152554

        _container = Stage.Add(new Widget { Y = -0xC0000 });
        _slide = new RecordedMotionPlayer(_container);
        _slide.Add(new RecordedMotion(1, [(0, 0, -0xC0000), (0x10, 0, -0xC0000), (0x18, 0, 0)], [(0, true)], linear: true));
        _slide.Play(1);
        _list = Place(_container, new Widget(), 8, 0x10);
        for (int i = 0; i < Shown; i++)
        {
            var holder = Place(_list, new Widget(), 0, i * RowHeight);
            _rows[i] = new()
            {
                Holder = holder,
                Name = Place(holder, NameText(0, 0xA0), 0x18, 8),                      // 0x02152E60
                Sign = Place(holder, Sprite(0x810000, 8, 0xA0), 0xB, 0x11),
            };
        }
        AddScrollBar(_list, 0x810000, new ScrollBar(Shown * RowHeight, 0x13, 0x20)      // 0x02152794, thumb 0x021528B8
            { Box = (0xDD, 8, 0xED, 0x98), ThumbBox = (0xDD, 0, 0xED, 0x20) }, 0xE5, (1, 0x13), (5, 0x8D), 3);
        _cursor = Place(_list, Sprite(0x810000, 7, 0x7F), 0x69, 0x11);                 // 0x02152918
        _cursor.Visible = false;
        AddGlow(0x810000, 0x11, 4);
        FillRows();

        Info = new CommonInfo(game, 0xF, title: 0, background: BaseImage);                                    // CommonInfo_Create(0xF, 0, 1, -1)
        Info.Show(0x73);
        game.PlayMusic(5, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
        Run(Enter());
    }

    public int Count => _count;
    public int Selected => _selected;
    public int Top => _top;
    public string RowName(int i) => _rows[i].Name.Text;
    public int RowCell(int i) => _rows[i].Cell;

    /// <summary>The list's +0x148: there are always five rows.</summary>
    private int RowCount => Math.Max(_count, Shown);

    /// <summary>0x02152528.</summary>
    private IEnumerable<int> Enter()
    {
        while (_slide.Playing) yield return 0;
        InputOn = true;
    }

    private void BackReleased()
    {
        if (_leaving) return;
        _leaving = true;
        InputOn = false;
        Effect(Game, 1);
        _menu.Page = 0x13;
        Run(End());
    }

    /// <summary>0x02152250.</summary>
    private IEnumerable<int> End()
    {
        foreach (int f in Frames(4)) yield return f;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        foreach (int f in Fade()) yield return f;
        Game.Platform.Sound.ReleaseSceneSoundData();                                   // FUN_020735E4
        Finished = true;
    }

    // ---- rows ----

    /// <summary>FUN_02152100.</summary>
    private void Collect()
    {
        _count = 0;
        for (int i = 0; i < _friends.Length; i++)
            if (WiFiGame.FriendEntry(Game, i).Type != WfcFriendType.None) _friends[_count++] = i;
        Array.Fill(_friends, -1, _count, _friends.Length - _count);
    }

    private void FillRows()
    {
        for (int i = 0; i < Shown; i++) FillRow(_rows[i], _friends[_top + i]);
    }

    /// <summary>0x02152A40.</summary>
    private void FillRow(Row row, int friend)
    {
        foreach (var d in row.Digits) d.Visible = false;
        row.Name.Set([]);
        row.Sign.Visible = friend >= 0;
        row.Cell = 0;
        if (friend < 0) return;
        var entry = WiFiGame.FriendEntry(Game, friend);
        var record = WiFiGame.FriendRecordOf(Game, friend);
        int month = record[0x15];
        row.Cell = entry.Type switch
        {
            WfcFriendType.FriendCode => 1,
            WfcFriendType.ProfileId when month == 0xFF => 1,                           // 0x021A26E0
            WfcFriendType.ProfileId when month is >= 1 and <= 12 => 3,
            _ => 2,
        };
        row.Sign.SetMotion(0x810000 | (entry.IsMutual ? 8 : 9));                       // 0x021A2940
        int used = 0;
        if (row.Cell == 1)
        {
            ulong code = month == 0xFF ? WiFiGame.ParseCode(record[..0x14]) : 0;       // 0x021A2728
            var digits = WiFiGame.CodeText(code);
            for (int i = 0; i < digits.Length; i++) Digit(digits[i] - '0' + 0x1E, 0x91 + i * 5, 0xF);
            return;
        }
        row.Name.Set(record[..0x14]);
        if (row.Cell == 3)
        {
            Number(record[0x14] + 2000, 4, 10, 0x1A, 0x1E);
            ReadOnlySpan<int> at = [0x35, 0x44, 0x58, 0x6B, 0x7E];                     // month, day, hour, minute, second
            for (int i = 0; i < at.Length; i++) Number(record[0x15 + i], 2, 10, at[i], 0x1E);
        }
        Score(BinaryPrimitives.ReadUInt16LittleEndian(record[0x1C..]), 0x91);
        Score(BinaryPrimitives.ReadUInt16LittleEndian(record[0x1E..]), 0xB3);

        void Score(int n, int x) => Number(n, n < 1000 ? 3 : 4, 0x14, n < 1000 ? x : x - 4, 0x11);

        // FUN_02151668: the largest number of that many digits at most
        void Number(int n, int length, int motion, int x, int y)
        {
            string s = Math.Min(n, (int)Math.Pow(10, length) - 1).ToString().PadLeft(length, '0');
            for (int i = 0; i < length; i++) Digit(s[i] - '0' + motion, x + i * 6, y);
        }

        // 0x021529E4
        void Digit(int motion, int x, int y)
        {
            if (used == row.Digits.Count) row.Digits.Add(Place(row.Holder, Sprite(0x810000, motion, 0xA0), x, y));
            var d = row.Digits[used++];
            d.SetMotion(0x810000 | motion);
            d.SetPixelPosition(x, y);
            d.Visible = true;
        }
    }

    // ---- input ----

    protected override void Step()
    {
        _slide.Step();
        ListBar!.Place(_top, RowCount, Shown);                                         // vfunc 0x178 = 0x021AEAE8
        _cursor.Visible = InputOn && _selected >= _top && _selected < _top + Shown;
        if (_cursor.Visible) _cursor.SetPixelPosition(0x69, (_selected - _top) * RowHeight + 0x11);
    }

    protected override void Keys(uint trigger, uint repeated)
    {
        int n = RowCount;                                                              // 0x021AE8DC
        if ((repeated & (uint)PadButtons.Down) != 0) Select(_selected < n - 1 ? _selected + 1 : 0);
        if ((repeated & (uint)PadButtons.Up) != 0) Select(_selected < 1 ? n - 1 : _selected - 1);
        if ((repeated & (uint)PadButtons.Right) != 0) TurnPage(1);
        if ((repeated & (uint)PadButtons.Left) != 0) TurnPage(-1);
        if ((trigger & (uint)PadButtons.A) != 0) Press();
    }

    protected override bool Touch(int x, int y)
    {
        var (lx, ly) = _list.WorldPosition;
        int dx = x - (lx >> 12), dy = y - (ly >> 12);
        if (dx < 0 || dx >= RowWidth || dy < 0 || dy >= Shown * RowHeight) return false;
        int row = _top + dy / RowHeight;
        if (row == _selected) Press();                                                 // focused already
        else Select(row);
        return true;
    }

    /// <summary>0x021AE228 with a margin of one row; the sound is the row skin's follow function 0x02152974.</summary>
    private void Select(int row)
    {
        if (row == _selected) return;
        _selected = row;
        int top = _top;
        while (row + 1 >= _top + Shown && _top + Shown < RowCount) _top++;
        while (row - 1 < _top && _top > 0) _top--;
        if (_top != top) FillRows();
        Effect(Game, 3);
    }

    /// <summary>Scrolling by touch (vfunc 0x1A0 = 0x021AEBD4); the cursor stays one row inside the view.</summary>
    protected override void Scrolled(ScrollCommand command, int value)
    {
        if (command == ScrollCommand.Page) { TurnPage(value); return; }
        int top = ScrollBar.Target(command == ScrollCommand.Row ? _top + value : value, RowCount, Shown, wrap: command == ScrollCommand.Row);
        if (top == _top) return;
        _top = top;
        FillRows();
        int inside = Math.Clamp(_selected, top + 1, top + Shown - 2);
        if (inside != _selected) Select(inside);
        else Effect(Game, 3);                                                          // vfunc 0x168 → 0x02152974
    }

    /// <summary>FUN_021AEDA4 with wrap.</summary>
    private void TurnPage(int dir)
    {
        int n = RowCount, i, top;
        if (dir < 1)
        {
            (i, top) = (_selected - Shown - Overlap, _top - Shown - Overlap);
            if (i < 0) (i, top) = _selected == 0 ? (n - 1, n - Shown) : (0, 0);
        }
        else
        {
            (i, top) = (_selected + Shown - Overlap, _top + Shown - Overlap);
            if (n < i) (i, top) = _selected == n - 1 ? (0, 0) : (n - 1, n - Shown);
        }
        i = Math.Clamp(i, 0, n - 1);
        if (i == _selected) return;
        _top = Math.Clamp(top, 0, n - Shown);
        FillRows();
        Select(i);
    }

    /// <summary>0x021525AC.</summary>
    private void Press()
    {
        if (_selected >= RowCount) return;                                             // the row is hidden
        if (_friends[_selected] < 0)
        {
            Effect(Game, 2);
            return;
        }
        Effect(Game, 0);
        Run(AskToDelete(_friends[_selected]));
    }

    private IEnumerable<int> AskToDelete(int friend)
    {
        Locked = true;
        foreach (int f in ShowAndWait(0x37)) yield return f;
        if (Window.Answer == 0)
        {
            WiFiGame.DeleteFriend(Game, friend);                                       // 0x021A2958
            Collect();
            _top = _count <= Shown ? 0 : Math.Min(_top, _count - Shown);               // FUN_0215214C
            FillRows();
        }
        Locked = false;
    }

    // ---- drawing ----

    protected override void DrawBottom(IScreen screen)
    {
        DrawMap(screen, _map, _container);
        var (lx, ly) = _list.WorldPosition;
        for (int i = 0; i < Shown; i++)
            DstxBgBlock.Draw(screen, _cells, _rows[i].Cell, _cellEntries[_rows[i].Cell], lx >> 12, (ly >> 12) + i * RowHeight, _cells.Texture.Palette);
    }
}
