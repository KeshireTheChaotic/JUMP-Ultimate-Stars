namespace Jus.Game.Engine;

/// <summary>
/// The second screen fader (state 0x0214BD70): FUN_02073EF0(kind, speed) = FUN_02073F24(kind, speed, 0x3F). Start
/// FUN_02073E90 applies level 0; the step FUN_02073840 → FUN_0207387C adds 4 to the counter, level = counter &gt;&gt; speed,
/// done at 16, and is true only once it was already done. The callbacks (table 0x0209E698) write a display's blend
/// brightness through FUN_0206E468(display, mask, value): BLDCNT effect "brightness" on the masked layers (bits 0–3 BG0–BG3,
/// 4 OBJ, 5 backdrop) while the value is not 0, negative = darker. The registers keep their last value.
/// <list type="bullet">
/// <item>both displays: 0 0x02073A6C 16 − level, 1 0x02073AA8 level, 2 0x02073AE0 level − 16, 3 0x02073B1C −level;</item>
/// <item><see cref="Main"/> (0x0203B3E4): 4 0x02073B58, 5 0x02073B7C, 6 0x02073BA0, 7 0x02073BC4 (the same four), 8
/// 0x02073BE8 (level − 16) &gt;&gt; 1, 9 0x02073C10 −level &gt;&gt; 1, 0xC 0x02073E40 (level &gt;&gt; 1) − 16;</item>
/// <item><see cref="Sub"/> (0x0203B3F4): 0xD 0x02073CE8, 0xE 0x02073D0C, 0xF 0x02073D30, 0x10 0x02073D54, 0x11
/// 0x02073D78, 0x12 0x02073DA0, 0x15 0x02073E68, in the same order.</item>
/// </list>
/// Kinds 0xA / 0xB and 0x13 / 0x14 blend with alpha instead (FUN_02073C74 / FUN_02073C90); no translated caller uses them.
/// Which screen a display is on depends on FUN_02043264 (POWCNT1 bit 15).
/// </summary>
public sealed class LayerFade
{
    private int _kind, _speed, _mask = 0x3F;
    private ushort _counter;

    /// <summary>Display 0x0203B3E4 (main engine): layer mask and brightness.</summary>
    public (int Mask, int Value) Main { get; private set; } = (0x3F, 0);
    /// <summary>Display 0x0203B3F4 (sub engine).</summary>
    public (int Mask, int Value) Sub { get; private set; } = (0x3F, 0);
    public bool Done { get; private set; } = true;

    /// <summary>FUN_02073F24.</summary>
    public void Start(int kind, int speed, int mask = 0x3F)
    {
        _kind = kind; _speed = speed; _mask = mask;
        _counter = 0;
        Done = false;
        Apply(0);
    }

    /// <summary>FUN_02073840.</summary>
    public bool Step()
    {
        if (Done) return true;
        _counter += 4;
        int level = _counter >> _speed;
        if (level > 15) { level = 16; Done = true; }
        Apply(level);
        return false;
    }

    /// <summary>FUN_020737D4 (0x0203B3E4) and FUN_02073800 (0x0203B3F4): no brightness, the fader done. FUN_02073778 is
    /// both.</summary>
    public void Reset(bool main = true, bool sub = true)
    {
        if (main) Main = (0x3F, 0);
        if (sub) Sub = (0x3F, 0);
        Done = true;
    }

    /// <summary>The blend unit's "brightness" on everything drawn so far: value &gt; 0 brighter, &lt; 0 darker, 16 = full
    /// (BLDY); pixels that are not drawn stay.</summary>
    public static void Shade(IScreen screen, int value)
    {
        if (value == 0) return;
        var px = screen.Pixels;
        var mode = value < 0 ? DsBlendMode.Darken : DsBlendMode.Brighten;
        for (int i = 0; i < px.Length; i++)
            if (px[i] >> 24 != 0) px[i] = DsDisplay.Color(px[i], 0, mode, 0, 0, Math.Abs(value));
    }

    private void Apply(int level)
    {
        switch (_kind)
        {
            case >= 0 and <= 3: Main = Sub = (_mask, Value(_kind, level)); break;
            case >= 4 and <= 7: Main = (_mask, Value(_kind - 4, level)); break;
            case 8: Main = (_mask, (level - 16) >> 1); break;
            case 9: Main = (_mask, -level >> 1); break;
            case 0xC: Main = (_mask, (level >> 1) - 16); break;
            case >= 0xD and <= 0x10: Sub = (_mask, Value(_kind - 0xD, level)); break;
            case 0x11: Sub = (_mask, (level - 16) >> 1); break;
            case 0x12: Sub = (_mask, -level >> 1); break;
            case 0x15: Sub = (_mask, (level >> 1) - 16); break;
            default: throw new NotSupportedException($"fade 0x0214BD70 kind 0x{_kind:X} (alpha) has no translated caller");
        }
    }

    private static int Value(int k, int level) => k switch { 0 => 16 - level, 1 => level, 2 => level - 16, _ => -level };
}
