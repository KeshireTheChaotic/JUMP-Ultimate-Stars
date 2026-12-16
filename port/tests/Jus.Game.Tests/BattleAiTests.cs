using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov11;

namespace Jus.Game.Tests;

public sealed class BattleAiTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);
    private static BattleAiTables AiTables => BattleAiTables.From(Tables.Value);
    private static readonly Lazy<AlarArchive> ChrBin = new(() =>
        new AlarArchive(Dscp.Unpack(RomAssetsForTests.Instance.Read("chr/ChrBin.aar"))));
    private static byte[] ChrBinFile(string name) => ChrBin.Value.Read(ChrBin.Value.Find(name)!);

    [Fact]
    public void Ov11TablesAreExported()
    {
        var t = AiTables;
        Assert.Equal(64u, t.RandomThreshold(0));             // 0x0218190C
        Assert.Equal(243u, t.RandomThreshold(7));
        Assert.Equal(0, t.S8(BattleAiTables.AttackRecordIndex + 1));   // 0x02181100: attack 1 → record 0
        Assert.Equal(8, t.S8(BattleAiTables.BusyStates));     // 0x021810A8 = {8, 17, 18, 19, 21, −1}
        Assert.Equal(96, t.LevelWeight(1));                   // 0x02181970
    }

    [Fact]
    public void AiParamFileHas89Records()
    {
        var f = new BattleAiParamFile(ChrBinFile(BattleAiParamFile.Path));
        Assert.Equal(89, f.Count);
        Assert.Equal(0x30, f.Record(0).Length);
    }

    [Fact]
    public void PadLatchesHeldAndOneFramePulses()
    {
        var pad = new BattleAiPad { Held = 0x8, Pulse = 0x10 };
        pad.Latch();
        Assert.Equal(0x18u, pad.Current);
        Assert.Equal(0u, pad.Previous);
        pad.Latch();
        Assert.Equal(0x8u, pad.Current);                     // the pulse lasted one frame
        Assert.Equal(0x18u, pad.Previous);
        Assert.Equal(0x18u, pad.RecentOr);
        var (held, prev) = pad.Words;
        Assert.Equal(PadButtons.Left, held);
        Assert.Equal(PadButtons.Left | PadButtons.A, prev);
    }

    [Theory]
    [InlineData(5, 3, 5)]     // 3 keeps
    [InlineData(5, 4, 7)]     // +3, cap 7
    [InlineData(2, 7, 5)]
    [InlineData(5, 0, 2)]     // −3
    [InlineData(1, 2, 0)]     // below 2 → 0
    [InlineData(2, 1, 255)]   // 2 − 3 wraps (byte arithmetic of 0x021731E4)
    public void LevelSetterFollows0217319C(int start, int arg, int expected)
    {
        var o = new BattleAiPlayer(0) { Level = (byte)start };
        BattleAi.SetLevel(o, arg);
        Assert.Equal(expected, o.Level);
    }

    [Fact]
    public void StateChecksAreDeterministicForASeed()
    {
        var rec = new BattleAiParamFile(ChrBinFile(BattleAiParamFile.Path)).Record(1);
        string Run()
        {
            var st = new BattleAiState(rec, new Mt19937(1234), AiTables);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < 64; i++)
            {
                sb.Append(st.Check8() ? '1' : '0').Append(st.CheckF() ? '1' : '0').Append(st.Try(0x22) ? '1' : '0');
                st.Update();
            }
            return sb.ToString();
        }
        Assert.Equal(Run(), Run());
        Assert.Contains('1', Run());
        Assert.Contains('0', Run());
    }

    [Fact]
    public void AttackFileAnalysisFillsRangeMasks()
    {
        var world = new FakeWorld();
        world.Files["bb_b_01"] = ChrBinFile("chr/ai/bb_b_01.bin");
        var deck = new BattleAiDeck(world, AiTables, 1);
        var r = Assert.Single(deck.Battle);
        Assert.NotEqual(0u, r.RangeX[0] | r.RangeX[1] | r.RangeX[2]);
        Assert.InRange(r.FirstAttack, 1, 12);
        // attack numbers 0xD..0x16 are size-specific: size 3 keeps 0xD/0xE enabled
        Assert.Equal(0x7FE000u & ~0x6000u, r.Disabled74);
    }

    [Fact]
    public void CpuIdlesThenThinksAndPicksATarget()
    {
        var world = new FakeWorld();
        world.Files["bb_b_01"] = ChrBinFile("chr/ai/bb_b_01.bin");
        var param = ChrBinFile(BattleAiParamFile.Path);
        string Run()
        {
            var ai = new BattleAi(world, AiTables, param, 2, new Mt19937(42));
            ai.Bind(0, false);
            var cpu = ai.Bind(1, true);
            BattleAi.SetLevel(cpu, 3);
            BattleAi.SetMode(cpu, 1);
            ai.SetDisabled(cpu, 0, false);
            cpu.Action = 0;                                      // start in the idle state
            var trace = new System.Text.StringBuilder();
            for (int f = 0; f < 120; f++)
            {
                ai.LatchDevices();
                ai.RunTasks();
                trace.Append(cpu.Action).Append(',').Append(cpu.Target).Append(';');
            }
            return trace.ToString();
        }
        string a = Run();
        Assert.Equal(a, Run());
        Assert.StartsWith(string.Concat(Enumerable.Repeat("0,-1;", 0x29)), a);   // idle 0x02173F44 for 0x29 frames
        Assert.Contains(";1,", a);                                              // then think (state 1)
        var ai2 = new BattleAi(world, AiTables, param, 2, new Mt19937(42));
        ai2.Bind(0, false);
        var c2 = ai2.Bind(1, true);
        c2.Action = 0;
        for (int f = 0; f < 0x2A; f++) { ai2.LatchDevices(); ai2.RunTasks(); }
        Assert.Equal(0, c2.Nearest);                            // the root task found player 0 as the nearest
        Assert.Equal(0x10000, c2.Dist[0]);                     // |dx| + |dy| in fx
    }

    private sealed class FakeWorld : IBattleAiWorld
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
