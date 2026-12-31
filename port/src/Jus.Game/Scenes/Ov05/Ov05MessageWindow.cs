using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// The ov12 CommonWindow (CommonWindow.cpp, CommonWindow_Create 0x021BA49C) as DeckMake uses it
/// (created with (1, 0, 0): bottom screen). Messages come from bin/commwin.bin (<see cref="CommWinMessages"/>).
///
/// Translated:
/// - FUN_021bac28 (<see cref="Show"/>): +0xA3 = 1, +0xA1 = 0xFF. FUN_021bad2c (<see cref="Closed"/>):
///   +0xA7 while +0xA3 is clear. FUN_021bad10 (<see cref="Answer"/>): +0xA0.
/// - Window task, one step per frame: FUN_021bad90 (build; +0xA7 = +0xA6 = 0; +0xA0 = 2 for kind 2 else 1;
///   layout) → FUN_021bb6dc (button setup, FUN_021bbe54) → FUN_021bb7f4 ×8 (slides in from the right,
///   0x20 px per frame; the input lock DAT_021d5160 (<see cref="AlWidgetState.InputLockAll"/>) set by FUN_021b65bc
///   in FUN_021bad90 is cleared by FUN_021b65cc at the end, and again when the slide-out ends)
///   → kinds 1/2: FUN_021bbb18 (one frame) then FUN_021bbb48 waits for +0xA6; kinds 5/6: FUN_021bb9bc waits
///   for +0xA6; others: FUN_021bba0c waits for +0xA6 → FUN_021bbccc (one frame) → FUN_021bbd28 ×8 (slides
///   out to the left) → +0xA7 = 1.
/// - Buttons (kinds 1/2; three ALWidgets, Create links button i+1 Left(8) → i and i Right(4) → i+1; kind 1
///   hides button 2, FUN_021bbe54): initial focus +0xA0; decide mask 0x10 = A (DAT_021d28e8, ALWidgetBaseImp
///   key handler FUN_021b74bc); Left/Right follow the links, skipping a disabled target; a focus change is
///   event 1 of FUN_021bbc5c (highlight, SE 0x78/3 when not locked, FUN_021b712c); A is event 4 (+0xA0 = the
///   button index +0x124, +0xA6 = 1, SE 0x78/0); the key handler FUN_021bbc20 gives B: +0xA0 = 1 for kind 1,
///   else 2, +0xA6 = 1, SE 0x78/1 (r1 = 1 in the assembly at 0x021BBC38).
/// - Message kinds: the full-screen widget (+0x44, touch box 0xFF×0xC0, +0xAA = 1) is decided by A or by a
///   touch (FUN_021b6fe4): FUN_021bbaec sets +0xA6 = 1 and plays SE 0x78/0; +0xA0 keeps its value 1.
/// - Layout (FUN_021bad90): width = max(+1, 0x12 for kinds 1/2 else 8)·0xC + 0x10 rounded up to 8; height =
///   lines·0x10 + 0x10, +0x18 for kinds 1/2, +8 for kinds 3/4/6..9; centred on (0x80, 0x60); line i at
///   (8, (kinds 3/4/6..9 ? 0x10 : 8) + 0x10·i); buttons 0x40×0x18 at x = 0x38 + 0x50·i (kind 1) or
///   0x18 + 0x48·i (kind 2), y = height − 0x20 (FUN_021bbe54).
///
/// Original tile art, button palette gradients and touch focus are translated, and the screen effect +0xA5
/// (<see cref="DimBackground"/>): FUN_02073F24(0x12 / 0x11, 0, 0x3E) (pairs 0x021D0114, masks 0x021D0128) darkens everything
/// but BG0 to half in four steps when the window is built and back in FUN_021BBCCC. Remaining: touch on the buttons (+0xAA = 0: focus
/// first, then decide, FUN_021b6fe4); which touch phase (press 0x10000 or release 0x20000) decides the message
/// widget — the port uses the touch-down frame. Whether keys reach the buttons during the slide-in is not
/// resolved; the port takes input only once the window waits. The order of the window task and the scene
/// task within a frame is the caller's update order.
/// </summary>
public sealed class Ov05MessageWindow
{
    private enum State { Idle, Build, Setup, SlideIn, PreWait, Wait, PreClose, SlideOut }

    private readonly JusGame _game;
    private readonly CommWinMessages _messages;
    private readonly AlftFont _font;
    private State _state = State.Idle;
    private int _id = -1;
    private bool _requested;   // +0xA3
    private bool _decided;     // +0xA6
    private bool _closed;      // +0xA7
    private int _dimFrame;
    private readonly DsSurface _windowLayer=new();
    public bool DimBackground{get;set;}=true;
    public bool Animated{get;set;}=true;
    /// <summary>+0xA9: the wait mark counts on. Turned off, the last mark stays in the window (0x021BAD88 only clears the flag).</summary>
    public bool WaitIndicator{get;set;}
    private int _waitMark=-1;                                    // the mark in the window's map, an index of 0x021D0130
    /// <summary>Kinds 5 and 6, from the last slide frame on (0x021BB8F0, 0x021BB9BC): 0x021BCBB0 draws mark (+0x9B >> 1) &amp; 3 and counts.</summary>
    private void NextWaitMark()
    {
        if(!WaitIndicator)return;
        _waitMark=(_promptFrame>>1)&3;
        ++_promptFrame;
    }
    private int _initialFocus=-1;
    private int _number;
    private bool _closeRequested;
    public int DimAmount=>DimBackground?_dimFrame*2:0;
    // 021BAC28/78: caller-selected initial focus at +A1, numeric argument at +80.
    public void SetInitialFocus(int focus)=>_initialFocus=focus;
    public void ShowNumber(int id,int number){Show(id);_number=number;}
    private int _step;         // +0x9D

    /// <summary>FUN_021BACE0 (ov12): +0xA6 = 1, the same flag a decide sets; the window then closes as after a
    /// decide (used by callers that close a kind-5 message themselves, e.g. ov07 FUN_021516F0).</summary>
    public void RequestClose() { _closeRequested=true;_decided=true; }

    public Ov05MessageWindow(JusGame game, CommWinMessages messages, AlftFont font)
    {
        _game = game;
        _messages = messages;
        _font = font;
    }

    /// <summary>A message is requested or on screen.</summary>
    public bool Open => _requested || _state != State.Idle;
    /// <summary>+0xA0.</summary>
    public int Answer { get; private set; }
    /// <summary>+0x98 → +0x64: the message id.</summary>
    public int MessageId => _id;
    /// <summary>The focused button (+0xA0 while the window waits).</summary>
    public int Focus => Answer;
    /// <summary>+0x9C.</summary>
    public int Kind => _id < 0 ? 0 : _messages.Kind(_id);
    /// <summary>Usable buttons: kind 1 → 2, kind 2 → 3, otherwise none (FUN_021bb6dc / FUN_021bbe54).</summary>
    public int Buttons => Kind switch { 1 => 2, 2 => 3, _ => 0 };
    /// <summary>The window waits for input (FUN_021bbb48 / FUN_021bba0c / FUN_021bb9bc).</summary>
    public bool Waiting => _state == State.Wait;
    public bool Decided=>_decided;

    /// <summary>FUN_021bac28 (+0xA8 = 0).</summary>
    public void Show(int id)
    {
        _alreadyOwned=false;_closeRequested=false;_number=0;WaitIndicator=false;   // +0xA9 = 0
        _id = id;
        _rewardLines = null;
        _param = null;
        _requested = true;
    }

    /// <summary>FUN_021bac78: like <see cref="Show(int)"/> with +0xA8 = 1 and a string copied to +0xAA. The kind
    /// handler 0x021BB374 (table 0x021D3E98: kinds 0–3, 5, 6, 9) then builds each line with FUN_02074024, which
    /// replaces every "％" (0x81 0x93, 0x021D3F94) of the template with that string. (Added 2026-11-17 for
    /// TopMenu's galaxy announcement 0x0215505C.)</summary>
    public void Show(int id, byte[] param)
    {
        _alreadyOwned=false;_closeRequested=false;_number=0;WaitIndicator=false;   // +0xA9 = 0
        _id = id;
        _rewardLines = null;
        _param = param.ToArray();
        _alreadyOwned=false;
        _requested = true;
    }

    private byte[][]? _rewardLines;
    private bool _alreadyOwned;
    public void ShowItem(int id,byte[] name,bool alreadyOwned)
    { Show(id,name);_alreadyOwned=alreadyOwned; }
    public int LineCount=>_rewardLines?.Length??Math.Max(0,_messages.LineCount(_id)-(Kind==7?1:0)+(Kind==4?1:0));
    private DsigImage? _rewardWindowArt;
    private PaletteAnimation[]? _buttonPulses;
    
    private int _previousFocus=-1,_promptFrame;
    private void UpdateFocusPalette()
    {
        if(_rewardWindowArt is null||Buttons==0)return;
        var a=_rewardWindowArt;
        int[] starts=[0xF3,0xF5,0xF1];
        if(_buttonPulses is null)
        {
            _buttonPulses=starts.Select(o=>new PaletteAnimation(a,o,2,5){P16=0x870,P18=0x8DF,P1A=30,Flags1C=3}).ToArray();
        }
        if(_previousFocus!=Answer)
        {
            for(int j=0;j<3;j++)
            {
                _buttonPulses[j].Reset();
                if(j!=Answer)a.Palette555.AsSpan(starts[j],2).Clear();
            }
            a.Refresh();_previousFocus=Answer;
        }
        if(Answer>=0&&Answer<Buttons)_buttonPulses[Answer].Update();
    }
    /// <summary>FUN_021BB624, kind 8: build one line per nonzero J Power award.
    /// Prefix pointers 021D3E80, digits 0209E740, suffix 021D3FA8.</summary>
    public void ShowJPower(IReadOnlyList<int> rewards)
    {
        if(rewards.Count!=6)throw new ArgumentException("Six J Power channels required");
        var tables=_game.Tables!;
        byte[] Text(uint address,int most){var b=tables.ReadRange(address,most);return b[..Array.IndexOf(b,(byte)0)];}
        byte[] pointers=tables.ReadRange(0x021D3E80,24),end=Text(0x021D3FA8,16);
        var lines=new List<byte[]>();
        for(int i=0;i<6;i++)
        {
            if(rewards[i]==0)continue;
            var line=new List<byte>(Text(BitConverter.ToUInt32(pointers,i*4),12));
            foreach(char c in rewards[i].ToString()){line.Add(0x82);line.Add((byte)(0x4F+c-'0'));}
            line.AddRange(end);
            lines.Add(line.ToArray());
        }
        Show(1);_rewardLines=lines.ToArray();
        _rewardWindowArt??=DsigImage.Load(_game.Platform.Assets,"Common/win_c00.dig");
    }

    private byte[]? _param;                                      // +0xAA when +0xA8 is set

    /// <summary>The line as drawn: FUN_02074024(template, param, "％") when a parameter was given and the kind
    /// uses 0x021BB374, else the template.</summary>
    public byte[] LineText(int line)
    {
        if(_rewardLines is not null)return _rewardLines[line];
        if(Kind==4&&line==LineCount-1)
        {
            var b=new List<byte>(Convert.FromHexString("83478389815B8352815B83688146"));
            // FUN_021BB40C: appended 5-digit decimal field; table 021D3F98 prefix.
            foreach(char c in Math.Clamp(_number,0,99999).ToString("D5")){b.Add(0x82);b.Add((byte)(0x4f+c-'0'));}
            return b.ToArray();
        }
        var t = _messages.Line(_id, Kind==7&&_alreadyOwned&&line==LineCount-1?line+1:line);
        if (_param is null || Kind is 4 or 8 || Kind==7&&line==LineCount-1) return t;
        if(Kind==7)return NativeMessageText.Substitute(t,_param,19);
        var o = new List<byte>();
        for (int i = 0; i < t.Length && t[i] != 0; i++)
        {
            if (t[i] == 0x81 && i + 1 < t.Length && t[i + 1] == 0x93)
            {
                i += 2;
                foreach (byte b in _param) { if (b == 0) break; o.Add(b); }
                if (i >= t.Length || t[i] == 0) break;          // (the original copies the terminator and stops)
            }
            o.Add(t[i]);
        }
        return [.. o];
    }

    /// <summary>FUN_021bad2c: +0xA7 once the window has slid out, 0 while a request is pending.</summary>
    public bool Closed => !_requested && _closed;
    /// <summary>The window's buttons hold the input focus: from the slide on (FUN_021BB6DC) until another group takes it.</summary>
    public bool TakesFocus => _state is not (State.Idle or State.Setup);

    /// <summary>One frame of the window task.</summary>
    public void Update()=>Update(_game.Platform.Input);
    public void Update(InputState input)
    {
        switch (_state)
        {
            case State.Idle:                                     // FUN_021bad90 waits for +0xA3
                if (!_requested) return;
                _requested = false;
                AlWidgetState.InputLockAll = true;               // FUN_021b65bc
                _closed = false;
                _decided = _closeRequested;
                Answer = _initialFocus>=0&&_initialFocus<Buttons?_initialFocus:Kind == 2 ? 2 : 1;_initialFocus=-1;_previousFocus=-1;_promptFrame=0;_waitMark=-1;
                _step = 0;_dimFrame=0;
                _state = State.Setup;
                break;
            case State.Setup:                                    // FUN_021bb6dc
                _state = State.SlideIn;
                break;
            case State.SlideIn:                                  // FUN_021bb7f4
                _dimFrame=Math.Min(4,_dimFrame+1);
                if (++_step < 8&&Animated) return;
                _step = 0;
                AlWidgetState.InputLockAll = false;              // FUN_021b65cc
                if(Kind is 5 or 6)NextWaitMark();
                _state = State.Wait;
                break;
            case State.PreWait:                                  // FUN_021bbb18 (called by last slide frame)
                _state = State.Wait;
                break;
            case State.Wait:                                     // FUN_021bbb48 / FUN_021bba0c / FUN_021bb9bc
                if(Kind is 5 or 6)NextWaitMark();else ++_promptFrame;
                if(!_decided)Input(input);
                if (_decided){AlWidgetState.InputLockAll=true;_state = State.PreClose;}
                break;
            case State.PreClose:                                 // FUN_021bbccc
                _state = State.SlideOut;
                break;
            case State.SlideOut:                                 // FUN_021bbd28
                _dimFrame=Math.Max(0,_dimFrame-1);
                if (++_step <= 7&&Animated) return;
                _step = 0;
                _closed = true;
                AlWidgetState.InputLockAll = false;              // FUN_021b65cc
                _state = State.Idle;
                break;
        }
    }

    private void Input(InputState input)
    {
        uint trg = (uint)input.Trigger;
        int kind = Kind;
        if (kind is 5 or 6) return;                              // set from outside only
        var snd = _game.Platform.Sound;
        if (kind is not (1 or 2))
        {
            if ((trg & 0x10) != 0 || NativeTouch.Dispatch(input,input.TouchX>=0&&input.TouchX<255&&input.TouchY>=0&&input.TouchY<192,true,immediate:true)==TouchDispatch.Activate)         // FUN_021bbaec
            {
                _decided = true;
                snd.PlayEffect(0x78, 0);
            }
            return;
        }
        if ((trg & 0x10) != 0)                                   // decide mask DAT_021d28e8 → FUN_021bbc5c event 4
        {
            _decided = true;
            snd.PlayEffect(0x78, 0);
            return;
        }
        if(input.TouchEdge())
        {
            var (x,y,w,h)=Layout();
            for(int b=0;b<Buttons;b++)
            {
                int bx=x+ButtonX(w,b,kind);
                if(input.TouchX>=bx&&input.TouchX<bx+64&&input.TouchY>=y+h-32&&input.TouchY<y+h-8)
                {if(NativeTouch.Dispatch(input,true,Answer==b)==TouchDispatch.Activate){_decided=true;snd.PlayEffect(0x78,0);}else{Answer=b;snd.PlayEffect(0x78,3);}return;}
            }
        }
        if (trg == 0) return;
        // FUN_021b74bc: the links of the focused button, then the key handler FUN_021bbc20
        int target = -1;
        if ((trg & 0x8) != 0 && Answer > 0) target = Answer - 1;
        if ((trg & 0x4) != 0 && Answer < Buttons - 1) target = Answer + 1;
        if ((trg & 0x20) != 0)
        {
            Answer = kind == 1 ? 1 : 2;
            _decided = true;
            snd.PlayEffect(0x78, 1);
        }
        if (target >= 0 && !_decided)
        {
            Answer = target;                                     // FUN_021bbc5c event 1
            snd.PlayEffect(0x78, 3);
        }
    }

    private (int X,int Y,int W,int H) Layout()
    {
        int kind=Kind;bool buttons=kind is 1 or 2,tall=kind is 3 or 4 or >=6 and <=9;
        int chars=_rewardLines is null?_messages.Width(_id):_rewardLines.Select(l=>l.Length/2).DefaultIfEmpty(8).Max();
        if(kind==7||kind==4||_param is not null)for(int i=0;i<LineCount;i++)chars=Math.Max(chars,LineText(i).Length/2);
        int w=(Math.Max(chars,buttons?18:8)*12+23)&~7;
        int h=LineCount*16+16+(buttons?24:0)+(tall?8:0);
        return (128-w/2,96-h/2,w,h);
    }
    private static int ButtonX(int w,int i,int kind)=>((w/8)/2-(kind==1?9:13)+(kind==1?10:9)*i)*8;
    public void Draw(IScreen screen)
    {
        if(_state is State.Idle or State.Setup)return;
        int kind=Kind;bool tall=kind is 3 or 4 or >=6 and <=9;
        var (x0,y0,w,h)=Layout();
        int lines=LineCount;
        if(_state==State.SlideIn&&Animated)x0+=256-_step*32;
        else if(_state==State.SlideOut&&Animated)x0-=_step*32;
        _rewardWindowArt??=DsigImage.Load(_game.Platform.Assets,"Common/win_c00.dig");
        _windowLayer.Clear(0);
        UpdateFocusPalette();
        DrawRewardArt(_windowLayer,x0,y0,w/8,h/8);
        for (int i = 0; i < lines; i++)
        {
            // 021BAD90: one opaque BG text per line, 12 px per two bytes (FUN_02074294) rounded up to whole tiles
            var text = LineText(i);
            int end = Array.IndexOf(text, (byte)0);
            int width = ((end < 0 ? text.Length : end) / 2 * 12 + 7) & ~7;
            if (width == 0) continue;
            var canvas = new TextCanvas(_font, width, 16, tiles: true) { Background = TileBackground.Black };
            canvas.Print(text);
            canvas.Draw(_windowLayer, x0 + 8, y0 + (tall ? 0x10 : 8) + i * 16);
        }
        // 021BA49C / 021BAD90: engine-1 BG0 excluded from target 0x3E.
        DsDisplay.DimGroup(screen,DimAmount);
        Gfx.Merge(screen,_windowLayer);
    }

    // 021BC4C4: CommonWindow kind-8 border, palette 15, title strip 0x30.
    private void DrawRewardArt(IScreen s,int x0,int y0,int w,int h)
    {
        var art=_rewardWindowArt!;
        // two maps: the buttons and prompts go over the window
        int mw=w,mh=h+2;
        ushort[] window=new ushort[mw*mh],front=new ushort[mw*mh];
        var map=window;
        void Tile(int x,int y,int tile,bool fx=false,bool fy=false)
        {
            if((uint)x<(uint)mw&&(uint)y<(uint)mh)map[y*mw+x]=(ushort)(0xF000|tile|(fx?0x400:0)|(fy?0x800:0));
        }
        void Show(ushort[] entries)=>Gfx.Tiles(s,new(art.TileData,art.TileBits,art.Palette,entries,mw,mh){RefX=-x0*0x100,RefY=-y0*0x100});
        int center=w/2-4;
        bool tall=Kind is 3 or 4 or >=6 and <=9;
        int title=Kind is 3 or 4 or 6?0x10:0x30;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
        {
            bool right=x==w-1,edge=x==0||right;
            int n=y==0?(edge?7:x==1||x==w-2?12:13):
                  y==h-1?(edge?1:x==1||x==w-2?4:5):
                  y==1?(edge?8:x==1||x==w-2?9:0xE):
                  y==2?(edge?10:6):y==h-2?(edge?2:6):edge?3:6;
            if(!tall)
                n=y==0||y==h-1?(edge?1:x==1||x==w-2?4:5):edge?(y==1||y==h-2?2:3):6;
            else if(y==0&&x>=center&&x<center+8)n=title+x-center;
            else if(tall&&y==1&&x>=center&&x<center+8)n=title+8+x-center;
            else if(tall&&y==1&&x>1&&x<w-2)n=0xE;
            Tile(x,y,n,right||(x==w-2&&(y==0||y==h-1||(tall&&y==1))),y==h-1||(y==h-2&&edge));
        }
        Show(window);
        map=front;
        if(Buttons>0)
        {
            for(int i=0;i<Buttons;i++)
            {
                int bx=ButtonX(w*8,i,Kind)/8;
                for(int y=0;y<3;y++)for(int x=0;x<8;x++)
                    Tile(bx+x,h-4+y,i==2?0x80+y*8+x:0x20+i*8+y*0x20+x);
            }
        }
        else if(Kind is 5 or 6&&_waitMark>=0)
        {
            int[] tiles=[0x5E,0x5F,0x7E,0x7F];                          // 021D0130
            Tile(w-3,h,tiles[_waitMark]);
        }
        else if(Kind is not(5 or 6))
        {
            // FUN_021BCAD4 writes the five tiles of the second prompt over the nine of the first and leaves the other four ("Exit")
            void Prompt(int first,int count){for(int i=0;i<count;i++){Tile(w-10+i,h,first+i);Tile(w-10+i,h+1,first+0x20+i);}}
            Prompt(0x50,9);
            if((_promptFrame&32)!=0)Prompt(0x59,5);
        }
        Show(front);
    }

    private static void Fill(IScreen s, int x, int y, int w, int h, uint c)
    {
        Gfx.Fill(s, x, y, w, h, c);
    }
}
