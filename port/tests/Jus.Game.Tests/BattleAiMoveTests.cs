using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov11;
using Xunit;

namespace Jus.Game.Tests;

/// <summary>The navigation / move objects (BattleAI_Move.cpp) and the movement-side action states of ov11.</summary>
public sealed class BattleAiMoveTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);
    private static BattleAiTables AiTables => BattleAiTables.From(Tables.Value);
    private static readonly Lazy<AlarArchive> ChrBin = new(() =>
        new AlarArchive(Dscp.Unpack(RomAssetsForTests.Instance.Read("chr/ChrBin.aar"))));
    private static byte[]? ChrBinFile(string name) => ChrBin.Value.Find(name) is { } e ? ChrBin.Value.Read(e) : null;

    [Fact]
    public void MoveFilePathFollowsTheLetterTables()
    {
        // 0x021811C8[3] = 1 Ã¢â€ â€™ "n", 0x021811D0[1] = 1 Ã¢â€ â€™ "m"
        string? path = BattleAiMove.FilePath(AiTables, "bg_bb", 3, 1);
        Assert.Equal("chr/ai/move/bg_bb/n_m.bin", path);
        Assert.NotNull(ChrBinFile(path!));
        Assert.Equal("chr/ai/move/bg_bb/f_h.bin", BattleAiMove.FilePath(AiTables, "bg_bb", 0, 0));
        Assert.Null(BattleAiMove.FilePath(AiTables, "bg_bb", -1, 0));
    }

    [Fact]
    public void RealMoveFileGivesTypeRecordsAndLinks()
    {
        var file = ChrBinFile("chr/ai/move/bg_bb/n_m.bin")!;
        int nodes = (BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4)) - 0x20) / 4;   // 31 node blocks
        var w = new NavWorld();
        for (int i = 0; i < nodes; i++) w.Floors.Add(new NavWorld.F(i * 0x8000, 0x10000, 0x6000, 0x1000, 1));
        var (ai, o) = Make(w);
        var mv = new BattleAiMove(w, ai, o, ai.Nav, new Mt19937(1), file);
        Assert.Equal(nodes, mv.Nodes.Count);
        Assert.Equal(37194, mv.Param(0x64));     // type 2 +0: max horizontal gap
        Assert.Equal(-18843, mv.Param(0x68));    // type 2 +4: max rise
        Assert.Equal(24, mv.Param(0x6C));
        Assert.Equal(62, mv.Param(0x70));
        Assert.Equal(120, mv.Param(0x98));       // type 3 +0xC
        Assert.Equal(49, mv.Param(0xBC));        // type 4 +8
        Assert.Equal([11, 15, 20, 22, 26, 30], mv.Nodes[0].Links[1].Select(n => (int)n.Floor.Record));
        Assert.Equal([9], mv.Nodes[0].Links[5].Select(n => (int)n.Floor.Record));
        Assert.Empty(mv.Nodes[0].Links[0]);
    }

    [Fact]
    public void MovingFloorLinksRebuildFromNativeJumpLimits()
    {
        var w=TwoFloors();
        w.Kinds=Tables.Value.BattleCollision!.FloorContact;
        w.Floors[1].Kind=0xC;
        w.Floors[1].X=0x5000;
        var (ai,o)=Make(w);
        var f=TwoFloorFile();
        var native=ChrBinFile("chr/ai/move/bg_bb/n_m.bin")!;
        for(int t=0;t<7;t++)
        {
            int off=BinaryPrimitives.ReadInt32LittleEndian(native.AsSpan(4+4*t));
            native.AsSpan(off,0x28).CopyTo(f.AsSpan(0x28+t*0x28));
        }
        var mv=new BattleAiMove(w,ai,o,ai.Nav,new Mt19937(1),f){Awake=true};
        o.FlagsD4|=1;
        ai.LastFrame=0;
        mv.Task();
        Assert.Contains(mv.Nodes[1],mv.Nodes[0].Links[0]);
        Assert.Contains(mv.Nodes[0],mv.Nodes[1].Links[0]);
        w.Floors[1].Y-=0x1000;
        ai.Nav.Update();
        ai.LastFrame=16;
        mv.Task();
        Assert.Contains(mv.Nodes[1],mv.Nodes[0].Links[2]);
        Assert.Contains(mv.Nodes[0],mv.Nodes[1].Links[1]);
        w.Floors[1].X=0x40000;
        ai.Nav.Update();
        ai.LastFrame=32;
        mv.Task();
        Assert.All(mv.Nodes[0].Links,row=>Assert.DoesNotContain(mv.Nodes[1],row));
        Assert.All(mv.Nodes[1].Links,row=>Assert.DoesNotContain(mv.Nodes[0],row));
    }

    [Fact]
    public void AllStageMovementFilesMatchStandableRecords()
    {
        var tables=Tables.Value;
        var res=new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("stage/stage.aar");
        int audited = 0;
        foreach (var st in tables.Stages)
        {
            var stage = new BattleStageCollision(res.Read($"stage/{st.Name}.bin"), tables.BattleCollision!);
            var w = new NavWorld { Kinds = tables.BattleCollision!.FloorContact };
            var box = new int[4];
            for (int i = 0; i < stage.RecordCount; i++)
            {
                var kind = stage.RecordBox(i, box);
                w.Floors.Add(new NavWorld.F(box[0], box[1], box[2], box[3], kind));
            }
            var (ai, o) = Make(w);
            var profiles = ChrBin.Value.Entries.Where(e => e.Name.StartsWith($"chr/ai/move/{st.Name}/")).ToArray();
            Assert.Equal(3, profiles.Length);
            foreach (var profile in profiles)
            {
                var file = ChrBin.Value.Read(profile);
                // AIMV allocates one offset per stage record, but the actual populated blocks
                // are compacted by standable record, exactly as FUN_0217693C iterates.
                Assert.Equal(stage.RecordCount, (BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4)) - 0x20) / 4);
                var mv = new BattleAiMove(w, ai, o, ai.Nav, new Mt19937(1), file);
                for (int n = 0; n < mv.Nodes.Count; n++)
                {
                    int off = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(0x20 + n * 4));
                    Assert.Equal(mv.Nodes[n].Floor.Record, BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(off + 4)));
                    Assert.Equal(mv.Nodes[n].Floor.Kind, BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(off + 6)));
                }
                audited++;
            }
        }
        Assert.Equal(tables.Stages.Length * 3, audited);
    }

    [Fact]
    public void MissingContactDoesNotExecuteStalePath()
    {
        var w = TwoFloors();
        var (ai,o) = Make(w);
        var mv = new BattleAiMove(w,ai,o,ai.Nav,new Mt19937(1),TwoFloorFile()) { Awake = true };
        o.FlagsD4 |= 3;
        mv.Path.AddRange(mv.Nodes);
        Assert.Equal(0,mv.SetTarget(0xC000,0x10000,1));
        w.FloorRec = -1;
        mv.Task();
        Assert.Equal(1,mv.Mode);
        Assert.Equal(0u,o.Pad.Held&0xC);
        w.FloorRec=0;
        mv.Task();
        Assert.Equal(2,mv.Mode);
        Assert.Equal([0,1],mv.Path.Select(n=>(int)n.Floor.Record));
    }

    [Fact]
    public void DisappearingMovingFloorLinkTriggersReplan()
    {
        var w=TwoFloors();
        var (ai,o)=Make(w);
        var mv=new BattleAiMove(w,ai,o,ai.Nav,new Mt19937(1),TwoFloorFile()) { Awake=true };
        o.FlagsD4|=3;
        mv.Path.AddRange(mv.Nodes);
        mv.Nodes[0].Links[0].Clear();
        mv.Mode=2;
        mv.Task();
        Assert.Equal(1,mv.Mode);
        Assert.Empty(mv.Path);
    }

    [Fact]
    public void LiveCpuRunsOnEveryStageWithGimmicks()
    {
        var tables=Tables.Value;
        var arm9=Jus.Nds.NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(),"JUS.nds")).Arm9Binary;
        var stages=new Ov06Arm9StageTable(arm9);
        var decks=new byte[]?[]{BattleTests.CpuDeckStatic("deck/jadv/001.bin"),BattleTests.CpuDeckStatic("deck/jadv/002.bin")};
        var failures=new List<string>();
        for(int stage=0;stage<tables.Stages.Length;stage++)
        {
            var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
            g.BattleRandom.Seed(42);          // JusGame seeds from the tick count: a fixed seed keeps the run reproducible
            g.Globals.Battle.Raw[0x2B]=1;g.Globals.Battle.Raw[0x2C]=1;g.Globals.Battle.Raw[0x32]=2;g.Globals.Battle.Raw[0x35]=3;
            var scene=new BattleScene(g,new BattleSetup(0,2,0,stage,0,decks),stages);
            var cpu=scene.Ai!.Players[1];var fighter=scene.Fighters[1]!;
            int sx=fighter.X,sy=fighter.Y;
            bool active=false, moved=false, horizontal=false, route=false;
            for(int n=0;n<480&&!scene.Finished;n++)
            {
                scene.Update();
                if(scene.Flow?.Rules.Active!=true)continue;
                active=true;
                moved|=fighter.X!=sx||fighter.Y!=sy;
                horizontal|=fighter.X!=sx;
                route|=cpu.Deck?.Current?.Move?.Mode is >=1 and <=7;
                if(horizontal&&route)break;
            }
            if(!active||!moved||!horizontal||!route||cpu.Deck!.Battle.Any(k=>k.Move?.Nodes.Count is null or 0))
                failures.Add($"{scene.StageName}: active={active} moved={moved} horizontal={horizontal} route={route} action={cpu.Action} mode={cpu.Deck?.Current?.Move?.Mode} floor={cpu.FloorRecord}");
        }
        Assert.True(failures.Count==0,string.Join("\n",failures));
    }

    [Fact]
    public void NavInitAndTaskTrackRecordsAndLinks()
    {
        var w = new NavWorld();
        w.Floors.Add(new NavWorld.F(0, 0x10000, 0x4000, 0x1000, 1) { Right = 1 });
        w.Floors.Add(new NavWorld.F(0x4000, 0x10000, 0x4000, 0x1000, 2) { Left = 0 });
        w.Floors.Add(new NavWorld.F(0, 0, 0, 0, 7));                     // kind 7: not standable
        var nav = new BattleAiNav(w, []);
        Assert.Equal(0, nav.Floors[0].Record);
        Assert.Equal(-1, nav.Floors[2].Record);
        Assert.True(nav.Floors[0].Active);
        Assert.Equal(1, nav.Floors[0].RightLink);
        Assert.Equal(0x3F, nav.Floors[0].LeftLink);
        Assert.Equal(4u, nav.Floors[0].Flags & 6);
        Assert.Equal(0, nav.Floors[1].LeftLink);
        // record 1 (kind 2) gets its state flag: floor 0 loses its right-link bit; record 0 deactivated
        w.Floors[1].Flag8 = true;
        w.Floors[0].Active = false;
        nav.Update();
        Assert.False(nav.Floors[0].Active);
        Assert.Equal(8u, nav.Floors[1].Flags & 8);
        Assert.Equal(4u, nav.Floors[0].Flags & 4);                       // only active floors lose link bits
        w.Floors[0].Active = true;
        nav.Update();
        Assert.Equal(0u, nav.Floors[0].Flags & 4);
    }

    [Fact]
    public void SetTargetChecksAndClamps()
    {
        var w = TwoFloors();
        var (ai, o) = Make(w);
        var mv = new BattleAiMove(w, ai, o, ai.Nav, new Mt19937(1), TwoFloorFile());
        w.Pit = true;
        Assert.Equal(2, mv.SetTarget(0x9000, 0x10000, -1));
        w.Pit = false;
        w.Clear = false;
        Assert.Equal(4, mv.SetTarget(0x9000, 0x10000, -1));
        w.Clear = true;
        Assert.Equal(0, mv.SetTarget(0xFF00, 0x10000, 1));
        Assert.Equal(0x8000 + 0x8000 - 0x400, mv.TargetX);                // clamped to the floor's right Ã¢Ë†â€™ 4 px
        Assert.Equal(1, mv.Mode);
        Assert.Equal(0xF0, mv.Timer);
        Assert.Equal(0x20u | 0x40u, mv.Flags & 0xE4);
        Assert.Equal(-1, mv.ToRec);
        Assert.Equal(0, mv.SetTarget(0xFF00 + 0x300, 0x10000, 1));        // same target (< 6 px), moving: unchanged
        Assert.Equal(0x8000 + 0x8000 - 0x400, mv.TargetX);
    }

    [Fact]
    public void PlanChooseAndWalkPressTowardsTheNextFloor()
    {
        var w = TwoFloors();
        var (ai, o) = Make(w);
        var mv = new BattleAiMove(w, ai, o, ai.Nav, new Mt19937(1), TwoFloorFile()) { Awake = true };
        o.FlagsD4 |= 1 | 2;                                              // CPU, grounded
        w.FloorRec = 0;
        Assert.Equal(0, mv.SetTarget(0xC000, 0x10000, 1));
        ai.LastFrame = 0;                                                // player 0 plans on frames with (f & 7) == 0
        mv.Task();                                                       // mode 1 Ã¢â€ â€™ path [floor 0, floor 1], mode 2
        Assert.Equal(2, mv.Mode);
        Assert.Equal([0, 1], mv.Path.Select(n => (int)n.Floor.Record));
        mv.Task();                                                       // mode 2: link type 0, walk to floor 0's right + 16 px
        Assert.Equal(0, mv.LinkType);
        Assert.Equal(7, mv.Mode);
        Assert.Equal(0x6000 + 0x1000, mv.WalkX);
        mv.Task();                                                       // mode 7: no recent Right press Ã¢â€ â€™ hold Right
        Assert.Equal(4u, o.Pad.Held & 0xC);
    }

    [Fact]
    public void DisjointDropLinkUsesNearestEdgeEvenWithRightLink()
    {
        var w = TwoFloors();
        w.X = 0x5000;
        w.Floors[0].Right = 1;
        var (ai, o) = Make(w);
        var mv = new BattleAiMove(w, ai, o, ai.Nav, new Mt19937(1), TwoFloorFile()) { Awake = true };
        o.FlagsD4 |= 3;
        // Original FUN_02178250: disjoint, link type 1, kind 1, right-link bit set.
        mv.Nodes[0].Links[0].Clear();
        mv.Nodes[0].Links[1].Add(mv.Nodes[1]);
        mv.Path.AddRange(mv.Nodes);
        mv.Mode = 2;
        mv.Task();
        Assert.Equal(1, mv.LinkType);
        Assert.Equal(0x7000, mv.WalkX);
        Assert.Equal(7, mv.Mode);
        mv.Task();
        Assert.Equal(4u, o.Pad.Held & 0xCu);
    }

    [Fact]
    public void WalkWaitsUntilTheDirectionIsFresh()
    {
        var w = TwoFloors();
        var (ai, o) = Make(w);
        var mv = new BattleAiMove(w, ai, o, ai.Nav, new Mt19937(1), TwoFloorFile()) { Awake = true };
        o.FlagsD4 |= 1 | 2;
        o.Pad.Pulse = 4;
        o.Pad.Latch();                                                   // Right in the history, not in the current word
        o.Pad.Latch();
        mv.Mode = 7;
        mv.WalkX = 0x8000;                                               // 0x6000 away: no dash attempt
        mv.Task();
        Assert.Equal(4u, mv.WaitMask);                                   // FUN_02178B70 suspends
        Assert.Equal(0u, o.Pad.Held & 4);
        for (int i = 0; i < 14; i++) { o.Pad.Latch(); mv.Task(); }
        Assert.Equal(4u, mv.WaitMask);                                   // still within 16 latched words
        o.Pad.Latch();
        mv.Task();
        Assert.Equal(0u, mv.WaitMask);
        Assert.Equal(4u, o.Pad.Held & 4);
    }

    [Fact]
    public void TurnTapsTowardsThePoint()
    {
        var w = TwoFloors();
        var (ai, o) = Make(w);
        var mv = new BattleAiMove(w, ai, o, ai.Nav, new Mt19937(1), TwoFloorFile()) { Awake = true };
        o.FlagsD4 |= 1;
        mv.MoveToPoint(0, 0x10000);                                      // to the left of x = 0x2000, facing right
        Assert.Equal(8, mv.Mode);
        mv.Task();
        Assert.Equal(8u, o.Pad.Held & 0xC);
        mv.Task();
        Assert.Equal(8, mv.Mode);
        mv.Task();
        Assert.Equal(0, mv.Mode);
        Assert.Equal(0u, o.Pad.Held & 0xC);
    }

    [Fact]
    public void KomaSwitchStateTouchesTheHighestHpKoma()
    {
        var w = TwoFloors();
        w.Komas.Add(new AiKomaNode { Kind = 0, X43 = 0, Y44 = 0, MaxHp = () => 0x1000, Hp = () => 0x400 });
        w.Komas.Add(new AiKomaNode { Kind = 0, X43 = 1, Y44 = 0, MaxHp = () => 0x1000, Hp = () => 0x800 });
        w.Komas.Add(new AiKomaNode { Kind = 0, X43 = 2, Y44 = 1, MaxHp = () => 0x1000, Hp = () => 0xC00 });
        var ai = new BattleAi(w, AiTables, null, 1, new Mt19937(5));
        var o = ai.Bind(0, true);
        o.Deck!.Update(1);
        o.Action = 8; o.F81 = 0; o.F82 = 1;                              // way 1: highest HP
        ai.Actions.Run(o);
        Assert.True(o.Pointer.Touching);
        Assert.Equal(2 * 0x30 + 0x18, o.Pointer.X);
        Assert.Equal(1 * 0x30 + 0x18, o.Pointer.Y);
        Assert.Equal(4, o.Pointer.FramesLeft);
        o.Deck.Flags24 &= ~2u;                                           // the change bit of the deck task's first run
        for (int i = 0; i < 8; i++) ai.Actions.Run(o);
        Assert.Equal(1, o.Action);                                       // gives up after 8 frames
    }

    [Fact]
    public void RatingPicksTheLastPassingRecord()
    {
        var p = new byte[0x30 * 0x51];
        var stats = new byte[0x30];
        stats[0x2E] = 3;
        for (int k = 0; k < 0x51; k++) { p[k * 0x30 + 0x2E] = 9; p[k * 0x30 + 0x2F] = 0xFF; }   // level too high
        void Rec(int k, int level, uint mask, int field, byte value, sbyte flag = -1)
        {
            int r = k * 0x30;
            p[r + 0x2E] = (byte)level;
            p[r + 0x2F] = (byte)flag;
            BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(r), mask);
            p[r + 8 + field] = value;
        }
        Rec(3, 1, 1u << 6, 6, 5);                                        // needs stats[0xE] >= 5 (no limit for bit 6)
        Rec(7, 2, 1u << 6, 6, 9);                                        // needs >= 9
        stats[0xE] = 6;
        var t = AiTables;
        Assert.Equal(3, BattleAiActions.Rate(stats, p, t, _ => false));
        stats[0xE] = 9;
        Assert.Equal(7, BattleAiActions.Rate(stats, p, t, _ => false));
        Rec(9, 0, 1u << 0x10, 0x10, 1, flag: 5);                         // bit 0x10 limit 0x23 (0x02181224[0x10]), save flag 5
        stats[0x18] = 0x22;
        Assert.Equal(7, BattleAiActions.Rate(stats, p, t, n => n == 5)); // 0x22 < 0x23: fails
        stats[0x18] = 0x23;
        Assert.Equal(9, BattleAiActions.Rate(stats, p, t, n => n == 5));
        Assert.Equal(7, BattleAiActions.Rate(stats, p, t, _ => false));  // save flag not set: not considered
        Rec(0x4E, 0, 1u << 6, 6, 0);                                     // one matched bit: count 0
        Assert.Equal(7, BattleAiActions.Rate(stats, p, t, _ => false));  // 7 has count 0: 0x4D..0x50 do not replace it
        Rec(7, 2, 1u << 6 | 1u << 7, 6, 9);                              // two matched bits: count 1
        Assert.Equal(0x4E, BattleAiActions.Rate(stats, p, t, _ => false));
        Rec(0x4E, 9, 1u << 6, 6, 0);
        Rec(7, 2, 1u << 6, 6, 0x40);                                     // nothing passes: 0
        Rec(3, 1, 1u << 6, 6, 0x40);
        Assert.Equal(0, BattleAiActions.Rate(stats, p, t, _ => false));
    }

    // ---------------------------------------------------------------- helpers

    private static (BattleAi, BattleAiPlayer) Make(NavWorld w)
    {
        var ai = new BattleAi(w, AiTables, null, 1, new Mt19937(7));
        var o = ai.Players[0];
        o.State = new BattleAiState(new byte[0x30], new Mt19937(3), AiTables);
        o.HasChara = true;
        return (ai, o);
    }

    private static NavWorld TwoFloors()
    {
        var w = new NavWorld { X = 0x2000 };
        w.Floors.Add(new NavWorld.F(0, 0x10000, 0x6000, 0x1000, 1));
        w.Floors.Add(new NavWorld.F(0x8000, 0x10000, 0x8000, 0x1000, 1));
        return w;
    }

    /// <summary>A move file for two floors linked both ways with move type 0 (same height).</summary>
    private static byte[] TwoFloorFile()
    {
        var f = new byte[0x28 + 7 * 0x28 + 2 * 0x78];
        "AIMV"u8.CopyTo(f);
        for (int t = 0; t < 7; t++) BinaryPrimitives.WriteInt32LittleEndian(f.AsSpan(4 + t * 4), 0x28 + t * 0x28);
        int nb = 0x28 + 7 * 0x28;
        for (int n = 0; n < 2; n++)
        {
            int b = nb + n * 0x78;
            BinaryPrimitives.WriteInt32LittleEndian(f.AsSpan(0x20 + n * 4), b);
            f.AsSpan(b + 8, 0x70).Fill(0xFF);
            f[b + 8] = (byte)(1 - n);                                    // row 0: the other floor
        }
        return f;
    }

    private sealed class NavWorld : IBattleAiWorld
    {
        public sealed class F(int x, int y, int w, int h, sbyte kind)
        {
            public int X = x, Y = y, W = w, H = h;
            public sbyte Kind = kind;
            public bool Active = true, Flag8;
            public int Left = -1, Right = -1;
        }
        public List<F> Floors { get; } = [];
        public List<AiKomaNode> Komas { get; } = [];
        public int X = 0x2000, Y = 0x10000;
        public bool Pit, Clear = true;
        public short FloorRec = -1;

        public int Kind => 0;
        public int RuleId => 0;
        public int Rank(int player) => -1;
        public bool TeamBattle => false;
        public sbyte Team(int player) => 0;
        public int SetupMode => 0;
        public int FrameCounter => 0;
        public int AiParamIndex(int player) => 0;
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
        public bool FacingFlag(int player) => false;
        public uint Col3C(int player) => 0;
        public uint Col40(int player) => 0;
        public uint Col78(int player) => 2;
        public byte Col9C(int player) => 0;
        public int PosX(int player) => X;
        public int PosY(int player) => Y;
        public short MoveVy(int player) => 0;
        public (short Record, sbyte Kind, int FloorY) FloorAt(int x, int y) => (-1, 0, 0);
        public int[]? Kinds;
        public bool FloorKindUsable(sbyte kind) => Kinds is null ? kind is 1 or 2 : (byte)kind<Kinds.Length && Kinds[(byte)kind]!=0;
        IReadOnlyList<AiKomaNode>? IBattleAiWorld.Komas(int player) => Komas;
        public AiKomaNode? CurrentKoma(int player) => Komas.Count > 0 ? Komas[0] : null;
        public AiKomaNode? CurrentSupport(int player) => null;
        public int Deck5C8(int player) => 0;
        public byte Deck5CC(int player) => 0;
        public byte Deck5CD(int player) => 0;
        public byte BattleKomaCount(int player) => (byte)Komas.Count;
        public byte SupportKomaCount(int player) => 0;
        public byte[]? AttackFile(AiKomaNode koma) => null;
        public IReadOnlyList<AiFieldObject> FieldObjects(int category) => [];

        public int NavRecordCount => Floors.Count;
        public sbyte NavRecordBox(int rec, Span<int> box)
        {
            if (rec < 0 || rec >= Floors.Count) return -1;
            var f = Floors[rec];
            box[0] = f.X; box[1] = f.Y; box[2] = f.W; box[3] = f.H;
            return f.Kind;
        }
        public bool NavRecordActive(int rec) => Floors[rec].Active;
        public int NavRecordLinks(int rec) => (ushort)Floors[rec].Left | Floors[rec].Right << 16;
        public bool NavRecordFlag8(int rec) => Floors[rec].Flag8;
        public bool NavPitBelow(int x, int y) => Pit;
        public short NavRecordAt(int x, int y)
        {
            for (int i = 0; i < Floors.Count; i++)
                if (x >= Floors[i].X && x <= Floors[i].X + Floors[i].W) return (short)i;
            return -1;
        }
        public bool NavPointClear(int x, int y) => Clear;
        public short CharaFloorRecord(int player, int i) => i == 0 ? FloorRec : (short)-1;
    }
}
