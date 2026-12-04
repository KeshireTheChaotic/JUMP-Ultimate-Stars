using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov03;

/// <summary>JARBAftSel_AddSub 0x02158ABC, jobs 0x11/12/13.
/// The mode determines menu motions (0x0215D530), help messages (0x0215D554),
/// and direct-exit byte (0x0215E73D + 3 + mode*3 + slot). 0x02159B08 writes the host's direct byte.
/// Exact rotation and staggered appearance of the left-hand emblem remain approximate.
/// </summary>
public sealed class JArenaAfterSelectJob : IJArenaJob
{
    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly TileBackground _bg,_direction;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _items,_emblem;
    private readonly JArenaInfoPanel _info;
    private readonly PadRepeat _repeat=new();
    private readonly int _mode;
    private static readonly int[][] Motions = [[0x14,0x17],[0x14,0x17],[0x14,0x15,0x16]];
    private static readonly int[][] Messages = [[0x3A,0x3B],[0x3C,0x3D],[0x37,0x38,0x39]];
    private static readonly int[][] DirectCodes = [[1,4],[1,4],[1,2,3]];
    private int _phase,_frame,_slide=8,_delay,_selected;
    public int Cursor { get; private set; }
    public bool InputEnabled => _phase==1 && _slide==0;
    public int ItemCount => Motions[_mode].Length;
    public JArenaAfterSelectJob(JArenaScene host,int job)
    {
        _host=host;_game=host.Game;_mode=job-0x11;
        var r=new ResourceManager(_game.Platform.Assets);
        r.Mount("JArena/JArena.aar");
        r.Mount("JArena/dir_obj00.aar");
        r.Mount("JArena/dir_obj01.aar");
        r.Mount("Common/button.aar");
        _bg=VsSceneArt.Background(r,"info/bg");
        _direction=VsSceneArt.Background(r,"JArena/direction");
        _items=VsSceneArt.Bank(r,0x820000);
        _emblem=VsSceneArt.Bank(r,0x830000);
        _info=new JArenaInfoPanel(_game,_mode==1?8:7,1,-1);
        _info.SetMessage(Messages[_mode][0]);
        _game.Fade.Start(FadeKind.FromBlack,1);
    }
    private int Y(int item)=>(_mode==2?64:76)+item*32;
    private void Focus(int item)
    {
        if(item==Cursor)return;
        Cursor=item;
        _info.SetMessage(Messages[_mode][item]);
        _game.Platform.Sound.PlayEffect(0x78,3);
    }
    private void Decide()
    {
        _selected=DirectCodes[_mode][Cursor];
        _phase=2;_delay=4;
        _game.Platform.Sound.PlayEffect(0x78,0);
    }
    public void Update()
    {
        ++_frame;
        var p=_game.Platform;
        var input=p.Input;
        uint keys=(uint)input.Trigger|_repeat.Update((uint)input.Held);
        if(_phase==0)
        {
            if(_game.Fade.Step())_phase=1;
        }
        else if(_phase==1)
        {
            if(_slide>0)--_slide;
            else
            {
                if((keys&(uint)PadButtons.Up)!=0)Focus((Cursor+ItemCount-1)%ItemCount);
                else if((keys&(uint)PadButtons.Down)!=0)Focus((Cursor+1)%ItemCount);
                if((input.Trigger&PadButtons.A)!=0)Decide();
                // Original collision records are zero; do not invent touch shortcuts or B behavior.
            }
        }
        else if(_phase==2 && --_delay<=0)
        {
            _game.Fade.Start(FadeKind.ToBlack,1);_phase=3;
        }
        else if(_phase==3 && _game.Fade.Step())
        {
            _host.EndDirectJob(0x11+_mode,_selected);
            return;
        }
        _info.Update();
        _bg.ScrollX=-(_frame>>2);_bg.ScrollY=_frame>>2;
        _bg.Draw(p.BottomScreen);
        _direction.DrawAt(p.BottomScreen,-32*_slide,0);
        VsSceneArt.Draw(_emblem,0x830005,96,59,p.BottomScreen);
        for(int i=0;i<ItemCount;i++)
        {
            int x=168+24*_slide;
            if(i==Cursor)VsSceneArt.Draw(_items,0x820013,x,Y(i)+1,p.BottomScreen);
            VsSceneArt.Draw(_items,0x820000+Motions[_mode][i],x,Y(i),p.BottomScreen);
        }
        _info.Draw(p.TopScreen);
    }
}
