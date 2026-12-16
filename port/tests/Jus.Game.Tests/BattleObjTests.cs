using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The object manager (Battle_ObjManCreate 0x02083204) and the shots (Battle_ObjShotManCreate 0x0216A7BC).</summary>
public sealed class BattleObjTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    public BattleObjTests() => _game = new JusGame(_p, new TestExternals());

    private sealed class Node : IBattleObjNode
    {
        public bool FacingLeft { get; private set; }
        public void SetFacing(bool left) => FacingLeft = left;
        public bool Visible { get; set; }
        public (AlmtMotionSet Set, int MotionId, int Starts, int Frame)? CollisionMotion => null;
        public void StepMotion() { }
        public void Draw(IScreen screen, int x, int y) { }
    }

    [Fact]
    public void CategoriesFollowTheFlagTables()
    {
        var m = new BattleObjManager(new BattleColManager(), new BattleMoveManager());
        BattleObj? Make(uint p34, uint p38) => m.Create(o => { o.SetNode(new Node()); return 0; }, p34, p38, 0, 0, null, _ => (0x1000, 0x2000));
        var shot = Make(0x1001, 0)!;                                     // +0x34 bit 0x1000 → category 0
        var chara = Make(2, 0)!;                                         // a player bit → 9
        var support = Make(0x20, 0x800)!;                                // +0x38 0x800 → 9 (0x0209FF90[9])
        var item = Make(0x10000, 0)!;                                    // → 8
        Assert.Equal(0, shot.Category);
        Assert.Equal(9, chara.Category);
        Assert.Equal(9, support.Category);
        Assert.Equal(8, item.Category);
        Assert.Equal([chara, support], m.Category(9));
        // FUN_0207C988: +0x3C = p3C | 0x23C000 (p34 & 0xFCFFFF) | (p34 & 0xF) << 4 | 0x400000
        Assert.Equal(0x23C000u | 0x10 | 0x400000, shot.Col3C);
        Assert.Equal(0x1000 >> 0, shot.Move!.X);
        Assert.Equal(0x20, shot.Move.FrictionX);
        // no init / no node → destroy list, null, the pool entry comes back at the cleanup
        Assert.Null(m.Create(null, 0x1000, 0, 0, 0, null, _ => (0, 0)));
        Assert.Equal(BattleObjManager.PoolSize - 5, m.FreeObjects);
        m.RunCleanup();
        Assert.Equal(BattleObjManager.PoolSize - 4, m.FreeObjects);
        // update lists: list 1 at 0x9C000, list 0 at 0x9F000; removal ends the updates and frees at 0xA3000
        int a = 0, b = 0, destroyed = 0;
        m.SetUpdate(shot, _ => a++, 0);
        m.SetUpdate(item, _ => b++, 1);
        shot.Destroy = _ => destroyed++;
        m.RunUpdate0(); m.RunUpdate1();
        Assert.Equal((1, 1), (a, b));
        m.Remove(shot);
        Assert.Equal(1u, shot.Flags2C & 1);
        m.RunUpdate0();
        Assert.Equal(1, a);
        Assert.Contains(shot, m.Category(0));                           // still listed until the cleanup
        m.RunCleanup();
        Assert.Equal(1, destroyed);
        Assert.Empty(m.Category(0));
        Assert.Equal(BattleObjManager.PoolSize - 3, m.FreeObjects);
    }

    [Fact]
    public void FreezeWalksTheHitStopCategories()
    {
        var m = new BattleObjManager(new BattleColManager(), new BattleMoveManager());
        var shot = m.Create(o => { o.SetNode(new Node()); return 0; }, 0x1000, 0, 0, 0, null, _ => (0, 0))!;
        var obj8 = m.Create(o => { o.SetNode(new Node()); return 0; }, 0x10000, 0, 0, 0, null, _ => (0, 0))!;
        m.FreezeMoves(true);
        Assert.NotEqual(0u, shot.Move!.Flags & 0x200);
        Assert.Equal(0u, obj8.Move!.Flags & 0x200);                     // category 8 is not in 0x0209FF80
        var late = m.Create(o => { o.SetNode(new Node()); return 0; }, 0x1000, 0, 0, 0, null, _ => (0, 0))!;
        Assert.NotEqual(0u, late.Move!.Flags & 0x200);                  // FUN_02082C34 while frozen
        m.FreezeMoves(false);
        Assert.Equal(0u, shot.Move.Flags & 0x200);
    }

    [Fact]
    public void ShotDirectionIsTheFloatCosSin()
    {
        Assert.Equal(((short)0x100, (short)0), BattleShotManager.Direction(0, false));
        Assert.Equal(((short)-0x100, (short)0), BattleShotManager.Direction(0, true));
        var (x, y) = BattleShotManager.Direction(0x40, false);         // a quarter turn: straight down (+y)
        Assert.Equal(0x100, y);
        Assert.InRange(x, -1, 0);
        var (x2, y2) = BattleShotManager.Direction(0x20, false);       // 1/8 turn: the 20.12 angle truncates to 3216
        Assert.Equal((181, 180), ((int)x2, (int)y2));            // 3216 / 4096 rad: cos 2897, sin 2895 (&gt;&gt; 4)
    }

    [Fact]
    public void ShotRecordsParse()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrBin.aar");
        var d = new BattleShotData(res.Read("chr/shot/bb_b_01.bin"));
        Assert.Equal(12, d.Count);
        var r = d[0]!;
        Assert.Equal(0, r.Type);
        Assert.Equal(0xE0, r.Angle);
        Assert.Equal(0x4B0, r.Speed);
        Assert.Equal(0x18, r.Life);
        Assert.Equal(0x84165, r.Motion);
        Assert.Null(d[12]);
    }

    private BattleScene Create(string deck0 = "deck/jadv/001.bin")
    {
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic(deck0), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        return new BattleScene(_game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(Arm9.Value));
    }

    private InputState _prev;
    private void Step(BattleScene s)
    {
        _prev = InputState.Next(_prev, 0, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    [Fact]
    public void CharactersAreCategory9Objects()
    {
        var s = Create();
        Assert.NotNull(s.Objects);
        var cat = s.Objects!.Category(9);
        Assert.Equal(2, cat.Count);
        Assert.Same(s.Fighters[0]!.Col, cat[0].Col);
        Assert.Same(s.FighterObject(1), cat[1]);
    }

    [Fact]
    public void ATypeZeroShotFliesHitsAndEnds()
    {
        // the first story deck whose starting character has a type-0 shot record
        BattleScene? s = null;
        for (int n = 1; n < 60 && s is null; n++)
        {
            BattleScene c;
            try { c = Create($"deck/jadv/{n:D3}.bin"); } catch (NullReferenceException) { continue; }
            if (c.ShotDataFor(0) is { } d && Enumerable.Range(0, d.Count).Any(k => d[k] is { Type: 0 })) s = c;
        }
        Assert.NotNull(s);
        for (int i = 0; i < 200 && s.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        for (int i = 0; i < 20; i++) Step(s);
        // the first type-0 record of either character whose motion is in its loaded variant archive
        int free = s.Shots!.FreeShots;
        BattleShotRecord? rec = null;
        BattleObj? shooter = null;
        for (int i = 0; i < 2 && rec is null; i++)
            if (s.ShotDataFor(i) is { } data)
                for (int k = 0; k < data.Count && rec is null; k++)
                {
                    if (data[k] is not { Type: 0 } r || (r.Flags & 0x210) != 0 || r.Speed == 0) continue;
                    var ret = s.Shots.Fire(s.FighterObject(i)!, data, k, 0x1000, -0x2000, null, -1, 0, 0, null, 0);
                    Assert.Null(ret);                                   // the object types return 0 (FUN_0216EEF4)
                    if (s.Shots.Live.Count > 0) { rec = r; shooter = s.FighterObject(i); }
                }
        Assert.True(rec is not null, "no type-0 shot could be fired: " + string.Join("; ", Enumerable.Range(0, 2).Select(i =>
            $"{s.Fighters[i]!.Archive} type {s.Fighters[i]!.Koma.CharaType} data {s.ShotDataFor(i)?.Count} " +
            string.Join(",", Enumerable.Range(0, s.ShotDataFor(i)?.Count ?? 0).Select(k => s.ShotDataFor(i)![k]!).Select(r => $"{r.Type}:{r.Motion:X}")))) + " | " + string.Join("|", _p.Logs));
        Assert.Equal(free - 1, s.Shots.FreeShots);
        var shot = s.Shots.Live.Single();
        var obj = shot.Obj!;
        Assert.Equal(0, obj.Category);
        Assert.Same(shooter!.Col, obj.Col!.Parent);
        Assert.Contains(obj, s.Objects!.HitObjects);
        int x0 = obj.Move!.X;
        Step(s);
        int dx = obj.Move.X - x0;
        int life = rec!.Life == 0 ? 0x1E : rec.Life;
        Assert.True(dx != 0, "the shot moves");
        for (int i = 0; i < life + 4 && s.Shots.Live.Count > 0; i++) Step(s);
        Assert.Empty(s.Shots.Live);
        Assert.Equal(free, s.Shots.FreeShots);
        Step(s);                                                        // the object is freed at the next 0xA3000
        Assert.Empty(s.Objects.Category(0));
    }

    [Fact]
    public void AShotDamagesTheCharacterInFront()
    {
        BattleScene? s = null;
        BattleShotRecord? rec = null;
        int idx = -1;
        for (int n = 1; n < 60 && s is null; n++)
        {
            BattleScene c;
            try { c = Create($"deck/jadv/{n:D3}.bin"); } catch (NullReferenceException) { continue; }
            if (c.ShotDataFor(0) is not { } d) continue;
            var f0 = c.FighterObject(0)!;
            for (int k = 0; k < d.Count && s is null; k++)
                if (d[k] is { Type: 0 } r && (r.Flags & 0x210) == 0 && r.Speed != 0 && (r.Angle is < 0x10 or > 0xF0))
                {
                    c.Shots!.Fire(f0, d, k, 0, 0, null, -1, 0, 0, null, 0);
                    if (c.Shots.Live.Count > 0) { s = Create($"deck/jadv/{n:D3}.bin"); rec = r; idx = k; }
                }
        }
        Assert.NotNull(s);
        for (int i = 0; i < 200 && s!.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        for (int i = 0; i < 20; i++) Step(s!);
        var me = s!.Fighters[0]!; var foe = s.Fighters[1]!;
        me.SetFacing(false);
        foe.Move.X = foe.Move.PrevX = me.X + (48 << 8);
        foe.Move.Y = foe.Move.PrevY = me.Y;
        Step(s);
        int hp = s.Decks[1]!.Current!.Hp;
        var data = s.ShotDataFor(0)!;
        for (int k = 0; k < data.Count && s.Shots!.Live.Count == 0; k++)
            if (data[k] is { Type: 0 } r && (r.Flags & 0x210) == 0 && r.Speed != 0 && (r.Angle is < 0x10 or > 0xF0))
                s.Shots.Fire(s.FighterObject(0)!, data, k, 0, -0x1800, null, -1, 0, 0, null, 0);
        Assert.Single(s.Shots!.Live);
        var log = new System.Text.StringBuilder();
        bool hit = false;
        for (int i = 0; i < 40 && !hit; i++)
        {
            Step(s);
            var o = s.Shots.Live.FirstOrDefault()?.Obj;
            log.Append($"{i}: x {(o?.Move?.X ?? 0) >> 8} recs {o?.Records.Count} f78 {o?.Col?.Flags78:X} hp {s.Decks[1]!.Current!.Hp}; ");
            hit = s.Decks[1]!.Current!.Hp < hp;
        }
        Assert.True(hit, $"foe at {foe.X >> 8}: " + log);
    }
}
