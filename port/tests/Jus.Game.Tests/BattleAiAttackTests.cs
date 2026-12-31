using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov11;

namespace Jus.Game.Tests;

/// <summary>The CPU's attack half: probes (BattleAiProbe.cs), the command node, the attack state (BattleAiAttack.cs).</summary>
public sealed class BattleAiAttackTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);
    private static BattleAiTables AiTables => BattleAiTables.From(Tables.Value);
    private static readonly Lazy<AlarArchive> ChrBin = new(() =>
        new AlarArchive(Dscp.Unpack(RomAssetsForTests.Instance.Read("chr/ChrBin.aar"))));
    private static byte[] ChrBinFile(string name) => ChrBin.Value.Read(ChrBin.Value.Find(name)!);

    /// <summary>Player 0's hurt box (a node with +0x10 = hurt | player bit, +0x14 = 0x200000 as FUN_0207D440 sets).</summary>
    private static void AddHurtBox(BattleColManager man, IBattleAiWorld w, int player)
    {
        var obj = new BattleColObj { Owner = new BattleHitObject(), Position = w.CharacterNode(player).Position };
        man.Objects.Add(obj);
        var node = man.AddWork(obj, 0x100, _ => new BattleHitBox { Owner = obj.Owner, Flags14 = 0x20000000u | 1u << player, Flags1C = 0x200000 });
        node.Count = 1;
        node.Rects[0] = new BattleBox(0, -24, 16, 24);
        man.SetOn(node, true);
    }

    [Fact]
    public void CommandTableMapsAttackOneToTheBPress()
    {
        // 0x02181478[1] = 0x0217D930 (hold 0x20 for 4 frames), [11] = 0x0217DF18 (0x4000), [23] = 0
        var world = new TestWorld();
        var ai = new BattleAi(world, AiTables, ChrBinFile(BattleAiParamFile.Path), 2, new Mt19937(7));
        var o = ai.Players[1];
        ai.Attack.Command(o, 1);
        var held = new List<uint>();
        for (int i = 0; i < 6; i++) { ai.Attack.CommandTask(o); held.Add(o.Pad.Held); }
        Assert.Equal([0x20u, 0x20u, 0x20u, 0x20u, 0u, 0u], held);
        Assert.Equal(0x0217D92Cu, ai.Attack.Fields(o).Command.Handler);         // back to idle
        ai.Attack.Command(o, 11);
        ai.Attack.CommandTask(o);
        Assert.Equal(0x4000u, o.Pad.Held);
    }

    [Fact]
    public void ProbeReportsTheHurtBoxItReaches()
    {
        var world = new TestWorld { X0 = 0x16000 };                               // 32 px left of the CPU
        world.Files["bb_b_01"] = ChrBinFile("chr/ai/bb_b_01.bin");
        var man = new BattleColManager();
        world.Man = man;
        var probes = new BattleAiProbes(world, AiTables);
        var deck = new BattleAiDeck(world, AiTables, 1) { Probes = probes };
        var r = deck.Battle[0];
        AddHurtBox(man, world, 0);
        Assert.True(probes.Place(1, r, 1, 0));                                    // FUN_02174EBC(record, 1, slot 0)
        Assert.Equal(1, r.Probe.AttackNo[0]);
        man.Step();                                                               // FUN_0207B3EC
        probes.Read(r, 0, 0, 1, []);                                              // FUN_021760E4 kind 0
        Assert.Equal(1u, r.Contact6C0);                                           // player 0's low byte
        // out of reach: no contact
        r.Contact6C0 = 0;
        world.X0 = -0x40000;
        man.Step();
        probes.Read(r, 0, 0, 1, []);
        Assert.Equal(0u, r.Contact6C0);
        // FUN_02175144 removes it from the manager
        probes.Remove(r, 0);
        Assert.Single(man.Objects);
        Assert.Equal(-1, r.Probe.AttackNo[0]);
    }

    [Fact]
    public void FreeIsTrueOutsideTheList021810EC()
    {
        // FUN_0217335C returns 1 at the list end and 0 on a match (asm 0x02173370 / 0x0217339C)
        var world = new TestWorld();
        var ai = new BattleAi(world, AiTables, ChrBinFile(BattleAiParamFile.Path), 2, new Mt19937(7));
        world.StateOf = 0;
        Assert.True(ai.Attack.Free(0, false));
        world.StateOf = 7;                                                        // the list's first entry
        Assert.False(ai.Attack.Free(0, false));
    }

    [Fact]
    public void AttackStateIsDeterministicAndPresses()
    {
        string Run(out bool pressed)
        {
            var world = new TestWorld { X0 = 0x16000 };
            world.Files["bb_b_01"] = ChrBinFile("chr/ai/bb_b_01.bin");
            var man = new BattleColManager();
            world.Man = man;
            var ai = new BattleAi(world, AiTables, ChrBinFile(BattleAiParamFile.Path), 2, new Mt19937(42));
            ai.Bind(0, false);
            var cpu = ai.Bind(1, true);
            BattleAi.SetMode(cpu, 1);
            ai.SetDisabled(cpu, 0, false);
            AddHurtBox(man, world, 0);
            ai.Attack.Move = new Navigating();   // a move object that is still on its way (+0x180 bit 4 clear)
            pressed = false;
            var trace = new System.Text.StringBuilder();
            for (int f = 0; f < 600; f++)
            {
                ai.LatchDevices();
                ai.RunTasks();
                man.Step();
                pressed |= cpu.Pad.Held != 0 || cpu.Pad.Pulse != 0;
                trace.Append(cpu.Action).Append(cpu.F39).Append(cpu.F3A).Append(',').Append(cpu.Pad.Held).Append(';');
            }
            return trace.ToString();
        }
        string a = Run(out bool pa);
        Assert.Equal(a, Run(out _));
        Assert.Contains(";2", a);                                                 // the think picked the attack state
        Assert.True(pa);                                                          // and the command node pressed a button
        Assert.Contains(";23", a);                                                // via step 3 (0x0217B8F8)

    }

    /// <summary>Navigation test double: a move object exists and has not arrived; every call is a no-op.</summary>
    private sealed class Navigating : IBattleAiMoveHooks
    {
        public bool HasMove(BattleAiPlayer o) => true;
        public uint Flags180(BattleAiPlayer o) => 0;
        public void ClearFlags180(BattleAiPlayer o, uint bits) { }
        public byte State18B(BattleAiPlayer o) => 0;
        public void Reset(BattleAiPlayer o) { }
        public void GoTo(BattleAiPlayer o, int x, int y, int floorRecord) { }
        public void Approach(BattleAiPlayer o, int x, int y) { }
    }

    private sealed class TestWorld : IBattleAiWorld
    {
        public Dictionary<string, byte[]> Files { get; } = [];
        public int X0 = 0x8000;
        public sbyte StateOf;
        public BattleColManager? Man;
        private readonly AiKomaNode[] _komas =
        [
            new AiKomaNode { Kind = 0, CharaId = 1, CellSize = 3, MaxHp = () => 0x1000, Hp = () => 0x1000 },
            new AiKomaNode { Kind = 0, CharaId = 1, CellSize = 3, MaxHp = () => 0x1000, Hp = () => 0x1000 },
        ];
        public BattleColManager? Collision => Man;
        public int Kind => 0;
        public int RuleId => 1;
        public int Rank(int player) => -1;
        public bool TeamBattle => false;
        public sbyte Team(int player) => 0;
        public int SetupMode => 0;
        public int FrameCounter => 0;
        public int AiParamIndex(int player) => 1;
        public sbyte State(int player) => StateOf;
        public ushort StatusA(int player) => 0;
        public ushort StatusB(int player) => 0;
        public sbyte AttackNumber(int player) => 0;
        public short CharaCC(int player) => 0;
        public byte CharaDB(int player) => 0;
        public ushort Chara100(int player) => 0;
        public short Chara110(int player) => 0;
        public uint Chara128(int player) => 0;
        public byte Chara1EC(int player) => 0;
        public bool Status0215922C(int player) => false;
        public bool FacingFlag(int player) => player == 1;
        public uint Col3C(int player) => 0;
        public uint Col40(int player) => 0;
        public uint Col78(int player) => 2;
        public byte Col9C(int player) => 0;
        public int PosX(int player) => player == 0 ? X0 : 0x18000;
        public int PosY(int player) => 0x10000;
        public short MoveVy(int player) => 0;
        public (short Record, sbyte Kind, int FloorY) FloorAt(int x, int y) => (1, 1, 0x10000);
        public bool FloorKindUsable(sbyte kind) => true;
        public IReadOnlyList<AiKomaNode>? Komas(int player) => [_komas[player]];
        public AiKomaNode? CurrentKoma(int player) => _komas[player];
        public AiKomaNode? CurrentSupport(int player) => null;
        public int Deck5C8(int player) => 0;
        public byte Deck5CC(int player) => 4;
        public byte Deck5CD(int player) => 4;
        public byte BattleKomaCount(int player) => 1;
        public byte SupportKomaCount(int player) => 0;
        public byte[]? AttackFile(AiKomaNode koma) => Files.GetValueOrDefault("bb_b_01");
        public IReadOnlyList<AiFieldObject> FieldObjects(int category) => [];
    }
}
