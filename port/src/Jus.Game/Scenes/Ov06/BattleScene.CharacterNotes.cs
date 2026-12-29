using System.Buffers.Binary;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The character note callback FUN_02157A44 (note type 3 subtype 0) for the commands that <see cref="BattleNoteCommands"/> and the
/// other parts of the scene don't take: 6 turn round, 9 arm (the next hit makes the character vanish, 0x0215A978), 0x11 gauge for the
/// others, 0x12 go on with the next battle koma, 0x13 benched koma get up, 0x14 items strike, 0x16 walk during the attack,
/// 0x1D forget the buffered attack, 0x20 HP of the benched koma.
/// </summary>
public sealed partial class BattleScene
{
    private void CharacterNote(Fighter f, BattleFighterLink link, BattleNote n)
    {
        if (!BattleNoteCommands.TryRead(n, out int cmd, out int a4)) return;
        var c = link.Combat;
        var deck = _decks.ElementAtOrDefault(link.Player);
        switch (cmd)
        {
            case 6: f.SetFacing(!f.FacingLeft); break;                                  // FUN_02083950(chara +0x1A8, !flip)
            case 9:                                                                     // FUN_0215C034
                c.Flags11D |= 2;
                c.Held11B = (sbyte)a4;
                c.Held11C = 0;
                break;
            case 0x11: if (a4 == 0) c.OthersGauge0E2 = n.S16(6); break;
            case 0x12:
                if (deck?.NextBattleKoma(true, true) != true || f.Chara is not { } ch) break;   // FUN_02078660(deck, 1, 1)
                if (!ch.CheckFall()) ch.Land();                                         // FUN_0215DEC8, else FUN_0215D2E4
                c.Invincible = (short)a4;                                               // +0xCE
                break;
            case 0x13: deck?.BenchedUp(); break;                                        // FUN_02078618
            case 0x14:                                                                  // FUN_0216650C(chara +0x1A8, 0x021710E4[a4])
                if (_items is not null && _tables is not null && (uint)a4 < 4 && FighterObject(link.Player)?.Col is { } oc)
                    _items.StrikeOthers(oc.Flags34 & 0xF, _tables.ReadRange(0x021710E4u + (uint)a4, 1)[0]);
                break;
            case 0x16:                                                                  // FUN_0215A968
                c.Walk = (short)a4;
                c.WalkAllowed = n.S16(6) == 0;
                c.WalkNeedsInput = n.S16(8) == 0;
                break;
            case 0x1D: c.Buffered = 0; break;                                           // +0xC8
            case 0x20: deck?.HealBenched(a4); break;                                    // FUN_020783DC
        }
    }

    /// <summary>The 8-byte records of chr/effect/&lt;name&gt;.bin (PrmData +0x14; the first word is an effect id).</summary>
    private byte[] EffectRecords(string name)
    {
        if (_pursuerFiles.TryGetValue(name, out var bytes)) return bytes;
        try { bytes = _res.Read($"chr/effect/{name}.bin"); }
        catch (FileNotFoundException) { bytes = []; }
        _pursuerFiles.Add(name, bytes);
        return bytes;
    }

    /// <summary>0x0215A978, a hit on an armed character: FUN_0206C7FC(record id, move x, y, 1), then the effect node's vfunc 0x5C
    /// = the facing (FUN_0215B62C).</summary>
    private void OwnEffect(int player, int index)
    {
        if (_fighters.ElementAtOrDefault(player) is not { } f || _effects is null) return;
        byte[] records = EffectRecords(Path.GetFileNameWithoutExtension(f.Archive));
        if (index < 0 || index * 8 + 4 > records.Length) return;
        uint id = BinaryPrimitives.ReadUInt32LittleEndian(records.AsSpan(index * 8));
        if (_effects.Spawn(id, f.Move.X >> 8, f.Move.Y >> 8, attach: true) is { } fx) fx.Flipped = f.FacingLeft;
    }
}
