namespace Jus.Game.Scenes.Ov06;

/// <summary>The battle's side of the support object for the deck callback FUN_021574CC.</summary>
public interface IBattleSupportWorld
{
    /// <summary>The support data of a support koma (CharaData +0x18C[index] → entry +8 = deck node +0x10; chr_s.bin through
    /// FUN_02077CB8), null when it is not available.</summary>
    BattleSupportData? SupportData(BattleDeckKoma koma);
    /// <summary>Deck code 7's FUN_02168CF4(CharaData of the support entry, chara +0x1A8, dx, dy, facing, data +0x1A,
    /// 0x021710E8[CharaData +0x8C], data +0x1B == 1), with chara +0x1A0 +0x178 = the entry; null when it fails.</summary>
    BattleSupportObject? CreateSupport(int player, BattleDeckKoma koma, int dx, int dy, bool facing);
    /// <summary>The note track of a new support object: Battle_NoteTrackCreate 0x021553E0(+8 node, obj, callback
    /// FUN_02158034, chara), which runs its update FUN_02155688 once at once; +0xA6 = data +0x20.</summary>
    void AttachSupportNotes(int player, BattleSupportObject s, BattleSupportData data);
    /// <summary>FUN_0215857C on the support's note track (its shots end) — the first part of FUN_021579E0.</summary>
    void ClearSupportShots(BattleSupportObject s);
}

/// <summary>
/// The character's support object (chara +0x1AC) through the deck callback FUN_021574CC:
/// <list type="bullet">
/// <item>Code 7 (0x021576xx–0x021577FC): FUN_0215FCAC, BattleCharaInfo 0x1C, then FUN_02168CF4 (<see cref="BattleSupportManager.Create"/>)
/// with dx / dy = the call's arguments &lt;&lt; 8 (chr_s +2 / +3, FUN_02078110) and the facing of chara +0x1A8
/// (FUN_0215793C). On success: +0x20 = (s16) data +6, +0x18 = chara, +0x10 = FUN_02157958; data +2 (koma +0xB low
/// nibble) = 1 → FUN_0207CF18(col, 0, 0x20) (+0x38 |= 0x20 with the hurt records' +0x18), else FUN_0207CF78(col, 0,
/// 0x20); collision +0x175 = (+0x175 &amp; 0xC0) | (data +3 &amp; 3) (read from the assembly 0x0215774C–0x0215777C); the
/// note track; PrmData +0x1E = data +0x20 or −1 when 0 (PrmData +0x1E has no reader in the port); FUN_0215FCE4(+0x130,
/// 0xD) and +0x14 = FUN_021579E0 (the decompiler shows FCE4's result there; the assembly overwrites it, 0x021577DC).
/// Then +0x1AC = the object (or 0), SE 0x7A/0x33 and 0x7A/0x36, then BattleCharaInfo +0x46 + 1 when the state
/// is 9 / 10.</item>
/// <item>The callback FUN_02157958 (every frame of the object, <see cref="SupportFrame"/>) and the end callback FUN_021579E0
/// (<see cref="SupportEnd"/>).</item>
/// <item>Code 8: refused when the support data +0x1B ≠ 2 and chara +0x1A8's collision +0x78 has no bit 2 (airborne), or
/// a support object (+0x1AC) exists; +0x1B0 (a help object) is only zeroed by the allocation and never written, so
/// that test is always false.</item>
/// <item>Code 10: with a support object, chara +0x1E5 = its +0x33 = the argument, SE 0x78/0xB. Code 10 comes only from
/// the deck's choice branch (FUN_02076510 with +0x5FB, set by the support note command 0, FUN_02078A04;
/// <see cref="BattleDeck.StartChoice"/>, translated 2026-11-30).</item>
/// </list>
/// </summary>
public sealed partial class BattleFighterLink
{
    /// <summary>The battle's support side (the scene's KO world implements it).</summary>
    private IBattleSupportWorld? SupportWorld => World as IBattleSupportWorld;
    /// <summary>Chara +0x1AC: the support object.</summary>
    public BattleSupportObject? SupportObject { get; private set; }
    /// <summary>Chara +0x1E5: the target player byte (deck code 10); passed with the support's shots (FUN_02158470 p6).</summary>
    public sbyte Target1E5 { get; private set; }
    /// <summary>Chara +0xB4: set by the support note command 0x10 (FUN_02159C7C: the PrmData +0x14 table [n·8]), cleared by
    /// FUN_021579E0; read by the status 0x1C handler 0x021596E0 (BattleFighterLink.Status.cs).</summary>
    public uint Value0B4 { get; set; }

    /// <summary>Deck code 7 after FUN_0215FCAC / FUN_02157908 (see the class remarks).</summary>
    private void CallSupport(BattleDeckKoma? koma, int a, int b)
    {
        BattleSupportObject? s = null;
        if (koma is not null && SupportWorld is { } w && w.SupportData(koma) is { } data)
        {
            s = w.CreateSupport(Player, koma, a << 8, b << 8, _f.FacingLeft);
            if (s is not null)
            {
                s.Life = data.Life;                                              // +0x20 = (s16) data +6
                s.Player = Player;                                               // +0x18
                s.Node!.TaskGroup = 0x10u << Player;                             // FUN_0215F3E0's support entry group
                s.Callback = SupportFrame;                                       // +0x10 = FUN_02157958
                var col = s.Obj!.Col!;
                if ((koma.Node.Koma.LowNibble) == 1)                             // data +2 == 1
                {
                    col.Flags38 |= 0x20;                                         // FUN_0207CF18(col, 0, 0x20)
                    foreach (var r in s.Obj.Records)
                        if ((r.Flags14 & BattleHitBox.HurtBox) != 0) r.Flags18 |= 0x20;
                }
                else
                {
                    col.Flags38 &= ~0x20u;                                       // FUN_0207CF78(col, 0, 0x20)
                    foreach (var r in s.Obj.Records)
                        if ((r.Flags14 & 0x60000000) != 0) r.Flags18 &= ~0x20u;
                }
                col.Class175 = (byte)((col.Class175 & 0xC0) | (data.Rank & 3));
                w.AttachSupportNotes(Player, s, data);
                Chara.Ability.ArmExtra(0xD);                                     // FUN_0215FCE4(+0x130, 0xD)
                s.EndCallback = SupportEnd;                                      // +0x14 = FUN_021579E0
            }
        }
        SupportObject = s;                                                       // +0x1AC
        _se(0x7A, 0x33);
        _se(0x7A, 0x36);
        if ((byte)(Chara.Slot.Id - 9) < 2) Chara.Info?.Inc16(0x46);             // 0x021574CC case 7: state 9 / 10 → info +0x46
    }

    /// <summary>FUN_02157958(obj, chara): collision +0x144 ≠ 0 → FUN_020781E4(deck, +0x144); +0x40 bit 0x100000 →
    /// event 0xD; else a hit on a player (+0x158 or +0x160 low nibble) → event 0xD and BattleCharaInfo 0x18. Alive while
    /// the character is not in state 0x1B.</summary>
    public bool SupportFrame(BattleSupportObject s)
    {
        var col = s.Obj!.Col!;
        if (col.Gained144 != 0) _deck?.AddGauge(col.Gained144);
        if ((col.Flags40 & 0x100000) != 0) Chara.Ability.Fire(0xD);
        else if ((col.Dealt158 & 0xF) != 0 || (col.OwnerDealt160 & 0xF) != 0)
        {
            Chara.Ability.Fire(0xD);
            Chara.Info?.Count(0x18);
        }
        return Chara.Slot.Id != 0x1B;
    }

    /// <summary>FUN_021579E0(obj, chara): FUN_0215857C on its note track (and FUN_0206C650 on track +0x88 — the GN nodes of
    /// the support's motion are not wired in the port), FUN_02078A44(deck) (the deck's support +0x570: +0x3C &amp;=
    /// 0xFFFFFEFE, +0x570 = 0), chara +0xD6 − 1 when not 0 (only ever written here, so always 0), +0x1AC = 0, +0xB4 = 0,
    /// SE 0x7A/0x33.</summary>
    public void SupportEnd(BattleSupportObject s)
    {
        if (s.Notes is not null) SupportWorld?.ClearSupportShots(s);
        if (_deck?.Support is { } k)
        {
            k.Flags &= unchecked((int)0xFFFFFEFE);
            _deck.Support = null;
        }
        SupportObject = null;
        Value0B4 = 0;
        _se(0x7A, 0x33);
    }

    /// <summary>Deck code 8's support part: data +0x1B ≠ 2 while not grounded, or an existing object, refuses.</summary>
    private int SupportRefusal(BattleDeckKoma? koma)
    {
        var data = koma is not null ? SupportWorld?.SupportData(koma) : null;
        int ground = data?.Ground ?? 0;
        if (ground != 2 && (Combat.Col.Flags78 & 2) == 0) return 1;
        if (SupportObject is not null) return 1;
        return 0;                                                                // +0x1B0: never set
    }

    /// <summary>Deck code 10.</summary>
    private void SupportTarget(int a)
    {
        if (SupportObject is not { } s) return;
        Target1E5 = (sbyte)a;
        s.Target33 = (byte)a;
        _se(0x78, 0xB);
    }

    /// <summary>The support note callback FUN_0215807C command 0xA / 0xF: FUN_02158ED0(chara, 0x0217215C[arg]).</summary>
    public void SupportStatus(int arg)
    {
        if (Statuses is null) return;
        StartStatus(Statuses.NoteStatus((ushort)arg));
        SyncStatusIds();
    }
}
