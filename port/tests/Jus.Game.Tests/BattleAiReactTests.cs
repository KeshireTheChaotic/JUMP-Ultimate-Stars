using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov11;

namespace Jus.Game.Tests;

/// <summary>The CPU reaction task 0x96000 (FUN_0217EE38, BattleAiReact.cs).</summary>
public sealed class BattleAiReactTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);

    private static (BattleAi Ai, BattleAiPlayer Cpu) Make()
    {
        var w = new ReactWorld();
        var ai = new BattleAi(w, BattleAiTables.From(Tables.Value), null, 2, new Mt19937(3));
        ai.Bind(0, false);
        var cpu = ai.Bind(1, true);
        BattleAi.SetMode(cpu, 1);
        return (ai, cpu);
    }

    [Fact]
    public void TheDownHoldIsReleasedAfter0x11Frames()
    {
        var (ai, cpu) = Make();
        cpu.Pad.Held = 2;
        int n = 0;
        while ((cpu.Pad.Held & 2) != 0 && n < 40) { ai.React.Task(cpu); n++; }
        Assert.Equal(0x12, n);                                   // 0x0217E454: released when +0x7D was already > 0x10
    }

    [Fact]
    public void DownThenAThenReleaseOnLanding()
    {
        var (ai, cpu) = Make();
        cpu.F7C = 5;                                             // 0x0217ED9C
        cpu.FlagsD4 &= ~2u;
        ai.React.Task(cpu);
        Assert.Equal(2u, cpu.Pad.Held & 0x12);
        ai.React.Task(cpu);
        Assert.Equal(0x12u, cpu.Pad.Held & 0x12);
        ai.React.Task(cpu);
        Assert.Equal(0x12u, cpu.Pad.Held & 0x12);               // still airborne
        cpu.FlagsD4 |= 2;
        ai.React.Task(cpu);
        Assert.Equal(0u, cpu.Pad.Held & 0x12);
        Assert.Equal(0, cpu.F7C);
    }

    [Fact]
    public void NonCpuObjectsDoNotReact()
    {
        var (ai, _) = Make();
        var human = ai.Players[0];
        human.Pad.Held = 2;
        for (int i = 0; i < 0x20; i++) ai.React.Task(human);
        Assert.Equal(2u, human.Pad.Held);                        // +0xD4 bit 0 clear: FUN_0217EE38 returns at once
    }

    internal sealed class ReactWorld : IBattleAiWorld
    {
        public Dictionary<string, byte[]> Files { get; } = [];
        private readonly AiKomaNode[] _komas =
        [
            new AiKomaNode { Kind = 0, CharaId = 1, CellSize = 3, MaxHp = () => 0x1000, Hp = () => 0x1000 },
            new AiKomaNode { Kind = 0, CharaId = 1, CellSize = 3, MaxHp = () => 0x1000, Hp = () => 0x1000 },
        ];
        public int Kind => 0;
        public int RuleId => 1;
        public int Rank(int player) => -1;
        public bool TeamBattle => false;
        public sbyte Team(int player) => 0;
        public int SetupMode => 0;
        public int FrameCounter => 0;
        public int AiParamIndex(int player) => 1;
        public sbyte State(int player) => 0;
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
        public int PosX(int player) => player == 0 ? 0x8000 : 0x18000;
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
