using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>0x02153CE8 (<see cref="BattleHitReport"/>), and what else the battle work feeds: the HUD counters (FUN_0215465C /
/// FUN_02154788), the armed icon (chara +0x11D bit 1), the sleeping training CPU (0x0214D904) and the pause menu's key repeat
/// (FUN_0214F038). The expected calls are those melonDS shows for the original (2026-12-30).</summary>
public sealed class BattleHitReportTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);
    private static readonly Lazy<byte[]> Arm9 = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary);

    private static (BattleHitReport Report, BattleEffects Fx, List<(int, int)> Se) New()
    {
        var se = new List<(int, int)>();
        var fx = new BattleEffects(new ResourceManager(RomAssetsForTests.Instance), Tables.Value);
        return (new BattleHitReport(Tables.Value, fx, (a, n) => se.Add((a, n))), fx, se);
    }

    [Fact]
    public void ALightHitShowsItsBurstAndMark()
    {
        var (r, fx, se) = New();
        r.Run(null, 0, 0x1D, 0x25E, 0x277, false, 2, 0, 0);                    // the first punch, f1111 of the trace
        Assert.Equal([(0x7A, 0xE)], se);
        Assert.Equal([(0x210000u, (0x25E, 0x277)), (0x24001Du, (0x25E, 0x257))], fx.Active.Select(e => (e.Id, e.World)));
        Assert.Equal((0x7FFF, null), (fx.Active[0].Colour, fx.Active[0].Scale));
        Assert.Equal((0x001F, 0xCCC), (fx.Active[1].Colour, fx.Active[1].Scale));  // red, 0.8
    }

    // Training in melonDS, 0x240000 | mark. Sample the boundary between red and its
    // dark outline. ITCM 0x01FF82F0 places these upright parts with MTX_SCALE = 0xCCC << 8.
    [Theory]
    [InlineData(0x1D, 142, 43, 140, 33)]  // X, capture 68
    [InlineData(0x02, 143, 63, 135, 49)]  // Down+B, capture 27
    public void ScaledHitMarksSampleFromTheProjectedLeftEdge(int mark, int x, int y, int sampleX, int sampleY)
    {
        var (report, effects, _) = New();
        report.Run(null, -1, mark, x, y + 0x20, false, 2, 0, 0);
        var screen = new FakeScreen();
        effects.Draw(screen, (wx, wy) => (wx, wy));
        int at = sampleY * IScreen.Width + sampleX;
        Assert.Equal(0xFFFF0000u, screen.Pixels[at]);
        Assert.Equal(0xFF420000u, screen.Pixels[at + 1]);
    }

    [Fact]
    public void TheLastPunchIsAHeavyHit()
    {
        var (r, fx, se) = New();
        r.Run(null, 1, 0, 0x26E, 0x289, true, 3, 0, 0);                        // f1123
        Assert.Equal([(0x7A, 0xF)], se);
        Assert.Equal([0x210001u, 0x240000u], fx.Active.Select(e => e.Id));
        Assert.True(fx.Active[0].Flipped);
        Assert.False(fx.Active[1].Flipped);                                     // only the burst takes the attacker's flip
        Assert.Null(fx.Active[1].Scale);                                        // 1.0 is not set
    }

    [Fact]
    public void KindOneTakesTheSecondBurstAndMinusOneNothing()
    {
        var (r, fx, se) = New();
        r.Run(null, 0, -1, 0, 0, false, 0, 0, 1);
        r.Run(null, 0, -1, 0, 0, false, 0, 0, 2);
        Assert.Equal([0x210013u, 0x210000u], fx.Active.Select(e => e.Id));
        r.Run(null, -1, -1, 0, 0, false, 0, 0, 0);
        Assert.Equal(2, fx.Active.Count);
        Assert.Equal(2, se.Count);
    }

    [Fact]
    public void FromFortyOnTheAttackersOwnRecordIsUsed()
    {
        var (r, fx, se) = New();
        // {effect, slot, sound}: slot 1 = 0x7A, slot 2 = the koma's archive, slot 0 = none
        var works = new BattleColWorks(Tables.Value, null)
        {
            EffectRecords = [0x0C, 0, 0x21, 0, 1, 0, 9, 0, 0x0D, 0, 0x21, 0, 2, 0, 5, 0, 0x0E, 0, 0x21, 0, 0, 0, 7, 0],
        };
        works.SoundArchives[2] = 0x33;
        r.Run(works, 0x40, 0x41, 10, 20, true, 0, 0, 0);
        r.Run(works, 0x42, 0x43, 10, 20, true, 0, 0, 0);                       // no sound for slot 0; record 3 does not exist
        Assert.Equal([(0x7A, 9), (0x33, 5)], se);
        Assert.Equal([(0x21000Cu, true), (0x21000Du, false), (0x21000Eu, true)], fx.Active.Select(e => (e.Id, e.Flipped)));
    }

    /// <summary>Every attack record of the game stays inside the tables, so the original never reads past them.</summary>
    [Fact]
    public void TheGamesAttackRecordsStayInsideTheTables()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("chr/ChrBin.aar");
        var a = new AlarArchive(Dscp.Unpack(RomAssetsForTests.Instance.Read("chr/ChrBin.aar")));
        int attacks = 0, own = 0;
        foreach (var e in a.Entries.Where(e => e.Name.Contains("chr/col/")))
        {
            var b = a.Read(e);
            byte[] effects = [];
            try { effects = res.Read(e.Name.Replace("chr/col/", "chr/effect/")); } catch (FileNotFoundException) { }
            for (int i = 0; i + 0x14 <= b.Length; i += 0x14)
            {
                var d = BattleAttackData.Parse(b.AsSpan(i, 0x14));
                if (d.Category == 0) continue;
                attacks++;
                string at = $"{e.Name} record {i / 0x14}";
                Assert.True(d.Element is >= -1 and < BattleHitReport.Kinds or >= 0x40, $"{at}: effect {d.Element}");
                Assert.True(d.EffectArg >= -1, $"{at}: mark {d.EffectArg}");
                Assert.True(d.Extra10 < 4 && d.Extra11 < 8, $"{at}: scale {d.Extra10}, colour {d.Extra11}");
                foreach (int n in new int[] { d.Element, d.EffectArg })
                    if (n >= 0x40) { own++; Assert.True((n - 0x40) * 8 + 8 <= effects.Length, $"{at}: own record {n - 0x40} of {effects.Length / 8}"); }
            }
        }
        Assert.True(attacks > 1000 && own > 0, $"{attacks} attacks, {own} own records");
    }

    // ---- the battle ----

    private readonly FakePlatform _p = new();
    private InputState _prev;

    private void Step(BattleScene s, PadButtons held = 0, int frames = 1)
    {
        for (int n = 0; n < frames; n++)
        {
            _prev = InputState.Next(_prev, held, false, 0, 0);
            _p.Input = _prev;
            s.Update();
        }
    }

    /// <summary>Kind 4 = training (rule 8), 0 = a mission with the selector's rule; player 1 is a CPU.</summary>
    private BattleScene Battle(int kind, int selector = 0)
    {
        var game = new JusGame(_p, new TestExternals());
        var raw = game.Globals.Battle.Raw;
        raw[0] = 2;
        raw[0x32] = 2;                                                          // bit per CPU player
        raw[0x33] = 1;
        BitConverter.TryWriteBytes(raw.AsSpan(0x10), selector);
        BitConverter.TryWriteBytes(raw.AsSpan(0x1C), 0x10000);
        byte[]?[] decks = [BattleTests.CpuDeckStatic("deck/jadv/010.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin")];
        var s = new BattleScene(game, new BattleSetup(kind, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(Arm9.Value));
        for (int n = 0; n < 2000 && s.Flow!.Current != BattleFlow.State.Main; n++) Step(s);
        Assert.Equal(BattleFlow.State.Main, s.Flow!.Current);
        return s;
    }

    private static T Private<T>(object o, string name) =>
        (T)o.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(o)!;

    private static int Distance(BattleScene s) => Math.Abs(s.Fighters[1]!.Move.X - s.Fighters[0]!.Move.X) >> 8;

    /// <summary>Walks player 0 up to player 1 and punches until something lands; false when nothing does.</summary>
    private bool LandAHit(BattleScene s, Func<bool> landed)
    {
        for (int tries = 0; tries < 12; tries++)
        {
            for (int n = 0; n < 200 && Distance(s) > 40; n++)
                Step(s, s.Fighters[1]!.Move.X > s.Fighters[0]!.Move.X ? PadButtons.Right : PadButtons.Left);
            Step(s, frames: 6);
            Step(s, PadButtons.Y, 2);
            for (int n = 0; n < 30; n++) { Step(s); if (landed()) return true; }
        }
        return false;
    }

    [Fact]
    public void TheTrainingCpuStandsStillUntilTheMenuWakesIt()
    {
        var s = Battle(4);
        Step(s, frames: 30);
        var m = s.Fighters[1]!.Move;
        var at = (m.X, m.Y);
        for (int n = 0; n < 120; n++) { Step(s); Assert.Equal(at, (m.X, m.Y)); }

        var other = Battle(0);                                                  // the same fighters outside training
        Step(other, frames: 30);
        var o = other.Fighters[1]!.Move;
        var from = (o.X, o.Y);
        bool moved = false;
        for (int n = 0; n < 300 && !moved; n++) { Step(other); moved = (o.X, o.Y) != from; }
        Assert.True(moved);
    }

    [Fact]
    public void ALandedHitIsHeardSeenAndCounted()
    {
        var s = Battle(4);
        var window = Private<BattleHudWindow>(s, "_window");
        Assert.Equal((0, 0, 0, 0), (window.Work0B8, window.Work0BC, window.Work0C4, window.Work0C5));
        int before = _p.SoundLog.Effects.Count(e => e.Id == 0x7A && e.Arg is 0xE or 0xF or 0x10 or 0x11);
        bool mark = false;
        Assert.True(LandAHit(s, () =>
        {
            mark |= s.Effects.Active.Any(e => e.Id >> 16 == 0x24);
            return window.Work0C5 != 0;
        }), "no hit landed");
        Assert.True(mark, "no hit mark (0x24xxxx) was shown");
        Assert.True(_p.SoundLog.Effects.Count(e => e.Id == 0x7A && e.Arg is 0xE or 0xF or 0x10 or 0x11) > before, "no hit sound");
        var r = s.Flow!.Rules;
        Assert.Equal((r.TrainingDamageMax, r.TrainingComboMax), (window.Work0BC, window.Work0C5));
        Assert.True(window.Work0BC > 0);
    }

    [Fact]
    public void TheWindowReadsTheMissionScoreAndTheArmedFlag()
    {
        var s = Battle(0, 0xC);                                                 // selector 0xC → rule 0x15
        var window = Private<BattleHudWindow>(s, "_window");
        var r = s.Flow!.Rules;
        Assert.Equal(2, window.Kind);
        (r.Score[0], r.Score[1]) = (3, 5);
        Step(s);
        Assert.Equal((3, 5), (window.Work01C, window.Work020));

        var combat = s.Fighters[0]!.Link!.Combat;
        Assert.False(window.StatusSprite.Visible);
        combat.Flags11D |= 2;
        Step(s);
        Assert.True(window.StatusSprite.Visible);
        combat.Flags11D &= 0xFD;
        Step(s);
        Assert.False(window.StatusSprite.Visible);
    }

    [Fact]
    public void TheHeldPadMovesThePauseCursorAgainAndAgain()
    {
        var s = Battle(4);
        Step(s, PadButtons.Start, 2);
        Step(s, frames: 28);
        Assert.Equal(BattlePause.State.Menu, s.Flow!.Pause.Current);
        int before = _p.SoundLog.Effects.Count(e => e == (0x78, 3));
        Step(s, PadButtons.Down, 40);
        Assert.Equal(before + 8, _p.SoundLog.Effects.Count(e => e == (0x78, 3)));   // the trigger, then frames 16, 19, 23 … 39: melonDS counts 8 too
    }
}
