using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov03;

/// <summary>JARBAftLstAll_Add 0215261C and 02152EF4. The result table spans both LCDs,
/// scrolling all twenty rows and returning to the player's ranking. A advances to job 0xE.
/// <para>The page keeps the order 0x0214CFF8 sets (FUN_02043264(0)): the main engine with ranking_table01, the first rows
/// (origin 0x21, 0x0215369C) and the title on the top screen, the sub engine with ranking_table02, the rows below them
/// (origin -0x9F) and the button (0x021532C8, touch box 0x0215E160) on the bottom one.</para></summary>
public sealed class JArenaRankResultsJob : IJArenaJob
{
    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly TileBackground _bg,_tableTop,_tableBottom,_listTop,_listBottom;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _topArt,_bottomArt,_buttons;
    private readonly AlftFont _small,_font;
    private readonly PaletteAnimation[] _pulses;
    private readonly byte[] _names;
    private readonly ArenaRankingData _data;
    private readonly SpriteActor _button;
    private int _phase,_frame,_scroll,_ticks,_scrollPhase,_returnStart,_delay;
    public int Group{get;}
    public ArenaTournamentResult.RoundResult Result{get;}
    public int PlayerRow{get;}
    public int Scroll=>_scroll;
    public bool Ready=>_phase==1;
    public bool ScrollComplete=>_scrollPhase==6;
    public JArenaRankResultsJob(JArenaScene host)
    {
        _host=host;_game=host.Game;Group=host.TournamentGroup;
        // Native 02152EF4 calls the score update once, before creating its sorted rows.
        Result=host.TournamentResult??=ArenaTournamentResult.Apply(_game,Group);
        _data=new(_game.Globals);
        PlayerRow=Array.FindIndex(_data.Entries(Group).ToArray(),x=>x.Participant==_game.Globals.Save.Image.Data[ArenaTournamentSetup.MetaOffset(Group)+1]);
        var r=new ResourceManager(_game.Platform.Assets);
        foreach(var path in new[]{"JArena/JArena.aar","JArena/ranking_obj_3d.aar","JArena/ranking_obj_2d.aar","JArena/ranking_list_obj_3d.aar","JArena/ranking_list_obj_2d.aar","Common/button.aar"})r.Mount(path);
        _bg=VsSceneArt.Background(r,"info/bg");
        _tableTop=VsSceneArt.Background(r,"JArena/ranking_table01");
        _tableBottom=VsSceneArt.Background(r,"JArena/ranking_table02");
        _listTop=VsSceneArt.Background(r,"JArena/ranking_list");
        _listBottom=VsSceneArt.Background(r,"JArena/ranking_list");
        _topArt=VsSceneArt.Bank(r,0x850000);_bottomArt=VsSceneArt.Bank(r,0x851000);_buttons=VsSceneArt.Bank(r,0x510000);
        _small=AlftFont.Load(_game.Platform.Assets,"font/DSFont.aft");_font=host.Font;
        _names=r.Read("bin/pname.bin");
        _button=new(_buttons.Bank,_buttons.Motions,0x510014){X=256,Y=192};
        _pulses=[new(_topArt.Bank.Texture,0x21,0xE,5){P16=0x79F,P18=0,P1A=0x1E,Flags1C=1},
                 new(_bottomArt.Bank.Texture,0x21,0xE,5){P16=0x79F,P18=0,P1A=0x1E,Flags1C=1}];
        _game.PlayMusic(Result.OutcomeEnded()?0x36:0x35,0);
        _game.Fade.Start(FadeKind.FromBlack,1);
    }
    private byte[] Title(int id)
    {
        int n=BinaryPrimitives.ReadInt32LittleEndian(_names);
        if(id<0||id>=n)return [];
        int o=4+id*4;return VsSceneArt.CString(_names,o+BinaryPrimitives.ReadInt32LittleEndian(_names.AsSpan(o)));
    }
    // FUN_02154B78: 6px/frame for 81 frames; 81-frame deceleration;
    // half-speed until 640px, wait 40, then return toward player over 90 frames.
    private void AdvanceScroll()
    {
        switch(_scrollPhase)
        {
            case 1:_scroll+=6;if(++_ticks>80){_ticks=0;_scrollPhase=2;}break;
            case 2:
                int speed=(_ticks/20) switch{0=>4,1 or 2=>2,3 or 4=>1,_=>_ticks&1};
                _scroll+=speed;
                if(++_ticks>80||_scroll>=640){_ticks=0;_scrollPhase=_scroll<640?3:4;}
                break;
            case 3:if((_ticks++&1)==0)_scroll++;if(_scroll>=640){_ticks=0;_scrollPhase=4;}break;
            case 4:if(++_ticks>39){_ticks=0;_scrollPhase=5;_returnStart=_scroll;}break;
            case 5:
                if(PlayerRow is >=0 and <=7){_scrollPhase=6;break;}
                _scroll=_returnStart-(++_ticks*Math.Min(10,PlayerRow-5)*32/90);
                if(_ticks>90)_scrollPhase=6;break;
        }
    }
    public void Update()
    {
        ++_frame;
        if(_phase==0){if(_game.Fade.Step()){_phase=1;_scrollPhase=1;}}
        else if(_phase==1)
        {
            AdvanceScroll();
            if((_game.Platform.Input.Trigger&PadButtons.A)!=0||JArenaScene.TouchesButton(_game.Platform.Input))
            {_game.Platform.Sound.PlayEffect(0x78,0);_button.SetMotion(0x510015);_phase=2;_delay=4;}
        }
        else if(_phase==2&&--_delay<=0){_game.Fade.Start(FadeKind.ToBlack,1);_phase=3;}
        else if(_phase==3&&_game.Fade.Step()){_host.EndJob(0xD,0xE,-1);return;}
        foreach(var p in _pulses)p.Update();
        Draw();
    }
    private void Draw()
    {
        var p=_game.Platform;
        for(int s=0;s<2;s++)
        {
            var screen=s==0?p.TopScreen:p.BottomScreen;
            var table=s==0?_tableTop:_tableBottom;
            var list=s==0?_listTop:_listBottom;
            var art=s==0?_topArt:_bottomArt;
            int bank=s==0?0x850000:0x851000;
            int origin=(s==0?33:-159)+_scroll,y0=s==0?32:0,y1=s==0?192:160;   // hardware windows
            _bg.Draw(screen);table.DrawOver(screen);
            var outside=screen.Pixels[(s==0?0:y1*IScreen.Width)..((s==0?y0:192)*IScreen.Width)].ToArray();
            list.DrawAt(screen,9,origin%32-32,y0,y1);
            for(int row=0;row<20;row++)
            {
                int y=origin+32*row;
                while(y>607)y-=640;
                while(y< -31)y+=640;
                if(y<=y0-32||y>=y1)continue;
                var entry=_data.Entries(Group)[row];var rec=_data.Personal(Group,entry.Participant);
                if(row==PlayerRow)VsSceneArt.Draw(art,bank+0xB,129,y+16,screen);
                int rank=entry.Rank+1;
                if(rank<=3)VsSceneArt.Draw(art,bank+0x18+entry.Rank,30,y+17,screen);
                else
                {
                    if(rank>=10)VsSceneArt.Draw(art,bank+0x1B+rank/10,27,y+16,screen);
                    VsSceneArt.Draw(art,bank+0x1B+rank%10,rank>=10?35:32,y+16,screen);
                }
                VsSceneArt.TextWide(_small,rec[..0x14],screen,44,y+16,0);
                VsSceneArt.Text(_font,Title(rec[0x34]),screen,44,y+3,0);
                if(_data.Flag(Group,entry.Participant))VsSceneArt.Draw(art,bank+0x25,164,y+24,screen);
                VsSceneArt.Draw(art,bank+0x26+Math.Min(rec[0x36],(byte)6),193,y+16,screen);
                string digits=entry.Score.ToString();int x=digits.Length==3?216:digits.Length==2?220:224;
                foreach(char c in digits){VsSceneArt.Draw(art,bank+0x2D+c-'0',x,y+13,screen);x+=8;}
            }
            outside.CopyTo(screen.Pixels[((s==0?0:y1)*IScreen.Width)..]);
        }
        VsSceneArt.Draw(_bottomArt,0x851001+Group,128,0,p.TopScreen);
        _button.Update();_button.Draw(p.BottomScreen);
    }
}
internal static class ArenaResultExtensions
{
    public static bool OutcomeEnded(this ArenaTournamentResult.RoundResult result)=>result.Status is ArenaTournamentResult.Outcome.Champion or ArenaTournamentResult.Outcome.Eliminated;
}

