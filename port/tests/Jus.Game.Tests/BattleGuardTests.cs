using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>Guard (FUN_0215E9A0 / state 3 0x0215EAEC, FUN_020808C0, FUN_02081B20, FUN_02081D68), the contact dispatch
/// FUN_0207FBD0, the clash passes and the hit-stop world freeze / command note 8.</summary>
public sealed class BattleGuardTests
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

    private sealed class FixedRandom(params uint[] values) : IBattleRandom
    {
        private int _i;
        public uint Next() => values[_i++ % values.Length];
    }

    private sealed class Events : IBattleHitEvents
    {
        public List<(int, int)> Se { get; } = [];
        public List<uint> Effects { get; } = [];
        public void PlaySe(int arc, int n) => Se.Add((arc, n));
        public void SpawnEffect(uint id, int x, int y) => Effects.Add(id);
        public void HitReport(BattleHitObject attacker, int arg0, int arg1, int x, int y, bool facingLeft, byte e10, byte e11, int kind) { }
    }

    /// <summary>Attacker (player 0) at x 80 facing right; victim (player 1) at x 100 with a hurt box and a guard box.</summary>
    private static (BattleHitBox Hurt, BattleHitBox GuardBox, BattleHitBox Attack) Scene(sbyte damage = 10, sbyte knockX = 4, byte lag = 5)
    {
        var victim = new BattleHitObject { PixelX = 100, PixelY = 100, Flags34 = 2 };
        var attacker = new BattleHitObject { PixelX = 80, PixelY = 100, Flags34 = 1 };
        victim.Move.X = 100 << 8;
        attacker.Move.X = 80 << 8;
        var hurt = new BattleHitBox { Owner = victim, Flags14 = BattleHitBox.HurtBox | 2, Box = new BattleBox(0, -16, 8, 16) };
        var guard = new BattleHitBox
        {
            Owner = victim, Flags14 = 0x40000000 | 2, Box = new BattleBox(-4, -16, 10, 16),
            Data = new BattleAttackData(7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
        };
        var data = new BattleAttackData(6, 1, 1, 0, damage, 2, 3, 0, knockX, 0, -1, -1, 0, 0) { GuardLag = lag };
        var attack = new BattleHitBox { Owner = attacker, Flags14 = 0x10000000 | 1, Data = data, Box = new BattleBox(16, -16, 8, 8) };
        return (hurt, guard, attack);
    }

    /// <summary>Test scaffolding for the untranslated contact lists: every ordered pair of overlapping boxes of two
    /// objects, pair flags 0, then FUN_0207FBD0.</summary>
    private static BattleHitResolver.Lists Collide(BattleHitBox[] boxes)
    {
        static bool Overlap(BattleHitBox p, BattleHitBox q) =>
            Math.Abs(p.Owner.PixelX + p.Box.X - q.Owner.PixelX - q.Box.X) < p.Box.HalfWidth + q.Box.HalfWidth
            && Math.Abs(p.Owner.PixelY + p.Box.Y - q.Owner.PixelY - q.Box.Y) < p.Box.HalfHeight + q.Box.HalfHeight;
        var pairs = new List<BattleHitPair>();
        foreach (var a in boxes)
            foreach (var b in boxes)
                if (!ReferenceEquals(a.Owner, b.Owner) && Overlap(a, b)) pairs.Add(new BattleHitPair(a, b));
        return BattleHitResolver.Dispatch(pairs);
    }

    private static BattleHitResolver Resolver(Events? e = null) =>
        new(BattleHitTables.FromArm9(Mem), new FixedRandom(0), e);

    [Fact]
    public void AnAttackOnAGuardBoxIsBlockedNotDamaging()
    {
        var (hurt, guard, attack) = Scene();
        var lists = Collide([hurt, guard, attack]);
        Assert.Empty(lists.Damage);                                            // masked by the guard box (first loop)
        Assert.Single(lists.Guarded);
        Assert.Same(guard, lists.Guarded[0].A);
        Assert.Equal(2, attack.Mask20 & 0xFF);
        var e = new Events();
        Resolver(e).ResolveAll(lists);
        var vic = hurt.Owner;
        Assert.Equal(0x1000u, vic.Flags40 & 0x1010);                           // blocked, not hit
        Assert.Equal(5, vic.GuardLag170);
        Assert.Equal(10 * 0x100 >> 2, vic.GuardDamage13C);
        Assert.Equal(4 * 0x40, vic.KnockX);                                    // pushed away from the attacker
        Assert.Equal(0x200000u, vic.Flags44 & 0x300000);
        Assert.Equal(0x100000u, attack.Owner.Flags40 & 0x100000);
        Assert.Contains((0x7A, 0x2B), e.Se);
        Assert.Contains(0x21000Cu, e.Effects);
    }

    [Fact]
    public void ACrushedGuardBreaksAndTheHitLands()
    {
        var (hurt, guard, attack) = Scene();
        hurt.Owner.Flags40 |= 0x4000;                                           // +0x102 reached +0x104 this frame
        var lists = Collide([hurt, guard, attack]);
        Assert.Single(lists.GuardBreak);
        Assert.Single(lists.Damage);
        Assert.Empty(lists.Guarded);
        Resolver().ResolveAll(lists);
        var vic = hurt.Owner;
        Assert.Equal(0x10010u, vic.Flags40 & 0x10010);
        Assert.Equal(3 + 0x3C, vic.Stun);                                      // Apply: crushed → +0x3C stun
        vic.EndFrame();
        Assert.Equal(0u, vic.Flags40 & 0xC000);
    }

    [Fact]
    public void AGuardBreakingAttackIgnoresTheGuard()
    {
        var (hurt, guard, attack) = Scene();
        attack.Flags14 |= 0x4000000;
        var lists = Collide([hurt, guard, attack]);
        Assert.Single(lists.GuardBreak);
        Assert.Single(lists.Damage);
    }

    [Fact]
    public void AParryHitsTheAttackerBack()
    {
        var (hurt, guard, attack) = Scene();
        hurt.Owner.Flags40 |= 0x8000;                                           // parry window (guard state, X 1–9 frames)
        var lists = Collide([hurt, guard, attack]);
        Resolver().ResolveGuarded(lists.Guarded);
        var att = attack.Owner;
        Assert.Equal(0x2020u, att.Flags40 & 0x2020);
        Assert.Equal(-(2000 + 4 * 0x40), att.KnockX);
        Assert.Equal(0, hurt.Owner.KnockX);
    }

    [Fact]
    public void AttacksOfTheSameCategoryClash()
    {
        var (hurt, _, attack) = Scene();
        var other = new BattleHitBox { Owner = hurt.Owner, Flags14 = 0x10000000 | 2, Data = attack.Data, Box = new BattleBox(0, -16, 8, 8) };
        var lists = Collide([attack, other]);
        Assert.Equal(2, lists.Trade.Count);                                     // one per object's contact list
        var e = new Events();
        Resolver(e).ResolveClashes(lists);
        Assert.Single(e.Effects);                                               // FUN_02082330 drops the reversed pair
        Assert.Equal(0x21000Eu, e.Effects[0]);
        Assert.Equal([(0x7A, 0x2A)], e.Se);
    }

    [Fact]
    public void PlainHitsStillGoToTheDamageList()
    {
        var (hurt, _, attack) = Scene();
        var lists = Collide([hurt, attack]);
        Assert.Single(lists.Damage);
        Assert.Same(hurt, lists.Damage[0].A);
    }

    [Fact]
    public void AutoGuardBlocksWithTheBodyBox()
    {
        var (hurt, _, attack) = Scene();
        hurt.Owner.Flags44 |= 4;                                                // armed by FUN_0215E9A0 (ability 0x10)
        var lists = Collide([hurt, attack]);
        Assert.Empty(lists.Damage);
        Assert.Single(lists.Guarded);
    }

    // ---- the guard state -----------------------------------------------------------------------

    private static readonly Lazy<(short[] Walk, short[] Jump)> Speeds = new(() =>
    {
        short[] T(uint a) { var b = Mem(a, 16); return [.. Enumerable.Range(0, 8).Select(i => BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(i * 2)))]; }
        return (T(0x02171108), T(0x02171118));
    });

    private sealed class Body : IBattleCharaBody
    {
        public BattleMoveObject Move { get; } = new() { X = 100 << 8, Y = 300 << 8 };
        public uint Contact { get; set; } = 2;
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

    private sealed class Hooks : IBattleCharaHooks, IBattleGuardHooks
    {
        public BattleGuard? Guard;
        public int Gauge;
        public bool CanAfford = true;
        public List<(int, int)> Se { get; } = [];
        public bool TryAttack(BattleCharacter c, int kind) => false;
        public bool TryDropThrough(BattleCharacter c) => false;
        public bool TryGuard(BattleCharacter c) => Guard!.TryStart();
        public bool TryGrip(BattleCharacter c) => false;
        public bool TryWall(BattleCharacter c) => false;
        public void AbilityEvent(BattleCharacter c, int n) { }
        public void Effect(BattleCharacter c, int id, int flag) { }
        public void BeforeStates(BattleCharacter c) { }
        public void SetEntryLock(BattleCharacter c, bool locked) { }
        public void LandingMotion3(BattleCharacter c) => c.SetMotion(0);
        public void DeckGauge(int delta) => Gauge += delta;
        public bool DeckCanAfford(int delta) => CanAfford;
        public void Effect(BattleCharacter c, uint id) { }
        public void PlaySe(int arc, int n) => Se.Add((arc, n));
        public void Flash(BattleCharacter c, int code) { }
    }

    private static (BattleCharacter C, BattleGuard G, BattleHitObject Col, Body B, Hooks H) Fighter()
    {
        var body = new Body();
        var hooks = new Hooks();
        var prm = new BattleCharaParams(BattleChrBTable.Load(RomAssetsForTests.Instance), BattleAbilityTable.Load(RomAssetsForTests.Instance),
            0, 3, Speeds.Value.Walk, Speeds.Value.Jump);
        var c = new BattleCharacter(body, prm, new BattleInputController(connected: true), hooks) { Active = true };
        var col = new BattleHitObject { Move = body.Move };
        var g = new BattleGuard(c, col, hooks);
        hooks.Guard = g;
        c.AbilityBits = 0;                                                     // plain guard (no ability bits)
        return (c, g, col, body, hooks);
    }

    private static InputState Pad(PadButtons held) => InputState.Next(default, held, false, 0, 0);

    [Fact]
    public void DownStartsTheGuardWhichHoldsItsLagThenEndsOnRelease()
    {
        var (c, g, col, body, _) = Fighter();
        c.Update(Pad(PadButtons.Down));                                        // stand → TryGuard → state 3 requested
        c.Update(Pad(PadButtons.Down));                                        // first frame of state 3
        Assert.Equal(BattleGuard.StateGuard, c.Slot.Id);
        Assert.Equal(3, body.Motion);
        Assert.Equal(0x4000000u, col.Flags78 & 0x4000000);
        Assert.Equal(0x41, g.Max);
        for (int i = 0; i < 5; i++) c.Update(Pad(PadButtons.None));            // lag 6 keeps the guard without input
        Assert.Equal(BattleGuard.StateGuard, c.Slot.Id);
        c.Update(Pad(PadButtons.None));
        c.Update(Pad(PadButtons.None));
        Assert.NotEqual(BattleGuard.StateGuard, c.Slot.Id);                    // released → FUN_0215D2E4
        Assert.Equal(0u, col.Flags78 & 0x4000000);                             // exit 0x0215EED8
    }

    [Fact]
    public void BlockedDamageFillsTheGaugeUntilTheGuardIsCrushed()
    {
        var (c, g, col, _, _) = Fighter();
        c.Update(Pad(PadButtons.Down));
        c.Update(Pad(PadButtons.Down));
        for (int i = 0; i < 8; i++) c.Update(Pad(PadButtons.Down));
        col.Flags40 |= 0x1000;                                                  // a block this frame (FUN_02081B20)
        col.GuardDamage13C = 0x40 * 0x41;
        col.GuardLag170 = 4;
        col.KnockX = 0x100;
        c.Update(Pad(PadButtons.Down));
        Assert.Equal(0x41, c.Counter102);
        Assert.Equal(0x4000u, col.Flags40 & 0x4000);                            // crushed for this frame's pass
        Assert.Equal(3, g.Lag);                                                 // +4, then one frame of lag spent
        Assert.Equal(0x100, col.Move.Ax);
    }

    [Fact]
    public void XInTheGuardOpensTheParryWindow()
    {
        var (c, _, col, _, _) = Fighter();
        c.Update(Pad(PadButtons.Down));
        c.Update(Pad(PadButtons.Down));
        for (int i = 0; i < 6; i++) c.Update(Pad(PadButtons.Down));            // lag over
        c.Update(Pad(PadButtons.Down | PadButtons.X));
        Assert.Equal(0x8000u, col.Flags40 & 0x8000);
        int frames = 1;
        while (true)
        {
            col.EndFrame();
            c.Update(Pad(PadButtons.Down));
            if ((col.Flags40 & 0x8000) == 0) break;
            frames++;
        }
        Assert.Equal(9, frames);
    }

    [Fact]
    public void AutoGuardArmsWhenTheGaugeCoversIt()
    {
        var (c, g, col, _, h) = Fighter();
        c.AbilityBits = 0x10;
        c.Update(Pad(PadButtons.None));
        Assert.Equal(4u, col.Flags44 & 4);
        col.EndFrame();
        col.Flags40 |= 0x1000;                                                  // the armed auto-guard blocked a hit
        c.Update(Pad(PadButtons.None));
        c.Update(Pad(PadButtons.None));
        Assert.Equal(BattleGuard.StateGuard, c.Slot.Id);
        Assert.Equal(-0x3200, h.Gauge);
        Assert.Contains((0x7A, 0x55), h.Se);
        _ = g;
    }

    // ---- hit-stop ------------------------------------------------------------------------------

    [Fact]
    public void HitStopFreezesEveryoneButTheMovers()
    {
        var a = new BattleMoveObject { Vx = 0x100, MaxSpeed = 0x20, FrictionX = 0x20 };
        var b = new BattleMoveObject { Vx = 0x100 };
        var shot = new BattleMoveObject { Vx = 0x100 };
        var stop = new BattleHitStop();
        stop.Enter(1, [a, b, shot], [a, b]);
        Assert.True(stop.Active);
        Assert.False(stop.Frozen(0));
        Assert.True(stop.Frozen(1));
        Assert.Equal(0x0FFDF901, stop.WorldTaskMask);
        foreach (var m in new[] { a, b, shot }) m.Step(0x29);
        Assert.Equal(0x100 - (0x20 * 0x100 >> 8), a.Vx);                       // the mover moved
        Assert.Equal((0, 0), (b.X, shot.X));
        stop.Leave([a, b, shot]);
        Assert.False(stop.Frozen(1));
        Assert.Equal(0u, b.Flags & 0x200);
    }

    [Fact]
    public void HitStopRunsOnlyTheGroupsInTheWorldMask()
    {
        var stop = new BattleHitStop();
        Assert.True(stop.Runs(0x20000));                                        // no stop: mask −1
        var a = new BattleMoveObject();
        stop.Enter(2, [a], [null, a]);                                          // player 1 keeps moving
        Assert.True(stop.Runs(0x1000 << 0) && stop.Runs(0x1000 << 3));          // chara tasks and their note tracks
        Assert.True(stop.Runs(1u << 1));                                        // the mover's motion node / pursuer
        Assert.False(stop.Runs(1u << 0));                                       // a frozen player's motion node
        Assert.False(stop.Runs(0x10u << 1));                                    // supports (motion + note track)
        Assert.False(stop.Runs(0x20000) || stop.Runs(0x400));                   // item / gimmick tasks, gimmick nodes
        Assert.True(stop.Runs(0x100) && stop.Runs(0x800) && stop.Runs(0x100000)); // effects, HUD
        stop.Leave([a]);
        Assert.True(stop.Runs(0x10u << 1));
    }

    [Fact]
    public void CommandNotesSetTheirFields()
    {
        var c = new BattleFighterCombat { Col = new BattleHitObject() };
        byte[] Note(short cmd, short arg) { var d = new byte[0x10]; d[1] = 3; BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(2), cmd); BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(4), arg); return d; }
        Assert.True(BattleNoteCommands.Run(new BattleNote(0, 0, Note(7, 30)), c, 0, null));
        Assert.Equal(30, c.Invincible);
        Assert.True(BattleNoteCommands.Run(new BattleNote(0, 0, Note(1, 0)), c, 0, null));
        Assert.True(BattleNoteCommands.Run(new BattleNote(0, 0, Note(0x15, 0)), c, 0, null));
        Assert.True(c.GroundCancel && c.AirCancel);
        Assert.True(BattleNoteCommands.TryRead(new BattleNote(0, 0, Note(8, 12)), out int cmd, out int frames));
        Assert.Equal((8, 12), (cmd, frames));
        Assert.False(BattleNoteCommands.Run(new BattleNote(0, 0, Note(2, 0)), c, 0, null));
    }

    /// <summary>The ROM data: some battle motions carry command note 8 (hit-stop), and guard motions (base + 3) turn on a
    /// guard box (+0x14 bit 0x40000000).</summary>
    [Fact]
    public void RomMotionsHaveHitStopNotesAndGuardBoxes()
    {
        var tables = JusTables.TryLoad(RomAssetsForTests.Instance)!;
        var res = new ResourceManager(RomAssetsForTests.Instance);
        var chr = res.Mount("chr/ChrArc.aar");
        res.Mount("chr/ChrBin.aar");
        int hitStops = 0, guardSets = 0, sets = 0;
        var frameValues = new SortedSet<int>();
        var hist = new SortedDictionary<int, int>();
        foreach (var e in chr.Entries.Where(x => x.Name.EndsWith(".aar") && !x.Name.EndsWith("c.aar")))
        {
            var arc = res.Mount(e.Name);
            var a = arc.Entries.FirstOrDefault(x => x.Kind == (byte)'A');
            if (a is null) continue;
            var set = new AlmtMotionSet(arc.Read(a));
            if (set.PropertyIndex("NoteTrack") < 0) continue;
            sets++;
            foreach (var m in set.Motions)
                foreach (var n in BattleNoteTrack.Read(set, m.Id))
                    if (BattleNoteCommands.TryRead(n, out int cmd, out int f)) { hist[cmd] = hist.GetValueOrDefault(cmd) + 1; if (cmd == BattleNoteCommands.HitStop) { hitStops++; frameValues.Add(f); } }
            byte[]? colBin = null;
            try { colBin = res.Read("chr/col/" + Path.GetFileNameWithoutExtension(e.Name) + ".bin"); } catch (FileNotFoundException) { }
            var works = new BattleColWorks(tables, colBin);
            int baseId = set.Motions[0].Id & ~0xFF;
            var guard = set.Motions.FirstOrDefault(m => m.Id == baseId + 3);
            if (guard is null) continue;
            var owner = new BattleHitObject();
            for (int f = 0; f < Math.Max(1, (int)guard.Length); f++)
                if (works.Boxes(set, guard.Id, f, false, owner, 1, 0, 0, out _).Any(b => (b.Flags14 & 0x40000000) != 0)) { guardSets++; break; }
        }
        Assert.True(sets > 0);
        Assert.True(hitStops > 0, $"no command-8 note in {sets} sets: " + string.Join(",", hist.Select(kv => $"{kv.Key}:{kv.Value}")));
        Assert.All(frameValues, f => Assert.True(f > 0));
        Assert.True(guardSets > 0, "no guard box in any guard motion");
    }
}
