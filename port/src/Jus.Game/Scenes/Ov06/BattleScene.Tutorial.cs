namespace Jus.Game.Scenes.Ov06;

public sealed partial class BattleScene
{
    /// <summary>The battle's side of <see cref="IBattleTutorialHost"/> (Battle_TutorialCreate 0x02150FA0 and its task
    /// 0x02151310 read and change these).</summary>
    private sealed class TutorialHost(BattleScene s) : IBattleTutorialHost
    {
        public IAssetSource Assets => s._game.Platform.Assets;
        public int PlayerCount => s._setup.PlayerCount;                              // battle +0x158
        public bool CpuControllers => s._aiOn;                                       // battle +0x16E

        private Ov11.BattleAiPlayer? Ai(int p) => s._ai is { } ai && (uint)p < (uint)ai.Players.Length ? ai.Players[p] : null;
        public void CpuSetLevel(int player, int level) { if (Ai(player) is { } o) Ov11.BattleAi.SetLevel(o, level); }      // 0x0217319C
        public void CpuSetMode(int player, int mode) { if (Ai(player) is { } o) Ov11.BattleAi.SetMode(o, mode); }         // 0x021731F0
        public void CpuSetDisable(int player, uint mask, bool set) { if (Ai(player) is { } o) s._ai!.SetDisabled(o, mask, set); }   // 0x0217329C

        private Fighter? F(int p) => s._fighters.ElementAtOrDefault(p);
        private BattleDeck? D(int p) => s._decks.ElementAtOrDefault(p);
        public BattleFighterCombat? Combat(int player) => F(player)?.Link?.Combat;
        public byte GetFlags0DE(int player) => F(player)?.Link?.GuardState.Flags0DE ?? 0;                          // chara +0xDE
        public void SetFlags0DE(int player, byte value) { if (F(player)?.Link is { } l) l.GuardState.Flags0DE = value; }
        /// <summary>chara +0x1AC: the support koma's object (BattleFighterLink.Support.cs).</summary>
        public bool HasSupportObject(int player) => F(player)?.Link?.SupportObject is not null;
        public int CurrentCharacter(int player) => F(player)?.Koma.Character ?? -1;                               // CharaData +0x8D
        public int DeckLevel(int player) => D(player)?.GaugeLevel ?? 0;                                           // deck +0x5CD
        public void ClearDeckQueuedTouch(int player) { if (D(player) is { } d) d.Queued = null; }                 // deck +0x578 = 0
        /// <summary>FUN_02078488 on the current koma: HP +0x18 + delta, clamped to 0..+0x16.</summary>
        public void DeckAddHp(int player, int delta)
        {
            if (D(player)?.Current is not { } k) return;
            k.Hp = Math.Clamp(k.Hp + delta, 0, k.MaxHp);
        }
        public void DeckGauge(int player, int delta) => D(player)?.AddGauge(delta);                              // FUN_020781E4
        public void ResetPosition(int player) => new KoWorld(s).Respawn(player);                                  // FUN_02157024
        public void PauseEnable(bool on)                                                                          // FUN_0214E9C0 / FUN_0214E9E4
        {
            if (s._flow?.Pause is not { } p) return;
            if (on) p.Enable(); else p.Disable();
        }
        /// <summary>FUN_0206E468 on display 0x0203B3E4 (<see cref="BattleDisplay.SetBrightnessBlend"/>).</summary>
        public void SetDisplayBlend(int mask, int level) => s._display.SetBrightnessBlend(mask, level);
        public void PlaySe(int arc, int n) => s._game.Platform.Sound.PlayEffect(arc, n);
    }

}
