namespace Jus.Game.Engine;

/// <summary>
/// The key/touch auto-repeat of the game's input devices: pad FUN_02028F98 (repeat bits at +0x28, latch
/// +0x2C, per-bit hold counters +0x30) and pointer FUN_02020B34 (+0x78 / +0x7C / +0x88). A bit held for
/// more than <c>delay</c> frames repeats once, then every <c>interval</c> frames
/// ((count − delay) % interval == 0, FUN_0200D338). Both device constructors (0x02028B90 / 0x02020954) use
/// delay 0xF and interval 4. The widget messages built from them (FUN_02028F98): 0x80000000 = trigger,
/// 0x80000001 = release, 0x80000002 = trigger | repeat; for touch (0x021B6E38) 0x10000 = trigger,
/// 0x20000 = trigger | repeat (pointer vfunc 0x130 = 0x02049388 / 0x021B6F68).
/// </summary>
public sealed class PadRepeat(int bits = 16, int delay = 0xF, int interval = 4)
{
    private readonly int[] _count = new int[bits];
    private uint _latched;

    /// <summary>One sample: returns the repeat bits for <paramref name="held"/>.</summary>
    public uint Update(uint held)
    {
        uint repeat = 0;
        _latched &= held;
        for (int b = 0; b < bits; b++)
        {
            uint m = 1u << b;
            if ((held & m) == 0) { _count[b] = 0; continue; }
            _count[b]++;
            if ((_latched & m) == 0)
            {
                if ((uint)_count[b] > (uint)delay) { _latched |= m; repeat |= m; }
            }
            else if ((uint)(_count[b] - delay) % (uint)interval == 0) repeat |= m;
        }
        return repeat;
    }
}
