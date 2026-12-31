using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov11;

/// <summary>
/// What the ov11 CPU code reads from the battle. Each member names the original field (battle work = global
/// 0x02172960, chara = Battle_CharaCreate work 0x1F0 at battle +0xDC + 4p, col = chara +0x1A8 → +0x10 collision object,
/// move = col +0x5C move object, deck = battle +0x118 + 4p). Positions are the move object's fx values (pixel &lt;&lt; 8).
/// The battle scene implements it; nothing here changes battle state.
/// </summary>
public interface IBattleAiWorld
{
    // ---- battle work / setup globals ----
    /// <summary>Battle work +0x154 (the Battle_Add kind).</summary>
    int Kind { get; }
    /// <summary>Battle work +0x8: compared with the list 0x021810C0 (FUN_02173410) to enable the rank table.</summary>
    int RuleId { get; }
    /// <summary>Battle work +0x4C + 4p: the player's rank (read when <see cref="RuleId"/> is listed).</summary>
    int Rank(int player);
    /// <summary>0x020AFEBD (team battle flag) and 0x020AFEBE + p (team per player).</summary>
    bool TeamBattle { get; }
    sbyte Team(int player);
    /// <summary>0x020AFEA0 (battle setup +0x10).</summary>
    int SetupMode { get; }
    /// <summary>0x020A0F10: the battle frame counter.</summary>
    int FrameCounter { get; }
    /// <summary>FUN_02070CDC(p) +0x34: the AI personality record index of player p's deck data.</summary>
    int AiParamIndex(int player);

    // ---- character (chara work) ----
    /// <summary>chara +0x18: the current state id (s8).</summary>
    sbyte State(int player);
    /// <summary>chara +0x88 / +0xA0: the two status ids (u16).</summary>
    ushort StatusA(int player);
    ushort StatusB(int player);
    /// <summary>chara +0xCA: the attack number of the current motion (s8).</summary>
    sbyte AttackNumber(int player);
    /// <summary>chara +0xCC (s16), +0xDB (u8), +0x100 (u16), +0x110 (s16), +0x128 (u32), +0x1EC (u8).</summary>
    short CharaCC(int player);
    byte CharaDB(int player);
    ushort Chara100(int player);
    short Chara110(int player);
    uint Chara128(int player);
    byte Chara1EC(int player);
    /// <summary>ov06 0x0215922C(chara) (a status check; read in the think state).</summary>
    bool Status0215922C(int player);
    /// <summary>The node's facing flag: chara +0x1A8 → +8 → +4 → +0x64 → +0x48 (FUN_0217568C).</summary>
    bool FacingFlag(int player);

    // ---- collision / move object ----
    /// <summary>col +0x3C / +0x40 / +0x78 (contact bits: 2 grounded, 4/8 walls) / +0x9C (u8).</summary>
    uint Col3C(int player);
    uint Col40(int player);
    uint Col78(int player);
    byte Col9C(int player);
    /// <summary>move +0xC / +0x10 (x, y, pixel &lt;&lt; 8) and +0x26 (s16 vertical speed).</summary>
    int PosX(int player);
    int PosY(int player);
    short MoveVy(int player);

    // ---- stage ----
    /// <summary>FUN_020837E0(x, y, out): the floor cell under a point → (s16 record, s8 kind) and the floor y written
    /// to out +4 (the AI keeps it at per-player +0xB4).</summary>
    (short Record, sbyte Kind, int FloorY) FloorAt(int x, int y);
    /// <summary>FUN_02083ACC(kind): the floor kind counts as standable.</summary>
    bool FloorKindUsable(sbyte kind);

    // ---- deck (battle +0x118 + 4p) ----
    /// <summary>deck +0x558: the koma nodes in list order (null when the player has no deck).</summary>
    IReadOnlyList<AiKomaNode>? Komas(int player);
    /// <summary>deck +0x56C / +0x570: the current battle koma / the current support koma (null when none).</summary>
    AiKomaNode? CurrentKoma(int player);
    AiKomaNode? CurrentSupport(int player);
    /// <summary>deck +0x5C8 (int), +0x5CC / +0x5CD (u8), +0x5E0 / +0x5E1 (u8: battle / support koma counts).</summary>
    int Deck5C8(int player);
    byte Deck5CC(int player);
    byte Deck5CD(int player);
    byte BattleKomaCount(int player);
    byte SupportKomaCount(int player);
    /// <summary>The chr/ai attack file of a koma: <c>chr/ai/&lt;name&gt;.bin</c>, name from 0x020924B0 (battle) or
    /// 0x02092700 (support) [chara data +7 × 8]; null when the file does not exist (FUN_02033BB8).</summary>
    byte[]? AttackFile(AiKomaNode koma);

    // ---- field objects (object manager lists, FUN_0208369C(category)) ----
    /// <summary>The live objects of an object-manager category, with the fields FUN_02173410 / FUN_0217F244 read.
    /// Not modelled in the port yet: return an empty list.</summary>
    IReadOnlyList<AiFieldObject> FieldObjects(int category);

    // ---- added for the attack state / probes (BattleAiAttack.cs, BattleAiProbe.cs). Default bodies keep existing
    //      implementations compiling; each default is the "nothing there" value, never a guessed one. ----

    /// <summary>The battle collision manager the probes are created in: FUN_02083AB8() +0xEC (Battle_ColManCreate
    /// 0x0207AD3C). Null: no probe can be created (FUN_021751CC then returns 0 and every contact word stays 0).</summary>
    BattleColManager? Collision => null;
    /// <summary>The display node player p's character has now (chara +0x1A8 → +8): its position in 20.12 (FUN_0207AFDC: node +4 → +0x50 →
    /// +0xC / +0x10) and its flip (FUN_0217568C). The probe collision objects of FUN_021751CC keep following this node, also after
    /// a koma switch has given the character another one.</summary>
    (Func<(int X, int Y)> Position, Func<bool> Flip) CharacterNode(int player)
        => (() => (PosX(player) << 4, PosY(player) << 4), () => FacingFlag(player));
    /// <summary>FUN_020836B4(x, y) != 0 (stage test at a point, fx pixel &lt;&lt; 8), used by FUN_021751CC to place a support probe.</summary>
    bool StageTest(int x, int y) => false;
    /// <summary>The support-koma probe offset of FUN_021751CC: the s8 pair at +2 / +3 of the 8-byte entry
    /// *(DAT_0214BD80 + 0x48) + node +0x41 · 0x14 + cell size · 8 (pixels).</summary>
    (sbyte X, sbyte Y) SupportOffset(AiKomaNode koma) => (0, 0);
    /// <summary>chara +0xC4 (u32): attack numbers the combo command FUN_0217BBAC excludes.</summary>
    uint CharaC4(int player) => 0;
    /// <summary>chara +0xF3 / +0xF4 (u8): read by FUN_0217BBAC (grounded / airborne) and FUN_0217C508 (≠ 0 = may act).</summary>
    byte CharaF3(int player) => 0;
    byte CharaF4(int player) => 0;
    /// <summary>chara +0xD8 / +0xD9 (u8): compared by sub-state 4 0x021803A4 (+0xD9 &lt; +0xD8).</summary>
    byte CharaD8(int player) => 0;
    byte CharaD9(int player) => 0;
    /// <summary>chara +0x115 (s8, &lt; 0 ends sub-state 1 0x0217FE64) and +0x11D (u8, bit 4 read by sub-states 1/2).</summary>
    sbyte Chara115(int player) => -1;
    byte Chara11D(int player) => 0;
    /// <summary>col +0x88 / +0x8C (int, &gt;&gt; 8 compared with 0x80 by sub-state 2 0x0218011C).</summary>
    int Col88(int player) => 0;
    int Col8C(int player) => 0;
    /// <summary>col +0x158 (u32): the hurt-box flags this object hit this frame (OR'ed into AI +0x44 by FUN_0217BBAC).</summary>
    uint Col158(int player) => 0;
    /// <summary>col +0x34 (u32): the character's collision object flags (FUN_0217EE38 masks field objects' +0x3C with it).</summary>
    uint Col34(int player) => 0;
    /// <summary>chara +0x1E7 (u8), one byte for all states (<see cref="Ov06.BattleCharacter.Work1E7"/>; FUN_0217EA00 presses X only while it is 0).</summary>
    byte Chara1E7(int player) => 0;
    /// <summary>The two objects at chara +0x1A8 → +0x18 → +0x80 + 4i (null when none), as FUN_0217CAB4 reads them:
    /// +0x1A kind (s8) and the position of func_0x0216A8F0(obj) → +0x10 → +0x5C (+0xC / +0x10, fx).</summary>
    AiShot? Shot(int player, int slot) => null;

    // ---- added for the navigation / move objects (BattleAiNav.cs, BattleAiMove.cs, BattleAI_Move.cpp). The stage
    //      queries go through the collision manager (FUN_02083AB8() = battle map +0x8C) to the battle callbacks of
    //      FUN_02161BBC; "map" below is the stage map object (+0x10 info, +0x14 the 8-byte cells, +0x18 the 0x18-byte
    //      floor records {s32 x, y, w, h (1/256 px), s16 left link +0x10, s16 right link +0x12, s8 kind +0x14, u8 flags
    //      +0x15, s16 +0x16 index into map +0x1C (0x34-byte entries)}). Defaults = no stage data (no floors). ----
    /// <summary>FUN_0207D2A8 → +0x128 = 0x0207E4C8: the floor record count, map +0x10 → +0x2E (u16).</summary>
    int NavRecordCount => 0;
    /// <summary>FUN_02083760(rec, out) → +0x138 = 0x0207E2E0 → 0x0216293C: −1 (nothing written) when rec is not in
    /// [0, count); else copies the record's {x, y, w, h} to <paramref name="box"/> and returns its kind (+0x14, s8).</summary>
    sbyte NavRecordBox(int rec, Span<int> box) => -1;
    /// <summary>FUN_02083AEC → +0x12C = 0x0207E4D8: record +0x15 bit 2 (4).</summary>
    bool NavRecordActive(int rec) => false;
    /// <summary>FUN_02083B0C → +0x124 = 0x0207E338 case 7: (u16)0x02162DC4(rec) | 0x02162E0C(rec) &lt;&lt; 16, i.e. the left
    /// (+0x10) / right (+0x12) link, or for kind 2 when −1: map +0x1C entry [+0x16] +0x28 / +0x2A.</summary>
    int NavRecordLinks(int rec) => -1;
    /// <summary>FUN_02083B2C → 0x0207E338 case 8: map +0x1C entry [record +0x16] +0x2C == 3.</summary>
    bool NavRecordFlag8(int rec) => false;
    /// <summary>FUN_02083B4C → +0x118 = 0x0207E2B0 → 0x02162D38(x, y): false when a moving floor of the map +0x30 list
    /// (FUN_02085D00: record active, y &lt; record y, x in [x, x + w]) is below; else scans the cells down from (x, y):
    /// kinds 0 and 0xB continue, kind 7 (pit) → true, any other kind or leaving the 64×64 grid → false.</summary>
    bool NavPitBelow(int x, int y) => false;
    /// <summary>FUN_020837B0 → +0x110 = 0x0207E06C: the floor record below a point (0x02162A80: the first cell with a
    /// record and flag 0, scanning down), or the record (+0xA0) of a moving-floor object (map list +0x98) whose top is
    /// closer; −1 when none.</summary>
    short NavRecordAt(int x, int y) => -1;
    /// <summary>FUN_020836B4 → +0x10C = 0x0207E018: the kind of the cell at the point is 0 in ov06 table 0x02171538.</summary>
    bool NavPointClear(int x, int y) => true;
    /// <summary>Collision object (chara +0x1A8 → +0x10) +0x90 + 2i (s16, i = 0/1): the floor records the character
    /// stands on (read by move mode 1, 0x02177C60); −1 when none.</summary>
    short CharaFloorRecord(int player, int i) => -1;
    /// <summary>FUN_020839A8(chara +0x1A8 object): its body box (+0x2C bit 0x40 ? +0x30 : +0x10 → +0x70); null when none.</summary>
    BattleBox? AiBodyBox(int player) => null;
    /// <summary>ov06 0x0215DA74(chara): calls chara +0x1D4 once and returns the result. That is the character's dash
    /// double-tap detector (0x0215DA84 → 0x0215DAB0 → 0x0215DACC → 0x0215DB24, counter +0x1DE), so the call advances
    /// it, as in the original (move mode 7).</summary>
    int CharaDashStep(int player) => 0;
    /// <summary>The stage name of 0x02092D08[battle +0x160] (used for <c>chr/ai/move/&lt;stage&gt;/…</c>); null when unknown.</summary>
    string? MoveStageName => null;
    /// <summary>A file of chr/ChrBin.aar (e.g. the move file); null when it does not exist.</summary>
    byte[]? AiFile(string path) => null;
    /// <summary>Save image (0x020B02B8) +0xA14 bit <paramref name="n"/> (read by the result rating 0x021793A8).</summary>
    bool SaveFlagA14(int n) => false;

    /// <summary>The original stops here (an ARM data abort); the port halts the game (JusGame.Halt). Test worlds throw.</summary>
    void Abort(string reason) => throw new InvalidOperationException(reason);
}

/// <summary>A character-owned object read by the attack command FUN_0217CAB4 (see <see cref="IBattleAiWorld.Shot"/>).</summary>
public sealed class AiShot
{
    public sbyte Kind { get; init; }   // +0x1A (5 and 0x11 are steered)
    public int X { get; init; }        // move +0xC
    public int Y { get; init; }        // move +0x10
}

/// <summary>A deck koma node (deck +0x558 list entry) with the fields BattleAIDeck_Create 0x02174330 / FUN_0217569C read.</summary>
public sealed class AiKomaNode
{
    /// <summary>+0x40: 0 battle koma, 1 support koma (others are skipped).</summary>
    public byte Kind { get; init; }
    /// <summary>+0x43 / +0x44 and the +0xE nibbles: the koma's cell position (cell x = +0x43 + (+0xE &amp; 0xF), y = +0x44 +
    /// (+0xE &gt;&gt; 4)); pixel centre = cell · 0x30 + 0x18.</summary>
    public byte X43 { get; init; }
    public sbyte Y44 { get; init; }
    public byte NibblesE { get; init; }
    /// <summary>+0xF flags (bit 0x10 → record +0x68 |= 0x17).</summary>
    public byte FlagsF { get; init; }
    /// <summary>+0x10 / +0x11 (s8): passed to BattleAIMove_Create.</summary>
    public sbyte S10 { get; init; }
    public sbyte S11 { get; init; }
    /// <summary>+0x13: the koma type (opponent-type weights 0x021810B0).</summary>
    public byte Type13 { get; init; }
    /// <summary>+0x16 max HP, +0x18 HP (s16, read every frame).</summary>
    public Func<short> MaxHp { get; init; } = () => 0;
    public Func<short> Hp { get; init; } = () => 0;
    /// <summary>+0x3C flags (bit 0x1000: not counted as alive).</summary>
    public Func<uint> Flags3C { get; init; } = () => 0;
    /// <summary>Chara data (+0x34) +7: the character id.</summary>
    public byte CharaId { get; init; }
    /// <summary>FUN_02076CE0(deck, cell) +8: the cell size class (3.. ; attack numbers 0xD/0xE shift by (size − 3)·2).</summary>
    public byte CellSize { get; init; }
    /// <summary>FUN_02078514(node, i) / FUN_0207853C(node, i) for i = 0..3 (link masks / link values).</summary>
    public uint[] LinkMask { get; init; } = new uint[4];
    public ushort[] LinkValue { get; init; } = new ushort[4];
}

/// <summary>An object-manager object as FUN_02173410 / FUN_0217F244 read it.</summary>
public sealed class AiFieldObject
{
    /// <summary>+0x2C flags (bits 1 | 8 skip the object).</summary>
    public uint Flags2C { get; set; }
    /// <summary>+0x10 → +0x70: the body box {x, y, half-w, half-h} (null when none) and +0x10 → +0x34 flags.</summary>
    public short[]? Box { get; set; }
    public uint Col34 { get; set; }
    /// <summary>+0x10 → +0x3C: the object's collision mask, tested against the CPU character's col +0x34 by task 0x96000
    /// (FUN_0217EE38).</summary>
    public uint Col3C { get; set; }
    /// <summary>+0x10 → +0x5C: position (pixel &lt;&lt; 8).</summary>
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>+0x39: the gimmick kind (switch in FUN_02173410).</summary>
    public byte Kind39 { get; set; }
    /// <summary>+0x30 → +0x20 (s16) and +0x30 → +0x22 (u8).</summary>
    public short Data20 { get; set; }
    public byte Data22 { get; set; }
    /// <summary>+0x10: the object's battle collision object (compared with a contact's box owner by FUN_021760E4
    /// kind 3). Null when not modelled.</summary>
    public BattleHitObject? Col { get; set; }
    /// <summary>+0x10 → +0x78: the contact bits (2 grounded, 0x400000) read by action state 5 (0x0217F9A8). The
    /// object must be the same instance on every frame (state 5 keeps it at AI object +0x88).</summary>
    public uint Col78 { get; set; }
}
