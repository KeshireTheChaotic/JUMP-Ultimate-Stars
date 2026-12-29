using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov03;

/// <summary>
/// J Arena job 1, the ranking menu: <c>JArenaRankingMenu::JARankMenu_Add</c> 0x0214EE54 (work 0x78). Reviewed against the
/// original 2026-12-29. Same layers as job 0 (<see cref="JArenaTopMenu"/>), but only the items slide in and BG0 (the sprites)
/// has priority 1.
/// - Group +0x20 (id 0x100): info/bg (scrolled by 0x02150330), arena_top (in place at once), the band 0x810001 [0x81], the
///   back button 0x510000 at (256, 192) [OBJ, 0xA0; key B; box 0x0215DCE0] and the title sprites 0x800001 + 2k at (64, 106)
///   [0x84 − k].
/// - Item group +0x24 (id 0x101, +0x140 = 4): items 0x810000 + table 0x0215D470[i] (item 3: 0xD once JArena +0x18 bit 0 is
///   set) at (184, 42 + 27·i) [0x87], sliding in from x + 0xA0 over 8 frames ('LI', motion 3), linked in a ring; each of the
///   first four with the "new" badge 0x810004 at (−64, 0) [0x81] while its progress bit 0x1000 &lt;&lt; i is set
///   (0x0214D868..0x0214D8BC).
/// - Focus skin 0x021501D0: 0x810003 at (0, 1) [0x86], follows the focused item (0x02150288); its palette colours 0x21 / 0x22
///   glow to 0x8DF in 30 steps (CommonPaletteAnime kind 5).
/// - Add ends with SetState(0x10) on the item group only. Nothing focuses that group explicitly: its parent, the default root
///   widget (DAT_021D515C), always has the focus and no other focused child, so FUN_021B59A4 gives it flag 1 with 0x10. Input
///   is off until the last item has arrived (0x02150380 / 0x02150390); the back button works at once.
/// - Decide 0x0214FE38: SE 0x78/2 on the locked item 3, else SE 0x78/0 and input off. Then 0x0214FEA4: next job 0x14 + i; a
///   tournament under way (FUN_02072300) asks message 0x60 (0 = resume: the active byte is cleared; 1 = start over: after 8
///   frames message 0x61, yes = FUN_021C4EC0 / FUN_020703C8; 2 = cancel), then lock, 4 frames, fade to black (3, 1).
/// - Back 0x02150130 / 0x02150148: SE 0x78/1, lock, 4 frames, fade; next job 0 without a cursor.
/// - 0x0214FD04 after the fade-in: when an arena challenge was just played (stage +0x4A) and won (+0xA = 0), message 0x62,
///   then SE 0x78/0xB; the flag is cleared.
/// </summary>
public sealed class JArenaRankMenuJob : IJArenaJob
{
    private const int SpritePlane = 0, ObjPlane = 1;
    private const int ItemX = 0xB8, ItemY0 = 0x2A, ItemStep = 0x1B, SlideFrames = 8, SlideOffset = 0xA0;
    private enum Dialog { None, Notice, Resume, BeforeRestart, Restart }

    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly Stage _stage = new();
    private readonly TileBackground _bg, _arena;
    private readonly Widget _root, _itemGroup;                                // +0x20, +0x24
    private readonly SpriteWidget[] _items = new SpriteWidget[5];             // +0x28
    private readonly SpriteWidget _skin, _back;                               // +0x4C
    private readonly PaletteAnimation _glow;                                  // +0x6C
    private readonly CommonInfo? _info;                                       // +0x68, null until Add creates it
    private readonly Ov05MessageWindow _window;                               // +0x70
    private readonly HashSet<Widget> _inputOff = [];                          // +0xA8 set (FUN_021B65D8)
    private readonly PadRepeat _pad = new();
    private bool _fadingIn = true, _fadingOut, _notice;                       // _notice: +2
    private int _waitFrames, _scroll, _next = 0x21;                           // +0x74, +0
    private Dialog _dialog;

    /// <summary>+1: the item last decided or, before that, the cursor handed over.</summary>
    public int Cursor { get; private set; }
    /// <summary>The item with flag 1; -1 when none has it.</summary>
    public int FocusedItem => Array.FindIndex(_items, it => (it.State.Flags & 1) != 0);
    public int SkinMotion => _skin.MotionId;
    public bool FourthEnabled { get; }
    public bool InputEnabled => _dialog == Dialog.None && (_itemGroup.State.Flags & 1) != 0 && Allowed(_items[0]);
    public Ov05MessageWindow Window => _window;
    public CommonInfo? Info => _info;
    public int Message => _info?.Message ?? -1;
    public (int X, int Y) ItemPosition(int i) => (_items[i].X >> 12, _items[i].Y >> 12);

    public JArenaRankMenuJob(JArenaScene host)
    {
        _host = host; _game = host.Game;
        ArenaTournamentWork.Refresh(_game.Globals);                           // FUN_0207038C
        Cursor = host.Cursor;                                                 // JArena +0x1D
        FourthEnabled = (host.Flags & 1) != 0;                                // FUN_0214FDE8
        var r = new ResourceManager(_game.Platform.Assets);
        r.Mount("JArena/JArena.aar");
        r.Mount("JArena/arena_top_jp.aar");                                   // 0x0215DCCC
        r.Mount("JArena/arena_top_obj.aar");
        r.Mount("Common/button.aar");
        _bg = VsSceneArt.Background(r, "info/bg");
        _arena = VsSceneArt.Background(r, "JArena/arena_top");
        var obj = VsSceneArt.Bank(r, 0x810000);
        var title = VsSceneArt.Bank(r, 0x800000);
        var button = VsSceneArt.Bank(r, 0x510000);
        _glow = new PaletteAnimation(obj.Item1.Texture, 0x21, 2, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };

        _root = _stage.Add(new Widget { IsGroup = true });
        _root.Add(new SpriteWidget(obj.Item1, obj.Item2, 0x810001) { Layer = SpritePlane, DrawPrio = 0x81 << 12 }).SetPixelPosition(0x80, 0);
        _back = _root.Add(new SpriteWidget(button.Item1, button.Item2, 0x510000) { Layer = ObjPlane, DrawPrio = 0xA0 << 12 });
        _back.SetPixelPosition(0x100, 0xC0);
        _back.State.SetIdleMotion(0x510000);                                  // FUN_021B3F78
        _back.State.SetPressedMotion(0x510001);                               // FUN_021B3FC4
        _back.State.OnStart(4, () => { _game.Platform.Sound.PlayEffect(0x78, 1); AlWidgetState.InputLockAll = true; });   // 0x02150130
        _back.State.OnEnd(4, () => { _next = 0; Unfocus(); _waitFrames = 4; });                                            // 0x02150148
        for (int k = 0; k < 3; k++)
            _root.Add(new SpriteWidget(title.Item1, title.Item2, 0x800001 + 2 * k) { Layer = SpritePlane, DrawPrio = (0x84 - k) << 12 }).SetPixelPosition(0x40, 0x6A);

        _itemGroup = _stage.Add(new Widget { IsGroup = true, ChildDelay = 4 });
        _itemGroup.State.OnStart(0x10, () => _inputOff.Add(_itemGroup));      // 0x02150380
        _itemGroup.State.OnEnd(0x10, () => _inputOff.Remove(_itemGroup));     // 0x02150390
        for (int i = 0; i < 5; i++)
        {
            int index = i, y = ItemY0 + ItemStep * i;
            int motion = i == 3 && FourthEnabled ? 0xD : JArenaScene.Message(_game, 0x0215D470, i);
            var it = _items[i] = _itemGroup.Add(new SpriteWidget(obj.Item1, obj.Item2, 0x810000 + motion) { Layer = SpritePlane, DrawPrio = 0x87 << 12 });
            var slide = new DynamicMotionSet();                               // FUN_02023940
            it.DynamicMotions = slide;
            it.SetPixelPosition(ItemX + SlideOffset, y);
            slide.AddPositionKey(it, 0);
            it.SetPixelPosition(ItemX, y);
            slide.AddPositionKey(it, SlideFrames);
            slide.SetCurve(LinearInterpolator.Linear);                        // 0x494C
            slide.SetId(3);
            it.State.SetShowMotion(3);
            it.State.OnStart(1, () => ShowInfo(index));                       // 0x021502C0
            it.State.OnStart(0x10, () => { if (index == Cursor) it.State.SetState(it, 1); else it.State.ClearState(it, 1); });   // 0x0214FE04
            it.State.OnStart(4, () => ItemStart(index));                      // 0x0214FE38
            it.State.OnEnd(4, () => ItemEnd(index));                          // 0x0214FEA4
            it.SetPixelPosition(ItemX + SlideOffset, y);
            if (index == Cursor) it.State.SetState(it, 1);
            if (i < 4 && (_game.Globals.Save.ProgressFlags & (0x1000u << i)) != 0)
                it.Add(new SpriteWidget(obj.Item1, obj.Item2, 0x810004) { Layer = SpritePlane, DrawPrio = 0x81 << 12 }).SetPixelPosition(-0x40, 0);
        }
        _skin = _stage.Add(new SpriteWidget(obj.Item1, obj.Item2, 0x810003) { Layer = SpritePlane, DrawPrio = 0x86 << 12 });
        _skin.X = 0x180000;
        _skin.Y = 0x100000 + 0x1000;

        _info = new CommonInfo(_game, 2, -1, title: 1);                       // FUN_021BCF1C(2, 1, 1, -1)
        ShowInfo(Cursor);
        _window = new Ov05MessageWindow(_game, CommWinMessages.Load(_game.Platform.Assets), host.Font);
        _game.Fade.Start(FadeKind.FromBlack, 1);                              // FUN_02073EBC(2, 1)
        _itemGroup.State.SetState(_itemGroup, 0x10);
        _itemGroup.State.SetState(_itemGroup, 1);                             // from FUN_021B59A4, see the class notes
        var stage = _game.Globals.Stage.Raw;
        if (stage[0x4A] != 0 && stage[0xA] == 0)
        {
            _notice = true;
            InputOff(true);
        }
    }

    /// <summary>FUN_021502D8: the help message of the focused item (table 0x0215D498); 0x30 for the fourth tournament once
    /// it is open. Nothing while the window does not exist yet (the first focus during Add).</summary>
    private void ShowInfo(int item)
    {
        if (_info is null) return;
        if (item == 3 && FourthEnabled) _info.Show(0x30);
        else if (JArenaScene.Message(_game, 0x0215D498, item) is >= 0 and var message) _info.Show(message);
    }

    private void InputOff(bool off)
    {
        foreach (var g in new[] { _root, _itemGroup })
            if (off) _inputOff.Add(g); else _inputOff.Remove(g);
    }

    private void Unfocus()
    {
        _root.State.ClearState(_root, 1);
        _itemGroup.State.ClearState(_itemGroup, 1);
    }

    private bool Allowed(Widget w)
    {
        if (AlWidgetState.InputLockAll) return false;
        for (Widget? x = w; x is not null; x = x.Parent) if (_inputOff.Contains(x)) return false;
        return true;
    }

    private void ItemStart(int item)
    {
        if (item == 3 && !FourthEnabled) { _game.Platform.Sound.PlayEffect(0x78, 2); return; }
        _game.Platform.Sound.PlayEffect(0x78, 0);
        InputOff(true);
    }

    private void ItemEnd(int item)
    {
        if (item == 3 && !FourthEnabled) return;
        _next = 0x14 + item;                                                  // byte table 0x0215D458
        Cursor = item;
        if (item != 4 && ArenaTournamentWork.Status(_game.Globals, item) != 0)
        {
            _window.Show(0x60);
            _dialog = Dialog.Resume;
        }
        else EndDialog(proceed: true);
    }

    /// <summary>The end of 0x0214FEA4: input back on, the item group focused; when a job was chosen: lock, 4 frames, fade.</summary>
    private void EndDialog(bool proceed)
    {
        _dialog = Dialog.None;
        InputOff(false);
        _itemGroup.State.SetState(_itemGroup, 1);
        if (!proceed) return;
        AlWidgetState.InputLockAll = true;                                    // FUN_021B65BC
        _waitFrames = 4;
    }

    private void UpdateDialog()
    {
        if (_dialog == Dialog.BeforeRestart)
        {
            if (--_waitFrames > 0) return;
            _window.Show(0x61);
            _dialog = Dialog.Restart;
            return;
        }
        _window.Update();
        if (!_window.Closed) return;
        switch (_dialog)
        {
            case Dialog.Notice:
                EndDialog(proceed: false);
                _game.Globals.Stage.Raw[0x4A] = 0;                            // 0x020AFF26
                _game.Platform.Sound.PlayEffect(0x78, 0xB);
                break;
            case Dialog.Resume when _window.Answer == 0:
                ArenaTournamentWork.ConsumeSavedFlag(_game.Globals, Cursor);  // the active byte; the cached status stays
                EndDialog(proceed: true);
                break;
            case Dialog.Resume when _window.Answer == 2:
                EndDialog(proceed: false);
                break;
            case Dialog.Resume:
                _dialog = Dialog.BeforeRestart;
                _waitFrames = 8;                                              // FUN_02150100(8)
                break;
            default:
                bool yes = _window.Answer == 0;                               // FUN_021BACFC
                if (yes) ArenaTournamentWork.Reset(_game.Globals, Cursor);
                EndDialog(proceed: yes);
                break;
        }
    }

    public void Update()
    {
        if (_fadingOut)
        {
            if (_game.Fade.Step())                                            // 0x0214FBC4
            {
                AlWidgetState.InputLockAll = false;
                _host.EndJob(1, _next, _next == 0 ? -1 : Cursor);
                return;
            }
        }
        else if (_fadingIn)
        {
            if (_game.Fade.Step()) _fadingIn = false;                         // 0x0214FB9C
        }
        else if (_notice)                                                     // 0x0214FD04
        {
            _notice = false;
            _window.Show(0x62);
            _dialog = Dialog.Notice;
        }
        if (_dialog != Dialog.None) UpdateDialog();
        else if (_waitFrames > 0)
        {
            if (--_waitFrames == 0)
            {
                _game.Fade.Start(FadeKind.ToBlack, 1);                        // FUN_02073EBC(3, 1)
                _fadingOut = true;
            }
        }
        else if (!_fadingOut) HandleInput();
        _stage.Update();
        int f = FocusedItem;
        if (f >= 0) { _skin.X = _items[f].X; _skin.Y = _items[f].Y + 0x1000; }   // 0x02150288
        _scroll++;                                                            // 0x02150330
        _glow.Update();
        _info!.Update();
        Draw();
    }

    /// <summary>As <see cref="JArenaTopMenu"/>: B or the button first, then touch, links and A on the focused item.</summary>
    private void HandleInput()
    {
        var input = _game.Platform.Input;
        uint trg = (uint)input.Trigger, trgOrRepeat = trg | _pad.Update((uint)input.Held);
        if (((trgOrRepeat & 0x20) != 0 || JArenaScene.TouchesButton(input)) && Allowed(_back) && (_back.State.Flags & 4) == 0)
        {
            _back.State.SetState(_back, 4);
            return;
        }
        if (!InputEnabled) return;
        int focused = FocusedItem;
        if (focused < 0) return;
        for (int i = 0; i < _items.Length; i++)                               // box 0x0215DCD8
        {
            var (x, y) = ItemPosition(i);
            if (!JArenaScene.Touches(input, x, y, (-0x40, -0xC, 0x40, 0xC))) continue;
            if (i == focused) _items[i].State.SetState(_items[i], 4);
            else MoveFocus(i);
            return;
        }
        if ((trgOrRepeat & 1) != 0) MoveFocus((focused + 4) % 5);
        else if ((trgOrRepeat & 2) != 0) MoveFocus((focused + 1) % 5);
        else if ((trg & 0x10) != 0) _items[focused].State.SetState(_items[focused], 4);
    }

    private void MoveFocus(int to)
    {
        _game.Platform.Sound.PlayEffect(0x78, 3);
        _items[to].State.SetState(_items[to], 1);
    }

    private void Draw()
    {
        var p = _game.Platform;
        var menu = p.BottomScreen;                                            // FUN_02043264(1)
        _bg.ScrollX = -(_scroll >> 2); _bg.ScrollY = _scroll >> 2;            // node (n / 4, −n / 4); BG1, priority 3
        _bg.Draw(menu);
        _arena.DrawAt(menu, 0, 0);                                            // BG2, priority 2
        _stage.Draw(menu, ObjPlane);                                          // OBJ priority 2
        _stage.Draw(menu, SpritePlane);                                       // BG0, priority 1
        _info!.Draw(p.TopScreen);
        if (_window.Open) _window.Draw(menu);
    }
}

/// <summary>FUN_0207038C/703B8/703C8 and FUN_02072300/7231C.
/// Tournament save blocks are 0xCA4 bytes apart; their active byte is at +0x4AF4.</summary>
public static class ArenaTournamentWork
{
    /// <summary>FUN_0214D1DC: preserve the save's participant order; advance the ordinal
    /// at a slot only when its score has no later duplicate. This is not the sorted ranking list.</summary>
    public static byte[][] BuildSlotOrdinals(GameGlobals g)
    {
        var result=new byte[4][];
        var save=g.Save.Image.Data;
        for(int group=0;group<4;group++)
        {
            int offset=0x4AE0+group*0xCA4,rank=0;
            var rows=result[group]=new byte[20];
            for(int i=0;i<20;i++)
            {
                rows[i]=(byte)rank;
                bool duplicate=false;
                for(int j=i+1;j<20;j++)if(save[offset+i]==save[offset+j]){duplicate=true;break;}
                if(!duplicate)rank=i+1;
            }
        }
        return result;
    }
    public static int Offset(int group)=>0x4AF4+group*0xCA4;
    public static int Status(GameGlobals g,int group)=>g.ArenaTournamentStatus[group];
    public static void Refresh(GameGlobals g)
    {
        for(int group=0;group<4;group++)g.ArenaTournamentStatus[group]=g.Save.Image.Data[Offset(group)];
        g.Save.AutoSaveRequested=true; // FUN_02072300 has this side effect on every read.
    }
    public static void ConsumeSavedFlag(GameGlobals g,int group)
    {
        g.Save.Image.Data[Offset(group)]=0;
        // Original resume path marks the entire tournament block dirty.
        g.Save.Dirty.Add((0x3E60+group*0xCA4,0xCA4));
        g.Save.AutoSaveRequested=true;
    }
    public static void Reset(GameGlobals g,int group)
    {
        g.Save.ProgressFlags&=~(0x10000u<<group);
        g.Save.Dirty.Add((0x8D8,4));
        g.Save.Image.Data[Offset(group)]=0;
        g.Save.Dirty.Add((Offset(group),1));
        g.Save.AutoSaveRequested=true;
        g.ArenaTournamentStatus[group]=0;
    }
}
