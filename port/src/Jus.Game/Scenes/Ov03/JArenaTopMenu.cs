using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov03;

/// <summary>
/// J Arena job 0, the J Arena menu: <c>JArenaTopMenu::JATopMenu_Add</c> 0x0214D958 (JArenaTopMenu.cpp,
/// work 0x6C). Four items — Ranking tournament, J-Galaxy missions (score attack), vs. AI, training (help
/// texts 0x29–0x2C) — leading to jobs 1–4 (byte table 0x0215D444 = index + 1) and a back button.
///
/// Screens: FUN_02043264(1) swaps them, so the main engine (the menu: layers 0x0203B414, displays
/// 0x0203B404 3D / 0x0203B3E4 OBJ) is the bottom touch screen and the sub engine (the CommonInfo panel) the
/// top one.
///
/// Translated:
/// - Main BG1 = Info/bg (FUN_0214D3A8, tables 0x0215DB3C/0x0215DB34; priority 3), scrolled by the widget
///   +0x4C's update 0x0214ED44 (position (n/4, −n/4), n = +0x68 + 1 per frame); BG2 = JArena/arena_top
///   (priority 2, 512×256) in widget +0x48 with a "Position" track 0 → (256, 0), 8 → (0, 0), 'LI'.
/// - Archives (0x0215DB44): JArena/arena_top_jp.aar (0x800000), JArena/arena_top_obj.aar (0x810000),
///   Common/button.aar (0x510000), all inside JArena/JArena.aar (mounted by JArena_AddJob).
/// - Widgets (3D display unless noted; DrawPrio in brackets):
///   band 0x810000 at (128, 0) [0x81]; back button 0x510000 (OBJ display, (256, 192), [0xA0], key B, states
///   4–7 = 0x510001); four items 0x810005 + i at (184, 48 + 32·i) [0x86], each with a "Position" track
///   (344, y) → (184, y) over 8 frames ('LI'), linked in a ring (up = previous, down = next, vfunc 0x160);
///   three title sprites 0x800000 at (64, 106) [0x84/0x83/0x82], motion 2k+1, appear motion 2k
///   (FUN_02023894 at creation); the focus skin (0x0214EC20, 0x810002 [0x85], at (384, 256) until it follows
///   the focused item: 0x0214ECCC, child at (0, 1)).
/// - Appear chain: at the end of Add, group +0x28 (0x102) gets event 0x10, so arena_top slides in; its end
///   handler 0x0214E9EC posts 0x10 to the title group +0x2C and the item group +0x24: the items slide in,
///   and each item's start handler 0x0214EA7C focuses the remembered cursor (+1 = JArena +0x1D). The item
///   group's end handler 0x0214EA48 gives the group focus (input on).
/// - Focus (event 1, 0x0214ED04 → 0x0214ED1C): CommonInfo message 0x29 + item (table 0x0215D448).
/// - SE table (JArena_AddJob → 0x021B7260, played through the hook FUN_0214D1B0): Up/Down/Left/Right and
///   list touch = SE 0x78/3, A none, B 0x78/1.
/// - Decide an item (event 4): start 0x0214EAB0 = SE 0x78/0 + input lock (0x021B65BC); end 0x0214EAC8:
///   +0 = next job, +1 = item, groups unfocused, jobs 3/4 reset the battle set-up (FUN_020703D8), fade to
///   black (3, 1), then 0x0214E6EC.
/// - Back (event 4 on the button, B or touch): start 0x0214EB7C = SE 0x78/1 + lock; end 0x0214EB94: +0 =
///   0x20, fade to black, then 0x0214E6EC.
/// - 0x0214E6EC: when the fade is done, FUN_0214D28C(JArena, 0, +0, +1) (see <see cref="JArenaScene.EndJob"/>):
///   job 1 starts in the scene; jobs 2/3/4 and 0x20 leave with exit code next &lt;&lt; 16 | item &lt;&lt; 8.
/// - Fade from black (2, 1) at the end of Add; task 0x0214E6C4 steps it.
///
/// State flow (ALWidget engine, Engine/Widgets.cs <see cref="AlWidgetState"/>), as JATopMenu_Add builds it:
/// - Groups are ALNodeImp containers (vtable 0x021D37B8, <see cref="Widget.IsGroup"/>) whose motion is the
///   null motion DMOT (vtable 0x0209CD90). Its base constructor 0x0201B988 sets the loop bit (+0x32 bit 1)
///   and calls vfunc 0x70 while the base vtable is installed = FUN_02012340 (+0x28 = 1, ended); DMOT's own
///   0x6C/0x70 are empty, so it stays "ended" and "looping": a group never clears 0x10 by itself, but the
///   parent clear in 0x021B54C4 (parent motion ended, no child still with 0x10) does clear it
///   (Engine/Widgets.cs ParentClear: a null motion = DMOT).
/// - End of Add: the arena group +0x28 (0x102) SetState(0x10) → start 0x0214E9DC (+0xA8 = 1), message to its
///   child arena_top (+0x48, show motion 2 = "Position" (256, 0) → (0, 0), keys 0/8, 'LI'). When that ends,
///   the parent clear runs the end handler 0x0214E9EC: +0xA8 = 0, SetState(0x10) on the title group +0x2C
///   and the item group +0x24.
/// - Item group (+0x140 = 4: items get the message 0, 4, 8, 12 frames apart): start 0x0214EA38 (+0xA8 = 1);
///   each item's show motion 2 = (x + 0xA0, y) → (x, y) over 8 frames; item start 0x0214EA7C focuses the
///   item whose index is +1; end 0x0214EA48: +0xA8 = 0 and (id 0x101) the group SetState(1).
/// - Title group: the sprites' show motion is 2k (FUN_021B4034), idle 2k + 1 (FUN_021B3F78); 0x0214EA48 on
///   id 0x103 only clears +0xA8.
/// - Input (FUN_021B712C): none while the widget or an ancestor has +0xA8 set or the input lock
///   (DAT_021D5160, FUN_021B65BC/CC) is on. The back button has key B (FUN_021B77A8(0x20), +0xAA = 1), so B
///   presses it (vfunc 0x15C = 0x021B6244 → SetState(4)). Items: FUN_021B74BC on the focused item (focus
///   chain 0x021B7ED0) follows the vfunc-0x160 links (0x021B62DC stores {mask, target}; masks 1 = Up, 2 = Down)
///   on the trigger|repeat message and presses with the decide mask 0x10 (A, DAT_021D28E8) on the trigger
///   message (see <see cref="HandleInput"/>; traced with the ov07 menu, CommuMenuTopPage).
/// - Decide (flag 4): items have no pressed motion, so the update clears 4 once the current (ended) motion
///   is seen; the back button plays 0x510001 (FUN_021B3FC4) and clears 4 when it ends. Start handlers
///   0x0214EAB0 (SE 0x78/0, lock) / 0x0214EB7C (SE 0x78/1, lock); end handlers 0x0214EAC8 / 0x0214EB94: +0 =
///   next job (0x0215D444[item] / 0x20), +1 = item, groups +0x20/+0x24 ClearState(1), jobs 3/4 reset the
///   battle set-up, 4 frames (four DAT_020A0E18 calls), fade to black (3, 1), then 0x0214E6EC.
/// Touch (FUN_021B6FE4, touch-down): the boxes 0x0215DB50 = (-0x40, -0xE)-(0x40, 0xF) and 0x0215DB58 =
/// (-0x30, -0x10)-(0, 0) are filled by the static initializer 0x0215D8A8. The back button is pressed at once (+0xAA); an item
/// takes the focus first and is pressed when it already has it (<see cref="TouchItems"/>).
/// Focus skin glow: palette colours 0x21 / 0x22 of 0x810000 to 0x8DF in 30 steps (CommonPaletteAnime kind 5).
/// </summary>
public sealed class JArenaTopMenu : IJArenaJob
{
    public const int ItemX = 0xB8, ItemY0 = 0x30, ItemStep = 0x20, SlideFrames = 8, SlideOffset = 0xA0;

    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly Stage _stage = new();
    private const int SpritePlane = 0, ObjPlane = 1;
    private readonly TileBackground _bg, _arena;
    private readonly Widget _root, _itemGroup, _titleGroup, _arenaGroup;   // +0x20, +0x24, +0x2C, +0x28
    private readonly Widget _arenaWidget;                                     // +0x48
    private readonly SpriteWidget[] _items = new SpriteWidget[4];
    private readonly SpriteWidget[] _title = new SpriteWidget[3];
    private readonly SpriteWidget _skin, _band, _back;
    private readonly CommonInfo _info;
    private readonly HashSet<Widget> _inputOff = [];                          // +0xA8 set (FUN_021B65D8)
    private bool _fadingIn = true;
    private bool _fadingOut;
    private int _waitFrames = -1;
    private readonly PadRepeat _pad = new();                                  // the pad object's repeat (ctor 0x02028B90)
    private readonly PaletteAnimation _glow;
    private int _scroll;                                                      // +0x68

    /// <summary>+0: the next job (0x21 = none yet).</summary>
    public int NextJob { get; private set; } = 0x21;
    /// <summary>+1: the cursor (item index).</summary>
    public int Cursor { get; private set; }
    /// <summary>The items take keys: the item group is focused and FUN_021B712C lets them through.</summary>
    public bool InputEnabled => (_itemGroup.State.Flags & 1) != 0 && Allowed(_items[0]);
    public CommonInfo Info => _info;
    /// <summary>FUN_0214ED1C: the help message of item <paramref name="item"/> (table 0x0215D448).</summary>
    private void ShowInfo(int item)
    {
        if (JArenaScene.Message(_game, 0x0215D448, item) is >= 0 and var message) _info.Show(message);
    }
    public int ItemGroupFlags => _itemGroup.State.Flags;
    public int ArenaGroupFlags => _arenaGroup.State.Flags;
    public int TitleMotion(int k) => _title[k].MotionId;

    public JArenaTopMenu(JArenaScene host)
    {
        _host = host;
        _game = host.Game;
        Cursor = host.Cursor;                                          // puVar1[1] = JArena +0x1D
        var p = _game.Platform;
        var res = new ResourceManager(p.Assets);
        res.Mount("JArena/JArena.aar");                                // JArena_AddJob: FUN_020101f4("JArena/JArena.aar")
        _bg = new TileBackground(new DsigImage(JArenaScene.ReadAnyCase(res, "Info/bg.dig")), new AltmMap(JArenaScene.ReadAnyCase(res, "Info/bg.atm")));
        _arena = new TileBackground(DsigImage.Load(res, "JArena/arena_top.dig"), AltmMap.Load(res, "JArena/arena_top.atm"));
        res.Mount("JArena/arena_top_jp.aar");
        res.Mount("JArena/arena_top_obj.aar");
        res.Mount("Common/button.aar");
        var jpBank = new DstxBank(res.Read(0x800000, (byte)'@'));
        var jpMotions = new AlmtMotionSet(res.Read(0x800000, (byte)'A'));
        var objBank = new DstxBank(res.Read(0x810000, (byte)'@'));
        var objMotions = new AlmtMotionSet(res.Read(0x810000, (byte)'A'));
        _glow = new PaletteAnimation(objBank.Texture, 0x21, 2, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };

        // group +0x20 (id 0x100): back button, band
        _root = _stage.Add(new Widget { IsGroup = true });
        _back = _root.Add(new SpriteWidget(new DstxBank(res.Read(0x510000, (byte)'@')), new AlmtMotionSet(res.Read(0x510000, (byte)'A')), 0x510000)
            { Layer = ObjPlane, DrawPrio = 0xA0 << 12 });
        _back.SetPixelPosition(0x100, 0xC0);
        _back.SetMotion(0x510000);                                     // FUN_02023894(0x510000)
        _back.State.SetIdleMotion(0x510000);                           // FUN_021B3F78
        _back.State.SetPressedMotion(0x510001);                        // FUN_021B3FC4
        _back.State.OnStart(4, BackStart);                             // 0x0214EB7C
        _back.State.OnEnd(4, BackEnd);                                 // 0x0214EB94
        _band = _root.Add(new SpriteWidget(objBank, objMotions, 0x810000) { Layer = SpritePlane, DrawPrio = 0x81 << 12 });
        _band.SetPixelPosition(0x80, 0);

        _info = new CommonInfo(_game, 1, -1, title: 1);                  // func_0x021bcf1c(1, 1, 1, -1)

        // item group +0x24 (id 0x101, +0x140 = 4)
        _itemGroup = _stage.Add(new Widget { IsGroup = true, ChildDelay = 4 });
        _itemGroup.State.OnStart(0x10, () => _inputOff.Add(_itemGroup));                  // 0x0214EA38
        _itemGroup.State.OnEnd(0x10, () =>                                                // 0x0214EA48
        {
            _inputOff.Remove(_itemGroup);
            _itemGroup.State.SetState(_itemGroup, 1);                                     // id 0x101
        });
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            var it = _itemGroup.Add(new SpriteWidget(objBank, objMotions, 0x810005 + i) { Layer = SpritePlane, DrawPrio = 0x86 << 12 });
            var dm = new DynamicMotionSet();                           // FUN_02023940
            it.DynamicMotions = dm;
            it.SetPixelPosition(ItemX + SlideOffset, ItemYOf(i));
            dm.AddPositionKey(it, 0);                                  // FUN_02023C60(Position, 0)
            it.SetPixelPosition(ItemX, ItemYOf(i));
            dm.AddPositionKey(it, SlideFrames);                        // FUN_02023C60(Position, 8)
            dm.SetCurve(LinearInterpolator.Linear);                    // FUN_02023C80(.., 0x494C)
            dm.SetId(2);                                               // FUN_02023C70(.., 2)
            it.State.SetShowMotion(2);                                 // FUN_021B4034(.., 2)
            it.State.OnStart(1, () => ShowInfo(index)); // 0x0214ED04 → 0x0214ED1C (table 0x0215D448)
            it.State.OnStart(4, ItemStart);                            // 0x0214EAB0
            it.State.OnEnd(4, () => ItemEnd(index));                   // 0x0214EAC8
            it.State.OnStart(0x10, () =>                               // 0x0214EA7C
            {
                if (index == Cursor) it.State.SetState(it, 1);
                else it.State.ClearState(it, 1);
            });
            it.SetPixelPosition(ItemX + SlideOffset, ItemYOf(i));
            _items[i] = it;
            if (index == Cursor) it.State.SetState(it, 1);             // 021B6214(item, 1) at creation
        }

        // title group +0x2C (id 0x103)
        _titleGroup = _stage.Add(new Widget { IsGroup = true });
        _titleGroup.State.OnStart(0x10, () => _inputOff.Add(_titleGroup));                // 0x0214EA38
        _titleGroup.State.OnEnd(0x10, () => _inputOff.Remove(_titleGroup));               // 0x0214EA48 (id ≠ 0x101)
        for (int k = 0; k < 3; k++)
        {
            var t = _titleGroup.Add(new SpriteWidget(jpBank, jpMotions, 0x800000 + 2 * k + 1) { Layer = SpritePlane, DrawPrio = (0x84 - k) << 12 });
            t.SetPixelPosition(0x40, 0x6A);
            t.SetMotion(0x800000 + 2 * k);                             // FUN_02023894(node, 2k | 0x800000, 0)
            t.State.SetIdleMotion(0x800000 + 2 * k + 1);               // FUN_021B3F78
            t.State.SetShowMotion(0x800000 + 2 * k);                   // FUN_021B4034
            _title[k] = t;
        }

        // arena group +0x28 (id 0x102) with arena_top (+0x48)
        _arenaGroup = _stage.Add(new Widget { IsGroup = true });
        _arenaGroup.State.OnStart(0x10, () => _inputOff.Add(_arenaGroup));                // 0x0214E9DC
        _arenaGroup.State.OnEnd(0x10, () =>                                               // 0x0214E9EC
        {
            _inputOff.Remove(_arenaGroup);
            _titleGroup.State.SetState(_titleGroup, 0x10);
            _itemGroup.State.SetState(_itemGroup, 0x10);
        });
        _arenaWidget = _arenaGroup.Add(new Widget());
        var am = new DynamicMotionSet();
        _arenaWidget.DynamicMotions = am;
        _arenaWidget.SetPixelPosition(0x100, 0);
        am.AddPositionKey(_arenaWidget, 0);
        _arenaWidget.SetPixelPosition(0, 0);
        am.AddPositionKey(_arenaWidget, SlideFrames);
        am.SetCurve(LinearInterpolator.Linear);
        am.SetId(2);
        _arenaWidget.State.SetShowMotion(2);
        _arenaWidget.SetPixelPosition(0x100, 0);

        // focus skin 0x0214EC20: 0x810002, priority 0x85, at (0x180, 0x100) until it follows the focus
        _skin = _stage.Add(new SpriteWidget(objBank, objMotions, 0x810002) { Layer = SpritePlane, DrawPrio = 0x85 << 12 });
        _skin.X = 0x180000;
        _skin.Y = 0x100000 + 0x1000;

        if (Cursor < 4) ShowInfo(Cursor);               // FUN_0214ED1C(work, cursor)
        _game.Fade.Start(FadeKind.FromBlack, 1);                       // FUN_02073ebc(2, 1)
        _arenaGroup.State.SetState(_arenaGroup, 0x10);                 // vfunc 0x148(+0x28, 0x10)
    }

    public static int ItemYOf(int i) => ItemY0 + ItemStep * i;

    public (int X, int Y) ItemPosition(int i) => (_items[i].X >> 12, _items[i].Y >> 12);
    public int ArenaX => _arenaWidget.X >> 12;

    /// <summary>FUN_021B712C: no input while the widget or an ancestor has +0xA8 set, or the lock is on.</summary>
    private bool Allowed(Widget w)
    {
        if (AlWidgetState.InputLockAll) return false;
        for (Widget? x = w; x is not null; x = x.Parent) if (_inputOff.Contains(x)) return false;
        return true;
    }

    public void Update()
    {
        if (_fadingIn && !_fadingOut && _game.Fade.Step()) _fadingIn = false;       // task 0x0214E6C4, replaced by 0x0214E6EC
        if (_fadingOut)
        {
            if (_game.Fade.Step())
            {
                AlWidgetState.InputLockAll = false;                    // 0x0214E6EC → FUN_021B65CC
                _host.EndJob(0, NextJob, (sbyte)Cursor);               // 0x0214E6EC → FUN_0214D28C
                return;
            }
        }
        else if (_waitFrames > 0)
        {
            if (--_waitFrames == 0)
            {
                _game.Fade.Start(FadeKind.ToBlack, 1);                 // FUN_02073ebc(3, 1)
                _fadingOut = true;
            }
        }
        else HandleInput();                                            // scene key dispatch before the widget tasks
        _stage.Update();
        FollowFocus();
        _scroll++;                                                     // 0x0214ED44
        _glow.Update();
        _info.Update();
        Draw();
    }

    /// <summary>The pad messages of FUN_02028F98 (0x80000000 = trigger, 0x80000002 = trigger | repeat; repeat after
    /// 0xF frames, then every 4: <see cref="PadRepeat"/>), as the widgets take them:
    /// - the back button's shortcut key B (FUN_021B77A8(0x20), +0xAA = 1): FUN_021B6470 presses it on 0x80000002
    ///   (vfunc 0x15C = 0x021B6244 → SetState(4)), with the SE hook FUN_021B7714;
    /// - the focused item (the focus chain: each container's focused child is its first child with +0x90 bit 0,
    ///   0x021B7ED0) through FUN_021B74BC: on 0x80000002 (+0xA4 = 1, ctor 0x021B4C04) a link whose mask is
    ///   contained in the pad bits moves the focus (links set with vfunc 0x160 = 0x021B62DC(widget, mask, target):
    ///   masks 1 = Up and 2 = Down here, pad layout 0x0203A610), with the SE hook; on 0x80000000 (+0xA5 = 0) the
    ///   decide mask +0xB8 = 0x10 (A, DAT_021D28E8) presses it (vfunc 0x15C → SetState(4)).</summary>
    private void HandleInput()
    {
        var input = _game.Platform.Input;
        uint trg = (uint)input.Trigger;
        uint repeat = _pad.Update((uint)input.Held);                   // FUN_02028F98
        uint trgOrRepeat = trg | repeat;                               // 0x80000002
        if (((trgOrRepeat & 0x20) != 0 || JArenaScene.TouchesButton(input)) && Allowed(_back) && (_back.State.Flags & 4) == 0)
        {
            _game.Platform.Sound.PlayEffect(0x78, 1);                  // SE hook FUN_021B7714 → FUN_0214D1B0: key 0x20
            _back.State.SetState(_back, 4);                            // 0x021B6470 → vfunc 0x15C 0x021B6244
            return;
        }
        if (!InputEnabled) return;
        int focused = Array.FindIndex(_items, it => (it.State.Flags & 1) != 0);
        if (focused < 0) return;
        if (TouchItems(input, focused)) return;
        // FUN_021B74BC: the link table in order of creation (mask 1 = previous, then mask 2 = next)
        if ((trgOrRepeat & 1) != 0) { MoveFocus((focused + 3) % 4); return; }
        if ((trgOrRepeat & 2) != 0) { MoveFocus((focused + 1) % 4); return; }
        if ((trg & 0x10) != 0) _items[focused].State.SetState(_items[focused], 4);
    }

    private bool TouchItems(InputState input, int focused)
    {
        for (int i = 0; i < _items.Length; i++)
        {
            var (x, y) = ItemPosition(i);
            if (!JArenaScene.Touches(input, x, y, (-0x40, -0xE, 0x40, 0xF))) continue;
            if (i == focused) _items[i].State.SetState(_items[i], 4);
            else MoveFocus(i);
            return true;
        }
        return false;
    }

    private void MoveFocus(int to)
    {
        _game.Platform.Sound.PlayEffect(0x78, 3);                      // SE hook: Up/Down → 0x30078
        Cursor = to;
        _items[to].State.SetState(_items[to], 1);                      // the group's other focused child loses 1
    }

    private void FollowFocus()
    {
        int f = Array.FindIndex(_items, it => (it.State.Flags & 1) != 0);
        if (f < 0) return;
        // 0x0214ECCC: the skin follows the focused widget's position; its sprite child sits at (0, 1)
        _skin.X = _items[f].X;
        _skin.Y = _items[f].Y + 0x1000;
    }

    /// <summary>0x0214EAB0: SE 0x78/0, input lock (FUN_021B65BC).</summary>
    private void ItemStart()
    {
        _game.Platform.Sound.PlayEffect(0x78, 0);
        AlWidgetState.InputLockAll = true;
    }

    /// <summary>0x0214EB7C: SE 0x78/1, input lock.</summary>
    private void BackStart()
    {
        _game.Platform.Sound.PlayEffect(0x78, 1);
        AlWidgetState.InputLockAll = true;
    }

    /// <summary>0x0214EAC8.</summary>
    private void ItemEnd(int index)
    {
        NextJob = index + 1;                                           // byte table 0x0215D444
        Cursor = index;
        _root.State.ClearState(_root, 1);                              // 021B6214(+0x20, 0)
        _itemGroup.State.ClearState(_itemGroup, 1);                    // 021B6214(+0x24, 0)
        if (NextJob is 3 or 4) JArenaScene.ResetBattleSetup(_game.Globals);   // FUN_020703D8
        _waitFrames = 4;
    }

    /// <summary>0x0214EB94.</summary>
    private void BackEnd()
    {
        NextJob = 0x20;
        _root.State.ClearState(_root, 1);
        _itemGroup.State.ClearState(_itemGroup, 1);
        _waitFrames = 4;
    }

    private void Draw()
    {
        var p = _game.Platform;
        var menu = p.BottomScreen;                                     // main engine, screens swapped
        _bg.ScrollX = -(_scroll >> 2); _bg.ScrollY = _scroll >> 2;     // node (n / 4, −n / 4); BG1, priority 3
        _bg.Draw(menu);
        _arena.DrawAt(menu, _arenaWidget.X >> 12, 0);                  // BG2, priority 2
        _stage.Draw(menu, ObjPlane);                                   // OBJ priority 2
        _stage.Draw(menu, SpritePlane);                                // BG0, priority 0
        _info.Draw(p.TopScreen);
    }
}
