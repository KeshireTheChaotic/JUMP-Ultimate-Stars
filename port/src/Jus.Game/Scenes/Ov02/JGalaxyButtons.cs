using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// The B and Y buttons of the planet view (FUN_0215202C) and the mission list (0x0215001C): FUN_0214DA4C for the two records
/// 0x0215C1D8 (<see cref="JGalaxyTables.MissionButtons"/>), positions and boxes from the static initializer 0x0215B688,
/// shortcut keys B and Y (FUN_021B77A8), +0xAA = 1 (a press acts at once), +0xB1 = 1 (it locks all input until the handler,
/// which runs when the pressed motion has ended). Without progress flag 0x10 the Y button is disabled.
/// </summary>
public sealed class JGalaxyButtons
{
    private readonly List<(SpriteWidget W, uint Key)> _buttons = [];

    public JGalaxyButtons(JusGame game, ResourceManager res, JGalaxyTables tables, Widget group, int drawPrio, Action onB, Action onY)
    {
        if (tables.MissionButtons.Length < 2)
            throw new InvalidDataException("jus/arm9tables.json has no J Galaxy mission buttons: re-run `jus extract`");
        (int X, int Y, PadButtons Key, Action Handler)[] layout = [(0x100, 0xC0, PadButtons.B, onB), (0xCE, 0xC0, PadButtons.Y, onY)];
        for (int i = 0; i < 2; i++)
        {
            var r = tables.MissionButtons[i];
            int idle = r[0], pressed = r[1], disabled = r[2], bank = r[3];
            var w = new SpriteWidget(new DstxBank(res.Read(bank, (byte)'@')), new AlmtMotionSet(res.Read(bank, (byte)'A')), idle)
            {
                DrawPrio = drawPrio << 12,
                TouchBox = (-0x30, -0x10, -1, -1),                                    // (−0x30, −0x10)–(0, 0), x1/y1 exclusive
            };
            w.SetPixelPosition(layout[i].X, layout[i].Y);
            w.State.LockAllOnPress = true;                                            // +0xB1 = 1
            w.State.SetIdleMotion(idle);                                              // FUN_021B3F78
            w.State.SetPressedMotion(pressed);                                        // FUN_021B3FC4
            w.State.SetStateMotion(3, idle);                                          // FUN_021B3FB0
            w.State.SetStateMotion(8, disabled);                                      // FUN_021B400C
            w.State.SetStateMotion(10, disabled);
            w.State.OnEnd(4, layout[i].Handler);                                      // FUN_021B6760(…, 4, …)
            group.Add(w);
            if (i == 0) w.State.SetState(w, 1);                                       // AddChild 0x021B7A58: first child
            _buttons.Add((w, (uint)layout[i].Key));
        }
        if ((game.Globals.Save.ProgressFlags & 0x10) == 0)                            // DAT_020B0B90 & 0x10
        {
            var y = _buttons[1].W;
            y.State.SetState(y, 8);                                                   // vfunc 0x148(8), motion 0x510013
        }
    }

    /// <summary>B (0) and Y (1).</summary>
    public IReadOnlyList<SpriteWidget> Widgets => [.. _buttons.Select(b => b.W)];

    /// <summary>The shortcut keys (update 0x021B54C4: key trigger, not disabled). True when a button was pressed.</summary>
    public bool Key(uint trigger)
    {
        foreach (var (w, key) in _buttons)
            if ((key & trigger) == key && (w.State.Flags & 8) == 0) { Press(w); return true; }
        return false;
    }

    /// <summary>FUN_021B6FE4 (+0xAC = 1, +0xAA = 1, +0xAB = 1): the button takes the focus, then the press. No sound is
    /// registered for the touch.</summary>
    public bool Touch(int x, int y)
    {
        foreach (var (w, _) in _buttons)
        {
            if (!w.Contains(x, y) || (w.State.Flags & 8) != 0) continue;
            w.State.SetState(w, 1);
            Press(w);
            return true;
        }
        return false;
    }

    /// <summary>vfunc 0x15C = FUN_021B6244: state 4 (+0xB1 locks all input), the pressed motion.</summary>
    private static void Press(SpriteWidget w)
    {
        if ((w.State.Flags & 0x24) == 0) w.State.SetState(w, 4);
    }
}
