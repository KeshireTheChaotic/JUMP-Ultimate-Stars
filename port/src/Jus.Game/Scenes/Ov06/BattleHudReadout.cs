using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

internal enum SupportState { Blocked, Ready, Active, Charging, Cooldown }
internal readonly record struct SupportMeter(SupportState State, int Progress);

// Presentation history only. Run with the window task, including rollback replays,
// never with Draw (one battle frame can draw many camera tiles).
internal struct DamageTrail
{
    private int _icon, _max, _previous, _hold;
    public int End { get; private set; }

    public void Step(int icon, int max, int hp)
    {
        hp = Math.Clamp(hp, 0, Math.Max(0, max));
        if (_max != max || _icon != icon || hp > _previous || hp == 0)
        {
            End = hp;
            _hold = 0;
        }
        else if (hp < _previous)
        {
            End = Math.Max(End, _previous);
            _hold = 24;
        }
        else if (_hold > 0) _hold--;
        else End = Math.Max(hp, End - Math.Max(1, max / 48));
        (_icon, _max, _previous) = (icon, max, hp);
    }
}

/// <summary>Project the original player widgets and clock independently into the visible screen.
/// Coordinates stay global until clipping to the centre or an adjacent stage strip.</summary>
internal readonly record struct HudPlacement(int X, int Y, int Width, int Height, int ClockX, int ClockY, int ClockW, int ClockH)
{
    internal const int ClockWidth = 34, ClockHeight = 24;
    public static HudPlacement Fit(BattleHudSettings settings, int corner, int extra, int width, int height, int rootY, int detail = 1)
    {
        bool multi = corner >= 0;
        int span = IScreen.Width + extra * 2;
        int margin = settings.Margin;
        int required = (multi ? 2 : 1) * width + ClockWidth;
        // Keep both player panels clear of the clock, including at 4:3.
        int scale = Math.Min(settings.Scale * detail, (span - 2 * margin) * 100 * detail / required);
        int Size(int n) => n * scale / 100;
        int w = Size(width), h = Size(height), clock = Size(ClockWidth);
        margin *= detail;
        extra *= detail;
        int right = IScreen.Width * detail + extra;
        int inset = margin + (h + margin) * rootY / 40;
        int x = multi && (corner & 1) != 0 ? right - margin - w : margin - extra;
        int y = corner >= 2 ? IScreen.Height * detail - h - inset : inset;
        int cx = multi ? (IScreen.Width * detail - clock) / 2 : right - margin - clock;
        return new(x, y, w, h, cx, margin + (Size(ClockHeight) + margin) * rootY / 40, clock, Size(ClockHeight));
    }
}

public sealed partial class BattleHudWindow
{
    private DamageTrail _damage;
    private DsSurface? _plate;
    private SupportStrip? _strip;
    private int _plateWidth, _plateHeight;
    private const int ClockRow = 48;

    internal bool PlayerWidget(Widget w) => w == _fixed[0] || w == _fixed[1] || w is BattleHudQuadWidget ||
        w is SpriteWidget sprite && _icons.Contains(sprite);
    internal bool InPlate(Widget w) => PlayerWidget(w) || w == _fixed[2] || w == _fixed[3] || w == _fixed[4];

    // Render once per frame. Neither resampling nor sliding changes any live widget.
    internal void PreparePlate(BattleHudSettings settings, int corner, SpriteWidget? tag, BattleDeckUiDisplay? local)
    {
        var plate = _plate ??= new();
        plate.Clear(0);
        bool supports = settings.Supports && local?.Deck.SupportCount > 0;
        _plateWidth = Math.Max(109, HpWidth + 27);
        _plateHeight = supports ? 46 : 32;
        int y = corner >= 2 && supports ? 14 : 0;
        var previous = (_root.X, _root.Y);
        try
        {
            foreach (var w in _stage.DrawOrder(0))
            {
                if (!InPlate(w)) continue;
                if (PlayerWidget(w)) _root.SetPixelPosition(0, y);
                else _root.SetPixelPosition(HudPlacement.ClockWidth - IScreen.Width, ClockRow);
                w.Draw(plate);
            }
        }
        finally { (_root.X, _root.Y) = previous; }
        if (tag is not null)
        {
            tag.SetPixelPosition(97, y + 22);
            tag.Draw(plate);
        }
        if (settings.DamageTrail && _fillPrev > 0)
        {
            // Same +0x13 bar origin and clamped denominator as FUN_021548BC.
            int end = Math.Min(_maxClamped, _damage.End) * _width / _maxClamped;
            int n = end - _fillPrev;
            if (n > 0)
            {
                int x = 0x13 + _fillPrev;
                Gfx.Fill(plate, x, y + 2, n, 6, 0xFFF66048);
                Gfx.Fill(plate, x, y + 2, n, 1, 0xFFFFB289);
            }
        }
        if (supports) (_strip ??= new SupportStrip(local!)).Draw(plate, y == 0 ? 33 : 0, corner is 1 or 3);
    }

    internal void DrawPlate(IScreen screen, BattleHudSettings settings, int corner, bool clock, int extra, int origin, int quadrant = -1)
    {
        if (_plate is null || RootY <= -40) return;
        int detail = quadrant < 0 ? 1 : 2;
        var pos = HudPlacement.Fit(settings, corner, extra, _plateWidth, _plateHeight, RootY, detail);
        if (_plateHeight == 46 && pos.Height < _plateHeight)
        {
            // A 3x5 shortcut cannot lose another row. Keep the strip at native
            // resolution and shrink only the portrait and bars on small displays.
            int portrait = pos.Height * 32 / 46;
            bool lower = corner >= 2;
            int y = lower ? pos.Y + pos.Height - portrait : pos.Y;
            Copy(pos.X, y, pos.Width, portrait, lower ? 14 : 0, _plateWidth, 32);
            int x = corner is 1 or 3 ? pos.X + pos.Width - 109 : pos.X;
            Copy(x, lower ? y - 14 : y + portrait + 1, 109, 13, lower ? 0 : 33, 109, 13);
        }
        else Copy(pos.X, pos.Y, pos.Width, pos.Height, 0, _plateWidth, _plateHeight);
        if (clock) Copy(pos.ClockX, pos.ClockY, pos.ClockW, pos.ClockH, ClockRow, HudPlacement.ClockWidth, HudPlacement.ClockHeight);

        void Copy(int x, int y, int w, int h, int row, int sw, int sh)
        {
            x -= origin * detail;
            if (quadrant >= 0)
            {
                x -= (quadrant & 1) * IScreen.Width;
                y -= (quadrant >> 1) * IScreen.Height;
            }
            if (x >= IScreen.Width || x + w <= 0 || y >= IScreen.Height || y + h <= 0) return;
            Span<short> u = stackalloc short[w], v = stackalloc short[h];
            // Only filter when reducing the source plate, where point samples
            // would discard strokes from the timer or the player's name.
            bool reduce = w < sw || h < sh;
            int unit = reduce ? 64 : 1;
            for (int i = 0; i < w; i++) u[i] = (short)((2 * i + 1) * sw * unit / (2 * w) - unit / 2);
            for (int i = 0; i < h; i++) v[i] = (short)(row * unit + (2 * i + 1) * sh * unit / (2 * h) - unit / 2);
            Gfx.Merge(screen, _plate, x, u, y, v, reduce ? MergeMode.LinearOver : MergeMode.Over);
        }
    }
}

/// <summary>Use a centre crop of each local support's bottom-screen art and its DS seal.
/// The native deck has no universal support duration. Only gauge and touch lockout have a fill.</summary>
internal sealed class SupportStrip
{
    private readonly BattleDeckUiDisplay _ui;
    private readonly BattleDeckKoma[] _supports;
    private readonly DsSurface? _art;
    private const uint Border = 0xFF100F19, Ready = 0xFF64F6AC, Active = 0xFFFFC347, Charging = 0xFF66CAFF;
    private readonly (short[] U, short[] V)[] _crops;

    public SupportStrip(BattleDeckUiDisplay ui)
    {
        _ui = ui;
        _supports = ui.Deck.Nodes.Where(k => k.Kind == 1).ToArray();
        _crops = new (short[], short[])[_supports.Length];
        if (_supports.Length > 4 || ui.Panels is not ComicDeckDisp panels) return;
        _art = new DsSurface();
        _art.Clear(0);
        foreach (var k in _supports)
        {
            int left = IScreen.Width, top = IScreen.Height, right = 0, bottom = 0;
            for (int i = 0; i < 20; i++)
            {
                if (panels.At(i % 5, i / 5) is not { Koma: { } a } c || a.Koma != k) continue;
                DstxBgBlock.Draw(_art, a.Bank, c.BoundsIndex, DstxBgBlock.ReadEntry(a.Raw, c.BoundsIndex),
                    c.X, c.Y, a.Bank.Texture.Palette);
                left = Math.Min(left, c.X); top = Math.Min(top, c.Y);
                right = Math.Max(right, c.X + ComicDeckDisp.CellSize); bottom = Math.Max(bottom, c.Y + ComicDeckDisp.CellSize);
            }
            static short[] Crop(int centre) => [.. Enumerable.Range(0, 10).Select(i => (short)(centre - 23 + 5 * i))];
            _crops[k.Index] = (Crop((left + right) / 2), Crop((top + bottom) / 2));
        }
    }

    internal static string Label(BattleDeck deck, BattleDeckKoma k)
    {
        int slot = deck.Seals.FaceOf(k.Node);
        if (slot >= 0) return Labels[slot];
        if ((k.Node.Flags & 0x20) != 0) return "L";
        if ((k.Node.Flags & 0x40) != 0) return "R";
        return Numbers[k.Index];
    }

    private static readonly string[] Labels = ["L+A", "L+B", "L+X", "L+Y", "R+A", "R+B", "R+X", "R+Y"];
    private static readonly string[] Numbers = [.. Enumerable.Range(1, 16).Select(i => i.ToString())];

    public void Draw(IScreen dst, int y, bool right)
    {
        int step = Math.Min(27, 108 / _supports.Length);
        foreach (var k in _supports)
        {
            int x = (right ? 109 - step * _supports.Length : 0) + step * k.Index, width = step - 1;
            var (state, progress) = _ui.Meter(k);
            uint colour = state switch
            {
                SupportState.Ready => Ready, SupportState.Active => Active,
                SupportState.Charging or SupportState.Cooldown => Charging, _ => 0xFF87919D
            };
            Gfx.Fill(dst, x, y, width, 13, Border);
            bool picture = _art is not null;
            if (picture)
            {
                var (u, v) = _crops[k.Index];
                Gfx.Merge(dst, _art!, x + 1, u, y + 1, v);
            }
            int l = picture ? 11 : 0;
            var label = Label(_ui.Deck, k);
            int start = x + l + (width - l - (label.Length * 4 - 1)) / 2;
            for (int i = 0; i < label.Length; i++)
                Letter(dst, start + i * 4, y + 3, label[i], colour);

            int bar = width - 2;
            if (state is SupportState.Charging or SupportState.Cooldown)
            {
                Gfx.Fill(dst, x + 1, y + 10, bar, 2, 0xFF254263);
                bar = bar * progress / 256;
            }
            if (state != SupportState.Blocked && bar > 0) Gfx.Fill(dst, x + 1, y + 10, bar, 2, colour);
        }
    }

    // Native 3x5 labels. Blit one mask per character so the same pixels reach
    // the software and GPU layers (neither has a platform text renderer).
    private static readonly Dictionary<char, byte[]> Font = new()
    {
        ['L'] = Mask(4,4,4,4,7), ['R'] = Mask(6,5,6,5,5), ['+'] = Mask(0,2,7,2,0),
        ['A'] = Mask(2,5,7,5,5), ['B'] = Mask(6,5,6,5,6), ['X'] = Mask(5,5,2,5,5), ['Y'] = Mask(5,5,2,2,2),
        ['0'] = Mask(7,5,5,5,7), ['1'] = Mask(2,6,2,2,7), ['2'] = Mask(7,1,7,4,7),
        ['3'] = Mask(7,1,7,1,7), ['4'] = Mask(5,5,7,1,1), ['5'] = Mask(7,4,7,1,7),
        ['6'] = Mask(7,4,7,5,7), ['7'] = Mask(7,1,2,2,2), ['8'] = Mask(7,5,7,5,7), ['9'] = Mask(7,5,7,1,7)
    };
    private static byte[] Mask(params int[] rows) =>
        [.. rows.SelectMany(r => new byte[] { (byte)(r >> 2), (byte)(r >> 1 & 1), (byte)(r & 1) })];
    private static readonly uint[] Ink = [0, 0xFFFFFFFF];
    private static void Letter(IScreen dst, int x, int y, char c, uint colour) =>
        Gfx.Blit(dst, new Texels(Font[c], 8, false, 0, 3, true), new Paint(Ink) { Solid = colour }, x, y, 3, 5);
}
