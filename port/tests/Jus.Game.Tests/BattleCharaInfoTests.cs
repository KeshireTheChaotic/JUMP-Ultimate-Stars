using System.Buffers.Binary;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>BattleCharaInfo (Battle_CharaInfoCreate 0x0215FFE0) counters +0x6E + 2·id and their call sites.</summary>
public sealed class BattleCharaInfoTests
{
    private static readonly Lazy<byte[]> Ov6 = new(() =>
    {
        var rom = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds"));
        return rom.ReadOverlay(rom.Arm9Overlays[6]);
    });
    private static ReadOnlySpan<byte> Ov(uint addr, int n) => Ov6.Value.AsSpan((int)(addr - 0x0214CD20), n);

    private static BattleCharaParams Params()
    {
        short[] T(uint a) { var s = Ov(a, 16).ToArray(); return [.. Enumerable.Range(0, 8).Select(i => BinaryPrimitives.ReadInt16LittleEndian(s.AsSpan(i * 2)))]; }
        return new(BattleChrBTable.Load(RomAssetsForTests.Instance), BattleAbilityTable.Load(RomAssetsForTests.Instance),
            0, 3, T(0x02171108), T(0x02171118));
    }

    private sealed class Body : IBattleCharaBody
    {
        public BattleMoveObject Move { get; } = new() { X = 100 << 8, Y = 300 << 8 };
        public uint Contact => 2;
        public bool FacingLeft { get; private set; }
        public int Motion { get; private set; }
        public bool NoteTrackMotionEnded => false;
        public bool NodeMotionFinished => true;
        public bool HsvActive => false;
        public void SetFacing(bool left) => FacingLeft = left;
        public void PlayMotion(int n) => Motion = n;
        public void SetHsv(int code) { }
        public void ClearHsv() { }
    }

    private static InputState Pad(PadButtons held, PadButtons prev) => InputState.Next(new InputState(prev, 0, 0, false, false, 0, 0), held, false, 0, 0);

    private static void Run(BattleCharacter c, params PadButtons[] frames)
    {
        var prev = PadButtons.None;
        foreach (var f in frames) { c.Update(Pad(f, prev)); prev = f; }
    }

    [Fact]
    public void CreateZeroesAndCountsSaturate()
    {
        var info = new BattleCharaInfo();
        Assert.Equal(0x1F, BattleCharaInfo.CounterCount);                           // +0x6E..+0xAB of 0xAC bytes
        Assert.Equal(1, info.Flag6C);
        for (int i = 0; i < 0x10005; i++) info.Count(0x1D);
        Assert.Equal(0xFFFF, info.Counter(0x1D));                                   // FUN_0215D82C stops at −1
        Assert.Equal(0, info.Counter(1));
    }

    [Fact]
    public void WalkCountsOncePerWalkStateEntry()
    {
        var c = new BattleCharacter(new Body(), Params()) { Info = new BattleCharaInfo() };
        Run(c, 0, PadButtons.Right, PadButtons.Right, PadButtons.Right, 0, 0, PadButtons.Left, PadButtons.Left);
        Assert.Equal(2, c.Info!.Counter(1));                                        // FUN_0215D760 first frame, twice
        Assert.Equal(0, c.Info.Counter(2));
    }

    [Fact]
    public void JumpCountsOnEntry()
    {
        var c = new BattleCharacter(new Body(), Params()) { Info = new BattleCharaInfo() };
        Run(c, 0, PadButtons.A, PadButtons.A, PadButtons.A);
        Assert.Equal(BattleCharacter.StateJump, c.Slot.Id);
        Assert.Equal(1, c.Info!.Counter(2));                                        // FUN_0215DBA4
    }

    [Fact]
    public void NoInfoNoCount()
    {
        var c = new BattleCharacter(new Body(), Params());                          // not the local player: +0x1A4 = 0
        Run(c, 0, PadButtons.Right, PadButtons.Right);
        Assert.Null(c.Info);
    }

    [Fact]
    public void MissionKind1ClearsAfterTheCount()
    {
        var info = new BattleCharaInfo();
        var w = new World(info);
        BattleRules rules = null!;                                                  // kinds 1–3 don't read the rules
        Assert.False(MissionClearCheck.Test(1, 0xD, 2, rules, 2, w));               // 0x02160B40: v ≤ counter
        info.Count(0xD);
        Assert.False(MissionClearCheck.Test(1, 0xD, 2, rules, 2, w));
        info.Count(0xD);
        Assert.True(MissionClearCheck.Test(1, 0xD, 2, rules, 2, w));
        Assert.True(MissionClearCheck.Test(3, 0xA, 0, rules, 2, w));                // 0x02160B80: counter == 0
        Assert.False(MissionClearCheck.Test(2, 0xD, 1, rules, 2, w));               // 0x02160B60: counter ≤ v
    }

    private sealed class World(BattleCharaInfo info) : IMissionClearWorld
    {
        public bool HasCharaInfo => true;
        public int CharaInfoCounter(int id) => info.Counter(id);
        public bool CharaInfoCountersKept => true;
        public (int Hp, int MaxHp) CurrentKomaHp => (0, 0);
        public IReadOnlyList<MissionKoma> DeckKoma => [];
        public int DeckCount => 0;
        public int DeckBattleCount => 0;
        public int DeckSupportCount => 0;
        public int DeckHelpCount => 0;
        public int GaugeLevelMax => 0;
        public int GaugeLevel => 0;
    }

    private sealed class FighterHooks : IBattleFighterHooks
    {
        public bool First = true;
        public void RequestState(BattleFighterCombat c, byte id, BattleFighterState state) { }
        public void RestartState(BattleFighterCombat c) => First = true;
        public bool FirstFrame(BattleFighterCombat c) { bool f = First; First = false; return f; }
        public void SetMotion(BattleFighterCombat c, uint motion) { }
        public bool MotionEnded(BattleFighterCombat c) => false;
        public bool MotionPlaying(BattleFighterCombat c) => true;
        public bool TryFall(BattleFighterCombat c) => false;
        public void Stand(BattleFighterCombat c) { }
        public void Walk(BattleFighterCombat c) { }
        public void SetFacing(BattleFighterCombat c, bool left) { }
        public int Facing(BattleFighterCombat c) => 0;
        public void SetVisible(BattleFighterCombat c, bool visible) { }
        public int HelpType(BattleFighterCombat c) => 3;
        public bool DeckCanUseHelp(BattleFighterCombat c) => true;
        public bool DeckDamage(BattleFighterCombat c, int damage) => true;
        public void DeckGauge(BattleFighterCombat c, int delta) { }
        public void PlaySe(int arc, int n) { }
        public void Effect(BattleFighterCombat c, uint id) { }
    }

    [Fact]
    public void AttackCountsTheRowsStartAndHitCounters()
    {
        var table = BattleAttackTable.Parse(Ov(BattleAttackTable.Address, BattleAttackTable.RowCount * BattleAttackTable.RowSize));
        var hooks = new FighterHooks();
        var attack = new BattleAttack(table, hooks);
        var info = new BattleCharaInfo();
        var c = new BattleFighterCombat { Col = new BattleHitObject { Flags78 = 2 }, Info = info, Input = 0x80 };
        Assert.True(attack.TryStart(c, 0));                                         // attack 1
        attack.Run(c);                                                              // first frame: row 1 +9
        int start = table[1].StartCounter, hit = table[1].HitCounter;
        Assert.Equal(1, info.Counter(start));
        c.Input = 0;
        c.Col.Dealt158 = 1;                                                         // a hurt box was hit this frame
        attack.Run(c);
        Assert.Equal(1, info.Counter(hit));                                         // row +0xA
        Assert.Equal(1, info.Counter(0x17));                                        // collision +0x40 bit 0x200000 clear
        Assert.Equal(0, info.Counter(0x16));
    }
}
