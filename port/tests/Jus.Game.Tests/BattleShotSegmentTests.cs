using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The segment family (BattleObjShotSegments.cs) and the homing / boomerang / steered shots
/// (BattleObjShotHoming.cs), fired with the real records of the characters that use them (decks found by scanning
/// deck/jadv) or, for the types no character uses (2, 3, 4, 10, 14), a real record retyped. The shot nodes come from
/// the ranged 'C' / 'A' lookup (BattleShotNodeLookup).</summary>
public sealed class BattleShotSegmentTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    public BattleShotSegmentTests() => _game = new JusGame(_p, new TestExternals());

    private InputState _prev;
    private void Step(BattleScene s)
    {
        _prev = InputState.Next(_prev, 0, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    /// <summary>A battle of <paramref name="deck"/> (player 0) in its main state and the index of player 0's first record
    /// of the type.</summary>
    private (BattleScene S, int Index, BattleShotRecord Rec) Load(string deck, int type, Func<BattleShotRecord, bool>? ok = null)
    {
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic(deck), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var s = new BattleScene(_game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(Arm9.Value));
        var d = s.ShotDataFor(0)!;
        int k = Enumerable.Range(0, d.Count).First(i => d[i] is { } r && r.Type == type && (ok?.Invoke(r) ?? true));
        for (int i = 0; i < 200 && s.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        for (int i = 0; i < 10; i++) Step(s);
        return (s, k, d[k]!);
    }

    private static BattleShot FireRec(BattleScene s, BattleShotRecord rec, int x, int y, bool left = false)
    {
        var me = s.FighterObject(0)!;
        var shot = s.Shots!.FireAt(me, s.ShotDataFor(0)!, rec, left, x, y, 0, null, null, -1, 0, 0);
        return shot ?? s.Shots.Live[^1];
    }

    private static int LiveSegments(BattleShot s) => s.Segments!.Count(e => e.Live);

    [Fact]
    public void TypeOneTrailsSegmentsAndFadesOnTheEndRequest()
    {
        var (s, k, rec) = Load("deck/jadv/017.bin", 1);                                // db_b_01
        var me = s.FighterObject(0)!;
        var shot = s.Shots!.Fire(me, s.ShotDataFor(0)!, k, 0x1000, -0x2000, null, -1, 0, 0, null, 0);
        Assert.NotNull(shot);                                                          // 0x0216B4F4 returns the shot
        Assert.NotEqual(0, shot!.Flags & 2);                                           // no life count
        Assert.True(shot.Segments![0].Live);
        Assert.Same(shot.Segments[0].Obj, BattleShotManager.CpuObject(shot));          // FUN_0216A8F0 → FUN_0216B4E8
        Assert.Null(BattleShotManager.ObjectOf(shot));                                 // FUN_0216A910: type 1 has none
        Assert.Contains(shot.Segments[0].Obj!, s.Objects!.Category(0));                // shots are category 0
        int step = (int)((uint)(rec.Speed * shot.SegDirX) << 8) >> 16;
        // frames until the next segment: +0x58 starts at 0x18 px · dir and a segment comes when it would pass 0
        int expect = 0, acc = shot.SegAccX;
        while (true) { expect++; acc -= step; if (acc - step < 0) break; }
        int frames = 0, live0 = LiveSegments(shot);
        int prio0 = shot.Segments.Where(e => e.Live).Max(e => (e.Obj!.Node as BattleShotNode)!.DrawPrio ?? 0);
        while (LiveSegments(shot) == live0 && frames < 200) { Step(s); frames++; }
        Assert.Equal(expect, frames);
        var newest = shot.Segments.First(e => e.Live && (e.Obj!.Node as BattleShotNode)!.DrawPrio > prio0);
        Assert.Equal(prio0 + 0x1000, (newest.Obj!.Node as BattleShotNode)!.DrawPrio);   // the highest + 0x1000
        for (int i = 0; i < 20; i++) Step(s);
        Assert.Contains(shot, s.Shots.Live);
        var objs = shot.Segments.Where(e => e.Live).Select(e => e.Obj!).ToList();
        BattleShotManager.RequestEnd(shot);
        int n = 0;
        while (s.Shots.Live.Contains(shot) && n < 20) { Step(s); n++; }
        Assert.Equal(6, n);                                                            // FUN_0216CD9C: steps 1…5, then ended
        Assert.All(objs, o => Assert.NotEqual(0u, o.Flags2C & 1));                     // FUN_0216C55C removed every object
    }

    [Fact]
    public void SegmentsMoveWithTheShooter()
    {
        var (s, k, _) = Load("deck/jadv/017.bin", 1);
        var me = s.FighterObject(0)!;
        var shot = s.Shots!.Fire(me, s.ShotDataFor(0)!, k, 0x1000, -0x2000, null, -1, 0, 0, null, 0)!;
        var head = shot.Segments![0].Obj!.Move!;
        Step(s);
        int hx = head.X, vx = head.Vx, sx = me.Move!.X;
        me.Move.X += 0x800;                                                             // the shooter is moved 8 px
        Step(s);
        // FUN_0216CD10 (the shot task) carries the head by those 8 px, the move step adds its velocity and the task
        // FUN_0216CE6C (0xA7000) carries it by the shooter's own move of this frame
        Assert.Equal(hx + vx + (me.Move.X - sx), head.X);
        Assert.Equal(me.Move.X, shot.SegShooterX);
    }

    [Fact]
    public void TypeTwoMakesRecordOneCPlusOneSegments()
    {
        var (s, _, rec) = Load("deck/jadv/017.bin", 1);
        var me = s.FighterObject(0)!;
        var two = rec with { Type = 2, Next1C = 2, Life = 200, Value18 = rec.Value10, Effect14 = 0 };
        var shot = FireRec(s, two, me.Move!.X, me.Move.Y - 0x3000);
        Assert.Equal(0, shot.Flags & 2);                                               // 0x0216B514 alone: the life counts
        Assert.Same(me, BattleShotManager.ObjectOf(shot));                             // FUN_0216A910: +0x2C = the shooter
        for (int i = 0; i < 120; i++) Step(s);
        Assert.Equal(3, shot.SegCount);                                                // the head + while +0x4E ≤ 2
    }

    [Fact]
    public void TypeTwentyThreeAlternatesItsMotions()
    {
        var (s, k, rec) = Load("deck/jadv/015.bin", 23);                               // dg_b_01
        Assert.NotEqual(rec.Value10, rec.Value18);
        var me = s.FighterObject(0)!;
        var shot = s.Shots!.Fire(me, s.ShotDataFor(0)!, k, 0, -0x2000, null, -1, 0, 0, null, 0)!;
        var seen = new List<int>();
        for (int i = 0; i < 40 && seen.Count < 4; i++)
        {
            Step(s);
            foreach (var e in shot.Segments!.Skip(1))
                if (e.Live && e.Obj!.Node is BattleShotNode n && !seen.Contains(n.GetHashCode()))
                {
                    seen.Add(n.GetHashCode());
                    Assert.Equal(seen.Count % 2 == 1 ? rec.Value10 : rec.Value18, n.Sprite.MotionId);   // 0x021716BC = {0, 2}
                }
        }
        Assert.True(seen.Count >= 2);
    }

    [Fact]
    public void TypeFourteenCrawlsWithGravityAndStops()
    {
        var (s, _, rec) = Load("deck/jadv/017.bin", 1);
        var me = s.FighterObject(0)!;
        var crawl = rec with { Type = 14, Life = 12, Effect14 = 0, Speed = 0x300, Angle = 0 };
        var shot = FireRec(s, crawl, me.Move!.X + 0x1000, me.Move.Y);
        var head = shot.Segments![0];
        Assert.Equal(6, head.Flags & 6);                                              // kept, not carried
        Assert.Equal(0u, head.Obj!.Move!.Flags & BattleMoveObject.FlagNoGravity);      // FUN_0216EC88(head, shot, 0, 1, …)
        Assert.NotEqual(0u, head.Obj.Col!.Flags78 & 0x4000000);                        // the edge stop
        Assert.Equal(0u, head.Obj.Col.Flags78 & 0x130000);                             // the stage contact
        for (int i = 0; i < 40 && (shot.SegFlags & 8) == 0; i++) Step(s);
        Assert.NotEqual(0, shot.SegFlags & 8);                                          // stopped (life, wall or standing)
        Assert.Contains(shot, s.Shots!.Live);                                           // and waits for the end request
        Assert.All(shot.Segments.Where(e => e.Live), e => Assert.Equal(0, e.Obj!.Move!.Vx));
    }

    [Fact]
    public void TypeFiveSteersAndItsBodyFollowsThePath()
    {
        var (s, _, rec) = Load("deck/jadv/096.bin", 5);                               // yh_b_03
        var me = s.FighterObject(0)!;
        var shot = FireRec(s, rec, me.Move!.X + 0x1000, me.Move.Y - 0x2000);
        shot.Pad = () => (uint)PadButtons.Up;                                           // shot +0x14 (FUN_02170828)
        var head = shot.Segments![0].Obj!;
        var path = new List<(int, int)>();
        for (int i = 0; i < 60; i++)
        {
            path.Add((head.Move!.X, head.Move.Y));                                      // FUN_0216C028 records it at the update
            Step(s);
        }
        Assert.True(shot.SegDirY < 0);                                                  // turned up by the pad
        Assert.True(head.Move!.Vy < 0);
        Assert.True(shot.SegCount <= 12);
        // a body segment stands on a point of the head's path
        var bodyEntry = shot.Segments.Skip(1).First(e => e.Live && (e.Flags & 8) == 0);
        var body = bodyEntry.Obj!.Move!;
        Assert.Contains((body.X, body.Y), path);
        // FUN_0216C028: the head's node angle is the atan2 of its direction, a body entry takes the angle of its path point
        Assert.Equal(BattleShotRotation.Facing(shot.SegDirX, shot.SegDirY, shot.SegSignX == -1), (head.Node as BattleShotNode)!.Rotation);
        Assert.Contains(((BattleShotNode)bodyEntry.Obj!.Node!).Rotation!.Value, shot.SegHistory!.Select(h => h.Angle));
        Assert.Equal(rec.Life, shot.Life);                                              // no life count (+0x26 bit 1)
        BattleShotManager.RequestEnd(shot);
        int n = 0;
        while (s.Shots.Live.Contains(shot) && n < 100) { Step(s); n++; }
        Assert.Equal(rec.Life + 6, n);                                                  // life frames more, then the fade
    }

    [Fact]
    public void TypeSixTurnsTowardTheNearestOpponent()
    {
        var (s, _, rec) = Load("deck/jadv/031.bin", 6);                               // hs_b_01
        var me = s.Fighters[0]!; var foe = s.Fighters[1]!;
        foe.Move.X = foe.Move.PrevX = me.X + (80 << 8);
        foe.Move.Y = foe.Move.PrevY = me.Y - (60 << 8);
        Step(s);
        var shot = s.Shots!.FireAt(s.FighterObject(0)!, s.ShotDataFor(0)!, rec, false, me.X, me.Y, 0, null, null, -1, 0, 0);
        Assert.Null(shot);                                                              // 0x0216D88C returns 0
        var sh = s.Shots.Live[^1];
        Assert.Same(s.FighterObject(1), sh.HomeTarget);
        short y0 = sh.HomeDirY;
        Step(s);
        Assert.True(sh.HomeDirY < y0);                                                  // turned up, toward the target
        int len2 = sh.HomeDirX * sh.HomeDirX + sh.HomeDirY * sh.HomeDirY;
        Assert.InRange(len2, 250 * 250, 260 * 260);                                     // normalised to ·256
        short v = (short)((sh.Speed * sh.HomeDirX) >> 8);                             // 0x0216DA3C, then the move step's friction 0x20
        short f = (short)((0x20 * v) << 8 >> 16);
        Assert.Equal((short)(v - f), sh.Obj!.Move!.Vx);
    }

    [Fact]
    public void TypeSixteenHomesLikeSix()
    {
        var (s, _, rec) = Load("deck/jadv/059.bin", 16);                              // bb_b_02
        var me = s.FighterObject(0)!;
        Assert.Null(s.Shots!.FireAt(me, s.ShotDataFor(0)!, rec, false, me.Move!.X, me.Move.Y - 0x2000, 0, null, null, -1, 0, 0));
        var sh = s.Shots.Live[^1];
        Assert.Equal(16, sh.Type);
        Assert.Same(s.FighterObject(1), sh.HomeTarget);                                // FUN_0216E9D0
        Assert.NotEqual(0u, sh.Obj!.Col3C & 0x800);
        var node = (BattleShotNode)sh.Obj.Node!;
        Assert.Equal(BattleShotRotation.Facing(sh.HomeDirX, sh.HomeDirY, node.FacingLeft), node.Rotation);  // FUN_0216DE40 at the create
        Step(s);
        Assert.Equal(BattleShotRotation.Facing(sh.HomeDirX, sh.HomeDirY, node.FacingLeft), node.Rotation);  // and per update (0x0216DC50)
        int life = rec.Life - 1;
        int n = 0;
        while (s.Shots.Live.Contains(sh) && n < 300) { Step(s); n++; }
        Assert.InRange(n, 1, life + 2);                                                 // the shot task counts its life (ends once it was below 0)
    }

    [Fact]
    public void TypeEighteenReturnsToItsStart()
    {
        var (s, _, rec) = Load("deck/jadv/031.bin", 18);
        var me = s.FighterObject(0)!;
        var sh = FireRec(s, rec, me.Move!.X + 0x1000, me.Move.Y - 0x1000);
        Assert.Equal(18, sh.Type);
        Assert.Equal((ushort)rec.Life, sh.HomeLife54);
        int frames = 0;
        while (s.Shots.Live.Contains(sh) && frames < 200) { Step(s); frames++; }
        Assert.Equal(rec.Life + 1, frames);                                             // counts itself down to 0, then ends
    }

    [Fact]
    public void TypeTenPicksItsMotionByTheDirection()
    {
        var (s, _, rec) = Load("deck/jadv/017.bin", 1);
        var me = s.FighterObject(0)!;
        var ten = rec with { Type = 10, Angle = 0x40, Motion = rec.Value10, Effect14 = rec.Value10, Value18 = rec.Value10 };
        FireRec(s, ten, me.Move!.X, me.Move.Y - 0x3000);
        var sh = s.Shots!.Live[^1];
        Assert.Equal(10, sh.Type);
        Assert.True(sh.HomeDirY > 0xC0);                                                // straight down
        Assert.True(sh.Obj!.Col!.FlippedV);                                             // FUN_0216DE00(obj, 1)
        Assert.True((sh.Obj.Node as BattleShotNode)!.FlippedV);
        Assert.Equal(rec.Value10, sh.HomeMotion48);
    }

    [Fact]
    public void TypeTwelveGoesOutComesBackAndIsHeld()
    {
        var (s, _, rec) = Load("deck/jadv/005.bin", 12);                              // op_b_04
        var me = s.FighterObject(0)!;
        var sh = s.Shots!.FireAt(me, s.ShotDataFor(0)!, rec, false, me.Move!.X + 0x1000, me.Move.Y - 0x1000, 0, null, null, -1, 0, 0);
        Assert.NotNull(sh);                                                             // FUN_0216D1CC returns the shot
        Assert.Equal(1, sh!.BoomPhase);
        int p = Math.Abs(sh.Speed * sh.BoomDirX);
        Assert.Equal((short)(BattleDiv.Div(rec.Next1E << 8, p >> 8) + 1), sh.BoomFrames);
        int n = 0;
        while (sh.BoomPhase != 3 && n < 300) { Step(s); n++; }
        Assert.Equal(3, sh.BoomPhase);
        Step(s);
        var m = sh.Obj!.Move!;
        Assert.Equal(0, m.Vx);
        Assert.Equal(me.Move!.PrevX + sh.BoomOffX, m.X);                                // FUN_0216D82C: shooter + offset (before its move)
        Assert.Contains(sh, s.Shots.Live);
        BattleShotManager.RequestEnd(sh);
        Step(s);
        Assert.DoesNotContain(sh, s.Shots.Live);
    }

    [Fact]
    public void TypeTwentyTurnsAQuarterAndReturns()
    {
        var (s, _, rec) = Load("deck/jadv/084.bin", 20);                              // oj_b_02
        var me = s.FighterObject(0)!;
        var sh = FireRec(s, rec, me.Move!.X + 0x1000, me.Move.Y - 0x1000, left: true);
        Assert.Equal((short)-0xB5, sh.BoomAxisX);                                       // facing left: x negated
        Assert.True(sh.BoomFrames > 0);
        int dx = sh.BoomDirX, dy = sh.BoomDirY;
        int n = 0;
        while (sh.BoomPhase == 1 && n < 300) { Step(s); n++; }
        Assert.Equal(2, sh.BoomPhase);
        Assert.InRange(n, 2, 299);
        for (int i = 0; i < 400 && sh.BoomPhase != 3; i++) Step(s);
        Assert.Equal(3, sh.BoomPhase);
        _ = (dx, dy);
    }

    [Fact]
    public void TypeSeventeenIsSteeredByThePad()
    {
        var (s, k, _) = Load("deck/jadv/050.bin", 17);                                 // na_b_04
        var me = s.FighterObject(0)!;
        var sh = s.Shots!.Fire(me, s.ShotDataFor(0)!, k, 0x1000, -0x2000, null, -1, 0, 0, null, 0)!;
        sh.Pad = () => (uint)PadButtons.Down;
        short y0 = sh.SteerDirY;
        Step(s);
        Assert.True(sh.SteerDirY > y0);
        var (nx, ny) = BattleShotManager.Normalize(sh.SteerDirX, sh.SteerDirY);
        Assert.Equal((nx, ny), (sh.SteerDirX, sh.SteerDirY));                          // already normalised
        for (int i = 0; i < 100; i++) Step(s);
        Assert.Contains(sh, s.Shots.Live);                                              // until the end request
    }

    [Fact]
    public void TypeNineteenSweepsFromTheShooterAndSlides()
    {
        var (s, k, _) = Load("deck/jadv/013.bin", 19);                                 // mr_b_01
        var me = s.FighterObject(0)!;
        var sh = s.Shots!.Fire(me, s.ShotDataFor(0)!, k, 0x1000, -0x1000, null, -1, 0, 0, null, 0)!;
        var m = sh.Obj!.Move!;
        Assert.Equal(me.Move!.X, m.PrevX);                                              // 0x0217061C: from the shooter
        Assert.NotEqual(0u, m.Flags & BattleMoveObject.FlagKeepPrevious);
        Assert.Equal(0u, sh.Obj.Col!.Flags78 & 0x130000);                               // with the stage contact
        Step(s);
        int x0 = m.X;
        Step(s);
        int still = m.X - x0;
        sh.Pad = () => (uint)PadButtons.Right;                                          // 0x02170850: vx += 0x100
        x0 = m.X;
        Step(s);
        Assert.True(m.X - x0 > still);
    }

    [Fact]
    public void TypeTwentyFiveAsMotion7422BFiresAndEndsIt()
    {
        // bc_b_02 motion 0x7422B: note command 2 arg 13 at frame 53, command 3 (FUN_0215857C, the end request) at frame 69
        var (s, k, _) = Load("deck/jadv/009.bin", 25);
        var me = s.FighterObject(0)!;
        s.Shots!.Fire(me, s.ShotDataFor(0)!, k, 0, -0x2000, null, -1, 0, 0, null, 0);
        var shot = s.Shots.Live[^1];
        Assert.Equal(25, shot.Type);
        for (int f = 0; f < 16; f++) Step(s);
        Assert.Equal(2 + 16, shot.Segments!.Count(e => e.Live));                      // entries 0 / 1 (record +0x14), then one a frame
        BattleShotManager.RequestEnd(shot);
        for (int f = 0; f < 60 && s.Shots.Live.Contains(shot); f++) Step(s);
        Assert.False(_game.Halted);
        Assert.DoesNotContain(shot, s.Shots.Live);                                     // faded out (FUN_0216CD9C)
    }
}

/// <summary>The shot-node lookup (FUN_02010BB4 → FUN_02010644 'C', FUN_0201C170 'A', the SP01 TextureID bank).</summary>
public sealed class BattleShotNodeLookupTests
{
    private static ResourceManager Mounted(string name)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrArc.aar");
        res.Mount($"chr/{name}.aar");
        for (int v = 1; v <= 9; v++)
            try { res.Mount($"chr/{name}_{v}.aar"); } catch (Exception e) when (e is FileNotFoundException or IOException) { }
        return res;
    }

    [Theory]
    [InlineData("hs_b_01", 0x7C143)]
    [InlineData("hs_b_01", 0x7C140)]
    [InlineData("op_b_04", 0xA444D)]
    [InlineData("oj_b_02", 0x28249)]
    [InlineData("yh_b_03", 0x98357)]
    public void MotionsOutsideTheirIdGroupAreFound(string name, int motion)
    {
        var node = new BattleShotNodeLookup(Mounted(name)).Create(motion);
        Assert.NotNull(node);
        Assert.Equal(motion, node!.Sprite.MotionId);
    }

    [Fact]
    public void TheRangeOfTheEntryDecides()
    {
        var res = Mounted("hs_b_01");
        var c = res.FindRanged(0x7C143, (byte)'C').ToList();
        Assert.Single(c);
        Assert.Equal(0x7C138, c[0].Entry.Id);                                           // 'C' 0x7C138 serves 0x7C143
        Assert.True(0x7C143 < c[0].Entry.Id + c[0].Entry.Range);
        Assert.Empty(res.FindRanged(0x7C143, (byte)'Z'));
    }

    [Fact]
    public void TheBankFollowsTheTextureIdTrack()
    {
        var res = Mounted("hs_b_01");
        var lookup = new BattleShotNodeLookup(res);
        var node = lookup.Create(0x7C151)!;                                             // TextureID constant 0x7C145
        Assert.Equal(0x7C145, lookup.TextureId(node.Motions, 0x7C151, 0));
        Assert.Same(node.Sprite.Bank, node.Sprite.Bank);
        var other = lookup.Create(0x7C143)!;                                            // 0x7C140
        Assert.NotSame(node.Sprite.Bank, other.Sprite.Bank);
    }

    [Fact]
    public void AMotionNoSetHoldsMakesNoNode()
    {
        Assert.Null(new BattleShotNodeLookup(Mounted("gt_b_02")).Create(0x182A1));     // 'C' 0x182A0 serves it, 'A' 0x182A0 has no such motion
    }
}
