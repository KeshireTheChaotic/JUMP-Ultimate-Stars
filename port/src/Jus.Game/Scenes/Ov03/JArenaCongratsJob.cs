using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov03;

/// <summary>Jobs 1B..1E: JACongrats_Add 02159D5C and timed callbacks
/// 0215AC60/AE24/B04C/ACA8. Native tick thresholds converted to DS display frames.</summary>
public sealed class JArenaCongratsJob : IJArenaJob
{
    // Nitro OS_GetTick uses timer clock /64; one DS frame = 560190 CPU cycles.
    public const int CelebrationFrames=572, ChallengeFrames=343;
    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly TileBackground _infoTop,_infoBottom,_top,_bottom;
    private readonly TileBackground? _portraitTop,_portraitBottomA,_portraitBottomB;
    private readonly List<SpriteActor> _topActors=[],_bottomActors=[],_lateTop=[],_lateBottom=[];
    private readonly SpriteActor _challenge;
    private readonly SpriteActor? _intro;
    private readonly BattleLayerBuffer _challengeLayer=new();
    private readonly PaletteAnimation? _palette;
    private int _phase,_frame,_elapsed,_windowCenter=314;
    private static readonly int[] WindowWidths=[96,100,104,106,108,110,112,112,114,114];
    private static readonly int[] WindowWidthsEnd=[114,114,112,112,110,108,106,104,100,96];
    private static readonly ushort[] FlashColors=[0x5E00,0x6E60,0x4D80,0x6E60];
    private static readonly ushort[] FlashColorsB=[0x6E60,0x4D80,0x5E00,0x4D80];
    public int Group{get;}
    public int PortraitId{get;}=-1;
    public int ChallengeId{get;}
    public bool HasChallenge=>ChallengeId>=0;
    public int Phase=>_phase;
    public int Elapsed=>_elapsed;
    public int WindowCenter=>_windowCenter;
    public JArenaCongratsJob(JArenaScene host,int job)
    {
        _host=host;_game=host.Game;Group=job-0x1B;host.TournamentGroup=Group;
        var r=new ResourceManager(_game.Platform.Assets);
        foreach(var path in new[]{"JArena/JArena.aar","JArena/congra_obj00_2d.aar","JArena/congra_obj10_2d.aar","JArena/challenge.aar"})r.Mount(path);
        _infoTop=VsSceneArt.Background(r,"info/bg");_infoBottom=VsSceneArt.Background(r,"info/bg");
        var a=VsSceneArt.Bank(r,0x881000);var b=VsSceneArt.Bank(r,0x891000);
        SpriteActor Actor((DstxBank,AlmtMotionSet) bank,int id,int x,int y)=>new(bank.Item1,bank.Item2,id){X=x,Y=y};
        TileBackground Layer(string dig,string atm)=>new(DsigImage.Load(r,dig),AltmMap.Load(r,atm));
        if(Group==3)
        {
            _top=VsSceneArt.Background(r,"JArena/congra_top10");
            _bottom=Layer("JArena/congra00.dig","JArena/congra10.atm");
            _portraitTop=VsSceneArt.Background(r,"JArena/congra_all_a");
            _portraitBottomA=VsSceneArt.Background(r,"JArena/congra_all_b");
            _topActors.Add(Actor(b,0x891000,128,0));
            _topActors.Add(Actor(b,0x891002,128,96));_bottomActors.Add(Actor(b,0x891001,128,96));
            _lateBottom.Add(Actor(b,0x891003,128,128));_lateBottom.Add(Actor(b,0x891004,128,80));
        }
        else
        {
            _top=VsSceneArt.Background(r,"JArena/congra_top00");_bottom=VsSceneArt.Background(r,"JArena/congra00");
            r.Mount("Common/chr/chr.aar");
            var names=_game.Tables?.BattleCharaNames??throw new InvalidDataException("Missing original character table");
            int leader=(sbyte)_game.Globals.Stage.Raw[0x12];
            TileBackground? TryPortrait(int index,string suffix)
            {
                if((uint)index>=names.Length)return null;
                string stem="Common/chr/"+names[index].Name;
                try{return Layer(stem+suffix+".dig",stem+"a"+suffix+".atm");}
                catch(FileNotFoundException){return null;}catch(KeyNotFoundException){return null;}
            }
            _portraitTop=TryPortrait(leader,"c");
            if(_portraitTop is null){leader=12;_portraitTop=TryPortrait(leader,"c");}
            PortraitId=leader;
            _portraitBottomA=TryPortrait(leader,"a")??throw new InvalidDataException("Missing congratulations portrait a");
            _portraitBottomB=TryPortrait(leader,"b")??throw new InvalidDataException("Missing congratulations portrait b");
            _topActors.Add(Actor(a,0x881000+Group,128,0));_topActors.Add(Actor(a,0x881003,128,68));
            _topActors.Add(Actor(b,0x891002,128,96));_bottomActors.Add(Actor(b,0x891001,128,96));
            _bottomActors.Add(Actor(a,0x881009+Group,128,172));
            _intro=Actor(a,0x881007,128,112);
            _lateTop.Add(Actor(a,0x881008+Group,128,152));_lateTop.Add(Actor(a,0x881004,128,84));
            _lateBottom.Add(Actor(a,0x88100C,128,116));_lateBottom.Add(Actor(a,0x88100D,128,140));
            _palette=new(_bottom.Image,0xC1,12,0){P16=8,P17=10,Dir19=1};
        }
        _challenge=Actor(VsSceneArt.Bank(r,0x8C1000),0x8C1000,128,80);
        // Constructor prepares the challenge before either timed screen runs.
        ChallengeId=ArenaChallenge.Prepare(_game,Group);
        _game.Platform.Sound.FadeOutMusic(8);_game.Fade.Start(FadeKind.FromBlack,1);
    }
    public void Update()
    {
        ++_frame;
        switch(_phase)
        {
            case 0:
                if(_game.Fade.Step()){_game.Platform.Sound.PlayAuxiliarySequence(0x3A);_phase=1;_elapsed=0;}
                break;
            case 1:
                if(++_elapsed>=CelebrationFrames)
                {
                    if(!HasChallenge){_game.Fade.Start(FadeKind.ToBlack,1);_phase=3;}
                    else{_phase=2;_elapsed=0;}
                }
                break;
            case 2:
                ++_elapsed;
                _windowCenter=_elapsed switch{4=>268,6=>236,8=>205,10=>180,12=>156,14 or 20 or 28=>128,16 or 24=>126,224=>136,228=>139,232=>100,236=>28,238=>-4,240=>-60,_=>_windowCenter};
                if(_elapsed==12)_game.Platform.Sound.PlayEffect(0x78,0xB);
                if(_elapsed>=ChallengeFrames){_game.Fade.Start(FadeKind.ToBlack,1);_phase=3;}
                break;
            case 3:
                if(_game.Fade.Step()){_host.EndJob(0x1B+Group,0x1F,HasChallenge?1:0);return;}
                break;
        }
        _palette?.Update();
        if(Group!=3&&_frame%11==0)
        {
            int i=(_frame/11)%4;var p=_bottom.Image.Palette555;
            p[0xC2]=FlashColors[i];p[0xC3]=FlashColorsB[i];_bottom.Image.Refresh();
        }
        Draw();
    }
    private void Draw()
    {
        var p=_game.Platform;var t=p.TopScreen;var s=p.BottomScreen;
        _infoTop.ScrollX=_infoBottom.ScrollX=-(_frame>>2);_infoTop.ScrollY=_infoBottom.ScrollY=_frame>>2;
        _infoTop.Draw(t);_infoBottom.Draw(s);
        _top.DrawOver(t);_bottom.DrawOver(s);
        _portraitTop?.DrawOver(t);_portraitBottomB?.DrawOver(s);_portraitBottomA?.DrawOver(s);
        void Actors(List<SpriteActor> list,IScreen screen){foreach(var a in list){a.Update();a.Draw(screen);}}
        Actors(_topActors,t);Actors(_bottomActors,s);
        // 0215A83C..A894 starts 0x881007 (27 frames); its motion-completion event
        // 0x10 invokes 0215B380 to activate the 0x102 child group.
        if(_intro is not null){_intro.Update();_intro.Draw(t);}
        if(_intro is null||_intro.Ended){Actors(_lateTop,t);Actors(_lateBottom,s);}
        if(_phase==2||(_phase==3&&HasChallenge))
        {
            _challengeLayer.Clear(0);_challenge.Update();_challenge.Draw(_challengeLayer);
            // WIN0H updates per HBlank (0215B270/2C4), with a 116px-wide center.
            DsDisplay.WindowedOverlay(s,_challengeLayer,DsLayers.Obj,y=>
            {
                int width=y<16||y>=156?0:y<26?WindowWidths[y-16]:y>=146?WindowWidthsEnd[y-146]:116;
                return DsScanline.Default with {Window0=DsWindow.Clamped(_windowCenter-width/2,16,width,140),
                    Inside0=new(DsLayers.Obj,false),Outside=new(0,false)};
            });
        }
    }
}
