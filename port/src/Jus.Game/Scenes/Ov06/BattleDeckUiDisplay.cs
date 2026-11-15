using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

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
/// </list>
/// Not translated (display only; no game state depends on it): the koma panels themselves (ComicDeck_DispCreate main
/// 0x02078CD4, ComicDeckDisp.cpp: a BG layer built from deckmake/deckmake.aar + deckmake/cdeck_obj.aar, task
/// FUN_02078F84, with the CommonHSV tint and palette blink) and the choice mode's BG (deck +0x5FB:
/// <c>battle/deck00.dig</c> + <c>deck1N.atm</c> and its palette flash). <see cref="Draw"/> marks the cells with flat
/// debug colours and labels the choice mode so the deck state stays visible.
/// </summary>
public sealed class BattleDeckUiDisplay
{
    private sealed class Entry
    {
        public required BattleDeckKoma Koma;
        public int MaxSeen, HpSeen;                                 // +0x10 / +0x12
        public int Row = -1;                                        // +0x18
        public bool Shown;                                          // +0x19
        public (int Saturation, int Value) Tint = (100, 100);       // CommonHSV +0x4C / +0x50
    }

    private readonly Stage _stage = new();
    private readonly SpriteWidget[,] _gauges = new SpriteWidget[4, 5];
    private readonly SpriteWidget _hand;
    private readonly List<Entry> _entries = [];
    private readonly Action<int, int>? _effect;
    private bool _buzzArmed;                                         // +0x27E
    private byte _blink;                                             // +0x280

    public BattleDeck Deck { get; }
    public int LocalPlayer { get; }
    public int PlayerCount { get; }
    public Stage Stage => _stage;
    public SpriteWidget Hand => _hand;
    public SpriteWidget Gauge(int row, int segment) => _gauges[row, segment];

    public BattleDeckUiDisplay(IAssetSource assets, BattleDeck deck, int playerCount, int localPlayer, Action<int, int>? playEffect = null)
    {
        Deck = deck;
        PlayerCount = playerCount;
        LocalPlayer = localPlayer;
        _effect = playEffect;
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
    public bool Highlighted(BattleDeckKoma k) =>
        (_blink >> 3 & 1) != 0 && ((k.Flags & BattleDeckKoma.FlagCurrent) != 0 || (k.Kind == 0 && (Deck.Mask & 1 << k.Index) != 0));

    /// <summary>FUN_02152974, one frame (the normal branch), then the widgets.</summary>
    public void Update()
    {
        if (!Deck.ChoiceMode)
        {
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
                else if (e.Koma.Kind == 1) e.Tint = Deck.SupportRefused(e.Koma) ? (0x32, 0) : (100, 100);
            }
            _blink++;
        }
        _stage.Update();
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

    /// <summary>The bottom screen: debug cells for the untranslated panels (see the class summary), then the sprites.</summary>
    public void Draw(IScreen bottom)
    {
        bottom.Clear(0xFF101018);
        var px = bottom.Pixels;
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 5; x++)
            {
                if (Deck.At(x, y) is not { } k) continue;
                uint c = k.Kind switch { 0 => 0xFFC04040u, 1 => 0xFF4080C0u, _ => 0xFF40A060u };
                var (_, value) = Tint(k);
                c = Scale(c, value);
                bool hi = Highlighted(k);
                for (int yy = 1; yy < 47; yy++)
                    for (int xx = 1; xx < 47; xx++)
                    {
                        bool edge = xx < 3 || yy < 3 || xx >= 45 || yy >= 45;
                        px[(y * 48 + yy) * IScreen.Width + 8 + x * 48 + xx] = edge ? (hi ? 0xFFFF2020 : 0xFFFFFFFF) : c;
                    }
            }
        if (Deck.ChoiceMode) bottom.DrawText(8, 176, "choice mode (not translated)", 0xFFFFD166);
        _stage.Draw(bottom);
    }

    private static uint Scale(uint c, int pct)
    {
        pct = Math.Clamp(pct, 25, 100);
        uint Ch(int s) => (uint)(((c >> s) & 0xFF) * pct / 100);
        return 0xFF000000 | Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }
}
