namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// Joins one fighter's parts the way the battle character work does in the original (chara work 0x1F0): the
/// movement character (<see cref="BattleCharacter"/>), the combat fields (<see cref="BattleFighterCombat"/>,
/// sharing the collision object and its move object), the attacks (<see cref="BattleAttack"/>, FUN_02159D7C) and
/// the damage reactions (<see cref="BattleHitReaction"/>, FUN_0215A978). It implements the hooks each part calls.
///
/// The KO / pit / koma-switch states are in BattleFighterLink.Ko.cs; the deck callback FUN_021574CC (codes 1 and 4)
/// is <see cref="Request"/>.
/// The states 0x11 / 0x12 (status 0x12 / 0x20 after damage), 0x14 (hit while held) and 0x15 (FUN_0215C278) are in
/// this file.
/// </summary>
public sealed partial class BattleFighterLink : IBattleCharaHooks, IBattleFighterHooks, IBattleDeckHook, IBattleGuardHooks
{
    private BattleGuard? _guard;
    /// <summary>The guard (FUN_0215E9A0 / state 3 0x0215EAEC, BattleGuard.cs).</summary>
    public BattleGuard GuardState => _guard ??= new BattleGuard(Chara, Combat.Col, this);
    private readonly BattleScene.Fighter _f;
    private readonly BattleAttack _attack;
    private readonly BattleHitReaction _reaction;
    private readonly BattleDeck? _deck;
    private readonly Action<int, int> _se;
    private readonly Action<BattleCharacter> _attackRun, _damageRun;
    private readonly Action<BattleCharacter> _attackExit, _damageExit;
    private readonly Action<BattleCharacter> _status12, _status12Exit, _status20, _status20Exit, _held, _heldExit, _state15, _state15Exit;
    /// <summary>CharaData +0x1C1: the character may be shown (FUN_0215F3C0; FUN_0215F3E0 sets 1).</summary>
    private bool _shown1C1 = true;
    /// <summary>Chara +0x1E8 / +0x1E9 as state 0x14 uses them (the movement and KO states keep their own copies).</summary>
    private sbyte _held1E8;
    private byte _held1E9;

    public BattleCharacter Chara { get => Combat.Chara!; set => Combat.Chara = value; }
    public BattleFighterCombat Combat { get; }
    public int Player { get; }
    /// <summary>Raised when the player is out (state 0x1B: every koma down and the rules take it out).</summary>
    public event Action<BattleFighterLink>? Ko;
    public bool KnockedOut { get; private set; }
    /// <summary>Chara +0x1CC: the index of the battle koma in play (deck callback codes 1 / 4).</summary>
    public int KomaIndex { get => Combat.Koma1CC; private set => Combat.Koma1CC = value; }

    public BattleFighterLink(int player, BattleScene.Fighter f, BattleHitObject col, BattleAttackTable table,
        sbyte[] stunByState, uint[] reactionMotions, sbyte[] heavierReaction, BattleDeck? deck, Action<int, int> se)
    {
        Player = player;
        _f = f;
        _deck = deck;
        _gaugeLevelSeen = (byte)(deck?.GaugeLevel ?? 0);                         // 0x021586D0 at 0x0215893C: the level it starts with is not news
        _se = se;
        Combat = new BattleFighterCombat { Col = col, Koma1CC = deck?.Current?.Index ?? 0 };   // 0x02156A38: CharaData +0x174 +0x16
        _attack = new BattleAttack(table, this);
        _reaction = new BattleHitReaction(this, stunByState, reactionMotions, heavierReaction);
        // the slot compares states by identity (function pointers in the original), so the delegates are cached
        _attackRun = _ => _attack.Run(Combat);
        _attackExit = _ => { _deck?.CancelPending(); ShotSlotsClear?.Invoke(); BattleAttack.Exit(Combat); };   // 0x0215A6AC: FUN_02078A70, FUN_021585B8
        _damageRun = _ =>
        {
            if ((Chara.Slot.StateFlags & 1) == 0) ClearStatusIf(0, 0x11);       // 0x0215AF34 first frame: FUN_021590FC(chara, 0, 0x11)
            _reaction.RunDamage(Combat);
        };
        _damageExit = _ => _reaction.ExitDamage(Combat);
        InitKoStates();
        if (deck is not null) deck.Hook = this;
        _status12 = _ => Status12();
        _status12Exit = _ => ClearStatus1(0x12);                               // 0x0215BE20: FUN_021590FC(chara, 1, 0x12)
        _status20 = _ => Status20();
        _status20Exit = _ => Status20Exit();
        _held = _ => HeldHit();
        _heldExit = _ => HeldHitExit();
        _state15 = _ => State15();
        _state15Exit = static _ => { };                                        // 0x0215C35C: bx lr
    }

    /// <summary>Copy the movement character's fields into the combat block (the same chara work in the original).</summary>
    private void SyncIn()
    {
        var c = Chara;
        Combat.Input = c.Input.Bits;
        Combat.Status88 = c.Status0;
        Combat.StatusA0 = c.Status1;
        Combat.Enabled = c.Active;
        Combat.StateId = c.Slot.Id;
        Combat.Received106 = (ushort)c.Value106;                                 // chara +0x106 (cleared by FUN_0215D53C)
        Combat.GuardGauge = c.Counter102;                                        // chara +0x102
        LinkAbility();                                                           // chara +0x130 (BattleFighterLink.Ability.cs)
    }

    private void SyncOut()
    {
        Chara.Value106 = (short)Combat.Received106;
        Chara.Counter102 = Combat.GuardGauge;
    }

    // ---- IBattleCharaHooks (called by BattleCharacter) ----
    public bool TryAttack(BattleCharacter c, int kind)
    {
        SyncIn();
        bool started = _attack.TryStart(Combat, kind);                                 // FUN_02159D7C
        SyncOut();
        return started;
    }
    public bool TryGuard(BattleCharacter c) => GuardState.TryStart();
    public bool TryGrip(BattleCharacter c) => TryBounce();                         // FUN_0215E470 (BattleFighterLink.Grip.cs)
    public bool TryWall(BattleCharacter c) => TryHang();                           // FUN_0215E534 (BattleFighterLink.Grip.cs)
    public void AbilityEvent(BattleCharacter c, int n) => c.Ability.Fire(n);         // FUN_0215FC78(chara +0x130, n)
    public void Effect(BattleCharacter c, int id, int flag) => SpawnEffect((uint)id, flag != 0);           // FUN_0215F6E4

    /// <summary>FUN_02156DDC before the states: FUN_0215C278 (state 0x15) / FUN_0215C360 (pit) / FUN_0215A978 (damage).
    /// (FUN_0215C278 / FUN_0215C360 call FUN_0206C650 first: <see cref="ResetGenerators()"/>.)</summary>
    public void BeforeStates(BattleCharacter c)
    {
        // FUN_02156DDC (state ≠ 0x1B): deck +0x5F3 / +0x5F5 / +0x5F6 = chara +0x76 / +0x74 / +0x75 (the controller's touch,
        // so a CPU's virtual pointer too), then FUN_02077BB4 by chara +0x6C bit 0x4000 (1) / 0x8000 (2)
        _deck?.ApplyInput(c.Input.TouchHeld, c.Input.TouchX, c.Input.TouchY, (int)c.Input.Bits);
        SyncIn();
        StatusStarts();                                                          // FUN_02158B20: FUN_02158ED0 from collision +0x173 / +0x172
        AbilityFrameStart();                                                     // FUN_02158B20: event 9, status ticks, rate +0x184 / +0x186
        GaugeLevelFeedback();                                                    // FUN_02158B20 (gauge level, event 0xB, +0x142, +0xE0)
        _reaction.Check15(Combat, (Combat.Col.Flags78 & 0x10000000) != 0);   // FUN_0215C2E0
        _reaction.CheckPit(Combat);
        _reaction.Update(Combat, hitStop: false);
        SyncOut();
    }
    /// <summary>chara +0xDF: the gauge level seen last frame (FUN_02158B20; the character's creation 0x021586D0 copies deck +0x5CD).</summary>
    private byte _gaugeLevelSeen;

    /// <summary>The gauge-level part of FUN_02158B20: when deck +0x5CD rose above chara +0xDF, effect 0x220008 on the
    /// character (FUN_0215F6E4(chara, id, 1)) and SE 0x7A/10; then +0xDF = the level (FUN_021607C0 records it in the
    /// BattleCharaInfo statistics). The ability events and the attack rate are in
    /// BattleFighterLink.Ability.cs, the status starts and ticks in BattleFighterLink.Status.cs.</summary>
    private void GaugeLevelFeedback()
    {
        if (_deck is not null)
        {
            byte level = (byte)_deck.GaugeLevel;
            if (_gaugeLevelSeen < level)
            {
                SpawnEffect(0x220008, attached: true);
                _se(0x7A, 10);
            }
            _gaugeLevelSeen = level;
            Chara.Info?.ComboLevel(level);                                       // FUN_021607C0(+0x1A4, +0xDF)
        }
        AbilityFrameEnd();                                                       // event 0xB, +0x142 + 1
        if (_buzzE0 != 0) _buzzE0--;                                             // FUN_02158B20 end: +0xE0 − 1
    }

    /// <summary>FUN_02157494: states requested with flag 0x10 (attack, damage, KO …) lock the koma in play; a touch on another
    /// battle koma is then refused and tried again every frame (FUN_02076510). Empty until 2026-12-29.</summary>
    public void SetEntryLock(BattleCharacter c, bool locked)
    {
        if (_deck?.Current is not { } k) return;
        if (locked) k.Flags |= BattleDeckKoma.FlagLocked;
        else k.Flags &= ~BattleDeckKoma.FlagLocked;
    }
    /// <summary>FUN_0215D2E4 with +0x1E6 == 3 (guard released): the motion's vfunc 0xFC (0x0201C06C) leaves the guard
    /// motion's loop for its last part.</summary>
    public void LandingMotion3(BattleCharacter c) { if (_f.Sprite.NextMarker()) _f.Evaluate(); }

    // ---- IBattleFighterHooks (called by the attack / damage code) ----
    public void RequestState(BattleFighterCombat c, byte id, BattleFighterState state)
    {
        switch (state)
        {
            case BattleFighterState.Attack: Chara.Request(id, _attackRun, _attackExit, 0x10); break;
            case BattleFighterState.Damage: Chara.Request(id, _damageRun, _damageExit, 0x10); break;
            case BattleFighterState.Ko:                                          // FUN_0215C690
                EnterKo();
                Chara.Request(id, _koDown!, null, 0x10);
                break;
            case BattleFighterState.Pit:                                         // FUN_0215C360
                ResetGenerators();                                               // FUN_0206C650(**(chara +0x1A0)) first
                EnterKo();
                World?.HoldCamera(Player, true);                                 // +0x2E |= 1 if followed (after FUN_0215C050)
                if (World?.BattleActive == true) Chara.Request(id, _pit!, _pitExit, 0x10);
                else Chara.Request(id, _pitNoRules!, _pitExit, 0x10);
                break;
            case BattleFighterState.Status12: Chara.Request(id, _status12, _status12Exit, 0x10); break;
            case BattleFighterState.Status20:
                _f.Sprite.Stop();                                                // 0x0215B0EC: FUN_0215F2D8(CharaData, 0), after the colour 0x20
                Chara.Request(id, _status20, _status20Exit, 0x10); break;
            case BattleFighterState.HeldHit: Chara.Request(id, _held, _heldExit, 0x10); break;
            case BattleFighterState.State15:                                     // FUN_0215C278
                ResetGenerators();                                               // FUN_0206C650 before the request
                Chara.Request(id, _state15, _state15Exit, 0x10);
                break;
        }
    }
    public void RestartState(BattleFighterCombat c) => Chara.Slot.StateFlags = 0;
    /// <summary>FUN_021585B8 → FUN_0215857C on the character's note track (the scene's shot slots).</summary>
    public Action? ShotSlotsClear { get; set; }
    public void ClearShotSlots(BattleFighterCombat c) => ShotSlotsClear?.Invoke();
    public bool FirstFrame(BattleFighterCombat c) => Chara.Slot.FirstFrame();
    public void SetMotion(BattleFighterCombat c, uint motion) => Chara.SetMotion((int)motion);
    public bool MotionEnded(BattleFighterCombat c) => _f.NoteTrackMotionEnded;
    public bool MotionPlaying(BattleFighterCombat c) => !_f.NodeMotionFinished;
    public byte NoteInputFlags(BattleFighterCombat c) => _f.Notes.Branch?.InputFlags ?? 0;   // note track +0xA1
    public bool TryFall(BattleFighterCombat c) => Chara.CheckFall();
    public void Stand(BattleFighterCombat c) => Chara.Land();
    public void Walk(BattleFighterCombat c) => Chara.Move(c.Walk, c.WalkTurns);                // 0x0215A2FC: FUN_0215EFC0(chara, +0xCC, +0xF6)
    public void SetFacing(BattleFighterCombat c, bool left) => _f.SetFacing(left);              // FUN_02083950(obj, left)
    public int Facing(BattleFighterCombat c) => _f.FacingLeft ? 1 : 0;                         // FUN_0215A864: node +0x48
    /// <summary>FUN_0215F334: shown only while CharaData +0x1C1 is set.</summary>
    public void SetVisible(BattleFighterCombat c, bool visible) => ShowNode(_shown1C1 && visible);
    /// <summary>FUN_0215F364(CharaData entry, on): the node's vfunc 0xD8, and its task sleeps (FUN_020282F4) or wakes (FUN_02028330), with
    /// what that does to its motion: <see cref="BattleScene.Fighter.ClockSleeps"/>.</summary>
    private void ShowNode(bool on)
    {
        _f.Sprite.Visible = on;
        _f.Paused = !on;
    }
    public void SetShown(BattleFighterCombat c, bool shown) => SetShown(shown);
    public void SetObjectFlags(BattleFighterCombat c, uint bits, bool on)
    {
        if (on) _f.Col3C |= bits;                                                // FUN_0207CE7C
        else _f.Col3C &= ~bits;                                                  // FUN_0207CEC8
    }
    public void SetLandStep(BattleFighterCombat c, sbyte step) => Chara.LandStep = step;
    public void SetUpsideDown(BattleFighterCombat c, bool on)
    {
        if (_f.Sprite.FlippedV == on) return;
        _f.Sprite.FlippedV = on;
        if (_f.Col is { } col) col.FlippedV = on;                                // node +0x49, read by the joint 0x02082780
        _f.ColProps?.Reflip();
    }
    /// <summary>The help type: CharaData (chara +0x1A0 → +0x174 → +0) +0x8C, stored by FUN_02074728 at 0x02074758 from
    /// CharaData_Create's first argument, which FUN_0215F578 takes from CharaData entry +0x15 = the koma's +8
    /// (FUN_0215F3E0 → FUN_0215F540). So it is the current battle koma's CharaData type.</summary>
    public int HelpType(BattleFighterCombat c) => _f.Koma.CharaType;
    public bool DeckCanUseHelp(BattleFighterCombat c) => _deck?.TakeLevels(1) ?? false;

    /// <summary>FUN_020783B8 → FUN_02078488(current koma, −damage): HP +0x18 clamped to 0..+0x16; false when it is 0.</summary>
    public bool DeckDamage(BattleFighterCombat c, int damage)
    {
        if (_deck?.Current is not { } k) return true;
        k.Hp = (short)Math.Min(Math.Max(0, k.Hp - damage), k.MaxHp);
        return k.Hp != 0;
    }
    public void DeckGauge(BattleFighterCombat c, int delta) => _deck?.AddGauge(delta);
    /// <summary>FUN_020783CC → FUN_02078488(current koma, delta).</summary>
    public void DeckHeal(BattleFighterCombat c, int delta)
    {
        if (_deck?.Current is not { } k) return;
        k.Hp = Math.Min(Math.Max(0, k.Hp + delta), k.MaxHp);
    }
    public void DeckMark(BattleFighterCombat c, int flag) { if (_deck?.Current is { } k) k.Flags |= flag; }
    public void DeckCancelPending(BattleFighterCombat c) => _deck?.CancelPending();
    public void DeckNextKoma(BattleFighterCombat c) => _deck?.NextBattleKoma(true, true);
    public void OthersGauge(BattleFighterCombat c, int delta) => GaugeToOthers?.Invoke(delta);
    /// <summary>Set by the scene: FUN_020781E4 on the other players' decks (battle +0x118).</summary>
    public Action<int>? GaugeToOthers { get; set; }
    /// <summary>Set by the scene: <see cref="BattleCamera.Quake"/>.</summary>
    public Action<short, byte, byte>? CameraQuake { get; set; }
    public void Quake(BattleFighterCombat c, short frames, byte ax, byte ay) => CameraQuake?.Invoke(frames, ax, ay);
    public void ResetDash(BattleFighterCombat c) => Chara.ResetDashDetector();
    public void ArmedEffect(BattleFighterCombat c, sbyte index) => OwnEffect?.Invoke(index);
    /// <summary>Set by the scene: the effect record of the character's chr/effect file (BattleScene.CharacterNotes.cs).</summary>
    public Action<int>? OwnEffect { get; set; }
    public void AfterStates(BattleCharacter c) => Combat.SpecialReady = false;
    public void PlaySe(int arc, int n) => _se(arc, n);

    // ---- IBattleGuardHooks ----
    public void DeckGauge(int delta) => _deck?.AddGauge(delta);                                            // FUN_020781E4
    public bool DeckCanAfford(int delta) => _deck is { } d && (d.Gauge + delta >= 0 || (sbyte)d.GaugeLevel >= 1);   // FUN_020782AC / FUN_020782F4
    public void Effect(BattleCharacter c, uint id) => SpawnEffect(id, true);                               // FUN_0215F6E4(chara, id, 1)
    public void Flash(BattleCharacter c, int code) { if (code < 0) _f.ClearHsv(); else _f.SetHsv(code); }  // FUN_0215D6A0 (display only)
    public void ResetGenerators(BattleCharacter c) => ResetGenerators();
    public void ResetGenerators(BattleFighterCombat c) => ResetGenerators();
    /// <summary>FUN_0206C650(**(chara +0x1A0)): the scene destroys the current koma's GN effects.</summary>
    private void ResetGenerators() => World?.ResetGenerators(Player);

    /// <summary>FUN_02156F48: the character task while another player's hit-stop freezes this one.</summary>
    public void HitStopFrame()
    {
        if (Chara.Slot.Id == 0x1B) return;
        SyncIn();
        _reaction.Update(Combat, hitStop: true);
        SyncOut();
    }
    public void Effect(BattleFighterCombat c, uint id) => SpawnEffect(id, true);                           // FUN_0215F6E4(chara, id, 1)
    public void Effect(BattleFighterCombat c, uint id, bool attached) => SpawnEffect(id, attached);        // FUN_0215F6E4(chara, id, flag)
    public void RandomEffect(BattleFighterCombat c, uint id) => RandomEffect(id);                           // FUN_0215B348
    public void SetColour(BattleFighterCombat c, int code) => _f.SetHsv(code);                             // FUN_0215B2B0
    public void ClearColour(BattleFighterCombat c) => _f.ClearHsv();
    /// <summary>The element SE bytes (<see cref="BattleHitReaction.ElementSe"/>).</summary>
    public byte[]? ElementSe { get => _reaction.ElementSe; set => _reaction.ElementSe = value; }

    // ---- IBattleDeckHook: FUN_021574CC (deck +0x5E8 with the chara at +0x5EC) ----
    /// <summary>The deck callback FUN_021574CC. Its result starts at 1 (uVar10) and only codes 2, 8, 0xB and 0xC can
    /// return 0. Code 1 (switched to a koma): FUN_02157328 swaps the character (the scene's
    /// <see cref="IBattleKoWorld.SwapCharacter"/>), SE 0x7A/0x36 unless in state 0xB, +0x1CC = index. Code 2: 1 when chara
    /// +0xDE bit 0 or status slot 1 = 0x18 (FUN_02159950), else 0. Code 4 (the koma in play touched, or another one lined up): +0xD1 = 1,
    /// +0x1CC = index. Code 7 (support call): the statistics counter 0x1C and the support object (BattleFighterLink.Support.cs).
    /// Code 8: 1 when +0xDE bit 1, status 0x19 (FUN_02159970), state &gt; 0x16, airborne with a support whose data +0x1B
    /// ≠ 2, a support object (+0x1AC) or help object (+0x1B0, never set); else 0. Code 10: the support's target. Code 0xB: 0 unless
    /// chara +0x1EB (Battle_CharaCreate argument word 7 = player == local); then the buzzer SE 0x78/2 at most every
    /// 0x10 frames (+0xE0). Code 0xC: 0 in states 8 / 0x17 / 0x18 / 0x19, else 1 — this gates the in-play HP regain
    /// and gauge of FUN_02077D40. All other codes return 1. (Corrected 2026-11-18: unhandled codes returned 0, so the
    /// koma in play never regained HP or gauge.)</summary>
    public int Request(BattleDeck deck, int code, BattleDeckKoma? koma, int a, int b)
    {
        switch (code)
        {
            case 1:
                if (koma is not null) World?.SwapCharacter(Player, koma);
                BattleHitReaction.ReleaseHold(Combat);                           // FUN_0215C050
                foreach (short st in (ReadOnlySpan<short>)[0xC, 0xE, 0xF, 0x23, 0x24]) ClearStatusIf(0, st);   // FUN_02157328 0x02157370..0x021573B0
                Chara.Info?.Count(0x1B);                                         // FUN_02157908(+0x1A4, 0x1B)
                if (b != 0) Chara.Info?.Inc16(0x3E);                             // param_5 ≠ 0 → info +0x3E
                if (a == 0) Chara.Info?.Inc16(0x52);                             // index 0 → info +0x52
                Chara.Ability.ResetNoSwitch();                                   // FUN_0215FCAC(+0x130)
                if (Chara.Slot.Id != 0xB) _se(0x7A, 0x36);
                KomaIndex = a;
                return 1;
            case 4:
                Combat.SpecialReady = true;                                      // +0xD1 = 1
                KomaIndex = a;
                return 1;
            case 2:
                if ((GuardState.Flags0DE & 1) != 0) return 1;
                return Chara.Status1 == 0x18 ? 1 : 0;                            // FUN_02159950
            case 7:                                                              // support koma called
                Chara.Ability.ResetNoSwitch();                                   // FUN_0215FCAC(+0x130), first in case 7
                Chara.Info?.Count(0x1C);                                         // FUN_02157908(+0x1A4, 0x1C)
                CallSupport(koma, a, b);                                         // FUN_02168CF4 … (BattleFighterLink.Support.cs)
                return 1;                                                        // uVar10 = 1 (the caller ignores it)
            case 8:
                if ((GuardState.Flags0DE & 2) != 0) return 1;
                if (Chara.Status1 == 0x19) return 1;                             // FUN_02159970
                if ((sbyte)Chara.Slot.Id > 0x16) return 1;
                return SupportRefusal(koma);                                     // data +0x1B / +0x1AC / +0x1B0 (Support.cs)
            case 10:
                SupportTarget(a);                                                // chara +0x1E5 / support +0x33
                return 1;
            case 9:
                Chara.Ability.ResetNoSwitch();                                   // FUN_0215FCAC(+0x130)
                return 1;
            case 0xB:
                if (Chara.Info is null) return 0;                                // chara +0x1EB: the same "local" byte as +0x1E
                if (_buzzE0 < 1) { _buzzE0 = 0x10; _se(0x78, 2); }
                return 1;
            case 0xC:
                return Chara.Slot.Id is 8 or 0x17 or 0x18 or 0x19 ? 0 : 1;
        }
        return 1;
    }

    /// <summary>chara +0xE0: the deck buzzer's cooldown (set by code 0xB, counted down at the end of FUN_02158B20).</summary>
    private sbyte _buzzE0;

    // ---- states 0x11 / 0x12 / 0x14 / 0x15 (ov06) ----

    /// <summary>FUN_0215F3C0(CharaData, n): +0x1C1 = n, the character shown (1) or hidden (0) (<see cref="ShowNode"/>).</summary>
    private void SetShown(bool shown)
    {
        _shown1C1 = shown;
        ShowNode(shown);
    }

    /// <summary>FUN_021590FC(chara, 1, id) (see <see cref="ClearStatusIf"/>).</summary>
    private void ClearStatus1(short id) => ClearStatusIf(1, id);

    /// <summary>State 0x11, 0x0215BDF0 (requested after damage while status 1 = 0x12, motion 0xB): stays while
    /// FUN_021598F0 (+0xA0 == 0x12), then fall (FUN_0215DEC8) or stand (FUN_0215D2E4).</summary>
    private void Status12()
    {
        if (Chara.Status1 == 0x12) return;
        if (!Chara.CheckFall()) Chara.Land();
    }

    /// <summary>State 0x12, 0x0215BE34: stays while FUN_021599F0 (+0xA0 == 0x20), then fall or stand.</summary>
    private void Status20()
    {
        if (Chara.Status1 == 0x20) return;
        if (!Chara.CheckFall()) Chara.Land();
    }

    /// <summary>Exit 0x0215BE64: the CharaData colour cleared (entry +4: +0x5C = 0, +0x54 = −1), FUN_0215F2D8(CharaData,
    /// 1) (the motion's vfunc 0x6C: it goes on), then FUN_021590FC(chara, 1, 0x20).</summary>
    private void Status20Exit()
    {
        _f.ClearHsv();
        _f.Sprite.ClearEnded();
        ClearStatus1(0x20);
    }

    /// <summary>State 0x14 (hit while held), 0x0215C090. Entry: motion 0xF, +0x1E8 = +0x1E9 = 0. Frames 9..0x11 (after
    /// the increment) read the escape input: Up (1) → 1, forward (FUN_0215A824) → 2, back (FUN_0215A880) → 3, needing
    /// one of the bits 0xD. At 0x12: move +0x34 bit 0x200 off (FUN_0215C070(obj, 0)) and the escape velocity (1: input
    /// vy 0xF500; 2: input vx 0xC00 facing right / 0xF400 facing left; 3: the opposite). At 0x1C: v = 0, shown again
    /// (FUN_0215F3C0(CharaData, 1)), 10 invincible frames (+0xCE), then fall or stand.</summary>
    private void HeldHit()
    {
        var m = Combat.Move;
        if (Chara.Slot.FirstFrame())                                            // FUN_0215B158
        {
            Chara.SetMotion(0xF);
            _held1E8 = 0;
            _held1E9 = 0;
        }
        if (_held1E8 == 0x12)
        {
            m.Flags &= ~0x200u;
            bool left = Facing(Combat) != 0;                                     // FUN_0215B62C
            switch (_held1E9)
            {
                case 1: m.InVy = unchecked((short)0xF500); break;
                case 2: m.InVx = left ? unchecked((short)0xF400) : (short)0xC00; break;
                case 3: m.InVx = left ? (short)0xC00 : unchecked((short)0xF400); break;
            }
            _held1E8++;
            return;
        }
        if (_held1E8 == 0x1C)
        {
            m.Vx = m.Vy = 0;
            SetShown(true);
            Combat.Invincible = 10;
            if (!Chara.CheckFall()) Chara.Land();
            return;
        }
        _held1E8++;
        if (_held1E8 < 9 || _held1E8 > 0x11) return;
        SyncIn();
        uint input = Combat.Input;
        if ((input & 0xD) == 0) return;
        if ((input & 1) != 0) _held1E9 = 1;
        if (_attack.Forward(Combat)) _held1E9 = 2;
        if (_attack.Backward(Combat)) _held1E9 = 3;
    }

    /// <summary>Exit 0x0215C23C: move +0x34 bit 0x200 off, v = 0, shown (FUN_0215F3C0(CharaData, 1)).</summary>
    private void HeldHitExit()
    {
        var m = Combat.Move;
        m.Flags &= ~0x200u;
        m.Vx = m.Vy = 0;
        SetShown(true);
    }

    /// <summary>State 0x15, 0x0215C2F8: entry motion 0xB (FUN_0207D180 first when collision +0x40 has bits 6: the grip's
    /// kind-2 joint, BattleMapGrip.cs); stays while FUN_0215C2E0 (collision +0x78 bit 0x10000000), then fall or stand.
    /// Exit 0x0215C35C does nothing.</summary>
    private void State15()
    {
        if (Chara.Slot.FirstFrame())
        {
            if ((Combat.Col.Flags40 & 6) != 0) Joints?.Detach(Combat.Col);        // FUN_0207D180
            Chara.SetMotion(0xB);
        }
        if ((Combat.Col.Flags78 & 0x10000000) != 0) return;
        if (!Chara.CheckFall()) Chara.Land();
    }
}
