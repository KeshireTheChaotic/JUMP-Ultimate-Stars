using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov03;

/// <summary>JARankMenu_Add 0x0214EE54. Five items, original tables 0x0215D458/470/484/498.
/// The fourth tournament is gated by progress flag 0x40. Existing tournament runs
/// are resolved through the original CommonWindow messages 0x60/61.</summary>
public sealed class JArenaRankMenuJob : IJArenaJob
{
    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly TileBackground _bg,_arena;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _items,_titles,_buttons;
    private readonly CommonInfo _info;
    private readonly Ov05MessageWindow _window;
    private readonly PadRepeat _repeat=new();
    private readonly SpriteActor[] _title;
    private readonly int[] _motions=[9,10,11,12,14];
    private readonly bool _fourth;
    private int _frame,_phase,_delay,_next;
    public int Cursor { get; private set; }
    public bool FourthEnabled => _fourth;
    public bool InputEnabled => _phase==1;
    public Ov05MessageWindow Window=>_window;
    public JArenaRankMenuJob(JArenaScene host)
    {
        _host=host;_game=host.Game;
        ArenaTournamentWork.Refresh(_game.Globals);
        Cursor=Math.Clamp(host.Cursor,0,4);
        _fourth=(host.Flags&1)!=0;
        if(_fourth)_motions[3]=13;
        var r=new ResourceManager(_game.Platform.Assets);
        r.Mount("JArena/JArena.aar");
        r.Mount("JArena/arena_top_jp.aar");
        r.Mount("JArena/arena_top_obj.aar");
        r.Mount("Common/button.aar");
        _bg=VsSceneArt.Background(r,"info/bg");
        _arena=VsSceneArt.Background(r,"JArena/arena_top");
        _items=VsSceneArt.Bank(r,0x810000);
        _titles=VsSceneArt.Bank(r,0x800000);
        _buttons=VsSceneArt.Bank(r,0x510000);
        _title=Enumerable.Range(0,3).Select(k=>new SpriteActor(_titles.Bank,_titles.Motions,0x800001+2*k){X=64,Y=106}).ToArray();
        _info=new CommonInfo(_game,2,-1,title: 1);
        ShowInfo();
        _window=new Ov05MessageWindow(_game,CommWinMessages.Load(_game.Platform.Assets),host.Font);
        _game.Fade.Start(FadeKind.FromBlack,1);
    }

    /// <summary>FUN_021502D8: the help message of the focused item (table 0x0215D498); 0x30 for the fourth tournament once
    /// it is open.</summary>
    private void ShowInfo()
    {
        if(Cursor==3&&_fourth)_info.Show(0x30);
        else if(JArenaScene.Message(_game,0x0215D498,Cursor) is >=0 and var message)_info.Show(message);
    }
    public int Message=>_info.Message;
    private void Focus(int item)
    {
        Cursor=(item+5)%5;
        ShowInfo();
        _game.Platform.Sound.PlayEffect(0x78,3);
    }
    private void Finish(int next)
    {
        _next=next;_phase=4;_delay=4;
    }
    private void Confirm()
    {
        if(Cursor==3&&!_fourth)
        {
            _game.Platform.Sound.PlayEffect(0x78,2);return;
        }
        _game.Platform.Sound.PlayEffect(0x78,0);
        if(Cursor<4 && ArenaTournamentWork.Status(_game.Globals,Cursor)!=0)
        {
            _window.Show(0x60);_phase=2;
        }
        else Finish(0x14+Cursor);
    }
    public void Update()
    {
        ++_frame;
        var p=_game.Platform;
        var input=p.Input;
        uint keys=(uint)input.Trigger|_repeat.Update((uint)input.Held);
        switch(_phase)
        {
            case 0:
                if(_game.Fade.Step()&&_frame>=24)_phase=1;
                break;
            case 1:
                if((keys&(uint)PadButtons.Up)!=0)Focus(Cursor-1);
                else if((keys&(uint)PadButtons.Down)!=0)Focus(Cursor+1);
                if((input.Trigger&PadButtons.B)!=0||JArenaScene.TouchesButton(input))   // box 0x0215DCE0
                {
                    p.Sound.PlayEffect(0x78,1);Finish(0);
                }
                else if((input.Trigger&PadButtons.A)!=0)Confirm();
                else for(int i=0;i<5;i++)                                             // box 0x0215DCD8
                    if(JArenaScene.Touches(input,184,42+27*i,(-0x40,-0xC,0x40,0xC))){if(i==Cursor)Confirm();else Focus(i);break;}
                break;
            case 2:
            case 3:
                _window.Update();
                if(!_window.Closed)break;
                if(_phase==2)
                {
                    if(_window.Answer==0)
                    {
                        // Resume consumes the saved-active flag but keeps the cached status (FUN_020703B8).
                        ArenaTournamentWork.ConsumeSavedFlag(_game.Globals,Cursor);
                        Finish(0x14+Cursor);
                    }
                    else if(_window.Answer==1){_window.Show(0x61);_phase=3;}
                    else _phase=1;
                }
                else if(_window.Answer==0)
                {
                    ArenaTournamentWork.Reset(_game.Globals,Cursor);
                    Finish(0x14+Cursor);
                }
                else _phase=1;
                break;
            case 4:
                if(--_delay<=0){_game.Fade.Start(FadeKind.ToBlack,1);_phase=5;}
                break;
            case 5:
                if(_game.Fade.Step()){_host.EndJob(1,_next,_next==0?-1:Cursor);return;}
                break;
        }
        Draw();
    }
    private void Draw()
    {
        var p=_game.Platform;
        _bg.ScrollX=-(_frame>>2);_bg.ScrollY=_frame>>2;
        _bg.Draw(p.BottomScreen);
        _arena.Draw(p.BottomScreen);
        VsSceneArt.Draw(_items,0x810001,128,0,p.BottomScreen);
        for(int k=2;k>=0;k--){_title[k].Update();_title[k].Draw(p.BottomScreen);}
        for(int i=0;i<5;i++)
        {
            int x=184+Math.Clamp(8-(_frame-i*4),0,8)*20,y=42+27*i;
            if(i==Cursor)VsSceneArt.Draw(_items,0x810002,x,y+1,p.BottomScreen);
            VsSceneArt.Draw(_items,0x810000+_motions[i],x,y,p.BottomScreen);
            if(i<4&&(_game.Globals.Save.ProgressFlags&(0x1000u<<i))!=0)
                VsSceneArt.Draw(_items,0x810004,x-64,y,p.BottomScreen);
        }
        VsSceneArt.Draw(_buttons,0x510000,256,192,p.BottomScreen);
        _info.Update();_info.Draw(p.TopScreen);
        if(_window.Open)_window.Draw(p.BottomScreen);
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
