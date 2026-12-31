using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>The deck screen composition of Battle_ComicDeckCreate ov06 0x02152110 / FUN_02152974: the choice-mode
/// BG, its palette setup and flash, the panel hand-off and the layer order.</summary>
public sealed class BattleDeckScreenTests
{
    private static IAssetSource Assets => RomAssetsForTests.Instance;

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

    private sealed class FakePanels : IComicDeckPanels, IComicDeckPanelsVisibility
    {
        public const uint Fill = 0xFF00FF00;
        public List<string> Log { get; } = [];
        public bool Visible = true;
        public void Update() => Log.Add("update");
        public void SetVisible(bool visible) { Visible = visible; Log.Add($"visible {visible}"); }
        public void Draw(IScreen screen)
        {
            Log.Add("draw");
            if (!Visible) return;
            var px = screen.Pixels;
            for (int y = 0; y < 4 * 48; y++)
                for (int x = 8; x < 8 + 5 * 48; x++) px[y * IScreen.Width + x] = Fill;
        }
    }

    private sealed class PlainPanels : IComicDeckPanels
    {
        public int Draws;
        public void Update() { }
        public void Draw(IScreen screen) => Draws++;
    }

    [Fact]
    public void ChoiceBgUsesTheLocalPlayersMapAndStartsHidden()
    {
        var ui = new BattleDeckUiDisplay(Assets, MixedDeck(), 4, 1);        // 4 players: no palette row replaced
        var bg = Assert.IsType<TileBackground>(ui.ChoiceBackground);
        Assert.False(bg.Visible);                                             // vfunc 0xD8(0) in the create
        var expected = new TileBackground(DsigImage.Load(Assets, "battle/deck00.dig"),
            Ov06PackedMap.Load(Dscp.Unpack(Assets.Read("battle/deck11.atm"))));  // 0x02171CF4[1]
        var a = new FakeScreen();
        var b = new FakeScreen();
        a.Clear(0); b.Clear(0);
        bg.Visible = true;
        bg.DrawAt(a, 0, 0);
        expected.DrawAt(b, 0, 0);
        Assert.Contains(a.Pixels.ToArray(), c => c != 0);
        Assert.Equal(b.Pixels.ToArray(), a.Pixels.ToArray());
    }

    [Fact]
    public void PaletteSetupKeepsOtherPlayersAndOverwritesMissingRows()
    {
        var orig = DsigImage.Load(Assets, "battle/deck00.dig").Palette555;
        var hud = BattleHudTables.TryLoad(Assets)!;
        var ui = new BattleDeckUiDisplay(Assets, MixedDeck(), 2, 0);
        var pal = ui.ChoiceBackground!.Image.Palette555;
        for (int i = 2; i < 4; i++)
            for (int j = 0; j < 6; j++) Assert.Equal(hud.DeckPalette[j], pal[i * 16 + 2 + j]);
        Assert.Equal(orig[0x10..0x20], pal[0x10..0x20]);                    // row 1 (the other player) untouched
        Assert.Equal(orig[0..0x10], pal[0..0x10]);                          // the local row untouched
    }

    [Fact]
    public void ChoiceModeFlashFollowsTheCounterIncludingTheMinusTenFrame()
    {
        var deck = MixedDeck();
        var ui = new BattleDeckUiDisplay(Assets, deck, 2, 0);
        ui.Update();                                                          // FUN_021527EC, the task's first frame: nothing but the entries
        var pal = ui.ChoiceBackground!.Image.Palette555;
        ushort c0 = pal[0x15];
        int r = c0 & 0x1F, g = c0 >> 5 & 0x1F, b = c0 >> 10 & 0x1F;
        // t per frame: 1..10, then c = 11 stores −10 and t = −10, then c = −9..0 gives t = 9..0, then 1..
        int[] ts = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, -10, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0, 1, 2];
        deck.ChoiceMode = true;
        foreach (int t in ts)
        {
            ui.Update();
            ushort want = (ushort)((r + (31 - r) * t / 10) | (g + (31 - g) * t / 10) << 5 | (b + (31 - b) * t / 10) << 10);
            Assert.Equal(want, pal[0x15]);
        }
        Assert.Equal(2, ui.FlashCounter);
        deck.ChoiceMode = false;
        ui.Update();
        Assert.Equal(0, ui.FlashCounter);                                     // +0x27B cleared in the normal branch
        Assert.False(ui.ChoiceBackground.Visible);
    }

    [Fact]
    public void PanelsUpdateFirstAndAreHiddenWhileTheChoiceBgShows()
    {
        var deck = MixedDeck();
        var panels = new FakePanels();
        var ui = new BattleDeckUiDisplay(Assets, deck, 2, 0, panels: panels);
        ui.Update();
        Assert.Equal(["update"], panels.Log);
        deck.ChoiceMode = true;
        ui.Update();
        Assert.Equal(["update", "update", "visible False"], panels.Log);
        Assert.True(ui.ChoiceBackground!.Visible);
        Assert.False(ui.PanelsShown);
        deck.ChoiceMode = false;
        ui.Update();
        Assert.Equal("visible True", panels.Log[^1]);
        Assert.True(ui.PanelsShown);

        // without the visibility interface the panels are simply not drawn while hidden
        var plain = new PlainPanels();
        var ui2 = new BattleDeckUiDisplay(Assets, deck, 2, 0, panels: plain);
        ui2.Update();                                                          // FUN_021527EC, the task's first frame: nothing but the entries
        var s = new FakeScreen();
        ui2.Draw(s);
        Assert.Equal(1, plain.Draws);
        deck.ChoiceMode = true;
        ui2.Update();
        ui2.Draw(s);
        Assert.Equal(1, plain.Draws);
    }

    [Fact]
    public void LayerOrderBackdropPanelsObjsChoiceBg()
    {
        var deck = MixedDeck();
        foreach (var k in deck.BattleKoma) { k.MaxHp = 0x3000; k.Hp = 0x3000; }
        var panels = new FakePanels();
        var ui = new BattleDeckUiDisplay(Assets, deck, 2, 0, panels: panels);
        ui.Update();                                                          // FUN_021527EC, the task's first frame: nothing but the entries
        deck.BattleKoma.Last().Hp = 0x900;                                    // the gauge shows on a change
        ui.Update();
        var s = new FakeScreen();
        ui.Draw(s);
        var px = s.Pixels.ToArray();
        Assert.Equal(BattleDeckUiDisplay.BackdropColour, px[0]);             // x 0 is left of the panels
        Assert.Contains(px, c => c == FakePanels.Fill);
        Assert.Contains(px, c => c != FakePanels.Fill && c != BattleDeckUiDisplay.BackdropColour);   // the gauge OBJs on top

        deck.ChoiceMode = true;
        ui.Update();
        ui.Draw(s);
        px = s.Pixels.ToArray();
        Assert.DoesNotContain(px, c => c == FakePanels.Fill);                // panels hidden
        var bgOnly = new FakeScreen();
        bgOnly.Clear(BattleDeckUiDisplay.BackdropColour);
        ui.ChoiceBackground!.DrawAt(bgOnly, 0, 0);
        var bgPx = bgOnly.Pixels.ToArray();
        for (int i = 0; i < px.Length; i++)
            if (bgPx[i] != BattleDeckUiDisplay.BackdropColour) Assert.Equal(bgPx[i], px[i]);   // BG3 priority 0 over OBJ priority 1
    }

    [Fact]
    public void SnapshotDeckScreen()
    {
        var deck = MixedDeck();
        foreach (var k in deck.BattleKoma) { k.MaxHp = 0x3000; k.Hp = 0x3000; }
        var ui = new BattleDeckUiDisplay(Assets, deck, 3, 0);
        ui.Update();                                                          // FUN_021527EC, the task's first frame: nothing but the entries
        deck.BattleKoma.Last().Hp = 0x900;
        ui.Update();
        var normal = new FakeScreen();
        ui.Draw(normal);
        deck.ChoiceMode = true;
        for (int i = 0; i < 5; i++) ui.Update();
        var choice = new FakeScreen();
        ui.Draw(choice);
        Assert.Contains(choice.Pixels.ToArray(), c => c != BattleDeckUiDisplay.BackdropColour);
        var dir = Environment.GetEnvironmentVariable("JUS_DECK_SCREEN_SNAPSHOT");
        if (dir is null) return;
        Directory.CreateDirectory(dir);
        WriteBmp(Path.Combine(dir, "deck_normal.bmp"), normal.Pixels.ToArray());
        WriteBmp(Path.Combine(dir, "deck_choice.bmp"), choice.Pixels.ToArray());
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
