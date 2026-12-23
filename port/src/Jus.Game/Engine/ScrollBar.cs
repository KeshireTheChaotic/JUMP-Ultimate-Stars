namespace Jus.Game.Engine;

/// <summary>What a touch on a <see cref="ScrollBar"/> asks its list for (FUN_021B67F0, FUN_021B9084).</summary>
public enum ScrollCommand
{
    None,
    /// <summary>Message 0x80011004: scroll by <c>Value</c> rows, wrapping when the list wraps (+0x140).</summary>
    Row,
    /// <summary>Message 0x80011006: one page (list vfunc 0x1A4).</summary>
    Page,
    /// <summary>Message 0x80011002: the first shown row becomes <c>Value</c>.</summary>
    To,
}

/// <summary>
/// The engine's scroll bar: ov12 classes "SB" (ALWidget 0x021AF358, base 0x021B8D98) and "ST", its thumb (0x021AF494, base
/// 0x021B9618). A list clones it from its skin (FUN_021B6110; Clone 0x021AF414 keeps the width +0x94 and end margin +0x9C), gives
/// it the list's height as length +0x98, and the scene's create callback then moves it (a widget list is as wide as its rows plus
/// the bar, 0x021AE748, so the bar stands to the right of the rows), adds the arrows and the thumb.
/// <list type="bullet">
/// <item>Values: the list writes them after every scroll or count change (vfunc 0x178: 0x021AD944 / 0x021AEAE8): first shown row
/// (0x021B8FF8), count − 1 (0x021B9010), shown rows (0x021B9028). With +0x143 set (vfunc 0x1A8(1), FUN_021AF058) it hides the
/// bar while all rows fit.</item>
/// <item>Placement FUN_021B8F70, only when one of the values changed: thumb y = margin + (length − 2·margin − thumb) · row /
/// (count − shown), whole pixels.</item>
/// <item>Touch FUN_021B67F0: the thumb is dragged while the stylus stays on it (thumb start + stylus − stylus start); the bar
/// itself reacts on trigger | repeat (FUN_021B6F68): within the margins one row, above or below the thumb one page. The thumb
/// and the bar lie in front of their list: equal draw priorities (jus_Class_02095a08's default), and the deeper widget
/// wins.</item>
/// <item>Drag FUN_021B9084: the thumb follows, clamped to the track; the row is position · (count − shown) / track, rounded.</item>
/// </list>
/// </summary>
/// <param name="length">+0x98.</param>
/// <param name="margin">+0x9C: the arrows' taps reach this far.</param>
/// <param name="thumbLength">The thumb's +0x98; 0 = a bar without a thumb (+0xB0 = 0), of which only the arrows work.</param>
public sealed class ScrollBar(int length, int margin, int thumbLength)
{
    private readonly PadRepeat _repeat = new(1);
    private int _row, _count, _shown;                    // +0xA0, +0xA4 + 1, +0xA8
    private int _thumb;                                  // the thumb node's y, 20.12; 0 until rows have to be scrolled
    private int _frame, _dragFrame = -2;                 // DAT_02093C24, thumb +0xA0
    private int _dragStylus, _dragThumb;                 // thumb +0xA4, +0xA8

    /// <summary>The bar's node on the screen.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>The collision boxes of the bar and the thumb, relative to their nodes.</summary>
    public required (int Left, int Top, int Right, int Bottom) Box { get; init; }
    public (int Left, int Top, int Right, int Bottom) ThumbBox { get; init; }

    /// <summary>List +0x143: hidden while all rows fit.</summary>
    public bool AutoHide { get; init; } = true;

    public int Length => length;
    public bool Visible => !AutoHide || _shown < _count;
    /// <summary>The thumb node's y in the bar, whole pixels.</summary>
    public int Thumb => _thumb >> 12;
    /// <summary>The thumb node on the screen.</summary>
    public int ThumbY => Y + Thumb;
    private int Track => length - 2 * margin - thumbLength;

    /// <summary>The list's vfunc 0x178.</summary>
    public void Place(int row, int count, int shown)
    {
        if (row == _row && count == _count && shown == _shown) return;
        (_row, _count, _shown) = (row, count, shown);
        if (shown == 0 || count - 1 == 0 || count - shown <= 0) return;                 // FUN_021B8F70
        _thumb = margin + (int)((uint)(Track * row) / (uint)(count - shown)) << 12;     // FUN_0200D338
    }

    /// <summary>One frame of the stylus. <c>Hit</c>: the bar or its thumb took the touch, so the rows below do not get it.</summary>
    public (bool Hit, ScrollCommand Command, int Value) Touch(InputState input, bool locked)
    {
        _frame++;
        bool repeat = _repeat.Update(input.Touching ? 1u : 0u) != 0 || input.TouchTrigger;
        if (!Visible || !input.Touching) return default;
        int x = input.TouchX - X, y = input.TouchY - Y;
        if (thumbLength != 0 && Inside(ThumbBox, x, y - (_thumb >> 12)))
        {
            if (locked) return (true, ScrollCommand.None, 0);
            (bool, ScrollCommand, int) result = (true, ScrollCommand.None, 0);
            if (_dragFrame + 1 == _frame) result = (true, ScrollCommand.To, Drag(_dragThumb + (input.TouchY << 12) - _dragStylus));
            else (_dragStylus, _dragThumb) = (input.TouchY << 12, _thumb - (margin << 12));   // FUN_021B9040
            _dragFrame = _frame;
            return result;
        }
        if (!Inside(Box, x, y)) return default;
        if (locked || !repeat) return (true, ScrollCommand.None, 0);
        int thumb = _thumb >> 12;
        return y <= margin ? (true, ScrollCommand.Row, -1)
            : y >= length - margin ? (true, ScrollCommand.Row, 1)
            : thumbLength == 0 ? (true, ScrollCommand.None, 0)
            : y < thumb ? (true, ScrollCommand.Page, -1)
            : y >= thumb + thumbLength ? (true, ScrollCommand.Page, 1)
            : (true, ScrollCommand.None, 0);
    }

    private static bool Inside((int Left, int Top, int Right, int Bottom) b, int x, int y)
        => x >= b.Left && x < b.Right && y >= b.Top && y < b.Bottom;                    // ALCollisionImp::vfunc_22 0x021B1398

    /// <summary>FUN_021B9084 with a 20.12 position; returns the list's new first row.</summary>
    private int Drag(int position)
    {
        position = Math.Clamp(position, 0, Track << 12);
        _thumb = position + (margin << 12);
        if (_count <= _shown) return 0;                                                 // the list clamps to 0
        int row = (int)((uint)(position * (_count - _shown)) / (uint)Track);            // FUN_0200D338
        return (row + 0x7FF) / 0x1000;
    }

    /// <summary>The row a list scrolls to (vfunc 0x1A0: FUN_021AD7C8 / 0x021AEBD4).</summary>
    public static int Target(int row, int count, int shown, bool wrap)
    {
        if (count < shown) return 0;
        int max = count - shown;
        if (!wrap) return Math.Clamp(row, 0, max);
        return row < 0 ? row + max + 1 : row > max ? row - max - 1 : row;
    }
}

/// <summary>A <see cref="ScrollBar"/> in a widget tree: its node, the arrows and the thumb with their pictures.</summary>
public sealed class ScrollBarWidget : Widget
{
    private readonly Widget _thumb;

    /// <param name="thumb">The thumb's picture, placed relative to the thumb's node.</param>
    public ScrollBarWidget(ScrollBar bar, Widget thumb, params ReadOnlySpan<Widget> arrows)
    {
        Bar = bar;
        foreach (var a in arrows) Add(a);
        _thumb = Add(new Widget());
        _thumb.Add(thumb);
        Refresh();
    }

    public ScrollBar Bar { get; }

    public (bool Hit, ScrollCommand Command, int Value) Touch(InputState input, bool locked)
    {
        var (x, y) = WorldPosition;
        (Bar.X, Bar.Y) = (x >> 12, y >> 12);
        var result = Bar.Touch(input, locked || !WorldVisible);
        Refresh();
        return result;
    }

    public void Place(int row, int count, int shown)
    {
        Bar.Place(row, count, shown);
        Refresh();
    }

    private void Refresh()
    {
        Visible = Bar.Visible;
        _thumb.SetPixelPosition(0, Bar.Thumb);
    }
}
