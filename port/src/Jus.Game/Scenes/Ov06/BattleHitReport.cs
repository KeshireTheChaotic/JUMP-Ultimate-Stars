using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// 0x02153CE8 (ov06): what a landed hit shows and plays. FUN_02080F14 (a hit) and FUN_02081DDC (a direct contact with data +0xE)
/// call it with the attacker's BattlePrmData (collision +0x6C) and the attack record's bytes:
/// <list type="bullet">
/// <item><b>effect</b> (data +0xE, −1 = none) below 0x40: sound 0x7A / 0x02171E2C[effect] unless that is −1, then the burst
/// 0x02171E6C[effect][kind] (kind 2 uses column 0) at the hit point with the attacker's flip. From 0x40 on: record
/// effect − 0x40 of the attacker's chr/effect file, its effect with the flip, then its sound in the archive of its slot.</item>
/// <item><b>mark</b> (data +0xF, −1 = none) below 0x40: effect 0x240000 | mark, 0x20 px above the hit point, with the vertex
/// colour 0x02171E0C[data +0x11] and the scale 0x02171E1C[data +0x10]. From 0x40 on: as above, without the flip.</item>
/// </list>
/// </summary>
public sealed class BattleHitReport
{
    /// <summary>0x02171E2C (16 × s32, sounds) and 0x02171E6C (16 × 2 u32, effects), one after the other.</summary>
    public const uint TableAddress = 0x02171E2C;
    public const int TableSize = 0xC0, Kinds = 16;

    /// <summary>0x02171E0C, filled by the static initializer 0x021716C0 through FUN_02153EE0 (r, g, b and alpha 1 → BGR555):
    /// red, blue, green, yellow, white, orange (1, 0.5, 0), pink (1, 0.5, 1). It leaves the eighth at 0.</summary>
    private static readonly ushort[] Colours = [0x801F, 0xFC00, 0x83E0, 0x83FF, 0xFFFF, 0x81FF, 0xFDFF, 0];
    /// <summary>0x02171E1C, from the same initializer: 1.0, 0.6, 0.8, 1.0 in 20.12 (FUN_02153EB0).</summary>
    private static readonly int[] Scales = [0x1000, 0x999, 0xCCC, 0x1000];

    [Net.SharedInSnapshots] private readonly int[] _sounds = new int[Kinds];
    [Net.SharedInSnapshots] private readonly uint[] _effects = new uint[Kinds * 2];
    private readonly BattleEffects _fx;
    private readonly Action<int, int> _playSe;

    public BattleHitReport(JusTables tables, BattleEffects fx, Action<int, int> playSe)
    {
        _fx = fx;
        _playSe = playSe;
        var t = tables.ReadRange(TableAddress, TableSize);
        for (int i = 0; i < _sounds.Length; i++) _sounds[i] = BinaryPrimitives.ReadInt32LittleEndian(t.AsSpan(i * 4));
        for (int i = 0; i < _effects.Length; i++) _effects[i] = BinaryPrimitives.ReadUInt32LittleEndian(t.AsSpan(0x40 + i * 4));
    }

    public void Run(BattleColWorks? prm, int effect, int mark, int x, int y, bool flipped, byte scale, byte colour, int kind)
    {
        if (effect is >= 0 and < Kinds)
        {
            if (_sounds[effect] != -1) _playSe(0x7A, _sounds[effect]);
            if (_fx.Spawn(_effects[effect * 2 + (kind == 2 ? 0 : kind)], x, y) is { } e) e.Flipped = flipped;
        }
        else if (effect >= 0x40) Own(prm, effect - 0x40, x, y, flipped);
        if (mark is >= 0 and < 0x40)
        {
            if (_fx.Spawn((uint)mark | 0x240000, x, y - 0x20) is not { } e) return;
            e.Colour = Colours[colour & 7] & 0x7FFF;                                     // vfunc 0x104 → 0x02019828
            if (Scales[scale & 3] != 0x1000) e.Scale = Scales[scale & 3];                // FUN_020235DC
        }
        else if (mark >= 0x40) Own(prm, mark - 0x40, x, y, null);
    }

    /// <summary>A record of the attacker's own effect file (PrmData +0x14): {u32 effect, u16 sound slot, u16 sound}.</summary>
    private void Own(BattleColWorks? prm, int index, int x, int y, bool? flipped)
    {
        if (prm is null || index * 8 + 8 > prm.EffectRecords.Length) return;             // no such record in the game's files
        var r = prm.EffectRecords.AsSpan(index * 8, 8);
        if (_fx.Spawn(BinaryPrimitives.ReadUInt32LittleEndian(r), x, y, attach: true) is { } e && flipped is { } f) e.Flipped = f;
        int slot = BinaryPrimitives.ReadUInt16LittleEndian(r[4..]);
        int archive = slot < prm.SoundArchives.Length ? prm.SoundArchives[slot] : -1;
        if (archive != -1) _playSe(archive, BinaryPrimitives.ReadUInt16LittleEndian(r[6..]));
    }
}
