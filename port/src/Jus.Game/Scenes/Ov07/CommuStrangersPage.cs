using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu page 15, CommuMenuWiFiAbMatch.cpp (Add 0x02154644): the Wi-Fi session looks for players anywhere. While it
/// does, three rows show "searching"; once there is a group, each row changes to a player with name, battles and wins, and
/// the menu ends with code 0xE. Back stops the search and returns to page 14.
/// </summary>
public sealed class CommuStrangersPage : CommuPage
{
    private const int Rows = 4, RowStep = 0x18;

    /// <summary>Row work (0x34 bytes at +0x5C).</summary>
    private sealed class Row
    {
        public int State, Counter;                          // +4, +8
        public bool Sent;                                   // +0xC: what it shows is already on its way out
        public readonly (Widget Widget, RecordedMotionPlayer Motion)?[] Parts = new (Widget, RecordedMotionPlayer)?[8];   // +0x10
        public int Group;                                   // +0x30: 0 = part 0, 1 = parts 1-3, 4 = parts 4-7
    }

    private readonly CommuMenuScene _menu;
    private readonly WiFiGame? _wifi;
    private readonly TileBackground _map;
    private readonly RecordedMotionPlayer _slide;           // +0x28
    private readonly Row[] _rows = new Row[Rows];
    private readonly NameWidget[] _names = new NameWidget[Rows];
    private bool _together, _shown;                         // +0x12C, +0x130
    private int _count, _local;                             // +0x134, +0x138
    private bool _leaving;

    public CommuStrangersPage(JusGame game, CommuMenuScene menu) : base(game, "Common/button.aar", "Commu/member_obj_3d.aar")
    {
        _menu = menu;
        _wifi = game.Comm.WiFi as WiFiGame;
        _map = new TileBackground(DsigImage.Load(Res, "Commu/matchmake.dig"), AltmMap.Load(Res, "Commu/matchmake.atm"));
        AddTitle(0x8F0000);
        AddBack(BackReleased);                                                         // 0x02155180
        Back.Disabled = true;                                                          // SetState(8)

        var list = Stage.Add(new Widget { Y = 0xB2000 });
        _slide = new RecordedMotionPlayer(list);
        _slide.Add(new RecordedMotion(1, [(0, 0, 0xB2000), (0x1E, 0, 0xB2000), (0x26, 0, 0)], [(0, true)], linear: true));
        PaintRow(3, 10);
        for (int i = 0; i < Rows; i++)
        {
            var row = _rows[i] = new Row();
            int y = i * RowStep + 0x4C;
            if (i < 3)
            {
                row.Parts[0] = Slide(list, Sprite(0x8F0000, 0x11, 0x80), 0x80, y);
                row.Parts[1] = Slide(list, Sprite(0x8F0000, 0x12, 0x80), 0x60, y);
                row.Parts[2] = Slide(list, Sprite(0x8F0000, 0x13, 0x80), 0xC4, y);
                row.Parts[3] = Appear(list, Sprite(0x8F0000, 0x14, 0x80), 0x98, y);
            }
            row.Parts[4] = Slide(list, _names[i] = NameText(6, 0x80), 0x28, y - 8);
            var record = new Widget { DrawPrio = 0x80000 };
            row.Parts[5] = Slide(list, record, 0x98, y);
            Place(record, Sprite(0x8F0000, 0x1F, 0x80), 0x27, 0);
            Place(record, Sprite(0x8F0000, 0x20, 0x80), 0x51, 0);
            Place(record, Sprite(0x8F0000, i + 0x21, 0x80), 0x1C - 0x98, 0);
            row.Parts[7] = Appear(list, Sprite(0x8F0000, 0x14, 0x80), 0x98, y);
        }

        Info = new CommonInfo(game, 0xD, title: 0, background: BaseImage);                                    // CommonInfo_Create(0xD, 0, 1, -1)
        Info.Show(0x6B);
        _wifi?.Window.Attach(new CommuWindow(Window), 0, false);                       // 0x021A3228(window, 0, 0)
        game.Fade.Start(FadeKind.FromBlack, 1);
        game.PlayMusic(5, 0);
        _slide.Play(1);
        game.Comm.ClearProceed();                                                      // FUN_02088330
        Run(FadeIn());
        Run(StartSearch());
    }

    public bool Together => _together;
    public string RowName(int i) => _names[i].Text;
    public bool RowShown(int i) => _rows[i].Group == 4 && _rows[i].Parts[4]!.Value.Widget.Visible;

    // ---- the rows ----

    /// <summary>FUN_02154CDC: motion 1 hidden, 3 in from the right, 5 out to the left, 0x10 frames each.</summary>
    private static (Widget, RecordedMotionPlayer)? Slide(Widget list, Widget w, int x, int y)
    {
        int fx = x << 12, fy = y << 12;
        var m = Attach(list, w, x, y);
        m.Add(new RecordedMotion(3, [(0, fx + 0xD8000, fy), (0x10, fx, fy)], [(0, true)], linear: true));
        m.Add(new RecordedMotion(5, [(0, fx, fy), (0x10, fx - 0xF0000, fy)], [(0, true), (0x10, false)], linear: true));
        return (w, m);
    }

    /// <summary>FUN_02154E60: the same times, but it appears at the end and is gone at once.</summary>
    private static (Widget, RecordedMotionPlayer)? Appear(Widget list, Widget w, int x, int y)
    {
        int fx = x << 12, fy = y << 12;
        var m = Attach(list, w, x, y);
        m.Add(new RecordedMotion(3, [(0, fx + 0xD8000, fy), (0x10, fx, fy)], [(0, false), (0x10, true)], linear: true));
        m.Add(new RecordedMotion(5, [(0, fx, fy)], [(0, false)], linear: false));
        return (w, m);
    }

    private static RecordedMotionPlayer Attach(Widget list, Widget w, int x, int y)
    {
        w.SetPixelPosition(x, y);
        w.Visible = false;
        list.Add(w);
        return new RecordedMotionPlayer(w);
    }

    /// <summary>FUN_02155220.</summary>
    private static void Play(Row row, int motion)
    {
        int last = row.Group switch { 0 => 0, 1 => 3, 4 => 7, _ => -1 };
        for (int i = row.Group; i <= last; i++) row.Parts[i]?.Motion.Play(motion);
    }

    /// <summary>FUN_021552B0.</summary>
    private static bool Stopped(Row row) => row.Parts[row.Group] is not { } p || !p.Motion.Playing;

    /// <summary>FUN_021551E8 / FUN_02151058: the palette of the map behind a row.</summary>
    private void PaintRow(int row, int palette)
    {
        for (int y = row * 3 + 8; y < row * 3 + 0xB; y++)
            for (int x = 1; x < 0x1F; x++)
            {
                ref ushort e = ref _map.Map.Entries[y * _map.Map.Width + x];
                e = (ushort)(e & 0xFFF | palette << 12);
            }
    }

    /// <summary>FUN_021552CC: up to five digits from the right; a number of fewer than five or four starts further right.</summary>
    private void AddNumber(Widget parent, int value, int x5, int x4, int x3)
    {
        var digits = new int[5];
        for (int i = 4, unit = 10000; i > 0; i--, unit /= 10) (digits[i], value) = (value / unit, value % unit);
        digits[0] = value;
        int n = digits[4] != 0 ? 4 : digits[3] != 0 ? 3 : 2, x = n == 4 ? x5 : n == 3 ? x4 : x3;
        for (bool any = false; n >= 0; n--, x += 6)
        {
            any |= digits[n] != 0;
            if (any || n == 0) Place(parent, Sprite(0x8F0000, digits[n] + 0x15, 0x80), x, 0);
        }
    }

    // ---- tasks ----

    /// <summary>0x02154C30.</summary>
    private IEnumerable<int> FadeIn()
    {
        foreach (int f in Fade()) yield return f;
        InputOn = true;
    }

    /// <summary>0x02154C58.</summary>
    private IEnumerable<int> StartSearch()
    {
        while (_slide.Playing) yield return 0;
        if (_wifi is not null) (_wifi.Request, _wifi.GroupSize) = (1, 4);              // 0x0219ADF4, 0x0219AE0C
        foreach (int f in Frames(10)) yield return f;
        Back.Disabled = false;
    }

    protected override void Step()
    {
        _slide.Step();
        foreach (var r in _rows)
            foreach (var p in r.Parts) p?.Motion.Step();
        if (!_leaving) Frame();
    }

    /// <summary>0x021553A0.</summary>
    private void Frame()
    {
        if (_wifi is { IsOver: false, Window.HasError: true })
        {
            Leave();
            return;
        }
        if (!_together)
        {
            if (_wifi is { IsOver: false, Stage: >= WiFiStage.Group })                 // 0x0219A15C
            {
                _together = _shown = true;
                _local = _wifi.LocalSlot;                                              // 0x0219B620
                ShowPlayers();
                Back.Disabled = true;
            }
            else if (_wifi is { SearchTimeOver: true }) Info!.Show(_wifi.HereCount < 2 ? 0x6D : 0x6B);   // 0x0219BA34
        }
        _count = _wifi?.HereCount ?? 0;                                                // 0x0219B4A4
        if (_together && _count < 2 && _rows.All(r => r.State >= 0x16) && !_wifi!.IsClosed) _wifi.Fail(3);   // 0x0219A998
        for (int i = 0; i < Rows; i++) StepRow(i, _rows[i]);
        if (_rows.Any(r => r.State != 0x1F)) return;
        _menu.EndWith(0xE);                                                            // FUN_0214DD6C
        Leave();
    }

    private void ShowPlayers()
    {
        for (int i = 0; i < Rows; i++)
        {
            bool there = i < _count;                                                   // the count of the frame before
            PaintRow(i, there ? 0xB : 10);
            if (!there) continue;
            var data = _wifi!.DataOf(_wifi.AidOfSlot(i));
            _names[i].Set(data is null ? [] : data.ShownNameBytes);                    // 0x0219B5AC(i, 1)
            var record = _rows[i].Parts[5]!.Value.Widget;
            AddNumber(record, data?.Record2 ?? 0, 6, 9, 0xC);                          // 0x0219B5DC
            AddNumber(record, data?.Record4 ?? 0, 0x31, 0x34, 0x37);                   // 0x0219B604
            if (i != _local) continue;
            Place(record, Sprite(0x8F0000, 0x10, 0x7F), -0x1D, 0);
            AddGlow(0x8F0000, 0x31, 4);
        }
        Info!.Show(0x6C);
    }

    /// <summary>The rows' states (jump table 0x021555FC). 10 and 11: "searching" (part 0), or a player found (parts 1 to 3).</summary>
    private void StepRow(int i, Row r)
    {
        bool found = i < _count - 1;
        switch (r.State)
        {
            case 0:
                r.Sent = false;
                if (i >= 3) (r.Group, r.State) = (0, 0xF);
                else if (!_slide.Playing) Show(r, 0, 10);
                break;
            case 10:
                if (!Stopped(r)) break;
                r.State = 11;
                goto case 11;
            case 11:
                if (r.Group == 0)
                {
                    if (_shown)
                    {
                        Play(r, 5);
                        (r.Counter, r.State, r.Sent) = ((i + 1) * 0x1E, 0x13, true);
                    }
                    else if (found) Change(r, 1);
                }
                else if (_shown) (r.Counter, r.State) = ((i + 1) * 0x1E, 0x13);
                else if (!found) Change(r, 0);
                break;
            case 0xF:
                if (_shown) (r.Group, r.Counter, r.State) = (0, (i + 1) * 0x1E, 0x13);
                break;
            case 0x13:
                if (_together) r.State = 0x14;
                break;
            case 0x14:
                if (--r.Counter != 0) break;
                if (!r.Sent) Play(r, 5);
                if (i < _count) Show(r, 4, 0x15);
                else r.State = 0x1F;
                break;
            case 0x15:
                if (Stopped(r)) (r.Counter, r.State) = (0x78, 0x16);
                break;
            case 0x16:
                if (--r.Counter == 0) r.State = 0x1F;
                break;
        }
    }

    private static void Show(Row r, int group, int state)
    {
        r.Group = group;
        Play(r, 3);
        r.State = state;
    }

    private static void Change(Row r, int group)
    {
        Play(r, 5);
        Show(r, group, 10);
    }

    private void BackReleased()
    {
        if (_together) return;
        _wifi?.LeaveStrangers();                                                       // 0x0219AE24
        _menu.Page = 0xE;
        Effect(Game, 1);
        Leave();
    }

    /// <summary>0x02154FD4.</summary>
    private void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        InputOn = false;
        Run(End());
    }

    private IEnumerable<int> End()
    {
        foreach (int f in Frames(4)) yield return f;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        foreach (int f in Fade()) yield return f;
        Game.Platform.Sound.ReleaseSceneSoundData();                                   // FUN_020735E4
        _wifi?.Window.Detach();                                                        // 0x021A3248
        if (_together && _wifi is { IsClosed: false }) _wifi.EndWithAnyLoss = true;    // 0x0219BF68
        Finished = true;
    }

    protected override void DrawBottom(IScreen screen) => DrawMap(screen, _map, _slide.Widget);
}
