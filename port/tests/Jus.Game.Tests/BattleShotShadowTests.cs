using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>
/// The shot shadow (record flag 2, FUN_0216ECE4): an effect re-parented to the shot's node. Type 7 (0x0216DF50 /
/// 0x0216E1C0 / 0x0216E39C) shows it while grounded; the FUN_0216F100 types (update FUN_0216F398, destroy 0x0216F99C)
/// place it on the floor under the shot within record +0x1D px. Only bl_s_04 record 13 (type 7, effect 0x17843F) has the
/// flag in the ROM; the floor case is checked with a record built here.
/// </summary>
public sealed class BattleShotShadowTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);

    private sealed class Host(ResourceManager res, BattleEffects effects) : IBattleShotHost
    {
        private readonly BattleShotNodeLookup _lookup = new(res);
        public int? Floor;
        public IBattleObjNode? CreateNode(BattleObj shooter, int motion) => _lookup.CreateNode(motion);
        public int StageKind(int x, int y) => 0;
        public void PlaySe(int arc, int n) { }
        public void Effect(int id, int x, int y) { }
        public BattleEffect? Shadow(BattleObj shooter, int id) =>
            _lookup.EffectSource(id) is { } s ? effects.SpawnFrom(s.Bank, s.Set, (uint)id, 0, 0) : null;
        public int? FloorY(int x, int y) => Floor;
        public IBattleRandom Random { get; } = new Fixed();
        public void Log(string message) { }
        private sealed class Fixed : IBattleRandom { public uint Next() => 7; }
    }

    private static (BattleShotManager Shots, BattleEffects Effects, Host Host, BattleObj Shooter, BattleShotData Data) Make()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrBin.aar");
        res.Mount("chr/ChrArc.aar");
        res.Mount("chr/bl_s_04.aar");
        res.Mount("chr/bl_s_04_2.aar");                                            // the support's type variant (BattleSupport)
        res.Mount("stage/stage.aar");
        var data = new BattleShotData(res.Read("chr/shot/bl_s_04.bin"));
        var objs = new BattleObjManager(new BattleColManager(), new BattleMoveManager());
        var g = BattleMapGimmicks.Create(true, new BattleMobFile(res.Read("stage/bg_na.mob")), objs, new GimmickHost(),
            new BattleColWorks(Tables.Value, null), Tables.Value.ReadRange)!;
        var effects = new BattleEffects(res, Tables.Value);
        var host = new Host(res, effects);
        return (new BattleShotManager(objs, host), effects, host, g.Shooter!, data);
    }

    private sealed class GimmickHost : IBattleGimmickHost
    {
        public BattleStageObjNode? CreateNode() => new([]);
        public void Fire(BattleObj shooter, BattleShotData data, BattleShotRecord rec, bool facingLeft, int x, int y, byte p6) { }
        public void PlaySe(int arc, int n) { }
        public void Effect(uint id, int x, int y, bool flip) { }
        public void Quake(short frames, byte ax, byte ay) { }
        public uint MapFlags { get; set; }
        public void SetConveyor(int i, bool on) { }
        public void SetFloorSolid(int i, bool on) { }
        public IBattleRandom Random { get; } = new Fixed();
        private sealed class Fixed : IBattleRandom { public uint Next() => 7; }
    }

    [Fact]
    public void OnlyBlS04RecordThirteenHasTheShadowFlag()
    {
        var (_, _, _, _, data) = Make();
        var r = data[13]!;
        Assert.Equal(7, r.Type);
        Assert.NotEqual(0u, r.Flags & 2);
        Assert.Equal(0x17843F, r.Value10);                                          // args +0x18 → FUN_0216ECE4
    }

    [Fact]
    public void TypeSevenShowsItsLoopingShadowWhileGroundedAndDeletesIt()
    {
        var (shots, effects, _, shooter, data) = Make();
        // 0x0216DF50 returns 0, so FUN_0216AB58 returns no shot; the shot is in the live list
        Assert.Null(shots.FireAt(shooter, data, data[13]!, true, 0x10000, 0x8000, 0, null, null, -1, 0, 0));
        var s = Assert.Single(shots.Live);
        var shadow = s.Shadow;
        Assert.NotNull(shadow);
        Assert.Equal(0x17843Fu, shadow!.Id);
        Assert.True(shadow.Loops);
        Assert.True(shadow.Flipped);                                                // args +0x1C
        var m = s.Obj!.Col!.Move;
        Assert.Equal((m.X >> 8, m.Y >> 8), shadow.World);                          // re-parented to the node, offset 0

        s.Obj.Col.Flags78 &= ~2u;
        shots.Update();
        Assert.False(shadow.Visible);
        s.Obj.Col.Flags78 |= 2;
        shots.Update();
        Assert.True(shadow.Visible);
        Assert.Equal((m.X >> 8, m.Y >> 8), shadow.World);                          // it follows the shot

        for (int i = 0; i < shadow.Length * 3; i++) effects.Step();
        Assert.Contains(shadow, effects.Active);                                    // a looping motion never ends by itself

        s.Obj.Flags2C |= 8;                                                         // 0x0216E1C0 ends the shot → 0x0216E39C
        shots.Update();
        Assert.DoesNotContain(s, shots.Live);
        Assert.True(shadow.Dead);
        effects.Step();
        Assert.DoesNotContain(shadow, effects.Active);
    }

    [Fact]
    public void ObjectShotsPutTheShadowOnTheFloorWithinRange()
    {
        var (shots, _, host, shooter, data) = Make();
        var src = data[13]!;
        // a type-0 record (FUN_0216F100 / FUN_0216F398) with the shadow flag and a 20 px range
        var rec = src with { Type = 0, Flags = 2, Life = 100, Speed = 0, Next1D = 20 };
        shots.FireAt(shooter, data, rec, false, 0x10000, 0x8000, 0, null, null, -1, 0, 0);
        var s = Assert.Single(shots.Live);
        var shadow = s.Shadow!;
        Assert.False(shadow.Flipped);
        var m = s.Obj!.Col!.Move;

        host.Floor = m.Y + 10 * 0x100;
        shots.Update();
        Assert.True(shadow.Visible);
        Assert.Equal((m.X >> 8, (m.Y >> 8) + 10), shadow.World);                   // transform +0x10 = dy << 12

        host.Floor = m.Y + 21 * 0x100;                                              // past +0x4C
        shots.Update();
        Assert.False(shadow.Visible);

        host.Floor = m.Y + 20 * 0x100;
        shots.Update();
        Assert.True(shadow.Visible);

        host.Floor = -1;                                                            // no floor
        shots.Update();
        Assert.False(shadow.Visible);

        host.Floor = m.Y + 5 * 0x100;
        s.Obj.Col.Flags78 |= 4;                                                     // a wall contact hides it
        shots.Update();
        Assert.False(shadow.Visible);
    }
}
