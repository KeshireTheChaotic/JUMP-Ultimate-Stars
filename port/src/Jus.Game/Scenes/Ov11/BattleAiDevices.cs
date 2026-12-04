namespace Jus.Game.Scenes.Ov11;

/// <summary>
/// The CPU's virtual pad, class BattleAI_Part_02181700 (0x134 bytes, base jus_Class_02094864, built in
/// BattleAI_Create 0x02172A60 and registered in the pad list 0x020A1EFC with FUN_0202894C). Battle_Add hands its
/// wrapper (AI object +0x14, getter 0x02173004) to the character controller instead of the player's pad, so the
/// unchanged pad callback FUN_02161148 maps its words into the controller's +0x50 bits.
///
/// Words are in the game pad layout (<see cref="PadButtons"/>, 0x0203A610). The AI code writes:
/// <list type="bullet">
/// <item>+0xE4 <see cref="Held"/>: buttons held until the AI clears them,</item>
/// <item>+0xE8 <see cref="Pulse"/>: buttons for one frame (cleared when latched).</item>
/// </list>
/// Each engine frame, before the task list runs (FUN_02034690 → FUN_02028EE0 / FUN_02028F24), every pad gets
/// FUN_02028F68 (ring index +0x78 advanced, slot cleared, vfunc 0x14 = <see cref="Latch"/> fills it) and FUN_02028F98
/// (+0x74 = +0x70, +0x70 advanced to +0x78). The controller then reads current = slot +0x70 and previous = slot +0x74,
/// i.e. this frame's latched word and the previous frame's. The AI tasks run later in the frame, so what they write
/// reaches the character one frame later.
/// </summary>
public sealed class BattleAiPad
{
    private readonly uint[] _history = new uint[16];   // +0xEC

    /// <summary>+0xE4.</summary>
    public uint Held { get; set; }
    /// <summary>+0xE8.</summary>
    public uint Pulse { get; set; }
    /// <summary>The ring slot +0x70 after this frame's latch (FUN_02028F98): what FUN_02161148 reads as current.</summary>
    public uint Current { get; private set; }
    /// <summary>The ring slot +0x74: the previous frame's word.</summary>
    public uint Previous { get; private set; }
    /// <summary>+0x12C: OR of the last 16 latched words (read by FUN_02178B70 / FUN_02178DE0).</summary>
    public uint RecentOr { get; private set; }
    /// <summary>+0x130: latch counter (low 4 bits index the history).</summary>
    public uint Counter { get; private set; }
    /// <summary>+0x7C (vfunc_12 0x021741CC sets it; not read by the ov11 code).</summary>
    public byte Field7C { get; set; }

    /// <summary>BattleAI_Part_02181700::vfunc_05 0x02174234 (the pad's per-frame fill, vfunc 0x14) together with the
    /// ring moves of FUN_02028F68 / FUN_02028F98.</summary>
    public void Latch()
    {
        uint word = Held | Pulse;
        Previous = Current;
        Current = word;                                           // slot +0x78, then +0x70 = +0x78
        _history[Counter & 0xF] = word;
        Counter++;
        RecentOr = 0;
        Pulse = 0;
        for (int i = 0; i < 16; i++) RecentOr |= _history[i];
    }

    /// <summary>FUN_0217B8A4(pad, mask, n): any of the last n (≤ 15) latched words (+0xEC ring from +0x130 − n) has a
    /// bit of <paramref name="mask"/>.</summary>
    public bool Recent(uint mask, uint n)
    {
        if (n > 0xF) n = 0xF;
        uint or = 0;
        for (uint i = 0; i < n; i++) or |= _history[(int)(((Counter - n) & 0xF) + i & 0xF)];
        return (or & mask) != 0;
    }

    /// <summary>The pair FUN_02161148 reads (current, previous) in <see cref="PadButtons"/> form.</summary>
    public (PadButtons Held, PadButtons Previous) Words => ((PadButtons)Current, (PadButtons)Previous);
}

/// <summary>
/// The CPU's virtual pointer, class BattleAI_Part_02181740 (0x14 bytes, base jus_Class_02095814, built in
/// BattleAI_Create; getter 0x02173014 = AI object +0x18). Fields: +0x8 player, +0xC/+0xE touch x/y (s16 pixels),
/// +0x10 touching, +0x11 frames left. vfunc_22 0x021740FC writes the position into the pointer device's node
/// (+0x50: +0xC/+0x10 = px &lt;&lt; 12) and +0x80 = touching, then counts +0x11 down and clears +0x10 at 0.
/// The pad callback reads the held bit (vfunc 0x128 = +0x80) and the press bit (vfunc 0x130 = +0x80 &amp; ~+0x84, where
/// FUN_02020B34 copies +0x80 to +0x84 each frame). Only the attack state's koma-switch commands (0x0217A608 cases 4
/// and 0x11) set a touch; they are not translated, so the pointer stays idle in the port for now.
/// </summary>
public sealed class BattleAiPointer
{
    public short X { get; set; }            // +0xC
    public short Y { get; set; }            // +0xE
    public bool Touching { get; set; }      // +0x10
    public sbyte FramesLeft { get; set; }   // +0x11

    /// <summary>Pointer device +0x80 after the update.</summary>
    public bool TouchHeld { get; private set; }
    /// <summary>+0x80 &amp; ~+0x84.</summary>
    public bool TouchPress { get; private set; }

    /// <summary>FUN_02020B34's +0x84 = +0x80, then vfunc_22 0x021740FC.</summary>
    public void Update()
    {
        bool prev = TouchHeld;
        TouchHeld = Touching;
        TouchPress = TouchHeld && !prev;
        sbyte left = FramesLeft;
        FramesLeft = (sbyte)(left - 1);
        if (left < 1)
        {
            FramesLeft = 0;
            Touching = false;
        }
    }

    /// <summary>The touch the AI asked for, as the attack state writes it (0x0217A608 cases 2–4: position = the koma
    /// cell centre, +0x10 = 1, +0x11 = 4).</summary>
    public void Touch(int x, int y, sbyte frames)
    {
        X = (short)x;
        Y = (short)y;
        Touching = true;
        FramesLeft = frames;
    }
}
