using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// A battle character's palette colour state: the CharaData entry's CommonHSV work (entry +4, made by FUN_0215F578 with
/// CommonHSV_Create(CharaData +8 widget, 8) for the entries FUN_0215F3E0 flags with +0x18 bit 0, i.e. every battle
/// koma) and the colour flashes written into it.
///
/// <list type="bullet">
/// <item>FUN_0215D6A0 / FUN_0215B2B0(work, code): +0x5C = code &gt;&gt; 4 (mode), +0x5D = code &amp; 0xF (index), +0x5E = 1
/// (pending). The codes used: 0x10 (auto-guard, landing with a quick input), 0x11 (guard nearly crushed), 0x20.</item>
/// <item>The clear (FUN_0215D6D4, FUN_0215B40C, FUN_0215D564 …): +0x5C = 0, +0x54 = −1.</item>
/// <item>FUN_0215F0FC(CharaData, max, hp), at the end of every character task FUN_02156DDC with the current koma's
/// HP (deck +0x56C +0x16 max / +0x18 HP): saturation +0x50 = 100 while hp &gt; max / 2, else hp·100 / (max &gt;&gt; 1)
/// (FUN_0200D12C), then FUN_0206D484 dispatches on the mode through 0x0209E290:
/// <list type="bullet">
/// <item>0 = FUN_0206D4A0, the HSV apply (<see cref="CommonHsv"/>; value +0x4C stays 100 from the create) when
/// (+0x4C, +0x50) differ from the last applied (+0x54, +0x58) — the clear's +0x54 = −1 forces it, which writes the
/// colours back;</item>
/// <item>1 = FUN_0206D778 when pending: the 16 colours at 0x020923C4 + index·0x20 (index 0 = all white 0x7FFF, 1 =
/// all red 0x001F) replace palettes 0 .. min(2, +0x48) − 1 (FUN_02029C68(pal, src, p·16, 16), colour 0 included);</item>
/// <item>2 = FUN_0206D7FC when pending: for each palette p (+0x48 of them) its kept colours (+0x40[p]: 3 or 15) are
/// rebuilt by the per-colour function 0x0209E28C[index] from the original colours at work +0 — palette 0's copy for
/// every p, as the loop reloads r4 = [work] per palette (0x0206D830) — and written from colour 1 + 16p. Index 0 is
/// FUN_0206D92C: with M = max(r, g, b) and m = min(r, g, b), B = min(M + 6, 31), R = G = B − ((B − min(m + 6, B))
/// &gt;&gt; 2).</item>
/// </list></item>
/// </list>
/// Gap: in mode 2, when palette p keeps more colours than palette 0 (15 against 3), the original reads past palette
/// 0's 3-colour copy (heap data); those colours are left unwritten here.
/// </summary>
public sealed class BattleCharaColour
{
    /// <summary>0x020923C4: the mode-1 flash palettes (2 × 16 colours exported).</summary>
    public const uint FlashPaletteAddress = 0x020923C4;
    public const int FlashPaletteCount = 2;

    private readonly DsigImage _tex;
    private readonly CommonHsv _hsv;
    private readonly ushort[] _flash;
    private readonly ushort[] _palette0;          // work +0: palette 0's kept colours (the originals)
    private int _v54 = -1, _s58;                  // +0x54 / +0x58: the last applied (value, saturation)

    /// <param name="flashPalettes">0x020923C4, 16 colours per index.</param>
    public BattleCharaColour(DsigImage texture, ushort[] flashPalettes)
    {
        _tex = texture;
        _flash = flashPalettes;
        _hsv = new CommonHsv(texture.Palette555, texture.Palette555.Length >> 4, 8);   // CommonHSV_Create(widget, 8)
        int keep = texture.Palette555.Length > 4 && texture.Palette555[4] == 0 ? 3 : 15;   // copy colour 4 (DAT_020AFC82)
        _palette0 = new ushort[Math.Min(keep, Math.Max(0, texture.Palette555.Length - 1))];
        for (int i = 0; i < _palette0.Length; i++) _palette0[i] = texture.Palette555[1 + i];
        _keep = new int[_hsv.PaletteCount];
        for (int p = 0; p < _keep.Length; p++)
        {
            int c4 = 0x10 * p + 4;
            _keep[p] = c4 < texture.Palette555.Length && texture.Palette555[c4] == 0 ? 3 : 15;   // +0x40[p]
        }
    }
    private readonly int[] _keep;

    /// <summary>+0x5C: 0 = HSV, 1 = palette flash, 2 = colour transform. FUN_0215D6C0 tests it ≠ 0.</summary>
    public int Mode { get; private set; }
    /// <summary>+0x5D.</summary>
    public int Index { get; private set; }
    /// <summary>+0x5E.</summary>
    public bool Pending { get; private set; }
    /// <summary>+0x50 as last set by <see cref="Update"/>.</summary>
    public int Saturation { get; private set; } = 100;

    /// <summary>FUN_0215D6A0 / FUN_0215B2B0.</summary>
    public void Set(int code)
    {
        Mode = (code & 0xF0) >> 4;
        Index = code & 0xF;
        Pending = true;
    }

    /// <summary>+0x5C = 0, +0x54 = −1.</summary>
    public void Clear()
    {
        Mode = 0;
        _v54 = -1;
    }

    /// <summary>FUN_0215F0FC(CharaData, max, hp).</summary>
    public void Update(int maxHp, int hp)
    {
        int half = maxHp >> 1;
        Saturation = hp > half ? 100 : half == 0 ? 0 : hp * 100 / half;           // FUN_0200D12C (division by 0 not traced)
        var pal = _tex.Palette555;
        switch (Mode)
        {
            case 0:                                                                  // FUN_0206D4A0
                if (_v54 == 100 && _s58 == Saturation) return;
                _v54 = 100;
                _s58 = Saturation;
                _hsv.Apply(pal, 100, Saturation);
                break;
            case 1:                                                                  // FUN_0206D778
                if (!Pending) return;
                Pending = false;
                int n = Math.Min(2, _hsv.PaletteCount);
                for (int p = 0; p < n; p++)
                    for (int i = 0; i < 16; i++)
                    {
                        int s = Index * 16 + i, d = p * 16 + i;
                        if (s < _flash.Length && d < pal.Length) pal[d] = _flash[s];
                    }
                break;
            case 2:                                                                  // FUN_0206D7FC
                if (!Pending) return;
                Pending = false;
                if (Index != 0) return;                                              // only 0x0209E28C[0] = FUN_0206D92C is a colour function
                for (int p = 0; p < _hsv.PaletteCount; p++)
                    for (int i = 0; i < _keep[p] && i < _palette0.Length; i++)
                    {
                        int d = 1 + 16 * p + i;
                        if (d < pal.Length) pal[d] = Cool(_palette0[i]);
                    }
                break;
            default:
                return;
        }
        _tex.Refresh();
    }

    /// <summary>FUN_0206D92C (r3 = max, [sp] = min of the colour's 5-bit channels).</summary>
    public static ushort Cool(ushort c)
    {
        int r = c & 0x1F, g = c >> 5 & 0x1F, b = c >> 10 & 0x1F;
        int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        int hi = Math.Min(max + 6, 0x1F);
        int lo = Math.Min(min + 6, hi);
        int x = hi - ((hi - lo) >> 2);
        return (ushort)((x | x << 5 | hi << 10) & 0xFFFF);
    }
}
