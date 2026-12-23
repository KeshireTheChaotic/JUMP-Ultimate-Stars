namespace Jus.Game.Engine;

/// <summary>
/// The cursor and the scroll position of the engine's lists: the text list (ov12 class 0x021D149C, func_0x021ACB3C) and the
/// widget list (func_0x021AE114), which work alike.
/// <list type="bullet">
/// <item>Set cursor, vfunc 0x198 (FUN_021ACD04 / FUN_021AE228): scrolls until the row is <see cref="Margin"/> (+0x13C) rows inside
/// the view, then reports it.</item>
/// <item>Set first row, vfunc 0x1A0 (FUN_021AD7C8 / 0x021AEBD4): the cursor is kept inside the view by the margin.</item>
/// <item>Page, vfunc 0x1A4 (FUN_021ADB60 / FUN_021AEDA4): view and cursor move by a page less <see cref="Overlap"/> (+0x144).</item>
/// <item>Pad, FUN_021AD1A4 / FUN_021AE8DC, and the scroll bar's messages, vfunc_31 0x021AC85C. Both report to
/// <see cref="KeySound"/> (FUN_021B7714) when something is done.</item>
/// </list>
/// </summary>
public sealed class ListCursor(int shown)
{
    /// <summary>+0x138, the row with the cursor; -1 before the first <see cref="SetRow"/>.</summary>
    public int Row { get; private set; } = -1;
    /// <summary>The first row in the view.</summary>
    public int Top { get; private set; }
    /// <summary>+0x148 and +0x180.</summary>
    public int Count { get; set; }
    public int Shown => shown;
    public int Margin { get; init; } = 1;
    public int Overlap { get; init; }
    /// <summary>+0x140: up and down go round, and so do the arrows of the scroll bar.</summary>
    public bool Wrap { get; init; } = true;

    /// <summary>+0x14C and the row's focus handler: the cursor is on another row.</summary>
    public Action? Moved { get; set; }
    /// <summary>FUN_021B7714.</summary>
    public Action? KeySound { get; set; }

    public void SetRow(int row)
    {
        if (row == Row) return;
        Row = row;
        while (row + Margin >= Top + shown && Top < Count - shown) Top++;
        while (row - Margin < Top && Top > 0) Top--;
        Moved?.Invoke();
    }

    public void SetTop(int top)
    {
        if (top == Top) return;
        Top = top;
        if (Row < 0) return;
        if (Row < top + Margin) SetRow(top + Margin);
        else if (top - Margin + shown - 1 < Row) SetRow(top - Margin + shown - 1);
    }

    /// <summary>What a scene does after it has filled the list: vfunc 0x1A0(row, 0), then vfunc 0x198(row).</summary>
    public void Start(int row)
    {
        SetTop(ScrollBar.Target(row, Count, shown, wrap: false));
        SetRow(row);
    }

    public bool Page(int dir)
    {
        int last = Count - 1, step = shown - Overlap;
        int row = dir < 1 ? Row - step : Row + step, top = dir < 1 ? Top - step : Top + step;
        if (row < 0) (row, top) = Wrap && Row == 0 ? (last, Count - shown) : (0, 0);
        else if (Count < row) (row, top) = Wrap && Row == last ? (0, 0) : (last, Count - shown);
        row = Math.Max(0, Math.Min(row, last));
        top = Math.Max(0, Math.Min(top, Count - shown));
        if (row == Row) return false;
        SetTop(top);
        SetRow(row);
        return true;
    }

    /// <summary>The pad bits on trigger | repeat. <paramref name="paging"/>: +0x141.</summary>
    public void Keys(uint keys, bool paging = true)
    {
        if (Count == 0) return;
        if ((keys & (uint)PadButtons.Down) != 0 && (Row < Count - 1 || Wrap)) { KeySound?.Invoke(); SetRow(Row < Count - 1 ? Row + 1 : 0); }
        if ((keys & (uint)PadButtons.Up) != 0 && (Row > 0 || Wrap)) { KeySound?.Invoke(); SetRow(Row > 0 ? Row - 1 : Count - 1); }
        if (!paging) return;
        if ((keys & (uint)PadButtons.Right) != 0 && Page(1)) KeySound?.Invoke();
        if ((keys & (uint)PadButtons.Left) != 0 && Page(-1)) KeySound?.Invoke();
    }

    /// <summary>What the scroll bar asks for.</summary>
    public void Scrolled(ScrollCommand command, int value)
    {
        switch (command)
        {
            case ScrollCommand.Row:
                KeySound?.Invoke();
                SetTop(ScrollBar.Target(Top + value, Count, shown, Wrap));
                break;
            case ScrollCommand.Page:
                KeySound?.Invoke();
                Page(value);
                break;
            case ScrollCommand.To when value != Top:
                KeySound?.Invoke();
                SetTop(ScrollBar.Target(value, Count, shown, wrap: false));
                break;
        }
    }
}
