namespace Jus.Game;

/// <summary>Host presentation preferences, in percent and native screen pixels.</summary>
public readonly record struct BattleHudSettings(bool Outlines, bool Supports, bool DamageTrail, int Scale, int Margin)
{
    public static readonly BattleHudSettings Original = new(false, false, false, 100, 0);
    public static readonly BattleHudSettings Modern = new(true, true, true, 100, 2);
    public bool CustomWindow => Supports || DamageTrail || Scale != 100 || Margin != 0;
    public BattleHudSettings Normalized() => this with { Scale = Math.Clamp(Scale, 75, 150), Margin = Math.Clamp(Margin, 0, 10) };
}

/// <summary>Native input and presentation only. No cartridge fields or network packets.</summary>
public sealed class LocalPlay
{
    // Physical slot numbers stay fixed, even with CPU opponents between two humans.
    internal int PlayerMask { get; private set; } = 1;
    internal int LastVsMask { get; set; } = 1;
    public int Players
    {
        get => System.Numerics.BitOperations.PopCount((uint)PlayerMask);
        set => PlayerMask = (1 << Math.Clamp(value, 1, 4)) - 1; // F5 and --local-players are presets
    }
    internal int RequiredSlots => System.Numerics.BitOperations.Log2((uint)PlayerMask) + 1;
    public bool IsPlayer(int slot) => (uint)slot < 4 && (PlayerMask & (1 << slot)) != 0;
    internal void TogglePlayer(int slot)
    {
        if (slot is >= 1 and <= 3) PlayerMask ^= 1 << slot;
    }
    public bool SharedCamera { get; set; }
    public BattleHudSettings Hud { get; set; } = BattleHudSettings.Original;
    /// <summary>Extra stage columns requested per side by the local display, in 256-wide screen units.</summary>
    public (int Native, int Zoom) SideColumns { get; set; }
    public Scenes.Ov05.KomaSealBook SealBook { get; } = new();
    public bool DeckShortcuts { get; set; }
    public InputState[] Inputs { get; } = new InputState[4];
    public (int X, int Y, bool Visible)[] Cursors { get; } = new (int, int, bool)[4];
}
