using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov03;

/// <summary>
/// Job 0xE, JARBAftLstSel_Add 0x02155940: the personal result on the top screen and the ranking list on the touch screen.
/// Read from the code 2026-12-29:
/// - Layers (0x02155D40): top BG1 info/bg (priority 3), BG2 JArena/result_per (2), BG0 the numbers, the round and the group title
///   (0), the leader as OBJ (DrawPrio 0x80 → priority 2, in front of BG2); bottom BG3 info/bg (3), BG2 titles (2), BG0 names (1),
///   BG1 JArena/ranking_table03 (0), OBJ rows (DrawPrio 0xE0 / 0xD9 / 0xD8 → priority 3), scroll bar and button (0).
/// - Window 0 of the bottom screen, (4, 0xC)..(0xEA, 0xAC), follows the slide (0x02158888): inside it only the texts and OBJ are
///   drawn (0x15), on black; outside it the table, the stars and OBJ (0x1A).
/// - The top panel, the table and the list hang from one node (+0x98, 0x021564A0) that slides in from x = 0x100 over 8 frames;
///   the group title 0x840000 + group at (0x80, 0) belongs to the fixed group +0x34. Both star backgrounds scroll by a quarter
///   pixel (0x0215872C). All input is locked until the slide has ended (0x02158800).
/// - The list 0x02156DE8 at (4, 0xC): rows of 0xE0 x 0x20, five on screen, wraps, pages overlap by one row; its scroll bar
///   0x021581A4 (thumb 0x021583F8) is always there. The player's row carries 0x85100B, its colours 0x21.. glowing to 0x79F; the
///   focus skin 0x02158004 (0x85100C, 0x851038 on the first three places) is in front of it and glows from 0x31 to 0x8DF.
/// - The leader (stage +0x12) stands at (0x30, 0xA0) and plays its motion 0x19 when the rank held or rose, else 0x1A, once the
///   slide has ended. 0x02158688 stores the player's row; 0x02155B4C chooses the next job.
/// </summary>
public sealed class JArenaPersonalResultsJob : IJArenaJob
{
    private const int ListX = 4, ListY = 0xC, RowHeight = 0x20, VisibleRows = 5, Rows = 20, SlideFrames = 8;

    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly ArenaRankingData _data;
    private readonly TileBackground _bg, _personal, _table;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _art, _rank, _rows;
    private readonly TextCanvas _round;
    private readonly TextCanvas[] _names = new TextCanvas[Rows], _titles = new TextCanvas[Rows];
    private readonly SpriteActor _skin;
    private readonly PaletteAnimation _playerPulse, _skinPulse;
    private readonly JArenaPageButton _button;
    private readonly PadRepeat _repeat = new();
    private readonly ListCursor _list = new(VisibleRows) { Overlap = 1, Count = Rows };
    private readonly ScrollBar _bar = new(VisibleRows * RowHeight - 0x10, 10, 0x20)
        { X = ListX + 0xE0 + 9, Y = ListY + 0xC, AutoHide = false, Box = (0, 0, 0x10, VisibleRows * RowHeight - 0x10), ThumbBox = (0, 0, 0x10, 0x20) };
    private readonly Ov06CharaSprite? _chara;
    private readonly int _charaBase;
    private readonly DsSurface _inside = new();
    private bool _fadingIn = true;
    private int _slide, _frame;

    public ArenaTournamentResult.RoundResult Result { get; }
    public int Group => Result.Group;
    /// <summary>+0xD8: the first row whose record is the player's.</summary>
    public int PlayerRow { get; }
    public int Row => _list.Row;
    public int ScrollRow => _list.Top;
    public ScrollBar ListBar => _bar;
    public bool Ready => _button.Ready;
    /// <summary>The leader's motion number (-1 without a character).</summary>
    public int CharaMotion => _chara is null ? -1 : _chara.MotionId - _charaBase;
    /// <summary>The slide group's x.</summary>
    public int SlideX => LinearInterpolator.Vector(0x100 << 12, 0, _slide, 0, SlideFrames) >> 12;

    public JArenaPersonalResultsJob(JArenaScene host)
    {
        _host = host;
        _game = host.Game;
        Result = host.TournamentResult ?? throw new InvalidOperationException("Personal results require job D");
        _data = new ArenaRankingData(_game.Globals);
        PlayerRow = Math.Max(0, _data.Entries(Group).ToList().FindIndex(e => e.Player));
        _list.Start(PlayerRow);
        _list.KeySound = () => _game.Platform.Sound.PlayEffect(0x78, 3);      // 0x0214D1B0
        _bar.Place(_list.Top, _list.Count, VisibleRows);
        var r = new ResourceManager(_game.Platform.Assets);
        foreach (string path in new[] { "JArena/JArena.aar", "JArena/ranking_obj_2d.aar", "JArena/result_per_obj.aar",
                     "JArena/ranking_list_obj_2d.aar", "Common/button.aar" })
            r.Mount(path);
        _bg = VsSceneArt.Background(r, "info/bg");
        _personal = VsSceneArt.Background(r, "JArena/result_per");
        _table = VsSceneArt.Background(r, "JArena/ranking_table03");
        _art = VsSceneArt.Bank(r, 0x840000);
        _rank = VsSceneArt.Bank(r, 0x851000);
        _rows = VsSceneArt.Bank(r, 0x8B1000);
        _skin = new SpriteActor(_rank.Bank, _rank.Motions, 0x85100C);
        _playerPulse = JArenaRankResultsJob.Pulse(_rank.Bank, 0x21, 0x79F);
        _skinPulse = JArenaRankResultsJob.Pulse(_rank.Bank, 0x31, 0x8DF);
        _button = new JArenaPageButton(_game, r, StoreRow);
        AlWidgetState.InputLockAll = true;                                    // FUN_021B65BC at the start of Add

        var small = AlftFont.Load(_game.Platform.Assets, "font/DSFont.aft");
        byte[] popular = r.Read("bin/pname.bin");
        for (int row = 0; row < Rows; row++)
        {
            var record = _data.Personal(Group, _data.Entries(Group)[row].Participant);
            _names[row] = new TextCanvas(small, 0x100, 0x10);
            _names[row].PrintWide((byte[])[0x00, 0x30, .. record[..0x14]]);   // a wide space, then the name
            _titles[row] = new TextCanvas(host.Font, 0x100, 0x10);
            _titles[row].Print([0x81, 0x40, .. JArenaRankResultsJob.Title(popular, record[0x34])]);   // 0x0215E714
        }
        var round = new List<byte> { 0x91, 0xE6 };
        foreach (char d in Result.Round.ToString()) { round.Add(0x82); round.Add((byte)(0x4F + d - '0')); }
        round.AddRange([0x90, 0xED, 0x96, 0xDA]);
        _round = new TextCanvas(host.Font, 224, 16) { PaletteIndex = 6 };
        _round.Print([.. round]);

        _chara = ResultMissionPanel.LoadChara(_game, r, (sbyte)_game.Globals.Stage.Raw[0x12], "JArena results", out _charaBase);
        _chara?.SetMotion(_charaBase);
        _game.Fade.Start(FadeKind.FromBlack, 1);
    }

    public static bool HasReward(ArenaTournamentResult.RoundResult result) => result.Round == 20 && result.PlayerRank < 4;
    public static int ExitCursor(ArenaTournamentResult.RoundResult result) =>
        result.Status == ArenaTournamentResult.Outcome.Champion ? 2 : result.OutcomeEnded() ? 1 : 0;

    /// <summary>The rows' box 0x0215E474.</summary>
    private void TouchRow(int x, int y)
    {
        int row = (y - ListY) / RowHeight;
        if (x < ListX || x >= ListX + 0xE2 || y < ListY || row >= VisibleRows || _list.Top + row == Row) return;
        _list.KeySound!();
        _list.SetRow(_list.Top + row);
    }

    /// <summary>0x02158688: save +0x4AF7 of the group = the player's row.</summary>
    private void StoreRow()
    {
        var save = _game.Globals.Save;
        int m = ArenaTournamentSetup.MetaOffset(Group);
        save.Image.Data[m + 3] = (byte)PlayerRow;
        save.Dirty.Add((m + 3, 1));
    }

    /// <summary>0x02158800.</summary>
    private void SlideEnded()
    {
        var save = _game.Globals.Save.Image.Data;
        _chara?.SetMotion(_charaBase + (save[ArenaTournamentSetup.MetaOffset(Group) + 3] < Result.PlayerRank ? 0x1A : 0x19));
        AlWidgetState.InputLockAll = false;                                   // FUN_021B65CC
        _button.Enabled = true;
        SetSkin();
    }

    /// <summary>0x02158594: the skin's motion, started again whenever it moves to another row.</summary>
    private void SetSkin() => _skin.SetMotion(_data.Entries(Group)[Row].Rank < 3 ? 0x851038 : 0x85100C);

    public void Update()
    {
        ++_frame;
        if (_button.Leaving && _game.Fade.Step())
        {
            AlWidgetState.InputLockAll = false;
            _host.EndJob(0xE, HasReward(Result) ? 0xF : 0x10, HasReward(Result) ? 0 : ExitCursor(Result));
            return;
        }
        if (_fadingIn && _game.Fade.Step()) _fadingIn = false;                // 0x02155B24
        var input = _game.Platform.Input;
        bool ready = Ready;
        int row = Row;
        var bar = _bar.Touch(input, !ready);
        if (ready && !_button.Handle(input, bar.Hit))
        {
            _list.Keys((uint)input.Trigger | _repeat.Update((uint)input.Held));
            if (bar.Hit) _list.Scrolled(bar.Command, bar.Value);
            else if (input.TouchTrigger) TouchRow(input.TouchX, input.TouchY);
        }
        if (Row != row) SetSkin();
        if (_slide < SlideFrames && ++_slide == SlideFrames) SlideEnded();
        _bar.Place(_list.Top, _list.Count, VisibleRows);
        _chara?.Update();
        _playerPulse.Update();
        _skinPulse.Update();
        _skin.Update();
        _button.Update();
        Draw();
    }

    /// <summary>The digits of a number: the first at x + <paramref name="first"/>, the others <paramref name="step"/> on.</summary>
    private void Number(IScreen s, string digits, int bank, int x, int y, int first, int step)
    {
        for (int i = 0; i < digits.Length; i++) VsSceneArt.Draw(_art, bank + digits[i] - '0', x + first + i * step, y, s);
    }

    private void Draw()
    {
        var p = _game.Platform;
        var save = _game.Globals.Save.Image.Data;
        int m = ArenaTournamentSetup.MetaOffset(Group), dx = SlideX;
        _bg.ScrollX = -(_frame >> 2);
        _bg.ScrollY = _frame >> 2;

        var s = p.TopScreen;
        _bg.Draw(s);
        _personal.DrawAt(s, dx, 0);
        _chara?.Draw(s, 0x30 + dx, 0xA0);
        VsSceneArt.Draw(_art, 0x840000 + Group, 0x80, 0, s);                  // table 0x0215D520
        _round.Draw(s, 0x15 + dx + (Result.Round < 10 ? 6 : 0), 0x28);
        string before = (save[m + 3] + 1).ToString(), now = (Result.PlayerRank + 1).ToString();
        string total = Result.Scores[save[m + 1]].ToString();
        Number(s, before, 0x840004, 0x12 + dx, 0x46, before.Length == 1 ? 6 : 0, 10);
        Number(s, now, 0x84000E, 0x44 + dx, 0x46, now.Length == 1 ? 6 : 0, 10);
        for (int i = 0; i < 4; i++) Number(s, save[m + 4 + i].ToString("D2"), 0x840004, 0xCA + dx, 0x48 + 0x13 * i, 0, 13);
        Number(s, total, 0x840004, 0xC4 + dx, 0xB0, total.Length == 1 ? 12 : total.Length == 2 ? 8 : 0, 12);

        s = p.BottomScreen;
        _bg.Draw(s);
        DrawRows(s, dx);
        _table.DrawAt(s, dx, 0);
        _inside.Clear(TileBackground.Black);
        DrawRows(_inside, dx);
        for (int row = _list.Top; row < Math.Min(_list.Top + VisibleRows, Rows); row++)
        {
            int y = ListY + RowHeight * (row - _list.Top);
            _titles[row].Draw(_inside, 0x1A + dx, y + 3);
            _names[row].Draw(_inside, 0x1A + dx, y + 0x10);
        }
        JArenaRankResultsJob.CopyWindow(s, _inside, Math.Min(ListX + dx, 0x100), ListY, Math.Min(0xEA + dx, 0x100), 0xAC);
        VsSceneArt.Draw(_rank, 0x851005, _bar.X + 8 + dx, _bar.Y + 10, s);
        VsSceneArt.Draw(_rank, 0x851009, _bar.X + 8 + dx, _bar.Y + _bar.Length - 10, s);
        VsSceneArt.Draw(_rank, 0x851007, _bar.X + 9 + dx, _bar.ThumbY, s);
        _button.Draw(s);
    }

    /// <summary>The rows' sprites (0x02156DE8), back to front: plates 0xE0, the player's mark and the skin 0xD9, the rest 0xD8.</summary>
    private void DrawRows(IScreen s, int dx)
    {
        int listX = ListX + dx, end = Math.Min(_list.Top + VisibleRows, Rows);
        int Y(int row) => ListY + RowHeight * (row - _list.Top);
        for (int row = _list.Top; row < end; row++) VsSceneArt.Draw(_rows, 0x8B1000, listX + 0x6C, Y(row) + 0x10, s);
        if (PlayerRow >= _list.Top && PlayerRow < end) VsSceneArt.Draw(_rank, 0x85100B, listX + 0x74, Y(PlayerRow) + 0x10, s);
        if (_button.Enabled)                                                  // the list has the focus since 0x02158800
        {
            _skin.X = listX + 0x74;
            _skin.Y = Y(Row) + 0x10;
            _skin.Draw(s);
        }
        for (int row = _list.Top; row < end; row++)
        {
            int y = Y(row);
            var e = _data.Entries(Group)[row];
            int rank = e.Rank + 1;
            if (rank <= 3) VsSceneArt.Draw(_rank, 0x851018 + e.Rank, listX + 0x11, y + 0x14, s);
            else
            {
                if (rank >= 10) VsSceneArt.Draw(_rank, 0x85101B + rank / 10, listX + 0xE, y + 0x10, s);
                VsSceneArt.Draw(_rank, 0x85101B + rank % 10, listX + (rank >= 10 ? 0x16 : 0x12), y + 0x10, s);
            }
            string digits = e.Score.ToString();
            int x = listX + 0xC7 + (digits.Length == 3 ? 4 : digits.Length == 2 ? 8 : 12);
            foreach (char d in digits) { VsSceneArt.Draw(_rank, 0x85102D + d - '0', x, y + 0xD, s); x += 8; }
            VsSceneArt.Draw(_rank, 0x851026 + _data.Personal(Group, e.Participant)[0x36], listX + 0xB4, y + 0x10, s);   // table 0x0215E450
            if (_data.Flag(Group, e.Participant)) VsSceneArt.Draw(_rank, 0x851025, listX + 0x98, y + 0x18, s);
        }
    }
}

/// <summary>Job 0xF, JAGetJPower_Add 0x0215B44C: after the last round the J Power prize for the first four places. After the fade
/// (0x0215B550) the window on the touch screen shows the six values and they are added to the save; when it has closed
/// (0x0215B794) the job ends as job 0xE (0x0215B6F0: cursor 2 for the champion, else 1).</summary>
public sealed class JArenaJPowerJob : IJArenaJob
{
    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly Ov05MessageWindow _window;
    private int _phase;

    public ArenaTournamentResult.RoundResult Result { get; }
    public int[] Rewards { get; }
    public bool Ready => _phase == 1 && _window.Waiting;

    public JArenaJPowerJob(JArenaScene host)
    {
        _host = host;
        _game = host.Game;
        Result = host.TournamentResult ?? throw new InvalidOperationException("Reward requires tournament results");
        Rewards = Reward(_game, Result.Group, Result.PlayerRank);
        _window = new Ov05MessageWindow(_game, CommWinMessages.Load(_game.Platform.Assets), host.Font);
        _game.Fade.Start(FadeKind.FromBlack, 1);
    }

    /// <summary>Table 0x0215D648: [group][min(place, 3)][J Power colour].</summary>
    public static int[] Reward(JusGame game, int group, int place)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(group);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(group, 3);
        byte[] raw = game.Tables!.ReadRange(0x0215D648u + (uint)(group * 0x60 + Math.Min(place, 3) * 0x18), 0x18);
        return [.. Enumerable.Range(0, 6).Select(i => BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(i * 4)))];
    }

    /// <summary>FUN_02072870: a value that is not 0 is added to the current record's J Power, 0..99999.</summary>
    private void Credit()
    {
        var save = _game.Globals.Save;
        int o = SaveImage.RecordsOffset + save.Image.Record * SaveImage.RecordSize + 8;
        for (int i = 0; i < 6; i++)
        {
            if (Rewards[i] == 0) continue;
            var b = save.Image.Data.AsSpan(o + i * 4, 4);
            BinaryPrimitives.WriteInt32LittleEndian(b, Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(b) + Rewards[i], 0, 99999));
        }
        save.Dirty.Add((o, 0x18));
        save.AutoSaveRequested = true;
    }

    public void Update()
    {
        var p = _game.Platform;
        p.TopScreen.Clear(TileBackground.Black);
        p.BottomScreen.Clear(TileBackground.Black);
        if (_phase == 0 && _game.Fade.Step())
        {
            Credit();
            _window.ShowJPower(Rewards);
            _phase = 1;
        }
        else if (_phase == 1)
        {
            _window.Update();
            _window.Draw(p.BottomScreen);
            if (_window.Closed)
            {
                _game.Fade.Start(FadeKind.ToBlack, 1);
                _phase = 2;
            }
        }
        else if (_phase == 2 && _game.Fade.Step()) _host.EndJob(0xE, 0x10, JArenaPersonalResultsJob.ExitCursor(Result));
    }
}
