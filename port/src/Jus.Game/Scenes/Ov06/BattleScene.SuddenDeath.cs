namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// Battle_Add's sudden-death start (ov06 0x0214D858…0x0214D8DE, Thumb, read from the assembly), after the rule setup
/// FUN_0214F804 and FUN_02152078(local): when FUN_02150318(work) (rule +8 = 3 or 7, <see cref="BattleRules.SuddenDeath"/>),
/// for each player i &lt; work +0x158:
/// <list type="bullet">
/// <item>work +0x4C + 4·i (<see cref="BattleRules.Rank"/>, set from stage work +0xA + i by the rule-3 / 7 init 0x02150330) = 0:
/// FUN_02156FA4(chara) (<see cref="BattleFighterLink.SuddenDeathIn"/>), then FUN_0207871C(deck, 1).</item>
/// <item>else: FUN_02156FB4(chara) (<see cref="BattleFighterLink.SuddenDeathOut"/>), FUN_02168660(marker, i) (the HUD marker is
/// hidden), FUN_0215200C(i) (the camera forgets the player), FUN_0207871C(deck, 0).</item>
/// </list>
/// Then the camera: FUN_02152028 (the next player with a target) when the local player's +0x4C ≠ 0, else
/// FUN_02152078(local).
/// </summary>
public sealed partial class BattleScene
{
    /// <summary>The player the camera follows (camera +0x30).</summary>
    public int CameraPlayer => _camera.Player;

    private void StartSuddenDeath()
    {
        if (_flow?.Rules is not { SuddenDeath: true } rules) return;                 // FUN_02150318
        int count = _setup.PlayerCount;                                              // work +0x158
        for (int i = 0; i < count; i++)
        {
            var link = _fighters.ElementAtOrDefault(i)?.Link;
            var deck = _decks.ElementAtOrDefault(i);
            if (rules.Rank[i] == 0)
            {
                link?.SuddenDeathIn();                                               // FUN_02156FA4
                deck?.SuddenDeathReset(true);                                        // FUN_0207871C(deck, 1)
            }
            else
            {
                link?.SuddenDeathOut();                                              // FUN_02156FB4
                if (_fighters[i] is { } fighter && _pursuers.TryGetValue(fighter, out var pursuer) && pursuer.Current != -1)
                {
                    pursuer.Order.Visible = false;                                   // FUN_02161800(p, 0): nothing while +0x18 = −1
                    pursuer.Awake = false;
                }
                _marker?.Hide(i);                                                    // FUN_02168660(work +0xF0, i)
                _camera.ClearTarget(i);                                              // FUN_0215200C(i)
                deck?.SuddenDeathReset(false);                                       // FUN_0207871C(deck, 0)
            }
        }
        int me = _setup.LocalPlayer;                                                 // a watcher's 4..7 read +0x5C, the previous ranks
        if ((me < 4 ? rules.Rank[me] : rules.PrevRank[me - 4]) != 0) _camera.FollowNext();   // FUN_02152028
        else _camera.Follow(_setup.LocalPlayer);                                     // FUN_02152078(local)
    }
}
