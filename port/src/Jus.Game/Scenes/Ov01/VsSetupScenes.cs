using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov07;
using PadRepeat = Jus.Game.Scenes.Ov07.PadRepeat;

namespace Jus.Game.Scenes.Ov01;

/// <summary>Original StageSelect (0x0215F740, 0x0215FC68): local mode 0, and 1, the host of a wireless group, 2 and 3 that of
/// a Wi-Fi group.
/// The list is filtered by the stage unlock bitset, and its selection is committed by 0x02161CB0.
/// Uses the existing StageView camera/layer implementation for the top screen.
/// <para>Mode 1: the stage under the cursor goes to the group (0x02161E18), <see cref="SelectStandbyBar"/> (+0x3C) and
/// <see cref="CommWrapDisconnect"/> (+0x44) are there, and three of the buttons have no picture and no touch box; their
/// keys still work. Exit code 2 = the group ended (0x02161EDC), 3 = the session is broken (0x02161E4C). Modes 2 and 3
/// have the time limit 0x02161E78 too.</para></summary>
public sealed class VsStageSelectScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly int[] _unlocked;
    private readonly byte[] _names;
    private readonly AlftFont _font;
    private readonly TileBackground _info, _list, _frame;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _icons, _title, _objects, _buttons;
    private readonly PadRepeat _repeat = new();
    private Stage _previewStage = new();
    private StageViewPreview? _preview;
    private int _phase, _frames, _exit;
    /// <summary>The list +0x74 at (0, 0x18), 0x100 x 0x90: text list, rows of 0x18, wraps, pages without overlap.</summary>
    private readonly ListCursor _rows = new(VisibleRows);
    private const int VisibleRows = 6, RowHeight = 0x18, ListY = 0x18;
    /// <summary>Its scroll bar 0x02161170 with the thumb 0x02161358, hidden while all rows fit (vfunc 0x1A8(1)).</summary>
    private readonly ScrollBar _scrollBar = new(0x90, 0xC, 0x20) { X = 0x100, Y = ListY + 4, Box = (-0xF, 0, 0, 0x90), ThumbBox = (-0xF, 0, 0, 0x20) };
    private bool _scrollPreview,_staticPreview;
    /// <summary>The view's own task (StageView +0): idle, the wait 0x021C3A24, the way to black 0x021C3910 (its two frames without a stage
    /// counted by <see cref="_unloaded"/>) and the way back 0x021C44EC.</summary>
    private enum Change { None, Wait, Out, In }
    private Change _change;                                     // not None = +0xA9 bit 0
    private bool _changeAgain;                                  // +0xA9 bit 1: another stage since the last one was loaded
    private bool _camera = true;                                // +0xA9 bit 3: the list's page, with the title and the camera's path
    private int _wait, _dark, _unloaded;                        // +0xA4, -(+0xA6)
    private int _shownStage = -1;                               // the stage loaded last (0x021C3BA8)
    private bool _started;                                      // +0xB2 bit 2 clear
    private readonly SpriteActor _stageHeader;
    /// <summary>The "new" mark 0x800009 (16 frames, two pictures); all rows are made at once, so they blink together.</summary>
    private readonly SpriteActor _newMark;
    private readonly PaletteAnimation _cursorPulse;
    private int _slide=256;
    /// <summary>The time of the title's motion 0 (0x021C2B58), -1 = stopped at x 0x100.</summary>
    private int _titleFrame;
    private const int TitleOut = 0xF8, TitleEnd = 0x100;
    private readonly bool _group, _wifi;                        // +0xAC = 1 / 2 or 3
    private readonly Ov05.Ov05MessageWindow? _window;           // +0x40
    private readonly SelectStandbyBar? _bar;                    // +0x3C
    private readonly CommWrapDisconnect? _disconnect;           // +0x44
    private bool _locked;                                       // +0xA8 of the root widget +0x48
    public int ScrollRow=>_rows.Top;
    public ScrollBar ListBar => _scrollBar;
    /// <summary>A button (0x02160E08) from the records 0x02169E28: on the preview's page Y and START (records 1, 2), on the list's B, Y,
    /// START and SELECT (3..6). Its box is (−0x30, −0x10)–(0, 0); a press shows the pressed motion with all input locked, and the
    /// handler runs when that motion has ended (0x021B6760, flag 4).</summary>
    private readonly record struct PageButton(int X, int Y, int Motion, int Pressed, PadButtons Key);
    private readonly PageButton[] _records;
    private SpriteActor? _pressed;
    private int _pressedRecord;
    private bool _toPreview;                                    // +0xB2 bit 0: the page the fade 0x021617F0 leads to
    public bool PreviewOnBottom=>_scrollPreview;
    public bool SmallMap=>_staticPreview;
    public bool Finished { get; private set; }
    public IReadOnlyList<int> Unlocked => _unlocked;
    public int SelectedStage => _unlocked.Length == 0 ? -1 : _unlocked[_rows.Row];
    public bool InputEnabled => _phase == 1;
    public SelectStandbyBar? Bar => _bar;
    public int? Message => _window is { Open: true } w ? w.MessageId : null;

    public VsStageSelectScene(JusGame game, int mode = 0)
    {
        _game = game;
        _group = mode is 1 or 2 or 3;
        _wifi = mode is 2 or 3;
        var p = game.Platform;
        var tables = game.Tables ?? throw new InvalidDataException("StageSelect requires the exported stage tables.");
        var res = new ResourceManager(p.Assets);
        res.Mount("stageselect/stageselect.aar");
        res.Mount("stageselect/st_obj.aar");
        res.Mount("stageselect/st_top_obj.aar");
        res.Mount("Common/title_icon_2d.aar");
        res.Mount("Common/button.aar");
        _info = VsSceneArt.Background(res, "info/bg", _group ? "commu/com_bg.ncl" : "JArena/arena_bg.ncl");
        // 0x0215FC68 gives each picture the other one's palette file: st_sel01 loads st_t_sel00.ncl, which only has colours in palette
        // 11, and st_sel00 st_t_sel01.ncl with palette 12. Both layers share the BG palette memory, so each picture gets its own again.
        _list = VsSceneArt.Background(res, "stageselect/st_sel00", _group ? "stageselect/st_t_sel00.ncl" : null);
        _frame = VsSceneArt.Background(res, "stageselect/st_sel01", _group ? "stageselect/st_t_sel01.ncl" : null);
        _icons = VsSceneArt.Bank(res, 0xA01000);
        _title = VsSceneArt.Bank(res, 0x810000);
        _objects = VsSceneArt.Bank(res, 0x800000);
        _stageHeader=new SpriteActor(_objects.Bank,_objects.Motions,_group?0x800001:0x800000){X=128,Y=0};
        _newMark=new SpriteActor(_objects.Bank,_objects.Motions,0x800009);
        _cursorPulse=new PaletteAnimation(_objects.Bank.Texture,0x11,3,5){P16=0x8df,P18=0,P1A=30,Flags1C=1};
        _buttons = VsSceneArt.Bank(res, 0x510000);
        _font = AlftFont.Load(p.Assets, "font/jskfont.aft");
        _records = new PageButton[7];
        PadButtons[] keys = [PadButtons.B, PadButtons.Y, PadButtons.Start, PadButtons.B, PadButtons.Y, PadButtons.Start, PadButtons.Select];
        for (int i = 0; i < 7; i++)
        {
            var r = tables.ReadRange(0x02169E28u + (uint)i * 0x18, 0x18);
            int V(int o) => BinaryPrimitives.ReadInt32LittleEndian(r.AsSpan(o));
            _records[i] = new(V(0), V(4), V(8), V(0xC), keys[i]);
        }
        _names = res.Read("bin/stage.bin");
        var save = game.Globals.Save.Image.Data;
        // DAT_020B0C94 = save + 0x9DC; 0x02161DF4, 36 possible entries.
        _unlocked = Enumerable.Range(0, Math.Min(36, tables.Stages.Length))
            .Where(i => (save[0x9DC + i / 8] & (1 << (i % 8))) != 0).ToArray();
        int saved = Array.IndexOf(_unlocked, game.Globals.Battle.I32(0xC));
        if (_group)
        {
            _bar = new SelectStandbyBar(game, 0x56, _wifi ? 1 : 0) { Error = () => GroupOver(3), TimeUp = () => Leave(0) };   // 0x02161E4C, 0x02161E78
            _window = new(game, CommWinMessages.Load(p.Assets), _font);
            _disconnect = new CommWrapDisconnect(game, _window, () => GroupOver(2), () => _locked = true, () => _locked = false);
            _bar.Disconnect = _disconnect;
        }
        // the list calls 0x02161D94 for its first row, then while the start row is set (vfunc 0x1A0, vfunc 0x198)
        _rows.Count = _unlocked.Length;
        _rows.Moved = () => { if (_started) ChangeStage(); SendStage(SelectedStage); };
        if (_unlocked.Length > 0) _rows.SetRow(0);
        if (_unlocked.Length > 0) _rows.Start(saved >= 0 ? saved : _unlocked.Length - 1);
        _rows.KeySound = () => game.Platform.Sound.PlayEffect(0x78, 3);                 // 0x02161458
        SetPreview();
        _started = true;
        game.PlayMusic(0x2F, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
    }

    /// <summary>ALNodeImp::Create 0x021C3BA8: the chosen stage's preview, title and icon.</summary>
    private void SetPreview()
    {
        _shownStage = SelectedStage;
        _previewStage = new Stage();
        _preview = _shownStage < 0 ? null : new StageViewPreview(_game, _previewStage, _shownStage, _staticPreview);
        if (!_camera) _preview?.PauseCamera();                  // 0x021C3BA8 starts its task only with bit 3; 0x021C3910
    }

    /// <summary>FUN_021C3430: the preview changes to the row chosen; each new row starts the wait again.</summary>
    private void ChangeStage()
    {
        if (_change == Change.None) _change = Change.Wait;
        _changeAgain = true;
        _wait = 0;
        _preview?.StopScroll();                                 // the wait takes the place of the scroll task 0x021C3AA8
    }

    private void StepChange()
    {
        switch (_change)
        {
            case Change.Wait:                                   // 0x021C3A24 (its part for +0xA6 < 0 is never reached: the way back ends at 0)
                if (++_wait > 0x10) { _change = Change.Out; _dark = 0; }
                break;
            case Change.Out when _unloaded == 0:                // 0x021C3910
                _dark += 4;
                if (_dark > 0xF)
                {
                    _preview = null;                            // FUN_021C4728, then two frames
                    _previewStage = new Stage();
                    _unloaded = 2;
                }
                break;
            case Change.Out:
                if (--_unloaded > 0) break;
                _titleFrame = -1;                               // vfunc 0x70, x = 0x100
                SetPreview();
                _changeAgain = false;
                _dark = 0x10;
                _change = Change.In;
                break;
            case Change.In:                                     // 0x021C44EC
                _dark -= 4;
                if (_changeAgain) { _change = Change.Out; break; }
                if (_dark > 0) break;
                _change = Change.None;
                if (_camera) _titleFrame = 0;
                else _preview?.EnterScroll();                   // the task 0x021C3AA8 again
                break;
        }
    }

    private void Choose(int row)
    {
        if (row == _rows.Row) return;
        _rows.KeySound!();
        _rows.SetRow(row);
    }

    /// <summary>The button 0x02161BAC.</summary>
    private void ChooseAny() => Choose((int)(_game.BattleRandom.Next() % (uint)_unlocked.Length));

    private void Press(int record)
    {
        _pressedRecord = record;
        _pressed = new SpriteActor(_buttons.Bank, _buttons.Motions, PressedMotion(record));
    }

    /// <summary>0x021619F0 gives both Y buttons the motions 0x510004 / 5 on the small map and 0x510002 / 3 otherwise.</summary>
    private int IdleMotion(int record) => record is 1 or 4 && _staticPreview ? 0x510004 : _records[record].Motion;
    private int PressedMotion(int record) => record is 1 or 4 && _staticPreview ? 0x510005 : _records[record].Pressed;

    private void ButtonHandler(int record)
    {
        switch (record)
        {
            case 1 or 4: ToggleSmallMap(); break;
            case 2: SwitchPage(false); break;                   // 0x02161C08
            case 3: Leave(1); break;                            // 0x021619B4
            case 5: SwitchPage(true); break;                    // 0x02161AE4
            case 6: if (_unlocked.Length > 0 && !TimeIsUp) ChooseAny(); break;
        }
    }

    /// <summary>The Wi-Fi bar's (+0x85 = 1) countdown no longer runs (+0x70 = 0): START and SELECT do nothing.</summary>
    private bool TimeIsUp => _wifi && !_bar!.Counting;

    /// <summary>START: the screens go black (0x02161AE4 / 0x02161C08), 0x021617F0 swaps them and brings them back.</summary>
    private void SwitchPage(bool toPreview)
    {
        if (TimeIsUp) return;
        _toPreview = toPreview;
        _phase = 3;
        _game.Fade.Start(FadeKind.ToBlack, 0);
        _game.Platform.Sound.PlayEffect(0x78, 0);
    }

    /// <summary>0x021617F0. FUN_021C35FC and FUN_021C3564 wait in it until the preview's change is over, the first with the camera
    /// already stopped.</summary>
    private void SwapScreens()
    {
        if (_toPreview) { _camera = false; _preview?.PauseCamera(); }
        if (_change != Change.None) return;
        _camera = !_toPreview;
        _scrollPreview = _toPreview;
        if (_toPreview) _preview?.EnterScroll();
        else
        {
            _titleFrame = 0;                                    // 0x021C3564 starts the title's motion again
            _preview?.LeaveScroll();
        }
        _phase = 0;                                             // 0x02161968: input again after the fade
        _game.Fade.Start(FadeKind.FromBlack, 1);
    }

    /// <summary>0x02161E18.</summary>
    private void SendStage(int stage)
    {
        var comm = _game.Comm.Wrappers;
        if (comm.IsActive && _game.Globals.Battle.I32(8) == 0) comm.SendStage(stage);
    }

    /// <summary>0x02161EDC, 0x02161E4C.</summary>
    private void GroupOver(int code)
    {
        _exit = code;
        _bar!.StopCountdown();
        _game.Comm.Wrappers.StopVoice();
        _phase = 2;
        _game.Fade.Start(FadeKind.ToBlack, 1);                  // 0x02161D48
    }

    /// <summary>0x02161CB0 (code 0), 0x021619B4 (code 1).</summary>
    private void Leave(int code)
    {
        if (code == 0 && SelectedStage < 0 || code == 1 && _wifi) return;                 // no way back on Wi-Fi (0x0215FC68)
        if (_disconnect is not null && !_disconnect.TryFinish()) return;
        if (code == 0)
        {
            BitConverter.TryWriteBytes(_game.Globals.Battle.Raw.AsSpan(0xC), SelectedStage);
            SendStage(SelectedStage);
        }
        _exit = code;
        _phase = 2;
        _bar?.StopCountdown();                                  // 0x02161D48
        _game.Platform.Sound.PlayEffect(0x78, code == 1 ? 1 : 0);
        _game.Fade.Start(FadeKind.ToBlack, 1);
    }

    public void Update()
    {
        if (Finished) return;
        var input = _game.Platform.Input;
        _repeat.Update(input);
        _window?.Update();
        _disconnect?.Update();
        _bar?.Update();
        _frames++;_slide=Math.Max(0,_slide-32);if(_titleFrame>=0&&_titleFrame<TitleEnd)_titleFrame++;_stageHeader.Update();_newMark.Update();_cursorPulse.Update();
        StepChange();                                           // before the list and the buttons (melonDS: the wait counts from the next frame)
        if (_phase == 0)
        {
            if (_game.Fade.Step()) _phase = 1;
        }
        else if (_phase == 2)
        {
            if (_game.Fade.Step())
            {
                _bar?.End();                                    // 0x021615B0
                _disconnect?.End();
                _game.Globals.Director.ExitCode = _exit;
                if (_group) AlWidgetState.InputLockAll = false;
                Finished = true;
                return;
            }
        }
        else if (_phase == 3 && _game.Fade.Step()) SwapScreens();
        var bar = _scrollBar.Touch(input, _phase != 1 || _locked || _scrollPreview || _pressed is not null);
        if (_pressed is not null)
        {
            _pressed.Update();
            if (_pressed.Ended) { _pressed = null; ButtonHandler(_pressedRecord); }
        }
        else if (_phase != 1 || _locked) { }
        else if (ButtonHit(input) is >= 0 and var hit) Press(hit);
        else if (!_scrollPreview)
        {
            _rows.Keys((uint)input.Trigger | _repeat.Repeat);
            if ((input.Trigger & PadButtons.A) != 0) Leave(0);
            else if (bar.Hit) _rows.Scrolled(bar.Command, bar.Value);
            else if (input.TouchEdge() && input.TouchY >= ListY && input.TouchY < ListY + VisibleRows * RowHeight)
            {
                int row = _rows.Top + (input.TouchY - ListY) / RowHeight;              // FUN_021ADD64
                if (row < _unlocked.Length)
                {
                    if (NativeTouch.Dispatch(input,true,row==_rows.Row)==TouchDispatch.Activate) Leave(0);
                    else Choose(row);
                }
            }
        }
        _scrollBar.Place(_rows.Top, _rows.Count, VisibleRows);
        _preview?.Update(input);
        _previewStage.Update();
        Draw();
    }

    /// <summary>The button of the page shown that is pressed by key or touch, or −1. On Wi-Fi B is locked and hidden; in a group the
    /// list's other buttons have no box (FUN_02023820(button, 0)).</summary>
    private int ButtonHit(InputState input)
    {
        var (first, last) = _scrollPreview ? (1, 2) : (3, 6);
        for (int i = first; i <= last; i++)
        {
            var b = _records[i];
            if (i == 3 && _wifi) continue;
            if ((input.Trigger & b.Key) != 0) return i;
            if ((i <= 3 || !_group) && input.TouchEdge() && input.TouchX >= b.X - 0x30 && input.TouchX < b.X && input.TouchY >= b.Y - 0x10)
                return i;
        }
        return -1;
    }

    private void DrawButton(int record, IScreen screen)
    {
        var b = _records[record];
        if (_pressed is not null && _pressedRecord == record)
        {
            (_pressed.X, _pressed.Y) = (b.X, b.Y);
            _pressed.Draw(screen);
        }
        else VsSceneArt.Draw(_buttons, IdleMotion(record), b.X, b.Y, screen);
    }

    private void ToggleSmallMap()
    {
        _staticPreview = !_staticPreview;
        ChangeStage();                                          // FUN_021C3508: the wait is over at once
        _wait = 0xF0;
        _game.Platform.Sound.PlayEffect(0x78,0);
    }

    private int Icon(int id)
    {
        int series = (sbyte)_names[id * 8 + 4];
        return 0xA01000 + (series == -1 ? 0x2F : series == -2 ? id + (id < 0x13 ? 0x1D : 0xE) : series);
    }

    private byte[] Name(int id)
    {
        int entry = id * 8;
        return VsSceneArt.CString(_names, entry + BinaryPrimitives.ReadInt32LittleEndian(_names.AsSpan(entry)));
    }

    private void Draw()
    {
        var p = _game.Platform;
        IScreen previewScreen=_scrollPreview?p.BottomScreen:p.TopScreen;
        IScreen listScreen=_scrollPreview?p.TopScreen:p.BottomScreen;
        previewScreen.Clear(0xFF000000);
        _preview?.DrawLayers(previewScreen);
        _previewStage.Draw(previewScreen);
        if (_shownStage >= 0 && !_scrollPreview && _titleFrame is >= 0 and < TitleEnd)
        {
            // motion 0: x 0x100 at frame 0, 0 at 8 and 0xF8, 0x100 at 0x100, linear
            int x = _titleFrame < 8 ? 256 - _titleFrame * 32 : _titleFrame > TitleOut ? (_titleFrame - TitleOut) * 32 : 0;
            VsSceneArt.Draw(_title, _group ? 0x810002 : 0x810001, 128+x, 0, previewScreen);   // 0x021C2B58 with 2 / 1
            VsSceneArt.Draw(_icons, Icon(_shownStage), 14+x, 17, previewScreen);
            VsSceneArt.Text(_font, Name(_shownStage), previewScreen, 24+x, 10, _group ? 10 : 4);
        }
        _info.ScrollX=-(_frames + 1 >> 2);_info.ScrollY=_frames + 1 >> 2;_info.Draw(listScreen);
        if(_scrollPreview) { DrawButton(1, previewScreen); DrawButton(2, previewScreen); }
        DsDisplay.DimGroup(previewScreen, _dark);              // FUN_021C39F8: every layer of the main engine (0x3F) darker
        int gx=_slide;
        _list.DrawAt(listScreen,gx,0,0x1C,0xAC,0,0xFF);           // BG2 only inside window 0 (0x02161470)
        _frame.DrawAt(listScreen,gx,0);
        _stageHeader.Draw(listScreen);
        for(int r=0;r<VisibleRows&&_rows.Top+r<_unlocked.Length;r++)
        {
            int i=_rows.Top+r,id=_unlocked[i],y=ListY+r*RowHeight;
            if(i==_rows.Row)VsSceneArt.Draw(_objects,0x800002,132+gx,y+16,listScreen);
            int x=10+gx,ty=y+10;                                // the texts' margin (10, 10); the glyphs' boxes at 0x021CB4D4's calls
            int shape=(sbyte)_names[id*8+5],size=(sbyte)_names[id*8+6];      // glyphs 0xF1A0 + FUN_020751B4, 0xF190 + FUN_020751C4
            if(size is >=0 and <3)VsSceneArt.Draw(_objects,0x80000A+size,x+0xD6,ty+5,listScreen);
            if(shape is >=0 and <3)VsSceneArt.Draw(_objects,0x80000D+shape,x+0xBE,ty+6,listScreen);
            VsSceneArt.Draw(_icons,Icon(id),x+5,ty+6,listScreen);
            if((_game.Globals.Save.Image.Data[0x9E4+id/8]&(1<<(id%8)))!=0)   // glyph 0xF180, DrawPrio 0xA1: in front of the icon's 0xA2
            {
                (_newMark.X,_newMark.Y)=(x+5,ty+6);
                _newMark.Draw(listScreen);
            }
            VsSceneArt.Text(_font,Name(id),listScreen,x+19,ty,0);
        }
        if (_scrollBar.Visible)
        {
            int bx = _scrollBar.X - 8 + gx;
            VsSceneArt.Draw(_objects, 0x800003, bx, _scrollBar.Y + 0xC, listScreen);
            VsSceneArt.Draw(_objects, 0x800007, bx, _scrollBar.Y + 0x84, listScreen);
            VsSceneArt.Draw(_objects, 0x800005, bx, _scrollBar.ThumbY, listScreen);
        }
        _bar?.Draw(listScreen);
        if (gx == 0 && !_scrollPreview)                         // the list's button group +0x54
        {
            if (!_wifi) DrawButton(3, listScreen);
            if (!_group) for (int i = 4; i <= 6; i++) DrawButton(i, listScreen);
        }
        if (_window is { Open: true }) _window.Draw(listScreen);
    }
}

/// <summary>RuleSelect.cpp (overlay 1, create 0x02161F3C): the rules of a local VS battle (modes 2 and 4) and, in mode 0,
/// those of a wireless group, which only its host sees. Modes 1, 3 and 5 are the same after the choice of a deck.
/// Layout and focus links are the original 0x0216CEE8 widget records and the sprites 0x02169EE8; state updates
/// follow the Thumb handlers 0x02163DD4..0x021641A6, what is shown and can be chosen 0x02163168, 0x0216359C and 0x02163630.
/// <para>Mode 0: every change goes to the group. The slots of the players show their names and have no level and no deck to
/// choose. <see cref="SelectStandbyBar"/> (+0xD8) shows who is ready, <see cref="CommWrapDisconnect"/> (+0xDC) watches the
/// group; OK waits for all players and then starts the battle on every machine (0x02163A24, 0x021641F4). Exit codes: 0
/// battle, 1 back to the stage select, 2 deck of a CPU player, 3 the group ended (0x02164344), 4 the session is broken
/// (0x02164320).</para>
/// <para>Modes 6 and 7 are the same on Wi-Fi, 8 their return: a time limit (0x021642A8) that presses OK, no way back, no CPU
/// players, and in mode 6 no teams (0x02163168).</para></summary>
public sealed class VsRuleSelectScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly byte[] _raw;
    private readonly AlftFont _font, _nameFont;
    private readonly CommonInfo _help;
    private readonly ResourceManager _deckRes;
    private readonly TileBackground _info, _rules;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _bank, _buttons;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _slotTags;
    private readonly PadRepeat _repeat = new();
    private int _phase, _frames, _exit;
    private int _focus = 2;
    private readonly Jus.Game.Scenes.Ov05.Ov05MessageWindow _window;
    private readonly PaletteAnimation _focusPulse;
    private readonly SpriteActor _ruleHeader,_confirm;
    private readonly (int X, int Y, int Motion)[] _sprites;    // 0x02169EE8
    private readonly SpriteActor[] _sparks;                    // +0x48..+0x68, its last nine
    private readonly SelectStandbyBar? _bar;                   // +0xD8
    private readonly CommWrapDisconnect? _disconnect;          // +0xDC
    private readonly bool _sends;                              // +0xE0: this machine leads the group
    private bool _locked;                                      // +0xA8 of the widgets +0x7C and +0x80
    private IEnumerator<int>? _steps;                          // the OK button's handler and the start task
    public int? Message=>_window.Open?_window.MessageId:null;
    public int Mode{get;}
    public bool Training=>Mode is 4 or 5;
    /// <summary>0x02162D88: a group chooses.</summary>
    public bool Group=>Mode is 0 or 1 or 6 or 7 or 8;
    private bool WiFi=>Mode is 6 or 7 or 8;
    private static readonly int[] Times = [0x116F, 0x224F, 0x332F];
    private static readonly byte[] Levels = [3, 6, 1];
    // table 0x0216CEE8: x, y, links left/up/right/down, focus motion, message.
    private static readonly (int X,int Y,int L,int U,int R,int D,int Motion,int Msg)[] Widgets =
    [
        (256,192,0,0,0,0,0,0), (255,15,1,13,1,4,0x36,23),
        (66,32,4,16,3,5,0x37,10), (149,32,2,16,4,6,0x38,13),
        (226,32,3,13,2,7,0x39,16), (78,54,7,2,6,14,0x3A,14),
        (155,54,5,3,7,11,0x3A,15), (233,54,6,4,5,8,0x3A,19),
        (236,112,11,7,14,9,0x3D,21), (236,136,12,8,15,10,0x3D,21),
        (236,160,13,9,16,4,0x3D,21), (207,112,14,6,8,12,0x3C,17),
        (207,136,15,11,9,13,0x3C,17), (207,160,16,12,10,3,0x3C,17),
        (104,112,8,5,11,15,0x3B,18), (104,136,9,14,12,16,0x3B,18),
        (104,160,10,15,13,2,0x3B,18),
        // Native offline slot switches to the left of the three deck widgets.
        (17,112,8,5,14,18,0x3D,17), (17,136,9,17,15,19,0x3D,17), (17,160,10,18,16,2,0x3D,17)
    ];
    public bool Finished { get; private set; }
    public bool InputEnabled => _phase == 1 && !_locked && _steps is null;
    public int Focus => _focus;
    public int CpuCount => _raw[0x33];
    // Offline VS uses the original opponent deck rows (0x021641B8), including their selection flow.
    private bool OfflineVs => !Group && !Training && !_game.Comm.Wrappers.IsActive;
    private int LocalPlayers => OfflineVs ? _game.LocalPlay.Players : 1;
    private int MinimumSlots => OfflineVs ? _game.LocalPlay.RequiredSlots : 1;
    private bool LocalSlot(int slot) => OfflineVs && _game.LocalPlay.IsPlayer(slot);
    public SelectStandbyBar? Bar => _bar;

    private int Total => _game.Globals.Battle.I32(0);
    /// <summary>The players before the CPU players: 0x020AFE94 in a group, else 1.</summary>
    private int Humans => _game.Comm.Wrappers.IsActive ? _game.Globals.Battle.I32(4) : 1;

    public VsRuleSelectScene(JusGame game,int mode=2)
    {
        _game = game; _raw = game.Globals.Battle.Raw;
        // Scene07_Create 0206EB10: return from deck selection remaps 0->1, 2->3 and 4->5.
        bool returning=game.Globals.Director.Unk14!=0;
        Mode=returning?mode switch{0=>1,2=>3,4=>5,7=>8,_=>mode}:mode;                 // 0x02092434
        var p = game.Platform;
        var tables = game.Tables ?? throw new InvalidDataException("RuleSelect requires the exported tables.");
        var res = new ResourceManager(p.Assets);
        res.Mount("ruleselect/ruleselect.aar");
        res.Mount("ruleselect/rule_button.aar");
        res.Mount("Common/button.aar");
        _info = VsSceneArt.Background(res, "info/bg", Group ? "commu/com_bg.ncl" : "JArena/arena_bg.ncl");
        _rules = VsSceneArt.Background(res, "ruleselect/rule_sel00", Group ? "ruleselect/rule_t_sel00.ncl" : null);
        _bank = VsSceneArt.Bank(res, 0x850000);
        if (OfflineVs)
        {
            res.Mount("battle/marker_b.aar");
            _slotTags = VsSceneArt.Bank(res, 0x500000);
        }
        _buttons = VsSceneArt.Bank(res, 0x510000);
        _font = AlftFont.Load(p.Assets, "font/jskfont.aft");
        _nameFont = AlftFont.Load(p.Assets, "font/DSFont.aft");
        _help = Group ? new CommonInfo(game, 0x11, title: 0, background: _info.Image) : new CommonInfo(game, 6, title: 1, background: _info.Image);
        _window=new(game,CommWinMessages.Load(p.Assets),_font);
        _focusPulse=new(_bank.Bank.Texture,0x32,4,5){P16=0x8df,P18=0,P1A=30,Flags1C=1};
        var rows = tables.ReadRange(0x02169EE8, 20 * 0x14);
        _sprites = Enumerable.Range(0, 20).Select(i => (Word(i, 0), Word(i, 1), Word(i, 2))).ToArray();
        int Word(int row, int field) => BinaryPrimitives.ReadInt32LittleEndian(rows.AsSpan(row * 0x14 + field * 4));
        _ruleHeader=new(_bank.Bank,_bank.Motions,Group?0x850001:_sprites[0].Motion){X=_sprites[0].X,Y=_sprites[0].Y};
        _confirm=new(_bank.Bank,_bank.Motions,0x850002){X=255,Y=15};
        _sparks = _sprites[11..].Select(s => new SpriteActor(_bank.Bank, _bank.Motions, s.Motion)).ToArray();
        _deckRes = new ResourceManager(p.Assets);
        _deckRes.Mount("deck/Deck.aar");
        ReplaceBadDecks();
        if (Group)
        {
            _bar = new SelectStandbyBar(game, 0x20, WiFi ? 1 : 0) { Error = () => GroupOver(4), TimeUp = TimeUp };   // 0x02164320, 0x021642A8
            _disconnect = new CommWrapDisconnect(game, _window, () => GroupOver(3), () => _locked = true, () => _locked = false);
            _bar.Disconnect = _disconnect;
        }
        // Initial offline count and level defaults at the tail of RuleSelect_Add.
        if (!game.Comm.Wrappers.IsActive) SetCount(Math.Clamp(CpuCount, 1, 3));
        for (int i = 0; i < 4; i++) if (_raw[0x34 + i] == 0) _raw[0x34 + i] = 3;
        _sends = game.Comm.Wrappers.IsActive && game.Globals.Battle.I32(8) == 0;
        _help.Show(game.Globals.Battle.I32(0x10) + 10);
        if (Mode is 1 or 3 or 5 or 8)
        {
            _focus = Math.Clamp(13 + game.Globals.Stage.Raw[1], 14, 16);
            game.Globals.Director.Unk14 = 0;
            _help.Show(Widgets[_focus].Msg);
        }
        else if(Training){_focus=5;_help.Show(14);}
        game.PlayMusic(0x2F, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
    }

    /// <summary>0x02162864: a slot without a player whose user deck cannot fight gets the first built-in deck.</summary>
    private void ReplaceBadDecks()
    {
        var p = _game.Platform;
        var deck = new Ov05.ComicDeck(KomaTable.Load(p.Assets), KomaShapes.Load(p.Assets));
        for (int i = _game.Comm.Wrappers.IsActive ? _game.Globals.Battle.I32(4) : 0; i < 4; i++)
        {
            if (_raw[0x20 + i] != 0) continue;
            deck.Load(_game.Globals.Save.Image.Data.AsSpan(0xB04 + _raw[0x24 + i] * 0x5C, 0x5C).ToArray());
            if (deck.Validity() == 0) continue;
            _raw[0x20 + i] = 1;
            _raw[0x24 + i] = 0;
        }
    }

    /// <summary>0x02163EE4.</summary>
    private void SetCount(int cpu)
    {
        cpu = Math.Max(cpu, MinimumSlots - 1);
        _raw[0x33] = (byte)cpu;
        BitConverter.TryWriteBytes(_raw.AsSpan(0), Humans + cpu);
        CheckTeams();
    }

    /// <summary>0x021640BC: no teams for two players, no third team for three.</summary>
    private void CheckTeams()
    {
        var comm = _game.Comm.Wrappers;
        if (Total <= 2)
        {
            _raw[0x2D] = 0;
            if (_sends) comm.SendTeamFlag(0);
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            if (Total <= 3 && _raw[0x2E + i] == 2) _raw[0x2E + i] = 1;
            if (_sends) comm.SendTeam(i, _raw[0x2E + i]);
        }
    }

    private bool Enabled(int id) => id switch
    {
        0 or 4 => !WiFi,
        2 or 3 => !Training,
        7 => Total > 2 && Mode != 6,
        >=8 and <=10 => Total > 2 && Mode != 6 && _raw[0x2D] != 0 && id - 7 < Total,
        >=11 and <=13 => id - 10 >= Humans && id - 10 < Total && !LocalSlot(id - 10),
        >=14 and <=16 => id - 13 >= Humans && id - 13 < Total,
        >=17 and <=19 => OfflineVs && id - 16 < Total,
        _ => true
    };

    /// <summary>The links of the records, and those 0x02162BE8, 0x021633AC, 0x021633EE, 0x0216352C and 0x02163624 change.</summary>
    private int Link(int id, int dir)
    {
        var w = Widgets[id];
        return dir switch
        {
            0 when OfflineVs && id is >= 14 and <= 16 => id + 3,
            0 => w.L,
            2 when OfflineVs && id is >= 8 and <= 10 => id + 9,
            1 => Training && id is 5 or 6 ? 4 : w.U,
            2 => w.R,
            _ when id == 10 && WiFi => 3,
            _ => id == 4 ? Total <= 2 || Mode == 6 ? 6 : 7 : id == 7 ? _raw[0x2D] != 0 ? 8 : 11 : w.D
        };
    }

    private void Move(int dir)
    {
        int id = _focus;
        for (int i = 0; i < Widgets.Length; i++)
        {
            id = Link(id, dir);
            if (id > 0 && Enabled(id)) { FocusOn(id); return; }
        }
    }

    private void FocusOn(int id)
    {
        if (id != _focus) _game.Platform.Sound.PlayEffect(0x78, 3);
        _focus = id;
        _help.Show(id == 2 ? _game.Globals.Battle.I32(0x10) + 10 : Widgets[id].Msg);
    }

    private void Decide()
    {
        if (!Enabled(_focus)) return;
        var comm = _game.Comm.Wrappers;
        switch (_focus)
        {
            case 1: Ok(); return;
            case 2:
                BitConverter.TryWriteBytes(_raw.AsSpan(0x10), (_game.Globals.Battle.I32(0x10)+1)%3);
                if (_sends) comm.SendRule(_game.Globals.Battle.I32(0x10));
                break;
            case 3:
                int t = Array.IndexOf(Times, _game.Globals.Battle.I32(0x1C));
                BitConverter.TryWriteBytes(_raw.AsSpan(0x1C), Times[(t+1)%3]);
                if (_sends) comm.SendSetting1C(_game.Globals.Battle.I32(0x1C));
                break;
            case 4:
                SetCount(4 - Humans < CpuCount + 1 ? Humans == 1 ? 1 : 0 : CpuCount + 1);
                if (_sends) comm.SendCpuCount(CpuCount);
                break;
            case 5: _raw[0x2B] ^= 1; if (_sends) comm.SendSetting2B(_raw[0x2B]); break;
            case 6: _raw[0x2C] ^= 1; if (_sends) comm.SendSetting2C(_raw[0x2C]); break;
            case 7: _raw[0x2D] ^= 1; if (_sends) comm.SendTeamFlag(_raw[0x2D]); break;
            case >=8 and <=10:
                int team = 0x2E + _focus - 7;
                _raw[team] = (byte)((_raw[team]+1)%(Total > 3 ? 3 : 2));
                CheckTeams();
                break;
            case >=11 and <=13:
                int slot = _focus - 10;
                _raw[0x34 + slot] = Levels[(Array.IndexOf(Levels,_raw[0x34 + slot])+1)%3];
                if (_sends) comm.SendCpuLevel(slot, _raw[0x34 + slot]);
                break;
            case >=17 and <=19:
                _game.LocalPlay.TogglePlayer(_focus - 16);
                break;
            case >=14 and <=16:
                if (_disconnect is not null && !_disconnect.TryFinish()) return;
                _game.Globals.Stage.Set8(1, _focus - 13); // 0x020AFEDD, 0x021641B8
                _game.Platform.Sound.PlayEffect(0x78, 0);
                Leave(2); return;
        }
        int spark = _focus switch { 2 => 11, 3 => 12, 4 => 13, >=8 and <=10 => _focus + 6, >=11 and <=13 => _focus + 6, _ => -1 };   // record +0x2C
        if (spark >= 0) _sparks[spark - 11].SetMotion(0x850006);
        _help.Show(_focus == 2 ? _game.Globals.Battle.I32(0x10) + 10 : Widgets[_focus].Msg);
        _game.Platform.Sound.PlayEffect(0x78, 0);
    }

    /// <summary>0x021639F4.</summary>
    private void Back()
    {
        if (!Enabled(0) || _disconnect is not null && !_disconnect.TryFinish()) return;
        _game.Platform.Sound.PlayEffect(0x78, 1);
        Leave(1);
    }

    private void Ok() => _steps ??= Confirm().GetEnumerator();

    /// <summary>0x021642A8, the bar's callback +0x38.</summary>
    private void TimeUp()
    {
        if (_disconnect!.Triggered) return;
        _steps = Press().GetEnumerator();

        IEnumerable<int> Press()
        {
            if (_window.Open)
            {
                _window.RequestClose();
                while (_window.Open) yield return 0;
            }
            _locked = true;
            foreach (int f in Confirm()) yield return f;
        }
    }

    /// <summary>0x02163A24. <c>yield return</c> is a frame the handler waits.</summary>
    private IEnumerable<int> Confirm()
    {
        var comm = _game.Comm.Wrappers;
        if (_sends && _disconnect!.Triggered) yield break;
        // Team mode needs opponents on different teams.
        if (_raw[0x2D] != 0 && Total > 2 && !_raw.AsSpan(0x2E, Total).ContainsAnyExcept((byte)0))
        {
            _locked = true;
            _window.Show(0x7C);
            _game.Platform.Sound.PlayEffect(0x78, 2);
            while (!_window.Closed) yield return 0;
            _locked = false;
            yield break;
        }
        _bar?.StopCountdown();                                         // 0x02163B60
        _exit = 0;
        _game.Globals.Save.Image.Data.AsSpan(0xAB8, 0x4C).CopyTo(_game.Globals.PlayerRecords.Of(_game.Globals.Battle.I32(8)));   // FUN_02070CF0
        _game.Platform.Sound.PlayEffect(0x78, 0);
        // teams 0 and 2 only: 2 becomes 1. (The branch 0x02163C1C for everybody on team 0 cannot be reached.)
        if (Total > 2 && _raw[0x2D] != 0 && !_raw.AsSpan(0x2E, Total).Contains((byte)1))
        {
            for (int i = 0; i < Total; i++)
            {
                if (_raw[0x2E + i] != 2) continue;
                _raw[0x2E + i] = 1;
                if (_sends) comm.SendTeam(i, 1);
            }
            for (int i = 0; i < 0x1E; i++) yield return 0;             // 0x02163DA4
        }
        if (!_sends) { Leave(0); yield break; }
        comm.SendReady(comm.LocalSlot);
        if (!AllReady) _window.Show(0x4B);
        _locked = true;
        // the task 0x021641F4
        do yield return 0; while (!AllReady);
        comm.SendWiFiMessage105();
        comm.StopVoice();
        comm.BeginExchange(_game.Globals.Save.Image.Data.AsSpan(0xAB8, 0x4C));                             // FUN_020883F4
        while (!comm.ExchangeDone) yield return 0;
        comm.BeginDeckExchange(_game.Globals.Save.Image.Data.AsSpan(0xB04 + _raw[0x24] * 0x5C, 0x5C));      // 0x0208846C
        while (!comm.ExchangeDone) yield return 0;
        comm.SendCpuPlayers();
        comm.SendSeed(OsTicks.LowWord(_game.Platform.Clock));                                               // OS_GetTick
        yield return 0;
        comm.StartSync();
        yield return 0;
        comm.SendProceed();
        comm.BeginBarrier();
        while (!comm.StepBarrier()) yield return 0;
        _game.Comm.ClearReady();
        _game.Comm.ClearProceed();
        Leave(_exit);
    }

    private bool AllReady
    {
        get
        {
            for (int i = 1; i < _game.Globals.Battle.I32(4); i++) if (!_game.Comm.IsReady(i)) return false;
            return true;
        }
    }

    /// <summary>0x02164344 (code 3), 0x02164320 (code 4).</summary>
    private void GroupOver(int code)
    {
        _game.Comm.Wrappers.StopVoice();
        Leave(code);
    }

    /// <summary>0x02163968.</summary>
    private void Leave(int code)
    {
        _exit = code; _phase = 2;
        _steps = null;
        _game.Fade.Start(FadeKind.ToBlack, 1);
    }

    public void Update()
    {
        if (Finished) return;
        var input = _game.Platform.Input;
        if (Total < MinimumSlots) SetCount(MinimumSlots - 1);
        if (OfflineVs && !Enabled(_focus)) FocusOn(4);
        _repeat.Update(input); _frames++;_ruleHeader.Update();_confirm.Update();_focusPulse.Update();
        foreach (var s in _sparks) s.Update();
        _window.Update();
        _disconnect?.Update();
        _bar?.Update();
        if (_phase == 0)
        {
            if (_game.Fade.Step()) _phase = 1;
        }
        else if (_phase == 2)
        {
            if (_game.Fade.Step())
            {
                _bar?.End();                                           // 0x02163820
                _disconnect?.End();
                _game.Globals.Director.ExitCode = _exit;
                if (Group) AlWidgetState.InputLockAll = false;
                Finished = true;
                return;
            }
        }
        else if (_steps is { } steps)
        {
            if (!steps.MoveNext() && _steps == steps) _steps = null;
        }
        else if (!_locked) HandleInput(input);
        _help.Update();
        Draw();
    }

    private void HandleInput(InputState input)
    {
        var keys = (PadButtons)((uint)input.Trigger | _repeat.Repeat);
        if ((keys & PadButtons.Left) != 0) Move(0);
        else if ((keys & PadButtons.Up) != 0) Move(1);
        else if ((keys & PadButtons.Right) != 0) Move(2);
        else if ((keys & PadButtons.Down) != 0) Move(3);
        if ((input.Trigger & PadButtons.B) != 0) Back();
        else if ((input.Trigger & PadButtons.Start) != 0) Ok();
        else if ((input.Trigger & PadButtons.A) != 0) Decide();
        else if (input.TouchEdge())
        {
            for (int i = 0; i < Widgets.Length; i++)
            {
                if (!Enabled(i) || !Hit(i, input.TouchX, input.TouchY)) continue;
                if (i >= 17) { FocusOn(i); Decide(); return; }
                switch (NativeTouch.Dispatch(input, true, i == _focus, i < 2))
                {
                    case TouchDispatch.Focus: FocusOn(i); break;
                    case TouchDispatch.Activate when i == 0: Back(); break;
                    case TouchDispatch.Activate when i == 1: Ok(); break;
                    case TouchDispatch.Activate: Decide(); break;
                }
                return;
            }
        }
    }

    /// <summary>The touch boxes the static initializer 0x0216A7A4 writes into the records.</summary>
    private static bool Hit(int id, int x, int y)
    {
        var (l, t, r, b) = id switch
        {
            0 => (-48, -16, 0, 0), 1 => (-128, -12, 0, 12), 2 => (-24, -8, 24, 8), <= 13 => (-16, -8, 16, 8), >= 17 => (-14, -10, 15, 10), _ => (-72, -8, 72, 8)
        };
        x -= Widgets[id].X; y -= Widgets[id].Y;
        return x >= l && x < r && y >= t && y < b;
    }

    /// <summary>0x02162806: the text of a slot, UTF-16 for a player's name and for the owner of a received deck.</summary>
    private TextCanvas SlotText(int slot)
    {
        int source = _raw[0x20 + slot], index = _raw[0x24 + slot];
        var save = _game.Globals.Save.Image.Data;
        if (slot < (_game.Comm.Wrappers.IsActive ? _game.Globals.Battle.I32(4) : 0))
        {
            var name = new TextCanvas(_nameFont, 224, 16);
            name.PrintWide(_game.Globals.PlayerRecords.Of(slot)[..0x14]);
            return name;
        }
        if (source == 2)
        {
            var owner = new TextCanvas(_nameFont, 224, 16);
            owner.PrintWide(save.AsSpan(0x1CFC + index * 0x4C, 0x14));                                     // FUN_02072050
            owner.PrintWide(System.Text.Encoding.Unicode.GetBytes("\u30C7\u30C3\u30AD"));                   // 0x02162942
            return owner;
        }
        byte[] record = source switch
        {
            0 => save.AsSpan(0xB04 + index * 0x5C, 0x5C).ToArray(),
            1 or 7 or 8 => _deckRes.Read($"deck/{_game.Tables!.DeckFolders[source]}/{index:D3}.bin"),
            _ => []
        };
        var text = new TextCanvas(_font, 224, 16);
        if (record.Length >= 0x5A) text.Print(VsSceneArt.CString(record.AsSpan(0x40, 0x1A).ToArray(), 0));
        return text;
    }

    private void Draw()
    {
        var p = _game.Platform;
        var screen = p.BottomScreen;
        _help.Draw(p.TopScreen);
        void Label(IScreen target, int x, int y, int width, string label)
        {
            var text = new TextCanvas(_font, width, 16);
            text.Print(label);
            text.Draw(target, x, y);
        }
        _info.ScrollX = -(_frames + 1 >> 2); _info.ScrollY = _frames + 1 >> 2;
        _info.Draw(screen);
        int gx = Math.Min(0, -256 + 32 * _frames);                     // the widget +0x7C comes in, 8 frames
        _rules.DrawAt(screen, gx, 0);
        void S(int motion,int x,int y) => VsSceneArt.Draw(_bank, motion, x + gx, y, screen);
        void Sprite(int i, int motion = 0) => S(motion != 0 ? motion : _sprites[i].Motion, _sprites[i].X, _sprites[i].Y);
        void W(int id, int motion, int disabled) => S(Enabled(id) ? motion : disabled, Widgets[id].X, Widgets[id].Y);
        int total = Total, humans = Humans;
        bool teams = total > 2 && _raw[0x2D] != 0;
        _ruleHeader.X = _sprites[0].X + gx;
        _ruleHeader.Draw(screen);
        if (total <= 2 || Mode == 6) Sprite(1);
        if (Training) { Sprite(2); Sprite(3); }
        if (WiFi) Sprite(4);                                           // 0x02162C08
        if (teams && Mode != 6) Sprite(5);
        for (int i = humans; i < 4; i++) Sprite(5 + i, i < total ? 0x85000E + i : 0x85000A + i);            // 0x02163630
        for (int i = Math.Max(total, 2); i < 4; i++) Sprite(7 + i);
        for (int i = 0; i < total && i < 4; i++) SlotText(i).Draw(screen, 0x20 + gx, 0x51 + i * 0x18);
        W(2, 0x850013 + 2*Math.Clamp(_game.Globals.Battle.I32(0x10),0,2), 0x850009);
        W(3, 0x850019 + 2*Math.Max(0,Array.IndexOf(Times,_game.Globals.Battle.I32(0x1C))), 0x85000E);
        W(4, 0x85001F + 2*CpuCount, 0x85003F);
        W(5, _raw[0x2B] != 0 ? 0x85002D : 0x85002E, 0x85003E);
        W(6, _raw[0x2C] != 0 ? 0x85002D : 0x85002E, 0x85003E);
        W(7, _raw[0x2D] != 0 ? 0x85002D : 0x85002E, 0x85002F);
        for (int i = 1; i < 4; i++)
        {
            W(7 + i, 0x850030 + 2*_raw[0x2E + i], 0x85003E);
            W(10 + i, 0x850027 + 2*Math.Max(0,Array.IndexOf(Levels,_raw[0x34 + i])), 0x85003E);
        }
        for (int i = 0; i < _sparks.Length; i++)
        {
            if (i < 3 && Training && i != 2 || i == 2 && WiFi) continue;   // 0x02162BC0
            var (x, y, _) = _sprites[11 + i];
            if (i >= 3) (x, y) = (x + Widgets[5 + i].X, y + Widgets[5 + i].Y);                             // children of the widgets 8 to 13
            (_sparks[i].X, _sparks[i].Y) = (x + gx, y);
            _sparks[i].Draw(screen);
        }
        if (gx == 0) _confirm.Draw(screen);
        if (LocalPlayers > 1)
        {
            for (int i = 1; i < total; i++)
            {
                if (!LocalSlot(i)) continue;
                var level = Widgets[10 + i];
                Gfx.Fill(screen, gx + 4, level.Y - 8, 26, 16, 0xFF172232);
                VsSceneArt.Draw(_slotTags, 0x500000 + i, gx + 17, level.Y, screen);
                Gfx.Fill(screen, level.X + gx - 15, level.Y - 7, 30, 14, 0xFF172232);
                Label(screen, level.X + gx - 9, level.Y - 8, 25, "Pad");
            }
            Gfx.Fill(screen, gx + 178, 24, 75, 16, 0xFF172232);
            Label(screen, gx + 182, 24, 68, $"{Total} fighters");
        }
        var w = Widgets[_focus];
        if (_focus >= 17)
        {
            int slot = _focus - 16;
            Gfx.Fill(p.TopScreen, 14, 128, 226, 48, 0xFF000000);
            Label(p.TopScreen, 16, 130, 222, $"Switch {slot + 1}P to {(LocalSlot(slot) ? "computer" : "player")}");
            Label(p.TopScreen, 16, 146, 222, $"Players  {LocalPlayers}     CPU  {Total - LocalPlayers}");
        }
        else if (OfflineVs && _focus == 4)
        {
            Gfx.Fill(p.TopScreen, 14, 128, 226, 48, 0xFF000000);
            Label(p.TopScreen, 16, 130, 222, "Choose the number of fighters.");
            Label(p.TopScreen, 16, 146, 222, "Select a tag to switch control.");
        }
        S(0x850000 + w.Motion,w.X,w.Y);
        _bar?.Draw(screen);
        if (gx == 0 && !WiFi) VsSceneArt.Draw(_buttons,0x510000,256,192,screen);
        if (_window.Open) _window.Draw(screen);
    }
}

internal static class VsSceneArt
{
    public static (DstxBank, AlmtMotionSet) Bank(ResourceManager res,int id)
        => (new DstxBank(res.Read(id,(byte)'@')),new AlmtMotionSet(res.Read(id,(byte)'A')));
    public static TileBackground Background(ResourceManager res,string path,string? ncl=null)
    {
        var image = DsigImage.Load(res,path+".dig");
        if (ncl is not null) CommuMenuTopPage.ApplyNcl(image,res.Read(ncl));
        return new TileBackground(image,AltmMap.Load(res,path+".atm"));
    }
    public static void Draw((DstxBank Bank,AlmtMotionSet Motions) bank,int id,int x,int y,IScreen screen)
    {
        var actor = new SpriteActor(bank.Bank,bank.Motions,id) { X=x,Y=y };
        actor.Draw(screen);
    }
    public static byte[] CString(byte[] b,int start)
    {
        int end = Array.IndexOf(b,(byte)0,start);
        return b[start..(end<0?b.Length:end)];
    }
    /// <param name="tiles">A text on a background layer (<see cref="TextCanvas"/>).</param>
    public static void Text(AlftFont font,byte[] bytes,IScreen screen,int x,int y,int palette,bool tiles=false,int width=224)
    {
        var canvas = new TextCanvas(font,width,16,tiles:tiles) { PaletteIndex=palette };
        canvas.Print(bytes); canvas.Draw(screen,x,y);
    }
    /// <summary>The same for a UTF-16 text (vfunc 0x6C), as the player names are stored.</summary>
    public static void TextWide(AlftFont font,ReadOnlySpan<byte> utf16,IScreen screen,int x,int y,int palette)
    {
        var canvas = new TextCanvas(font,224,16) { PaletteIndex=palette };
        canvas.PrintWide(utf16); canvas.Draw(screen,x,y);
    }
}
