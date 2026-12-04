using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov05;

/// <summary>Input_Add 0x0215F41C. Original keyboard banks and Shift-JIS character table.
/// Local modes 0/1/2: new deck name, rename deck, player-record name.
/// Mode 4 imports offline deck passwords. Mode 3 registration depends on the deferred Wi-Fi service.
/// </summary>
public sealed class InputScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly TileBackground _keyboard,_numeric,_fontMap,_modeBg,_textBg;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _obj,_keys,_buttons;
    private readonly AlftFont _font;
    private readonly CommWinMessages _messages;
    private readonly Ov05MessageWindow _window;
    private readonly List<ushort> _value=[];
    private readonly PadRepeat _pad=new();
    private int _phase,_frame,_code,_caret,_page,_row,_column,_control,_scrollGroup,_scrollY;
    public int ScrollGroup=>_scrollGroup;
    public int ScrollY=>_scrollY;
    private int _previousPasswordGroup;
    private bool _controls;
    // ov05 0x02170BC8 / 0x0216D6A0 / 0x0216D6A8.
    private static readonly int[] ControlX=[28,52,76,132,164,188,220];
    private static readonly int[] ControlToKey=[0,1,3,4,6,7,8];
    private static readonly int[] KeyToControl=[0,1,1,2,3,3,4,5,6,6];
    // Records 7..11 are independent shortcut graphics (Select, B, L, R, Start),
    // not members of the horizontally linked control row (records 0..6).
    private static readonly int[] ShortcutX=[52,132,164,188,220];
    private static readonly int[] ShortcutIdle=[19,23,25,27,21];
    private static readonly int[] ShortcutPress=[20,24,26,28,22];
    private static readonly PadButtons[] ShortcutKeys=[PadButtons.Select,PadButtons.B,PadButtons.L,PadButtons.R,PadButtons.Start];
    private readonly SpriteActor[] _shortcutActors;
    private static readonly int[] EntryX=[50,50,31,40,22];
    private static readonly int[] PasswordX=[22,76,130,184];
    private static readonly int[] PasswordY=[67,67,67,67];
    private readonly SpriteActor _caretActor;
    private readonly SpriteActor[] _controlActors;
    private readonly SpriteActor _keyActor;
    private readonly PaletteAnimation? _keyPulse;
    public int FocusedKey=>_controls?-1:_row*10+_column;
    public int FocusedControl=>_controls?_control:-1;
    private static readonly int[] ControlMotions=[0,3,6,8,10,11,14];
    private static readonly int[] FocusMotions=[1,4,7,9,12,13,15];
    private static readonly int[] ModeBg=[0,0,1,2,3],Limits=[13,13,16,12,128],Cols=[13,13,16,4,4];
    private static readonly int[] Header=[1,1,0,2,3],Caption=[5,5,4,6,7];
    public int Mode { get; }
    public int Page=>_page;
    public int Caret=>_caret;
    public bool Ready=>_phase==1;
    public bool Finished { get; private set; }
    public Ov05MessageWindow Window=>_window;
    public byte[] ValueBytes=>_value.SelectMany(v=>new[]{(byte)(v>>8),(byte)v}).ToArray();
    public InputScene(JusGame game,int mode)
    {
        if(mode is <0 or >4)throw new ArgumentOutOfRangeException(nameof(mode));
        _game=game;Mode=mode;
        var assets=game.Platform.Assets;
        var r=new ResourceManager(assets);r.Mount("input/input.aar");
        r.Mount("input/obj.aar");r.Mount("input/obj_b.aar");r.Mount("Common/button.aar");
        _keyboard=VsSceneArt.Background(r,"input/input_bg0");
        _numeric=VsSceneArt.Background(r,"input/input_bg1");
        _fontMap=VsSceneArt.Background(r,"input/input_font");
        _modeBg=VsSceneArt.Background(r,$"input/mode_bg{ModeBg[mode]}");
        _textBg=VsSceneArt.Background(r,$"input/txt_bg{ModeBg[mode]}");
        _obj=VsSceneArt.Bank(r,0x800000);_keys=VsSceneArt.Bank(r,0x801000);_buttons=VsSceneArt.Bank(r,0x510000);
        _caretActor=new(_obj.Bank,_obj.Motions,0x80000A);
        // FUN_02160C00 creates the shared group-3 cursor at (+1,0),
        // not a distinct motion for each of the 80 collision-only keys.
        _keyActor=new(_keys.Bank,_keys.Motions,0x801010);
        if(_keys.Bank.Texture.Palette555.Length>0x41)
            _keyPulse=new PaletteAnimation(_keys.Bank.Texture,0x41,1,5)
            {P16=0x8df,P18=0x870,P1A=0x14,Flags1C=3};
        _controlActors=Enumerable.Range(0,7).Select(c=>new SpriteActor(_keys.Bank,_keys.Motions,0x801000+ControlMotions[c])).ToArray();
        _shortcutActors=Enumerable.Range(0,5).Select(c=>new SpriteActor(_keys.Bank,_keys.Motions,0x801000+ShortcutIdle[c])).ToArray();
        _font=AlftFont.Load(assets,"font/jskfont.aft");
        _messages=CommWinMessages.Load(assets);_window=new(game,_messages,_font);
        var g=game.Globals;
        if(mode==0)ComicDeck.ClearRecord(DeckSaveData.TempDeck(g));
        if(mode==1)
        {
            var rec=DeckSaveData.Deck(g.Save.Image.Data,g.Battle.Raw[0x24]);
            ReadName(rec.Slice(0x40,0x1A));
        }
        if(mode==2)ReadName(g.PlayerRecords.Of(0).Slice(0x14,0x20));
        if(mode==3){_page=2;_column=7;}
        _caret=_value.Count;game.Fade.Start(FadeKind.FromBlack,1);
    }
    private void ReadName(ReadOnlySpan<byte> name)
    {
        for(int i=0;i+1<name.Length&&name[i]!=0;i+=2)
            _value.Add((ushort)(name[i]<<8|name[i+1]));
    }
    private void Sound(int id)=>_game.Platform.Sound.PlayEffect(0x78,id);
    private void SetPage(int page){if(Mode==3)return;_page=page;_row=_column=0;_controls=false;Sound(6);}
    private bool Allowed(int row,int col)=>Mode==3 ? col>=7&&(row<3||row==3&&col==7) : !(_page==2&&row==4&&col>=7);
    public bool EnterGlyph(int row,int col)
    {
        if(row is <0 or >=8||col is <0 or >=10||!Allowed(row,col))return false;
        var p=InputGlyphs.Pages[_page];int i=(row*10+col)*2;
        ushort ch=(ushort)(p[i]<<8|p[i+1]);
        if(ch is 0x814A or 0x814B)
        {
            int target=Math.Min(_caret,_value.Count-1);
            if(target<0)return false;
            var m=InputGlyphs.Marks[ch==0x814A?1:0];
            for(int j=0;j<m.Length;j+=4)
                if(_value[target]==(ushort)(m[j]<<8|m[j+1]))
                {
                    _value[target]=(ushort)(m[j+2]<<8|m[j+3]);Sound(0xB);return true;
                }
            return false;
        }
        if(_caret>=Limits[Mode])return false;
        if(_caret<_value.Count)_value[_caret]=ch;else _value.Add(ch);
        _caret++;Sound(0xB);return true;
    }
    private void Backspace()
    {
        if(_caret>0){if(_caret<_value.Count)_value[--_caret]=0x8140;else{_value.RemoveAt(_value.Count-1);_caret=_value.Count;}Sound(1);}
        else{_code=1;_window.Show(0x6D);_phase=2;Sound(1);}
    }
    private void Submit()
    {
        _code=0;
        if(Mode==3){_window.Show(0x34);Sound(2);}
        else if(Mode==4){bool ok=DeckPassword.TryImport(_game,ValueBytes);_window.Show(ok?0x75:0x76);Sound(ok?0:2);}
        else{_window.Show(0x6C);Sound(0);}
        _phase=2;
    }
    private void Commit()
    {
        var g=_game.Globals;var name=ValueBytes;
        void Copy(Span<byte> d){d.Clear();name.AsSpan(0,Math.Min(name.Length,d.Length)).CopyTo(d);}
        if(Mode==0)Copy(DeckSaveData.TempDeck(g).AsSpan(0x40,0x1A));
        if(Mode==1)
        {
            int id=g.Battle.Raw[0x24],o=DeckSaveData.DeckOffset(id)+0x40;
            Copy(g.Save.Image.Data.AsSpan(o,0x1A));g.Save.Dirty.Add((o,0x1A));g.Save.AutoSaveRequested=true;_code=1;
        }
        if(Mode==2)Copy(g.PlayerRecords.Of(0).Slice(0x14,0x20));
    }
    private int X(int col)=>16+col*24+(col>(_page==2?6:4)?7:0);
    private void Control(int c)
    {
        if(c<3){SetPage(c);return;}
        if(c==3){Backspace();return;}
        if(c==4){if(_caret>0){--_caret;Sound(3);}else Sound(2);return;}
        if(c==5){if(_caret<_value.Count){++_caret;Sound(3);}else Sound(2);return;}
        Submit();
    }
    private void Handle()
    {
        var i=_game.Platform.Input;uint keys=(uint)i.Trigger|_pad.Update((uint)i.Held);
        if((i.Trigger&PadButtons.Start)!=0){Submit();return;}
        if((i.Trigger&PadButtons.B)!=0){Backspace();return;}
        if((i.Trigger&PadButtons.Select)!=0){SetPage((_page+1)%3);return;}
        if((i.Trigger&PadButtons.L)!=0){Control(4);return;}
        if((i.Trigger&PadButtons.R)!=0){Control(5);return;}
        // The native Input_Add widget records (+0x14..+0x1B) and 80-key
        // template are all zero. ALCollisionImp::vfunc_22 (021B1398)
        // tests half-open rectangles, so these widgets cannot be touched.
        // Do not invent nearest-key or entire-toolbar touch activation.
        if(_controls)
        {
            if((keys&(uint)PadButtons.Left)!=0)_control=_control==(Mode==3?3:0)?6:_control-1;
            if((keys&(uint)PadButtons.Right)!=0)_control=_control==6?(Mode==3?3:0):_control+1;
            if((keys&(uint)PadButtons.Down)!=0&&(Mode!=3||_control>4))
            {
                _controls=false;_row=0;_column=ControlToKey[_control];Sound(3);
            }
            if((i.Trigger&PadButtons.A)!=0)Control(_control);
        }
        else
        {
            int row=_row,col=_column;
            if((keys&(uint)PadButtons.Up)!=0)
            {
                if(row==0){_controls=true;_control=KeyToControl[col];}
                else row-=(_page==2&&Mode!=3&&row==5&&col>=7)?2:1;
            }
            if((keys&(uint)PadButtons.Down)!=0)row=Math.Min(Mode==3?3:7,row+((_page==2&&Mode!=3&&row==3&&col>=7)?2:1));
            if((keys&(uint)PadButtons.Left)!=0)col=Math.Max(Mode==3?7:0,col-1);
            if((keys&(uint)PadButtons.Right)!=0)col=Math.Min(9,col+1);
            if(Allowed(row,col)){if(row!=_row||col!=_column)Sound(3);_row=row;_column=col;}
            if(!_controls&&(i.Trigger&PadButtons.A)!=0&&!EnterGlyph(_row,_column))Sound(2);
        }
    }
    public void Update()
    {
        if(Finished)return;
        ++_frame;
        switch(_phase)
        {
            case 0: if(_game.Fade.Step())_phase=1;break;
            case 1: Handle();break;
            case 2:
                _window.Update();
                if(_window.Closed)
                {
                    bool accept=_window.MessageId==0x75||_window.Answer==0&&(_window.MessageId==0x6c||_window.MessageId==0x6d);
                    if(accept)
                    {
                        if(_code==0)Commit();
                        _game.Fade.Start(FadeKind.ToBlack,1);_phase=3;
                    }
                    else _phase=1;
                }
                break;
            case 3: if(_game.Fade.Step()){_game.Globals.Director.ExitCode=_code;Finished=true;return;}break;
        }
        if(Mode==4)
        {
            int group=_caret/16;
            if(group>_previousPasswordGroup&&group>3&&group<7)_scrollGroup++;
            if(group<_previousPasswordGroup&&group>2&&group<6&&_scrollGroup>0)_scrollGroup--;
            _previousPasswordGroup=group;
            int target=_scrollGroup*24;_scrollY+=Math.Clamp(target-_scrollY,-6,6);
        }
        _caretActor.Update();
        for(int j=0;j<_controlActors.Length;j++)
        {
            int motion=0x801000+(_controls&&_control==j?FocusMotions[j]:ControlMotions[j]);
            if(_controlActors[j].MotionId!=motion)_controlActors[j].SetMotion(motion);
            _controlActors[j].Update();
        }
        for(int j=0;j<_shortcutActors.Length;j++)
        {
            int motion=0x801000+((_game.Platform.Input.Held&ShortcutKeys[j])!=0?ShortcutPress[j]:ShortcutIdle[j]);
            if(_shortcutActors[j].MotionId!=motion)_shortcutActors[j].SetMotion(motion);
            _shortcutActors[j].Update();
        }
        _keyPulse?.Update();_keyActor.Update();
        Draw();
    }
    private static void Sprite((DstxBank Bank,AlmtMotionSet Motions) b,int id,int x,int y,IScreen s)
    {if(b.Motions.Motions.Any(m=>m.Id==id))VsSceneArt.Draw(b,id,x,y,s);}
    private void Draw()
    {
        var p=_game.Platform;
        var top=p.TopScreen;var bottom=p.BottomScreen;
        top.Clear(0xFF000000);bottom.Clear(0xFF000000);
        // Background wraps, with the original main-engine container offset; text is drawn over it.
        _modeBg.ScrollY=144;_modeBg.Draw(top);
        _textBg.DrawAt(top,0,Mode==4?8-_scrollY:0,Mode==4?40:0,192);
        Sprite(_obj,0x800000+Header[Mode],128,0,top);
        Sprite(_obj,0x800000+Caption[Mode],128,96,top);
        int textY=Mode==4?40:80;
        int message=0x67+ModeBg[Mode];
        for(int line=0;line<Math.Min(3,_messages.LineCount(message));line++)
            VsSceneArt.Text(_font,_messages.Line(message,line),top,16,textY+16*line,0);
        int cols=Cols[Mode];var bytes=ValueBytes;
        int rows=Mode==4?32:Mode==3?3:1;
        for(int line=0;line<rows;line++)
        {
            int x=Mode==4?PasswordX[line%4]:Mode==3?40+64*line:EntryX[Mode];
            int y=Mode==4?PasswordY[line%4]+8+24*(line/4)-_scrollY:160;
            if(y<68&&Mode==4||y>=192)continue;
            var part=bytes.Skip(line*cols*2).Take(cols*2).ToArray();
            VsSceneArt.Text(_font,part,top,x,y,6);
            int caretRow=Math.Min(rows-1,_caret/cols);
            if(line==caretRow)
            {
                int caretCol=_caret==Limits[Mode]?cols:_caret%cols;
                _caretActor.X=x+caretCol*12;_caretActor.Y=y;_caretActor.Draw(top);
            }
        }
        if(Mode==4)
        {
            if(_scrollGroup>0)Sprite(_obj,0x80000B,242,82,top);
            if(_caret/16<6)Sprite(_obj,0x80000C,242,178,top);
        }
        if(_page==2)_numeric.Draw(bottom);else _keyboard.Draw(bottom);
        _fontMap.DrawAt(bottom,_page==1?-256:0,_page==0?0:-192);
        for(int j=Mode==3?3:0;j<_controlActors.Length;j++)
        {
            _controlActors[j].X=ControlX[j];_controlActors[j].Y=18;_controlActors[j].Draw(bottom);
        }
        for(int j=Mode==3?1:0;j<_shortcutActors.Length;j++)
        {
            _shortcutActors[j].X=ShortcutX[j];_shortcutActors[j].Y=26;_shortcutActors[j].Draw(bottom);
        }
        if(!_controls){_keyActor.X=X(_column)+1;_keyActor.Y=48+_row*16;_keyActor.Draw(bottom);}
        Sprite(_buttons,0x51002D,256,192,bottom);
        _window.Draw(bottom);
    }
}
