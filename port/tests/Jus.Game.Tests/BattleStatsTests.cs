using System.Buffers.Binary;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>The collision manager's per-pair statistics (manager +0x154: FUN_02080F14 / FUN_020821C4 / FUN_0207F480)
/// and BattleCharaInfo's play-style profile (FUN_021607FC, FUN_021607C0, Battle_CharaInfoPopularSet 0x0216002C).</summary>
public sealed class BattleStatsTests
{
    private static readonly Lazy<NdsRom> Rom = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")));

    private static byte[] Mem(uint addr, int n)
    {
        var rom = Rom.Value;
        if (addr >= rom.Arm9.RamAddress && addr < rom.Arm9.RamAddress + rom.Arm9.Size)
            return rom.Arm9Binary.AsSpan((int)(addr - rom.Arm9.RamAddress), n).ToArray();
        var ov = rom.Arm9Overlays.First(o => o.Id == 6);
        return rom.ReadOverlay(ov).AsSpan((int)(addr - ov.RamAddress), n).ToArray();
    }

    private sealed class ZeroRandom : IBattleRandom { public uint Next() => 0; }

    private static (BattleHitBox Hurt, BattleHitBox Attack) Boxes(uint victimTeam, uint attackFlags)
    {
        var victim = new BattleHitObject { PixelX = 100, PixelY = 100 };
        var attacker = new BattleHitObject { PixelX = 80, PixelY = 100 };
        var hurt = new BattleHitBox { Owner = victim, Flags14 = BattleHitBox.HurtBox | victimTeam, Box = new BattleBox(0, -16, 8, 16) };
        var data = new BattleAttackData(1, 1, 0, 0, 10, 2, 3, 0, 0, 0, -1, -1, 0, 0);
        var attack = new BattleHitBox { Owner = attacker, Flags14 = attackFlags, Data = data, Box = new BattleBox(16, -16, 8, 8) };
        return (hurt, attack);
    }

    [Fact]
    public void AHitIsRecordedPerAttackerAndVictimAndRowZeroIsClearedEachPass()
    {
        var r = new BattleHitResolver(BattleHitTables.FromArm9(Mem), new ZeroRandom());
        var (h1, a0) = Boxes(2, 1);                                                  // player 0 hits player 1
        r.Apply(h1, a0);
        int dmg = 10 * 0x100 >> 2;
        Assert.Equal(dmg, r.Stat(0, 1, 0));
        Assert.Equal(2 * 0x100, r.Stat(0, 1, 6));
        Assert.Equal(0, r.Stat(0, 1, 5));
        r.EndSum();                                                                   // FUN_020821C4's tail
        Assert.Equal(dmg, r.Stat(0, 1, 5));
        Assert.Equal(0x200, r.Stat(0, 1, 11));
        Assert.Equal(dmg, r.TrainingDamage(0));                                      // FUN_02150E74: +0x184 + 0x188 + 0x190 + 0x194
        Assert.Equal(0, r.TrainingDamage(1));
        Assert.False(r.HitOpponentWith1700(0, 2));                                    // word 1 / 7 are 0

        var (h0, a1) = Boxes(1, 2 | 0x100);                                          // player 1 hits player 0 with bit 0x100
        r.Apply(h0, a1);
        Assert.Equal(dmg, r.Stat(1, 0, 1));
        Assert.True(r.HitOpponentWith1700(1, 2));                                     // query 0x47: +0x158 / +0x170 of (1, 0)
        Assert.False(r.HitOpponentWith1700(1, 0));                                    // only players below +0x158

        r.ClearStatsRow0();                                                           // FUN_0207F480: 0xC0 bytes only
        Assert.Equal(0, r.Stat(0, 1, 0));
        Assert.Equal(dmg, r.Stat(1, 0, 1));                                           // the other rows keep accumulating
    }

    [Fact]
    public void SupportAndGuardBoxesAreNotRecorded()
    {
        var r = new BattleHitResolver(BattleHitTables.FromArm9(Mem), new ZeroRandom());
        var (h, a) = Boxes(2, 0x10);                                                  // support koma of player 0
        r.Apply(h, a);
        Assert.Equal(10 * 0x100 >> 2, r.Stat(0, 1, 2));                               // [2]: high nibble
        var (g, b) = Boxes(2 | 0x100, 1);                                             // hurt box +0x14 bit 0x100: skipped
        r.Apply(g, b);
        Assert.Equal(0, r.Stat(0, 1, 0));
    }

    private sealed class World : IBattleCharaInfoWorld
    {
        public bool AiObjectBound => true;
        public bool CpuLoaded => false;
        public int AiNearestDistance => 0;
        public int PlayerCount => 2;
        public int Player0Rank => 0;
        public bool LowHp25 => false;
        public int DeckClass(int player) => player == 0 ? 0 : 2;
        public uint ColDealt => 0x2000;
    }

    [Fact]
    public void FrameAveragesEvery32ndCall()
    {
        var info = new BattleCharaInfo();
        var w = new World();
        for (int i = 0; i < 31; i++) info.Frame(w);
        Assert.Equal(0, info.I32(0x20));
        info.Frame(w);
        Assert.Equal(0, info.Flag6C);
        Assert.Equal(0x2000, info.I32(0x20));                                         // (0x4000 + 0) >> 1: FUN_02160A10 of itself
        Assert.Equal(0x2000, info.I32(0x24));                                         // rank 0
        Assert.Equal(0x4000, info.I32(0x28));                                         // HP above 25 %
        Assert.Equal(1, info.I32(0x60));                                              // class 0 vs 2
        Assert.Equal(32, info.U16(0x64));
        Assert.Equal(0, info.Raw[0x6B]);
    }

    [Fact]
    public void ComboLevelCountsNewMaxima()
    {
        var info = new BattleCharaInfo();
        info.ComboLevel(2);
        info.ComboLevel(1);
        info.ComboLevel(3);
        info.ComboLevel(3);
        Assert.Equal(2, info.I32(0x38));
        Assert.Equal(3, info.Raw[0x6A]);
    }

    private static byte[] Rows => Mem(0x021714C4, 11);

    [Fact]
    public void PopularSetFoldsTheFirstBattle()
    {
        var info = new BattleCharaInfo();
        var save = new byte[0x7558];
        Assert.Null(info.PopularSet(save, 4, Rows, false));
        var rec = info.PopularSet(save, 0, Rows, false)!;
        Assert.Equal(1, save[0x73F6]);                                                // 0x020B76AE
        Assert.Equal(1, info.U16(2));                                                 // the rows count themselves
        Assert.Equal(19, BinaryPrimitives.ReadUInt16LittleEndian(save.AsSpan(0x73C6)));   // 0x6400 / 1300
        for (int k = 0; k < 13; k++) Assert.Equal(19, rec[0x17 + k]);                 // 20·0x6400 / 26000
        for (int k = 0; k < 10; k++) Assert.Equal(0, rec[0x24 + k]);
        Assert.Equal(2, BinaryPrimitives.ReadUInt16LittleEndian(save.AsSpan(0x73F4)));    // not won: +2
        Assert.Equal(0, rec[0x2E]);
    }

    [Fact]
    public void PopularSetAveragesAndDecaysAtTen()
    {
        var info = new BattleCharaInfo();
        for (int i = 0; i < 5; i++) info.Inc32(0x30);
        info.Inc16(0x3C);
        var save = new byte[0x7558];
        save[0x73F6] = 9;
        BinaryPrimitives.WriteUInt32LittleEndian(save.AsSpan(0x73A8), 1000);
        BinaryPrimitives.WriteUInt16LittleEndian(save.AsSpan(0x73B0), 50);
        var rec = info.PopularSet(save, 6, Rows, true)!;
        Assert.Equal(100, BinaryPrimitives.ReadUInt16LittleEndian(rec.AsSpan(8)));    // 1005 / 10
        Assert.Equal(5, rec[0xC]);                                                    // 51 / 10
        Assert.Equal(0, save[0x73F6]);                                                // reset at ≥ 10
        Assert.Equal(100u, BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(0x73A8)));
        Assert.Equal(51, BinaryPrimitives.ReadUInt16LittleEndian(save.AsSpan(0x73B0))); // +0x08 is not divided
        BattleCharaInfo.StoreRating(save, 7);
        Assert.Equal(7, save[0xAEC]);
    }
}
