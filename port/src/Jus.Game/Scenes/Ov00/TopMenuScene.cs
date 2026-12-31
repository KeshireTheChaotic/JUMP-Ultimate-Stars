using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov00;

/// <summary>Scene 3, TopMenu.cpp (overlay 0): TopMenu_Add 0x02153CFC (reached through
/// jus_Scene03_Create with the remembered cursor, director +0x10).
///
/// TopMenu swaps the screens: FUN_02043264(1) clears POWCNT1 bit 15, so the main engine (the
/// 0x0203B414 layers and display 0x0203B404, where the menu lives) drives the bottom touch screen.
///
/// Translated: background maps top_bg01 (BG2) / top_bg00 (BG3, 64x64) with top_bg00.bin; the eight
/// buttons from the table at 0x0216003C (position, resource 0x50000C+i, unlock check, links), their
/// labels (resource + 0xC, 20 px below); locked items (flag checks 0x02153CC4: progress 0x10,
/// 0x02153CE0: 0x20) show resource 0x50000C+alt and only buzz (0x02155C54: SE 0x78/2); the focus
/// pulse (jus_TagIPCT "Scale" 1.0 ↔ 0x111E over 30 frames, ping-pong, started on focus 0x02155A24 and
/// stopped on 0x02155B28); d-pad moves along the links (up/down: +0xC, left: +0xD, right: +0xE);
/// A selects (0x02155B94: SE 0x78/0), a touch on an item focuses it and selects it when it has the focus
/// (FUN_021B6FE4, defaults); B → result 8 (0x02155C00: SE 0x78/1); fades; exit code
/// = cursor (+0x7C, cleanup 0x0215512C).
/// Menu group +0x30 (child of the root +0x2C, +0x140 = 4): vfunc 0x148(0x10) shows the buttons 4 frames apart, each growing
/// with its motion 0x500000+i (FUN_021B4034(resource − 0xC)); its own "show" motion lasts 60 frames. When the last button has
/// arrived (its flag-0x10 end handler 0x02155C8C) the labels' parent +0x5C becomes visible.
/// Focus skin 0x021556C8: sprite 0x500024 over the focused button's rim (0x02155800: SE 0x78/3 when it moves), its own pulse, glow
/// CommonPaletteAnime(0x500000's palette, 0x22, 0xE, kind 5) to 0x8DF in 30 steps.
/// Top screen: CommonInfo_Create(0, −1, 1, −1), +0x60; message 0x02161098[item, or alt when locked] (FUN_02155C68).
/// Back button: widget 0x510000 (Common/button.aar) at (255, 191), touch box (−48, −16)–(0, 0), same as B;
/// pressed motion 0x510001 (literal 0x02154CCC).
/// The deck's characters and name (<see cref="TopMenuChara"/>, TopMenu_CharaCreate 0x02155CB4, created last)
/// and the top_jp button 0x530000 (record 0x02160024 {240, 160, 0x530000}, draw priority 0x60, collision
/// 0xD000; pressed motion 0x530001 (literal 0x02154CA8); start-of-press handler 0x02155C30 = SE 0x78/0 +
/// FUN_02156180 = a change of deck/characters; end handler 0x02155B74 = SetState(1) on the menu group. The button never
/// takes the focus (+0xAB = 0), so the group normally still has it). Galaxy objects 0x520000–0x520003 (FUN_02155334, display 0x0203B404, glow
/// galaxy_obj.bin) orbit as children of one parent widget.
/// Planes: BG0 (display 0x0203B404, 3D: galaxy objects and menu) has priority 2, BG2 top_bg01 1 and BG3 top_bg00 3
/// (0x02153DF0-0x02153FAC); the widgets on display 0x0203B3E4 (back, top_jp, characters, deck name) are OBJs with
/// priority 1 (DrawPrio 0x60 / 0x61 &gt;&gt; 6), so they are in front of both.
/// Galaxy announcement (end of TopMenu_Add, with progress flag 8): Secret_Create (bin/secret.bin, 8-byte entries
/// {s16 kind, u16 value, u16 id}); for entries 6..10 FUN_02075A0C gives an id when kind 1 and the current save
/// record's u16 +6 (FUN_020727AC) ≥ value (kind 0 never does). A galaxy id whose save bit +0xA70 is clear gets
/// it set (FUN_02071750: autosave request, dirty word) and is announced (+0x84 = 1, name copied to +0x85) when
/// one of its missions (galaxy → planets → stages → missions of jgalaxy.bin) has +0xB &gt; 5, save +0x3DCC bit
/// 0x20 clear, koma +0x76 ≠ −1 and that koma not owned (save +0x8F4). Then the menu group is not shown at
/// once (vfunc 0x148(0x10) skipped); after the fade, task 0x0215500C switches to 0x0215505C: input locked,
/// CommonWindow message 0xC with the galaxy name (FUN_021BAC78), SE 0x78/9, wait for FUN_021BAD2C, then the
/// group is focused and shown.</summary>
public sealed class TopMenuScene : ISceneTask
{
    /// <summary>Menu table 0x0216003C: x, y, unlock check, alt, links.</summary>
    private static readonly (int X, int Y, int Flag, int Alt, int UpDown, int Left, int Right)[] Items =
    [
        (36, 50, 0, 0, 4, 3, 1), (92, 50, 0x10, 9, 5, 0, 2), (148, 50, 0, 0, 6, 1, 3), (204, 50, 0x20, 8, 7, 2, 0),
        (36, 102, 0x10, 0xA, 0, 7, 5), (92, 102, 0x10, 0xB, 1, 4, 6), (148, 102, 0, 0, 2, 5, 7), (204, 102, 0, 0, 3, 6, 4),
    ];

    private enum Phase { FadeIn, Announce, Menu, FadeOut }

    private readonly JusGame _game;
    private readonly TileBackground _bg2, _bg3;
    private readonly List<PaletteAnimation> _bgAnims;
    /// <summary>Widget planes: the galaxy objects sit between the two BG maps, the menu above them.</summary>
    private const int GalaxyPlane = 0, MenuPlane = 1, ObjPlane = 2;
    private readonly Stage _stage = new();
    private readonly SpriteWidget[] _buttons = new SpriteWidget[8], _labels = new SpriteWidget[8];
    private Tween? _pulseTween;
    private readonly Widget _menu, _labelGroup;             // +0x30, +0x5C
    private readonly SpriteWidget _skin;
    private readonly Tween _skinPulse;
    private readonly PaletteAnimation _skinGlow;            // +0x64
    private readonly FocusFollow<SpriteWidget> _follow = new();
    private readonly PadRepeat _pad = new();
    /// <summary>+0x60.</summary>
    public CommonInfo Info { get; }
    /// <summary>The on-screen back button: widget 0x510000 from Common/button.aar, record 0x02160030
    /// {x 255, y 191, resource 0x510000}, touch box (−48, −16)–(0, 0) around that anchor, B bound to it
    /// (key 0x20); its handler 0x02155C00 is the B path (SE 0x78/1, result 8).</summary>
    private readonly SpriteWidget _back;
    public const int BackX = 255, BackY = 191;
    /// <summary>top_jp 0x530000 (record 0x02160024).</summary>
    private readonly SpriteWidget _topJp;
    public const int TopJpX = 240, TopJpY = 160;
    /// <summary>TopMenuChara (work +0x74).</summary>
    public TopMenuChara Chara { get; }

    /// <summary>Galaxy objects 0x520000–0x520003 (FUN_02155334, bank 0x520000, draw priority 0xE0) as
    /// children of a parent node on the top_bg00 map; their offsets (20.12) from TopMenu_Add.</summary>
    private static readonly (int X, int Y)[] GalaxyOffsets = [(0x104000, 0xB8000), (0x9F000, 0xEB000), (0x100000, 0x60000), (0xC0000, 0x48000)];
    private readonly SpriteWidget[] _galaxy = new SpriteWidget[4];
    private readonly Widget _galaxyParent;
    private readonly List<PaletteAnimation> _galaxyGlow;
    private int _orbit = 0x2000;                // work +0x80 (TopMenu_Add: piVar6[0x20] = 0x2000)
    private readonly bool[] _unlocked = new bool[8];
    private Phase _phase = Phase.FadeIn;
    /// <summary>+0x84 / +0x85: a galaxy to announce and its name.</summary>
    public bool Announce { get; private set; }
    public byte[]? AnnouncedName { get; private set; }
    private readonly Scenes.Ov05.Ov05MessageWindow _window;      // CommonWindow_Create(0, 1, 1), +0x70
    private int _cursor;                    // +0x7C; 8 = back
    private int _focused;                   // the button that holds the focus skin

    /// <summary>Focus pulse: 1.0 → 0x111E/4096 and back, 15 frames each way (30 frames, flags 0 halve it).</summary>
    public const int PulseHalf = 15;

    public TopMenuScene(JusGame game, int cursor)
    {
        _game = game;
        var p = game.Platform;
        var res = new ResourceManager(p.Assets);
        res.Mount("topmenu/topmenu.aar");
        res.Mount("topmenu/top_button00.aar");
        var bg00 = DsigImage.Load(res, "topmenu/top_bg00.dig");
        _bg2 = new TileBackground(DsigImage.Load(res, "topmenu/top_bg01.dig"), AltmMap.Load(res, "topmenu/top_bg01.atm"));
        _bg3 = new TileBackground(bg00, AltmMap.Load(res, "topmenu/top_bg00.atm"));
        _bgAnims = PaletteAnimation.Load(bg00, res.Read("topmenu/top_bg00.bin"));
        var bank = new DstxBank(res.Read(0x500000, (byte)'@'));
        var motions = new AlmtMotionSet(res.Read(0x500000, (byte)'A'));
        // the focus skin 0x021556C8: its sprite has the buttons' priority 0x80 and is shown after its button, so it covers the rim
        _skin = new SpriteWidget(bank, motions, 0x500024) { Layer = MenuPlane, DrawPrio = 0x80000, Visible = false };
        _skinPulse = _skin.Attach(Tween.Scale(_skin, 0x111E, 2 * PulseHalf, 0, repeat: true, from: 0x1000));
        _skinGlow = new PaletteAnimation(bank.Texture, 0x22, 0xE, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };
        // the menu group: its "Disp" motions 0 (keys at 0 and 0x3C) and 1 (key at 0) only give the states their length
        _menu = _stage.Add(new Widget { IsGroup = true, ChildDelay = 4 });
        var show = new DynamicMotionSet();
        _menu.DynamicMotions = show;
        show.AddPositionKey(_menu, 0);
        show.AddPositionKey(_menu, 0x3C);
        show.SetId(0);
        show.NewMotion();
        show.AddPositionKey(_menu, 0);
        show.SetId(1);
        _menu.State.SetShowMotion(0);                                              // FUN_021B4034
        _menu.State.SetStateMotion(3, 1);                                          // FUN_021B3FB0
        _menu.State.SetPressedMotion(1);                                           // FUN_021B3FC4
        _menu.State.SetState(_menu, 1);                                            // the first child of the root group: 0x021B7A58
        // the skin is a child of the focused button (transform parent +0x18): the ring's size is the product of both pulses
        _stage.Add(new Widget { OnUpdate = w =>
        {
            var b = _buttons[_focused];
            (w.X, w.Y, w.Scale, _skin.Visible) = (b.X, b.Y, b.Scale, b.Visible);
        } }).Add(_skin);
        _labelGroup = _stage.Add(new Widget { Visible = false });                  // vfunc 0xD8(0)
        uint flags = game.Globals.Save.ProgressFlags;
        for (int i = 0; i < 8; i++)
        {
            int index = i;
            var it = Items[i];
            _unlocked[i] = it.Flag == 0 || (flags & (uint)it.Flag) != 0;
            int id = 0x50000C + (_unlocked[i] ? i : it.Alt);
            // ALCollision box 0x18000 (radius 24) around each button (func 0x021B0F78); not visible before its show message
            var b = _menu.Add(new SpriteWidget(bank, motions, id) { Layer = MenuPlane, DrawPrio = 0x80000, TouchRadius = 24 /* FUN_02153CFC */, Visible = false });
            b.SetPixelPosition(it.X, it.Y);
            // 0x021B7A58 while the button is created: the group's first child gets the focus, all get the active flag. The handlers
            // come later, so item 0 has the focus without its pulse until the focus comes back to it.
            if (i == 0) b.State.SetState(b, 1);
            b.State.SetState(b, 2);
            b.State.SetIdleMotion(id);                                             // ALWidgetImp::Create 0x021554FC
            b.State.SetStateMotion(3, id);
            b.State.SetTouchMotion(id - 0xC);                                      // FUN_021B4034
            b.State.SetPressedMotion(id);                                          // FUN_021B3FC4
            b.State.OnStart(4, _unlocked[i] ? Select : Buzz);                      // 0x02155B94 / 0x02155C54
            b.State.OnFocus = () => FocusIn(index);                                // +0xDC = 0x02155A24
            b.State.OnBlur = () => FocusOut(index);                                // +0xE0 = 0x02155B28
            _buttons[i] = b;
            _labels[i] = _labelGroup.Add(new SpriteWidget(bank, motions, id + 0xC) { Layer = MenuPlane, DrawPrio = 0x20000 });
            _labels[i].SetPixelPosition(it.X, it.Y + 20);
        }
        _buttons[7].State.OnEnd(0x10, () => _labelGroup.Visible = true);           // 0x02155C8C
        res.Mount("topmenu/galaxy_obj.aar");                                       // nested in topmenu.aar
        var gBank = new DstxBank(res.Read(0x520000, (byte)'@'));
        var gMotions = new AlmtMotionSet(res.Read(0x520000, (byte)'A'));
        // the parent node (draw priority 0xE0) moves along the orbit in its update callback 0x02155890
        _galaxyParent = _stage.Add(new Widget { Layer = GalaxyPlane, DrawPrio = 0xE0000, OnUpdate = OrbitStep });
        PlaceGalaxy();
        for (int i = 0; i < 4; i++)
        {
            _galaxy[i] = _galaxyParent.Add(new SpriteWidget(gBank, gMotions, 0x520000 + i)
                { Layer = GalaxyPlane, DrawPrio = 0xE0000, Alpha = i < 2 ? 0xB33 : 0x1000 });   // FUN_02151054(0xB33) on the first two
            _galaxy[i].X = GalaxyOffsets[i].X;
            _galaxy[i].Y = GalaxyOffsets[i].Y;
        }
        _galaxyGlow = PaletteAnimation.Load(gBank.Texture, res.Read("topmenu/galaxy_obj.bin"));
        res.Mount("Common/button.aar");
        _back = _stage.Add(new SpriteWidget(new DstxBank(res.Read(0x510000, (byte)'@')), new AlmtMotionSet(res.Read(0x510000, (byte)'A')), 0x510000)
            { Layer = ObjPlane, DrawPrio = 0x61000, TouchBox = (-48, -16, 0, 0) });   // ALWidgetImp::Create(.., 0x61, 0x510000)
        _back.SetPixelPosition(BackX, BackY);
        // TopMenu_Add: states 4..7 → 0x510001 (FUN_021B3FC4), 0x10.. → 0x510000 (FUN_021B4034), +0xB1 = 1,
        // key B (FUN_021B77A8), flag-4-cleared handler 0x02155C00 (FUN_021B6760)
        _back.State.SetIdleMotion(0x510000);                                       // ALWidgetImp::Create 0x021554FC
        _back.State.SetStateMotion(3, 0x510000);
        _back.State.SetPressedMotion(0x510001);
        _back.State.SetTouchMotion(0x510000);
        _back.State.LockAllOnPress = true;
        _back.State.OnEnd(4, BackDone);
        res.Mount("topmenu/top_jp.aar");                                          // 4th of the five archives (table 0x02161084)
        // top_jp: ALWidgetImp::Create(work, 0x530000, &0x02160024, group +0x2C, display 0x0203B3E4, 0x60, 0x530000);
        // ALCollision 0xD000 like the buttons' 0x18000 (±24) → ±13
        _topJp = _stage.Add(new SpriteWidget(new DstxBank(res.Read(0x530000, (byte)'@')), new AlmtMotionSet(res.Read(0x530000, (byte)'A')), 0x530000)
            { Layer = ObjPlane, DrawPrio = 0x60000, TouchRadius = 13 });
        _topJp.SetPixelPosition(TopJpX, TopJpY);
        _topJp.State.SetTouchMotion(0x530000);                                    // FUN_021B4034(record +8)
        _topJp.State.SetPressedMotion(0x530001);                                  // FUN_021B3FC4(0x530001)
        _topJp.State.OnStart(4, TopJpPressed);                                    // FUN_021B65E8(4, 0x02155C30)
        _topJp.State.OnEnd(4, () => _menu.State.SetState(_menu, 1));              // FUN_021B6760(4, 0x02155B74)
        Info = new CommonInfo(game, 0);                                           // CommonInfo_Create(0, -1, 1, -1)
        _cursor = _focused = Math.Clamp(cursor, 0, 7);
        game.PlayMusic(2, 0);                                                     // FUN_020734e0(2), FUN_0207361c(2, 0)
        game.Fade.Start(FadeKind.FromBlack, 1);                                   // FUN_02073ebc(2, 1)
        _window = new Scenes.Ov05.Ov05MessageWindow(game, CommWinMessages.Load(p.Assets), AlftFont.Load(p.Assets, "font/jskfont.aft"));
        if ((game.Globals.Save.ProgressFlags & 8) != 0) CheckGalaxies(res);
        if (!Announce) _menu.State.SetState(_menu, 0x10);
        _buttons[_cursor].State.SetState(_buttons[_cursor], 1);
        ShowHelp(_cursor);                                                         // FUN_02155C68
        _follow.Request(_buttons[_cursor]);
        Chara = new TopMenuChara(game, _stage, ObjPlane, res);                    // TopMenu_CharaCreate (last in TopMenu_Add)
    }

    public bool Finished { get; private set; }
    public int Cursor => _cursor;
    public double FocusScale => _buttons[_cursor].Scale / 4096.0;
    /// <summary>Which buttons are on the screen, and whether the labels are (for tests).</summary>
    public (int Buttons, bool Labels) Shown => (_buttons.Count(b => b.Visible), _labelGroup.Visible);

    public void Update()
    {
        if (Finished) return;
        foreach (var a in _bgAnims) a.Update();
        switch (_phase)
        {
            case Phase.FadeIn:
                if (_game.Fade.Step())                                    // task 0x0215500C
                {
                    if (!Announce) _phase = Phase.Menu;
                    else
                    {
                        _phase = Phase.Announce;                          // task 0x0215505C
                        _window.Show(0xC, AnnouncedName!);                // FUN_021BAC78(window, 0xC, +0x85, 0…)
                        _game.Platform.Sound.PlayEffect(0x78, 9);
                    }
                }
                break;
            case Phase.Announce:
                _window.Update();
                if (_window.Closed)                                       // FUN_021BAD2C, then unlock + focus
                {
                    _menu.State.SetState(_menu, 1);
                    _menu.State.SetState(_menu, 0x10);
                    _phase = Phase.Menu;
                }
                break;
            case Phase.Menu:
                HandleInput();
                break;
            case Phase.FadeOut:
                if (_game.Fade.Step())
                {
                    _game.Platform.Sound.ReleaseSceneSoundData();                         // FUN_020735e4
                    _game.Globals.Director.ExitCode = _cursor;                    // DAT_020afcb8 = +0x7C
                    Finished = true;
                }
                break;
        }
        Chara.Update();
        _follow.Update(FollowFocus);
        _stage.Update();
        _skinGlow.Update();
        foreach (var a in _galaxyGlow) a.Update();
        Info.Update();
        Draw();
    }

    /// <summary>The pad messages as in J Arena's menu (<see cref="Ov03.JArenaTopMenu"/>): B's shortcut and the links (up, down, left,
    /// right: vfunc 0x160 in that order) on trigger | repeat, A on the trigger.</summary>
    private void HandleInput()
    {
        if (AlWidgetState.InputLockAll) return;                       // FUN_021B712C: DAT_021D5160 = −1 blocks widget input
        var input = _game.Platform.Input;
        uint trg = (uint)input.Trigger, trgOrRepeat = trg | _pad.Update((uint)input.Held);
        if (input.TouchTrigger)
        {
            var obj = _stage.HitTest(input.TouchX, input.TouchY, ObjPlane);
            if (obj == _back) { Back(); return; }
            if (obj == _topJp) { _topJp.State.SetState(_topJp, 4); return; }
            if (_stage.HitTest(input.TouchX, input.TouchY, MenuPlane) is SpriteWidget hit && Array.IndexOf(_buttons, hit) is >= 0 and var i)
            {
                hit.State.SetState(hit, i == _cursor ? 4 : 1);         // FUN_021B6FE4: the focused one is pressed
                return;
            }
        }
        if ((trg & 0x20) != 0) { Back(); return; }                    // B (widget 0x510000, key 0x20; 0x021B54C4: no repeat)
        var it = Items[_cursor];
        int next = (trgOrRepeat & 0x3) != 0 ? it.UpDown : (trgOrRepeat & 0x8) != 0 ? it.Left : (trgOrRepeat & 0x4) != 0 ? it.Right : _cursor;
        if (next != _cursor) _buttons[next].State.SetState(_buttons[next], 1);
        else if ((trg & 0x10) != 0) _buttons[_cursor].State.SetState(_buttons[_cursor], 4);   // A
    }

    /// <summary>The back widget pressed (touch or B): vfunc 0x15C = FUN_021B6244 → SetState(4) (FUN_021B59A4)
    /// starts 0x510001 and, with +0xB1 set, locks widget input (DAT_021D5160 = −1). The widget update
    /// 0x021B54C4 clears flag 4 once that motion has ended, which runs 0x02155C00 (<see cref="BackDone"/>).</summary>
    private void Back() => _back.State.SetState(_back, 4);

    /// <summary>0x02155C00: unlock widget input (FUN_021B65CC), SE 0x78/1, result 8, leave (FUN_02155BB8).</summary>
    private void BackDone()
    {
        AlWidgetState.InputLockAll = false;
        _game.Platform.Sound.PlayEffect(0x78, 1);
        _cursor = 8;
        Leave();
    }

    /// <summary>The galaxy check at the end of TopMenu_Add (see the class notes).</summary>
    private void CheckGalaxies(ResourceManager res)
    {
        var save = _game.Globals.Save;
        var data = save.Image.Data;
        var secret = res.Read("bin/secret.bin");                                  // Secret_Create 0x020758F4
        int rec = SaveImage.RecordsOffset + save.Image.Record * SaveImage.RecordSize;
        int recordValue = BitConverter.ToUInt16(data, rec + 6);                  // FUN_020727AC
        for (int i = 6; i <= 10; i++)
        {
            // FUN_02075A0C(secret, i, &id)
            if (i * 8 + 6 > secret.Length) break;
            short kind = BitConverter.ToInt16(secret, i * 8);
            if (kind != 1 || recordValue < BitConverter.ToUInt16(secret, i * 8 + 2)) continue;
            int id = BitConverter.ToUInt16(secret, i * 8 + 4);
            int word = 0xA70 + (id >> 5) * 4;
            uint bit = 1u << (id & 31);
            uint cur = BitConverter.ToUInt32(data, word);
            if ((cur & bit) != 0) continue;
            BitConverter.TryWriteBytes(data.AsSpan(word), cur | bit);              // FUN_02071750
            save.AutoSaveRequested = true;
            save.Dirty.Add((word, 4));
            res.Mount("jgalaxy/jgalaxy.aar");
            var bin = res.Read("jgalaxy/jgalaxy.bin");
            var g = new JGalaxyData(bin);
            if (id >= g.Galaxies.Count) continue;
            bool found = false;
            foreach (int pl in g.Galaxies[id].Planets)
            {
                foreach (int st in g.Planets[pl].Stages)
                    foreach (int m in g.Stages[st].Missions)
                    {
                        var mr = g.Missions[m].Raw;
                        int koma = BitConverter.ToInt16(mr, 0x76);
                        if (mr[0xB] > 5 && (data[0x3DCC + m] & 0x20) == 0 && koma != -1 && !save.KomaOwned(koma)) { found = true; break; }
                    }
                if (found) break;
            }
            if (!found) continue;
            int gOff = BitConverter.ToInt32(bin, 8) + id * 0x3C;                   // galaxy record +0: the name
            int len = Array.IndexOf(bin, (byte)0, gOff) - gOff;
            AnnouncedName = bin.AsSpan(gOff, Math.Clamp(len, 0, 0x2C)).ToArray();   // thunk_FUN_0207400C(+0x85, galaxy)
            Announce = true;                                                         // +0x84 = 1
            break;
        }
    }

    /// <summary>0x02155C30: SE 0x78/0, FUN_02156180 on the characters (work +0x74).</summary>
    private void TopJpPressed()
    {
        _game.Platform.Sound.PlayEffect(0x78, 0);
        Chara.RequestChange();
    }

    /// <summary>0x02155A24: +0x7C and the help message (FUN_02155C68), the pulse from its start; the skin asks to follow
    /// (<see cref="FocusFollow{T}"/>).</summary>
    private void FocusIn(int index)
    {
        ShowHelp(index);
        StartPulse();
        _follow.Request(_buttons[index]);
    }

    private void ShowHelp(int index)
    {
        _cursor = _focused = index;
        try { if (_game.Tables is { } t) Info.Show(BitConverter.ToInt32(t.ReadRange(0x02161098 + (uint)(_unlocked[index] ? index : Items[index].Alt) * 4, 4))); }
        catch (KeyNotFoundException) { _game.Platform.Log("TopMenu: message table ov00 0x02161098 not exported (re-run jus extract)"); }
    }

    /// <summary>0x02155B28: scale 1.0, the pulse stops.</summary>
    private void FocusOut(int index)
    {
        if (_pulseTween is { } t)
        {
            t.Stop();
            _buttons[index].Detach(t);
            _pulseTween = null;
        }
        _buttons[index].Scale = 0x1000;
    }

    /// <summary>0x02155800: the skin goes to the focused button, with SE 0x78/3 unless it is its first time.</summary>
    private void FollowFocus(SpriteWidget button, bool jump)
    {
        if (!jump) _game.Platform.Sound.PlayEffect(0x78, 3);
    }

    /// <summary>Focus pulse: a jus_TagIPCT "Scale" controller 1.0 → 0x111E, 30 frames, flags 0 (halved to
    /// 15, ping-pong), repeating; time runs 1..15, then 14..0, evaluated after each step with 'LI'.</summary>
    private void StartPulse()
    {
        FocusOut(_cursor);
        var b = _buttons[_cursor];
        _pulseTween = b.Attach(Tween.Scale(b, 0x111E, 2 * PulseHalf, 0, repeat: true, from: 0x1000));
        _skinPulse.Restart();                                          // the ring's controller, FUN_02013AEC
    }

    /// <summary>0x02155C54: locked.</summary>
    private void Buzz() => _game.Platform.Sound.PlayEffect(0x78, 2);

    /// <summary>0x02155B94.</summary>
    private void Select()
    {
        _game.Platform.Sound.PlayEffect(0x78, 0);
        Leave();
    }

    /// <summary>FUN_02155bb8: fade to black, then the cleanup task 0x0215512C.</summary>
    private void Leave()
    {
        _game.Fade.Start(FadeKind.ToBlack, 1);
        _phase = Phase.FadeOut;
    }

    /// <summary>The galaxy parent's position, 0x02155890 (single-precision soft-float, CodeWarrior
    /// float→int truncates): θ = trunc(float(2·counter)·π / 65536 · 4096) (20.12 radians),
    /// y = FX_Mul(100, cos θ) − 96 (FUN_02009838 = cos), x = trunc(float(FX_Mul(−100, sin θ))·0.6) − 64
    /// (FUN_02009C54 = sin). (Corrected 2026-11-10: the two were swapped at first.)</summary>
    public static (int X, int Y) GalaxyParent(int counter)
    {
        int theta = LinearInterpolator.AngleToRadians(counter);
        int y = LinearInterpolator.FxMul(100 << 12, LinearInterpolator.CosFx(theta)) - 0x60000;
        int x = (int)((float)LinearInterpolator.FxMul(-100 << 12, LinearInterpolator.SinFx(theta)) * 0.6f) - 0x40000;
        return (x, y);
    }

    private void OrbitStep(Widget _)
    {
        _orbit += 0x1B;
        if (_orbit > 0x10000) _orbit -= 0x10000;
        PlaceGalaxy();
    }

    private void PlaceGalaxy()
    {
        var (px, py) = GalaxyParent(_orbit);
        _galaxyParent.X = px;
        _galaxyParent.Y = py;
    }

    private void Draw()
    {
        var p = _game.Platform;
        // screens swapped: the main engine (menu) is on the bottom screen
        var menu = p.BottomScreen;
        menu.Clear(0xFF000000);
        // BG3, priority 3: top_bg00 hangs on the galaxies' node (FUN_0214F3E0(+0x20, +0x28): vfunc 0xD4, transform parent)
        _bg3.DrawAt(menu, _galaxyParent.X >> 12, _galaxyParent.Y >> 12);
        _stage.Draw(menu, GalaxyPlane);                  // BG0 = 3D, priority 2 (DrawPrio 0xE0)
        _stage.Draw(menu, MenuPlane);                    // the same layer (0x80 / 0x20)
        _bg2.DrawAt(menu, 0, 0);                         // BG2, priority 1: the frame covers the menu's 3D objects
        _stage.Draw(menu, ObjPlane);                     // OBJs 0x60 / 0x61: priority 1, in front of BG2
        if (_phase == Phase.Announce) _window.Draw(menu);
        Info.Draw(p.TopScreen);
    }
}
