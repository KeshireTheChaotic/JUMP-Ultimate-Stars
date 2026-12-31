using Jus.Game;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Host;

/// <summary>Maps physical devices into the original DS pad before its once-per-frame latch.</summary>
internal sealed class HostPlatform(IScreen top, IScreen bottom, ISaveStorage save, IAssetSource assets,
    ISound sound, Action<string> log) : IPlatform
{
    private readonly HashSet<int> _keys = [];
    private bool _touching, _suppress;
    private int _tx, _ty;

    public IScreen TopScreen => top;
    public IScreen BottomScreen => bottom;
    public InputState Input { get; private set; }
    public ISaveStorage Save => save;
    public IAssetSource Assets => assets;
    public ISound Sound => sound;
    public string? OwnerName { get; init; }
    /// <summary>--seed: the clock starts at this many OS ticks and counts frames instead of real time. The game seeds its random
    /// numbers with it (<see cref="JusGame.ReseedRandom"/>).</summary>
    public uint? FixedClock { get; init; }
    private long _frames;
    public TimeSpan Clock => FixedClock is { } start ? OsTicks.ToTime(start) + TimeSpan.FromSeconds(_frames / 59.8261) : TimeSpan.FromMilliseconds(Environment.TickCount64);
    public void Log(string message) => log(message);

    public void Key(int vk, bool down)
    {
        if (down) _keys.Add(vk); else _keys.Remove(vk);
    }
    public void Touch(bool down, int x, int y) => (_touching, _tx, _ty) = (down, x, y);
    public void SuppressUntilNeutral() { _suppress = true; _touching = false; }
    public void ReleaseAll() { _keys.Clear(); SuppressUntilNeutral(); }

    private readonly DeckCursor[] _cursors = [new(), new(), new(), new()];
    private static readonly HashSet<int> NoKeys = [];
    private static readonly PadSample NoPad = new();
    private readonly BattleButtons[] _buttons = [new(), new(), new(), new()];
    private object? _battle;
    private int[] _seats = [0, 1, 2, 3];

    public void BeginFrame(JusGame game, PadButtons injected, bool injectedTouch, InputBindings bindings,
        PadSample[] pads, bool physicalEnabled, (bool Down, int X, int Y) remote = default)
    {
        _frames++;
        var current = game.Director.Current;
        var battle = current is Jus.Game.Net.NetBattle net ? net.Scene : current as BattleScene;
        // A rollback can reconstruct its BattleScene. Physical input history belongs to the session.
        object? session = battle is null ? null : current;
        var local = game.LocalPlay;
        int n = battle?.LocalPlayers ?? 1;
        if (!ReferenceEquals(_battle, session))
        {
            foreach (var cursor in _cursors) cursor.Reset();
            Array.Clear(local.Inputs);
            Array.Clear(local.Cursors);
            _battle = session;
            foreach (var buttons in _buttons) buttons.Reset();
            // Assign once per match. With N-1 pads the keyboard is P1. A disconnect never moves seats.
            if (battle is not null) _seats = Seats(pads, n);
        }
        if (battle is null) _seats[0] = Array.FindIndex(pads, p => p.Connected);
        if (_suppress && _keys.Count == 0 && pads.All(p => p.Neutral) && !_touching && !remote.Down && physicalEnabled)
            _suppress = false;
        bool active = physicalEnabled && !_suppress;
        var (down, x, y) = remote.Down ? remote : (_touching, _tx, _ty);
        bool split = n > 1 && battle?.Flow?.Pause.Paused != true;
        int touched = split ? x / 128 + 2 * (y / 96) : 0;
        if (split) { x = x % 128 * 2; y = y % 96 * 2; }
        for (int seat = 0; seat < n; seat++)
        {
            int i = battle?.LocalSlots[seat] ?? 0;
            var p = active && _seats[seat] >= 0 ? pads[_seats[seat]] : NoPad;
            var keys = active && i == 0 ? _keys : NoKeys;
            var held = bindings.Map(keys, p.Held);
            bool touch = active && down && touched == i;
            int tx = x, ty = y;
            if (battle is { CanHideDeck: true } && active)
            {
                var cursor = _cursors[i];
                bool tap = cursor.Update(p, keys, bindings);
                if (!touch && tap) { touch = true; tx = cursor.X; ty = cursor.Y; }
                local.Cursors[i] = (cursor.X, cursor.Y, cursor.Visible);
            }
            else local.Cursors[i] = default;
            if (i == 0) { held |= injected; touch |= injectedTouch; }
            if (battle is not null)
            {
                var deck = battle.LocalDeck(i);
                bool enabled = active && battle is { CanHideDeck: true, Flow.Rules.Active: true };
                var target = _buttons[i].Map(ref held, deck, enabled, touch);
                if (target is not null)
                {
                    touch = true;
                    tx = target.FirstColumn * 48 + 32;
                    ty = target.FirstRow * 48 + 24;
                }
            }
            local.Inputs[i] = InputState.Next(i == 0 ? Input : local.Inputs[i], held, touch, tx, ty);
        }
        Input = local.Inputs[0];
    }

    internal static int[] Seats(PadSample[] pads, int players)
    {
        int[] order = [.. Enumerable.Range(0, 4).OrderByDescending(i => pads[i].Connected)];
        return players > 1 && pads.Count(p => p.Connected) < players
            ? [-1, order[0], order[1], order[2]] : order;
    }

    /// <summary>Produce the ordinary pad and touch samples before 0x02161148 and before
    /// network capture. The simulation still handles jumps, switches and supports itself.</summary>
    internal sealed class BattleButtons
    {
        private PadButtons _previous, _consumed, _pending, _used;
        public void Reset() => _previous = _consumed = _pending = _used = 0;

        public BattleDeckKoma? Map(ref PadButtons held, BattleDeck? deck, bool enabled, bool touching)
        {
            PadButtons trigger = held & ~_previous;
            _previous = held;
            _consumed &= held;
            if (!enabled || deck is { ChoiceMode: true })
            {
                _pending = _used = 0;
                held &= ~_consumed;
                return null;
            }

            // FUN_0215DB50 / FUN_0215E1D0 check APress. Keep Up itself for directional moves.
            if (held == PadButtons.Up && trigger == PadButtons.Up && !touching) held |= PadButtons.A;
            // Only delay a shoulder with an assigned combo. A plain tap fires its original
            // shortcut on release. A consumed face stays masked if the shoulder comes up first.
            if ((trigger & PadButtons.L) != 0 && deck?.Seals.HasRow(PadButtons.L) == true) _pending |= PadButtons.L;
            if ((trigger & PadButtons.R) != 0 && deck?.Seals.HasRow(PadButtons.R) == true) _pending |= PadButtons.R;
            PadButtons tap = _pending & ~held & ~_used;
            _pending &= held;
            _used &= _pending;
            BattleDeckKoma? target = null;
            if (_pending != 0)
            {
                for (int slot = 0; slot < KomaSeals.Count; slot++)
                {
                    var face = KomaSeals.Face(slot);
                    if ((_pending & KomaSeals.Shoulder(slot)) == 0 || (trigger & face) == 0 ||
                        deck?.SealTarget(slot) is not { } koma) continue;
                    _consumed |= face;
                    _used |= _pending;
                    if (!touching) target ??= koma;
                }
            }
            held = (held & ~(_pending | _consumed)) | tap;
            return target;
        }
    }

    internal sealed class DeckCursor
    {
        private int _column, _row, _repeat, _dx, _dy, _visible;
        public int X => 32 + _column * 48;
        public int Y => 24 + _row * 48;
        public bool Visible => _visible > 0;
        public void Reset() => _column = _row = _repeat = _dx = _dy = _visible = 0;
        public bool Update(PadSample p, HashSet<int> keys, InputBindings bindings)
        {
            int Key(int k) => keys.Contains(k) && !bindings.Keyboard.ContainsValue(k) ? 1 : 0;
            int dx = Math.Sign(p.DX + Key(0x66) - Key(0x64)), dy = Math.Sign(p.DY + Key(0x62) - Key(0x68));
            bool tap = Key(0x65) != 0 || p.Held.Contains(ControllerButton.RightStick) &&
                !bindings.Controller.ContainsValue(ControllerButton.RightStick);
            if (_visible > 0) _visible--;
            if (tap || dx != 0 || dy != 0) _visible = 90;
            if (dx != _dx || dy != _dy) _repeat = 0;
            if ((dx != 0 || dy != 0) && _repeat-- <= 0)
            {
                _column = Math.Clamp(_column + dx, 0, 4);
                _row = Math.Clamp(_row + dy, 0, 3);
                _repeat = dx != _dx || dy != _dy ? 16 : 6;
            }
            (_dx, _dy) = (dx, dy);
            return tap;
        }
    }
}
