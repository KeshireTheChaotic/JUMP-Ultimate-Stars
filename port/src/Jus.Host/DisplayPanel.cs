using Jus.Game;
using Jus.Game.Engine;

namespace Jus.Host;

internal readonly record struct DisplaySettings(Resolution Size, ScreenArrangement Screens, Upscaler Scaling, bool Wide)
{
    public BattleHudSettings Hud { get; init; } = BattleHudSettings.Modern;
}

/// <summary>Session display settings. Edit a draft while the controls overlay is open.</summary>
internal sealed class DisplayPanel(DisplaySettings current, Action<DisplaySettings> apply, Action close)
{
    private DisplaySettings _draft = current;
    private int _row;
    private bool _battle;
    private int Rows => _battle ? 5 : 4;
    private int Pitch => 120 / Rows;
    private void Page() { _battle = !_battle; _row = 0; }

    public void Key(int key)
    {
        switch (key)
        {
            case 0x26: _row = (_row + Rows + 1) % (Rows + 2); break;
            case 0x28: _row = (_row + 1) % (Rows + 2); break;
            case 0x09: Page(); break;
            case 0x0D when _row == Rows: Page(); break;
            case 0x25: Change(-1); break;
            case 0x27: Change(1); break;
            case 0x0D: apply(_draft); close(); break;
            case 0x1B: close(); break;
        }
    }

    public void Click(int x, int y)
    {
        if (y is >= 4 and < 124)
        {
            _row = (y - 4) / Pitch;
            Change(x < 156 ? -1 : 1);
        }
        else if (y is >= 125 and < 148) Page();
        else if (y >= 149) { _row = Rows + 1; Key(x < 128 ? 0x0D : 0x1B); }
    }

    private void Change(int delta)
    {
        if (_row == Rows) { Page(); return; }
        if (_battle)
        {
            var h = _draft.Hud;
            h = _row switch
            {
                0 => h with { Outlines = !h.Outlines },
                1 => h with { Supports = !h.Supports },
                2 => h with { DamageTrail = !h.DamageTrail },
                3 => h with { Scale = h.Scale + delta * 5 },
                4 => h with { Margin = h.Margin + delta },
                _ => h
            };
            _draft = _draft with { Hud = h.Normalized() };
            return;
        }
        switch (_row)
        {
            case 0:
                var list = Resolution.Presets;
                int i = Array.IndexOf(list, _draft.Size);
                if (i < 0) i = delta > 0 ? -1 : 0;
                _draft = _draft with { Size = list[(i + delta + list.Length) % list.Length] };
                break;
            case 1: _draft = _draft with { Screens = (ScreenArrangement)(((int)_draft.Screens + delta + 3) % 3) }; break;
            case 2: _draft = _draft with { Scaling = _draft.Scaling == Upscaler.Integer ? Upscaler.Fit : Upscaler.Integer }; break;
            case 3: _draft = _draft with { Wide = !_draft.Wide }; break;
        }
    }

    public void Draw(IScreen top, IScreen bottom)
    {
        const uint blue = 0xFF8AD5FF, gold = 0xFFFFD580, accent = 0xFF345779;
        var size = _draft.Size;
        var layout = DisplayLayout.Create(size.Width, size.Height, _draft.Screens, _draft.Scaling, false);
        var battle = DisplayLayout.Create(size.Width, size.Height, _draft.Screens, _draft.Scaling, true, panorama: _draft.Wide);
        if (_battle)
        {
            top.DrawText(10, 7, "BATTLE HUD   /   F7", blue);
            top.DrawText(10, 33, "SUPPORTS", gold);
            top.DrawText(10, 52, "Ready", 0xFF64F6AC);
            top.DrawText(95, 52, "In play", 0xFFFFC347);
            top.DrawText(10, 71, "Filling", 0xFF66CAFF);
            top.DrawText(95, 71, "Unavailable", 0xFF87919D);
            top.DrawText(10, 96, "Red trail shows recent damage.");
            top.DrawText(10, 117, "Scale fits around the clock.");
            top.DrawText(10, 144, "Tab   Switch page");
            top.DrawText(10, 164, "Arrows change     Enter applies", blue);
        }
        else
        {
            top.DrawText(10, 7, "DISPLAY   /   F7", blue);
            top.DrawText(151, 7, size.ToString(), gold);
            void Preview(DisplayLayout plan, int origin)
            {
                double k = Math.Min(111.0 / size.Width, 65.0 / size.Height);
                int x = origin + (int)(111 - k * size.Width) / 2, y = 32 + (int)(65 - k * size.Height) / 2;
                Gfx.Fill(top, x, y, (int)(size.Width * k), (int)(size.Height * k), 0xFF080F19);
                for (int i = 0; i < plan.Count; i++)
                {
                    var r = plan[i];
                    Gfx.Fill(top, x + (int)(r.X * k), y + (int)(r.Y * k),
                        Math.Max(1, (int)(r.Right * k) - (int)(r.X * k)), Math.Max(1, (int)(r.Bottom * k) - (int)(r.Y * k)),
                        i == 0 ? blue : plan.Count == 2 ? gold : 0xFF448DC2);
                }
            }
            Preview(layout, 9);
            Preview(battle, 136);
            top.DrawText(16, 102, "Both screens");
            top.DrawText(144, 102, "Deck hidden");
            top.DrawText(10, 122, _draft.Scaling == Upscaler.Integer && layout.Top.W % IScreen.Width == 0
                ? $"Pixel blocks   {layout.Top.W / IScreen.Width}x dual   {battle.Top.W / IScreen.Width}x single" : "Scale to fit window", gold);
            top.DrawText(10, 144, "F11   Fullscreen at monitor size");
            top.DrawText(10, 164, "Arrows change     Enter applies", blue);

        }
        void Row(int n, string name, string value)
        {
            int y = 4 + Pitch * n;
            Gfx.Fill(bottom, 5, y, 246, Pitch - 2, _row == n ? accent : 0xFF202F44);
            y += (Pitch - 16) / 2;
            bottom.DrawText(12, y, name);
            bottom.DrawText(102, y, "<", blue);
            bottom.DrawText(122, y, value, gold);
            bottom.DrawText(233, y, ">", blue);
        }
        if (_battle)
        {
            var hud = _draft.Hud;
            Row(0, "Outlines", hud.Outlines ? "On" : "Off");
            Row(1, "Supports", hud.Supports ? "On" : "Off");
            Row(2, "HP trail", hud.DamageTrail ? "On" : "Off");
            Row(3, "HUD size", $"{hud.Scale}%");
            Row(4, "Margin", $"{hud.Margin} px");
        }
        else
        {
            Row(0, "Window", size.ToString());
            Row(1, "Screens", _draft.Screens == ScreenArrangement.SideBySide ? "Side by side" : _draft.Screens.ToString());
            Row(2, "Upscaler", _draft.Scaling == Upscaler.Integer ? "Integer" : "Fit");
            Row(3, "Shared view", _draft.Wide ? "Wide" : "4:3");
        }
        Gfx.Fill(bottom, 5, 125, 246, 21, _row == Rows ? accent : 0xFF283D57);
        bottom.DrawText(12, 128, _battle ? "<   Display settings" : "Battle HUD   >", blue);
        bottom.DrawText(207, 128, "Tab", gold);
        Gfx.Fill(bottom, 5, 149, 119, 32, _row == Rows + 1 ? accent : 0xFF214554);
        Gfx.Fill(bottom, 132, 149, 119, 32, 0xFF202F44);
        bottom.DrawText(36, 157, "Apply", blue);
        bottom.DrawText(155, 157, "Cancel");
    }
}
