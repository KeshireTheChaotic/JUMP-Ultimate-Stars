namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The world side of the battle hit-stop (ov06). The counter itself is <see cref="BattleFlow"/> (work +0x168,
/// FUN_0214E22C start, FUN_0214DBCC count-down); this class does what the main loop does on its first and last
/// hit-stop frame, through <see cref="IBattleFlowHost.EnterHitStop"/> / <see cref="IBattleFlowHost.LeaveHitStop"/>:
///
/// First frame (FUN_0214DBCC, Thumb, read from the overlay bytes): FUN_02083810(1) sets move object +0x34 bit 0x200
/// (frozen: <see cref="BattleMoveObject.Step"/> keeps it in place) on every collision object; then per player, a
/// player in the mover mask gets the bit cleared again and keeps its full character task, every other player's task
/// becomes FUN_02156F48 (FUN_02156F6C(chara, 1)), which only runs FUN_0215A978(chara, hitStop: 1) (unless the state is
/// 0x1B): the invincibility blink continues without counting down and hits still switch to the damage state.
/// The world task's group mask becomes 0x0FFDF900 | mask (FUN_020316E4).
///
/// Last frame: FUN_020316E4(world, −1), FUN_02083810(0) (bit 0x200 cleared on all), FUN_02156F6C(chara, 0) for all.
///
/// Who starts it: the motion command note 8 (<see cref="BattleNoteCommands"/>, FUN_02157A44 case 8: frames from the
/// note, the attacker's own player keeps moving), and the status effect 0x13's start function FUN_02159344 (frames =
/// status data +2; the status slots are not translated).
///
/// UNKNOWN: what the world-task group mask pauses (the groups the chara node, motion and note-track tasks are created
/// in were not read), so whether the frozen players' sprite motion and notes hold is not known and not modelled.
/// Also not read: FUN_02083810's manager +0x8C → +0xF0 +0x28 bit 0, map FUN_02162D18/28, shots FUN_0216AC78/ACA0,
/// object control FUN_02168CCC/CE0 and the display's +0x8F8 (6 during the stop, FUN_0214E374).
/// </summary>
public sealed class BattleHitStop
{
    /// <summary>The world is in a hit-stop.</summary>
    public bool Active { get; private set; }
    /// <summary>The players that keep moving (work +0x16B at the first frame).</summary>
    public int MoverMask { get; private set; }
    /// <summary>FUN_020316E4's argument: 0x0FFDF900 | mover mask (−1 when not stopped).</summary>
    public int WorldTaskMask => Active ? 0x0FFDF900 | MoverMask : -1;

    /// <summary>The player's character task is FUN_02156F48 (only <see cref="BattleHitReaction.Update"/> with hitStop).</summary>
    public bool Frozen(int player) => Active && (MoverMask & (1 << player)) == 0;

    /// <summary>The first hit-stop frame. <paramref name="all"/> = the move objects (+0x5C) of the collision objects in
    /// the manager's category lists named by the s16 table 0x0209FF80 (manager +0x24 + index·8, until −1), skipping a
    /// node whose +0x2C bit 0 is set (FUN_02083810(1), from the assembly); with only characters in the port that is the
    /// fighters' move objects.
    /// <paramref name="players"/> = the move object of player i (null for an empty slot).</summary>
    public void Enter(int moverMask, IEnumerable<BattleMoveObject> all, IReadOnlyList<BattleMoveObject?> players)
    {
        foreach (var m in all) m.Flags |= 0x200;
        for (int i = 0; i < players.Count; i++)
            if ((moverMask & (1 << i)) != 0 && players[i] is { } m) m.Flags &= ~0x200u;
        MoverMask = moverMask;
        Active = true;
    }

    /// <summary>The end of the hit-stop: FUN_02083810(0) (same objects as <see cref="Enter"/>) and every character back to FUN_02156DDC.</summary>
    public void Leave(IEnumerable<BattleMoveObject> all)
    {
        foreach (var m in all) m.Flags &= ~0x200u;
        MoverMask = 0;
        Active = false;
    }
}

/// <summary>
/// The motion command notes (note type 3, subtype 0, handler 0x021568E8): the chara's note callback FUN_02157A44
/// (set by Battle_CharaCreate) gets (command = s16 +2, a4 = s16 +4, a5 = s16 +6, a6 = +8, a7 = +0xA, a8 = +0xC).
/// Translated here: command 1 (+0xF3 ground cancel window), 7 (+0xCE invincibility frames = a4), 8 (hit-stop:
/// FUN_0214E22C(a4, chara +0x1E0 player)), 0x15 (+0xF4 air cancel window), 0x17 (heal the current koma by a4,
/// FUN_020783CC) and 0x18 (add a4 to the special gauge, FUN_020781E4). The other commands (effects, help,
/// statuses, deck, CPU) are not.
/// </summary>
public static class BattleNoteCommands
{
    public const int GroundCancel = 1, Invincible = 7, HitStop = 8, AirCancel = 0x15, Heal = 0x17, Gauge = 0x18;

    /// <summary>A type-3 subtype-0 note: its command and first argument.</summary>
    public static bool TryRead(BattleNote n, out int command, out int arg)
    {
        command = arg = 0;
        if (n.Type != 3 || n.Subtype != 0) return false;
        command = n.S16(2);
        arg = n.S16(4);
        return true;
    }

    /// <summary>FUN_02157A44 for the translated commands; returns true when the note was one of them.</summary>
    public static bool Run(BattleNote n, BattleFighterCombat c, int player, BattleFlow? flow, IBattleFighterHooks? deck = null)
    {
        if (!TryRead(n, out int cmd, out int arg)) return false;
        switch (cmd)
        {
            case GroundCancel: c.GroundCancel = true; return true;
            case Invincible: c.Invincible = (short)arg; return true;
            case HitStop: flow?.StartHitStop(arg, player); return true;
            case AirCancel: c.AirCancel = true; return true;
            case Heal: deck?.DeckHeal(c, arg); return true;                       // 0x17: FUN_020783CC(deck, a4)
            case Gauge: deck?.DeckGauge(c, arg); return true;                     // 0x18: FUN_020781E4(deck, a4)
            default: return false;
        }
    }
}
