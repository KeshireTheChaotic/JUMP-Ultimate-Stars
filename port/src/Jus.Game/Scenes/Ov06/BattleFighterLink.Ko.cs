namespace Jus.Game.Scenes.Ov06;

/// <summary>What the KO states need from the battle (battle work 0x02172960, the rules, the camera).</summary>
public interface IBattleKoWorld
{
    /// <summary>Battle work +0xC8: the rules are active.</summary>
    bool BattleActive { get; }
    /// <summary>Rules +4 bit 0x10 (stock init FUN_0214FDB4): a KO'd koma does not recover.</summary>
    bool NoRecover { get; }
    /// <summary>FUN_02150318: rules 3 / 7.</summary>
    bool SuddenDeath { get; }
    /// <summary>FUN_0215CE28(chara, fell): the KO bookkeeping (scores, KO demo, dropped points).</summary>
    void Ko(int player, bool fell);
    /// <summary>FUN_0214FD84: true = the player is out.</summary>
    bool Eliminate(int player);
    /// <summary>The score part of FUN_0215CA44 (FUN_0215CC04/CC2C(player, −(n + 1))).</summary>
    void SelfKo(int player, bool hasKomaLeft);
    /// <summary>FUN_02157024: back to the start position (chara +0x1C4/+0x1C8, speed 0) and facing (+0x1EA).</summary>
    void Respawn(int player);
    /// <summary>FUN_02152028: the camera follows the next player.</summary>
    void CameraNext();
    /// <summary>Chara +0x1EB: the player is driven by this console's pad.</summary>
    bool Local(int player);
    /// <summary>FUN_02157328: the character becomes the koma's (sprite, motions, notes, params), keeping its
    /// position, facing and motion number (≤ 0x17).</summary>
    void SwapCharacter(int player, BattleDeckKoma koma);
}

/// <summary>
/// The KO, pit and koma-switch states of the battle character (ov06):
/// <list type="bullet">
/// <item>0x18 "down" 0x0215C704 (requested by FUN_0215C690 when the HP is gone): the KO bookkeeping
/// (FUN_0215CE28), the koma is marked down (FUN_02078564), the elimination check FUN_0215CCD4, then the down
/// counter FUN_0215C824 until the character lies still.</item>
/// <item>0x18 "wait" 0x0215CA44: switch to the next koma that is not down (FUN_02078660) → 0x19; when none is
/// left, the score penalty and the whole deck refills (FUN_020785B8(deck, 100)), or in sudden death the current
/// koma just gets up again.</item>
/// <item>0x19 "switch in" 0x0215CC54 / exit 0x0215CCB0: wait the down timer +0x110, motion 0x17, then stand or
/// fall; on exit the body collides again and there are 0x28 invincible frames.</item>
/// <item>0x17 "pit" 0x0215C488 (rules active) / 0x0215C5D4 (not), exit 0x0215C664: KO with HP 0, 0x21 frames,
/// then respawn at the start position → 0x18 "wait".</item>
/// <item>0x1B "out" 0x0215CD2C → 0x0215CD84: every koma down, the camera button cycles the followed player.</item>
/// </list>
/// The counter +0x1E8 and the flag +0x1E7 are kept here (the movement states use their own copy of +0x1E8; the
/// KO states always set it on entry). Not translated: effects (0x21000F, 0x210010, 0x230017 + SE 0x7A/0x55 for
/// the ability bits), the drop effects FUN_0215D258, the KO popups FUN_0215F744, the result statistics
/// (FUN_0215AED0), the camera-player bit DAT_02172968 +0x2E, FUN_02161888 (respawn marker), FUN_0206C650 (node
/// motion reset), FUN_0207D418 (grab release), FUN_02087724 (communication).
/// </summary>
public sealed partial class BattleFighterLink
{
    /// <summary>Collision object +0x3C bits set by FUN_0207CE7C / cleared by FUN_0207CEC8 on the character's object:
    /// the names are ours (0x10000000 is set while KO'd / held and cleared at the end of the get-up roll, 0x20000000 while
    /// lying down). FUN_0207CE7C also writes the bits into the engine nodes; what they filter is the collision engine's
    /// part (BattleColEngine), not this file's.</summary>
    public const uint NoHurt = 0x10000000, NoBody = 0x20000000;

    public IBattleKoWorld? World { get; set; }
    private sbyte _ko1E8;
    private bool _ko1E7;
    private Action<BattleCharacter>? _koDown, _koWait, _switchIn, _switchInExit, _pit, _pitNoRules, _pitExit, _out;

    private void InitKoStates()
    {
        _koDown = _ => KoDown();
        _koWait = _ => KoWait();
        _switchIn = _ => SwitchIn();
        _switchInExit = _ => { _f.Col3C &= ~NoBody; Combat.Invincible = 0x28; };   // 0x0215CCB0
        _pit = _ => Pit();
        _pitNoRules = _ => PitNoRules();
        _pitExit = _ => { };                                                    // 0x0215C664: camera bit only
        _out = _ => Out();
    }

    /// <summary>The ids of the KO states (for the scene: a fighter in them is not a hit target).</summary>
    public bool InKoState => Chara.Slot.Id is 0x17 or 0x18 or 0x19 or 0x1B;

    private bool Grounded => (Combat.Col.Flags78 & BattleStageCollision.Grounded) != 0;    // FUN_0215BA28
    private bool InPit => (Combat.Col.Flags78 & BattleStageCollision.InPit) != 0;         // FUN_0215AEA0

    /// <summary>FUN_0215C690 / FUN_0215C360 before the request: invincibility off, attacks pass through.</summary>
    private void EnterKo() => _f.Col3C |= NoHurt;

    /// <summary>FUN_0215B520: +0x110 clamped to 0x18..0xB4.</summary>
    private void SetDownTimer(int v) => Combat.DownTimer = (short)Math.Clamp(v, 0x18, 0xB4);

    /// <summary>State 0x18, 0x0215C704.</summary>
    private void KoDown()
    {
        if (Chara.Slot.FirstFrame())
        {
            bool fx = false;
            if ((Chara.AbilityBits & 0x80) != 0 && (_deck?.RaiseMaxHp(0x400) ?? false)) fx = true;
            if ((Chara.AbilityBits & 0x8000) != 0 && (_deck?.AddLevels(1) ?? false)) fx = true;
            if (fx) _se(0x7A, 0x55);                                              // + effect 0x230017
            _ko1E8 = 0;
            Chara.Counter102 = 0;                                                 // FUN_0215EF48
            _deck?.MarkCurrentDown(World?.NoRecover ?? false);
            World?.Ko(Player, fell: false);                                       // FUN_0215CE28(chara, 0)
            if (CheckOut()) return;
        }
        if (DownCounter()) Chara.Request(0x18, _koWait!, null, 0x10);
    }

    /// <summary>FUN_0215CCD4: no koma left and the rules take the player out → FUN_0215CD2C.</summary>
    private bool CheckOut()
    {
        if (_deck is null || _deck.NextBattleKoma(false, false) || World?.Eliminate(Player) != true) return false;
        _deck.MarkAllDown();                                                      // FUN_0207858C
        _f.Col3C |= NoBody;
        Chara.SetMotion(0xF);
        Chara.Request(0x1B, _out!, null, 0x10);
        if (!KnockedOut) { KnockedOut = true; Ko?.Invoke(this); }
        return true;
    }

    /// <summary>FUN_0215C824, the down / respawn counter on +0x1E8: 0 lie down (motion 0xC; airborne: motion 0x10
    /// and 0x5A, waiting for the floor), 0x2D get-up motion 0xF with no body contact, 0x55 done (true) unless in a
    /// pit; in a pit 0x5B…0x7C, then respawn and 0x2D.</summary>
    private bool DownCounter()
    {
        if (_ko1E8 < 0x56 && !Grounded)
        {
            Chara.SetMotion(0x10);
            _ko1E8 = 0x5A;
        }
        int c = _ko1E8;
        switch (c)
        {
            case 0x2D:
                Chara.SetMotion(0xF);
                _f.Col3C |= NoBody;
                _ko1E8++;
                return false;
            case 0:
                if (!Grounded) { Chara.SetMotion(0x10); _ko1E8 = 0x5A; return false; }
                Chara.SetMotion(0xC);
                _ko1E8 = 5;
                return false;
            case 5:
                _ko1E8 = 6;
                return false;
            case 0x55:
                if (!InPit) return true;
                _ko1E8 = 0x5B;
                return false;
            case 0x5A:
                if (InPit) { _ko1E8 = 0x5B; return false; }
                if (!Grounded) return false;
                _ko1E8 = 0x2D;
                return false;
            case 0x5B:
                _ko1E8 = 0x5C;
                return false;
            case 0x7C:
                World?.Respawn(Player);                                           // FUN_02157024 (+ FUN_02161888)
                _ko1E8 = 0x2D;
                return false;
        }
        _ko1E8++;
        return false;
    }

    /// <summary>State 0x18, 0x0215CA44.</summary>
    private void KoWait()
    {
        if (Chara.Slot.FirstFrame())
        {
            Chara.LandStep = 0;                                                   // +0x1E6
            Chara.LandingFrames = 0;                                              // +0xDB
            SetDownTimer(0);
            _ko1E8 = 0x55;
            _ko1E7 = true;
        }
        if (!DownCounter()) return;
        if (_deck is null || _deck.NextBattleKoma(true, false))
        {
            Chara.Request(0x19, _switchIn!, _switchInExit, 0x10);
            return;
        }
        if (!_ko1E7) return;
        bool none = !_deck.NextBattleKoma(false, true);
        _ko1E7 = false;
        SetDownTimer(0x3C);
        if (World?.SuddenDeath != true)
        {
            World?.SelfKo(Player, hasKomaLeft: !none);
            _deck.Refill(100);                                                    // FUN_020785B8(deck, 100)
        }
        else if (_deck.Current is { } k) k.Flags &= ~BattleDeckKoma.FlagDown;
    }

    /// <summary>State 0x19, 0x0215CC54.</summary>
    private void SwitchIn()
    {
        if (--Combat.DownTimer >= 0) return;                                      // FUN_0215B53C
        Combat.DownTimer = 0;
        if (Chara.Slot.FirstFrame()) Chara.SetMotion(0x17);
        if (!_f.NodeMotionFinished) return;                                       // FUN_0215BC10
        if (!Chara.CheckFall()) Chara.Land();                                     // FUN_0215DEC8 / FUN_0215D2E4
    }

    /// <summary>State 0x17, 0x0215C488 (rules active).</summary>
    private void Pit()
    {
        if (Chara.Slot.FirstFrame())
        {
            Chara.SetMotion(10);
            Chara.Counter102 = 0;
            if (_deck?.Current is { } k) k.Hp = 0;
            _deck?.MarkCurrentDown(World?.NoRecover ?? false);
            World?.Ko(Player, fell: true);                                        // FUN_0215CE28(chara, 1)
            if (CheckOut()) return;
            _ko1E8 = 0;
        }
        if (_ko1E8++ > 0x20)
        {
            World?.Respawn(Player);
            Chara.SetMotion(0xF);
            _f.Col3C |= NoBody;
            Chara.Request(0x18, _koWait!, null, 0x10);
        }
    }

    /// <summary>State 0x17, 0x0215C5D4 (rules not active): respawn, attacks hit again, stand or fall.</summary>
    private void PitNoRules()
    {
        if (Chara.Slot.FirstFrame())
        {
            World?.Respawn(Player);
            _f.Col3C &= ~NoHurt;
        }
        if (!Chara.CheckFall()) Chara.Land();
    }

    /// <summary>State 0x1B, 0x0215CD84: out of the battle; a local player's D-pad press cycles the camera.</summary>
    private void Out()
    {
        if (Chara.Slot.FirstFrame())
        {
            _ko1E8 = 0;
            _ko1E7 = true;
            // chara +0x76 (the controller's touch byte) = 0: the controller refreshes it every frame (not modelled)
            if (_deck is { } d) { d.TouchDown = false; d.TouchX = d.TouchY = 0; }  // deck +0x5F3 / +0x5F5 / +0x5F6
        }
        if (!DownCounter()) return;
        if (World?.Local(Player) != true) return;
        if ((Chara.Input.Bits & 0xF) == 0) { _ko1E7 = true; return; }
        if (!_ko1E7) return;
        _ko1E7 = false;
        World.CameraNext();
    }
}
