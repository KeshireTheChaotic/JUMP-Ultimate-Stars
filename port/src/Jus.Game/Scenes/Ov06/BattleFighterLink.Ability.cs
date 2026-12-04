namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The fighter's side of the type-1 ability object (chara +0x130, <see cref="BattleAbilityObject"/>) and the parts of
/// FUN_02158B20 that feed it or the attack rate.
/// <list type="bullet">
/// <item>FUN_02158B20 start: collision +0x158 or +0x160 has bit 0x200 (a hurt box with that flag was hit) → event 9.</item>
/// <item>FUN_02158B20 rate (0x02158D64): rate = chara +0xBC + +0xBE (u16); with ability bit 0x4000 (chara +0x128) and
/// FUN_020784E4(deck, 0x19) (current HP ≤ max HP·25 / 100): the first time (+0xF8 = 0 → 1) effect 0x230017 + SE
/// 0x7A/0x55, and rate = rate·0x78 / 100; otherwise +0xF8 = 0. Then collision +0x184 = rate, +0x186 = 0x100.
/// +0xBC is 0x100 (FUN_021586D0 at create, FUN_0215911C when status slot 0 ends); the status handlers 0x0215930C /
/// FUN_021593E8 (0x140), 0x02159378 / 0x021593A4 (by the deck counts) change it (BattleFighterLink.Status.cs).</item>
/// <item>FUN_02158B20 end: event 0xB, then +0x142 (object +0x12) + 1 (<see cref="BattleAbilityObject.Tick"/>).</item>
/// <item>Deck callback FUN_021574CC codes 1 / 7 / 9: FUN_0215FCAC. Code 7's FUN_0215FCE4(+0x130, 0xD) runs when the
/// support object (FUN_02168CF4) is created, and its callback FUN_02157958 fires event 0xD on the support's hits
/// (BattleFighterLink.Support.cs).</item>
/// <item>FUN_0215CE28 (KO): event 0xC on each attacker when not fallen (<see cref="BattleScene"/>'s KoWorld).</item>
/// </list>
/// The status starts (FUN_02158ED0) and the slot ticks are in BattleFighterLink.Status.cs; the item heal/gauge of
/// collision +0x40 bit 0x800 is <see cref="ItemPickup"/> (+0xE8 / +0x130, effects 0x220001/3/5).
/// </summary>
public sealed partial class BattleFighterLink : IBattleAbilityHost
{
    /// <summary>chara +0xBC: the status attack rate (0x100; see the class remarks).</summary>
    public ushort Rate0BC { get; set; } = 0x100;
    /// <summary>chara +0xF8: the low-HP power ability (bit 0x4000) is showing.</summary>
    private bool _pinchF8;

    // ---- IBattleAbilityHost ----
    void IBattleAbilityHost.AddGauge(int delta) => _deck?.AddGauge(delta);                  // FUN_020781E4
    (short Hp, short MaxHp) IBattleAbilityHost.CurrentHp =>
        _deck?.Current is { } k ? ((short)k.Hp, (short)k.MaxHp) : ((short)0, (short)0);   // deck +0x56C +0x18 / +0x16
    byte IBattleAbilityHost.Combo => Combat.Combo;                                          // chara +0xC9
    byte IBattleAbilityHost.HitsInDamage => Combat.Hits0D7;                                 // chara +0xD7
    void IBattleAbilityHost.AbilityFlash()
    {
        SpawnEffect(0x230017, attached: true);                                              // FUN_0215F6E4(chara, 0x230017, 1)
        _se(0x7A, 0x55);
    }

    /// <summary>Fires ability event <paramref name="n"/> (FUN_0215FC78(chara +0x130, n)).</summary>
    public void AbilityEvent(int n) => Chara.Ability.Fire(n);

    /// <summary>Links the chara's ability object to this fighter (FUN_0215FB7C) and the combat block.</summary>
    private void LinkAbility()
    {
        var a = Chara.Ability;
        a.Host = this;
        Combat.Ability = a;
    }

    /// <summary>FUN_02158B20 up to the rate store: event 9 and collision +0x184 / +0x186.</summary>
    private void AbilityFrameStart()
    {
        var col = Combat.Col;
        if (((col.Dealt158 | col.OwnerDealt160) & 0x200) != 0) Chara.Ability.Fire(9);    // 0x02158B68
        ItemPickup();                                                                       // 0x02158B94: collision +0x40 bit 0x800 (BattleMapItem.cs)
        StatusTick();                                                                       // 0x02158C50: the slot loop
        ushort rate = (ushort)(Rate0BC + Combat.Rate0BE);
        if ((Chara.AbilityBits & 0x4000) != 0)
        {
            if (LowHp(0x19))
            {
                if (!_pinchF8)
                {
                    _pinchF8 = true;
                    SpawnEffect(0x230017, attached: true);                                  // FUN_0215F6E4(chara, 0x230017, 1)
                    _se(0x7A, 0x55);
                }
                rate = (ushort)(rate * 0x78 / 100);                                         // FUN_0200D12C
            }
            else _pinchF8 = false;
        }
        col.Rate184 = rate;
        col.Rate186 = 0x100;
    }

    /// <summary>FUN_02158B20 at 0x02158B94: when collision +0x40 has bit 0x800 (FUN_02081DDC: an item was picked up),
    /// FUN_020783CC(deck, −(+0xE8)) and FUN_020781E4(deck, −(+0x130)); a heal (+0xE8 &lt; 0) plays the chara widget 0x220001
    /// (FUN_02159B8C) + SE 0x7A/7; a gauge gain (+0x130 &lt; 0) 0x220003, a gauge loss (+0x130 &gt; 0) 0x220005, both with
    /// SE 0x7A/9; then BattleCharaInfo +0x68 + 1 (unless 0xFFFF).</summary>
    private void ItemPickup()
    {
        var col = Combat.Col;
        if ((col.Flags40 & 0x800) == 0) return;
        int e8 = col.Direct0E8, g = col.Direct130;
        DeckHeal(Combat, -e8);
        DeckGauge(Combat, -g);
        if (e8 != 0 && -e8 >= 0)
        {
            PlayCharaWidget(0x220001);
            _se(0x7A, 7);
        }
        if (g == 0 || -g < 0)
        {
            if (-g < 0)
            {
                PlayCharaWidget(0x220005);
                _se(0x7A, 9);
            }
        }
        else
        {
            PlayCharaWidget(0x220003);
            _se(0x7A, 9);
        }
        Chara.Info?.Inc16(0x68);
    }

    /// <summary>FUN_020784E4(deck, pct): current HP (+0x18) ≤ (s16)(max HP (+0x16)·pct / 100).</summary>
    private bool LowHp(int pct)
    {
        if (_deck?.Current is not { } k) return false;
        short lim = (short)((short)k.MaxHp * pct / 100);
        return (short)k.Hp <= lim;
    }

    /// <summary>FUN_02158B20 after the gauge level: event 0xB, object +0x12 + 1.</summary>
    private void AbilityFrameEnd()
    {
        Chara.Ability.Fire(0xB);                                                            // 0x02158E54
        Chara.Ability.Tick();                                                               // chara +0x142
    }
}
