namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The character side of being hit (ov06): FUN_0215A978 (per frame: invincibility blink, taking the frame's damage,
/// KO, the damage request), the damage state 8 (0x0215AF34 / exit 0x0215B174) with its reaction handlers (the
/// table 0x021721A0 by reaction: 0x0215B6A0, 0x0215B72C, 0x0215B7CC, 0x0215B870, 0x0215BA40, 0x0215B68C,
/// 0x0215B568) and their follow-ups, FUN_0215C360 (pit) and FUN_0215C278 (state 0x15).
///
/// The statistics counters 5 (damage state entry), 0x19 and 0x1A (+0x1A4, <see cref="BattleCharaInfo"/>) are counted.
/// The ability-object calls (FUN_0215FCCC/FCE4/FED8/FC78 event 8) go to <see cref="BattleFighterCombat.Ability"/>.
/// The element pre-handlers 0x02172190 (<see cref="ElementFrame"/>) and the element SE 0x021713D8 are translated.
/// FUN_0207CE7C / FUN_0207CEC8 (collision object +0x3C bits 0x10000000 "no hurt" and 0x20000000 "no body") go through
/// <see cref="IBattleFighterHooks.SetObjectFlags"/>: nobody can hit a character that lies on the floor or gets up; the +0x40 bit 0x10000000 of
/// FUN_0215B4A8 is the invincibility one. FUN_0215C2E0 (the state-0x15 condition, collision +0x78 bit 0x10000000)
/// is a parameter of <see cref="Check15"/>.
/// </summary>
public sealed class BattleHitReaction(IBattleFighterHooks hooks, sbyte[] stunByState, uint[] reactionMotions, sbyte[] heavierReaction)
{
    /// <summary>ov06 0x02171488: stun bonus by state id (s8, 32 entries).</summary>
    public const uint StunByStateAddress = 0x02171488;
    /// <summary>ov06 0x021713E8: {motion, motion for element 2} per reaction (2 × u32, 16 rows).</summary>
    public const uint ReactionMotionsAddress = 0x021713E8;
    /// <summary>ov06 0x02171478: the heavier reaction once +0x10E reaches 600 (s8, −1 = none; 16 entries).</summary>
    public const uint HeavierReactionAddress = 0x02171478;

    /// <summary>ov06 0x021713D8: the SE (arc 0x7A) by element, played on the damage state's first frame (u8, 4 entries).</summary>
    public const uint ElementSeAddress = 0x021713D8;
    /// <summary>The bytes at <see cref="ElementSeAddress"/>; null = not loaded (no SE).</summary>
    public byte[]? ElementSe { get; set; }

    /// <summary>The joints (BattleColJoint.cs) for the releases of the pit entry; null = none.</summary>
    public BattleColJoints? Joints { get; set; }

    /// <summary>The battle is running (Battle work +200 / 0xC8).</summary>
    public bool BattleRunning { get; set; } = true;

    /// <summary>FUN_0215A978(chara, hitStop): true when it changed the state.</summary>
    public bool Update(BattleFighterCombat c, bool hitStop)
    {
        if ((c.Flags11D & 2) != 0 && c.Held11C++ > 0x78) ReleaseHold(c);
        if (c.StateId == 0x17) return false;
        var col = c.Col;
        if ((col.Flags78 & BattleStageCollision.InPit) != 0) return false;     // FUN_0215AEA0
        if (c.Invincible != 0)
        {
            if (!hitStop) c.Invincible--;
            hooks.SetVisible(c, (c.Blink++ & 1) != 0);
            if (c.Invincible == 0)
            {
                col.Flags40 &= ~0x10000000u;                                 // FUN_0215B4A8(obj, 0)
                hooks.SetVisible(c, true);
            }
            else col.Flags40 |= 0x10000000;
            hooks.SetObjectFlags(c, BattleFighterLink.NoHurt, false);         // FUN_0207CEC8(col, 0x10000000)
            return false;
        }
        if (!BattleRunning) return false;
        if ((col.Flags40 & 0x10) == 0)
        {
            if (c.StateId == 8) return false;
            if (c.DamageGauge != 0)
            {
                c.DamageGauge -= 2;
                if (c.DamageGauge < 0) c.DamageGauge = 0;
            }
            return false;
        }
        if (c.StateId == 0x18) hooks.SetObjectFlags(c, BattleFighterLink.NoHurt, true);   // FUN_0207CE7C(col, 0x10000000)
        c.Reaction = col.Reaction;
        if ((c.Flags11D & 2) != 0)                                          // hit while armed (note command 9)
        {
            hooks.ResetGenerators(c);                                        // FUN_0206C650(**(chara +0x1A0)) (0x0215A978)
            if (c.Held11B != -1) hooks.ArmedEffect(c, c.Held11B);
            ReleaseHold(c);                                                  // FUN_0215C050
            hooks.SetShown(c, false);                                        // FUN_0215F3C0(CharaData, 0)
            hooks.SetObjectFlags(c, BattleFighterLink.NoHurt, true);          // FUN_0207CE7C(col, 0x10000000)
            c.Move.Vx = c.Move.Vy = 0;
            c.Move.Flags |= 0x200;                                           // FUN_0215C070(obj, 1)
            hooks.RequestState(c, 0x14, BattleFighterState.HeldHit);
            return true;
        }
        if ((col.Flags40 & 0x10000) != 0)                                   // guard broken (FUN_02081D68 / crushed guard hit)
        {
            hooks.PlaySe(0x7A, 0x2C);
            c.GuardGauge = 0;                                                // FUN_0215EF48
        }
        c.Element11E = 0;                                                    // FUN_0215B40C
        c.Received106 = (ushort)(col.Received150 & 0xFF);
        int dmg = col.Damage;
        if (c.Status88 == 0x23 || c.Status88 == 0xB) dmg >>= 1;              // FUN_02159A10 / FUN_021598D0
        if ((col.Flags40 & 0x40) != 0) hooks.DeckNextKoma(c);                // attack record +0x18 bit 0x400: FUN_02078660(+0x1B4, 1, 1), the next koma takes the damage
        hooks.DeckGauge(c, -col.Gauge);
        bool alive = hooks.DeckDamage(c, dmg);
        if (!alive && (c.Flags11D & 1) == 0)
        {
            CancelInvincibility(c);                                          // FUN_0215C690
            hooks.RequestState(c, 0x18, BattleFighterState.Ko);
        }
        else
        {
            if (c.StateId == 8) c.Hits0D7++;
            else
            {
                c.Hits0D7 = 0;
                c.Ability?.ArmDamage();                                      // FUN_0215FCCC
                c.Ability?.ArmExtra(8);                                      // FUN_0215FCE4(+0x130, 8)
            }
            c.Ability?.PayDamaged();                                         // FUN_0215FED8
            c.Ability?.Fire(8);                                              // FUN_0215FC78(+0x130, 8)
            c.Shake112 = (ushort)((dmg >> 6) & 0xFF);
            bool left = col.KnockX == 0 || col.Reaction == 8 ? (col.Flags40 & 0x20) != 0 : col.KnockX > 0;
            hooks.SetFacing(c, left);                                        // FUN_02083950(obj, left) (0x0215A978)
            int stun = col.Stun + 0x14 + stunByState[c.StateId];
            c.StunTimer = (sbyte)Math.Clamp(stun, 0x10, 0x3C);
            c.DownTimer = (short)Math.Clamp(col.Stun + 0x14, 0x18, 0xB4);       // FUN_0215B520
            c.DamageGauge = (short)(c.DamageGauge + (short)((uint)(dmg << 12) >> 16));
            if (c.DamageGauge > 600) c.DamageGauge = 600;
            c.Element11E = col.Effect;
            c.Pierce11F = (col.Received150 & 0x3000000) != 0;
            if ((col.Flags40 & 0x400000) != 0) c.Info?.Count(0x1A);              // FUN_0215AEB8 → FUN_0215AED0(+0x1A4, 0x1A)
            if ((col.Received154 & 0xC0) != 0) c.Info?.Count(0x19);              // FUN_0215AF04 / FUN_0215AF1C → FUN_0215AED0(+0x1A4, 0x19)
            hooks.RequestState(c, 8, BattleFighterState.Damage);
        }
        hooks.ClearShotSlots(c);                                             // FUN_021585B8 (0x0215AE24)
        hooks.ResetGenerators(c);                                            // FUN_0206C650(**(chara +0x1A0))
        hooks.RestartState(c);
        return true;
    }

    /// <summary>FUN_0215C050.</summary>
    internal static void ReleaseHold(BattleFighterCombat c)
    {
        c.Flags11D &= 0xFD;
        c.Held11B = -1;
        c.Held11C = 0;
    }

    /// <summary>FUN_0215B460.</summary>
    private void CancelInvincibility(BattleFighterCombat c)
    {
        if (c.Invincible == 0) return;
        c.Invincible = 0;
        hooks.SetVisible(c, true);
        hooks.SetObjectFlags(c, BattleFighterLink.NoHurt, false);             // FUN_0207CEC8(col, 0x10000000)
        c.Col.Flags40 &= ~0x10000000u;
    }

    /// <summary>FUN_0215C360: falling into a pit (+0x78 bit 0x400000) → state 0x17, SE 0x7A/2.</summary>
    public bool CheckPit(BattleFighterCombat c)
    {
        if (c.StateId is 0x17 or 0x18 || (c.Col.Flags78 & BattleStageCollision.InPit) == 0) return false;
        CancelInvincibility(c);
        Joints?.Detach(c.Col);                                               // FUN_0207D180(col)
        ReleaseHold(c);
        if (c.Col.Joints.Count != 0) Joints?.ReleaseAll(c.Col);              // FUN_0207D418
        hooks.RequestState(c, 0x17, BattleFighterState.Pit);
        hooks.PlaySe(0x7A, 2);
        return true;
    }

    /// <summary>FUN_0215C278: state 0x15 when FUN_0215C2E0 holds, unless in 0x15/8/0x17/0x18.</summary>
    public bool Check15(BattleFighterCombat c, bool condition)
    {
        if (!condition || c.StateId is 0x15 or 8 or 0x17 or 0x18) return false;
        hooks.RequestState(c, 0x15, BattleFighterState.State15);
        return true;
    }

    /// <summary>The damage state 0x0215AF34.</summary>
    public void RunDamage(BattleFighterCombat c)
    {
        if (hooks.FirstFrame(c))
        {
            if (c.DamageGauge > 599)
            {
                c.DamageGauge = 0;
                if (c.Reaction < heavierReaction.Length && heavierReaction[c.Reaction] != -1) c.Reaction = (ushort)heavierReaction[c.Reaction];
            }
            c.KnockVx = (short)(c.Col.KnockX * 100 / 100);                   // FUN_0200D12C (signed, truncating)
            c.KnockVy = (short)(c.Col.KnockY * 0x48 / 100);
            c.Reactor = Start(c.Reaction);
            c.Info?.Count(5);                                                    // FUN_0215AED0(+0x1A4, 5)
            if (c.Element11E != 0 && ElementSe is { } se && c.Element11E < se.Length)
                hooks.PlaySe(0x7A, se[c.Element11E]);                            // FUN_0207342C(0x7A, 0x021713D8[+0x11E])
            c.Phase1E9 = 0;
            if (c.Col.Joints.Count != 0)                                         // held (+0x28 joints, BattleColJoint.cs)
            {
                c.Col.Move.Vy = 0;                                               // move +0x26, then +0x24
                c.Col.Move.Vx = 0;
                c.Reactor = Start568;                                            // 0x0215B568 instead of the table
            }
        }
        ElementFrame(c);                                                         // 0x02172190[+0x11E](chara)
        if (!c.Reactor!(c)) return;
        EndElement(c);
        if (c.StatusA0 == 0x12) { hooks.SetMotion(c, 0xB); hooks.RequestState(c, 0x11, BattleFighterState.Status12); return; }
        if (c.StatusA0 == 0x20) { hooks.SetColour(c, 0x20); hooks.RequestState(c, 0x12, BattleFighterState.Status20); return; }
        if (!hooks.TryFall(c)) hooks.Stand(c);
    }

    /// <summary>The element pre-handlers 0x02172190 by +0x11E, run every damage-state frame before the reaction
    /// handler: 0 = 0x0215B244 (nothing); 1 = FUN_0215B248: +0x1E9 +1, while it was below 5 the colour work is cleared
    /// (+0x5C = 0, +0x54 = −1), else +0x1E9 = 0, effect 0x23000C (FUN_0215B348) and colour code 0x11 (FUN_0215B2B0);
    /// 2 = FUN_0215B2D0: every tenth frame (+0x1E9 above 8) effect 0x230004; 3 = FUN_0215B300: every tenth frame effect
    /// 0x230006 and colour code 0x20.</summary>
    private void ElementFrame(BattleFighterCombat c)
    {
        switch (c.Element11E)
        {
            case 1:
                if (c.Phase1E9++ < 5) { hooks.ClearColour(c); return; }
                c.Phase1E9 = 0;
                hooks.RandomEffect(c, 0x23000C);
                hooks.SetColour(c, 0x11);
                return;
            case 2:
                if (c.Phase1E9++ < 9) return;
                c.Phase1E9 = 0;
                hooks.RandomEffect(c, 0x230004);
                return;
            case 3:
                if (c.Phase1E9++ < 9) return;
                c.Phase1E9 = 0;
                hooks.RandomEffect(c, 0x230006);
                hooks.SetColour(c, 0x20);
                return;
        }
    }

    /// <summary>The exit 0x0215B174.</summary>
    public void ExitDamage(BattleFighterCombat c)
    {
        c.Shake112 = 0;
        hooks.SetVisible(c, true);
        EndElement(c);
        hooks.SetObjectFlags(c, BattleFighterLink.NoBody, false);              // FUN_0207CEC8(col, 0x20000000)
        c.Col.Flags78 &= ~0x4000000u;                                       // FUN_0215B1E8(obj, 0)
        hooks.SetUpsideDown(c, false);                                       // FUN_0215B204(obj, 0) when node +0x49 is set
    }

    /// <summary>FUN_0215B40C: +0x11E = 0 and, when it was set, the colour work off (+0x5C = 0, +0x54 = −1).</summary>
    private void EndElement(BattleFighterCombat c)
    {
        if (c.Element11E == 0) return;
        c.Element11E = 0;
        hooks.ClearColour(c);
    }

    /// <summary>The table 0x021721A0 by reaction (12 entries): the first handler of each reaction.</summary>
    private Func<BattleFighterCombat, bool> Start(int reaction) => reaction switch
    {
        3 => Start72C,
        4 => Start7CC,
        5 => Start870,
        6 => StartA40,
        8 => x => Next(x, Handler648),                                         // 0x0215B68C
        >= 9 and <= 11 => Start568,
        _ => Start6A0,                                                        // 0, 1, 2, 7
    };

    private static bool Next(BattleFighterCombat c, Func<BattleFighterCombat, bool> f)
    {
        c.Reactor = f;
        return false;
    }

    private void AddKnock(BattleFighterCombat c)
    {
        c.Move.Ax += c.KnockVx;
        c.Move.Ay += c.KnockVy;
    }

    private uint ReactionMotion(BattleFighterCombat c, bool element2Column) =>
        reactionMotions[c.Reaction * 2 + (element2Column && c.Element11E == 2 ? 1 : 0)];

    /// <summary>FUN_0215B4FC: the stun timer runs out.</summary>
    private static bool StunOver(BattleFighterCombat c) => --c.StunTimer < 0;

    /// <summary>FUN_0215B53C.</summary>
    private static bool DownOver(BattleFighterCombat c)
    {
        bool over = --c.DownTimer < 0;
        if (over) c.DownTimer = 0;
        return over;
    }

    private static bool Grounded(BattleFighterCombat c) => (c.Col.Flags78 & 2) != 0;    // FUN_0215BA28

    /// <summary>FUN_0215B4C4.</summary>
    private static void AddStun(BattleFighterCombat c, int n) => c.StunTimer = (sbyte)Math.Clamp(c.StunTimer + n, 0x10, 0x3C);

    /// <summary>0x0215B6A0 (reactions 0, 1, 2, 7): knockback, the reaction motion, then the stun timer.</summary>
    private bool Start6A0(BattleFighterCombat c)
    {
        AddKnock(c);
        hooks.SetMotion(c, ReactionMotion(c, true));
        return Next(c, StunOver);
    }

    /// <summary>0x0215B72C (3): knockback, motion 0xC, then 0x0215B784 (turns every 8 frames) until the stun ends.</summary>
    private bool Start72C(BattleFighterCombat c)
    {
        AddKnock(c);
        hooks.SetMotion(c, 0xC);
        c.Counter118 = 0;
        return Next(c, Spin);
    }

    private bool Spin(BattleFighterCombat c)
    {
        if ((c.Counter118++ & 7) == 5) hooks.SetFacing(c, hooks.Facing(c) == 0);
        return StunOver(c);                                                   // FUN_0215B784 ends with FUN_0215B4FC, whose r0 it returns
    }

    /// <summary>0x0215B7CC (4): motion 0xC, no hurt boxes and no body contact, 6 frames, then motion 0xF and the down timer (0x0215B818 →
    /// 0x0215B84C).</summary>
    private bool Start7CC(BattleFighterCombat c)
    {
        hooks.SetMotion(c, 0xC);
        hooks.SetObjectFlags(c, BattleFighterLink.NoHurt, true);
        hooks.SetObjectFlags(c, BattleFighterLink.NoBody, true);
        c.StunTimer = 6;
        return Next(c, x =>
        {
            if (StunOver(x)) { hooks.SetMotion(x, 0xF); x.Reactor = Lying; }
            return false;
        });
    }

    /// <summary>0x0215B870 (5): the reaction motion, knockback, then 0x0215B910 (land, or recover with an attack button).</summary>
    private bool Start870(BattleFighterCombat c)
    {
        hooks.SetMotion(c, ReactionMotion(c, true));
        AddKnock(c);
        c.Mash116 = 0;
        c.Mashed117 = false;
        AddStun(c, c.StunTimer);
        return Next(c, Flying);
    }

    private bool Flying(BattleFighterCombat c)
    {
        if (c.Mash116 < 0x20) c.Mash116++;
        if ((c.Input & 0x180) != 0) { c.Mash116 = 0; c.Mashed117 = true; }
        if (StunOver(c)) return true;
        if (!Grounded(c)) return false;
        c.Info?.Inc16(0x58);                                                 // 0x0215B910: info +0x58 landings
        if (!c.Mashed117 || c.Mash116 > 7) Land(c);
        else
        {
            c.Reactor = Recover;                                             // 0x0215BB9C
            c.Flags11D |= 4;
            c.Info?.Inc16(0x56);                                             // info +0x56 recoveries
        }
        return false;
    }

    /// <summary>0x0215BA40 (6): knockback, motion 0x13, double stun, no hurt boxes, then 0x0215BAB8 (land; the hurt boxes are back when the
    /// stun ends in the air).</summary>
    private bool StartA40(BattleFighterCombat c)
    {
        AddKnock(c);
        hooks.SetMotion(c, 0x13);
        AddStun(c, c.StunTimer << 1);
        hooks.SetObjectFlags(c, BattleFighterLink.NoHurt, true);
        return Next(c, x =>
        {
            if (StunOver(x))
            {
                hooks.SetObjectFlags(x, BattleFighterLink.NoHurt, false);
                return true;
            }
            if (Grounded(x)) Land(x);
            return false;
        });
    }

    /// <summary>The landing of 0x0215BAB8 / 0x0215B910: quake, effect 0x230001, SE 0x7A/0x29, then 0x0215BB34 in the next frame.</summary>
    private void Land(BattleFighterCombat c)
    {
        hooks.Quake(c, 8, 4, 8);                                             // FUN_021520DC
        hooks.Effect(c, 0x230001, false);                                    // FUN_0215F6E4(chara, 0x230001, 0)
        hooks.PlaySe(0x7A, 0x29);
        c.Reactor = LieDown;
    }

    /// <summary>0x0215BB34: motion 0xF, no hurt boxes and no body contact, then 0x0215BB78.</summary>
    private bool LieDown(BattleFighterCombat c)
    {
        hooks.SetMotion(c, 0xF);
        hooks.SetObjectFlags(c, BattleFighterLink.NoHurt, true);
        hooks.SetObjectFlags(c, BattleFighterLink.NoBody, true);
        return Next(c, Lying);
    }

    /// <summary>0x0215BB78 / 0x0215B84C: lie until the down timer ends, then 0x0215BC44 in the next frame.</summary>
    private bool Lying(BattleFighterCombat c)
    {
        if (DownOver(c)) c.Reactor = StandUp;
        return false;
    }

    /// <summary>0x0215BC44: motion 0x17, info +0x5C, then 0x0215BC8C.</summary>
    private bool StandUp(BattleFighterCombat c)
    {
        hooks.SetMotion(c, 0x17);
        c.Info?.Inc16(0x5C);
        return Next(c, GettingUp);
    }

    /// <summary>0x0215BC8C: without left/right, done when the motion ends (40 invincible frames); with left/right,
    /// FUN_02083950(obj, Right not held) and the roll 0x0215BD18.</summary>
    private bool GettingUp(BattleFighterCombat c)
    {
        if ((c.Input & 0xC) == 0)
        {
            bool playing = hooks.MotionPlaying(c);
            if (!playing) c.Invincible = 0x28;
            return !playing;
        }
        hooks.SetFacing(c, (c.Input & 8) == 0);
        c.Reactor = RollStart;
        c.Info?.Inc16(0x5A);                                                 // info +0x5A rolls
        return false;
    }

    /// <summary>0x0215BD18: motion 0x16, collision +0x78 bit 0x4000000 (FUN_0215B1E8(obj, 1)), +0x118 = 0xF, then
    /// 0x0215BD50.</summary>
    private bool RollStart(BattleFighterCombat c)
    {
        hooks.SetMotion(c, 0x16);
        c.Col.Flags78 |= 0x4000000;
        c.Counter118 = 0xF;
        c.Reactor = Roll;
        return false;
    }

    /// <summary>0x0215BD50: while +0x118 counts down, input vx = 0xA0 (FUN_0215B62C == 0) or 0xFF60 (facing left);
    /// at 0 motion 8 and 0x0215BDBC.</summary>
    private bool Roll(BattleFighterCombat c)
    {
        if (c.Counter118 == 0)
        {
            hooks.SetMotion(c, 8);
            c.Reactor = RollEnd;
            return false;
        }
        c.Counter118--;
        c.Move.InVx = hooks.Facing(c) == 0 ? (short)0xA0 : unchecked((short)0xFF60);
        return false;
    }

    /// <summary>0x0215BDBC: when the motion has ended (FUN_0215BC10 false), FUN_0207CEC8(col, 0x10000000) and done.</summary>
    private bool RollEnd(BattleFighterCombat c)
    {
        if (hooks.MotionPlaying(c)) return false;
        hooks.SetObjectFlags(c, BattleFighterLink.NoHurt, false);
        return true;
    }

    /// <summary>0x0215BB9C → 0x0215BBD0: motion 0x17 without hurt boxes, done when it ends.</summary>
    private bool Recover(BattleFighterCombat c)
    {
        hooks.SetMotion(c, 0x17);
        hooks.SetObjectFlags(c, BattleFighterLink.NoHurt, true);
        c.Reactor = x =>
        {
            if (hooks.MotionPlaying(x)) return false;
            hooks.SetObjectFlags(x, BattleFighterLink.NoHurt, false);
            x.Flags11D &= 0xFB;
            return true;
        };
        return false;
    }

    /// <summary>0x0215B648 (8, and after 0x0215B568): visible, until the stun timer ends (while not held).</summary>
    private bool Handler648(BattleFighterCombat c)
    {
        if (c.Col.Joints.Count != 0) return false;                           // held: wait (+0x28 ≠ 0 → 0)
        hooks.SetVisible(c, true);
        return StunOver(c);
    }

    /// <summary>0x0215B568 (9–11): the reaction motion when pierced or reaction &gt; 8 (0xF/0x10 → 0xC); motions 0x33–0x36
    /// turn the character; reaction 0xD hides it, 0xE and 0xF put it upside down; then 0x0215B648.</summary>
    private bool Start568(BattleFighterCombat c)
    {
        uint m = reactionMotions[c.Reaction * 2];
        if (c.Pierce11F || c.Reaction > 8)
        {
            if (m - 0xF < 2) m = 0xC;
            hooks.SetMotion(c, m);
        }
        if (m > 0x32 && m < 0x37) hooks.SetFacing(c, hooks.Facing(c) == 0);
        if (c.Reaction == 0xD) hooks.SetVisible(c, false);
        else if (c.Reaction is 0xE or 0xF) hooks.SetUpsideDown(c, true);       // FUN_0215B204(obj, 1)
        return Next(c, Handler648);
    }
}
