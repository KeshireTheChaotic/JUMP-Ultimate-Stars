using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov03;

/// <summary>
/// Job 0xD, JARBAftLstAll_Add 0x0215261C: the points of the round are applied (0x021C56D0) and the whole ranking scrolls over
/// both screens, from the last place up; the A button leads to job 0xE. Read from the code 2026-12-29:
/// - Displays as after FUN_02043264(0): the main engine is the top screen. Layers (0x021529F0; info/bg is not loaded, 0x02152EF4
///   skips its two entries, so black shows where nothing covers it):
///   top BG1 ranking_table01 (priority 0), BG0 the rows' sprites and titles (1), BG3 names (2), BG2 ranking_list (3);
///   bottom BG3 ranking_table02 (0), BG2 titles (1), BG0 names (2), BG1 ranking_list (3), row sprites as OBJ (DrawPrio 0x9C /
///   0x9D → priority 2, in front of the names).
/// - Window 0 of each screen shows the list, outside it only the table and OBJ are drawn (0xD / 0x12, 0x17 / 0x18). It is empty
///   at first and opens as the list moves: x 0xD..0xF3, top y 0x20..scroll + 0x20 (at most 0xC0), bottom y 0..scroll − 0xA0 (at
///   most 0xA0).
/// - The two list groups (0x0215369C) stand at y 0x21 + scroll and −0x9F + scroll, 0x280 pixels around; their update 0x02154B78
///   runs for the top one first (task priorities 0x82, 0x83). A row appears when it has come in from above on the top screen
///   (0x021550E4), and on the bottom one once it did on the top one.
/// - The group title 0x851001 + group at (0x80, 0) is an OBJ and hidden inside the window.
/// </summary>
public sealed class JArenaRankResultsJob : IJArenaJob
{
    private const int Rows = 20, RowHeight = 0x20, ListHeight = Rows * RowHeight;
    private const int TopOrigin = 0x21, BottomOrigin = -0x9F, WindowLeft = 0xD, WindowRight = 0xF3;

    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly TileBackground _tableTop, _tableBottom, _list;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _topArt, _bottomArt;
    private readonly PaletteAnimation[] _pulses;
    private readonly ArenaRankingData _data;
    private readonly JArenaPageButton _button;
    private readonly TextCanvas[] _names = new TextCanvas[Rows], _titles = new TextCanvas[Rows];
    private readonly DsSurface _inside = new();
    private bool _fadingIn = true;
    private int _phase, _ticks, _scroll, _returnStart, _topY, _bottomY, _topEdge = 0x20, _bottomEdge;
    private uint _shown;                                                      // +0x574
    private int _nextRow = Rows - 1;                                          // +0x58A

    public int Group { get; }
    public ArenaTournamentResult.RoundResult Result { get; }
    /// <summary>+0x580: the highlighted row.</summary>
    public int PlayerRow { get; }
    /// <summary>+0x56C.</summary>
    public int Scroll => _scroll;
    public bool Ready => _button.Ready;
    /// <summary>State 6 of 0x02154B78.</summary>
    public bool ScrollComplete => _phase == 6;
    /// <summary>The lower edges of the two windows.</summary>
    public (int Top, int Bottom) WindowEdges => (_topEdge, _bottomEdge);

    public JArenaRankResultsJob(JArenaScene host)
    {
        _host = host;
        _game = host.Game;
        Group = host.TournamentGroup;
        Result = host.TournamentResult ??= ArenaTournamentResult.Apply(_game, Group);   // before the rows are sorted, 0x02152EF4
        _data = new ArenaRankingData(_game.Globals);
        PlayerRow = _data.PlayerRow(Group);
        var r = new ResourceManager(_game.Platform.Assets);
        foreach (string path in new[] { "JArena/JArena.aar", "JArena/ranking_obj_3d.aar", "JArena/ranking_obj_2d.aar",
                     "JArena/ranking_list_obj_3d.aar", "JArena/ranking_list_obj_2d.aar", "Common/button.aar" })
            r.Mount(path);
        _tableTop = VsSceneArt.Background(r, "JArena/ranking_table01");
        _tableBottom = VsSceneArt.Background(r, "JArena/ranking_table02");
        _list = VsSceneArt.Background(r, "JArena/ranking_list");
        _topArt = VsSceneArt.Bank(r, 0x850000);
        _bottomArt = VsSceneArt.Bank(r, 0x851000);
        _button = new JArenaPageButton(_game, r);
        var small = AlftFont.Load(_game.Platform.Assets, "font/DSFont.aft");
        byte[] popular = r.Read("bin/pname.bin");
        for (int row = 0; row < Rows; row++)
        {
            var record = _data.Personal(Group, _data.Entries(Group)[row].Participant);
            _names[row] = new TextCanvas(small, 0x100, 0x10);
            _names[row].PrintWide(record[..0x14]);
            _titles[row] = new TextCanvas(host.Font, 0x100, 0x10);
            _titles[row].Print(Title(popular, record[0x34]));
        }
        // CommonPaletteAnime_Create(texture, 0x21, 0xE, 5, 0x80) on the highlight 0xB of each bank
        _pulses = [Pulse(_topArt.Bank, 0x21, 0x79F), Pulse(_bottomArt.Bank, 0x21, 0x79F)];
        _game.PlayMusic(Result.OutcomeEnded() ? 0x36 : 0x35, 0);
        _game.Fade.Start(FadeKind.FromBlack, 1);
    }

    internal static PaletteAnimation Pulse(DstxBank bank, int first, ushort to) =>
        new(bank.Texture, first, 0xE, 5) { P16 = to, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };

    /// <summary>Text <paramref name="id"/> of bin/pname.bin (PopularNameData).</summary>
    internal static byte[] Title(byte[] names, int id)
    {
        int n = BinaryPrimitives.ReadInt32LittleEndian(names);
        if (id < 0 || id >= n) return [];
        int o = 4 + id * 4;
        return VsSceneArt.CString(names, o + BinaryPrimitives.ReadInt32LittleEndian(names.AsSpan(o)));
    }

    private bool Returns => PlayerRow is < 0 or > 7;

    private void Next(int phase) { _ticks = 0; _phase = phase; }

    /// <summary>0x02154B78 for the top list (id 1), which moves the scroll.</summary>
    private void TopStep()
    {
        switch (_phase)
        {
            case 1:
                _scroll += 6;
                _topEdge = Math.Min(_scroll + 0x20, 0xC0);
                break;
            case 2:
                _scroll += (_ticks / 0x14) switch { 0 => 4, 1 or 2 => 2, 3 or 4 => 1, _ => _ticks & 1 };
                break;
            case 3:
                if ((_ticks & 1) == 0) _scroll++;
                break;
            case 4:
                _ticks++;
                CheckPhase();
                return;                                                       // no position in state 4
            case 5 when Returns:
                _scroll = _returnStart - _ticks * Math.Min(PlayerRow - 5, 10) * 0x20 / 0x5A;
                break;
            case 5:
                _phase = 6;
                return;
            default:
                return;
        }
        _topY = _scroll;
        if (_phase != 5) CheckPhase();
    }

    /// <summary>0x02154B78 for the bottom list (id 0), which counts the frames. It keeps its place while state 4 waits, so it stops
    /// one step (2 pixels) short of the top one until the way back.</summary>
    private void BottomStep()
    {
        switch (_phase)
        {
            case 1:
                _ticks++;
                _bottomEdge = Math.Clamp(_scroll - 0xA0, 0, 0xA0);
                break;
            case 2 or 3:
                _ticks++;
                break;
            case 4:
                CheckPhase();
                return;
            case 5 when Returns:
                if (_ticks == 0) _returnStart = _scroll;
                if (++_ticks > 0x5A) _phase = 6;
                _bottomY = _scroll;
                return;
            case 5:
                _phase = 6;
                return;
            default:
                return;
        }
        _bottomY = _scroll;
        CheckPhase();
    }

    private void CheckPhase()
    {
        switch (_phase)
        {
            case 1 when _ticks > 0x50: Next(2); break;
            case 2 when _ticks > 0x50 || _scroll > 0x27F: Next(_scroll < 0x280 ? 3 : 4); break;
            case 3 when _scroll > 0x27F: Next(4); break;
            case 4 when _ticks > 0x27: Next(5); break;
        }
    }

    /// <summary>0x021550E4: the rows are shown one by one, the last place first, when they stand above the top list.</summary>
    private void ShowRows()
    {
        for (int row = 0; row < Rows; row++)
            if (row == _nextRow && (_shown & 1u << row) == 0 && Wrap(row * RowHeight + _topY) < 0)
            {
                _shown |= 1u << row;
                if (_nextRow != 0) _nextRow--;
            }
    }

    private static int Wrap(int y)
    {
        while (y > 0x25F) y -= ListHeight;
        while (y < -0x1F) y += ListHeight;
        return y;
    }

    public void Update()
    {
        if (_button.Leaving && _game.Fade.Step())
        {
            AlWidgetState.InputLockAll = false;                               // FUN_021B65CC
            _host.EndJob(0xD, 0xE, -1);
            return;
        }
        _button.Handle(_game.Platform.Input);
        TopStep();
        BottomStep();
        ShowRows();
        foreach (var pulse in _pulses) pulse.Update();
        _button.Update();
        if (_fadingIn && _game.Fade.Step())                                   // 0x021527C0, after the lists (task priority 0x85)
        {
            _fadingIn = false;
            _button.Enabled = true;
            _phase = 1;                                                       // +0x58B
        }
        Draw();
    }

    private void Draw()
    {
        var p = _game.Platform;
        var top = p.TopScreen;
        top.Clear(TileBackground.Black);
        _tableTop.DrawOver(top);
        VsSceneArt.Draw(_bottomArt, 0x851001 + Group, 0x80, 0, top);          // table 0x0215D500
        _inside.Clear(TileBackground.Black);
        _list.DrawWrappedAt(_inside, 9, TopOrigin + _topY, 0, IScreen.Height);
        DrawTexts(_inside, _names, 0x2C, 0x10, TopOrigin, _topY);
        DrawRowSprites(_inside, _topArt, 0x850000, TopOrigin, _topY);
        DrawTexts(_inside, _titles, 0x2B, 3, TopOrigin, _topY);
        CopyWindow(top, _inside, WindowLeft, 0x20, WindowRight, _topEdge);

        var bottom = p.BottomScreen;
        bottom.Clear(TileBackground.Black);
        DrawRowSprites(bottom, _bottomArt, 0x851000, BottomOrigin, _bottomY);
        _tableBottom.DrawOver(bottom);
        _inside.Clear(TileBackground.Black);
        _list.DrawWrappedAt(_inside, 9, BottomOrigin + _bottomY, 0, IScreen.Height);
        DrawTexts(_inside, _names, 0x2C, 0x10, BottomOrigin, _bottomY);
        DrawRowSprites(_inside, _bottomArt, 0x851000, BottomOrigin, _bottomY);
        DrawTexts(_inside, _titles, 0x2C, 3, BottomOrigin, _bottomY);
        CopyWindow(bottom, _inside, WindowLeft, 0, WindowRight, _bottomEdge);
        _button.Draw(bottom);
    }

    /// <summary>Copies the window (left, top)..(right, bottom) of <paramref name="source"/>.</summary>
    internal static void CopyWindow(IScreen target, DsSurface source, int left, int top, int right, int bottom) =>
        Gfx.MergeRect(target, source, left, top, right, bottom, MergeMode.Copy);

    /// <summary>The screen y of a row; null when it is not on the screen or not shown yet.</summary>
    private int? RowY(int row, int origin, int scroll)
    {
        if ((_shown & 1u << row) == 0) return null;
        int y = origin == TopOrigin ? Wrap(row * RowHeight + scroll) + origin : Wrap(row * RowHeight + scroll + origin);
        return y > -RowHeight && y < IScreen.Height ? y : null;
    }

    private void DrawTexts(IScreen screen, TextCanvas[] texts, int x, int dy, int origin, int scroll)
    {
        for (int row = 0; row < Rows; row++)
            if (RowY(row, origin, scroll) is int y) texts[row].Draw(screen, x, y + dy);
    }

    private void DrawRowSprites(IScreen screen, (DstxBank, AlmtMotionSet) art, int bank, int origin, int scroll)
    {
        if (RowY(PlayerRow, origin, scroll) is int playerY)                   // DrawPrio 0x9D, the others 0x9C
            VsSceneArt.Draw(art, bank + 0xB, 0x81, playerY + 0x10, screen);
        for (int row = 0; row < Rows; row++)
        {
            if (RowY(row, origin, scroll) is not int y) continue;
            var entry = _data.Entries(Group)[row];
            int rank = entry.Rank + 1;
            if (rank <= 3) VsSceneArt.Draw(art, bank + 0x18 + entry.Rank, 3 + 0x1B, y + 0x11, screen);
            else if (rank < 10) VsSceneArt.Draw(art, bank + 0x1B + rank, 3 + 0x1D, y + 0x10, screen);
            else
            {
                VsSceneArt.Draw(art, bank + 0x1B + rank / 10, 3 + 0x18, y + 0x10, screen);
                VsSceneArt.Draw(art, bank + 0x1B + rank % 10, 3 + 0x20, y + 0x10, screen);
            }
            string digits = entry.Score.ToString();
            int x = 0xC2 + digits.Length switch { 3 => 0x16, 2 => 0x1A, _ => 0x1E };
            foreach (char c in digits) { VsSceneArt.Draw(art, bank + 0x2D + c - '0', x, y - 4 + 0x11, screen); x += 8; }
            VsSceneArt.Draw(art, bank + 0x26 + _data.Personal(Group, entry.Participant)[0x36], 0xAF + 0x12, y + 0x10, screen);   // table 0x0215D518
            if (_data.Flag(Group, entry.Participant)) VsSceneArt.Draw(art, bank + 0x25, 0x9C + 8, y + 0x10 + 8, screen);
        }
    }
}

internal static class ArenaResultExtensions
{
    public static bool OutcomeEnded(this ArenaTournamentResult.RoundResult result) =>
        result.Status is ArenaTournamentResult.Outcome.Champion or ArenaTournamentResult.Outcome.Eliminated;
}
