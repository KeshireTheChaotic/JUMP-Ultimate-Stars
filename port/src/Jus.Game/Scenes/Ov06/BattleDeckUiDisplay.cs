using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>The koma panel display of the deck screen (ComicDeckDisp, ComicDeck_DispCreate main 0x02078CD4).</summary>
public interface IComicDeckPanels
{
    /// One frame of the panel display task (FUN_02078F84 / successors).
    void Update();
    /// Draw the koma panels onto the bottom screen (back-most part of the deck screen).
    void Draw(IScreen screen);
}

/// <summary>Optional: hide/show of the panel display, the calls FUN_020796C8(disp, v) + FUN_02079A0C(disp, v) that
/// FUN_02152974 makes when the choice-mode BG appears (v = 0) or goes away (v = 1). When the panels object
/// does not implement it, <see cref="BattleDeckUiDisplay.Draw"/> skips <see cref="IComicDeckPanels.Draw"/>
/// while the panels are hidden.</summary>
public interface IComicDeckPanelsVisibility
{
    void SetVisible(bool visible);
}

/// <summary>
/// The local player's deck on the touch screen: BattleComicDeck.cpp, Battle_ComicDeckCreate ov06 0x02152110
/// (work 0x284 bytes: 4 × 5 gauge widgets at +0, +0x50 hand, +0x68 the choice-mode BG, +0x94 deck, +0x98 the
/// ComicDeckDisp panel display, +0x9C 16 entries of 0x1C bytes) and its task FUN_021527EC → FUN_02152974.
/// <para>Translated:</para>
/// <list type="bullet">
/// <item>The entry setup FUN_021527EC: one entry per deck node; each battle koma (in list order) gets a gauge
/// row at (first column·48 + 0xE, first row·48 + 7), five <c>battle/deck_obj.aar</c> sprites (0x680000;
/// 1..4 at +8 px steps under the first), DrawPrio 0x5F.</item>
/// <item>The HP gauge FUN_02152D60 (entry callback 0x02171CE8[0]): hidden at full HP; otherwise
/// v = HP·32/max and segment j = 1..4 shows 0x680000 + (v − 8(j−1) ≥ 9 ? 1 : ≤ 0 ? 9 : 9 − v'), with SE
/// 0x7A/8 when a benched koma fills up again; the panel tint (CommonHSV +0x4C/+0x50: 50/0 when KO'd, else
/// 100/HP·100/(max/2)); support koma FUN_02152F74 (50/0 while they cannot be called).</item>
/// <item>The hand cursor (<c>battle/hand.aar</c> 0x521000) at (deck +0x5F8 + 8, +0x5F9) while deck +0x5F7 ≠ 0,
/// SE 0x78/2 once per touch; the red/white blink of current and switched koma (+0x280 bit 3).</item>
/// <item>The choice-mode BG (+0x68): <c>battle/deck00.dig</c> (FUN_02035C90) with map 0x02171CF4[local]
/// (<c>battle/deck1N.atm</c>, exported as <c>battleDeckMaps</c>) on sub BG3 at (0, 0), hidden at creation
/// (vfunc 0xD8(0)). Palette setup in the create: for every other player i &lt; count the colour at index
/// i·16 + 5 is kept (+0x26C index, +0x272 R/G/B); for every missing player i = count..3 entries i·16 + 2..7 are
/// overwritten with the 6 colours of 0x02171040 (FUN_02029C68). FUN_02152974 choice branch (deck +0x5FB ≠ 0):
/// shows the BG and hides the panels (FUN_020796C8 / FUN_02079A0C with 0) when the BG is hidden
/// (FUN_02152D30), then the flash: counter +0x27B (s8) + 1; c &lt; 1 → t = −c; else c &gt; 10 stores −10 and
/// t = the stored value (so one frame with t = −10, asm 0x021529EC…0x02152A10); each kept colour becomes
/// (C + (31 − C)·t / 10) per channel (signed divide FUN_0200D12C), packed as R | G &lt;&lt; 5 | B &lt;&lt; 10 and stored
/// as a halfword. The normal branch hides the BG again, shows the panels and clears +0x27B.</item>
/// <item>The bottom display's backdrop: display +0x8B8 = FUN_0215262C(0, 0, 0, 1.0) = 0x8000 (black) with
/// +0x8FC = 1, which jus_Class_0209737C::vfunc_23 0x0203BBC4 copies to BG palette entry 0.</item>
/// </list>
/// Draw order (back to front), from the layer priorities: backdrop; the panels (ComicDeck_DispCreate(1, 0, 3, …)
/// uses sub BG0, priority 2 from Battle_Add 0x0214CD20, or 3 when its own setup runs); the OBJs of this
/// display (DrawPrio 0x5F000 → OBJ priority (0x5F00 &lt;&lt; 4) &gt;&gt; 18 = 1, the rule of FUN_0203F5C8); the choice BG
/// (sub BG3, priority 0 from Battle_Add, so in front of priority-1 OBJs; colour 0 transparent).
/// Not translated: the koma panels themselves (<see cref="IComicDeckPanels"/>, implemented elsewhere); when no
/// panels object is attached <see cref="Draw"/> draws labelled flat debug cells instead (tests/headless only).
/// </summary>
public sealed class BattleDeckUiDisplay
{
    private sealed class Entry
    {
        public required BattleDeckKoma Koma;
        public SupportState Support;
        public int MaxSeen, HpSeen;                                 // +0x10 / +0x12
        public int Row = -1;                                        // +0x18
        public bool Shown;                                          // +0x19
        public (int Saturation, int Value) Tint = (100, 100);       // CommonHSV +0x4C / +0x50
        public bool Lit;                                               // the last colour written to the panel's palette entry 1 is red
    }

    private readonly Stage _stage = new() { StepsLast = true };
    private readonly Widget? _sealNode;
    private readonly SpriteWidget[,] _gauges = new SpriteWidget[4, 5];
    private readonly SpriteWidget _hand;
    private readonly List<Entry> _entries = [];
    private readonly Action<int, int>? _effect;
    private bool _buzzArmed;                                         // +0x27E
    private byte _blink;                                             // +0x280
    private bool _started;                                           // the task's first frame is FUN_021527EC: entries only, no highlight
    private readonly TileBackground? _choiceBg;                      // +0x68
    private readonly List<(int Index, int R, int G, int B)> _kept = []; // +0x26C / +0x272, count +0x268
    private sbyte _flash;                                            // +0x27B
    private bool _panelsShown = true;

    /// <summary>The bottom display's backdrop (display +0x8B8 = 0x8000, black; see the class summary).</summary>
    public const uint BackdropColour = 0xFF000000;

    public BattleDeck Deck { get; }
    public int LocalPlayer { get; }
    public int PlayerCount { get; }
    public Stage Stage => _stage;
    public SpriteWidget Hand => _hand;
    public SpriteWidget Gauge(int row, int segment) => _gauges[row, segment];
    /// <summary>The choice-mode BG (sub BG3), or null when the tables file predates <c>battleDeckMaps</c>.</summary>
    public TileBackground? ChoiceBackground => _choiceBg;
    /// <summary>Whether the panel display is shown (FUN_020796C8 / FUN_02079A0C state).</summary>
    public bool PanelsShown => _panelsShown;

    // Read the same decision the lower screen used. Re-rendering a frame or a
    // panoramic tile must never issue an extra request to the character.
    internal SupportMeter Meter(BattleDeckKoma k)
    {
        if (Deck.ChoiceMode) return new(Deck.Support == k ? SupportState.Active : SupportState.Blocked, 0);
        var state = _entries.First(e => e.Koma == k).Support;
        if (state == SupportState.Ready && Deck.Cooldown > 0)
            return new(SupportState.Cooldown, Math.Clamp(8 - Deck.Cooldown, 0, 8) * 32); // FUN_02078A30 → FUN_02076510
        return new(state, state == SupportState.Charging ? Math.Clamp(Deck.Gauge / 100, 0, 255) : 0);
    }
    /// <summary>The flash counter +0x27B.</summary>
    public int FlashCounter => _flash;

    /// <summary>The koma panels (work +0x98, ComicDeckDisp); null = headless debug fallback in <see cref="Draw"/>.</summary>
    public IComicDeckPanels? Panels { get; set; }

    public BattleDeckUiDisplay(IAssetSource assets, BattleDeck deck, int playerCount, int localPlayer, Action<int, int>? playEffect = null,
        IComicDeckPanels? panels = null)
    {
        Panels = panels;
        Deck = deck;
        PlayerCount = playerCount;
        LocalPlayer = localPlayer;
        _effect = playEffect;
        if (deck.Seals.Any) _sealNode = new Ov02.ComicDeckDispObjs(_stage, deck, 0x60).Node;
        // the choice-mode BG (0x02152208…0x021523B8)
        if (TryDeckMap(assets, localPlayer) is { } mapName)
        {
            var image = DsigImage.Load(assets, "battle/deck00.dig");
            _choiceBg = new TileBackground(image, Ov06PackedMap.Load(Dscp.Unpack(assets.Read(mapName)))) { Visible = false };
            var pal = image.Palette555;
            int i = 0;
            for (; i < playerCount; i++)
            {
                if (i == localPlayer) continue;
                int index = (i << 4) + 5;
                ushort c = pal[index];
                _kept.Add((index, c & 0x1F, c >> 5 & 0x1F, c >> 10 & 0x1F));
            }
            var missing = BattleHudTables.TryLoad(assets)?.DeckPalette;
            for (; i < 4 && missing is { Count: >= 6 }; i++)
                for (int j = 0; j < 6; j++) pal[i * 16 + 2 + j] = missing[j];       // FUN_02029C68(pal, 0x02171040, i*16+2, 6)
            image.Refresh();
        }
        var res = new ResourceManager(assets);
        res.Mount("battle/hand.aar");
        _hand = _stage.Add(Sprite(res, 0x521000, 0x521000));
        _hand.SetPixelPosition(2, 2);
        _hand.Visible = false;
        res.Mount("battle/deck_obj.aar");
        for (int r = 0; r < 4; r++)
            for (int j = 0; j < 5; j++)
            {
                var w = Sprite(res, 0x680000, 0x680000);
                w.SetPixelPosition(j * 8, 0);
                w.Visible = false;
                _gauges[r, j] = j == 0 ? _stage.Add(w) : _gauges[r, 0].Add(w);
            }
        // FUN_021527EC
        int row = 0;
        foreach (var k in deck.Nodes)
        {
            var e = new Entry { Koma = k, MaxSeen = (short)k.MaxHp, HpSeen = (short)k.Hp };
            if (k.Kind == 0 && row < 4)
            {
                _gauges[row, 0].SetPixelPosition(k.FirstColumn * 0x30 + 0xE, k.FirstRow * 0x30 + 7);
                e.Row = row++;
            }
            _entries.Add(e);
        }
    }

    /// <summary>0x02171CF4[local] from the tables file (<c>battleDeckMaps</c>), or null in older data.</summary>
    private static string? TryDeckMap(IAssetSource assets, int local)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(assets.Read(JusTables.FileName));
            if (!doc.RootElement.TryGetProperty("battleDeckMaps", out var e) || (uint)local >= (uint)e.GetArrayLength()) return null;
            return e[local].GetString();
        }
        catch (Exception) { return null; }
    }

    private static SpriteWidget Sprite(ResourceManager res, int bank, int motion)
    {
        var b = new DstxBank(res.Read(bank, (byte)'@'), t => res.Read(t, (byte)'B'));
        return new SpriteWidget(b, new AlmtMotionSet(res.Read(bank, (byte)'A')), motion) { DrawPrio = 0x5F << 12 };
    }

    /// <summary>The panel tint of a deck node (CommonHSV values +0x4C/+0x50) for the panel drawing.</summary>
    public (int Saturation, int Value) Tint(BattleDeckKoma k) => _entries.First(e => e.Koma == k).Tint;

    /// <summary>The highlight of FUN_02152974: palette colour 1 of the koma's panel is red instead of white on
    /// the frames where +0x280 bit 3 is set, for the current koma (+0x3C bit 0x100) and switched battle koma
    /// (deck +0x5D0 bit).</summary>
    public bool Highlighted(BattleDeckKoma k) => _entries.First(e => e.Koma == k).Lit;

    /// <summary>The BGR555 colour FUN_02152974 writes to palette entry 1 of the koma's panel each normal frame
    /// (FUN_02029C68(pal, &amp;c, 1, 1)): FUN_0215262C(1, 0, 0, 1) = 0x801F (red) when <see cref="Highlighted"/>,
    /// else FUN_0215262C(1, 1, 1, 1) = 0xFFFF (white).</summary>
    public ushort HighlightColour(BattleDeckKoma k) => Highlighted(k) ? (ushort)0x801F : (ushort)0xFFFF;

    /// <summary>One frame of this display's task FUN_02152974 (0x98000 from Battle_ComicDeckCreate: after the characters, before
    /// the camera). The panel task FUN_02078F84 (0x80000 in ComicDeck_DispCreate) is empty. The widgets' motions are
    /// <see cref="StepMotions"/>.</summary>
    public void Update()
    {
        Panels?.Update();
        if (!_started) { _started = true; return; }                           // FUN_021527EC hands over to FUN_02152974 (0x02152962)
        if (Deck.ChoiceMode)
            ChoiceFrame();
        else
        {
            if (_choiceBg is { Visible: true })                                   // FUN_02152D30
            {
                _choiceBg.Visible = false;
                SetPanels(true);                                                  // FUN_020796C8 / FUN_02079A0C (1)
            }
            _flash = 0;                                                           // +0x27B
            if (Deck.Hand == 0)
            {
                _buzzArmed = true;
                _hand.Visible = false;                                         // FUN_02152FE8
            }
            else
            {
                if (Deck.Hand == 1) _hand.SetMotion(0x521000);
                _hand.SetPixelPosition(Deck.HandX + 8, Deck.HandY);
                _hand.Visible = true;
                if (Deck.Hand == 1 && _buzzArmed)
                {
                    _buzzArmed = false;
                    _effect?.Invoke(0x78, 2);
                }
            }
            foreach (var e in _entries)
            {
                if (e.Koma.Kind == 0) BattleEntry(e);                          // 0x02171CE8[kind]
                else if (e.Koma.Kind == 1)
                {
                    e.Support = Deck.CheckSupport(e.Koma);
                    e.Tint = e.Support == SupportState.Ready ? (100, 100) : (0x32, 0);
                }
            }
            foreach (var e in _entries)
                e.Lit = (_blink >> 3 & 1) != 0 && ((e.Koma.Flags & BattleDeckKoma.FlagCurrent) != 0 || (e.Koma.Kind == 0 && (Deck.Mask & 1 << e.Koma.Index) != 0));
            _blink++;                                                          // after the colours (0x02152D14)
        }
    }

    /// <summary>The widgets' motions and property controllers (0xA0000).</summary>
    public void StepMotions() => _stage.Update();

    /// <summary>The choice branch of FUN_02152974 (deck +0x5FB ≠ 0): show the BG, hide the panels, flash the
    /// other players' colours (see the class summary; asm 0x02152998…0x02152ABC).</summary>
    private void ChoiceFrame()
    {
        if (_choiceBg is null) return;
        if (!_choiceBg.Visible)
        {
            _choiceBg.Visible = true;
            SetPanels(false);
        }
        _flash++;
        int t;
        if (_flash < 1) t = -_flash;
        else
        {
            if (_flash > 10) _flash = -10;
            t = _flash;
        }
        var pal = _choiceBg.Image.Palette555;
        foreach (var (index, r, g, b) in _kept)
        {
            int db = (0x1F - b) * t / 10, dr = (0x1F - r) * t / 10, dg = (0x1F - g) * t / 10;   // FUN_0200D12C
            pal[index] = (ushort)((r + dr) | (g + dg) << 5 | (b + db) << 10);
        }
        _choiceBg.Image.Refresh();
    }

    private void SetPanels(bool visible)
    {
        _panelsShown = visible;
        (Panels as IComicDeckPanelsVisibility)?.SetVisible(visible);
    }

    /// <summary>FUN_02152D60.</summary>
    private void BattleEntry(Entry e)
    {
        var k = e.Koma;
        int max = Math.Clamp((int)(short)k.MaxHp, 0, 65000);
        int hp = Math.Max(0, Math.Min((short)k.Hp, max));
        if ((k.Flags & BattleDeckKoma.FlagDown) == 0)
            e.Tint = (100, hp <= max >> 1 && max >> 1 != 0 ? hp * 100 / (max >> 1) : 100);
        else e.Tint = (0x32, 0);
        if (e.MaxSeen == max && e.HpSeen == hp) return;
        e.MaxSeen = max;
        e.HpSeen = hp;
        if (e.Row < 0) return;
        if (hp != max)
        {
            _gauges[e.Row, 0].Visible = true;
            int v = max == 0 ? 0 : (hp << 5) / max;
            for (int j = 1; j < 5; j++, v -= 8)
            {
                int seg = v >= 9 ? 1 : v <= 0 ? 9 : 9 - v % 9;
                _gauges[e.Row, j].Visible = true;
                _gauges[e.Row, j].SetMotion(0x680000 + seg);
            }
            e.Shown = true;
            return;
        }
        for (int j = 0; j < 5; j++) _gauges[e.Row, j].Visible = false;
        if ((k.Flags & BattleDeckKoma.FlagInPlay) != 0 || !e.Shown) return;
        e.Shown = false;
        _effect?.Invoke(0x7A, 8);
    }

    /// <summary>The bottom screen in layer order (see the class summary): backdrop, panels (or the debug
    /// fallback when none are attached), this display's OBJs, the choice-mode BG.</summary>
    public void Draw(IScreen bottom, bool showWidgets = true)
    {
        bottom.Clear(BackdropColour);
        if (Panels is not null)
        {
            if (_panelsShown || Panels is IComicDeckPanelsVisibility) Panels.Draw(bottom);
        }
        else if (_panelsShown) DrawDebugCells(bottom);
        if (_sealNode is not null) _sealNode.Visible = _panelsShown && !Deck.ChoiceMode;
        if (showWidgets) _stage.Draw(bottom);                                       // FUN_02152738 hides the deck widgets
        _choiceBg?.DrawAt(bottom, 0, 0);
        if (Deck.ChoiceMode && _choiceBg is null) bottom.DrawText(8, 176, "choice BG: tables lack battleDeckMaps", 0xFFFFD166);
    }

    /// <summary>Debug only (no panels object attached, e.g. headless tests): flat cells at the panel positions
    /// (display offset (8, 0), FUN_0207903C), tinted by <see cref="Tint"/>, edged by <see cref="Highlighted"/>.
    /// Not the original's look.</summary>
    private void DrawDebugCells(IScreen bottom)
    {
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 5; x++)
            {
                if (Deck.At(x, y) is not { } k) continue;
                uint c = k.Kind switch { 0 => 0xFFC04040u, 1 => 0xFF4080C0u, _ => 0xFF40A060u };
                var (_, value) = Tint(k);
                c = Scale(c, value);
                bool hi = Highlighted(k);
                Gfx.Fill(bottom, 9 + x * 48, y * 48 + 1, 46, 46, hi ? 0xFFFF2020 : 0xFFFFFFFF);
                Gfx.Fill(bottom, 11 + x * 48, y * 48 + 3, 42, 42, c);
            }
        bottom.DrawText(8, 180, "debug: koma panels not attached", 0xFFFFD166);
    }

    private static uint Scale(uint c, int pct)
    {
        pct = Math.Clamp(pct, 25, 100);
        uint Ch(int s) => (uint)(((c >> s) & 0xFF) * pct / 100);
        return 0xFF000000 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }
}
