using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov07;
using PadRepeat = Jus.Game.Scenes.Ov07.PadRepeat;

namespace Jus.Game.Scenes.Ov01;

/// <summary>Original StageSelect (0x0215F740, 0x0215FC68), local mode 0.
/// The list is filtered by the stage unlock bitset, and its selection is committed by 0x02161CB0.
/// Uses the existing StageView camera/layer implementation for the top screen.</summary>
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
    private int _phase, _cursor, _scroll, _frames, _exit;
    private bool _scrollPreview,_staticPreview;
    private readonly SpriteActor _stageHeader;
    private readonly PaletteAnimation _cursorPulse;
    private int _slide=256,_titleFrame;
    public int ScrollRow=>_scroll;
    public bool PreviewOnBottom=>_scrollPreview;
    public bool SmallMap=>_staticPreview;
    public bool Finished { get; private set; }
    public IReadOnlyList<int> Unlocked => _unlocked;
    public int SelectedStage => _unlocked.Length == 0 ? -1 : _unlocked[_cursor];
    public bool InputEnabled => _phase == 1;

    public VsStageSelectScene(JusGame game)
    {
        _game = game;
        var p = game.Platform;
        var tables = game.Tables ?? throw new InvalidDataException("StageSelect requires the exported stage tables.");
        var res = new ResourceManager(p.Assets);
        res.Mount("stageselect/stageselect.aar");
        res.Mount("stageselect/st_obj.aar");
        res.Mount("stageselect/st_top_obj.aar");
        res.Mount("Common/title_icon_2d.aar");
        res.Mount("Common/button.aar");
        _info = VsSceneArt.Background(res, "info/bg", "JArena/arena_bg.ncl");
        _list = VsSceneArt.Background(res, "stageselect/st_sel00");
        _frame = VsSceneArt.Background(res, "stageselect/st_sel01");
        _icons = VsSceneArt.Bank(res, 0xA01000);
        _title = VsSceneArt.Bank(res, 0x810000);
        _objects = VsSceneArt.Bank(res, 0x800000);
        _stageHeader=new SpriteActor(_objects.Bank,_objects.Motions,0x800000){X=128,Y=0};
        _cursorPulse=new PaletteAnimation(_objects.Bank.Texture,0x11,3,5){P16=0x8df,P18=0,P1A=30,Flags1C=1};
        _buttons = VsSceneArt.Bank(res, 0x510000);
        _font = AlftFont.Load(p.Assets, "font/jskfont.aft");
        _names = res.Read("bin/stage.bin");
        var save = game.Globals.Save.Image.Data;
        // DAT_020B0C94 = save + 0x9DC; 0x02161DF4, 36 possible entries.
        _unlocked = Enumerable.Range(0, Math.Min(36, tables.Stages.Length))
            .Where(i => (save[0x9DC + i / 8] & (1 << (i % 8))) != 0).ToArray();
        int saved = Array.IndexOf(_unlocked, game.Globals.Battle.I32(0xC));
        _cursor = saved >= 0 ? saved : Math.Max(0, _unlocked.Length - 1);
        _scroll=Math.Clamp(_cursor,0,Math.Max(0,_unlocked.Length-6));
        SetPreview();
        game.PlayMusic(0x2F, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
    }

    private void SetPreview()
    {
        _titleFrame=0;_previewStage = new Stage();
        _preview = SelectedStage < 0 ? null : new StageViewPreview(_game, _previewStage, SelectedStage,_staticPreview);
    }

    private void Move(int delta)
    {
        if (_unlocked.Length == 0) return;
        int next = (_cursor + delta % _unlocked.Length + _unlocked.Length) % _unlocked.Length;
        if (next == _cursor) return;
        _cursor = next;
        while(_cursor+1>=_scroll+6&&_scroll+6<_unlocked.Length)_scroll++;
        while(_cursor-1<_scroll&&_scroll>0)_scroll--;
        SetPreview();
        _game.Platform.Sound.PlayEffect(0x78, 3);
    }

    private void Leave(int code)
    {
        if (code == 0)
        {
            if (SelectedStage < 0) return;
            BitConverter.TryWriteBytes(_game.Globals.Battle.Raw.AsSpan(0xC), SelectedStage);
        }
        _exit = code;
        _phase = 2;
        _game.Platform.Sound.PlayEffect(0x78, code == 1 ? 1 : 0);
        _game.Fade.Start(FadeKind.ToBlack, 1);
    }

    public void Update()
    {
        if (Finished) return;
        var input = _game.Platform.Input;
        _repeat.Update(input);
        _frames++;_slide=Math.Max(0,_slide-32);_titleFrame++;_stageHeader.Update();_cursorPulse.Update();
        if (_phase == 0)
        {
            if (_game.Fade.Step()) _phase = 1;
        }
        else if (_phase == 2)
        {
            if (_game.Fade.Step()) { _game.Globals.Director.ExitCode = _exit; Finished = true; return; }
        }
        else if (_scrollPreview)
        {
            if ((input.Trigger & (PadButtons.Start | PadButtons.B)) != 0)
            {
                _scrollPreview = false;
                _preview?.LeaveScroll();
            }
            else if((input.Trigger&PadButtons.Y)!=0)ToggleSmallMap();
        }
        else
        {
            var keys = (PadButtons)((uint)input.Trigger | _repeat.Repeat);
            if ((keys & PadButtons.Up) != 0) Move(-1);
            else if ((keys & PadButtons.Down) != 0) Move(1);
            else if ((keys & PadButtons.Left) != 0) Move(_cursor==0?_unlocked.Length-1:-Math.Min(6,_cursor));
            else if ((keys & PadButtons.Right) != 0) Move(_cursor==_unlocked.Length-1?-_cursor:Math.Min(6,_unlocked.Length-1-_cursor));
            if ((input.Trigger & PadButtons.B) != 0) Leave(1);
            else if ((input.Trigger & PadButtons.A) != 0) Leave(0);
            else if((input.Trigger&PadButtons.Select)!=0&&_unlocked.Length>0)
                Move((int)(_game.BattleRandom.Next()%(uint)_unlocked.Length)-_cursor);
            else if((input.Trigger&PadButtons.Y)!=0)ToggleSmallMap();
            else if ((input.Trigger & PadButtons.Start) != 0 && _preview is not null)
            {
                _scrollPreview = true; _preview.EnterScroll();
            }
            else if (input.TouchEdge() && input.TouchY >= 28 && input.TouchY < 172 && input.TouchX<239)
            {
                int row = _scroll + (input.TouchY - 24) / 24;
                if (row < _unlocked.Length)
                {
                    if (NativeTouch.Dispatch(input,true,row==_cursor)==TouchDispatch.Activate) Leave(0);
                    else Move(row - _cursor);
                }
            }
            else if(input.TouchEdge()&&input.TouchY>=172)
            {
                if(input.TouchX>=232)Leave(1);
                else if(input.TouchX>=182)ToggleSmallMap();
                else if(input.TouchX>=132&&_unlocked.Length>0)Move((int)(_game.BattleRandom.Next()%(uint)_unlocked.Length)-_cursor);
                else if(input.TouchX>=82&&_preview is not null){_scrollPreview=true;_preview.EnterScroll();}
            }
        }
        _preview?.Update(input);
        _previewStage.Update();
        Draw();
    }

    private void ToggleSmallMap()
    {
        _staticPreview=!_staticPreview;SetPreview();
        if(_scrollPreview)_preview?.EnterScroll();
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
        if (SelectedStage >= 0 && !_scrollPreview)
        {
            int x=Math.Max(0,256-_titleFrame*32);
            VsSceneArt.Draw(_title, 0x810000, 128+x, 0, previewScreen);
            VsSceneArt.Draw(_icons, Icon(SelectedStage), 14+x, 17, previewScreen);
            VsSceneArt.Text(_font, Name(SelectedStage), previewScreen, 24+x, 10, 2);
        }
        _info.ScrollX=-(_frames>>2);_info.ScrollY=_frames>>2;_info.Draw(listScreen);
        if(_scrollPreview)
        {
            VsSceneArt.Draw(_buttons,_staticPreview?0x510004:0x510002,206,192,previewScreen);
            VsSceneArt.Draw(_buttons,0x510008,106,192,previewScreen);
            return;
        }
        int gx=_slide;
        _list.DrawAt(listScreen,gx,0);_frame.DrawAt(listScreen,gx,0);
        _stageHeader.Draw(listScreen);
        for(int r=0;r<6&&_scroll+r<_unlocked.Length;r++)
        {
            int i=_scroll+r,id=_unlocked[i],y=24+r*24;
            if(i==_cursor)VsSceneArt.Draw(_objects,0x800002,132+gx,y+16,listScreen);
            int x=10+gx;
            if((_game.Globals.Save.Image.Data[0x9E4+id/8]&(1<<(id%8)))!=0)
                VsSceneArt.Draw(_objects,0x800009,5+gx,y+10,listScreen);
            int a=(sbyte)_names[id*8+5],b=(sbyte)_names[id*8+6];
            if(a is >=0 and <3)VsSceneArt.Draw(_objects,0x80000A+a,214+gx,y+10,listScreen);
            if(b is >=0 and <3)VsSceneArt.Draw(_objects,0x80000D+b,190+gx,y+10,listScreen);
            VsSceneArt.Draw(_icons,Icon(id),x+10,y+12,listScreen);
            VsSceneArt.Text(_font,Name(id),listScreen,x+24,y+4,0);
        }
        if(_unlocked.Length>6)
        {
            VsSceneArt.Draw(_objects,0x800003,247+gx,40,listScreen);
            VsSceneArt.Draw(_objects,0x800007,247+gx,160,listScreen);
            int y=52+(_unlocked.Length==6?0:_scroll*96/(_unlocked.Length-6));
            VsSceneArt.Draw(_objects,0x800005,247+gx,y,listScreen);
        }
        if(gx==0)
        {
            VsSceneArt.Draw(_buttons,0x510000,256,192,listScreen);
            VsSceneArt.Draw(_buttons,_staticPreview?0x510004:0x510002,206,192,listScreen);
            VsSceneArt.Draw(_buttons,0x510006,106,192,listScreen);
            VsSceneArt.Draw(_buttons,0x51000A,156,192,listScreen);
        }
    }
}

/// <summary>RuleSelect local VS CPU mode 2 (0x02161F3C).
/// Layout and focus links are the original 0x0216CEE8 widget records; state updates
/// follow the Thumb handlers 0x02163DD4..0x021641A6.</summary>
public sealed class VsRuleSelectScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly byte[] _raw;
    private readonly AlftFont _font;
    private readonly CommonInfo _help;
    private readonly ResourceManager _deckRes;
    private readonly TileBackground _info, _rules;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _bank, _buttons;
    private readonly PadRepeat _repeat = new();
    private int _phase, _frames, _exit;
    private int _focus = 2;
    private readonly Jus.Game.Scenes.Ov05.Ov05MessageWindow _window;
    private readonly PaletteAnimation _focusPulse;
    private readonly SpriteActor _ruleHeader,_confirm;
    public int? Message=>_window.Open?_window.MessageId:null;
    public int Mode{get;}
    public bool Training=>Mode is 4 or 5;
    private static readonly int[] Times = [0x116F, 0x224F, 0x332F];
    private static readonly byte[] Levels = [3, 6, 1];
    // table 0x0216CEE8: x, y, links left/up/right/down, focus motion, message.
    private static readonly (int X,int Y,int L,int U,int R,int D,int Motion,int Msg)[] Widgets =
    [
        (0,0,0,0,0,0,0,0), (255,15,1,13,1,4,0x36,23),
        (66,32,4,16,3,5,0x37,10), (149,32,2,16,4,6,0x38,13),
        (226,32,3,13,2,7,0x39,16), (78,54,7,2,6,14,0x3A,14),
        (155,54,5,3,7,11,0x3A,15), (233,54,6,4,5,8,0x3A,19),
        (236,112,11,7,14,9,0x3D,21), (236,136,12,8,15,10,0x3D,21),
        (236,160,13,9,16,4,0x3D,21), (207,112,14,6,8,12,0x3C,17),
        (207,136,15,11,9,13,0x3C,17), (207,160,16,12,10,3,0x3C,17),
        (104,112,8,5,11,15,0x3B,18), (104,136,9,14,12,16,0x3B,18),
        (104,160,10,15,13,2,0x3B,18)
    ];
    public bool Finished { get; private set; }
    public bool InputEnabled => _phase == 1;
    public int Focus => _focus;
    public int CpuCount => _raw[0x33];

    public VsRuleSelectScene(JusGame game,int mode=2)
    {
        _game = game; _raw = game.Globals.Battle.Raw;
        // Scene07_Create 0206EB10: return from deck selection remaps 2->3 and 4->5.
        bool returning=game.Globals.Director.Unk14!=0;
        Mode=returning?mode switch{2=>3,4=>5,_=>mode}:mode;
        var p = game.Platform;
        var res = new ResourceManager(p.Assets);
        res.Mount("ruleselect/ruleselect.aar");
        res.Mount("ruleselect/rule_button.aar");
        res.Mount("Common/button.aar");
        _info = VsSceneArt.Background(res, "info/bg", "JArena/arena_bg.ncl");
        _rules = VsSceneArt.Background(res, "ruleselect/rule_sel00");
        _bank = VsSceneArt.Bank(res, 0x850000);
        _buttons = VsSceneArt.Bank(res, 0x510000);
        _font = AlftFont.Load(p.Assets, "font/jskfont.aft");
        _help = new CommonInfo(game, 6);
        _window=new(game,CommWinMessages.Load(p.Assets),_font);
        _focusPulse=new(_bank.Bank.Texture,0x32,4,5){P16=0x8df,P18=0,P1A=30,Flags1C=1};
        _ruleHeader=new(_bank.Bank,_bank.Motions,0x850000){X=128,Y=0};
        _confirm=new(_bank.Bank,_bank.Motions,0x850002){X=255,Y=15};
        _deckRes = new ResourceManager(p.Assets);
        _deckRes.Mount("deck/Deck.aar");
        // Initial offline count and level defaults at the tail of RuleSelect_Add.
        SetCount(Math.Clamp(CpuCount, 1, 3));
        for (int i = 0; i < 4; i++) if (_raw[0x34 + i] == 0) _raw[0x34 + i] = 3;
        _help.Show(game.Globals.Battle.I32(0x10) + 10);
        if (Mode is 3 or 5)
        {
            _focus = Math.Clamp(13 + game.Globals.Stage.Raw[1], 14, 16);
            game.Globals.Director.Unk14 = 0;
            _help.Show(Widgets[_focus].Msg);
        }
        else if(Training){_focus=5;_help.Show(14);}
        game.PlayMusic(0x2F, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
    }

    private void SetCount(int cpu)
    {
        _raw[0x33] = (byte)cpu;
        BitConverter.TryWriteBytes(_raw.AsSpan(0), cpu + 1);
        if (cpu == 1) _raw[0x2D] = 0;
        if (cpu == 2)
            for (int i = 0; i < 4; i++) if (_raw[0x2E+i] == 2) _raw[0x2E+i] = 1;
    }

    private bool Enabled(int id) => id switch
    {
        2 or 3 => !Training,
        7 => CpuCount > 1,
        >=8 and <=10 => _raw[0x2D] != 0 && id - 7 <= CpuCount,
        >=11 and <=13 => id - 10 <= CpuCount,
        >=14 and <=16 => id - 13 <= CpuCount,
        _ => true
    };

    private void Move(int dir)
    {
        int id = _focus;
        for (int i = 0; i < Widgets.Length; i++)
        {
            var w = Widgets[id];
            id = dir switch { 0 => w.L, 1 => w.U, 2 => w.R, _ => w.D };
            if (id > 0 && Enabled(id))
            {
                if (id != _focus) _game.Platform.Sound.PlayEffect(0x78, 3);
                _focus = id;
                _help.Show(id == 2 ? _game.Globals.Battle.I32(0x10) + 10 : wFor(id));
                return;
            }
        }
        static int wFor(int i) => Widgets[i].Msg;
    }

    private void Decide()
    {
        if (!Enabled(_focus)) return;
        switch (_focus)
        {
            case 1: Leave(0); return;
            case 2: BitConverter.TryWriteBytes(_raw.AsSpan(0x10), (_game.Globals.Battle.I32(0x10)+1)%3); break;
            case 3:
                int t = Array.IndexOf(Times, _game.Globals.Battle.I32(0x1C));
                BitConverter.TryWriteBytes(_raw.AsSpan(0x1C), Times[(t+1)%3]); break;
            case 4: SetCount(CpuCount == 3 ? 1 : CpuCount + 1); break;
            case 5: _raw[0x2B] ^= 1; break;
            case 6: _raw[0x2C] ^= 1; break;
            case 7: _raw[0x2D] ^= 1; break;
            case >=8 and <=10:
                int team = 0x2E + _focus - 7;
                _raw[team] = (byte)((_raw[team]+1)%(CpuCount == 3 ? 3 : 2)); break;
            case >=11 and <=13:
                int slot = 0x34 + _focus - 10;
                _raw[slot] = Levels[(Array.IndexOf(Levels,_raw[slot])+1)%3]; break;
            case >=14 and <=16:
                _game.Globals.Stage.Set8(1, _focus - 13); // 0x020AFEDD, 0x021641B8
                Leave(2); return;
        }
        _help.Show(_focus == 2 ? _game.Globals.Battle.I32(0x10) + 10 : Widgets[_focus].Msg);
        _game.Platform.Sound.PlayEffect(0x78, 0);
    }

    private void Leave(int code)
    {
        // Team mode needs opponents on different teams.
        if (code == 0 && _raw[0x2D] != 0 && _raw.AsSpan(0x2E, CpuCount+1).ToArray().Distinct().Count() < 2)
        { _game.Platform.Sound.PlayEffect(0x78, 2);_window.Show(0x7C);_phase=3;return; }
        if(code==0&&_raw[0x2D]!=0)
        {
            var teams=_raw.AsSpan(0x2E,CpuCount+1);
            if(!teams.Contains((byte)1))for(int i=0;i<teams.Length;i++)if(teams[i]==2)teams[i]=1;
        }
        _exit = code; _phase = 2;
        _game.Platform.Sound.PlayEffect(0x78, code == 1 ? 1 : 0);
        _game.Fade.Start(FadeKind.ToBlack, 1);
    }

    public void Update()
    {
        if (Finished) return;
        var input = _game.Platform.Input;
        _repeat.Update(input); _frames++;_ruleHeader.Update();_confirm.Update();_focusPulse.Update();
        if (_phase == 0)
        {
            if (_game.Fade.Step()) _phase = 1;
        }
        else if (_phase == 2)
        {
            if (_game.Fade.Step()) { _game.Globals.Director.ExitCode = _exit; Finished = true; return; }
        }
        else if(_phase==3)
        {
            _window.Update();if(_window.Closed)_phase=1;
        }
        else
        {
            var keys = (PadButtons)((uint)input.Trigger | _repeat.Repeat);
            if ((keys & PadButtons.Left) != 0) Move(0);
            else if ((keys & PadButtons.Up) != 0) Move(1);
            else if ((keys & PadButtons.Right) != 0) Move(2);
            else if ((keys & PadButtons.Down) != 0) Move(3);
            if ((input.Trigger & PadButtons.B) != 0) Leave(1);
            else if ((input.Trigger & PadButtons.Start) != 0) Leave(0);
            else if ((input.Trigger & PadButtons.A) != 0) Decide();
        }
        _help.Update();
        Draw();
    }

    private byte[] DeckName(int player)
    {
        int source = _raw[0x20 + player], index = _raw[0x24 + player];
        var save = _game.Globals.Save.Image.Data;
        byte[] record = source switch
        {
            0 => save.AsSpan(0xB04 + index * 0x5C, 0x5C).ToArray(),
            2 => save.AsSpan(0x2BD4 + index * 0x5C, 0x5C).ToArray(),
            1 or 7 or 8 => _deckRes.Read($"deck/{_game.Tables!.DeckFolders[source]}/{index:D3}.bin"),
            _ => []
        };
        return record.Length >= 0x5A ? VsSceneArt.CString(record.AsSpan(0x40, 0x1A).ToArray(), 0) : [];
    }

    private void Draw()
    {
        var p = _game.Platform;
        _help.Draw(p.TopScreen);
        _info.ScrollX = -(_frames >> 2); _info.ScrollY = _frames >> 2;
        _info.Draw(p.BottomScreen);
        _rules.DrawOver(p.BottomScreen);
        void S(int id,int x,int y) => VsSceneArt.Draw(_bank, 0x850000+id, x, y, p.BottomScreen);
        _ruleHeader.Draw(p.BottomScreen);
        _confirm.Draw(p.BottomScreen);
        S(8,32,31); S(0xA,117,32); S(0xB,192,32);
        S(Training?9:0x13 + 2*Math.Clamp(_game.Globals.Battle.I32(0x10),0,2),66,32);
        S(Training?0xE:0x19 + 2*Math.Max(0,Array.IndexOf(Times,_game.Globals.Battle.I32(0x1C))),149,32);
        S(0x1F + 2*CpuCount,226,32);
        S(_raw[0x2B] != 0 ? 0x2D : 0x2F,78,54);
        S(_raw[0x2C] != 0 ? 0x2D : 0x2F,155,54);
        S(CpuCount == 1 ? 0x26 : _raw[0x2D] != 0 ? 0x2D : 0x2F,233,54);
        S(0xF,32,121); S(0xC,32,145); S(0xD,32,169);
        VsSceneArt.Text(_font, DeckName(0), p.BottomScreen, 32,81,0);
        for (int i = 0; i < CpuCount; i++)
        {
            int y = 112 + i*24;
            int level = Math.Max(0,Array.IndexOf(Levels,_raw[0x35+i]));
            S(0x27+2*level,207,y);
            if (_raw[0x2D] != 0) S(0x30+2*_raw[0x2F+i],236,y);
            // Deck name from the selected save or built-in record (0x02161F3C).
            VsSceneArt.Text(_font, DeckName(i+1), p.BottomScreen, 43,y-6,0);
        }
        var w = Widgets[_focus];
        S(w.Motion,w.X,w.Y);
        VsSceneArt.Draw(_buttons,0x510000,256,192,p.BottomScreen);
        if(_phase==3)_window.Draw(p.BottomScreen);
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
    public static void Text(AlftFont font,byte[] bytes,IScreen screen,int x,int y,int palette)
    {
        var canvas = new TextCanvas(font,224,16) { PaletteIndex=palette };
        canvas.Print(bytes); canvas.Draw(screen,x,y);
    }
}
