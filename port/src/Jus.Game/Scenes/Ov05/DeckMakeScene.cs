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
/// - DeckMake_Add locks all widget input (func_0x021B65BC) and creates the <see cref="KomaList"/> in mode 0
///   (KomaList_Create(0, deck, 0, 0x020AFE5C, 0x020AFE44, 0)) with the callback FUN_0214e8e0 (FUN_0214fdb0).
/// - Music 4 (FUN_020734e0(4), FUN_0207361c(4, 0)), SE archive 0x79 (FUN_02073744; the native player loads
///   on demand), fade from black, speed 1 (FUN_02073ebc(2, 1)); the step FUN_0214eb04 waits for the fade,
///   unlocks input (func_0x021B65CC), enables the list (FUN_0214fe78), then idles (FUN_0214eb48).
/// - KomaList callback FUN_0214e8e0 (<see cref="ListEvent"/>): event 0 = a bottom button: arg 0 (B) → list off
///   (FUN_0214fe54), next step FUN_0214ed2c (finish), 1 (X) → FUN_0214eff0 (KomaEdit), 2 (Y) → KomaState page
///   FUN_02154efc, 3 (Select) → FUN_0214f24c (KomaHelp), 4 (Start) → list off, next step FUN_0214eee4 (test
///   battle); returns 1. Event 1 = cursor moved (KomaState shows the koma, FUN_02155064); returns 0. Event 2 =
///   koma chosen (+0xC entry, +0x34 id) → FUN_0214eff0; returns 1.
/// - FUN_0214ed2c: a usable deck (FUN_0207879c &amp; 0x1F = 0) shows message 99 ("leave Deck Making mode —
///   save?") → FUN_0214ee40; otherwise message 0xD (a kind missing), 0xE (no leader seal) or 0xF (both)
///   → FUN_0214ede0, which shows 99 once that window has closed. FUN_0214ee40 on close: answer 0 = save
///   (+0x42 = 1) and leave, 1 = leave, 2 = back to the list (FUN_0214fe9c focus → FUN_0214eeb8: FUN_0214fe78
///   → idle).
/// - FUN_0214eee4: usable → store the list state (FUN_021539e8) and leave with +0x24 = 1; otherwise the
///   message, then FUN_0214ef88 (window closed → FUN_0214fe9c) → FUN_0214efc4 (FUN_0214fe78) → idle.
/// - Leave FUN_0214eb4c (+0x24 = arg) → FUN_0214eb78 (fade to black, speed 1) → FUN_0214eba0: store the page
///   (FUN_02076bbc) into the temporary deck (+0x24 = 1), or, when saving, into a new save deck (FUN_02071f20
///   append, nothing when 0x32 exist) or the edited one, and set the save-changed flag (FUN_02070f38); release
///   the scene sound data (FUN_020735e4); exit code = +0x20 | +0x24 &lt;&lt; 8; unlock input (func_0x021B65CC).
/// - FUN_0214eff0: KomaList close (FUN_0214fe1c) → FUN_0214f020 once it is closed: store the list state
///   (FUN_021539e8 → 0x020AFE5C), destroy the list (FUN_0214fa38), KomaEdit_Create, SE 0x78/6.
///
/// KomaState, KomaEdit and KomaHelp share the live deck and session state.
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
    private KomaListPanels? _panels;
    private KomaList? _list;              // +0x14
    private Action? _step;                // the scene task's current function
    private bool _editing;
    private KomaEdit? _editor;
    private KomaHelp? _help;
    private KomaStateView _state;
    private (int X,int Y) _cell;
    private int _lastSelected;
    public KomaEdit? Editor=>_editor;
    public KomaHelp? Help=>_help;
    public int StatePage=>_state.Page;
    /// <summary>The top page's deck y and +0x469 (its screen change is over).</summary>
    public (int DeckY,bool Ready) PageChange=>(_state.DeckY,_state.Ready);
    public (int Base,int Effective,int SP,int FaceMotion)? Status=>_state.Status;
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
        AlWidgetState.InputLockAll = true;                     // func_0x021b65bc
        var source = SourceRecord();
        _deck.Load(source);
        if (_test == 1 || _mode != 0)
            game.LocalPlay.SealBook.Restore(_test == 1 ? KomaSealBook.Temporary : game.Globals.Battle.Raw[0x24],
                source, _deck.Seals, _deck.Placed);
        _res = new ResourceManager(assets);
        try
        {
            _res.Mount("deckmake/deckmake.aar");
            _listBg = new TileBackground(DsigImage.Load(_res, "deckmake/list00.dig"), AltmMap.Load(_res, "deckmake/list00.atm"));
            foreach (var a in new[] { "Common/title_icon_2d.aar", "Common/button.aar", "deckmake/list_obj.aar", "deckmake/list_koma1.aar" })
                _res.Mount(a);                                 // KomaList_Create: archives 0x0216F4F4
        }
        catch (Exception e) when (e is FileNotFoundException or InvalidDataException)
        {
            game.Platform.Log($"DeckMake: list art unavailable ({e.Message})");
        }
        _state=new KomaStateView(game,_deck,_deck.Shapes,_names,_font,0);
        _state.SetStock(game.Globals.Session.EditorStock);     // FUN_02155310(state, FUN_02070690())
        _list = new KomaList(game, _deck, _names, _font, 0, 0, game.Globals.Session, _res);
        _panels=new(_game,_list,_res,_font,0);
        _list.SetCallback((ev, arg, entry) => ListEvent(ev, arg, entry));   // FUN_0214fdb0(list, FUN_0214e8e0, work)
        game.PlayMusic(4, 0);                                  // FUN_020734e0(4), FUN_0207361c(4, 0)
        game.Fade.Start(FadeKind.FromBlack, 1);                // FUN_02073ebc(2, 1)
        _step = WaitFadeIn;
    }

    private readonly ResourceManager _res;

    public bool Finished { get; private set; }
    public ComicDeck Deck => _deck;
    /// <summary>The KomaList (+0x14), null once KomaEdit has replaced it.</summary>
    public KomaList? List => _list;
    public int ListCursor => _list?.Cursor ?? 0;
    public IReadOnlyList<KomaRecord> OwnedKoma => _list?.Entries ?? [];
    public Ov05MessageWindow Window => _window;
    /// <summary>Current or remembered edit cell.</summary>
    public (int X, int Y) EditCell => _editor?.Cell??_cell;
    /// <summary>KomaEdit has been opened (FUN_0214f020).</summary>
    public bool Editing => _editing;
    public bool SealPanelOpen => _editor?.SealPanelOpen == true;
    public bool PlacingSeal => _editor is { SelectedSeal: >= 0 };
    /// <summary>The scene idles (FUN_0214eb48), i.e. the list would take input.</summary>
    public bool Idle => _step is null && !Finished && !_editing && _help is null;

    /// <summary>The record DeckMake_Add loads.</summary>
    private byte[] SourceRecord()
    {
        var g = _game.Globals;
        if (_test == 1 || _mode == 0) return DeckSaveData.TempDeck(g);
        return DeckSaveData.Deck(g.Save.Image.Data, g.Battle.Raw[0x24]).ToArray();
    }

    private readonly DeckChords _chords = new();

    public void Update()
    {
        if (Finished) return;
        var input = _game.Platform.Input;
        PadButtons chord = 0;
        if (_game.LocalPlay.DeckShortcuts)
        {
            bool ready = !_window.TakesFocus && _help is null && _step is null &&
                (_editor?.Ready == true || _list is { InputBlocked: false } && _panels?.Mode == 0);
            (input, chord) = _chords.Read(input, ready, SealPanelOpen);
            if (_list is { Entries.Count: > 0 } list && chord is PadButtons.A or PadButtons.Y)
                list.SetCursor(chord == PadButtons.A ? list.Entries.Count - 1 : 0);
            var key = DeckChords.ListKey(chord);
            if (_editor is null && key != 0) input = input with { Held = key, Trigger = key };
        }
        _window.Update();
        if (_window.TakesFocus && _list is not null) _list.FocusLost = true;
        _help?.Update(input);
        if (_editor is { } edit)
        {
            edit.Shortcut(chord);
            edit.Update(input);                                // locked while KomaHelp runs (FUN_021590b0)
            _state.RefreshDeck();
        }
        else if (_help is not null) _list?.AdvanceFocusArt();  // the input is locked, the sprites go on
        else if (_step is not null || _panels?.Update(input) != true) _list?.Update(input);
        _state.Update();                                       // all tasks have priority 0x80000: the newest runs first, the scene last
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
                case 0: _list?.Disable(); _step = Finish; break;        // FUN_0214fe54, then FUN_0214ed2c
                case 1: _chosen=null;EnterEdit(); break;                    // FUN_0214eff0
                case 2:                                        // FUN_02154efc (KomaState page)
                    _state.NextPage();
                    break;
                case 3: OpenHelp(0); break;                    // FUN_0214f24c(work, 0)
                case 4: _list?.Disable(); _step = TestBattle; break;    // FUN_0214fe54, then FUN_0214eee4
            }
            return true;
        }
        if (ev == 2)
        {
            _chosen = entry;_lastSelected=entry?.Id??_lastSelected;                                   // +0xC, +0x34
            EnterEdit();
            return true;
        }
        if(ev==1){var current=entry??_list?.Current;_state.Select(current);_lastSelected=current?.Id??_lastSelected;}
        return false;
    }

    /// <summary>The koma chosen for KomaEdit (+0xC / +0x34).</summary>
    public KomaRecord? Chosen => _chosen;

    /// <summary>FUN_0214eff0 → FUN_0214f020: once the list has closed, its state is stored and it is destroyed,
    /// and KomaEdit opens with the chosen koma (SE 0x78/6).</summary>
    private void EnterEdit()
    {
        if (_list is null) return;
        _list.Close();                                         // FUN_0214fe1c
        _step = () =>
        {
            if (_list is { Closed: false }) return;            // FUN_0214fe4c
            if (_list is not null)
            {
                _list.StoreState(_game.Globals.Session);       // FUN_021539e8(list, FUN_02070684())
                _list = null;                                  // FUN_0214fa38
            }
            _editing = true;
            _step = Frames(2, () =>                            // DAT_020a0e18 twice
            {
                _editor = new KomaEdit(_game, _deck, _game.Globals.Session.EditorStock, _cell);   // KomaEdit_Create(deck, FUN_02070690(), +0x40, +0x41)
                _editor.SetCallback(EditEvent);                // FUN_02159088(edit, FUN_0214ea0c, work)
                _editor.Hold(_chosen);                         // FUN_0215a6a8(edit, +0xC, -0x10, 0)
                _chosen = null;
                _state.SetMode(1);                             // FUN_02154f78(state)
                _game.Fade2.Reset(main: false);                // FUN_02073800
                _game.Platform.Sound.PlayEffect(0x78, 6);
                _step = () => { if (_state.Ready) _step = null; };   // FUN_0214f0fc → FUN_0214eb48
            });
        };
    }

    /// <summary>Runs <paramref name="then"/> after <paramref name="n"/> engine frames (DAT_020a0e18 runs a whole
    /// frame inline).</summary>
    private Action Frames(int n, Action then) => () => { if (--n <= 0) then(); };

    /// <summary>FUN_0214ea0c(edit, work, event, arg, pointer): the KomaEdit callback. KomaEdit discards the result.</summary>
    public int EditEvent(int ev, int arg, DeckNode? node, KomaRecord? record)
    {
        int result = 0;
        switch (ev)
        {
            case 0:
                switch (arg)
                {
                    case 1:
                    case 4:
                        _editor!.Close();                      // FUN_02159108
                        _state.SetMode(0);                     // FUN_02154f78(state, 1)
                        _step = Frames(1, () => _step = CloseEdit);   // DAT_020a0e18, task FUN_0214f130
                        break;
                    case 2: _state.NextPage(); result = 1; break;   // FUN_02154efc
                    case 3: OpenHelp(1); break;                // FUN_0214f24c(work, 1)
                }
                break;
            case 3: _state.Select(null, node); break;          // FUN_02155064(state, 0, node, 0)
            case 4: _state.Select(null, node, true); break;    // FUN_02155064(state, 0, node, 1)
            case 5: _state.Select(record); break;              // FUN_02155064(state, record, 0, 0)
        }
        return result;
    }

    /// <summary>FUN_0214f130: once KomaEdit has closed (FUN_02159180) the reserve goes to the session (FUN_0215b0fc),
    /// the cursor to +0x40/+0x41 (FUN_02159434), it is destroyed, two frames, the list is created again
    /// (KomaList_Create(0, deck, +0x34, …, 1)) → FUN_0214f220 enables it.</summary>
    private void CloseEdit()
    {
        if (_editor is not { Closed: true } edit) return;
        edit.TransferStock(_game.Globals.Session.EditorStock);
        _cell = edit.Cell;
        _editor = null;                                        // FUN_02158e20
        _state.SetStock(_game.Globals.Session.EditorStock);    // FUN_02155310
        _editing = false;
        _game.Fade2.Start(0xF, 0);                             // FUN_02073ef0(0xf, 0)
        _step = Frames(2, () =>
        {
            OpenList();
            _step = () => { _list?.Enable(); _step = null; };  // FUN_0214f220
        });
    }

    /// <summary>FUN_0214f24c(work, from): from 0 = the list (FUN_0214fe54), 1 = KomaEdit (FUN_021590b0); the KomaState
    /// closes (FUN_0215502c), then FUN_0214f2b0 → two frames → KomaHelp_Create(from) → FUN_0214f34c waits for it
    /// (FUN_0215deb8) → the select sprite on (FUN_02150128 / FUN_02159b40(…, 1)) → FUN_0214f3b4: ten frames, off →
    /// FUN_0214f42c: KomaHelp destroyed, two frames, KomaState_Create(deck, from, 1), refocus and the selected koma →
    /// FUN_0214f544: enable (FUN_0214fe78 / FUN_021590dc).</summary>
    private void OpenHelp(int from)
    {
        if (from == 0) _list?.Disable();
        else _editor?.LockInput(true);
        _state.Close();                                        // FUN_0215502c
        var open = Frames(2, () =>
        {
            _help = new KomaHelp(_game, from);
            if (_list is not null) _list.FocusLost = true;     // KomaHelp's group takes the focus
            _step = () =>
            {
                if (_help is not { Finished: true }) return;
                if (from == 1) _editor?.ShowSelect(true); else _list?.ShowSelect(true);
                _step = Frames(10, () =>
                {
                    if (from == 1) _editor?.ShowSelect(false); else _list?.ShowSelect(false);
                    _help?.Destroy();                          // FUN_0215de50
                    _help = null;
                    _step = Frames(2, () =>
                    {
                        _state = new KomaStateView(_game, _deck, _deck.Shapes, _names, _font, from, fade: true);
                        _state.SetStock(_game.Globals.Session.EditorStock);
                        if (from == 0)
                        {
                            _list?.FocusList();                // FUN_0214fe9c
                            _state.Select(_list?.Current, force: true);   // FUN_0214fec8
                        }
                        else if (_editor is { } e)
                        {
                            e.Refocus();                       // FUN_0215909c
                            if (e.Held >= 0) _state.Select(_deck.Komas.Get(e.Held));   // FUN_02159bb4
                            else _state.Select(null, e.CursorNode, true);              // FUN_02159bbc
                        }
                        _step = () =>                          // FUN_0214f544
                        {
                            if (from == 0) _list?.Enable(); else _editor?.LockInput(false);
                            _step = null;
                        };
                    });
                });
            };
        });
        _step = () => { if (_state.Ready) _step = open; };     // FUN_0214f2b0
    }

    // ---- scene task steps ----

    /// <summary>FUN_0214eb04.</summary>
    private void WaitFadeIn()
    {
        if (!_game.Fade.Step()) return;
        AlWidgetState.InputLockAll = false;                    // func_0x021b65cc
        _list?.Enable();                                       // FUN_0214fe78
        _step = null;                                          // → FUN_0214eb48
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
            case 2:
                _list?.FocusList();                            // FUN_0214fe9c
                _step = () => { _list?.Enable(); _step = null; };   // FUN_0214eeb8: FUN_0214fe78 → FUN_0214eb48
                break;
        }
    }

    /// <summary>FUN_0214eee4.</summary>
    private void TestBattle()
    {
        int v = _deck.Validity();
        if ((v & 0x1F) == 0)
        {
            _list?.StoreState(_game.Globals.Session);          // FUN_021539e8
            Leave(1);
        }
        else { _window.Show(ValidityMessage(v)); _step = TestBattleWarned; }
    }

    /// <summary>FUN_0214ef88 → FUN_0214efc4 → FUN_0214eb48.</summary>
    private void TestBattleWarned()
    {
        if (!_window.Closed) return;
        _list?.FocusList();                                    // FUN_0214fe9c
        _step = () => { _list?.Enable(); _step = null; };      // FUN_0214efc4: FUN_0214fe78 → FUN_0214eb48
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
        if (_test == 1)
        {
            var temp = DeckSaveData.TempDeck(g);
            _deck.Store(temp);
            _game.LocalPlay.SealBook.Store(KomaSealBook.Temporary, temp, _deck);
        }
        else if (_save)
        {
            int index = _mode == 0 ? DeckSaveData.AppendDeck(image, _deck.Name, g.Save.Dirty) : g.Battle.Raw[0x24];
            if (index != -1)
            {
                DeckSaveData.StoreDeck(image, index, _deck);
                _game.LocalPlay.SealBook.Store(index, DeckSaveData.Deck(image, index), _deck);
                g.Save.Dirty.Add((DeckSaveData.DeckOffset(index),ComicDeck.RecordSize));
            }
            g.Save.AutoSaveRequested = true;                   // FUN_02070f38
        }
        _game.Platform.Sound.ReleaseSceneSoundData();                  // FUN_020735e4
        _list = null;                                          // FUN_0214fa38
        g.Director.ExitCode = (_mode & 0xFF) | (_test & 0xFF) << 8;   // DAT_020afcb8
        AlWidgetState.InputLockAll = false;                    // func_0x021b65cc
        _step = null;
        Finished = true;
    }

    private void OpenList()
    {
        _list=new KomaList(_game,_deck,_names,_font,0,_lastSelected,_game.Globals.Session,_res,fadeIn:true);
        _panels=new(_game,_list,_res,_font,0);_list.SetCallback(ListEvent);
    }
    private void Draw()
    {
        var p=_game.Platform;
        _state.Draw(p.TopScreen);
        if(_help is null)LayerFade.Shade(p.TopScreen,_game.Fade2.Main.Value);   // kinds 6 / 7: the main display
        if(_editor is {} edit)edit.Draw(p.BottomScreen);
        else
        {
            p.BottomScreen.Clear(0xFF000000);
            if(_listBg is {} bg&&_list is {} list)list.DrawRowsBackground(bg,p.BottomScreen);
            _list?.Draw(p.BottomScreen,_panels?.Mode==0);_panels?.Draw(p.BottomScreen);
            if(_game.Fade2.Sub is {Mask:0x3F} sub)LayerFade.Shade(p.BottomScreen,sub.Value);   // kinds 0xF / 0x10
        }
        _help?.Draw(p.TopScreen,p.BottomScreen);
        _window.Draw(p.BottomScreen);
    }
}
