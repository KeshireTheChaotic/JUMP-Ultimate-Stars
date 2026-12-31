namespace Jus.Game.Scenes.Ov05;

/// <summary>DeckMake-only modifier. Delay a plain L until release so an L chord never opens
/// the original filter tabs first. Eat the chord until both buttons are up, even across views.</summary>
public sealed class DeckChords
{
    private const PadButtons Keys = PadButtons.Up | PadButtons.Down | PadButtons.Left | PadButtons.Right |
                                    PadButtons.A | PadButtons.B | PadButtons.X | PadButtons.Y;
    private PadButtons _consumed;
    private bool _pending, _used;

    public (InputState Input, PadButtons Shortcut) Read(InputState input, bool enabled, bool seals = false)
    {
        _consumed &= input.Held;
        PadButtons shortcut = 0;
        // Inside the seal panel both shoulders select their own row. A face press never
        // doubles as Decide/Back and releasing the shoulder cannot reopen the panel.
        if (seals)
        {
            _pending = false;
            PadButtons shoulder = input.Held & (PadButtons.L | PadButtons.R);
            if (shoulder != 0)
            {
                var faces = input.Trigger & (PadButtons.A | PadButtons.B | PadButtons.X | PadButtons.Y);
                _consumed |= shoulder | faces;
                if (enabled && faces != 0) shortcut = shoulder | faces;
            }
            return (input with { Held = input.Held & ~_consumed, Trigger = input.Trigger & ~_consumed }, shortcut);
        }
        if (enabled && input.Trigger.HasFlag(PadButtons.L)) { _pending = true; _used = false; }
        if (_pending)
        {
            _consumed |= input.Held & Keys;
            if (!enabled) _used = true;
            if (input.Held.HasFlag(PadButtons.L))
            {
                if (enabled) shortcut = input.Trigger & Keys;
                if (shortcut != 0) _used = true;
            }
            else
            {
                if (!_used && enabled) shortcut = PadButtons.L;
                _pending = false;
            }
        }
        PadButtons mask = _consumed | (_pending ? PadButtons.L : 0);
        return (input with { Held = input.Held & ~mask, Trigger = input.Trigger & ~mask }, shortcut);
    }

    // KomaList records 0x0216F7B8 -> 0x02151270 -> DeckMake callback 0x0214E8E0.
    public static PadButtons ListKey(PadButtons chord) => chord switch
    {
        PadButtons.Up => PadButtons.Select, PadButtons.Down => PadButtons.B,
        PadButtons.Left or PadButtons.L => PadButtons.L, PadButtons.Right => PadButtons.R,
        PadButtons.B => PadButtons.Start, PadButtons.X => PadButtons.X, _ => 0
    };
}
