using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The grab / join joints (BattleColJoint.cs: FUN_02081AB0, FUN_02082780, FUN_02082984, FUN_0207BF50,
/// FUN_0207C190's kind-1 loop, FUN_0207C070, FUN_0207D418) and their uses in the hit pass and the stage contact.</summary>
public sealed class BattleColJointTests
{
    private sealed class Rng(params uint[] values) : IBattleRandom
    {
        private int _i;
        public uint Next() => values[_i++ % values.Length];
    }

    private static BattleHitTables Tables() => new([0, 0, 0, 0], new byte[16], new short[32], [0x100, 0x100, 0x100, 0x100, 0x100], [0, 0, 0, 0]);

    private static (BattleHitBox Box, BattleColNode Node) Box(BattleHitObject owner, uint f14, uint f18, short x, short y, sbyte kx = 0, sbyte ky = 0)
    {
        var obj = new BattleColObj { Owner = owner, Position = () => (owner.Move.X << 4, owner.Move.Y << 4) };
        var node = new BattleColNode { Obj = obj, Count = 1, Flags18 = 0x21 };
        node.Rects[0] = new BattleBox(x, y, 8, 8);
        var data = new BattleAttackData(f14 == BattleHitBox.HurtBox ? (byte)0 : (byte)3, 1, 0, 0, 0, 0, 0, 0, kx, ky, 0, 0, 0, 0);
        var b = new BattleHitBox { Owner = owner, Flags14 = f14, Flags18 = f18, Data = data, Node = node, Box = node.Rects[0] };
        node.Record = b;
        return (b, node);
    }

    [Fact]
    public void AGrabHitJoinsTheVictimToTheAttackBox()
    {
        var joints = new BattleColJoints();
        var hits = new BattleHitResolver(Tables(), new Rng(0)) { Joints = joints };
        var att = new BattleHitObject { FacingLeft = false };
        att.Move.X = 100 << 8; att.Move.Y = 50 << 8;
        var vic = new BattleHitObject();
        vic.Move.X = 130 << 8; vic.Move.Y = 50 << 8; vic.Move.Vx = 0x123;
        var (grab, gn) = Box(att, 0x11000001, 0, 30, -10, kx: 2, ky: 3);
        var (hurt, _) = Box(vic, BattleHitBox.HurtBox | 2, 0, 0, 0);
        var lists = new BattleHitResolver.Lists();
        lists.Damage.Add(new BattleHitPair(hurt, grab));
        hits.ResolveAll(lists);
        Assert.Equal(0x10u, vic.Flags40 & 0x10);                                  // the grab box hit (no knockback: bit 0x1000000)
        Assert.Equal(0, vic.KnockX);
        hits.JointPass();                                                         // FUN_02082780
        var j = Assert.Single(joints.Joints);
        Assert.Same(att, j.A); Assert.Same(vic, j.B); Assert.Same(gn, j.NodeA);
        Assert.Equal(-2, j.X18);                                                  // negated: the attacker's node is not flipped
        Assert.Equal(3, j.Y1A);
        Assert.Equal([j], vic.Joints);
        Assert.Equal([j], att.Joints);
        Assert.Equal(0x400u, vic.Move.Flags & 0x400);                             // frozen
        Assert.Equal(0, vic.Move.Vx);
        joints.Step();                                                            // FUN_0207C190: the victim follows the box
        Assert.Equal((100 + 30 - 2) << 8, vic.Move.X);
        Assert.Equal((50 + 3 - 10) << 8, vic.Move.Y);
        vic.FlippedV = true;                                                      // node +0x49: upside down, held on the other side
        joints.Step();
        Assert.Equal((50 - 3 - 10) << 8, vic.Move.Y);
        vic.FlippedV = false;
        joints.Step();
        Assert.Equal(0x20000u, vic.Flags78 & 0x20000);

        // the same grab box again: already joined, so nothing is applied
        vic.Flags40 = 0;
        var l2 = new BattleHitResolver.Lists();
        l2.Damage.Add(new BattleHitPair(hurt, grab));
        hits.ResolveAll(l2);
        Assert.Equal(0u, vic.Flags40 & 0x10);

        // the box turns off: released, and the loop of that frame ends there
        gn.Flags18 &= 0xFE;
        joints.Step();
        Assert.Empty(joints.Joints);
        Assert.Empty(vic.Joints); Assert.Empty(att.Joints);
        Assert.Equal(0u, vic.Move.Flags & 0x400);
        Assert.Equal(0u, vic.Flags78 & 0x20000);
        Assert.Equal(1, j.Flags1D & 1);
    }

    [Fact]
    public void JointsComeFromTheSharedPoolAndReturnAtTheNextJointTask()
    {
        var pool = new BattleJointPool();
        var joints = new BattleColJoints { Pool = pool };
        var a = new BattleHitObject();
        var b = new BattleHitObject();
        var (_, na) = Box(a, 0x11000001, 0, 0, 0);
        var (_, nb) = Box(b, BattleHitBox.HurtBox, 0, 0, 0);
        for (int i = 0; i < BattleJointPool.Size - 1; i++) Assert.True(pool.Take());   // other joints hold the rest
        var j = joints.Create(a, b, na, nb, 0, 0);
        Assert.NotNull(j);
        Assert.Equal(0, pool.Free);
        Assert.Null(joints.Create(a, b, na, nb, 0, 0));                           // FUN_0207BF50 returns 0
        joints.Release(j!);                                                       // FUN_0207C070 → list +0x20
        Assert.Equal((0, 1), (pool.Free, pool.Released));
        Assert.Null(joints.Create(a, b, na, nb, 0, 0));                           // not free until the joint task
        pool.Recycle();                                                           // FUN_0207C3A8
        Assert.NotNull(joints.Create(a, b, na, nb, 0, 0));
    }

    [Fact]
    public void AJoinOnAnEmptyPoolLinksANullJointThatFreezesItsFirstReader()
    {
        var pool = new BattleJointPool();
        var aborts = new List<string>();
        var joints = new BattleColJoints { Pool = pool, Abort = aborts.Add };
        var a = new BattleHitObject();
        var b = new BattleHitObject();
        var (grab, _) = Box(a, 0x11000001, 0, 0, 0);
        var (hurt, _) = Box(b, BattleHitBox.HurtBox, 0, 0, 0);
        while (pool.Take()) { }
        joints.Queue(hurt, grab);
        joints.CreatePass(new Rng(0));                                           // FUN_02082780: FUN_0207BF50 = 0, still linked
        Assert.Empty(joints.Joints);
        Assert.True(Assert.Single(a.Joints).IsNull);
        Assert.Same(a.Joints[0], Assert.Single(b.Joints));
        Assert.Empty(aborts);                                                    // the counts alone do not read it
        BattleColJoints.ContactBits(a, a.Move);                                  // 0x0207EBA8: ldr r3,[0+8]
        Assert.Single(aborts);
        joints.ReleaseAll(b);                                                    // FUN_0207D418: FUN_0207C070(0) returns, endless loop
        Assert.Equal(2, aborts.Count);
        Assert.Single(b.Joints);
    }

    [Fact]
    public void AHoldingAttackerCannotGrabAgainAndAHitReleasesTheVictim()
    {
        var joints = new BattleColJoints();
        var hits = new BattleHitResolver(Tables(), new Rng(0)) { Joints = joints };
        var att = new BattleHitObject();
        var vic = new BattleHitObject();
        var other = new BattleHitObject();
        var (grab, _) = Box(att, 0x11000001, 0, 0, 0);
        var (hurt, _) = Box(vic, BattleHitBox.HurtBox | 2, 0, 0, 0);
        var (hurt2, _) = Box(other, BattleHitBox.HurtBox | 4, 0, 0, 0);
        joints.Queue(hurt, grab);
        joints.CreatePass(new Rng(0));
        Assert.Single(joints.Joints);
        joints.Queue(hurt2, grab);                                               // FUN_02081AB0: the attacker's +0x28 is not empty
        joints.CreatePass(new Rng(0));
        Assert.Single(joints.Joints);
        // a normal hit by someone else releases the victim's joints (no +0x44 bit 2)
        var hitter = new BattleHitObject();
        var (punch, _) = Box(hitter, 0x10000001, 0, 0, 0);
        hits.Apply(hurt, punch);
        Assert.Empty(joints.Joints);
        Assert.Empty(att.Joints);
    }

    [Fact]
    public void KeepFlagHoldsThroughHitsAndOnlyTheHolderHits()
    {
        var joints = new BattleColJoints();
        var hits = new BattleHitResolver(Tables(), new Rng(0)) { Joints = joints };
        var att = new BattleHitObject();
        var vic = new BattleHitObject();
        var stranger = new BattleHitObject();
        var (grab, _) = Box(att, 0x11000001, 0x12000, 0, 0);                     // record +0x18 bits 0x2000 / 0x10000
        var (hurt, _) = Box(vic, BattleHitBox.HurtBox | 2, 0, 0, 0);
        joints.Queue(hurt, grab);
        joints.CreatePass(new Rng(0));
        var j = Assert.Single(joints.Joints);
        Assert.Equal(6, j.Flags1D & 6);
        Assert.Equal(0x80u, vic.Flags40 & 0x80);
        Assert.Equal(2u, vic.Flags44 & 2);
        hits.Apply(hurt, Box(att, 0x10000001, 0, 0, 0).Box);                      // +0x44 bit 2: kept
        Assert.Single(joints.Joints);
        // FUN_0207FBD0: with +0x44 bit 2 only the holder's boxes are routed (the stranger's punch is not)
        vic.Flags40 = 0;
        var (sp, _) = Box(stranger, 0x10000001, 0, 0, 0);
        sp.Data = sp.Data with { Category = 3 };
        hurt.Data = hurt.Data with { Category = 0 };
        var lists = BattleHitResolver.Dispatch([new BattleHitPair(hurt, sp)]);
        Assert.Empty(lists.Damage);
        var (hp, _) = Box(att, 0x10000001, 0, 0, 0);
        lists = BattleHitResolver.Dispatch([new BattleHitPair(hurt, hp)]);
        Assert.Single(lists.Damage);
        joints.ReleaseAll(vic);                                                   // FUN_0207D418
        Assert.Equal(0u, vic.Flags40 & 0x80);
        Assert.Equal(0u, vic.Flags44 & 2);
    }

    [Fact]
    public void GrabThinningKeepsOnePairPerAttackRecord()
    {
        var joints = new BattleColJoints();
        var att = new BattleHitObject();
        var (grab, _) = Box(att, 0x11000001, 0, 0, 0);
        var v1 = new BattleHitObject(); var v2 = new BattleHitObject();
        var (h1, _) = Box(v1, BattleHitBox.HurtBox | 2, 0, 0, 0);
        var (h2, _) = Box(v2, BattleHitBox.HurtBox | 4, 0, 0, 0);
        joints.Queue(h1, grab);
        joints.Queue(h2, grab);
        joints.CreatePass(new Rng(8));                                           // bit 3 set: the other pair is dropped
        var j = Assert.Single(joints.Joints);
        Assert.Same(v1, j.B);
        joints.ReleaseAll(v1);
        joints.Queue(h1, grab);
        joints.Queue(h2, grab);
        joints.CreatePass(new Rng(0));                                           // clear: the outer pair is dropped
        Assert.Same(v2, Assert.Single(joints.Joints).B);
    }

    [Fact]
    public void TheHolderTakesTheHeldObjectsWallContacts()
    {
        var joints = new BattleColJoints();
        var att = new BattleHitObject();
        var vic = new BattleHitObject();
        var (grab, _) = Box(att, 0x11000001, 0, 0, 0);
        var (hurt, _) = Box(vic, BattleHitBox.HurtBox | 2, 0, 0, 0);
        joints.Queue(hurt, grab);
        joints.CreatePass(new Rng(0));
        vic.Flags78 = 0x40 | 0x10;                                               // last frame: wall left, ceiling
        att.Move.Vx = -0x100; att.Move.Vy = -0x80;
        Assert.Equal(5u, BattleColJoints.ContactBits(att, att.Move));
        Assert.Equal(0, att.Move.Vx);
        Assert.Equal(0, att.Move.Vy);
        Assert.Equal(0u, BattleColJoints.ContactBits(vic, vic.Move));             // only the holder (+8)
    }

    // ---- a real grab attack in a battle ----

    private readonly FakePlatform _p = new();
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);
    private InputState _prev;

    private void Step(BattleScene s)
    {
        _prev = InputState.Next(_prev, 0, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    /// <summary>A story deck whose first character has an attack motion with a grab box (record bit 12 → +0x14 bit
    /// 0x1000000, table 0x0209FD44) without the keep flag: the motion is played next to the opponent, the grab box makes a
    /// kind-1 joint, the opponent is frozen and follows the box, the attacker's note condition 10 sees it, and the joint
    /// ends when the box goes off.</summary>
    [Fact]
    public void ARealGrabAttackHoldsTheOpponent()
    {
        var game = new JusGame(_p, new TestExternals());
        BattleScene? s = null;
        int motion = -1, frame = -1;
        BattleBox grabBox = default;
        for (int n = 1; n < 80 && s is null; n++)
        {
            BattleScene c;
            var decks = new byte[]?[] { BattleTests.CpuDeckStatic($"deck/jadv/{n:D3}.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
            try { c = new BattleScene(game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(Arm9.Value)); }
            catch (NullReferenceException) { continue; }
            catch (FileNotFoundException) { continue; }
            var f = c.Fighters[0];
            if (f?.ColWorks is not { } works) continue;
            foreach (var m in f.Motions.Motions)
            {
                if ((m.Id & ~0xFF) != f.Base) continue;
                for (int fr = 0; fr < m.Length && motion < 0; fr++)
                {
                    var boxes = works.Boxes(f.Motions, m.Id, fr, false, new BattleHitObject(), 1, 0, 0, out _);
                    if (boxes.FirstOrDefault(b => (b.Flags14 & 0x3000000) == 0x1000000 && (b.Flags18 & 0x10000) == 0) is { } g)
                    { motion = m.Id - f.Base; frame = fr; grabBox = g.Box; }
                }
                if (motion >= 0) break;
            }
            if (motion >= 0) s = c;
        }
        Assert.NotNull(s);
        for (int i = 0; i < 200 && s!.Flow!.Current != BattleFlow.State.Main; i++) Step(s);
        for (int i = 0; i < 20; i++) Step(s!);
        var me = s!.Fighters[0]!; var foe = s.Fighters[1]!;
        me.SetFacing(false);
        foe.Move.X = foe.Move.PrevX = me.X + (grabBox.X << 8);
        foe.Move.Y = foe.Move.PrevY = me.Y;
        me.PlayMotion(motion);
        var log = new System.Text.StringBuilder();
        BattleColJoint? held = null;
        for (int i = 0; i < frame + 30 && held is null; i++)
        {
            // keep the opponent at the grab box until it is held (the CPU may move)
            foe.Move.X = me.X + (grabBox.X << 8);
            foe.Move.Y = me.Y + ((grabBox.Y + 10) << 8);
            Step(s);
            held = s.GrabJoints.FirstOrDefault();
            log.Append($"{i}: m {me.Sprite.MotionId:X} f {me.Sprite.Frame} foe40 {foe.Col!.Flags40:X}; ");
        }
        Assert.True(held is not null, $"{me.Archive} motion {motion:X} frame {frame}: " + log);
        Assert.Same(me.Col, held!.A);
        Assert.Same(foe.Col, held.B);
        Assert.Contains(held, foe.Col!.Joints);
        Assert.Contains(held, me.Col!.Joints);
        Step(s);
        if (s.GrabJoints.Count != 0)
        {
            Assert.Equal(0x400u, foe.Move.Flags & 0x400);
            var r = held.NodeA.Rects[0];
            Assert.Equal(me.Move.X + (r.X + held.X18) * 0x100, foe.Move.X);
        }
        int frames = 0;
        for (int i = 0; i < 400 && s.GrabJoints.Count != 0; i++) { Step(s); frames++; }
        Assert.True(frames > 1, "the hold lasts while the grab box is on");            // op_b_04 motion 0x2B: about 100 frames
        Assert.Empty(s.GrabJoints);
        Assert.Empty(foe.Col.Joints);
        Assert.Equal(0u, foe.Move.Flags & 0x400);
    }
}
