using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>Attacks, hit detection and damage (BattleAttack / BattleHit / BattleHitReaction), on synthetic boxes and
/// with the JUS tables read from the ROM.</summary>
public sealed class BattleHitTests
{
    private static readonly Lazy<NdsRom> Rom = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")));

    /// <summary>arm9 or overlay-6 memory (the test reads the JUS tables itself, as the brief asks).</summary>
    private static byte[] Mem(uint addr, int n)
    {
        var rom = Rom.Value;
        if (addr >= rom.Arm9.RamAddress && addr < rom.Arm9.RamAddress + rom.Arm9.Size)
            return rom.Arm9Binary.AsSpan((int)(addr - rom.Arm9.RamAddress), n).ToArray();
        var ov = rom.Arm9Overlays.First(o => o.Id == 6);
        return rom.ReadOverlay(ov).AsSpan((int)(addr - ov.RamAddress), n).ToArray();
    }

    private static BattleHitTables Tables => BattleHitTables.FromArm9(Mem);
    private static BattleAttackTable AttackTable =>
        BattleAttackTable.Parse(Mem(BattleAttackTable.Address, BattleAttackTable.RowCount * BattleAttackTable.RowSize));

    private sealed class FixedRandom(params uint[] values) : IBattleRandom
    {
        private int _i;
        public uint Next() => values[_i++ % values.Length];
    }

    private sealed class Hooks : IBattleFighterHooks
    {
        public List<(byte Id, BattleFighterState State)> Requests { get; } = [];
        public List<uint> Motions { get; } = [];
        public List<(int, int)> Se { get; } = [];
        public bool HelpOk = true, Alive = true, First, Ended = false, Playing = true;
        public int Restarts, FacingValue = 1, DamageTaken, GaugeDelta;
        public bool? FacingRight;
        public void RequestState(BattleFighterCombat c, byte id, BattleFighterState state) => Requests.Add((id, state));
        public void RestartState(BattleFighterCombat c) => Restarts++;
        public bool FirstFrame(BattleFighterCombat c) { bool f = First; First = false; return f; }
        public void SetMotion(BattleFighterCombat c, uint motion) => Motions.Add(motion);
        public bool MotionEnded(BattleFighterCombat c) => Ended;
        public bool MotionPlaying(BattleFighterCombat c) => Playing;
        public bool TryFall(BattleFighterCombat c) => false;
        public void Stand(BattleFighterCombat c) => Requests.Add((0, BattleFighterState.Attack));
        public void Walk(BattleFighterCombat c) { }
        public void SetFacing(BattleFighterCombat c, bool right) => FacingRight = right;
        public int Facing(BattleFighterCombat c) => FacingValue;
        public void SetVisible(BattleFighterCombat c, bool visible) { }
        public int HelpType(BattleFighterCombat c) => 3;
        public bool DeckCanUseHelp(BattleFighterCombat c) => HelpOk;
        public List<string> Deck { get; } = [];
        public void DeckMark(BattleFighterCombat c, int flag) => Deck.Add($"mark {flag:X}");
        public void DeckCancelPending(BattleFighterCombat c) => Deck.Add("cancel");
        public void DeckNextKoma(BattleFighterCombat c) => Deck.Add($"next after {DamageTaken}");
        public void SetLandStep(BattleFighterCombat c, sbyte step) => Log.Add($"land {step}");
        public void OthersGauge(BattleFighterCombat c, int delta) => Deck.Add($"others {delta}");
        public void ArmedEffect(BattleFighterCombat c, sbyte index) => Log.Add($"armed {index}");
        public bool DeckDamage(BattleFighterCombat c, int damage) { DamageTaken += damage; return Alive; }
        public void DeckGauge(BattleFighterCombat c, int delta) => GaugeDelta += delta;
        public void PlaySe(int arc, int n) => Se.Add((arc, n));
        public void Effect(BattleFighterCombat c, uint id) { }
        public List<string> Log { get; } = [];
        public void RandomEffect(BattleFighterCombat c, uint id) => Log.Add($"fx {id:X}");
        public void SetColour(BattleFighterCombat c, int code) => Log.Add($"col {code:X}");
        public void ClearColour(BattleFighterCombat c) => Log.Add("clear");
    }

    private static BattleFighterCombat Fighter() => new() { Col = new BattleHitObject() };

    [Fact]
    public void AttackTableRowsComeFromTheRom()
    {
        var t = AttackTable;
        Assert.Equal(18, t.Rows.Count);
        Assert.Equal(new BattleAttackRow(0x1E, 2, 9, 8, 0x11), t[1]);       // the first normal attack: state 9
        Assert.Equal(0x18u, t[11].Motion);                                    // row 11: motion 0x18, state 0xC
        Assert.Equal(0xC, t[11].StateId);
        Assert.Equal(0xB, t[12].StateId);
        Assert.Equal(0xA, t[13].StateId);
    }

    [Theory]
    [InlineData(0x80u, 1, 1)]          // attack button 0x80, not forward
    [InlineData(0x100u, 1, 2)]
    [InlineData(0x81u, 1, 5)]
    [InlineData(0x84u, 1, 3)]          // forward (right while facing right) + 0x80
    [InlineData(0x88u, 0, 3)]          // forward = left while facing left
    [InlineData(0x1000u, 1, 0xB)]
    [InlineData(0x41u, 1, 0xE)]
    [InlineData(0x40u, 1, 0xD)]
    public void GroundSelectorFollowsFUN_0215A720(uint input, int facing, int expected)
    {
        var h = new Hooks { FacingValue = facing };
        var a = new BattleAttack(AttackTable, h);
        var c = Fighter();
        c.Input = input;
        Assert.Equal(expected, a.SelectGround(c));
    }

    [Fact]
    public void AirAndDashSelectors()
    {
        var c = Fighter();
        c.Input = 0x100;
        Assert.Equal(10, BattleAttack.SelectAir(c));
        c.Input = 0x82;
        Assert.Equal(7, BattleAttack.SelectDash(c));
        c.StatusA0 = 0x1A;                                                    // FUN_02159990 blocks
        Assert.Equal(0, BattleAttack.SelectDash(c));
        Assert.Equal(0, BattleAttack.SelectAir(c));
    }

    [Fact]
    public void TryStartRequestsTheTableStateAndRespectsTheMasks()
    {
        var h = new Hooks();
        var a = new BattleAttack(AttackTable, h);
        var c = Fighter();
        c.Input = 0x80;
        c.Move.Vx = 0x300;
        Assert.True(a.TryStart(c, 0));
        Assert.Equal((byte)9, h.Requests[0].Id);
        Assert.Equal(1, c.Attack);
        Assert.Equal(2u, c.CancelMask);
        Assert.Equal((short)0, c.Move.Vx);
        Assert.NotEqual(0u, c.Col.Flags78 & 0x4000000);

        c.BlockedAttacks = 1 << 1;
        Assert.False(a.TryStart(c, 0));
        c.BlockedAttacks = 0;
        c.Input = 0x40;
        h.HelpOk = false;
        Assert.False(a.TryStart(c, 0));                                       // help needs FUN_0207834C
        h.HelpOk = true;
        Assert.True(a.TryStart(c, 0));
        Assert.Equal(0xFFFFFFFFu, c.CancelMask);
    }

    [Fact]
    public void AttackStateChainsInTheCancelWindow()
    {
        var h = new Hooks { First = true };
        var t = AttackTable;
        var a = new BattleAttack(t, h);
        var c = Fighter();
        c.Input = 0x80;
        a.TryStart(c, 0);
        a.Run(c);                                                             // first frame: motion of row 1
        Assert.Equal(t[1].Motion, h.Motions[^1]);
        c.Col.Flags78 |= 2;                                                   // grounded
        c.Input = 0x100;                                                      // attack 2: not in row 1's mask (2)
        a.Run(c);
        Assert.Equal(2, c.Buffered);
        Assert.Equal(0, h.Restarts);                                          // no window yet
        c.GroundCancel = true;                                                // note command 1
        a.Run(c);
        Assert.Equal(1, h.Restarts);
        Assert.Equal(2, c.Attack);
        Assert.Equal(1, c.Combo);
        Assert.Equal(t[1].CancelMask | t[2].CancelMask, c.CancelMask);
    }

    [Fact]
    public void HitSlotMatchesTheRomBitTable()
    {
        var raw = Mem(0x0209FF34, 9 * 4);                                     // 9 entries; a string follows
        for (uint v = 0; v < 9; v++)
            Assert.Equal(BitConverter.ToInt32(raw, (int)v * 4), BattleHitResolver.BitIndex(v));
        Assert.Equal(0x10, BattleHitResolver.HitSlot(0x200, 0));
        Assert.Equal(0x11, BattleHitResolver.HitSlot(0x100, 0));
        Assert.Equal(1, BattleHitResolver.HitSlot(2, 0));
        Assert.Equal(4 + 2, BattleHitResolver.HitSlot(0x40, 0));
        Assert.Equal(8 + 0, BattleHitResolver.HitSlot(1, 0x40));
    }

    [Fact]
    public void TouchingTheKomaInPlayStartsTheSpecialAndAnotherKomaGoesOnWithIt()
    {
        var h = new Hooks();
        var t = AttackTable;
        var a = new BattleAttack(t, h);
        var c = Fighter();
        c.Koma1CC = 1;
        c.SpecialReady = true;                                                // deck callback code 4
        Assert.True(a.TryStart(c, 0));
        Assert.Equal((0xC, 1, true, 0), ((int)c.Attack, c.SpecialKoma1D0, c.SpecialFlag, (int)c.SpecialCount));
        Assert.Equal(["mark 10"], h.Deck);

        c.Col.Flags78 |= 2;                                                   // grounded
        c.Koma1CC = 2;                                                        // koma 2 was lined up
        a.Run(c);
        Assert.Equal(0, h.Restarts);                                          // not before the cancel window
        c.SpecialReady = false;
        c.GroundCancel = true;
        a.Run(c);
        Assert.Equal((1, 0xC, 1), (h.Restarts, (int)c.Attack, (int)c.SpecialCount));
        Assert.Equal(["mark 10", "mark 20"], h.Deck);                         // 0x20: the deck switches now

        c.Koma1CC = 1;                                                        // back to the first koma: ends in 0xD, for a level
        c.Buffered = 0xC;
        c.Input = 0;
        a.Run(c);
        Assert.Equal((2, 0xD), (h.Restarts, (int)c.Attack));

        c.Attack = 0xC;
        c.Col.Flags78 &= ~2u;                                                 // in the air nothing goes on
        c.Buffered = 0xC;
        c.AirCancel = true;
        a.Run(c);
        Assert.Equal((2, 0), (h.Restarts, (int)c.Buffered));
    }

    [Fact]
    public void AnAttackCanDrainTheOthersGaugeUntilItEnds()
    {
        var h = new Hooks();
        var a = new BattleAttack(AttackTable, h);
        var c = Fighter();
        c.OthersGauge0E2 = -48;                                               // note command 0x11
        a.Run(c);
        a.Run(c);
        BattleAttack.Exit(c);
        a.Run(c);
        Assert.Equal(["others -48", "others -48"], h.Deck);
    }

    [Fact]
    public void ABoxThatWorksOnceGoesOffWhenItHits()
    {
        foreach (bool once in (bool[])[true, false])
        {
            var (hurt, attack) = Boxes(10);
            attack.Node = new BattleColNode { Obj = new BattleColObj { Owner = attack.Owner, Position = () => (0, 0) } };
            if (once) attack.Flags18 |= 1;                                    // data flag 0x20
            Assert.True(BattleHitResolver.Classify(new(hurt, attack), new BattleHitResolver.Lists()));
            Assert.Equal(once ? 2u : 0u, (uint)attack.Node.Flags18 & 2);
        }
    }

    [Fact]
    public void AnArmedCharacterVanishesWhenHit()
    {
        var h = new Hooks();
        var r = Reaction(h);
        var c = Fighter();
        c.Flags11D |= 2;                                                      // note command 9
        c.Held11B = 1;
        c.Col.Flags40 |= 0x10;
        r.Update(c, hitStop: false);
        Assert.Contains((0x14, BattleFighterState.HeldHit), h.Requests.Select(q => ((int)q.Id, q.State)));
        Assert.Contains("armed 1", h.Log);
        Assert.Equal((0, -1), (c.Flags11D & 2, (int)c.Held11B));
        Assert.Equal(0, h.DamageTaken);
    }

    private static (BattleHitBox Hurt, BattleHitBox Attack) Boxes(sbyte damage, sbyte kx = 0, sbyte ky = 0, byte reaction = 1)
    {
        var victim = new BattleHitObject { PixelX = 100, PixelY = 100 };
        var attacker = new BattleHitObject { PixelX = 80, PixelY = 100 };
        victim.Move.X = 100 << 8;
        attacker.Move.X = 80 << 8;
        var hurt = new BattleHitBox { Owner = victim, Flags14 = BattleHitBox.HurtBox, Box = new BattleBox(0, -16, 8, 16) };
        var data = new BattleAttackData(1, reaction, 1, 0, damage, 2, 3, 0, kx, ky, -1, -1, 0, 0);
        var attack = new BattleHitBox { Owner = attacker, Flags14 = 1, Data = data, Box = new BattleBox(16, -16, 8, 8) };
        return (hurt, attack);
    }

    [Fact]
    public void DamageIsBaseTimes64WithoutModifiers()
    {
        var r = new BattleHitResolver(Tables, new FixedRandom(0));
        var (hurt, attack) = Boxes(10);
        int flags = r.ComputeDamage(hurt, attack, out int dmg);
        Assert.Equal(0, flags);
        Assert.Equal(10 * 0x100 >> 2, dmg);
    }

    [Fact]
    public void AffinityAndCriticalFollowTheTables()
    {
        var t = Tables;
        Assert.Equal(0x180, t.Affinity[2]);                                    // 0x0209FEF4 row 0, column 2
        var (hurt, attack) = Boxes(10);
        attack.Owner.Class175 = 2;                                             // attacker class 2 vs victim class 0
        var r = new BattleHitResolver(t, new FixedRandom(0));
        int flags = r.ComputeDamage(hurt, attack, out int dmg);
        Assert.Equal(2, flags);
        Assert.Equal((0xA00 + (0xA00 * 0x80 >> 8)) >> 2, dmg);                 // ×1.5
        Assert.NotEqual(0u, hurt.Owner.Flags40 & 0x400000);

        attack.Owner.Class175 = 0;
        attack.Owner.Flags40 |= 0x2000000;                                     // criticals on; rnd >> 3 & mask[4 → index 4?]
        attack.Owner.HpRatio = 0;                                              // mask index 0 = 1
        flags = new BattleHitResolver(t, new FixedRandom(8)).ComputeDamage(hurt, attack, out dmg);   // (8 >> 3) & 1 = 1: no critical
        Assert.Equal(0, flags);
        flags = new BattleHitResolver(t, new FixedRandom(16)).ComputeDamage(hurt, attack, out dmg);  // (16 >> 3) & 1 = 0: critical
        Assert.Equal(1, flags);
        Assert.Equal(20 * 0x100 >> 2, dmg);
    }

    [Fact]
    public void HitPointIsInsideTheOverlap()
    {
        var r = new BattleHitResolver(Tables, new FixedRandom(3, 5));
        var (x, y) = r.HitPoint(new BattleBox(0, -16, 8, 16), 100, 100, new BattleBox(16, -16, 8, 8), 80, 100);
        // victim x 92..108, attacker 88..104 → 92..104; y: 68..100 vs 76..92 → 76..92
        Assert.Equal(92 + 3, x);
        Assert.Equal(76 + 5, y);
    }

    [Fact]
    public void PairsClassifyAndApply()
    {
        var (hurt, attack) = Boxes(10, kx: 4, ky: 2);
        var pairs = new List<BattleHitPair> { new(hurt, attack) };     // an engine contact (test scaffolding)
        var lists = new BattleHitResolver.Lists();
        Assert.True(BattleHitResolver.Classify(pairs[0], lists));
        var r = new BattleHitResolver(Tables, new FixedRandom(0));
        r.Resolve(lists.Damage);
        var v = hurt.Owner;
        r.Sum(v);
        Assert.Equal(640, v.Damage);
        Assert.Equal(2 * 0x100, v.Gauge);
        Assert.Equal(3, v.Stun);
        Assert.Equal((ushort)1, v.Reaction);
        Assert.NotEqual(0u, v.Flags40 & 0x10);
        // attacker faces right (FacingLeft false): pushed right by 4·0x80 = 0x200
        Assert.Equal((short)0x200, v.KnockX);
        Assert.NotEqual(0u, v.Flags40 & 0x20);
        Assert.Equal((short)(((0x100 * 2 * -0x9E) >> 8) * 0xDF >> 8), v.KnockY);
    }

    private static BattleHitReaction Reaction(Hooks h)
    {
        var stun = Mem(BattleHitReaction.StunByStateAddress, 32).Select(b => (sbyte)b).ToArray();
        var motions = Enumerable.Range(0, 32).Select(i => BitConverter.ToUInt32(Mem(BattleHitReaction.ReactionMotionsAddress + (uint)i * 4, 4))).ToArray();
        var heavier = Mem(BattleHitReaction.HeavierReactionAddress, 16).Select(b => (sbyte)b).ToArray();
        return new BattleHitReaction(h, stun, motions, heavier);
    }

    [Fact]
    public void TakingAHitRequestsTheDamageState()
    {
        var h = new Hooks();
        var rx = Reaction(h);
        var c = Fighter();
        c.StateId = 1;                                                        // walking: 0x02171488[1] = 8
        c.Col.Flags40 |= 0x10 | 0x20;
        c.Col.Damage = 0x280;
        c.Col.Gauge = 0x200;
        c.Col.Stun = 3;
        c.Col.Reaction = 1;
        Assert.True(rx.Update(c, false));
        Assert.Equal(0x280, h.DamageTaken);
        Assert.Equal(-0x200, h.GaugeDelta);
        Assert.Equal((8, BattleFighterState.Damage), ((int)h.Requests[0].Id, h.Requests[0].State));
        Assert.Equal((sbyte)(3 + 0x14 + 8), c.StunTimer);
        Assert.Equal((short)0x18, c.DownTimer);                               // clamp(0x17, 0x18, 0xB4)
        Assert.Equal((short)(0x280 >> 4), c.DamageGauge);
        Assert.True(h.FacingRight);                                          // knockback 0 → +0x40 bit 0x20

        // guard status 0x23 halves; HP gone → KO (state 0x18)
        var h2 = new Hooks { Alive = false };
        var c2 = Fighter();
        c2.Status88 = 0x23;
        c2.Col.Flags40 |= 0x10;
        c2.Col.Damage = 0x280;
        Reaction(h2).Update(c2, false);
        Assert.Equal(0x140, h2.DamageTaken);
        Assert.Equal(BattleFighterState.Ko, h2.Requests[0].State);
    }

    /// <summary>+0x40 bit 0x40 (attack record +0x18 bit 0x400): the victim's next koma comes in first and takes the damage (0x0215A978).</summary>
    [Fact]
    public void AHitCanSendTheNextKomaIn()
    {
        var h = new Hooks();
        var c = Fighter();
        c.Col.Flags40 |= 0x10;
        c.Col.Damage = 0x100;
        Reaction(h).Update(c, false);
        Assert.Empty(h.Deck);
        c.Col.Flags40 |= 0x10 | 0x40;
        Reaction(h).Update(c, false);
        Assert.Equal(["next after 256"], h.Deck);
        Assert.Equal(0x200, h.DamageTaken);
    }

    /// <summary>0x02159F84: attacks 9 and 10 set +0x1E6 to 1, so that the character lands with motion 7.</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(9, true)]
    [InlineData(10, true)]
    public void AnAirAttackSetsTheLandingMotion(int attack, bool lands)
    {
        var h = new Hooks { First = true };
        var c = Fighter();
        c.Attack = (sbyte)attack;
        new BattleAttack(AttackTable, h).Run(c);
        Assert.Equal(lands, h.Log.Contains("land 1"));
    }

    [Fact]
    public void InvincibilityCountsDownAndBlocksHits()
    {
        var h = new Hooks();
        var rx = Reaction(h);
        var c = Fighter();
        c.Invincible = 2;
        c.Col.Flags40 |= 0x10;
        Assert.False(rx.Update(c, false));
        Assert.Equal((short)1, c.Invincible);
        Assert.False(rx.Update(c, true));                                     // hit-stop frames don't count
        Assert.Equal((short)1, c.Invincible);
        rx.Update(c, false);
        Assert.Equal(0u, c.Col.Flags40 & 0x10000000);
        Assert.Empty(h.Requests);
    }

    [Fact]
    public void DamageStateKnockbackAndRecovery()
    {
        var h = new Hooks { First = true };
        var rx = Reaction(h);
        var c = Fighter();
        c.Reaction = 1;
        c.StunTimer = 2;
        c.Col.KnockX = 0x200;
        c.Col.KnockY = 0x100;
        rx.RunDamage(c);                                                       // first frame: velocity + 0x0215B6A0
        Assert.Equal((short)0x200, c.KnockVx);
        Assert.Equal((short)(0x100 * 0x48 / 100), c.KnockVy);
        Assert.Equal((short)0x200, c.Move.Ax);
        Assert.Equal(BitConverter.ToUInt32(Mem(0x021713E8 + 8, 4)), h.Motions[0]);   // reaction 1's motion
        rx.RunDamage(c);                                                       // stun 2 → 1 → 0 → −1
        rx.RunDamage(c);
        Assert.Empty(h.Requests);
        rx.RunDamage(c);
        Assert.Single(h.Requests);                                             // over → stand
    }

    /// <summary>0x0215AF34: element SE 0x021713D8[+0x11E] on the first frame, then the pre-handler 0x02172190[+0x11E]
    /// every frame: element 1 (0x0215B248) clears the colour for 5 frames, then effect 0x23000C + colour 0x11 on the
    /// sixth; element 3 (0x0215B300) effect 0x230006 + colour 0x20 on every tenth.</summary>
    [Theory]
    [InlineData(1, 6, "clear,clear,clear,clear,clear,fx 23000C,col 11")]
    [InlineData(2, 10, "fx 230004")]
    [InlineData(3, 10, "fx 230006,col 20")]
    public void ElementPreHandlersRunEachDamageFrame(int element, int frames, string expected)
    {
        var h = new Hooks { First = true };
        var rx = Reaction(h);
        rx.ElementSe = Mem(BattleHitReaction.ElementSeAddress, 4);
        var c = Fighter();
        c.Reaction = 1;
        c.StunTimer = 0x40;
        c.Element11E = (byte)element;
        for (int i = 0; i < frames; i++) rx.RunDamage(c);
        Assert.Equal((0x7A, (int)rx.ElementSe[element]), h.Se[0]);
        Assert.Equal(expected, string.Join(",", h.Log));
        Assert.Equal(0, c.Phase1E9);
    }
}
