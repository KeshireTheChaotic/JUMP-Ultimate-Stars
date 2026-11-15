using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// Scene 9, DeckMake.cpp (overlay 5): DeckMake_Add 0x0214E6DC, reached through jus_Scene09_Create 0x0206EC18
/// (which first runs FUN_0207062c = <c>Session.ResetSlots()</c> unless director +0x17 is set) with
/// scene 9's Arg.
///
/// Translated (work 0x44 bytes; the scene task's steps run one per frame as in the original):
/// - Arg: +0x20 = low byte (0 = new deck, else edit the save deck chosen in DeckSelect, battle block +0x24),
///   +0x24 = byte 1 (1 = coming back from / going to the test battle).
/// - Deck source: the temporary deck 0x020AFF4C when +0x24 = 1 or +0x20 = 0, else save deck
///   [0x020AFEB4] (FUN_02070d14 / FUN_02071f10); loaded with FUN_020769cc (<see cref="ComicDeck.Load"/>).
/// - Music 4 (FUN_020734e0(4), FUN_0207361c(4, 0)), SE archive 0x79 (FUN_02073744; the native player loads
///   on demand), fade from black, speed 1 (FUN_02073ebc(2, 1)); the step FUN_0214eb04 waits for the fade,
///   then idles (FUN_0214eb48).
/// - KomaList callback FUN_0214e8e0 (<see cref="ListEvent"/>): event 0 = a list button: arg 0 → next step
///   FUN_0214ed2c (finish), 1 → FUN_0214eff0 (KomaEdit), 2 → KomaState page FUN_02154efc, 3 → FUN_0214f24c,
///   4 → next step FUN_0214eee4 (test battle); returns 1. Event 1 = cursor moved (KomaState shows the koma,
///   FUN_02155064); returns 0. Event 2 = koma chosen (+0xC entry, +0x34 id) → FUN_0214eff0; returns 1.
/// - FUN_0214ed2c: a usable deck (FUN_0207879c &amp; 0x1F = 0) shows message 99 ("leave Deck Making mode —
///   save?") → FUN_0214ee40; otherwise message 0xD (a kind missing), 0xE (no leader seal) or 0xF (both)
///   → FUN_0214ede0, which shows 99 once that window has closed. FUN_0214ee40 on close: answer 0 = save
///   (+0x42 = 1) and leave, 1 = leave, 2 = back to the list (FUN_0214fe9c → FUN_0214eeb8 → idle).
/// - FUN_0214eee4: usable → leave with +0x24 = 1 (FUN_021539e8 first stores the list state, see below);
///   otherwise the message, then FUN_0214ef88 → FUN_0214efc4 → idle.
/// - Leave FUN_0214eb4c (+0x24 = arg) → FUN_0214eb78 (fade to black, speed 1) → FUN_0214eba0: store the page
///   (FUN_02076bbc) into the temporary deck (+0x24 = 1), or, when saving, into a new save deck (FUN_02071f20
///   append, nothing when 0x32 exist) or the edited one, and set the save-changed flag (FUN_02070f38); stop
///   the music (FUN_020735e4); exit code = +0x20 | +0x24 &lt;&lt; 8.
/// - FUN_0214eff0 → FUN_0214f020: KomaEdit_Create, SE 0x78/6.
///
/// Not translated (unknown here), so the scene takes no player input: KomaList (KomaList_Create 0x0214F598:
/// list00/01/02 art, the text list FUN_02151888, its buttons, sub-panels (table 0x0216D55C) and the
/// list-order key), KomaState (KomaState_Create 0x021546C8, top screen) and KomaEdit (KomaEdit_Create
/// 0x02157C04). The widget that emits KomaList event 0 was not located. The list close before KomaEdit
/// (FUN_0214fe1c: FUN_02073ef0(0x10), wait FUN_02073840) is not timed, so SE 6 plays on the step after the
/// event; FUN_021539e8 (list state → FUN_02070684) is skipped.
/// The screens show a labelled placeholder: the list00 background (the real KomaList art), the owned koma
/// (mode-1 filter at 0x0214D5C0: save bit array +0x8F4) in table order, and the deck page cells.
/// </summary>
public sealed class DeckMakeScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly int _mode;           // +0x20
    private int _test;                    // +0x24
    private bool _save;                   // +0x42
    private readonly ComicDeck _deck;     // +8
    private readonly KomaText _names;
    private readonly AlftFont _font;
    private readonly Ov05MessageWindow _window;
    private readonly TileBackground? _listBg;
    private readonly List<KomaRecord> _owned;
    private Action? _step;                // the scene task's current function
    private bool _editing;
    private KomaRecord? _chosen;          // +0xC / +0x34

    public DeckMakeScene(JusGame game, int arg)
    {
        _game = game;
        _mode = arg & 0xFF;
        _test = (arg >> 8) & 0xFF;
        var assets = game.Platform.Assets;
        _deck = new ComicDeck(KomaTable.Load(assets), KomaShapes.Load(assets));
        _names = KomaText.Load(assets);
        _font = AlftFont.Load(assets, "font/jskfont.aft");
        _window = new Ov05MessageWindow(game, CommWinMessages.Load(assets), _font);
        _deck.Load(SourceRecord());
        // mode-1 list filter 0x0214D5C0 (installed by FUN_0214d5e4): bit id of 0x020B0BAC = save +0x8F4
        _owned = [.. _deck.Komas.Records.Where(k => game.Globals.Save.KomaOwned(k.Index))];
        try
        {
            var res = new ResourceManager(assets);
            res.Mount("deckmake/deckmake.aar");
            _listBg = new TileBackground(DsigImage.Load(res, "deckmake/list00.dig"), AltmMap.Load(res, "deckmake/list00.atm"));
        }
        catch (Exception e) when (e is FileNotFoundException or InvalidDataException)
        {
            game.Platform.Log($"DeckMake: list background unavailable ({e.Message})");
        }
        game.Platform.Log("DeckMake: KomaList/KomaState/KomaEdit are not translated; no player input");
        game.PlayMusic(4, 0);                                  // FUN_020734e0(4), FUN_0207361c(4, 0)
        game.Fade.Start(FadeKind.FromBlack, 1);                // FUN_02073ebc(2, 1)
        _step = WaitFadeIn;
    }

    public bool Finished { get; private set; }
    public ComicDeck Deck => _deck;
    /// <summary>Kept for callers; the KomaList cursor is not translated (always 0).</summary>
    public int ListCursor => 0;
    public IReadOnlyList<KomaRecord> OwnedKoma => _owned;
    public Ov05MessageWindow Window => _window;
    /// <summary>Kept for callers; KomaEdit is not translated.</summary>
    public (int X, int Y) EditCell => (0, 0);
    /// <summary>KomaEdit has been opened (FUN_0214f020).</summary>
    public bool Editing => _editing;
    /// <summary>The scene idles (FUN_0214eb48), i.e. the list would take input.</summary>
    public bool Idle => _step is null && !Finished;

    /// <summary>The record DeckMake_Add loads.</summary>
    private byte[] SourceRecord()
    {
        var g = _game.Globals;
        if (_test == 1 || _mode == 0) return DeckSaveData.TempDeck(g);
        return DeckSaveData.Deck(g.Save.Image.Data, g.Battle.I32(0x24)).ToArray();
    }

    public void Update()
    {
        if (Finished) return;
        _window.Update();
        _step?.Invoke();
        Draw();
    }

    /// <summary>FUN_0214e8e0(list, work, event, arg, entry): the KomaList callback. Returns its result.</summary>
    public bool ListEvent(int ev, int arg, KomaRecord? entry)
    {
        if (ev == 0)
        {
            switch (arg)
            {
                case 0: _step = Finish; break;                 // FUN_0214fe54, then FUN_0214ed2c
                case 1: EnterEdit(); break;                    // FUN_0214eff0
                case 4: _step = TestBattle; break;             // FUN_0214fe54, then FUN_0214eee4
                default:                                       // 2: FUN_02154efc, 3: FUN_0214f24c (KomaState)
                    _game.Platform.Log($"DeckMake: KomaState action {arg} not translated");
                    break;
            }
            return true;
        }
        if (ev == 2)
        {
            _chosen = entry;                                   // +0xC, +0x34
            EnterEdit();
            return true;
        }
        return false;                                          // event 1: KomaState FUN_02155064 (not translated)
    }

    /// <summary>The koma chosen for KomaEdit (+0xC / +0x34).</summary>
    public KomaRecord? Chosen => _chosen;

    /// <summary>FUN_0214eff0 → FUN_0214f020: KomaEdit opens with the chosen koma (SE 0x78/6).</summary>
    private void EnterEdit() => _step = () =>
    {
        _editing = true;
        _game.Platform.Sound.PlayEffect(0x78, 6);
        _step = null;                                          // FUN_0214f0fc waits on KomaState/KomaEdit
    };

    // ---- scene task steps ----

    /// <summary>FUN_0214eb04.</summary>
    private void WaitFadeIn()
    {
        if (_game.Fade.Step()) _step = null;                   // → FUN_0214eb48
    }

    private static int ValidityMessage(int v) => (v & 0x10) == 0 ? 0xD : (v & 0xF) == 0 ? 0xE : 0xF;

    /// <summary>FUN_0214ed2c.</summary>
    private void Finish()
    {
        int v = _deck.Validity();
        if ((v & 0x1F) == 0) { _window.Show(99); _step = FinishAnswer; }
        else { _window.Show(ValidityMessage(v)); _step = FinishWarned; }
    }

    /// <summary>FUN_0214ede0.</summary>
    private void FinishWarned()
    {
        if (!_window.Closed) return;
        _window.Show(99);
        _step = FinishAnswer;
    }

    /// <summary>FUN_0214ee40.</summary>
    private void FinishAnswer()
    {
        if (!_window.Closed) return;
        switch (_window.Answer)
        {
            case 0: _save = true; Leave(0); break;
            case 1: Leave(0); break;
            case 2: _step = () => _step = null; break;         // FUN_0214fe9c → FUN_0214eeb8 → FUN_0214eb48
        }
    }

    /// <summary>FUN_0214eee4.</summary>
    private void TestBattle()
    {
        int v = _deck.Validity();
        if ((v & 0x1F) == 0) Leave(1);
        else { _window.Show(ValidityMessage(v)); _step = TestBattleWarned; }
    }

    /// <summary>FUN_0214ef88 → FUN_0214efc4 → FUN_0214eb48.</summary>
    private void TestBattleWarned()
    {
        if (_window.Closed) _step = () => _step = null;
    }

    /// <summary>FUN_0214eb4c → FUN_0214eb78.</summary>
    private void Leave(int test)
    {
        _test = test;
        _step = () =>
        {
            _game.Fade.Start(FadeKind.ToBlack, 1);             // FUN_02073ebc(3, 1)
            _step = Cleanup;
        };
    }

    /// <summary>FUN_0214eba0.</summary>
    private void Cleanup()
    {
        if (!_game.Fade.Step()) return;
        var g = _game.Globals;
        byte[]? image = g.Save.Image.Data;
        if (_test == 1) _deck.Store(DeckSaveData.TempDeck(g));
        else if (_save)
        {
            int index = _mode == 0 ? DeckSaveData.AppendDeck(image, _deck.Name, g.Save.Dirty) : g.Battle.I32(0x24);
            if (index != -1) DeckSaveData.StoreDeck(image, index, _deck);
            g.Save.AutoSaveRequested = true;                   // FUN_02070f38
        }
        _game.Platform.Sound.FadeOutMusic(0);                  // FUN_020735e4
        g.Director.ExitCode = (_mode & 0xFF) | (_test & 0xFF) << 8;   // DAT_020afcb8
        _step = null;
        Finished = true;
    }

    // ---- placeholder drawing (not the original UI) ----

    private static readonly uint[] KindColour = [0xFFC04040, 0xFF4060C0, 0xFF40A040];

    private void Draw()
    {
        var p = _game.Platform;
        var top = p.TopScreen;
        top.Clear(0xFF202020);
        DrawPage(top);
        var bottom = p.BottomScreen;
        bottom.Clear(0xFF000000);
        _listBg?.DrawAt(bottom, 0, 0);
        DrawList(bottom);
        _window.Draw(bottom);
    }

    private void DrawPage(IScreen s)
    {
        const int ox = 8, cell = 48;   // ComicDeck_DispKomaCreate's 0x30 step
        var px = s.Pixels;
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 5; x++)
            {
                var n = _deck.At(x, y);
                uint c = n is null ? 0xFF404040 : KindColour[Math.Min(2, n.Kind)];
                for (int yy = 1; yy < cell - 1; yy++)
                    for (int xx = 1; xx < cell - 1; xx++)
                        px[(y * cell + yy) * 256 + ox + x * cell + xx] = c;
            }
        foreach (var n in _deck.Placed)
        {
            var name = _names.NameBytes(n.Koma.Index);
            var canvas = new TextCanvas(_font, 48, 16);
            canvas.Print(name.AsSpan(0, Math.Min(8, name.Length)));
            canvas.Draw(s, ox + n.X * cell + 2, n.Y * cell + 2);
            if ((n.Flags & 0x10) != 0) s.DrawText(ox + n.X * cell + 2, n.Y * cell + 30, "L");
        }
    }

    private void DrawList(IScreen s)
    {
        for (int i = 0; i < Math.Min(_owned.Count, 10); i++)
        {
            var canvas = new TextCanvas(_font, 200, 16);
            canvas.Print(_names.NameBytes(_owned[i].Index));
            canvas.Draw(s, 32, 8 + i * 17);
        }
    }
}
