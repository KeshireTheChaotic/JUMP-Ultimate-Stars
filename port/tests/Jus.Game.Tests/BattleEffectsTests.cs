using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>CommonEffect (CommonEffect_Init 0x0206C244 / FUN_0206C7FC) as <see cref="BattleEffects"/>.</summary>
public sealed class BattleEffectsTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);

    private static BattleEffects Create() => new(new ResourceManager(RomAssetsForTests.Instance), Tables.Value);

    [Fact]
    public void InitMountsTheFourGroupArchives()
    {
        var fx = Create();
        // one motion from each group: comm_a 0x21xxxx, comm_b 0x22xxxx, comm_c 0x23xxxx, comm_g 0x24xxxx
        foreach (uint id in new uint[] { 0x21000C, 0x220009, 0x230017, 0x240000 })
            Assert.NotNull(fx.Spawn(id, 0, 0));
        Assert.Null(fx.Spawn(0x21FFFF, 0, 0));                  // no such motion
        Assert.Null(fx.Spawn(0x401203, 0, 0));                  // outside the groups and nothing registered
    }

    [Fact]
    public void AnEffectShowsEachFrameOfItsMotionThenIsDestroyed()
    {
        var fx = Create();
        var e = fx.Spawn(0x21000C, 100, 60)!;                   // guard spark, 12 frames
        Assert.Equal(12, e.Length);
        for (int i = 1; i <= 12; i++)
        {
            fx.Step();
            Assert.False(e.Dead);
            Assert.Equal(i, e.Time);
        }
        fx.Step();                                              // the time passes the length: +0x58 = −1 → deleted
        Assert.True(e.Dead);
        Assert.Empty(fx.Active);
    }

    [Fact]
    public void EffectsDrawUnderTheCamera()
    {
        var fx = Create();
        var screen = new FakeScreen();
        fx.Spawn(0x230017, 128, 96);
        fx.Step();
        screen.Clear(0xFF000000);
        fx.Draw(screen, (x, y) => (x, y));
        Assert.Contains(screen.Pixels.ToArray(), p => p != 0xFF000000);
        screen.Clear(0xFF000000);
        fx.Draw(screen, (x, y) => (x + 1000, y));                // moved off screen by the camera
        Assert.DoesNotContain(screen.Pixels.ToArray(), p => p != 0xFF000000);
    }

    [Fact]
    public void AttachedEffectsFollowTheCharacter()
    {
        var fx = Create();
        var m = new BattleMoveObject { X = 50 << 8, Y = 70 << 8 };
        m.CopyPosition();
        var att = fx.SpawnOnChara(0x220009, m, attached: true)!;                // FUN_0215F6E4(chara, id, 1)
        var at = fx.SpawnOnChara(0x230001, m, attached: false)!;                // FUN_0215F6E4(chara, id, 0)
        m.X = 90 << 8;
        Assert.Equal((50, 70), att.World);                      // it hangs at the node, which moves with the copy (0xA6000)
        m.CopyPosition();
        Assert.Equal((90, 70), att.World);
        Assert.Equal((50, 70), at.World);
    }

    [Fact]
    public void HitEventsSpawnFlippedEffects()
    {
        var fx = Create();
        IBattleHitEvents ev = new BattleHitEventCallbacks((_, _) => { }, effects: fx);
        ev.SpawnEffect(0x21000D, 10, 20, true);
        ev.SpawnEffect(0x21000E, 30, 40);
        Assert.Equal(2, fx.Active.Count);
        Assert.True(fx.Active[0].Flipped);
        Assert.False(fx.Active[1].Flipped);
        Assert.Equal((30, 40), fx.Active[1].World);
    }

    /// <summary>3D effect parts with flag 0x40 are 4-colour textures at double width (ITCM 0x01FF804C: TEXIMAGE format 2,
    /// width size + 1). The effect drawer (Ov06CharaSprite) draws them like SpriteActor, not as 4bpp.</summary>
    [Fact]
    public void FourColourEffectPartsDrawAsTwoBitsPerPixel()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        var t = Tables.Value;
        int found = 0;
        for (uint i = 0; i < 4; i++)
        {
            uint p = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(t.ReadRange(BattleEffects.ArchiveTableAddress + i * 4, 4));
            var s = t.ReadRange(p, 16);
            int n = Array.IndexOf(s, (byte)0);
            res.Mount(System.Text.Encoding.ASCII.GetString(s, 0, n < 0 ? s.Length : n));
            int id = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(t.ReadRange(BattleEffects.GroupIdAddress + i * 4, 4));
            var bank = new DstxBank(res.Read(id, (byte)'@'), x => res.Read(x, (byte)'B'));
            var set = new AlmtMotionSet(res.Read(id, (byte)'A'));
            if (!bank.Texture.IsLinear) continue;
            foreach (var m in set.Motions)
                for (int f = 0; f < m.Length; f++)
                {
                    var sprite = new Ov06CharaSprite(bank, set, m.Id);
                    sprite.SetFrame(f);
                    int cell = sprite.Cell;
                    if ((uint)cell >= (uint)bank.Cells.Count || !bank.Cells[cell].Any(q => (q.Size & 0x40) != 0)) continue;
                    var a = new FakeScreen(); a.Clear(0xFF010203);
                    var b = new FakeScreen(); b.Clear(0xFF010203);
                    sprite.Draw(a, 128, 96);
                    new SpriteActor(bank, set, m.Id) { X = 128, Y = 96, FixedCell = cell }.Draw(b);
                    Assert.Equal(b.Pixels.ToArray(), a.Pixels.ToArray());
                    found++;
                }
        }
        Assert.True(found > 0);
    }

    [Fact]
    public void RegisteredBanksServeOtherIds()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        var fx = new BattleEffects(res, Tables.Value);
        Assert.Null(fx.Spawn(0x084100, 0, 0));
        // a character's sprite bank and motions (chr/bb_b_01.aar, base 0x084100), as BattleScene.LoadChara reads them
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/bb_b_01.aar");
        res.Mount("chr/bb_b_01c.aar");
        var bank = new DstxBank(res.Read(0x084100, (byte)'@'), t => res.Read(t, (byte)'B'));
        fx.Register(bank, new AlmtMotionSet(res.Read(0x084100, (byte)'A')));
        Assert.NotNull(fx.Spawn(0x084100, 0, 0));
    }
}
