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
/// note, the attacker's own player keeps moving), and the status 0xC's handler FUN_02159344 (frames =
/// status data +2, BattleFighterLink.Status.cs).
///
/// What the mask pauses (traced 2026-12-16): every ALObject is linked into the world's list +0x23C by its ctor
/// (ALObjectImp 0x0202716C, which copies the parent's world +0x34 and group +0x3C); node vfunc 0x94
/// (ALObjectImp::vfunc_37 0x0202843C) sets the group +0x3C = g | 0x80000000. FUN_020316E4 stores the mask at world
/// +0x248 and re-checks each object (FUN_02027EDC): it runs only while (mask &amp; (group | 0x80000000)) ≠ 0, else its
/// task and the motion controllers on its list +0x1C leave the run list (FUN_02027E7C → FUN_0201199C). The stop's mask
/// has no bit 31, so only these groups run: bits 8, 11–16, 18–27 and the movers' 1 &lt;&lt; player (<see cref="Runs"/>).
/// Groups (ov06): chara task FUN_02156DDC and its note track 0x1000 &lt;&lt; p (Battle_CharaCreate 0x02156A38,
/// FUN_02155634) run; the battle koma's CharaData motion node 1 &lt;&lt; p (FUN_0215F3E0 entry +0x10 → FUN_0215F578)
/// and the pursuer FUN_021618E4 1 &lt;&lt; p run for movers only; the support koma's motion node 0x10 &lt;&lt; p (FUN_0215F3E0)
/// and its note track 0x10 &lt;&lt; p (FUN_021574CC → FUN_02155658) never run; the map task 0x02162E54 (item task
/// FUN_021650D0, BattleMapInit 0x02161CB4) and the gimmick task (BattleMapGimmick_Create 0x02163188) are 0x20000 and
/// the gimmick object nodes (FUN_02163630 / FUN_021635C0) 0x400: paused. HUD / effects (0x100, 0x800, 0x100000…) run.
/// The other calls of the stop are made by the scene's flow host (BattleScene EnterHitStop / LeaveHitStop): FUN_02083810
/// (object moves), the map's FUN_02162D18 / D28 (map +0x3C bit 3: conveyors ignored), shots FUN_0216AC78 / ACA0, object
/// control FUN_02168CCC / CE0 and the display brightness (FUN_0214E374).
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

    /// <summary>FUN_02027EDC's test for an object of group <paramref name="group"/> (node vfunc 0x94's argument): it runs
    /// while (world +0x248 &amp; (group | 0x80000000)) ≠ 0.</summary>
    public bool Runs(uint group) => ((uint)WorldTaskMask & (group | 0x80000000u)) != 0;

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
/// FUN_020783CC) and 0x18 (add a4 to the special gauge, FUN_020781E4). The others are where their objects are: BattleScene.
/// CharacterNotes.cs (6, 9, 0x11…0x14, 0x16, 0x1D, 0x20), Objects.cs (2, 3, 0x19, 0x1A, 0x21), Generators.cs (4, 5), Items.cs (0xB),
/// KoPopups.cs (0xC), CharacterOverlays.cs (0xD, 0xE), <see cref="BattleFighterLink.StatusNote"/> (10).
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
