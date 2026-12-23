namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The character's status slots (ov06; chara +0x7C / +0x94, <see cref="BattleStatusSlot"/>, data
/// <see cref="BattleStatusTables"/>):
/// <list type="bullet">
/// <item>Starts: FUN_02158ED0(chara, id), called at the top of FUN_02158B20 with (u16)(−collision +0x173) then collision
/// +0x172 (the hit pass's smallest negative / positive "down" values), by note command 10 (FUN_02157A44 case 10:
/// id = 0x0217215C[arg]) and by the support's note callback 0x0215807C (not ported).</item>
/// <item>The slot loop of FUN_02158B20 (0x02158C50), skipped in the damage state 8: timer − 1 (− 1 more on odd frames
/// of a flag-0x20 status when ability bit 0x100 is set or FUN_021613C4(ctrl, 0xF, 2) ≠ 0: mashing shakes it off),
/// the handler, at 0 the slot ends (FUN_0215911C); hit-stop status 0xC ends when battle +0x16D is clear
/// (FUN_021590FC(chara, 0, 0xC)); slot 1 counts BattleCharaInfo +0x36.</item>
/// <item>Handlers (row table 0x02171168), see <see cref="RunHandler"/>.</item>
/// <item>FUN_0215911C (end), FUN_021590FC (end when the id matches), FUN_0215986C (resisted by an ability bit).</item>
/// <item>Statuses read elsewhere: BattleCharacter (8, 0x15, 0x16, 0x1E, 0x22, 0x24), BattleGuard (0x1B), BattleHitReaction
/// (0xB, 0x23 halve the damage; 0x12 → state 0x11), the deck callback (0x18, 0x19), the CPU (0x0215922C).</item>
/// </list>
/// The status icon widgets (slot +8, motion 0x2FD000 + row +5, nodes of FUN_021586D0 with tasks FUN_02159A60 /
/// FUN_02159AF4) are drawn by BattleScene.CharacterOverlays.cs (battle/status_icon.aar). The chara +0xB0 widget of
/// status 0x1C (the attacker's chara +0xB4 motion, written by support note command 0x10 FUN_02159C7C) is translated
/// (<see cref="StatusPictureFrame"/>, hidden at the slot-1 end). Not translated: the drawn object-group filter of display +0x4C
/// (<see cref="IBattleStatusWorld.ObjectGroups"/> keeps the battle-work masks only). FUN_02087724() (communication
/// state; 2 skips statuses 0x11 / 0x1C / 0x1D at 0x02159434 / 0x021596E0 / 0x021597F8) is followed for what is drawn.
/// "Resisted" (FUN_0215986C) still ends 0x1C / 0x1D on a watching machine, where the original lets them go on: it changes
/// the battle, and every machine of a rollback session has to compute the same one.
/// </summary>
public sealed partial class BattleFighterLink
{
    /// <summary>The status data (null: statuses never start).</summary>
    public BattleStatusTables? Statuses { get; set; }
    private IBattleStatusWorld? StatusWorld => World as IBattleStatusWorld;
    /// <summary>chara +0x119: the countdown of states 0x13 / 0x16.</summary>
    private sbyte _sleep119;
    private Action<BattleCharacter>? _sleep13, _slow16;

    /// <summary>The two FUN_02158ED0 calls at the start of FUN_02158B20 (0x02158B20–0x02158B64).</summary>
    private void StatusStarts()
    {
        var col = Combat.Col;
        StartStatus((ushort)(sbyte)-col.DownNegative);                           // ldrsb +0x173; rsb; s8; u16
        StartStatus(col.DownPositive);                                           // ldrsb +0x172
        SyncStatusIds();
    }

    /// <summary>A note of the character's motion: FUN_02157A44 command 10 → FUN_02158ED0(chara, 0x0217215C[arg]).</summary>
    public void StatusNote(BattleNote n)
    {
        if (Statuses is null || !BattleNoteCommands.TryRead(n, out int cmd, out int arg) || cmd != 10) return;
        StartStatus(Statuses.NoteStatus((ushort)arg));                           // ldrb [table, arg (u16)]
        SyncStatusIds();
    }

    private void SyncStatusIds()
    {
        Combat.Status88 = Chara.Status0;
        Combat.StatusA0 = Chara.Status1;
    }

    /// <summary>FUN_02158ED0(chara, id): returns false for id 0.</summary>
    public bool StartStatus(int id)
    {
        if (id == 0 || Statuses is not { } t) return false;
        if ((uint)id >= (uint)t.Count || (uint)id >= BattleStatusTables.RowCount)
        {
            // the original reads past state.bin / the row table here; no hit record or note produces such an id
            return false;
        }
        int slotNo = (t.Flags(id) & 0x10) != 0 ? 1 : 0;
        var s = Chara.StatusSlots[slotNo];
        s.Data = id;
        s.First14 = true;
        s.Accepted15 = true;
        if (t.Duration(id) == 0)
        {
            RunHandler(t.Handler(id), s);                                        // 0x02159028: applied once
        }
        else
        {
            ClearStatusSlot(slotNo);                                             // FUN_0215911C(chara, slot)
            s.Id = (short)id;
            s.Timer = t.Duration(id);
            s.Counter10 = 0;
            int tenth = BattleDiv.Div(s.Timer, 10);                              // FUN_0200D12C(timer, 10)
            int rank = StatusWorld?.Rank(Player) ?? 0;                           // battle +0x4C + 4·player (rules +0x4C)
            s.Timer = (ushort)(tenth * (rank << 1) + s.Timer);                    // mla, strh
            bool keep = RunHandler(t.Handler(id), s);
            s.Handler = keep ? t.Handler(id) : BattleStatusSlot.NoHandler;
            if (!s.Accepted15) s.Id = 0;
            else if (slotNo == 1)
            {
                if (id == 0x17)
                {
                    Chara.Value108 = 0;                                          // chara +0x108 = 0
                    s.Attacker12 = Combat.Col.Bits182;                           // collision +0x182 (u8)
                    if (s.Attacker12 == Player) s.Attacker12 = -1;               // own player → 0xFFFF
                }
                Chara.Info?.AddStatusFrames(s.Timer);                            // 0x02158FF4: info +0x34 += timer (any slot-1 status)
            }
        }
        if (s.Accepted15)
        {
            if (t.IconMotion(id) is var icon && icon >= 0)
            {
                s.IconMotion = 0x2FD000 + icon;                                     // FUN_02158ED0
                s.IconGeneration++;
            }
            sbyte fx = t.EffectIndex(id);
            if (fx != -1) PlayCharaWidget(t.EffectId(fx));                       // FUN_02159B8C(chara, 0x02171128[n])
            sbyte se = t.Se(id);
            if (se != -1) _se(0x7A, se);                                         // FUN_0207342C(0x7A, row +4)
        }
        return true;
    }

    /// <summary>The slot loop of FUN_02158B20 (0x02158C50…0x02158D60).</summary>
    private void StatusTick()
    {
        if (Chara.Slot.Id == 8 || Statuses is not { } t) { SyncStatusIds(); return; }
        for (int i = 0; i < 2; i++)
        {
            var s = Chara.StatusSlots[i];
            if (s.Timer == 0) continue;
            s.Timer--;
            if (s.Data >= 0 && (t.Flags(s.Data) & 0x20) != 0 && s.Timer != 0 && (s.Timer & 1) != 0)
            {
                if ((Chara.AbilityBits & 0x100) == 0)
                {
                    if (Chara.Input.CountRecent(0xF, 2) != 0) s.Timer--;         // FUN_021613C4(chara +0x1C, 0xF, 2)
                }
                else s.Timer--;
            }
            RunHandler(s.Handler, s);
            if (s.Timer == 0)
            {
                s.Handler = BattleStatusSlot.NoHandler;
                ClearStatusSlot(i);                                              // FUN_0215911C(chara, i)
            }
            if (StatusWorld is { HitStopPending: false }) ClearStatusIf(0, 0xC); // battle +0x16D == 0 → FUN_021590FC(chara, 0, 0xC)
            if (i == 1) Chara.Info?.Inc16(0x36);                                 // 0x02158B20: slot 1 → info +0x36
        }
        SyncStatusIds();
    }

    /// <summary>FUN_021590FC(chara, slot, id): FUN_0215911C when the slot's id (u16) is <paramref name="id"/>.</summary>
    public void ClearStatusIf(int slot, short id)
    {
        if ((ushort)Chara.StatusSlots[slot].Id == (ushort)id) ClearStatusSlot(slot);
    }

    /// <summary>FUN_0215911C(chara, slot). Slot 0: chara +0xBC = 0x100; id 0xC cancels the hit-stop (FUN_0214E26C), id 0x11
    /// shows the character again (FUN_021594BC); collision +0x40 bits 0x40000000 / 0x2000000 off (FUN_021591F4 /
    /// FUN_02159210); deck +0x5CE (infinite gauge) = 0. Slot 1: chara +0x78 = 0 (the Left/Right swap); for the local player
    /// (+0x1EB) FUN_0214E2F4(0x1FFF) and FUN_0214E30C (brightness off, alpha (1, 0x3E)) — the +0xB0 widget is not ported.
    /// Both: id and timer = 0 (the icon widget's hide, vfunc 0xD8, is display).</summary>
    public void ClearStatusSlot(int slot)
    {
        var s = Chara.StatusSlots[slot];
        if (slot == 0)
        {
            Rate0BC = 0x100;
            if (s.Id == 0xC) World?.CancelHitStop();
            else if (s.Id == 0x11) ShowToOthers();
            Combat.Col.Flags40 &= ~0x40000000u;
            Combat.Col.Flags40 &= ~0x2000000u;
            if (_deck is not null) _deck.GaugeInfinite = false;
        }
        else
        {
            Chara.Input.SwapLeftRight = false;
            if (World?.Local(Player) == true && StatusWorld is { } w)
            {
                w.ObjectGroups(0, 0, 0x1FFF);                                    // FUN_0214E2F4(0x1FFF)
                if (_statusPicture is { } pic) { pic.Visible = false; pic.Paused = true; }   // +0xB0: vfunc 0xD8(0), FUN_020282F4
                w.DisplayBrightness(0x2E, 0);                                    // FUN_0214E30C → FUN_0214E330(top, 0x2E, 0)
                w.DisplayAlpha(1, 0x3E);                                         //              → FUN_0214DA28(top, 1, 0x3E)
            }
        }
        s.Id = 0;
        s.Timer = 0;
        s.IconMotion = -1;                                                         // FUN_0215911C
        SyncStatusIds();
    }

    /// <summary>The chara +0xB0 widget (<see cref="IBattleStatusWorld.StatusPicture"/>; made on first use here).</summary>
    private BattleEffect? _statusPicture;
    private uint _statusPictureId;

    /// <summary>0x021596E0 after the display calls: the first player u (u &lt; battle +0x158) whose bit is in collision
    /// +0x16A (the attack that hit this frame, the hit pass's FUN_02080F14 / direct contact) gives m = chara[u] +0xB4;
    /// when m ≠ 0 the +0xB0 widget binds m (FUN_02023894: the time restarts), clears its ended flag (vfunc 0x68 → 0x6C),
    /// is shown (vfunc 0xD8(1)) and resumed (FUN_02028330).</summary>
    private void StatusPictureFrame(IBattleStatusWorld w)
    {
        uint m = 0;
        for (int u = 0; u < w.PlayerCount; u++)
        {
            if ((Combat.Col.DownSlot16A & (1 << u)) == 0) continue;
            m = w.Chara0B4(u);
            break;
        }
        if (m == 0) return;
        if (_statusPicture is null || _statusPictureId != m)
        {
            _statusPicture?.Remove();
            _statusPicture = w.StatusPicture(m);
            _statusPictureId = m;
            if (_statusPicture is null) return;
        }
        _statusPicture.Rebind();
        _statusPicture.Visible = true;
        _statusPicture.Paused = false;
    }

    /// <summary>FUN_021594BC: unless local, battle +0x14C |= 1 &lt;&lt; player (FUN_0214E2BC).</summary>
    private void ShowToOthers()
    {
        if (World?.Local(Player) != true) StatusWorld?.ObjectGroups(1u << Player, 0, null);
    }

    /// <summary>FUN_02158EB0(chara +0x120, bit): bit of the ability words chara +0x128 / +0x12C.</summary>
    private bool HasAbility(int bit) => ((bit >> 5 == 0 ? Chara.AbilityBits : Chara.AbilityBits2) & (1u << (bit & 0x1F))) != 0;

    /// <summary>FUN_0215986C(chara, slot, bit): with the ability, the status is cancelled (timer 0, +0x15 = 0), effect
    /// 0x230015 on the character and SE 0x7A/0x2B + 0x7A/0x56; true when resisted.</summary>
    private bool Resisted(BattleStatusSlot s, int bit)
    {
        if (!HasAbility(bit)) return false;
        s.Timer = 0;
        s.Accepted15 = false;
        SpawnEffect(0x230015, attached: true);
        _se(0x7A, 0x2B);
        _se(0x7A, 0x56);
        return true;
    }

    private short Value(BattleStatusSlot s) => s.Data >= 0 && Statuses is { } t ? t.Value(s.Data) : (short)0;

    /// <summary>FUN_020783CC(deck, delta): the current koma's HP (FUN_02078488).</summary>
    private void HealCurrent(int delta) => DeckHeal(Combat, delta);

    /// <summary>The handler at <paramref name="address"/> (row +0 of 0x02171168); true = keep calling it each frame.</summary>
    private bool RunHandler(uint address, BattleStatusSlot s)
    {
        switch (address)
        {
            case 0x02159258: return false;                                       // nothing
            case 0x02159260: HealCurrent(Value(s) << 6); return false;           // FUN_020783CC(deck, v << 6)
            case 0x02159280: _deck?.AddGauge(Value(s) << 8); return false;       // FUN_020781E4(deck, v << 8)
            case 0x021592A0:                                                     // FUN_020783DC(deck, v << 6)
                if (_deck is not null)
                    foreach (var k in _deck.Nodes)
                        if (k.Kind == 0 && (k.Flags & BattleDeckKoma.FlagInPlay) == 0)
                            k.Hp = Math.Min(Math.Max(0, k.Hp + (Value(s) << 6)), k.MaxHp);   // FUN_02078488
                return false;
            case 0x021592C0: HealCurrent(Value(s)); return true;                 // per frame
            case 0x021592DC: _deck?.AddGauge(Value(s)); return true;             // per frame
            case 0x021592F8: ClearStatusSlot(1); return false;                   // FUN_0215911C(chara, 1)
            case 0x0215930C: Rate0BC = 0x140; return false;                      // chara +0xBC = 0x140
            case 0x0215931C: Combat.Invincible = 2; return true;                 // chara +0xCE = 2
            case 0x0215932C:
            case 0x0215941C: Combat.Col.Flags40 |= 0x2000000; return false;       // FUN_02159210(obj, 1)
            case 0x02159344:                                                     // FUN_0214E22C(data +2, chara +0x1E0)
                if (s.Data >= 0) StatusWorld?.StartHitStop((short)Statuses!.Duration(s.Data), Player);
                return false;
            case 0x02159364: if (_deck is not null) _deck.GaugeInfinite = true; return false;   // deck +0x5CE = 1
            case 0x02159378: Rate0BC = (ushort)(0x100 + BattleDiv.Div((sbyte)(_deck?.Nibble01Count ?? 0) << 8, 16)); return false;   // deck +0x5DF
            case 0x021593A4: Rate0BC = (ushort)(0x100 + BattleDiv.Div((sbyte)(_deck?.Nibble1Count ?? 0) << 9, 16)); return false;    // deck +0x5DE
            case 0x021593D0: Combat.Col.Flags40 |= 0x40000000; return false;     // FUN_021591F4(obj, 1)
            case 0x021593E8:                                                     // status 0x24
                if (s.Counter10 == 0) { s.Counter10 = 1; Rate0BC = 0x140; }
                if (s.Timer == 0) StartSlowState();                              // FUN_0215BF70
                return true;
            case 0x02159434:                                                     // status 0x11
                if (World?.Local(Player) != true && StatusWorld?.Watching != true)
                {
                    if (StatusWorld?.LocalChara is { } lc && ((lc.AbilityBits2 >> 3) & 1) != 0) { ShowToOthers(); return true; }   // ability 0x23
                    StatusWorld?.ObjectGroups(0, 1u << Player, null);            // FUN_0214E2D8(1 << player)
                }
                return true;
            case 0x021594E4: return !Resisted(s, 0x1F);
            case 0x02159500:
                if (Resisted(s, 0x1D)) return false;
                HealCurrent(Value(s));                                           // per frame (poison: negative)
                return true;
            case 0x02159538:
                if (Resisted(s, 0x1C)) return false;
                if (s.First14) { s.First14 = false; Chara.Input.SwapLeftRight = true; }   // chara +0x78 = 1
                return true;
            case 0x02159578: return !Resisted(s, 0x21);
            case 0x02159594:                                                     // status 0x17
                if (Resisted(s, 0x1E)) return false;
                if (s.Timer == 0)
                {
                    if (s.Attacker12 != -1) Chara.Value108 |= (ushort)(1 << (s.Attacker12 & 0xFF));
                    s.Attacker12 = -1;
                    if (_deck?.Current is { } k) k.Hp = 0;                       // deck +0x56C +0x18 = 0
                    StatusKo();                                                  // FUN_0215C690
                }
                return true;
            case 0x02159608: return !Resisted(s, 0x22);
            case 0x02159624:                                                     // status 0x1E
                if (Resisted(s, 0x1B)) return false;
                if ((s.Timer & 0xF) == 0) RandomEffect(0x23000C);                // FUN_0215B348(chara, 0x23000C)
                HealCurrent(Value(s));
                return true;
            case 0x02159678: return !Resisted(s, 0x1A);
            case 0x02159694:                                                     // status 0x1F
                if (Resisted(s, 0x19)) return false;
                if (s.Counter10++ > 0x6E) { s.Counter10 = 0; StartSleepState(); } // FUN_0215BEA8
                return true;
            case 0x021596E0:                                                     // status 0x1C
                if (Resisted(s, 0x20)) return false;
                if (World?.Local(Player) == true && StatusWorld is { } w)
                {
                    w.ObjectGroups(0, 0, 1u << Player);                          // FUN_0214E2F4(1 << player)
                    w.DisplayBrightness(0xE, 0x10);                              // FUN_0214E35C(0x10)
                    StatusPictureFrame(w);
                }
                return true;
            case 0x021597F8:                                                     // status 0x1D
                if (Resisted(s, 0x20)) return false;
                if (World?.Local(Player) == true && StatusWorld is { } w2)
                {
                    w2.ObjectGroups(0, 0, 1u << Player);
                    w2.DisplayBrightness(0xE, -0x10);                            // FUN_0214E35C(0xFFFFFFF0)
                }
                return true;
        }
        return false;                                                            // not a handler of the table
    }

    /// <summary>FUN_0215B348(chara, id): effect id at the character's position (move object +0xC / +0x10 &gt;&gt; 8) plus the
    /// row 0x021713DC[0x02171468[chara +0x100]] {s8 dx, s8 rx, s8 dy, s8 ry}: x + dx + rand % rx, y + dy − rand % ry
    /// (FUN_0215B3E0, x's random first), FUN_0206C7FC(id, x, y, 0).</summary>
    private void RandomEffect(uint id)
    {
        if (StatusWorld is not { } w || RandomEffectRows is not { } rows) return;
        int r = rows.Map[Combat.Reaction];
        int o = r * 4;
        int rx = (int)BattleDiv.UMod(w.Random(), (uint)(int)(sbyte)rows.Rows[o + 1]);
        int ry = (int)BattleDiv.UMod(w.Random(), (uint)(int)(sbyte)rows.Rows[o + 3]);
        int x = (sbyte)rows.Rows[o] + (_f.X >> 8) + rx;
        int y = (sbyte)rows.Rows[o + 2] + (_f.Y >> 8) - ry;
        w.Effect(id, x, y);
    }

    /// <summary>ov06 0x02171468 (16 bytes, row by reaction) and 0x021713DC (rows of 4 bytes), from the JUS tables.</summary>
    public (byte[] Map, byte[] Rows)? RandomEffectRows { get; set; }

    /// <summary>FUN_0215C690(chara): unless chara +0x11D bit 0, FUN_0215B460 (invincibility off), attacks pass through,
    /// both slots end and state 0x18 (the KO down state, as the damage path requests it).</summary>
    private void StatusKo()
    {
        if ((Combat.Flags11D & 1) != 0) return;
        if (Combat.Invincible != 0)                                              // FUN_0215B460
        {
            Combat.Invincible = 0;
            SetVisible(Combat, true);
            Combat.Col.Flags40 &= ~0x10000000u;
        }
        RequestState(Combat, 0x18, BattleFighterState.Ko);                       // FUN_0207CE7C + FUN_0215911C ×2 + request
    }

    /// <summary>FUN_0215BEA8 (status 0x1F, every 0x6F frames): unless in state 8 / 0x17 / 0x18 — motion 0xE, state 0x13
    /// (FUN_0215BF34, no exit, flags 0x10), +0x119 = 0x14 with ability bit 0x100000 else 10; FUN_0206C650 first (the GN
    /// effects of the current koma).</summary>
    private void StartSleepState()
    {
        if (Chara.Slot.Id is 8 or 0x17 or 0x18) return;
        ResetGenerators();                                                       // FUN_0206C650(**(chara +0x1A0))
        Chara.SetMotion(0xE);
        _sleep13 ??= _ => { if (--_sleep119 >= 0) return; if (!Chara.CheckFall()) Chara.Land(); };   // FUN_0215BF34
        Chara.Request(0x13, _sleep13, null, 0x10);
        _sleep119 = (sbyte)((Chara.AbilityBits & 0x100000) == 0 ? 10 : 0x14);
    }

    /// <summary>FUN_0215BF70 (status 0x24 on its last frame): unless in state 8 / 0x17 / 0x18 — motion 7, state 0x16
    /// (FUN_0215BFF0: +0x119 − 1; below 0 fall, or +0x1E6 = 2 and stand), +0x119 = 0x78.</summary>
    private void StartSlowState()
    {
        if (Chara.Slot.Id is 8 or 0x17 or 0x18) return;
        ResetGenerators();                                                       // FUN_0206C650(**(chara +0x1A0))
        Chara.SetMotion(7);
        _slow16 ??= _ =>
        {
            if (--_sleep119 >= 0) return;
            if (Chara.CheckFall()) return;
            Chara.LandStep = 2;
            Chara.Land();
        };
        Chara.Request(0x16, _slow16, null, 0x10);
        _sleep119 = 0x78;
    }
}
