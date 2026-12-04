using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov05;

/// <summary>KomaHelp_Create 0215D144; original help motion 840000 and CommonInfo icon 15.
/// Native widget records 02170474/021702C4/021701C8 and 02170234/02170378.</summary>
public sealed class KomaHelp
{
    private readonly JusGame _game;
    private readonly CommonInfo _info;
    private readonly SpriteActor _art;
    private readonly PaletteAnimation _pulse;
    public int FocusIndex=>_cursor;
    private readonly (int Id,int X,int Y)[] _items;
    private readonly int[,] _links;
    private int _cursor,_frame;
    private bool _closing;
    public bool Finished{get;private set;}
    public bool Ready=>!_closing&&_frame>=8;
    public int Message=>_items[_cursor].Id;
    public int Mode{get;}
    public KomaHelp(JusGame game,int mode)
    {
        _game=game;Mode=mode;
        var res=new ResourceManager(game.Platform.Assets);res.Mount("deckmake/deckmake.aar");res.Mount("deckmake/help_obj.aar");
        var bank=VsSceneArt.Bank(res,0x840000);_art=new(bank.Item1,bank.Item2,0x840000);
        _pulse=new PaletteAnimation(bank.Item1.Texture,1,2,5){P16=0x7400,P18=0x7400,P1A=32,Flags1C=3};
        _info=new CommonInfo(game,0x15,-1,0,engine:0);
        if(mode==0)
        {
            _items=[(0x7E,6,10),(0x7F,28,10),(0x80,138,10),(0x81,154,10),(0x82,172,10),(0x83,202,10),(0x84,218,10),(0x85,236,12),
                (0x86,4,36),(0x87,28,36),(0x88,140,36),(0x89,156,36),(0x8A,172,36),(0x8B,204,36),
                (0x8E,210,184),(0x8F,160,184),(0x90,110,184),(0x7D,60,184),(0x91,10,184),(0x8C,240,34),(0x8D,240,48),(0x8C,240,158)];
        }
        else
        {
            var list=new List<(int,int,int)>{(0x7A,248,16),(0x7B,248,32),(0x7C,248,48),(0x7D,248,64),(0x78,248,88)};
            for(int i=0;i<6;i++)list.Add((0x79,248,104+i*16));
            for(int y=0;y<4;y++)for(int x=0;x<5;x++)list.Add((0x77,24+x*48,24+y*48));
            _items=list.ToArray();_cursor=11;
        }
        _links=new int[_items.Length,4];
        for(int i=0;i<_items.Length;i++)for(int d=0;d<4;d++)_links[i,d]=i;
        void Link(int a,int dir,int b)=>_links[a,dir]=b;
        void Pair(int a,int dir,int b){Link(a,dir,b);Link(b,dir^1,a);}
        if(mode==0)
        {
            for(int i=0;i<7;i++)Pair(i,3,i+1);
            for(int i=8;i<13;i++)Pair(i,3,i+1);
            for(int i=14;i<18;i++)Pair(i,2,i+1);
            Pair(19,1,20);Pair(20,1,21);
            int[] down=[4,3,2,1,1,0];
            for(int i=0;i<6;i++){Pair(i,1,i+8);Link(i+8,1,14+down[i]);}
            int[] up=[13,12,10,9,8];for(int i=0;i<5;i++)Link(14+i,0,up[i]);
            Link(6,1,21);Link(7,1,19);Link(13,3,19);Link(19,0,7);Link(21,1,14);
            for(int i=19;i<22;i++)Link(i,2,13);
        }
        else
        {
            for(int i=0;i<3;i++)Pair(i,1,i+1);
            for(int i=4;i<10;i++)Pair(i,1,i+1);
            for(int y=0;y<4;y++)for(int x=0;x<5;x++)
            {
                int i=11+y*5+x;
                if(x<4)Pair(i,3,i+1);
                if(y<3)Pair(i,1,i+5);
            }
            for(int i=0;i<4;i++)Link(i,2,i<3?15:20);
            Link(15,3,0);Link(20,3,3);
            int[] rows=[1,2,2,2,3,3,3];for(int i=0;i<7;i++)Link(4+i,2,15+5*rows[i]);
            Link(25,3,4);Link(30,3,7);Pair(3,1,4);
        }
        _info.Show(Message);AlWidgetState.InputLockAll=true;
    }
    public void Update(InputState input)
    {
        if(Finished)return;
        _info.Update();_art.Update();_pulse.Update();
        if(_closing){if(--_frame<=0){Finished=true;AlWidgetState.InputLockAll=false;}return;}
        if(_frame<8){if(++_frame==8)AlWidgetState.InputLockAll=false;return;}
        if((input.Trigger&(PadButtons.B|PadButtons.Select))!=0){Close();return;}
        int dir=(input.Trigger&PadButtons.Up)!=0?0:(input.Trigger&PadButtons.Down)!=0?1:(input.Trigger&PadButtons.Left)!=0?2:(input.Trigger&PadButtons.Right)!=0?3:-1;
        if(dir>=0&&_links[_cursor,dir]!=_cursor){_cursor=_links[_cursor,dir];_info.Show(Message);_game.Platform.Sound.PlayEffect(0x78,3);}
        if((input.Trigger&PadButtons.A)!=0&&Message==0x7D)Close();
    }
    private void Close(){_closing=true;_frame=8;AlWidgetState.InputLockAll=true;_game.Platform.Sound.PlayEffect(0x78,1);}
    public void Draw(IScreen top,IScreen bottom)
    {
        _info.Draw(top);_art.X=_items[_cursor].X;_art.Y=_items[_cursor].Y;_art.Draw(bottom);
    }
}
