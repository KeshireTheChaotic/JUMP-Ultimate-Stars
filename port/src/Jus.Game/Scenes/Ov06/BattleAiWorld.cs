using Jus.Game.Assets;
using Jus.Game.Scenes.Ov11;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The battle's side of <see cref="IBattleAiWorld"/>: each member reads the port field that stands for the original
/// one named on the interface. Values the port does not model yet are documented where they are returned.
/// </summary>
internal sealed class BattleAiWorld(
    BattleSetup setup,
    GameGlobals globals,
    Func<int, BattleScene.Fighter?> fighter,
    Func<int, BattleDeck?> deck,
    Func<BattleFlow?> flow,
    BattleStageCollision? stage,
    JusTables.BattleCollisionTables? collisionTables,
    Func<int, int, BattleCharaParams>? charaParams,
    BattleChrBTable? chrB,
    JusTables? tables,
    ResourceManager res,
    BattleColManager? colMan = null,
    Func<BattleMapFloorCollision?>? floorCol = null) : IBattleAiWorld
{
    private readonly Dictionary<BattleDeckKoma, AiKomaNode> _nodes = [];

    public int Kind => setup.Kind;
    public int RuleId => flow()?.Rules.Rule ?? 0;
    public int Rank(int player) => flow()?.Rules.Rank[player] ?? 0;
    public bool TeamBattle => globals.Battle.Raw[0x2D] != 0;                          // 0x020AFEBD
    public sbyte Team(int player) => (sbyte)globals.Battle.Raw[0x2E + player];          // 0x020AFEBE + p
    public int SetupMode => globals.Battle.I32(0x10);                                    // 0x020AFEA0
    public int FrameCounter => flow()?.FrameCounter ?? 0;                                // 0x020A0F10
    /// <summary>FUN_02070CDC(p) = 0x020B0004 + p·0x4C (<see cref="GameGlobals.PlayerRecords"/>), +0x34: filled by
    /// FUN_020708E4's record copies and, for mission CPUs, by FUN_0207538C.</summary>
    public int AiParamIndex(int player) => globals.PlayerRecords.Of(player)[0x34];

    private BattleCharacter? Chara(int p) => fighter(p)?.Chara;
    private BattleFighterCombat? Combat(int p) => fighter(p)?.Link?.Combat;

    public sbyte State(int player) => (sbyte)(Chara(player)?.Slot.Id ?? 0);
    public ushort StatusA(int player) => (ushort)(Chara(player)?.Status0 ?? 0);
    public ushort StatusB(int player) => (ushort)(Chara(player)?.Status1 ?? 0);
    public uint CharaC4(int player) => Combat(player)?.CancelMask ?? 0;
    public sbyte Chara115(int player) => Combat(player)?.StunTimer ?? -1;
    public byte Chara11D(int player) => Combat(player)?.Flags11D ?? 0;
    public sbyte AttackNumber(int player) => Combat(player)?.Attack ?? 0;
    public short CharaCC(int player) => Combat(player)?.Walk ?? 0;
    public byte CharaDB(int player) => Chara(player)?.LandingFrames ?? 0;
    public ushort Chara100(int player) => Combat(player)?.Reaction ?? 0;
    public short Chara110(int player) => Combat(player)?.DownTimer ?? 0;
    public uint Chara128(int player) => Chara(player)?.AbilityBits ?? 0;
    public byte Chara1EC(int player) => Chara(player)?.InLag ?? 0;
    /// <summary>0x0215922C (read from the overlay bytes): chara +0xA2 == 0 → 0, else status data (+0x98) +0 bit 0x20.
    /// (BattleFighterLink.Status.cs: slot 1's timer and its state.bin flags.)</summary>
    public bool Status0215922C(int player) =>
        fighter(player)?.Link is { } l && l.Chara.StatusSlots[1] is { Timer: not 0 } s && l.Statuses is { } t && s.Data >= 0
        && (t.Flags(s.Data) & 0x20) != 0;
    /// <summary>FUN_0217568C: the character node's flip flag.</summary>
    public bool FacingFlag(int player) => fighter(player)?.FacingLeft ?? false;

    public uint Col3C(int player) => fighter(player)?.Col3C ?? 0;
    public uint Col40(int player) => fighter(player)?.Col?.Flags40 ?? 0;
    public uint Col78(int player) => fighter(player)?.Col?.Flags78 ?? 0;
    /// <summary>col +0x88 / +0x8C: the floor-edge distances of the +0x100 pass 0x0207F050 (BattleStageEdge.cs).</summary>
    public int Col88(int player) => fighter(player)?.Col?.Edge88 ?? 0;
    public int Col8C(int player) => fighter(player)?.Col?.Edge8C ?? 0;
    /// <summary>Collision object +0x9C: written by the stage contact 0x0207E864 (not an exported function; read from the
    /// assembly) and cleared each frame by FUN_0207F480.</summary>
    public byte Col9C(int player) => fighter(player)?.Col?.FloorKind9C[0] ?? 0;
    public int PosX(int player) => fighter(player)?.Move.X ?? 0;
    public int PosY(int player) => fighter(player)?.Move.Y ?? 0;
    public (Func<(int X, int Y)> Position, Func<bool> Flip) CharacterNode(int player)
    {
        if (fighter(player) is not { } f) return (() => (0, 0), () => false);
        var node = f.Move.Node;                                                    // stays the same one when the character switches
        return (() => (node.X << 4, node.Y << 4), () => node.Flipped);
    }
    public short MoveVy(int player) => fighter(player)?.Move.Vy ?? 0;

    /// <summary>FUN_020837E0 → collision manager +0x144 = FUN_0207E148 (battle table ov06 0x02161C68): the nearest
    /// object floor of manager list +0x98 under the point, else the stage grid FUN_02162AD4. The moving floors are
    /// object floors (<see cref="BattleMapFloorCollision"/>).</summary>
    public (short Record, sbyte Kind, int FloorY) FloorAt(int x, int y)
    {
        var grid = stage?.FloorUnder(x, y) ?? (-1, -1, 0);
        return floorCol?.Invoke() is { } fc ? fc.FloorUnder(x, y, grid) : grid;    // list +0x98 (BattleMapFloorCol.cs)
    }
    /// <summary>FUN_02083ACC → FUN_0207D220 → +0x124 = FUN_0207E338 case 0: the floor-contact table 0x02171548.</summary>
    /// Kinds are 0..15 in the stage data; a larger index (e.g. −1 = no floor, 0xFF) would read past the 16-byte table
    /// into the next one (0x02171558) in the original — not reproduced, false here.</summary>
    public bool FloorKindUsable(sbyte kind) =>
        collisionTables is { } t && (byte)kind < t.FloorContact.Length && t.FloorContact[(byte)kind] != 0;

    public IReadOnlyList<AiKomaNode>? Komas(int player) => deck(player) is { } d ? [.. d.Nodes.Select(Node)] : null;
    public AiKomaNode? CurrentKoma(int player) => deck(player)?.Current is { } k ? Node(k) : null;
    public AiKomaNode? CurrentSupport(int player) => deck(player)?.Support is { } k ? Node(k) : null;
    public int Deck5C8(int player) => deck(player)?.Gauge ?? 0;
    public byte Deck5CC(int player) => (byte)(deck(player)?.GaugeLevelMax ?? 0);
    public byte Deck5CD(int player) => (byte)(deck(player)?.GaugeLevel ?? 0);
    /// <summary>+0x5E0 / +0x5E1: FUN_02077610 counts the list's nodes of kind 0 / 1.</summary>
    public byte BattleKomaCount(int player) => (byte)(deck(player)?.Nodes.Count(n => n.Kind == 0) ?? 0);
    public byte SupportKomaCount(int player) => (byte)(deck(player)?.Nodes.Count(n => n.Kind == 1) ?? 0);

    public byte[]? AttackFile(AiKomaNode koma)
    {
        var names = koma.Kind == 0 ? tables?.BattleCharaNames : tables?.HelpCharaNames;
        if (names is null || koma.CharaId >= names.Length) return null;
        try { return res.Read("chr/ai/" + names[koma.CharaId].Name + ".bin"); }
        catch (FileNotFoundException) { return null; }                               // FUN_02033BB8 false
    }

    // ---- probes / attack state (BattleAiProbe.cs / BattleAiAttack.cs)
    /// <summary>FUN_02083AB8() +0xEC: the battle's collision engine (the probes are objects in it).</summary>
    public BattleColManager? Collision => colMan;
    /// <summary>FUN_020836B4 → collision manager +0x10C = FUN_0207E018 (battle table ov06 0x02161C68[4]): the kind of the
    /// cell at the point (FUN_02161BAC) has a 0 in table 0x02171538.</summary>
    public bool StageTest(int x, int y)
    {
        if (stage is null || tables is null) return false;
        int kind = stage.KindAt(x, y);
        return tables.ReadRange(0x02171538u + (uint)(kind & 0xFF), 1)[0] == 0;
    }
    public byte CharaF3(int player) => Combat(player) is { GroundCancel: true } ? (byte)1 : (byte)0;   // +0xF3
    public byte CharaF4(int player) => Combat(player) is { AirCancel: true } ? (byte)1 : (byte)0;      // +0xF4
    public byte CharaD8(int player) => Chara(player)?.MaxAirActions ?? 0;                               // +0xD8
    public byte CharaD9(int player) => Chara(player)?.AirActions ?? 0;                                  // +0xD9
    public uint Col158(int player) => fighter(player)?.Col?.Dealt158 ?? 0;                              // col +0x158
    public uint Col34(int player) => fighter(player)?.Col?.Flags34 ?? 0;                                // col +0x34
    public byte Chara1E7(int player) => (byte)(Chara(player)?.Work1E7 ?? 0);                          // chara +0x1E7

    /// <summary>bin/chr_s.bin (*(0x0214BD80 + 0x48)), for <see cref="SupportOffset"/>.</summary>
    public BattleChrSTable? ChrS { get; init; }
    /// <summary>FUN_021751CC's support offset: the s8 bytes +2 / +3 at chr_s + node +0x41 · 0x14 + (koma record +8) · 8 — the
    /// CPU indexes by the size class itself, not size − 1 as the deck's FUN_02077CB8 / FUN_02078110 do, so it reads the
    /// next 8 bytes of the record (for type 2 the s16 pair at +0x10). Kept as read.</summary>
    public (sbyte X, sbyte Y) SupportOffset(AiKomaNode koma)
    {
        if (ChrS is not { } t) return (0, 0);
        int o = koma.CharaId * BattleChrSTable.RecordSize + koma.CellSize * 8;
        var raw = t.Raw;
        if (o < 0 || o + 4 > raw.Length) return (0, 0);
        return ((sbyte)raw[o + 2], (sbyte)raw[o + 3]);
    }

    // ---- navigation (BattleAiNav.cs / BattleAiMove.cs): the battle map queries, from the stage grid
    public int NavRecordCount => stage?.RecordCount ?? 0;                                   // map info +0x2E
    public sbyte NavRecordBox(int rec, Span<int> box) => stage?.RecordBox(rec, box) ?? -1;  // 0x0216293C
    public bool NavRecordActive(int rec) =>                                                 // 0x0207E4D8: +0x15 bit 4
        stage is not null && rec >= 0 && rec < stage.RecordCount && (stage.RecordByte(rec, 0x15) & 4) != 0;
    public int NavRecordLinks(int rec) => stage is null ? -1                                // 0x0207E338 case 7
        : (ushort)stage.RecordLink(rec, false) | stage.RecordLink(rec, true) << 16;
    public bool NavRecordFlag8(int rec) => stage?.RecordTableKind3(rec) ?? false;           // 0x0207E338 case 8
    /// <summary>0x02162D38, with the moving-floor test (map +0x30, FUN_02085D00) through <see cref="BattleStageCollision.MoveFloorAt"/>.</summary>
    public bool NavPitBelow(int x, int y) => stage?.PitBelow(x, y) ?? false;
    /// <summary>0x0207E06C: the object floors of list +0x98 against the grid's 0x02162A80 (BattleMapFloorCol.cs).</summary>
    public short NavRecordAt(int x, int y)
    {
        if (stage is null) return -1;
        short grid = stage.RecordBelow(x, y);
        if (floorCol?.Invoke() is not { } fc) return grid;
        return fc.RecordUnder(x, y, grid, r => { Span<int> box = stackalloc int[4]; stage.RecordBox(r, box); return box[1]; });
    }
    public bool NavPointClear(int x, int y) => StageTest(x, y);                             // 0x0207E018
    public BattleBox? AiBodyBox(int player) => fighter(player)?.Box;                        // FUN_020839A8
    public int CharaDashStep(int player) => Chara(player)?.DashStep() ?? 0;                 // 0x0215DA74
    public string? MoveStageName => setup.Stage >= 0 && tables is not null && setup.Stage < tables.Stages.Length
        ? tables.Stages[setup.Stage].Name : null;                                           // 0x02092D08[+0x160]
    public byte[]? AiFile(string path)
    {
        try { return res.Read(path); } catch (FileNotFoundException) { return null; }
    }
    public bool SaveFlagA14(int n) => (globals.Save.Image.Data[0xA14 + (n >> 3)] & (1 << (n & 7))) != 0;   // save +0xA14
    public short CharaFloorRecord(int player, int i) => fighter(player)?.Col?.FloorRec90[i] ?? -1;   // col +0x90 + 2i

    /// <summary>The CPU reads categories 0, 5 (gimmicks: FUN_02083CD8 by +0x34, 0x1000 / 0x82000) and 1–3 (0x100 / 0x200 /
    /// 0x400: items), filled from the object manager (BattleMapItem.cs / BattleMapGimmick.cs objects; Moving floors
    /// are category 4 and grips 8, which the CPU does not read).
    /// FUN_0208369C(category): the object manager's lists (BattleScene.Objects.cs; set by the scene).</summary>
    public IReadOnlyList<AiFieldObject> FieldObjects(int category) => FieldObjectSource?.Invoke(category) ?? [];
    public Func<int, IReadOnlyList<AiFieldObject>>? FieldObjectSource { get; set; }
    /// <summary>The game's halt (JusGame.Halt) for the original's data aborts.</summary>
    public Action<string>? AbortSink { get; set; }
    public void Abort(string reason) { if (AbortSink is { } a) a(reason); else throw new InvalidOperationException(reason); }
    /// <summary>Note track +0x80 / +0x84 of player p's character object (BattleScene.Objects.cs; set by the scene).</summary>
    public AiShot? Shot(int player, int slot) => ShotSource?.Invoke(player, slot);
    public Func<int, int, AiShot?>? ShotSource { get; set; }

    private AiKomaNode Node(BattleDeckKoma k)
    {
        if (_nodes.TryGetValue(k, out var n)) return n;
        var node = k.Node;
        // +0x10 / +0x11 come from chr_b only for battle koma (FUN_02077C0C); the support handler FUN_02077CB8 leaves them 0
        // (and a support character id indexes chr_s, not chr_b)
        var prm = k.Kind == 0 ? charaParams?.Invoke(k.Character, node.Koma.ShapeGroup) : null;
        var mask = new uint[4];
        var value = new ushort[4];
        if (chrB is not null && k.Character < chrB.Count)
        {
            var r = chrB.Record(k.Character);                                        // FUN_02078514 / FUN_0207853C
            for (int i = 0; i < 4; i++)
            {
                mask[i] = BitConverter.ToUInt16(r[(0x24 + i * 2)..]);
                value[i] = r[0x2C + i];
            }
        }
        n = new AiKomaNode
        {
            Kind = (byte)k.Kind,
            X43 = (byte)node.X,
            Y44 = (sbyte)node.Y,
            NibblesE = (byte)(node.FirstPart.X & 0xF | (node.FirstPart.Y & 0xF) << 4),
            FlagsF = (byte)node.Flags,
            S10 = (sbyte)(prm?.WalkRank ?? 0),
            S11 = (sbyte)(prm?.JumpRank ?? 0),
            Type13 = (byte)k.Class,
            MaxHp = () => (short)k.MaxHp,
            Hp = () => (short)k.Hp,
            Flags3C = () => (uint)k.Flags,
            CharaId = (byte)k.Character,
            CellSize = (byte)node.Koma.ShapeGroup,
            LinkMask = mask,
            LinkValue = value,
        };
        _nodes[k] = n;
        return n;
    }
}
