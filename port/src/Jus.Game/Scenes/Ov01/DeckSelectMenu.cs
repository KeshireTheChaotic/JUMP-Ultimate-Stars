using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// The action pop-up of deck select's list (ov01, DeckSelect.cpp): the arrow +0x4C / +0x50 (0x881000 at x 0xAB, table 0x0216C4F0
/// entries 7 / 8), the panel +0x54 / +0x58 (a child of the group +0x68 / +0x6C, whose x is 0x100: 0x0215754C) and one item widget
/// of 0x13 lines per action (0x0215B438: touch box −0x54, 0, 0, 0x13; the texts are part of the panel).
/// <list type="bullet">
/// <item>Mode 7, a deck: 0x0215B598 places the shown items from y 6 on, the group's height (+0xCE) is 6 + 0x13·n + 7 and the panel
/// stands at half of it: motion 0x881002, 0x881003 without "copy" at 50 decks, 0x881004 without "swap" below two. The "new" row:
/// 0x0215B31C, items at 7 + 0x13·i, height 0x34, panel 0x881001 at 0x1A. Received decks: 0x0215CE50, the same with 0x881008.</item>
/// <item>Opening (0x0215B8BC, 0x0215CEB4): the arrow stands at the row's middle, line = 0x39 + 0x18·(row in the view); 0x0215B874
/// centres the group on it, inside 0 … 0xC0 − height.</item>
/// <item>The focused item carries the skin 0x02158F18: 0x880005 at (−0x2C, 0xA), DrawPrio 0x62 before the arrow's 0x63 and the
/// panel's 0x64. The items are linked in a ring (0x0215B740).</item>
/// <item>The darkening 0x0215AAA0 (kind 0x12, layers 0x3E) leaves out window 0 of the sub engine, which 0x0215A924 shapes line by
/// line: 37 VCount callbacks (0x0215A8DC) write WIN0H, 11 for the round top, 11 for the bottom and 15 for the arrow.
/// melonDS 1.1 only runs the first of them (its match flag stays set from one line to the next, so no second interrupt comes) and
/// shows a straight strip instead; the table fits the panel's outline line by line when each entry counts from its own line.</item>
/// </list>
/// </summary>
public sealed class DeckSelectMenu
{
    private const int GroupX = 0x100, ArrowX = 0xAB, ItemHeight = 0x13;

    /// <summary>0x0216DE54 (static initializer 0x0216A460): the corner's left and right ends, from the outside in.</summary>
    private static readonly (byte Left, byte Right)[] Corner =
    [
        (0xB5, 0xF3), (0xB3, 0xF5), (0xB1, 0xF7), (0xB0, 0xF8), (0xAF, 0xF9), (0xAE, 0xFA), (0xAD, 0xFB), (0xAD, 0xFB), (0xAC, 0xFC),
        (0xAC, 0xFC), (0xAB, 0xFD),
    ];
    /// <summary>0x0216DEAC: the left ends beside the arrow; the right end is 0xFD.</summary>
    private static readonly byte[] Arrow = [0xAB, 0xAB, 0xA9, 0xA7, 0xA5, 0xA3, 0xA1, 0x9F, 0xA0, 0xA2, 0xA4, 0xA6, 0xA8, 0xAA, 0xAB];

    private int[] _items = [];
    private int _height, _itemY, _panelY, _panelMotion;

    /// <summary>The arrow and the group are shown ("Disp" 1).</summary>
    public bool Shown { get; private set; }
    public int Focus { get; private set; }
    public int Top { get; private set; }
    /// <summary>The arrow's y.</summary>
    public int Line { get; private set; }
    public int Height => _height;
    /// <summary>The action under the focus.</summary>
    public int Action => _items[Focus];
    public int Count => _items.Length;

    /// <summary>0x0215B8BC / 0x0215CEB4: the pop-up of the list's visible row <paramref name="row"/>, the first item focused.</summary>
    public void Open(int row, int[] items, int panelMotion)
    {
        _items = items;
        _panelMotion = panelMotion;
        bool deck = panelMotion is 0x881002 or 0x881003 or 0x881004;
        _itemY = deck ? 6 : 7;
        _height = deck ? 6 + ItemHeight * items.Length + 7 : 0x34;
        _panelY = deck ? _height / 2 : 0x1A;
        Line = row * 0x18 + 0x39;
        int y = Line - _height / 2;                                     // 0x0215B874
        if (y < 1) y = 0;
        if (0xC0 - _height <= y) y = 0xC0 - _height;
        Top = y;
        Focus = 0;
        Shown = true;
    }

    /// <summary>"Disp" 0 of the arrow and the group.</summary>
    public void Hide() => Shown = false;

    /// <summary>The links of 0x0215B740.</summary>
    public void Move(int step) => Focus = (Focus + step + _items.Length) % _items.Length;

    public void SetFocus(int item) => Focus = item;

    /// <summary>The item whose touch box holds the point, or −1.</summary>
    public int ItemAt(int x, int y)
    {
        int i = y - Top - _itemY;
        return x >= GroupX - 0x54 && x < GroupX && i >= 0 && i / ItemHeight < _items.Length ? i / ItemHeight : -1;
    }

    /// <summary>Window 0 per line (0x0215A924), as spans for <see cref="Gfx.Shade"/>.</summary>
    public uint[] Window()
    {
        var at = new (byte Left, byte Right)?[IScreen.Height];
        void Set(int y, (byte, byte) v) { if ((uint)y < (uint)IScreen.Height) at[y] = v; }
        int bottom = Top + _height;
        for (int i = 0; i < Corner.Length; i++) { Set(Top + i + 1, Corner[i]); Set(bottom - i, Corner[i]); }
        for (int i = 0; i < Arrow.Length; i++) Set(Line - 8 + i, (Arrow[i], 0xFD));
        var spans = new uint[IScreen.Height * 4];
        var now = Corner[0];                                            // the register keeps the last callback's value over the blank
        for (int y = 0; y < IScreen.Height; y++)
        {
            now = at[y] ?? now;
            if (y >= Top && y < bottom) spans[y * 4] = now.Left | (uint)now.Right << 16;
        }
        return spans;
    }

    internal void Draw((DstxBank, AlmtMotionSet) panel, (DstxBank, AlmtMotionSet) list, IScreen screen)
    {
        if (!Shown) return;
        VsSceneArt.Draw(panel, _panelMotion, GroupX, Top + _panelY, screen);
        VsSceneArt.Draw(panel, 0x881000, ArrowX, Line, screen);
        VsSceneArt.Draw(list, 0x880005, GroupX - 0x2C, Top + _itemY + ItemHeight * Focus + 0xA, screen);
    }
}
