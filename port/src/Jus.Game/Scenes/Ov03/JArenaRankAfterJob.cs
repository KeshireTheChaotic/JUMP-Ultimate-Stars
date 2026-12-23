using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov03;

/// <summary>JARankBtlAft_Add (021517CC), jobs 9..12. A ends at job 0xD; scoring happens there.</summary>
public sealed class JArenaRankAfterJob : IJArenaJob
{
    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly TileBackground _bg,_direction;
    private readonly SpriteActor _emblem,_plate,_button;
    private readonly CommonInfo _info;
    private int _frame,_phase,_slide,_delay;
    public int Group{get;}
    public bool Ready=>_phase==1&&_slide==8;
    public JArenaRankAfterJob(JArenaScene host,int job)
    {
        _host=host;_game=host.Game;Group=job-9;host.TournamentGroup=Group;
        var r=new ResourceManager(_game.Platform.Assets);
        foreach(var path in new[]{"JArena/JArena.aar","JArena/dir_obj00.aar","JArena/dir_obj01.aar","Common/button.aar"})r.Mount(path);
        _bg=VsSceneArt.Background(r,"info/bg");_direction=VsSceneArt.Background(r,"JArena/direction");
        var emblem=VsSceneArt.Bank(r,0x830000);var art=VsSceneArt.Bank(r,0x820000);var buttons=VsSceneArt.Bank(r,0x510000);
        _emblem=new(emblem.Item1,emblem.Item2,0x830004){X=59,Y=96};
        _plate=new(art.Item1,art.Item2,0x820011){X=164,Y=96};
        _button=new(buttons.Item1,buttons.Item2,0x510014){X=256,Y=192};
        _info=new(_game,5,-1,title: 1);_info.Show(0x36);
        _game.Platform.Sound.FadeOutMusic(8);_game.Platform.Sound.PlayAuxiliarySequence(0x39);
        _game.Fade.Start(FadeKind.FromBlack,1);
    }
    public void Update()
    {
        ++_frame;if(_slide<8)_slide++;
        if(_phase==0){if(_game.Fade.Step())_phase=1;}
        else if(Ready&&((_game.Platform.Input.Trigger&PadButtons.A)!=0||JArenaScene.TouchesButton(_game.Platform.Input)))   // box 0x0215DFF4
        { _button.SetMotion(0x510015);_game.Platform.Sound.PlayEffect(0x78,0);_phase=2;_delay=4; }
        else if(_phase==2&&--_delay<=0){_game.Fade.Start(FadeKind.ToBlack,1);_phase=3;}
        else if(_phase==3&&_game.Fade.Step()){_host.EndJob(9+Group,0xD,-1);return;}
        var p=_game.Platform;var s=p.BottomScreen;
        _bg.ScrollX=-(_frame>>2);_bg.ScrollY=_frame>>2;_bg.Draw(s);
        _direction.DrawAt(s,-32*(8-_slide),0);
        _emblem.X=59-32*(8-_slide);_emblem.Update();_emblem.Draw(s);
        _plate.X=164+24*(8-_slide);_plate.Update();_plate.Draw(s);
        _button.Update();_button.Draw(s);_info.Update();_info.Draw(p.TopScreen);
    }
}

