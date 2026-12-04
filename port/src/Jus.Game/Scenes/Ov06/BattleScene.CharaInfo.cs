namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The local player's BattleCharaInfo (<see cref="BattleCharaInfo"/>, chara +0x1A4): the per-frame pass FUN_021607FC
/// at the end of the character task FUN_02156DDC, and Battle_CharaInfoPopularSet 0x0216002C from the battle cleanup.
/// </summary>
public sealed partial class BattleScene
{
    /// <summary>The end of FUN_02156DDC: FUN_021607FC(chara, chara +0x1A4).</summary>
    private void CharaInfoFrame(int player, Fighter f)
    {
        if (f.Chara?.Info is { } info) info.Frame(new CharaInfoWorld(this, f));
    }

    /// <summary>
    /// 0x0214DFFC's first call: when battle work +0x164 (the exit code) is 0 or 4, FUN_02156DC4(battle +0xDC +
    /// 4·0x020AFE98) → Battle_CharaInfoPopularSet when that character has a stats work. The profile goes into the
    /// in-memory save image only (no dirty range, no save-changed flag: the original writes the globals directly), and
    /// with the CPU (battle +0x128) the rating ov11 0x02172FEC goes to save +0xAB8 +0x34 (FUN_0207263C(.., 0)).
    /// </summary>
    private void CharaInfoPopularSet()
    {
        if (_flow is not { } flow || (flow.ExitCode != 0 && flow.ExitCode != 4)) return;
        int who = _game.Globals.Battle.I32(8);                                       // 0x020AFE98
        if (_fighters.ElementAtOrDefault(who)?.Chara?.Info is not { } info) return;
        byte[] rows;
        try { rows = _tables?.ReadRange(0x021714C4, 11) ?? throw new KeyNotFoundException(); }
        catch (KeyNotFoundException)
        {
            _game.Platform.Log("Battle: table 0x021714C4 not exported (re-run jus extract); Battle_CharaInfoPopularSet skipped");
            return;
        }
        var save = _game.Globals.Save.Image.Data;
        var rec = info.PopularSet(save, _setup.Kind, rows, _game.Globals.Stage.S8(0x0A) != 0);
        if (rec is null || _ai is null) return;
        BattleCharaInfo.StoreRating(save, _ai.RateResult(rec) & 0xFF);
    }

    private sealed class CharaInfoWorld(BattleScene s, Fighter f) : IBattleCharaInfoWorld
    {
        /// <summary>Battle +0x12C: player 0's AI object, bound by 0x02173024 for every player when the CPU overlay is
        /// built (BattleAI_Create).</summary>
        public bool AiObjectBound => s._ai is not null && s._ai.Players.Length > 0;
        public bool CpuLoaded => s._ai is not null;                                  // battle +0x16E builds the CPU
        public int AiNearestDistance
        {
            get
            {
                var o = s._ai!.Players[0];
                return o.Dist[o.Nearest];                                             // +0xDC + 4·(u8 +0x107, always 0..3)
            }
        }
        public int PlayerCount => s._setup.PlayerCount;
        public int Player0Rank => s._flow?.Rules.Rank[0] ?? 0;                      // battle +0x4C
        public bool LowHp25
        {
            get
            {
                int i = Array.IndexOf(s._fighters, f);
                if (s._decks.ElementAtOrDefault(i)?.Current is not { } k) return false;
                return (short)k.Hp <= (short)((short)k.MaxHp * 0x19 / 100);          // FUN_020784E4(deck, 0x19)
            }
        }
        /// <summary>Deck +0x56C (the current koma's entry) +0x13 = chr_b +0 (FUN_02077C0C, BattleCharaParams.Entry13).</summary>
        public int DeckClass(int player)
            => s._decks.ElementAtOrDefault(player)?.Current is { } k && s._chrB is { } t ? t.Record(k.Character)[0] : 0;
        public uint ColDealt => f.Col is { } c ? c.Dealt158 | c.OwnerDealt160 : 0;
    }
}
