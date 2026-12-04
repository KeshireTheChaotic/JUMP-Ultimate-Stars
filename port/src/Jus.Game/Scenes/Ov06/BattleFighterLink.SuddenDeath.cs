namespace Jus.Game.Scenes.Ov06;

/// <summary>The character's part of the sudden-death start (Battle_Add 0x0214D85C…0x0214D8DE, rules 3 / 7 by FUN_02150318).</summary>
public sealed partial class BattleFighterLink
{
    /// <summary>
    /// FUN_02156FA4(chara) for a player still in (battle work +0x4C + 4·i = 0): the veneer (literal 0x02156FB0 = 0x02078A30)
    /// to FUN_02078A30(deck): the choice mode ends.
    /// </summary>
    public void SuddenDeathIn() => _deck?.EndChoice();

    /// <summary>
    /// FUN_02156FB4(chara) for a player already out (battle work +0x4C + 4·i ≠ 0):
    /// <list type="bullet">
    /// <item>FUN_02155674(track): FUN_020282F4(track +0x8C +4) — the note track's task sleeps for good
    /// (<see cref="BattleNoteTrack.Asleep"/>).</item>
    /// <item>FUN_02078A30(deck): the choice mode ends.</item>
    /// <item>FUN_0215F3C0(CharaData, 0): hidden, +0x1C1 = 0.</item>
    /// <item>FUN_0207CE7C(col, 0x10000000), (col, 0x20000000), (col, 0x10000000): no hurt boxes, no body contact.</item>
    /// <item>FUN_02161800(chara +0x1B8, 0): the scene hides the pursuer and sleeps its task.</item>
    /// <item>FUN_0215CD2C: every koma down, motion 0xF, state 0x1B.</item>
    /// </list>
    /// </summary>
    public void SuddenDeathOut()
    {
        _f.Notes.Asleep = true;                                                   // FUN_02155674
        _deck?.EndChoice();                                                       // FUN_02078A30
        SetShown(false);                                                          // FUN_0215F3C0(CharaData, 0)
        _f.Col3C |= NoHurt;                                                       // FUN_0207CE7C(col, 0x10000000)
        _f.Col3C |= NoBody;                                                       // FUN_0207CE7C(col, 0x20000000)
        _f.Col3C |= NoHurt;                                                       // FUN_0207CE7C(col, 0x10000000)
        TakeOut();                                                                // FUN_0215CD2C
    }
}
