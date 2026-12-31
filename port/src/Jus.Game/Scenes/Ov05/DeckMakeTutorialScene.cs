using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// Scene 10, DeckMakeTutorial.cpp (overlay 5): DeckMakeTutorial_Add 0x02161184 (the scene table's create; no
/// wrapper, so the session slots are not reset) and its task steps up to 0x02161D40. Exit jus_Scene10_Exit
/// 0x0206E5D0 (Next; the exit code is not read, and the scene does not write it).
///
/// Translated (work 0x7C bytes):
/// - Add: widget input locked (func_0x021B65BC); deckmake/deckmake.aar and deckmake/tutorial_d.aar mounted.
///   Two sprite actors of bank 0x6B0000 (FUN_021615D8): +0x38 the pointing arrow on the bottom display
///   (0x0203B3F4), DrawPrio 0x20000 (FUN_0214D494), motion 0x6B0000 (FUN_02023894), hidden (vfunc 0xD8(0)), its
///   task asleep (FUN_020282F4) with the update FUN_02161604; +0x3C the "next" mark on the top display (0x0203B3E4),
///   DrawPrio 0x20000, motion 0x6B0002 at (0xE8000, 0xB4000) = (232, 180), hidden.
/// - CommonTutorial_Create("deckmake/tutorial.bin", 1) (+0x6E bit 1: the ov12 widgets read the tutorial pad and
///   pointer, func_0x021B70F8 / func_0x021B3BC8 in FUN_0206BB68), attached with FUN_0206BB68(tut, +0x20, +0x28) to
///   the pad 0 / pointer 0 copies (FUN_02028920(0), FUN_020208EC(0)), which wakes its task; callbacks +0x10 event
///   FUN_0216163C, +0x14 message FUN_021617B8, +0x18 end FUN_0216181C. deckmake.aar is released again (vfunc 0xC).
/// - CommonInfo_Create(0x15, −1, 0, 0) (+0: icon 0x15, main engine, character 0).
/// - ComicDeckCreate(2, 1) (mode 2: koma bits in a temporary block, <see cref="ComicDeckTempBits"/>), a deck
///   object (FUN_02076908); the temporary deck FUN_02070D14(0) (0x020AFF4C) is cleared (FUN_02078AA0) and loaded
///   into it (FUN_020769CC), so the tutorial starts with an empty page. FUN_0214E598 gives the list eight koma:
///   0x334, 0x337, 0x1F1, 0x1F4, 0x1C2, 0x1C3, 0x5F, 0x2E2 (immediates / literal pool of 0x021614B8..0x021614F4).
/// - KomaList_Create(0, deck, 0, 0x020AFE5C state, 0x020AFE44 session koma, 0) with the callback FUN_02161840.
/// - BGM data 4 (FUN_020734E0), SE archive 0x79 (FUN_02073744), music 4 (FUN_0207361C(4, 0)), fade from black,
///   speed 1 (FUN_02073EBC(2, 1)).
/// - Scene task: FUN_02161940 waits for the fade, unlocks widget input (func_0x021B65CC), enables the list
///   (FUN_0214FE78), then idles (FUN_02161984).
/// - KomaList callback FUN_02161840: event 0 arg 1 (X) → FUN_02161B44; other buttons return 1 and do nothing;
///   event 1 returns 0; event 2 → +0x14 = entry, +0x40 = its koma id, FUN_02161B44; returns 1.
/// - FUN_02161B44 → FUN_02161B74: list close (FUN_0214FE1C); once closed (FUN_0214FE4C) its state is stored
///   (FUN_021539E8) and it is destroyed; KomaEdit_Create(deck, session koma, +0x4C, +0x4D) with the callback
///   FUN_021618B4, the chosen entry held (FUN_0215A6A8(edit, +0x14, −0x10, 0)), SE 0x78/6 → idle (FUN_02161C48).
/// - KomaEdit callback FUN_021618B4: event 0 arg 1 / 4 → FUN_02159108 (close) → FUN_02161C60; arg 2 returns 1 and
///   does nothing (DeckMake's FUN_0214EA0C shows the KomaState page there); arg 0 / 3 return 0 (no KomaHelp).
/// - FUN_02161C60: once KomaEdit has closed (FUN_02159180): stock transfer FUN_0215B0FC, cursor stored into
///   +0x4C/+0x4D (FUN_02159434), destroyed; KomaList_Create(0, deck, +0x40, state, session koma, 1) with
///   FUN_02161840 → FUN_02161D40: enable (FUN_0214FE78) → idle.
/// - Event callback FUN_0216163C (code, arg): 0 = wait for A on the real pad 0 (+0x24, cur &amp; ~prev &amp; 0x10):
///   not pressed → the "next" mark shown, keep waiting; pressed → hidden, SE 0x78/7, go on. 1 = arrow task woken
///   (FUN_02028330) and shown; 2 = arrow task asleep and hidden; 3 / 4 = arrow x / y = arg (node +0xC / +0x10 =
///   arg &lt;&lt; 12, FUN_02150090); 5 = arrow drawable vertical flip (+0x64 vfunc 0x60 = FUN_02032EC4) = arg ≠ 0.
/// - Arrow task FUN_02161604: counter +0x44 (old value ≥ 0x16 → 0 and SE 0x78/0xB, so every 23 frames awake).
///   While asleep its motion does not advance (node +0x28 bit 1).
/// - Message callback FUN_021617B8: the text is cut at '\n' into three lines (copy up to a NUL, or up to a
///   character followed by '\n', which is skipped) and each is printed with FUN_021BD7C0(info, line, text).
/// - End callback FUN_0216181C: widget input locked → FUN_02161988 (fade to black, speed 1) → FUN_021619B0: stage
///   work 0x020AFEE4 = 1, 0x020AFF28 = the missions (0x020AFF27 count, signed) whose bit in the save's mission byte
///   0x020B4084[0x020B4114] is clear and whose 0x020AFF29[i] is 0; 0x020AFEEE = 0xC; everything destroyed (the
///   deck is not stored anywhere); progress flags 4 and 0x10 with the save-changed flag (FUN_0207120C(…, 1));
///   scene sound data released (FUN_020735E4); input unlocked (func_0x021B65CC); the scene task ends.
///
/// Not translated: the ov12 object func_0x021BA49C(1, 0, 0) (+4, destroyed by func_0x021BAB64); the task-group bookkeeping at the
/// start (FUN_02041F7C, DAT_02093C04 / 0x020A16C0, FUN_020314A0); the engine frames the steps run inline
/// (DAT_020A0E18). The run order of the scene task, the tutorial task and the widget tasks within a frame is not
/// read: the port latches the devices, runs the scene step, the list / KomaEdit, then the tutorial script.
/// KomaEdit (0x02157C04) and the list's sort / filter panels are the port's <see cref="KomaEdit"/> and
/// <see cref="KomaListPanels"/>, shared with DeckMake; KomaEdit calls back synchronously (<see cref="EditEvent"/>).
/// </summary>
public sealed class DeckMakeTutorialScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly ResourceManager _res;
    private readonly KomaText _names;
    private readonly AlftFont _font;
    private readonly TileBackground? _listBg;
    private readonly Ov06CharaSprite _arrow, _next;     // +0x38, +0x3C
    private bool _arrowAwake;                           // arrow task: FUN_02028330 / FUN_020282F4
    private int _arrowCounter;                          // +0x44
    private (int X, int Y) _arrowPos;                   // arrow node +0xC / +0x10 (pixels)
    private KomaList? _list;                            // +0x18
    private KomaListPanels? _panels;
    private KomaEdit? _editor;                          // +0x1C
    private KomaRecord? _entry;                         // +0x14
    private int _selected;                              // +0x40
    private (int X, int Y) _cell;                       // +0x4C / +0x4D
    private Action? _step;                              // the scene task's callback (null = idle FUN_02161984)
    private InputState _tutorialInput;

    public CommonInfo Info { get; }                     // +0
    public CommonTutorial Script { get; }               // +8
    public ComicDeck Deck { get; }                      // +0xC / +0x10
    public ComicDeckTempBits KomaBits { get; } = new(); // ComicDeck +0x60 (mode 2)
    public bool Finished { get; private set; }
    public KomaList? List => _list;
    public KomaEdit? Editor => _editor;
    /// <summary>The "next" mark (+0x3C) is shown: event 0 waits for A.</summary>
    public bool WaitingForAdvance => _next.Visible;
    public bool ArrowVisible => _arrow.Visible;
    public (int X, int Y) ArrowPosition => _arrowPos;
    public int MessageCount { get; private set; }

    public DeckMakeTutorialScene(JusGame game)
    {
        _game = game;
        var assets = game.Platform.Assets;
        AlWidgetState.InputLockAll = true;                                   // func_0x021B65BC
        _res = new ResourceManager(assets);
        _res.Mount("deckmake/deckmake.aar");
        _res.Mount("deckmake/tutorial_d.aar");
        var bank = VsSceneArt.Bank(_res, 0x6B0000);                          // FUN_021615D8(0x6B0000)
        _arrow = new Ov06CharaSprite(bank.Item1, bank.Item2, 0x6B0000) { Visible = false };
        _next = new Ov06CharaSprite(bank.Item1, bank.Item2, 0x6B0002) { Visible = false };

        Script = new CommonTutorial(_res.Read("deckmake/tutorial.bin"))     // CommonTutorial_Create(…, 1)
        {
            Flags6E = 2,
            Event = Event,                                                   // +0x10 FUN_0216163C
            Message = Message,                                               // +0x14 FUN_021617B8
            End = End,                                                       // +0x18 FUN_0216181C
        };
        Script.AttachSlot0();                                                // FUN_0206BB68(tut, +0x20, +0x28)

        Info = new CommonInfo(game, 0x15, character: 0, title: -1, engine: 0);   // func_0x021BCF1C(0x15, −1, 0, 0)
        Deck = new ComicDeck(KomaTable.Load(assets), KomaShapes.Load(assets));   // ComicDeckCreate(2, 1), FUN_02076908
        var temp = DeckSaveData.TempDeck(game.Globals);                      // FUN_02070D14(0)
        ComicDeck.ClearRecord(temp);                                         // FUN_02078AA0
        Deck.Load(temp);                                                     // FUN_020769CC
        foreach (int id in (int[])[0x334, 0x337, 0x1F1, 0x1F4, 0x1C2, 0x1C3, 0x5F, 0x2E2])
            KomaBits.Add(id);                                                // FUN_0214E598

        _names = KomaText.Load(assets);
        _font = AlftFont.Load(assets, "font/jskfont.aft");
        try
        {
            // KomaList_Create 0x0214F598: deckmake.aar, list00 on the bottom BG3, archives 0x0216F4F4
            _listBg = new TileBackground(DsigImage.Load(_res, "deckmake/list00.dig"), AltmMap.Load(_res, "deckmake/list00.atm"));
            foreach (var a in new[] { "Common/title_icon_2d.aar", "Common/button.aar", "deckmake/list_obj.aar", "deckmake/list_koma1.aar" })
                _res.Mount(a);
        }
        catch (Exception e) when (e is FileNotFoundException or InvalidDataException)
        {
            game.Platform.Log($"DeckMakeTutorial: list art unavailable ({e.Message})");
        }
        OpenList(0);                                                         // KomaList_Create(0, deck, 0, …, 0)
        game.PlayMusic(4, 0);                                                // FUN_020734E0(4), FUN_0207361C(4, 0)
        game.Fade.Start(FadeKind.FromBlack, 1);                              // FUN_02073EBC(2, 1)
        _step = WaitFadeIn;
    }

    private void OpenList(int select, bool fadeIn = false)
    {
        _list = new KomaList(_game, Deck, _names, _font, 0, select, _game.Globals.Session, _res, KomaBits, fadeIn: fadeIn);
        _panels = new KomaListPanels(_game, _list, _res, _font, 0);
        _list.SetCallback(ListEvent);                                        // FUN_0214FDB0(list, FUN_02161840, work)
    }

    public void Update() => Step(true);

    /// <summary>One frame; <paramref name="draw"/> = false skips the drawing (tests).</summary>
    public void Step(bool draw)
    {
        if (Finished) return;
        var real = _game.Platform.Input;
        Script.LatchDevices();
        // +0x6E bit 1: while attached, the ov12 widgets read the tutorial devices instead of pad 0 / pointer 0
        _tutorialInput = InputState.Next(_tutorialInput, (PadButtons)Script.Pads[0].Current, Script.Pointer.Touching,
            Script.Pointer.X, Script.Pointer.Y);
        var input = Script.PadInstalled(0) ? _tutorialInput : real;

        _step?.Invoke();
        if (_editor is { } edit) edit.Update(input);
        else if (_list is { } list && _panels?.Update(input) != true) list.Update(input);
        Script.Update((uint)real.Held);
        if (Finished) return;

        if (_arrowAwake)
        {
            int old = _arrowCounter++;                                       // FUN_02161604
            if (old >= 0x16)
            {
                _arrowCounter = 0;
                _game.Platform.Sound.PlayEffect(0x78, 0xB);
            }
            _arrow.Update();
        }
        _next.Update();
        Info.Update();
        if (draw) Draw();
    }

    /// <summary>FUN_02161940.</summary>
    private void WaitFadeIn()
    {
        if (!_game.Fade.Step()) return;
        AlWidgetState.InputLockAll = false;                                  // func_0x021B65CC
        _list?.Enable();                                                     // FUN_0214FE78
        _step = null;                                                        // → FUN_02161984
    }

    /// <summary>FUN_02161840(list, work, event, arg, entry).</summary>
    public bool ListEvent(int ev, int arg, KomaRecord? entry)
    {
        if (ev == 0)
        {
            if (arg == 1) EnterEdit();
            return true;
        }
        if (ev == 2)
        {
            _entry = entry;                                                  // +0x14
            _selected = entry?.Id ?? _selected;                              // +0x40 = *entry
            EnterEdit();
            return true;
        }
        return false;
    }

    /// <summary>FUN_02161B44 → FUN_02161B74.</summary>
    private void EnterEdit()
    {
        if (_list is null) return;
        _list.Close();                                                       // FUN_0214FE1C
        _step = () =>
        {
            if (_list is { Closed: false }) return;                          // FUN_0214FE4C
            if (_list is not null)
            {
                _list.StoreState(_game.Globals.Session);                     // FUN_021539E8(list, FUN_02070684())
                _list = null;                                                // FUN_0214FA38
                _panels = null;
            }
            _editor = new KomaEdit(_game, Deck, _game.Globals.Session.EditorStock, _cell, tutorial: true);   // KomaEdit_Create
            _editor.SetCallback(EditEvent);                                  // FUN_02159088(edit, FUN_021618B4, work)
            _editor.Hold(_entry);                                            // FUN_0215A6A8(edit, +0x14, −0x10, 0)
            _entry = null;
            _game.Fade2.Reset(main: false);                                  // FUN_02073800
            _game.Platform.Sound.PlayEffect(0x78, 6);
            _step = null;                                                    // FUN_02161C48 → FUN_02161984
        };
    }

    /// <summary>FUN_021618B4(edit, work, event, arg): event 0 arg 1 / 4 → FUN_02159108 (close), one frame, task
    /// FUN_02161C60; arg 2 returns 1; everything else returns 0. KomaEdit discards the result.</summary>
    public int EditEvent(int ev, int arg, DeckNode? node, KomaRecord? record)
    {
        if (ev != 0) return 0;
        if (arg == 2) return 1;
        if (arg is 1 or 4)
        {
            _editor!.Close();                                                // FUN_02159108
            int frames = 1;                                                  // DAT_020A0E18
            _step = () => { if (--frames < 0) LeaveEdit(); };
        }
        return 0;
    }

    /// <summary>FUN_02161C60 → FUN_02161D40.</summary>
    private void LeaveEdit()
    {
        if (_editor is not { Closed: true } edit) return;                    // FUN_02159180
        edit.TransferStock(_game.Globals.Session.EditorStock);               // FUN_0215B0FC(edit, FUN_02070690())
        _cell = edit.Cell;                                                   // FUN_02159434(edit, +0x4C, +0x4D)
        _editor = null;                                                      // FUN_02158E20
        _game.Fade2.Start(0xF, 0);                                           // FUN_02073EF0(0xF, 0)
        int frames = 2;                                                      // DAT_020A0E18 twice
        _step = () =>
        {
            if (--frames > 0) return;
            OpenList(_selected, fadeIn: true);                               // KomaList_Create(0, deck, +0x40, …, 1)
            _step = () => { _list?.Enable(); _step = null; };                // FUN_02161D40: FUN_0214FE78
        };
    }

    /// <summary>FUN_0216163C.</summary>
    private bool Event(int code, int arg)
    {
        switch (code)
        {
            case 0:
                if ((_game.Platform.Input.Trigger & PadButtons.A) == 0)
                {
                    _next.Visible = true;
                    return true;
                }
                _next.Visible = false;
                _game.Platform.Sound.PlayEffect(0x78, 7);
                return false;
            case 1: _arrowAwake = true; _arrow.Visible = true; break;
            case 2: _arrowAwake = false; _arrow.Visible = false; break;
            case 3: _arrowPos.X = arg; break;
            case 4: _arrowPos.Y = arg; break;
            case 5: _arrow.FlippedV = arg != 0; break;
        }
        return false;
    }

    /// <summary>FUN_021617B8.</summary>
    private void Message(byte[] text)
    {
        MessageCount++;
        int p = 0;
        for (int line = 0; line < 3; line++)
        {
            var buf = new List<byte>();
            while (p < text.Length && text[p] != 0)
            {
                buf.Add(text[p]);
                if (p + 1 < text.Length && text[p + 1] == (byte)'\n') { p += 2; break; }
                p++;
            }
            Info.SetLine(line, buf.ToArray());                               // func_0x021BD7C0(info, line, text)
        }
    }

    /// <summary>FUN_0216181C.</summary>
    private void End()
    {
        AlWidgetState.InputLockAll = true;                                   // func_0x021B65BC
        _step = () =>                                                        // FUN_02161988
        {
            _game.Fade.Start(FadeKind.ToBlack, 1);                           // FUN_02073EBC(3, 1)
            _step = Cleanup;
        };
    }

    /// <summary>FUN_021619B0.</summary>
    private void Cleanup()
    {
        if (!_game.Fade.Step()) return;
        var g = _game.Globals;
        var stage = g.Stage.Raw;
        stage[8] = 1;                                                        // 0x020AFEE4
        stage[0x4C] = 0;                                                     // 0x020AFF28
        int count = (sbyte)stage[0x4B];                                      // 0x020AFF27
        byte missions = g.Save.Image.Data[0x3DCC + g.Save.CurrentMission];   // 0x020B4084[0x020B4114]
        for (int i = 0; i < count; i++)
        {
            int bit = i < 32 ? 1 << i : 0;
            if ((missions & bit) != 0) continue;
            if (0x4D + i >= stage.Length)
            {
                _game.Halt($"DeckMakeTutorial FUN_021619B0: mission {i} reads past the stage block (0x020AFF29 + {i})");
                return;
            }
            if (stage[0x4D + i] == 0) stage[0x4C] = (byte)(stage[0x4C] | bit);
        }
        stage[0x12] = 0xC;                                                   // 0x020AFEEE
        _editor = null;                                                      // FUN_02158E20
        _list = null;                                                        // FUN_0214FA38
        _panels = null;
        Script.Destroy();                                                    // FUN_0206BAC8
        g.Save.SetProgressFlags(4, true);                                    // FUN_0207120C(4, 1)
        g.Save.SetProgressFlags(0x10, true);                                 // FUN_0207120C(0x10, 1)
        _game.Platform.Sound.ReleaseSceneSoundData();                        // FUN_020735E4
        AlWidgetState.InputLockAll = false;                                  // func_0x021B65CC
        _step = null;
        Finished = true;
    }

    private void Draw()
    {
        var p = _game.Platform;
        Info.Draw(p.TopScreen);
        _next.Draw(p.TopScreen, 232, 180);
        if (_editor is { } edit) edit.Draw(p.BottomScreen);
        else
        {
            p.BottomScreen.Clear(0xFF000000);
            if (_listBg is { } bg && _list is { } list) list.DrawRowsBackground(bg, p.BottomScreen);
            _list?.Draw(p.BottomScreen, _panels?.Mode == 0);
            _panels?.Draw(p.BottomScreen);
            if (_game.Fade2.Sub is { Mask: 0x3F } sub) LayerFade.Shade(p.BottomScreen, sub.Value);   // kinds 0xF / 0x10
        }
        _arrow.Draw(p.BottomScreen, _arrowPos.X, _arrowPos.Y);
    }
}
