using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes;

/// <summary>CommonWindow's text BG (ov12 CommonWindow_Create 0x021BA49C). The ROM builds the
/// map at runtime from win_c00.dig; win_c00.atm is the cleared map underneath.</summary>
internal sealed class CommonWindowArt
{
    private readonly TileBackground _frame;
    private readonly AlftFont _font;
    private readonly int[]? _tiles;
    private readonly PaletteAnimation[] _glows;
    private TextCanvas[] _lines = [];
    private int _kind, _columns, _rows, _textY, _promptFrame;
    private int _focused = -1;

    public int Left { get; private set; }
    public int Top { get; private set; }

    public CommonWindowArt(JusGame game, AlftFont font)
    {
        var assets = game.Platform.Assets;
        var image = DsigImage.Load(assets, "common/win_c00.dig");
        _frame = new TileBackground(image, AltmMap.Load(assets, "common/win_c00.atm"));
        _font = font;
        _tiles = game.Tables?.CommonWindowTiles;
        if (_tiles is null)
            game.Platform.Log("CommonWindow header and prompt tiles missing from JUS tables (re-run jus extract)");

        // 0x021BA49C creates the three range animations, then 0x021BBFF8 sets the two endpoints.
        _glows = [Glow(0xF3), Glow(0xF5), Glow(0xF1)];
        PaletteAnimation Glow(int start) => new(image, start, 2, 5)
        {
            P16 = 0x870, P18 = 0x8DF, P1A = 0x1E, Flags1C = 3
        };
    }

    /// <summary>Layout and text parented to the frame in FUN_021BAD90.</summary>
    public void Build(int kind, int width, int lineCount, Func<int, byte[]> lineText, int focus)
    {
        _kind = kind;
        bool buttons = kind is 1 or 2;
        bool header = kind is 3 or 4 or >= 6 and <= 9;
        int w = (Math.Max(width, buttons ? 0x12 : 8) * 0xC + 0x17) & ~7;
        int h = lineCount * 0x10 + 0x10 + (buttons ? 0x18 : 0) + (header ? 8 : 0);
        Left = 0x80 - w / 2;
        Top = 0x60 - h / 2;
        _columns = Math.Max(4, w >> 3);
        _rows = Math.Max(4, h >> 3);
        _textY = header ? 0x10 : 8;
        _promptFrame = 0;
        _lines = new TextCanvas[lineCount];
        for (int i = 0; i < lineCount; i++)
        {
            byte[] line = lineText(i);
            _lines[i] = new TextCanvas(_font, (line.Length >> 1) * 0xC, 0x10, tiles: true);
            _lines[i].Print(line);
        }

        Array.Clear(_frame.Map.Entries);
        if (header) DrawHeader(kind is >= 7 and <= 9);
        else DrawEdge(0, false);
        DrawEdge(_rows - 1, true);
        for (int y = header ? 2 : 1; y < _rows - 1; y++)
        {
            SetSides(y, 3);
            for (int x = 1; x < _columns - 1; x++) SetTile(x, y, 6);
        }
        if (header)
        {
            SetSides(1, 8);
            SetTile(1, 1, 9);
            SetTile(_columns - 2, 1, 9, flipX: true);
            SetSides(2, 10);
        }
        else SetSides(1, 2);
        SetSides(_rows - 2, 2, flipY: true);

        if (buttons)
        {
            DrawButtons();
            Focus(focus);
        }
        else if (kind is not (5 or 6)) NextContinuePrompt();
    }

    /// <summary>FUN_021BC1A4 and the common lower edge of FUN_021BC4C4.</summary>
    private void DrawEdge(int y, bool flipY)
    {
        SetSides(y, 1, flipY);
        SetTile(1, y, 4, flipY: flipY);
        for (int x = 2; x < _columns - 2; x++) SetTile(x, y, 5, flipY: flipY);
        SetTile(_columns - 2, y, 4, flipX: true, flipY: flipY);
    }

    /// <summary>FUN_021BC4C4: an 8×2 tile caption in the top edge.</summary>
    private void DrawHeader(bool reward)
    {
        int start = _columns / 2 - 4;
        int captionTile = _tiles?[reward ? 1 : 0] ?? 0;
        SetSides(0, 7);
        SetTile(1, 0, 0xC);
        for (int x = 2; x < _columns - 2; x++)
        {
            int offset = x - start;
            bool caption = captionTile != 0 && offset is >= 0 and < 8;
            SetTile(x, 0, caption ? captionTile + offset : 0xD);
            SetTile(x, 1, caption ? captionTile + offset + 8 : 0xE);
        }
        SetTile(_columns - 2, 0, 0xC, flipX: true);
    }

    /// <summary>FUN_021BCC28: labels are written into the BG3 tile map, independently of the key widgets.</summary>
    private void DrawButtons()
    {
        int first = _columns / 2 - (_kind == 1 ? 9 : 13);
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 8; x++)
            {
                int tile = (y + 1) * 0x20 + x;
                SetTile(first + x, _rows - 4 + y, tile);
                SetTile(first + (_kind == 1 ? 10 : 9) + x, _rows - 4 + y, tile + 8);
                if (_kind == 2) SetTile(first + 18 + x, _rows - 4 + y, 0x80 + y * 8 + x);
            }
    }

    /// <summary>FUN_021BCAD4: alternate between the two continuation prompts every 32 calls.</summary>
    public void NextContinuePrompt()
    {
        if (_tiles is null) return;
        int tile = _tiles[2 + ((_promptFrame++ >> 5) & 1)];
        int count = tile == 0x50 ? 9 : 5;
        for (int x = 0; x < count; x++)
        {
            SetTile(_columns - 10 + x, _rows, tile + x);
            SetTile(_columns - 10 + x, _rows + 1, tile + 0x20 + x);
        }
    }

    /// <summary>FUN_021BCBB0: a four-cell indicator advanced by FUN_021BB9BC while a kind-5/6 window waits.</summary>
    public void NextWaitIndicator()
    {
        if (_tiles is not null)
            SetTile(_columns - 3, _rows, _tiles[4 + ((_promptFrame++ >> 1) & 3)]);
    }

    /// <summary>FUN_021BC06C resumes the focused animation and writes zero into the other two ranges.</summary>
    public void Focus(int index)
    {
        _focused = index;
        for (int i = 0; i < _glows.Length; i++)
            if (i != index)
                _frame.Image.Palette555.AsSpan(_glows[i].Start, _glows[i].Count).Clear();
        _frame.Image.Refresh();
    }

    public void UpdateGlow()
    {
        if (_kind is 1 or 2 && _focused >= 0) _glows[_focused].Update();
    }

    public void Draw(IScreen screen, int slide)
    {
        int x = Left + slide;
        _frame.DrawAt(screen, x, Top);
        for (int i = 0; i < _lines.Length; i++) _lines[i].Draw(screen, x + 8, Top + _textY + i * 16);
    }

    private void SetSides(int y, int tile, bool flipY = false)
    {
        SetTile(0, y, tile, flipY: flipY);
        SetTile(_columns - 1, y, tile, flipX: true, flipY: flipY);
    }

    private void SetTile(int x, int y, int tile, bool flipX = false, bool flipY = false)
    {
        var map = _frame.Map;
        if ((uint)x >= map.Width || (uint)y >= map.Height) return;
        map.Entries[y * map.Width + x] = (ushort)(0xF000 | (flipY ? 0x800 : 0) | (flipX ? 0x400 : 0) | tile);
    }
}
