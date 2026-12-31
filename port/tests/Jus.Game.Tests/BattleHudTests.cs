using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

public sealed class BattleHudTests
{
    private static readonly Lazy<NdsRom> Rom = new(() => NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")));
    private static IAssetSource Assets => RomAssetsForTests.Instance;

    /// <summary>The overlay-6 tables, read from the ROM at test time (what the JusTables export would write).</summary>
    private static int[] Ov06(uint address, int n)
    {
        var info = Rom.Value.Arm9Overlays[6];
        return [.. Rom.Value.ReadOverlay(info).AsSpan((int)(address - info.RamAddress), n).ToArray().Select(b => (int)b)];
    }

    private static readonly Lazy<BattleHudTables> Tables = new(() =>
        new BattleHudTables(Ov06(0x02171070, 40), Ov06(0x0217163C, 0x58), Ov06(0x02171040, 12)));

    private static byte[] CpuDeck(string path)
    {
        var a = new AlarArchive(Dscp.Unpack(Assets.Read("deck/Deck.aar")));
        return a.Read(a.Find(path)!);
    }

    /// <summary>A CPU deck with at least two battle koma and a koma of another kind.</summary>
    private static BattleDeck MixedDeck()
    {
        var a = new AlarArchive(Dscp.Unpack(Assets.Read("deck/Deck.aar")));
        foreach (var e in a.Entries.Where(e => e.Name.EndsWith(".bin")))
        {
            var d = BattleDeck.Load(Assets, a.Read(e));
            if (d.BattleKoma.Count() >= 2 && d.Nodes.Any(n => n.Kind == 1) && d.Nodes.Any(n => n.Kind == 2)) return d;
        }
        throw new InvalidOperationException("no mixed deck");
    }

    private sealed class Hook : IBattleDeckHook
    {
        public List<(int Code, int Index, int A, int B)> Calls { get; } = [];
        public int RefuseSwitch;
        public int Request(BattleDeck deck, int code, BattleDeckKoma? koma, int a, int b)
        {
            Calls.Add((code, koma?.Index ?? -1, a, b));
            return code == 2 ? RefuseSwitch : 0;
        }
    }

    private static void Tap(BattleDeck d, BattleDeckKoma k)
    {
        d.ApplyInput(true, k.FirstColumn * 48 + 8 + 10, k.FirstRow * 48 + 10);
        d.Step();
    }

    private static void Release(BattleDeck d)
    {
        d.ApplyInput(false, 0, 0);
        d.Step();
    }

    [Fact]
    public void TablesMatchTheOverlay()
    {
        var t = Tables.Value;
        Assert.Equal(5, t.WindowSprites.Count);
        Assert.Equal(0x5F001A, t.WindowSprites[0].Motion);
        Assert.Equal(11, t.MarkerEdges.Count);
        Assert.Equal(6, t.DeckPalette.Count);
        // the digit limits are computed: compare with 0x02171F04
        var lim = Ov06(0x02171F04, 16);
        for (int n = 1; n <= 4; n++) Assert.Equal(BitConverter.ToInt32([.. lim.Skip((n - 1) * 4).Take(4).Select(b => (byte)b)]), BattleHudTables.DigitLimit(n));
    }

    [Fact]
    public void WindowSlidesInAndLaysOutHpAndGauge()
    {
        var deck = MixedDeck();
        foreach (var k in deck.BattleKoma) { k.MaxHp = 0x2000; k.Hp = 0x2000; }
        var w = new BattleHudWindow(Assets, Tables.Value, 0, 0, 2, deck);
        Assert.Equal(-40, w.RootY);
        Assert.Equal(Math.Min(4, deck.BattleKoma.Count()), w.Icons.Count);
        Assert.True(w.Icons[0].Visible);
        Assert.All(w.Icons.Skip(1), i => Assert.False(i.Visible));
        w.Update();                                                    // no task yet: nothing moves
        Assert.Equal(-40, w.RootY);

        w.Show(true);
        for (int i = 0; i < 7; i++) w.Update();
        Assert.Equal(-5, w.RootY);
        w.Update();
        Assert.Equal(0, w.RootY);                                      // still sliding: y must pass 0
        w.Update();
        Assert.Equal(0, w.RootY);                                      // 5 > 0 → 0, kind update from now on

        Assert.Equal(96, w.HpWidth);                                   // 0x2000·0xC0/0x4000
        Assert.Equal((96, 0), w.HpBar);
        deck.Current!.Hp = 0x1000;
        w.Update();
        Assert.Equal((48, 48), w.HpBar);
        Assert.True(w.Bars[0].Visible && w.Bars[1].Visible);
        Assert.Equal(0x13 + 48, w.Bars[1].X >> 12);
        deck.Current.Hp = 0;
        w.Update();
        Assert.Equal((0, 96), w.HpBar);
        Assert.False(w.Bars[0].Visible);

        Assert.Equal((0, 0x3A), w.GaugeBar);
        deck.Gauge = 0x3200;
        deck.GaugeLevel = 3;
        w.Update();
        Assert.Equal((29, 29), w.GaugeBar);
        Assert.Equal(0x55 - 29, w.Bars[2].X >> 12);
        Assert.Equal(0x5F0009, w.FixedSprites[1].MotionId);
        deck.GaugeInfinite = true;
        w.Update();
        Assert.Equal(0x5F0017, w.FixedSprites[1].MotionId);

        w.Time = 0x90 * 37;
        w.Update();
        Assert.Equal(0x5F001E + 3, w.FixedSprites[3].MotionId);
        Assert.Equal(0x5F001E + 7, w.FixedSprites[4].MotionId);

        var second = deck.BattleKoma.ElementAt(1);
        deck.SwitchBattle(second);
        w.Update();
        Assert.True(w.Icons[1].Visible);
        Assert.False(w.Icons[0].Visible);

        w.Show(false);
        for (int i = 0; i < 20; i++) w.Update();
        Assert.Equal(-40, w.RootY);
    }

    [Fact]
    public void KindThreeShowsMinutesSecondsAndCentiseconds()
    {
        var deck = MixedDeck();
        var w = new BattleHudWindow(Assets, Tables.Value, 3, 0, 2, deck) { Time = 60 * 75 + 30 };   // 1:15.50
        w.Show(true);
        for (int i = 0; i < 12; i++) w.Update();
        Assert.Equal(0xB8, w.BottomY);
        int[] expect = [0, 1, 1, 5, 5, 0];
        for (int i = 0; i < 6; i++) Assert.Equal(0x5F001E + expect[i], w.Digits[i].MotionId);
        Assert.Equal([0xE, 0xE + 14, 0x31, 0x31 + 14, 0x54, 0x54 + 14], w.Digits.Take(6).Select(d => d.X >> 12));
        Assert.False(w.FixedSprites[3].Visible);
    }

    [Fact]
    public void TouchingABattleKomaSwitchesTheCharacter()
    {
        var d = MixedDeck();
        var hook = new Hook();
        d.Hook = hook;
        var first = d.Current!;
        Assert.Equal(0, first.Index);
        var other = d.BattleKoma.First(k => k != first);
        Tap(d, other);
        Assert.Same(other, d.Current);
        Assert.Contains((1, other.Index, other.Index, 0), hook.Calls);
        Assert.Equal(BattleDeckKoma.FlagInPlay | BattleDeckKoma.FlagCurrent, other.Flags & 0x101);
        Assert.Equal(0, first.Flags & 0x101);
        // holding does not touch again; the edge needs a release
        hook.Calls.Clear();
        Tap(d, first);
        Assert.Same(other, d.Current);
        Assert.Empty(hook.Calls);
        Release(d);
        Tap(d, first);
        Assert.Same(first, d.Current);
    }

    [Fact]
    public void RefusedSwitchShowsTheHandAndIsRetried()
    {
        var d = MixedDeck();
        var hook = new Hook { RefuseSwitch = 1 };
        d.Hook = hook;
        var other = d.BattleKoma.First(k => k != d.Current);
        Tap(d, other);
        Assert.NotSame(other, d.Current);
        Assert.Equal(1, d.Hand);
        Assert.Equal((other.FirstColumn * 48 + 0x18, other.FirstRow * 48 + 0x18), (d.HandX, d.HandY));
        Assert.Same(other, d.Queued);
        Release(d);
        Assert.Equal(0, d.Hand);
        hook.RefuseSwitch = 0;                                         // the chara can switch now
        Release(d);
        Assert.Same(other, d.Current);
        Assert.Null(d.Queued);
    }

    [Fact]
    public void HelpKomaAreRefusedAndSupportCostsALevel()
    {
        var d = MixedDeck();
        var hook = new Hook();
        d.Hook = hook;
        var help = d.Nodes.First(n => n.Kind == 2);
        Tap(d, help);
        Assert.Equal(1, d.Hand);
        Assert.Null(d.Queued);
        Release(d);

        var support = d.Nodes.First(n => n.Kind == 1);
        Tap(d, support);                                               // battle not running: refused
        Assert.Null(d.Support);
        Release(d);
        d.BattleRunning = true;
        Tap(d, support);                                               // no gauge level: refused
        Assert.Null(d.Support);
        Release(d);
        d.GaugeLevel = 2;
        hook.Calls.Clear();
        Tap(d, support);
        Assert.Same(support, d.Support);
        Assert.Equal(1, d.GaugeLevel);
        Assert.Contains(hook.Calls, c => c.Code == 7);
    }

    [Fact]
    public void BenchedKomaRegenerateAndTheDeckGaugeShowsIt()
    {
        var d = MixedDeck();
        foreach (var k in d.BattleKoma) { k.MaxHp = 0x1000; k.Hp = 0x1000; k.Regen = 0x100; }
        var sounds = new List<(int, int)>();
        var ui = new BattleDeckUiDisplay(Assets, d, 2, 0, (a, b) => sounds.Add((a, b)));
        ui.Update();                                                          // FUN_021527EC, the task's first frame: nothing but the entries
        var bench = d.BattleKoma.First(k => k != d.Current);
        bench.Hp = 0x400;                                              // a quarter: v = 8
        ui.Update();
        Assert.True(ui.Gauge(1, 0).Visible);
        Assert.Equal(0x680001, ui.Gauge(1, 1).MotionId);               // 9 − 8
        Assert.Equal(0x680009, ui.Gauge(1, 2).MotionId);
        d.BattleRunning = true;
        for (int i = 0; i < 12; i++) { d.Step(); ui.Update(); }
        Assert.Equal(0x1000, bench.Hp);
        Assert.False(ui.Gauge(1, 0).Visible);
        Assert.Contains((0x7A, 8), sounds);

        var help = d.Nodes.First(n => n.Kind == 2);
        Tap(d, help);
        ui.Update();
        Assert.True(ui.Hand.Visible);
        Assert.Equal((d.HandX + 8) << 12, ui.Hand.X);
        Assert.Contains((0x78, 2), sounds);
    }

    [Fact]
    public void SupportBadgesUseTheLiveDeckDecisionWithoutIssuingAnotherRequest()
    {
        var deck = MixedDeck();
        var k = deck.Nodes.First(n => n.Kind == 1);
        var hook = new Hook();
        deck.Hook = hook;
        var ui = new BattleDeckUiDisplay(Assets, deck, 2, 0);
        ui.Update();
        ui.Update();
        Assert.Equal(SupportState.Blocked, ui.Meter(k).State);
        deck.BattleRunning = true;
        deck.Gauge = 0x3200;
        ui.Update();
        Assert.Equal(new SupportMeter(SupportState.Charging, 128), ui.Meter(k));
        deck.GaugeFree = true;
        ui.Update();
        Assert.Equal(SupportState.Ready, ui.Meter(k).State);
        deck.Cooldown = 2;
        Assert.Equal(new SupportMeter(SupportState.Cooldown, 192), ui.Meter(k));
        deck.Cooldown = 0;
        Assert.Equal(0, deck.CallSupport(k));
        ui.Update();
        Assert.Equal(SupportState.Active, ui.Meter(k).State);
        deck.Support = null;
        k.Flags |= BattleDeckKoma.FlagDown;
        ui.Update();
        Assert.Equal(SupportState.Blocked, ui.Meter(k).State);
        int before = hook.Calls.Count;
        Assert.True(deck.Seals.Place(0, k.Node));
        Assert.Equal("L+A", SupportStrip.Label(deck, k));
        Assert.True(deck.Seals.Place(7, k.Node));
        Assert.Equal("R+Y", SupportStrip.Label(deck, k));
        var strip = new SupportStrip(ui);
        strip.Draw(new FakeScreen(), 0, false);
        strip.Draw(new FakeScreen(), 0, true);
        Assert.Equal(before, hook.Calls.Count);
    }

    [Fact]
    public void DamageTrailHoldsAcrossHitsAndClearsOnRecoverySwitchOrKo()
    {
        DamageTrail trail = new();
        trail.Step(0, 480, 480);
        trail.Step(0, 480, 380);
        trail.Step(0, 480, 300);
        for (int i = 0; i < 24; i++) trail.Step(0, 480, 300);
        Assert.Equal(480, trail.End);
        trail.Step(0, 480, 300);
        Assert.Equal(470, trail.End);
        trail.Step(0, 480, 330);
        Assert.Equal(330, trail.End);
        trail.Step(1, 480, 120);
        Assert.Equal(120, trail.End);
        trail.Step(1, 480, 0);
        Assert.Equal(0, trail.End);
    }

    [Fact]
    public void DrawingHudTilesDoesNotAdvanceTheTrailOrChangeHp()
    {
        var deck = MixedDeck();
        var k = deck.Current!;
        k.Hp = k.MaxHp = 0x2000;
        var w = new BattleHudWindow(Assets, Tables.Value, 0, 0, 2, deck);
        w.Show(true);
        for (int i = 0; i < 10; i++) w.Update();
        k.Hp = 0x1000;
        w.Update();
        uint[] Picture(BattleHudSettings options)
        {
            var screen = new FakeScreen();
            w.PreparePlate(options, -1, null, null);
            w.DrawPlate(screen, options, -1, true, 0, 0);
            return screen.Pixels.ToArray();
        }
        var settings = BattleHudSettings.Modern;
        var frame = Picture(settings);
        Assert.Equal(48 * 5, frame.Count(c => c == 0xFFF66048));
        Assert.Equal(frame, Picture(settings));
        Assert.DoesNotContain(0xFFF66048u, Picture(settings with { DamageTrail = false }));
        for (int i = 0; i < 60; i++) w.Update();
        Assert.DoesNotContain(0xFFF66048u, Picture(settings));
        Assert.Equal(0x1000, k.Hp);
        Assert.Equal(0, w.RootY);
    }

    [Fact]
    public void HudFitsAllFourCornersAndClockAtEverySize()
    {
        foreach (int detail in new[] { 1, 2 })
        foreach (int extra in new[] { 0, 1, 46, 64, 128, 256 })
        foreach (int margin in new[] { 0, 2, 10 })
        for (int scale = 75; scale <= 150; scale += 5)
        {
            var settings = BattleHudSettings.Modern with { Scale = scale, Margin = margin };
            var left = HudPlacement.Fit(settings, 0, extra, 109, 46, 0, detail);
            var right = HudPlacement.Fit(settings, 1, extra, 109, 46, 0, detail);
            var bottom = HudPlacement.Fit(settings, 3, extra, 109, 46, 0, detail);
            Assert.Equal((margin - extra) * detail, left.X);
            Assert.True(left.X + left.Width <= left.ClockX);
            Assert.True(right.X >= left.ClockX + left.ClockW);
            Assert.True(right.Y + right.Height <= bottom.Y);
            Assert.Equal((192 - margin) * detail, bottom.Y + bottom.Height);
            Assert.Equal((256 + extra - margin) * detail, bottom.X + bottom.Width);
            var solo = HudPlacement.Fit(settings, -1, extra, 219, 46, 0, detail);
            Assert.True(solo.X + solo.Width <= solo.ClockX);
        }
    }

    [Fact]
    public void MarkersClampToTheScreenEdges()
    {
        var m = new BattleHudMarker(Assets, Tables.Value, 2, false, false, 0);
        m.ShowAll(true);
        m.SetPosition(0, 128, 100);
        m.SetPosition(1, -50, 300);
        m.Update();
        var p0 = m.Players[0];
        Assert.Equal(0, p0.EdgeFlags);
        Assert.Equal((128, 108), (p0.Marker.X >> 12, p0.Marker.Y >> 12));
        Assert.Equal(0x500000, p0.Marker.MotionId);
        Assert.Equal(0x501000, p0.Rank.MotionId);                      // the camera's own player
        var p1 = m.Players[1];
        Assert.Equal(1 | 8, p1.EdgeFlags);
        var edge = Tables.Value.MarkerEdges[9];
        Assert.Equal((0, 0xC0), (p1.Marker.X >> 12, p1.Marker.Y >> 12));
        Assert.Equal(edge.MotionBase + 1 + 0x20, p1.Marker.MotionId);  // far from the centre
        Assert.Equal((edge.Dx, 0xC0 + edge.Dy), (p1.Rank.X >> 12, p1.Rank.Y >> 12));
        // FUN_021686D8 compares strictly above the 208.0f literal at 0x02168B84.
        m.SetPosition(1, -80, 120);
        m.Update();
        Assert.Equal(Tables.Value.MarkerEdges[1].MotionBase + 1, p1.Marker.MotionId);
        m.SetPosition(1, -81, 120);
        m.Update();
        Assert.Equal(Tables.Value.MarkerEdges[1].MotionBase + 1 + 0x20, p1.Marker.MotionId);
        m.SetPosition(1, 200, 100);                                    // on screen, another player, rank 0
        m.Update();
        Assert.Equal(0x501004, p1.Rank.MotionId);
        Assert.Equal(100, p1.Rank.Y >> 12);

        // on the screen the widgets hang on the camera's node (FUN_021686D8) and move on with it; at an edge they stay
        m.SetPosition(0, -50, 100);
        m.Update();
        var atEdge = (p0.Marker.X, p0.Marker.Y);
        m.FollowCamera(-3, 2);
        Assert.Equal((197, 110), (p1.Marker.X >> 12, p1.Marker.Y >> 12));
        Assert.Equal((197, 102), (p1.Rank.X >> 12, p1.Rank.Y >> 12));
        Assert.Equal(atEdge, (p0.Marker.X, p0.Marker.Y));
    }

    [Fact]
    public void SnapshotWhenRequested()
    {
        var dir = Environment.GetEnvironmentVariable("JUS_BATTLE_HUD_SNAPSHOT");
        var deck = MixedDeck();
        foreach (var k in deck.BattleKoma) { k.MaxHp = 0x3000; k.Hp = 0x3000; }
        deck.Current!.Hp = 0x1C00;
        deck.BattleKoma.Last().Hp = 0x900;
        deck.Gauge = 0x2400;
        deck.GaugeLevel = 2;
        var w = new BattleHudWindow(Assets, Tables.Value, 0, 0, 2, deck) { Time = 0x90 * 99 };
        var m = new BattleHudMarker(Assets, Tables.Value, 2, false, false, 0);
        var ui = new BattleDeckUiDisplay(Assets, deck, 2, 0);
        w.Show(true);
        m.ShowAll(true);
        m.SetPosition(0, 100, 120);
        m.SetPosition(1, 300, 60);
        deck.ApplyInput(true, deck.Nodes.First(n => n.Kind == 2).FirstColumn * 48 + 20, deck.Nodes.First(n => n.Kind == 2).FirstRow * 48 + 10);
        for (int i = 0; i < 12; i++) { w.Update(); m.Update(); deck.Step(); ui.Update(); }
        var top = new FakeScreen();
        var bottom = new FakeScreen();
        top.Clear(0xFF305070);
        w.Draw(top);
        m.Draw(top);
        ui.Draw(bottom);
        Assert.Contains(top.Pixels.ToArray(), c => c != 0xFF305070);
        if (dir is null) return;
        Directory.CreateDirectory(dir);
        WriteBmp(Path.Combine(dir, "hud_top.bmp"), top.Pixels.ToArray());
        WriteBmp(Path.Combine(dir, "hud_bottom.bmp"), bottom.Pixels.ToArray());
    }

    private static void WriteBmp(string path, uint[] px)
    {
        using var f = new BinaryWriter(File.Create(path));
        int w = IScreen.Width, h = IScreen.Height, size = w * h * 4;
        f.Write((byte)'B'); f.Write((byte)'M'); f.Write(54 + size); f.Write(0); f.Write(54);
        f.Write(40); f.Write(w); f.Write(-h); f.Write((short)1); f.Write((short)32); f.Write(0); f.Write(size); f.Write(0); f.Write(0); f.Write(0); f.Write(0);
        foreach (var c in px) f.Write(c);
    }
}
