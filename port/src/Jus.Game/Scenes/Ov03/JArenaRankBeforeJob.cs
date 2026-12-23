using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov03;

/// <summary>Jobs 5..8: JARankBtlBef_Add (ov03 021503E0), original title plate,
/// round digits, emblem, message and A-button exit. Calls JArena_ParamInit on creation.</summary>
public sealed class JArenaRankBeforeJob : IJArenaJob
{
    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly TileBackground _bg,_direction;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _art,_emblem,_buttons;
    private readonly SpriteActor _emblemActor,_roundLabel,_groupLabel,_numberPlate,_button;
    private readonly CommonInfo _info;
    private int _phase,_frame,_slide,_delay;
    public int Group{get;}
    public int Round{get;}
    public int[] Participants{get;}
    public bool Ready=>_phase==1&&_slide==8;
    public JArenaRankBeforeJob(JArenaScene host,int job)
    {
        _host=host;_game=host.Game;Group=job-5;
        Round=ArenaTournamentWork.Status(_game.Globals,Group)+1;
        var r=new ResourceManager(_game.Platform.Assets);
        foreach(string path in new[]{"JArena/JArena.aar","JArena/dir_obj00.aar","JArena/dir_obj01.aar","Common/button.aar"})r.Mount(path);
        _bg=VsSceneArt.Background(r,"info/bg");_direction=VsSceneArt.Background(r,"JArena/direction");
        _art=VsSceneArt.Bank(r,0x820000);_emblem=VsSceneArt.Bank(r,0x830000);_buttons=VsSceneArt.Bank(r,0x510000);
        _emblemActor=new(_emblem.Bank,_emblem.Motions,0x830000+Group){X=59,Y=96};
        _roundLabel=new(_art.Bank,_art.Motions,0x820000){X=172,Y=96};
        _groupLabel=new(_art.Bank,_art.Motions,0x820003+Group){X=172,Y=96};
        _numberPlate=new(_art.Bank,_art.Motions,0x820000+(Round>=10?2:1)){X=172,Y=96};
        _button=new(_buttons.Bank,_buttons.Motions,0x510014){X=256,Y=192};
        _info=new(_game,4,-1,title: 1);
        _info.Show(0x32+Group,RoundText(Round));
        Participants=ArenaTournamentSetup.Prepare(_game,Group);
        _game.Platform.Sound.PlayAuxiliarySequence(0x3B);
        _game.Fade.Start(FadeKind.FromBlack,1);
    }
    /// <summary>0x02151330..0x02151434: the round number for the message's "%", in full-width Shift-JIS digits (table 0x0215DE84:
    /// 0x824F + digit); the tens digit only from round 10 on.</summary>
    public static byte[] RoundText(int round)=>round>=10
        ?[0x82,(byte)(0x4F+round/10),0x82,(byte)(0x4F+round%10)]
        :[0x82,(byte)(0x4F+round%10)];
    public void Update()
    {
        ++_frame;
        if(_slide<8)_slide++;
        if(_phase==0){if(_game.Fade.Step())_phase=1;}
        else if(Ready&&((_game.Platform.Input.Trigger&PadButtons.A)!=0||JArenaScene.TouchesButton(_game.Platform.Input)))   // box 0x0215DE50
        {
            _button.SetMotion(0x510015);_game.Platform.Sound.PlayEffect(0x78,0);_phase=2;_delay=4;
        }
        else if(_phase==2&&--_delay<=0){_game.Fade.Start(FadeKind.ToBlack,1);_phase=3;}
        else if(_phase==3&&_game.Fade.Step()){_host.EndJob(5+Group,0x21,-1);return;}
        Draw();
    }
    private void Draw()
    {
        var p=_game.Platform;var s=p.BottomScreen;
        _bg.ScrollX=-(_frame>>2);_bg.ScrollY=_frame>>2;_bg.Draw(s);
        _direction.DrawAt(s,-32*(8-_slide),0);
        _emblemActor.X=59-32*(8-_slide);_emblemActor.Update();_emblemActor.Draw(s);
        foreach(var a in new[]{_roundLabel,_groupLabel,_numberPlate})
        {a.X=172+24*(8-_slide);a.Update();a.Draw(s);}
        int x=_numberPlate.X;
        VsSceneArt.Draw(_art,0x820007+Round%10,x+(Round>=10?6:-12),96,s);
        if(Round>=10)VsSceneArt.Draw(_art,0x820007+Round/10,x-20,96,s);
        if(Round>=20)VsSceneArt.Draw(_art,0x820018,160,136,s);
        _button.Update();_button.Draw(s);_info.Update();_info.Draw(p.TopScreen);
    }
}
