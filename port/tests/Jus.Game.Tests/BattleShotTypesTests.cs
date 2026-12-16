using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The shot types of BattleObjShotTypes.cs (create / update / destroy tables 0x02172864 / 0x0217278C / 0x021727F8),
/// fired in real battles.</summary>
public sealed class BattleShotTypesTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    public BattleShotTypesTests() => _game = new JusGame(_p, new TestExternals());

    private BattleScene Create(string deck0, string deck1 = "deck/jadv/002.bin")
    {
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic(deck0), BattleTests.CpuDeckStatic(deck1) };
        return new BattleScene(_game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(Arm9.Value));
    }

    private InputState _prev;
    private void Step(BattleScene s)
    {
        _prev = InputState.Next(_prev, 0, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    /// <summary>A battle in its main state whose player 0 has a record of the type (and whose motion loads).</summary>
    private (BattleScene S, int Index, BattleShotRecord Rec)? Find(int type, Func<BattleShotRecord, bool>? ok = null)
    {
        for (int n = 1; n < 120; n++)
        {
            BattleScene c;
            try { c = Create($"deck/jadv/{n:D3}.bin"); } catch (Exception e) when (e is NullReferenceException or FileNotFoundException) { continue; }
            if (c.ShotDataFor(0) is not { } d) continue;
            for (int k = 0; k < d.Count; k++)
                if (d[k] is { } r && r.Type == type && (ok?.Invoke(r) ?? true))
                {
                    for (int i = 0; i < 200 && c.Flow!.Current != BattleFlow.State.Main; i++) Step(c);
                    for (int i = 0; i < 10; i++) Step(c);
                    return (c, k, r);
                }
        }
        return null;
    }

    /// <summary>A battle with a type-0 record of player 0 whose motion loads (a probe shot is made and ended again).</summary>
    private (BattleScene S, int Index, BattleShotRecord Rec)? FindMotion()
    {
        for (int n = 1; n < 120; n++)
        {
            BattleScene c;
            try { c = Create($"deck/jadv/{n:D3}.bin"); } catch (Exception e) when (e is NullReferenceException or FileNotFoundException) { continue; }
            if (c.ShotDataFor(0) is not { } d) continue;
            bool main = false;
            for (int k = 0; k < d.Count; k++)
            {
                if (d[k] is not { Type: 0 } r || r.Motion == 0 || (r.Flags & 0x210) != 0) continue;
                if (!main)
                {
                    for (int i = 0; i < 200 && c.Flow!.Current != BattleFlow.State.Main; i++) Step(c);
                    for (int i = 0; i < 10; i++) Step(c);
                    main = true;
                }
                c.Shots!.Fire(c.FighterObject(0)!, d, k, 0, 0, null, -1, 0, 0, null, 0);
                if (c.Shots.Live.Count == 0) continue;
                c.Shots.EndAll();
                Step(c);
                return (c, k, r);
            }
        }
        return null;
    }

    [Fact]
    public void TypeSevenRunsOnTheGround()
    {
        var f = Find(7, r => (r.Flags & 0x8000) == 0);
        Assert.NotNull(f);
        var (s, k, rec) = f.Value;
        var me = s.FighterObject(0)!;
        int before = s.Shots!.Live.Count;
        Assert.Null(s.Shots.Fire(me, s.ShotDataFor(0)!, k, 0x1000, 0, null, -1, 0, 0, null, 0));
        Assert.Equal(before + 1, s.Shots.Live.Count);
        var shot = s.Shots.Live[^1];
        var obj = shot.Obj!;
        Assert.Equal(0u, obj.Move!.Flags & BattleMoveObject.FlagNoGravity);     // FUN_0216EC88(…, 0): gravity on
        Assert.Equal(me.Move!.Y, obj.Move.Y);                                   // no flag 0x8000: the shooter's y
        Assert.Equal(0u, obj.Col!.Flags78 & 0x130000);                          // stage contact on
        short dir = (short)(me.FacingLeft ? -0x100 : 0x100);
        if (rec.Angle + 0x40 >= 0x80) dir = (short)-dir;
        Assert.Equal(dir, shot.Dir38);
        int life = rec.Life == 0 ? 0x1E : rec.Life;
        for (int i = 0; i < life + 4 && s.Shots.Live.Contains(shot); i++) Step(s);
        Assert.DoesNotContain(shot, s.Shots.Live);
    }

    [Fact]
    public void TypeThirteenLivesUntilTheEndRequest()
    {
        var f = Find(13);
        Assert.NotNull(f);
        var (s, k, _) = f.Value;
        var me = s.FighterObject(0)!;
        var shot = s.Shots!.Fire(me, s.ShotDataFor(0)!, k, 0x2000, 0, null, -1, 0, 0, null, 0);
        Assert.NotNull(shot);                                                   // returned: FUN_02158470 keeps it in slot +0x84
        Assert.NotNull(shot!.Notes);
        Assert.NotEqual(0, shot.Flags & 2);                                     // no life count
        Assert.Same(me, shot.Owner);
        for (int i = 0; i < 150; i++) Step(s);
        Assert.Contains(shot, s.Shots.Live);
        BattleShotManager.RequestEnd(shot);                                     // FUN_0216AC10 (note command 3 / FUN_021585B8)
        Step(s);
        Assert.DoesNotContain(shot, s.Shots.Live);
        Assert.NotNull(s.Fighters[0]!.Link!.ShotSlotsClear);                    // the slot clears are wired
    }

    [Fact]
    public void TypeElevenAppearsAtTheNearestOpponent()
    {
        var f = Find(11);
        Assert.NotNull(f);
        var (s, k, _) = f.Value;
        var me = s.Fighters[0]!; var foe = s.Fighters[1]!;
        foe.Move.X = foe.Move.PrevX = me.X + (60 << 8);
        foe.Move.Y = foe.Move.PrevY = me.Y;
        Step(s);
        var fx = foe.Move.X; var fy = foe.Move.Y;
        Assert.Null(s.Shots!.Fire(s.FighterObject(0)!, s.ShotDataFor(0)!, k, 0, 0, null, -1, 0, 0, null, 0));
        var o = s.Shots.Live[^1].Obj!;
        Assert.Equal(fx, o.Move!.X);                                            // within 128 px: exactly at the opponent
        Assert.Equal(fy, o.Move.Y);
        // farther than 128 px: pulled to 128 px from the shooter
        foe.Move.X = foe.Move.PrevX = me.X + (200 << 8);
        Step(s);
        int sx = me.X, d = (foe.Move.X - sx) >> 8, dy = (foe.Move.Y - me.Y) >> 8;
        float dist = (float)Math.Sqrt(d * d + dy * dy);
        int ex = (int)((float)sx + (float)(d << 15) / dist);
        s.Shots.Fire(s.FighterObject(0)!, s.ShotDataFor(0)!, k, 0, 0, null, -1, 0, 0, null, 0);
        Assert.Equal(ex, s.Shots.Live[^1].Obj!.Move!.X);
    }

    [Fact]
    public void TypeNineFollowsItsPlayer()
    {
        var f = FindMotion();
        Assert.NotNull(f);
        var (s, k, rec) = f.Value;
        var stuck = rec with { Type = 9, Flags = 0x200, Life = 40 };
        var me = s.FighterObject(0)!; var foe = s.FighterObject(1)!;
        s.Shots!.FireAt(me, s.ShotDataFor(0)!, stuck, false, 0, 0, 0, null, null, 1, 0, 0);
        var shot = s.Shots.Live[^1];
        Assert.Same(foe, shot.Target);
        Assert.Equal(foe.Move!.X, shot.Obj!.Move!.X);
        foe.Move.X += 0x1000;
        Step(s);
        Assert.Equal(foe.Move.X, shot.Obj.Move.X);
        // args +0x1D = −1 (the character notes): battle work +0xD8 is not a character; no shot
        int n = s.Shots.Live.Count;
        s.Shots.FireAt(me, s.ShotDataFor(0)!, stuck, false, 0, 0, 0, null, null, -1, 0, 0);
        Assert.Equal(n, s.Shots.Live.Count);
    }

    [Fact]
    public void TypeEightPatrolsAndTypeTwentyFourSprays()
    {
        var f = FindMotion();
        Assert.NotNull(f);
        var (s, _, rec) = f.Value;
        var me = s.FighterObject(0)!;
        var data = s.ShotDataFor(0)!;
        // type 8: angle 0, speed 1 px per frame, range 4 px → it turns once the start is 4 px behind
        var patrol = rec with { Type = 8, Angle = 0, Speed = 0x100, Life = 60, Next1E = 4, Flags = 0 };
        s.Shots!.FireAt(me, data, patrol, false, me.Move!.X, me.Move.Y - 0x4000, 0, null, null, -1, 0, 0);
        var p = s.Shots.Live[^1];
        Assert.Equal((short)0x100, p.PatrolDirX);
        for (int i = 0; i < 8 && p.PatrolDirX > 0; i++) Step(s);
        Assert.Equal((short)-0x100, p.PatrolDirX);
        // type 24: one object at once, then one every third frame while the life lasts
        var spray = rec with { Type = 24, Angle = 0, Speed = 0x200, Life = 9, Flags = 0, Value10 = rec.Motion };   // +0x44 = record +0x10: the second motion
        int objs0 = s.Objects!.Live.Count;
        s.Shots.FireAt(me, data, spray, false, me.Move.X, me.Move.Y - 0x4000, 0, null, null, -1, 0, 0);
        var sh = s.Shots.Live[^1];
        Assert.Null(sh.Obj);                                                    // FUN_0216A910: no object of its own
        Assert.Equal(1, sh.SprayObjs!.Count(o => o is not null));
        var log = new System.Text.StringBuilder();
        for (int i = 0; i < 9; i++) { Step(s); log.Append($"{sh.Spray50}/{sh.Life}/{sh.SprayObjs!.Count(o => o is not null)}/{sh.Flags:X} "); }
        Assert.True(4 == sh.SprayObjs!.Count(o => o is not null), log.ToString());   // frames 3, 6, 9
        for (int i = 0; i < 40 && s.Shots.Live.Contains(sh); i++) Step(s);
        Assert.DoesNotContain(sh, s.Shots.Live);                                // every object aged out (0x18)
    }

    [Fact]
    public void AttackFifteenCountsInTheCancelByte()
    {
        var f = Find(0);
        Assert.NotNull(f);
        var c = f.Value.S.Fighters[0]!.Link!.Combat;
        c.F3 = 0;
        Assert.False(c.GroundCancel);
        c.F3 = 2;                                                               // a shot counter of attack 15 (chara +0xE4 + 15)
        Assert.True(c.GroundCancel);
        c.GroundCancel = false;
        Assert.Equal(0, c.F3);
    }
}
