using System.Buffers.Binary;
using System.Text;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>
/// Where a shot's player byte (args +0x1D) comes from for type 9 (0x0216B2C8), and the bare shot node of gt_b_02
/// motion 0x182A1 (FUN_0216E3D0 without a motion), checked against the ROM data.
/// </summary>
public sealed class BattleShotPlayerTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    public BattleShotPlayerTests() => _game = new JusGame(_p, new TestExternals());

    private InputState _prev;
    private void Step(BattleScene s)
    {
        _prev = InputState.Next(_prev, 0, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    /// <summary>
    /// Every way a type-9 record is fired, over all characters' shot files and motion sets:
    /// battle-character notes (command 2 → FUN_02158470 with −1, 0x02157BB0), follow-ups (FUN_0216EE44 with −1:
    /// flag 0x40 → +0x1C; flags 0x80 / 0x40000 / 0x100000 → +0x1D), type 22's per-hit records (FUN_0216F8D8: p9 = the hit
    /// player i, 0x0216F944) and support notes (FUN_0215807C: chara +0x1E5). Only one −1 path exists, bb_s_24 record 6's
    /// landing follow-up to record 0, and record 6 itself is fired by nothing; hk_b_01's records 1 / 4 / 7 come only from
    /// the type-22 records 0 / 3 / 6, with a player.
    /// </summary>
    [Fact]
    public void TypeNineRecordsGetAPlayerExceptOneUnreachableFollowUp()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrBin.aar");
        var arc = res.Mount("chr/ChrArc.aar");
        var minusOne = new List<string>();
        var hk = new List<string>();
        foreach (var e in arc.Entries)
        {
            if (!e.Name.StartsWith("chr/") || !e.Name.EndsWith(".aar")) continue;
            string name = e.Name[4..^4];
            BattleShotData d;
            try { d = new BattleShotData(res.Read("chr/shot/" + name + ".bin")); } catch (FileNotFoundException) { continue; }
            bool support = name.Contains("_s_");
            var fired = new HashSet<int>();
            var t9 = new List<(int Rec, string How, bool Minus, int Source)>();
            for (int k = 0; k < d.Count; k++)
            {
                var r = d[k]!;
                if ((r.Flags & 0x40) != 0) { fired.Add(r.Next1C); if (d[r.Next1C] is { Type: 9 }) t9.Add((r.Next1C, $"rec {k} end", true, k)); }
                if ((r.Flags & 0x1C0080) != 0) { fired.Add((byte)r.Next1D); if (d[(byte)r.Next1D] is { Type: 9 }) t9.Add(((byte)r.Next1D, $"rec {k} hit", true, k)); }
                if (r.Type == 22) { fired.Add(r.Next1E); if (d[r.Next1E] is { Type: 9 }) t9.Add((r.Next1E, $"rec {k} per-hit", false, k)); }
            }
            foreach (var e2 in arc.Entries.Where(x => x.Name.StartsWith("chr/" + name)))
            {
                var a = res.Mount(e2.Name);
                foreach (var me in a.Entries.Where(x => x.Kind == (byte)'A'))
                {
                    var set = new AlmtMotionSet(a.Read(me));
                    foreach (var m in set.Motions)
                        foreach (var n in BattleNoteTrack.Read(set, m.Id))
                            if (BattleNoteCommands.TryRead(n, out int cmd, out int arg) && cmd == 2)
                            {
                                fired.Add(arg);
                                if (d[arg] is { Type: 9 }) t9.Add((arg, $"note {m.Id:X}", !support, -1));
                            }
                }
                res.Unmount(a);
            }
            foreach (var (rec, how, minus, source) in t9)
            {
                if (minus) minusOne.Add($"{name} {rec} ({how}, source fired: {source < 0 || fired.Contains(source)})");
                if (name == "hk_b_01") hk.Add($"{rec} {how}");
            }
        }
        Assert.Equal(["bb_s_24 0 (rec 6 hit, source fired: False)"], minusOne);
        Assert.Equal(["1 rec 0 per-hit", "4 rec 3 per-hit", "7 rec 6 per-hit"], hk);
    }

    /// <summary>hk_b_01 (deck jadv/086): its type-22 record 0 placed on the opponent hits it, and FUN_0216F8D8 fires record 1
    /// (type 9) with that player, so the new shot is stuck to the opponent (0x0216B2C8: battle +0xDC + 4·1 → +0x1A8).</summary>
    [Fact]
    public void HkB01TypeTwentyTwoHitFiresTheStuckRecordWithTheHitPlayer()
    {
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/086.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var s = new BattleScene(_game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(Arm9.Value));
        Assert.Equal("chr/hk_b_01.aar", s.Fighters[0]!.Archive);
        for (int i = 0; i < 200 && s.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        for (int i = 0; i < 10; i++) Step(s);
        var me = s.FighterObject(0)!; var foe = s.FighterObject(1)!;
        var data = s.ShotDataFor(0)!;
        Assert.Equal(22, data[0]!.Type);
        Assert.Equal(9, data[1]!.Type);
        s.Shots!.FireAt(me, data, data[0]!, false, foe.Move!.X, foe.Move.Y, 0, null, null, -1, 0, 0);
        BattleShot? stuck = null;
        for (int i = 0; i < 4 && stuck is null; i++)
        {
            Step(s);
            stuck = s.Shots.Live.FirstOrDefault(x => x.Type == 9);
        }
        Assert.NotNull(stuck);
        Assert.Same(foe, stuck.Target);
        Assert.Equal(foe.Move.X + stuck.TargetOffX, stuck.Obj!.Move!.X);
    }

    /// <summary>A type-9 record fired with player −1 (not reached by the ROM data) halts the game as the original's data abort
    /// does (0x0216B2F8 → OSi_ExceptionHandler 0x02054908 → loop 0x0205495C): no shot, and no frame runs afterwards.</summary>
    [Fact]
    public void TypeNineWithPlayerMinusOneFreezesTheGame()
    {
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/086.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var s = new BattleScene(_game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(Arm9.Value));
        for (int i = 0; i < 200 && s.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        var me = s.FighterObject(0)!;
        var data = s.ShotDataFor(0)!;
        Assert.Equal(9, data[1]!.Type);
        Assert.False(_game.Halted);
        s.Shots!.FireAt(me, data, data[1]!, false, me.Move!.X, me.Move.Y, 0, null, null, -1, 0, 0);
        Assert.True(_game.Halted);
        Assert.DoesNotContain(s.Shots.Live, x => x.Type == 9 && x.Obj is not null);
        long frames = _game.FrameCount;
        _game.Frame();
        Assert.Equal(frames, _game.FrameCount);
    }

    /// <summary>
    /// gt_b_02 record 1 (type 7, motion 0x182A1): 'C' 0x182A0 serves it but set 0x182A0 has no such motion. The node is
    /// built from the 'C' data, whose SP01 node carries no properties (ALOD node +8 = 0), so its material keeps the default
    /// texture (ctor 0x020194EC: +0xC = DAT_020A1054) that jus_TagSPD3::vfunc_07 (ITCM 0x01FF804C) does not draw; the
    /// controller (vtable 0x0209CEF8, ctor 0x0201B988: +0x32 bit 1 = loop) is never ended by its step 0x0201BDEC after
    /// vfunc 0x6C (0x02012354) clears +0x28. The record is fired by no note, follow-up or per-hit record.
    /// </summary>
    [Fact]
    public void TheBareGtB02NodeDrawsNothingAndNeverEnds()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/ChrBin.aar");
        res.Mount("chr/gt_b_02.aar");
        res.Mount("chr/gt_b_02_6.aar");
        var c = res.Read(0x182A0, (byte)'C');
        int o = BinaryPrimitives.ReadUInt16LittleEndian(c.AsSpan(0x10));
        Assert.Equal("SP01", Encoding.ASCII.GetString(c, o, 4));                         // node id; +4 the class "SP  "
        Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(c.AsSpan(o + 8)));      // no ALOD properties on SP01
        var node = Assert.IsType<BattleShotBareNode>(new BattleShotNodeLookup(res).CreateNode(0x182A1));
        node.Visible = true;
        var screen = new FakeScreen();
        screen.Clear(0xFF123456);
        for (int i = 0; i < 300; i++) { node.StepMotion(); node.Draw(screen, 128, 96); }
        Assert.False(node.Ended);
        Assert.All(screen.Pixels.ToArray(), px => Assert.Equal(0xFF123456, px));
        var d = new BattleShotData(res.Read("chr/shot/gt_b_02.bin"));
        Assert.Equal((7, 0x182A1), (d[1]!.Type, d[1]!.Motion));
        for (int k = 0; k < d.Count; k++)
        {
            var r = d[k]!;
            Assert.False((r.Flags & 0x40) != 0 && r.Next1C == 1);
            Assert.False((r.Flags & 0x1C0080) != 0 && r.Next1D == 1);
            Assert.False(r.Type == 22 && r.Next1E == 1);
        }
    }
}
