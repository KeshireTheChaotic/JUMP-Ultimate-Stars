using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// JGalaxyMenu.cpp: the Y-button menu of the planet view and the mission list, JGalaxyMenu_Create 0x02155940(work,
/// container, display: +0x26 = 0 the main engine, 1 the sub engine; on the bottom screen in both).
/// <list type="bullet">
/// <item>Picture jgalaxy/win_sel on BG1 (priority 0), a child of the container (DrawPrio 2). Container "Position" motions
/// ('LI', FUN_02023C60): 1 (show) x 256 → 0 in 10 frames, 2 (hide) 0 → 256 in 10 frames, 3 (idle) 0.</item>
/// <item>Three entries (table 0x0215C404, positions from its static initializer 0x0215BA18), linked up / down in a circle:
/// deck editing (0x0215638C: SE 0x78/0, work +0x58 = 2, +0x59 = 1, mode 6), J Power (0x021563CC: +0x58 = 1, +0x59 = 2, mode
/// 6), back (0x0215640C: SE 0x78/0, close). A widget without a box has the shortcut key B (0x0215642C: SE 0x78/1, close).</item>
/// <item>Cursor (skins 0x20 / 0x21, 0x021561A8 / 0x02156214): OBJ 0x12012 of bank 0x12000, DrawPrio 2, on the focused entry,
/// hidden while that has flag 0x10 or 0x20 or lacks 1 or 2 (+0xBC = 0x30, +0xBE = 3). Colours 0x11–0x15 pulse
/// (CommonPaletteAnime kind 5).</item>
/// <item>Open FUN_02156280: show and focus; the display darkens to −8 on every layer but BG1 (mask 0x3D): at once
/// (FUN_021560E4), or with +0x25 through the second fader (kind 0x12, speed 1), waiting for it; then SE 0x78/4 and the
/// container is unlocked. When the show motion has ended (0x021564C4) window 0 (0xB2, 0x2A)–(0xF6, 0x64) opens; inside it
/// nothing is darkened (+0x8FD = 0).</item>
/// <item>Close FUN_0215644C: SE 0x78/5, hide, +0x59 = 0, window 0 off. At the end of the hide motion (0x0215652C) the
/// container is hidden and locked, with +0x25 the fader (kind 0x11) brings the display back, then the owner's callback
/// +0x1C runs.</item>
/// </list>
/// Not reproduced: the 2-frame input lock DAT_021D5160 after a press.
/// </summary>
public sealed class JGalaxyMenu
{
    private static readonly (int X, int Y)[] Positions = [(0xD0, 0x34), (0xD0, 0x47), (0xD0, 0x5A)];
    private static readonly DsWindow Window = new(0xB2, 0xF6, 0x2A, 0x64);           // 0x0215C3FC
    private const int Show = 1, Hide = 2, Idle = 3;

    private readonly JusGame _game;
    private readonly bool _waits;                                                     // +0x25
    private readonly Action _closed;                                                  // +0x1C(+0x20)
    private readonly Stage _stage = new();
    private readonly Widget _container, _back;
    private readonly Widget[] _entries = new Widget[3];
    private readonly TileBackground _picture;
    private readonly SpriteActor _cursor;
    private readonly PaletteAnimation _glow;
    private readonly LayerFade _fade = new();
    private readonly PadRepeat _pad = new();
    private readonly DsSurface _layer = new();
    private Action? _afterFade;
    private bool _locked = true, _window, _dark;

    public JGalaxyMenu(JusGame game, ResourceManager res, bool waits, Action closed)
    {
        _game = game;
        _waits = waits;
        _closed = closed;
        _picture = new TileBackground(DsigImage.Load(res, "jgalaxy/win_sel.dig"), AltmMap.Load(res, "jgalaxy/win_sel.atm"));
        var bank = new DstxBank(res.Read(0x12000, (byte)'@'));
        _cursor = new SpriteActor(bank, new AlmtMotionSet(res.Read(0x12000, (byte)'A')), 0x12012);
        _glow = new PaletteAnimation(bank.Texture, 0x11, 5, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };

        _container = _stage.Add(new Widget { IsGroup = true, Visible = false, DrawPrio = 2 << 12 });
        _container.State.OnEnd(0x20, Hidden);                                         // FUN_0215652C
        _container.State.OnEnd(0x10, Shown);                                          // FUN_021564C4
        Action[] handlers = [() => Choose(2, 1), () => Choose(1, 2), () => { Effect(0); Close(); }];
        for (int i = 0; i < 3; i++)
        {
            var e = _entries[i] = _container.Add(new Widget { DrawPrio = 2 << 12, TouchBox = (-0x28, -9, 0x27, 8) });
            e.SetPixelPosition(Positions[i].X, Positions[i].Y);
            e.State.OnStart(4, handlers[i]);
        }
        _back = _container.Add(new Widget { DrawPrio = 2 << 12 });
        _back.State.OnStart(4, () => { Effect(1); Close(); });                        // FUN_0215642C
        var m = _container.DynamicMotions = new DynamicMotionSet();
        void Motion(int id, int from, int to)
        {
            _container.X = from << 12; m.AddPositionKey(_container, 0);
            if (id != Idle) { _container.X = to << 12; m.AddPositionKey(_container, 10); }
            m.SetId(id);
        }
        Motion(Show, 256, 0); m.NewMotion();
        Motion(Hide, 0, 256); m.NewMotion();
        Motion(Idle, 0, 0);
        _container.State.SetShowMotion(Show);
        _container.State.SetHideMotion(Hide);
        _container.State.SetIdleMotion(Idle);
        _container.State.SetStateMotion(3, Idle);
    }

    /// <summary>From the opening to the owner's callback.</summary>
    public bool Active { get; private set; }
    /// <summary>The focused entry.</summary>
    public int Cursor => Math.Max(0, Array.FindIndex(_entries, e => (e.State.Flags & 1) != 0));
    /// <summary>The value for work +0x58 when an entry leaves the scene (the switch to mode 6).</summary>
    public int? Action { get; private set; }
    /// <summary>The last value written to work +0x59.</summary>
    public int? Extra { get; private set; }
    /// <summary>How far the display's other layers are darkened (0–8).</summary>
    public int Dim => _waits ? -_fade.Sub.Value : _dark ? 8 : 0;
    /// <summary>The container's x (20.12) and whether window 0 is on, for tests.</summary>
    public int X => _container.X;
    public bool WindowOpen => _window;
    public bool AcceptsInput => Active && !_locked && !AlWidgetState.InputLockAll;

    /// <summary>FUN_02156280.</summary>
    public void Open()
    {
        Active = true;
        _container.State.SetState(_container, 0x10);
        Focus(0);
        _container.State.SetState(_container, 1);
        if (_waits) { _fade.Start(0x12, 1, 0x3D); WaitForFade(Opened); }
        else { _dark = true; Opened(); }
    }

    private void Opened()
    {
        Effect(4);
        Focus(0);
        _locked = false;                                                              // func_0x021B65E0
    }

    private void Shown()
    {
        _window = true;
        _container.State.SetState(_container, 1);
        Focus(0);
    }

    /// <summary>FUN_0215644C.</summary>
    private void Close()
    {
        Effect(5);
        _container.State.SetState(_container, 0x20);
        Extra = 0;
        _window = false;
    }

    private void Hidden()
    {
        _container.Visible = false;
        _locked = true;                                                               // func_0x021B65D8
        if (_waits) { _fade.Start(0x11, 1, 0x3D); WaitForFade(Closed); }
        else Closed();
    }

    private void Closed()
    {
        _dark = false;                                                                // the owners restore the blending
        Active = false;
        _closed();
    }

    private void Choose(int action, int extra)
    {
        Effect(0);
        Action = action;
        Extra = extra;
    }

    private void Effect(int n) => _game.Platform.Sound.PlayEffect(0x78, n);           // FUN_0207342C(0x78, n)

    private void Focus(int i) => _entries[i].State.SetState(_entries[i], 1);          // func_0x021B6214(entry, 1)

    /// <summary>The loop "while FUN_02073840() == 0 run a frame": one step now, one per later frame.</summary>
    private void WaitForFade(Action then)
    {
        _afterFade = null;
        if (_fade.Step()) then();
        else _afterFade = then;
    }

    /// <summary>One frame of input, as in the mission list: the shortcut key, touch, then the focused entry's keys.</summary>
    public void HandleInput()
    {
        var input = _game.Platform.Input;
        uint trg = (uint)input.Trigger, repeat = _pad.Update((uint)input.Held);
        if (!AcceptsInput || Action is not null) return;
        if ((trg & (uint)PadButtons.B) != 0) { Press(_back); return; }
        if (input.TouchEdge())
        {
            int hit = Array.FindIndex(_entries, e => e.Contains(input.TouchX, input.TouchY));
            if (hit >= 0)
            {
                if (hit == Cursor) Press(_entries[hit]);                              // +0xAA = 0: focus first, then press
                else { Effect(3); Focus(hit); }
                return;
            }
        }
        if ((trg & (uint)PadButtons.A) != 0) { Press(_entries[Cursor]); return; }
        uint keys = trg | repeat;                                                     // 0x80000002
        int d = (keys & (uint)PadButtons.Up) != 0 ? 2 : (keys & (uint)PadButtons.Down) != 0 ? 1 : 0;
        if (d == 0) return;
        Effect(3);                                                                    // FUN_021B7714 → 0x30078
        Focus((Cursor + d) % 3);                                                      // FUN_02152F20 / FUN_02152F5C
    }

    /// <summary>FUN_021B6244.</summary>
    private static void Press(Widget w)
    {
        if ((w.State.Flags & 0x24) == 0) w.State.SetState(w, 4);
    }

    public void Update()
    {
        if (_afterFade is { } then) WaitForFade(then);
        _stage.Update();
        _glow.Update();
        _cursor.Update();
    }

    /// <summary>Finishes the bottom screen, on which every layer but BG1 has been drawn.</summary>
    public void Draw(IScreen screen)
    {
        DsWindow? open = _window ? Window : null;
        DsDisplay.DimGroup(screen, Dim, open);
        if (!_container.WorldVisible) return;
        _picture.DrawAt(screen, _container.X >> 12, 0);
        var e = _entries[Cursor];
        if ((e.State.Flags & 0x30) != 0 || (e.State.Flags & 3) != 3) return;          // 0x021B8B78
        var (x, y) = e.WorldPosition;
        _cursor.X = x >> 12;
        _cursor.Y = y >> 12;
        _layer.Clear(0);
        _cursor.Draw(_layer);
        DsDisplay.DimGroup(_layer, Dim, open);
        DsDisplay.Overlay(screen, _layer, 0, 0);
    }
}
