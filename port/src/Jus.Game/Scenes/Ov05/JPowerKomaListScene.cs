using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov05;

/// <summary>Scene 29, JPowerKomaList_Add 02166994. Mode 1 uses owned
/// one-panel help koma and returns the komatxt tree index, not the koma id.</summary>
public sealed class JPowerKomaListScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly TileBackground _bg;
    private readonly CommonInfo _info;
    private int _phase,_exit;
    public JPowerListPanels Panels{get;}
    public KomaList List{get;}
    public bool Finished{get;private set;}
    public bool Ready=>_phase==1;
    public JPowerKomaListScene(JusGame game,int selection)
    {
        _game=game;
        if(game.Globals.Director.Unk17==0)game.Globals.Session.ResetSlots();
        var a=game.Platform.Assets;
        var deck=new ComicDeck(KomaTable.Load(a),KomaShapes.Load(a));
        var names=KomaText.Load(a);var font=AlftFont.Load(a,"font/jskfont.aft");
        var res=new ResourceManager(a);
        foreach(var path in new[]{"deckmake/deckmake.aar","Common/title_icon_2d.aar","Common/button.aar","deckmake/list_obj.aar","deckmake/list_koma1.aar"})res.Mount(path);
        _bg=VsSceneArt.Background(res,"deckmake/list00");
        var trees=new JPowerTreeData(game);
        List=new KomaList(game,deck,names,font,1,selection,game.Globals.Session,res,jpowerAvailable:trees.HasNew,treeIndex:k=>trees.ResolveIndex(k.Id,names.Value8(k.Id)));
        Panels=new(game,List,res,font);
        List.SetCallback((ev,arg,k)=>
        {
            if(ev==1)return true;
            if(ev==0&&arg==0){Close(-1);return true;}
            if(ev==2&&k is {} entry)
            {
                int index=trees.ResolveIndex(entry.Id,names.Value8(entry.Id));
                if(trees.Find(index)==null)return false;
                Close(index);return true;
            }
            return false;
        });
        _info=new CommonInfo(game,0x17,-1,-1,engine:0);_info.Show(0x44);
        game.PlayMusic(4,0);game.Fade.Start(FadeKind.FromBlack,1);
    }
    private void Close(int code){_exit=code;List.Disable();_game.Fade.Start(FadeKind.ToBlack,1);_phase=2;}
    public void Update()
    {
        if(Finished)return;
        if(_phase!=1||!Panels.Update(_game.Platform.Input))List.Update();
        if(_phase==0&&_game.Fade.Step()){_phase=1;List.Enable();AlWidgetState.InputLockAll=false;}
        else if(_phase==2&&_game.Fade.Step())
        {
            List.StoreState(_game.Globals.Session);
            _game.Globals.Director.ExitCode=_exit;_game.Platform.Sound.FadeOutMusic(0);
            AlWidgetState.InputLockAll=false;Finished=true;return;
        }
        _info.Update();_info.Draw(_game.Platform.TopScreen);
        List.DrawRowsBackground(_bg,_game.Platform.BottomScreen);List.Draw(_game.Platform.BottomScreen,Panels.Mode==0);Panels.Draw(_game.Platform.BottomScreen);
    }
}
