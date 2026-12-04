using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov05;

/// <summary>Scene 30: JPower_Add, ov05 02162410. Uses original tree, icon and balance
/// banks; prerequisite and payment checks are independent of presentation.</summary>
public sealed class JPowerScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly KomaTable _komas;
    private readonly KomaText _names;
    private readonly AlftFont _font;
    private readonly TileBackground _bottom,_top,_infoBackground,_deckBackground;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _series;
    private readonly ResourceManager _komaResources;
    private readonly KomaShapes _shapes;
    private readonly KomaRecord _root;
    private readonly byte[] _seriesName;
    private readonly int _titleSplit;
    private readonly SpriteActor _heading;
    private readonly Dictionary<int,(DstxBank Bank,byte[] Raw)> _artCache=[];
    private int _introFrame,_previewFrame,_previewId=-1;
    public int PreviewKomaId=>_previewId;
    public int PreviewOffset=>_previewFrame<=12?Math.Max(0,256-Math.Max(0,_previewFrame-4)*32):-Math.Max(0,_previewFrame-16)*32;
    public bool PreviewVisible=>_previewId>=0;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _icons,_digits,_buttons;
    private readonly Ov05MessageWindow _window;
    private readonly SpriteActor _unlock;
    private int _phase;
    private JPowerTreeData.Node? _selected;
    public JPowerTreeData Data {get;}
    public JPowerTreeData.Tree Tree {get;}
    public JPowerTreeData.Node? Selected=>_selected;
    public bool Finished{get;private set;}
    public bool Ready=>_phase==1&&!_window.Open;
    public Ov05MessageWindow Window=>_window;
    public JPowerScene(JusGame game,int index)
    {
        _game=game;Data=new(game);Tree=Data.Find(index)??throw new InvalidDataException($"JPower index {index}");
        var a=game.Platform.Assets;_komas=KomaTable.Load(a);_names=KomaText.Load(a);
        _font=AlftFont.Load(a,"font/jskfont.aft");
        _root=_komas.Get(Tree.RootKoma)??throw new InvalidDataException("J Power root koma");
        _shapes=KomaShapes.Load(a);
        _komaResources=new(a);_komaResources.Mount("koma/koma.aar");
        var titles=a.Read("bin/title.bin");int titlePos=(_root.Series-1)*4;
        _seriesName=VsSceneArt.CString(titles,titlePos+BitConverter.ToInt32(titles,titlePos));
        int[] splits=[0,0,0,9,0,0,0,6,0,0,0,0,8,0,0,0,0,0,0,0,0,0,0,0,0,7,0,0,0,0,0,0,0,0,0,9,0,0,6,0,0,0];
        _titleSplit=splits[_root.Series-1]*2;
        var r=new ResourceManager(a);
        foreach(var path in new[]{"jpower/jpower.aar","jpower/jp_icon.aar","jpower/jp_top_obj.aar","Common/button.aar","info/info.aar","Common/title_icon_2d.aar"})r.Mount(path);
        _bottom=VsSceneArt.Background(r,"jpower/jp");_top=VsSceneArt.Background(r,"jpower/jp_top");
        _icons=VsSceneArt.Bank(r,0xB00000);_digits=VsSceneArt.Bank(r,0xB20000);_buttons=VsSceneArt.Bank(r,0x510000);
        _series=VsSceneArt.Bank(r,0xA01000);
        _infoBackground=VsSceneArt.Background(r,"info/bg");_deckBackground=VsSceneArt.Background(r,"deckselect/deck_base");
        _heading=new(_digits.Bank,_digits.Motions,0xB20000){X=128,Y=0};
        _window=new(game,CommWinMessages.Load(a),_font);
        _unlock=new(_icons.Bank,_icons.Motions,0xB0002F){Visible=false};
        game.PlayMusic(4,0);game.Fade.Start(FadeKind.FromBlack,1);
    }
    private static int X(JPowerTreeData.Node n)=>68+n.Column*40;
    private static int Y(JPowerTreeData.Node n)=>22+n.Row*56;
    private bool Focusable(JPowerTreeData.Node n)=>Data.Accessible(Tree,n);
    public bool SelectNode(int column,int row)
    {
        var n=Tree.Nodes.FirstOrDefault(n=>n.Column==column&&n.Row==row);
        if(n is null||!Focusable(n))return false;
        _selected=n;return true;
    }
    private void Move(int dx,int dy)
    {
        // 02163784/02163804: search columns with row-priority table 0216D73C.
        int col=_selected?.Column??(dx<0?5:-1),row=_selected?.Row??1;
        int[][] priority=[[0,1,2],[1,0,2],[2,1,0]];
        if(dx!=0)
        {
            for(int c=col+dx;c>=0&&c<5;c+=dx)
                foreach(int r in priority[row])
                    if(SelectNode(c,r))return;
            _selected=null;return;
        }
        if(_selected is null)
        {
            int rootRow=dy<0?0:2;
            _selected=Tree.Nodes.FirstOrDefault(n=>n.Row==rootRow&&Focusable(n));return;
        }
        int targetRow=(row+dy+3)%3;
        var target=Tree.Nodes.Where(n=>n.Row==targetRow&&Focusable(n))
            .OrderBy(n=>Math.Abs(n.Column-col)).ThenBy(n=>n.Column).FirstOrDefault();
        if(target is not null)_selected=target;
        else if(targetRow==1)_selected=null;
    }
    private byte[] TargetName(JPowerTreeData.Node n)
    {
        var assets=_game.Platform.Assets;
        if(n.Kind==1)
        {
            var name=_names.NameBytes(n.Target);
            var size=_komas.Get(n.Target)?.ShapeGroup??0;
            return [..name.TakeWhile(b=>b!=0),0x82,(byte)(0x50+size),0x83,0x52,0x83,0x7D];
        }
        if(n.Kind==2)return _names.NameBytes(Data.AbilityOwner(n.Target));
        if(n.Kind==3)
        {
            var r=new ResourceManager(assets);r.Mount("jgalaxy/jgalaxy.aar");
            var planet=JGalaxyData.Load(r).Planets.FirstOrDefault(p=>p.UnlockKind==2&&p.UnlockArgs[0]==n.Target);
            return planet is null?[]:VsSceneArt.CString(planet.Raw,0);
        }
        if(n.Kind==4)
        {
            byte[] b=assets.Read("bin/stage.bin");int p=n.Target*8;
            return VsSceneArt.CString(b,p+BitConverter.ToInt32(b,p));
        }
        if(n.Kind==6&&_game.Tables is {} tables)
        {
            var r=new ResourceManager(assets);r.Mount("deck/Deck.aar");
            return VsSceneArt.CString(r.Read($"deck/{tables.DeckFolders[1]}/{n.Target%1000:D3}.bin"),0x40);
        }
        if(n.Kind is 8 or 9 or 10)
            return new DatabaseRecords(_game).Name(n.Kind==8?DatabaseRecords.Category.Demo:n.Kind==9?DatabaseRecords.Category.Bgm:DatabaseRecords.Category.Manga,n.Target);
        if(n.Kind is 5 or 7)
        {
            byte[] b=assets.Read(n.Kind==5?"bin/infoname.bin":"bin/title.bin");
            int p=(n.Target+(n.Kind==5?1:0))*4;
            if(p+4<=b.Length){int q=p+BitConverter.ToInt32(b,p);if(q>=0&&q<b.Length)return VsSceneArt.CString(b,q);}
        }
        return [];
    }
    private void Notify(JPowerTreeData.Node n,bool owned=false)
    {
        _window.ShowItem(JPowerTreeData.NotificationId(n.Kind),TargetName(n),owned);_phase=6;
        if(n.Kind==1){_previewId=n.Target;_previewFrame=0;}
    }
    private void Press()
    {
        if(_selected is not {} n||!Data.Accessible(Tree,n)){_game.Platform.Sound.PlayEffect(0x78,2);return;}
        _game.Platform.Sound.PlayEffect(0x78,0);
        if(Data.Owned(n)){Notify(n,true);return;}
        _phase=Data.Affordable(n)?2:3;_window.Show(_phase==2?0x5C:0x5D);
    }
    public void Update()
    {
        if(Finished)return;
        var p=_game.Platform;var input=p.Input;
        _introFrame++;_heading.Update();
        if(_previewId>=0)
        {
            if(_window.Decided&&_previewFrame>=12){_previewFrame++;if(_previewFrame>=24)_previewId=-1;}
            else if(_previewFrame<12)_previewFrame++;
        }
        if(_phase==0){if(_game.Fade.Step())_phase=1;}
        else if(_phase==1)
        {
            if((input.Trigger&PadButtons.B)!=0||(input.TouchEdge()&&input.TouchX>=224&&input.TouchY>=168))
            {_game.Fade.Start(FadeKind.ToBlack,1);_phase=8;}
            else if((input.Trigger&PadButtons.A)!=0)Press();
            else if((input.Trigger&PadButtons.Right)!=0)Move(1,0);
            else if((input.Trigger&PadButtons.Left)!=0)Move(-1,0);
            else if((input.Trigger&PadButtons.Up)!=0)Move(0,-1);
            else if((input.Trigger&PadButtons.Down)!=0)Move(0,1);
            else if(input.TouchEdge())
            {
                var hit=Tree.Nodes.FirstOrDefault(n=>Focusable(n)&&Math.Abs(X(n)-input.TouchX)<=15&&Math.Abs(Y(n)-input.TouchY)<=16);
                if(hit is not null){if(NativeTouch.Dispatch(input,true,hit==_selected)==TouchDispatch.Activate)Press();else _selected=hit;}
                else if(input.TouchX<30)_selected=null;
            }
        }
        else if(_phase is 2 or 3)
        {
            _window.Update();
            if(_window.Closed)
            {
                if(_phase==2&&_window.Answer==0&&_selected is {} n&&Data.Accessible(Tree,n)&&Data.Affordable(n)&&!Data.Owned(n))
                {_game.Fade.Start(FadeKind.ToWhite,2);_phase=4;}
                else _phase=1;
            }
        }
        else if(_phase==4&&_game.Fade.Step())
        {
            _game.Fade.Start(FadeKind.FromWhite,1);_phase=7;
        }
        else if(_phase==7&&_game.Fade.Step())
        {
            if(_selected is null||!Data.Purchase(Tree,_selected)){_phase=1;}
            else
            {
                _phase=5;_unlock.SetMotion(0xB0002F);_unlock.X=X(_selected);_unlock.Y=Y(_selected);_unlock.Visible=true;
                p.Sound.PlayEffect(0x78,8);
            }
        }
        else if(_phase==5)
        {
            _unlock.Update();
            if(_unlock.Ended){_unlock.Visible=false;p.Sound.PlayEffect(0x78,9);Notify(_selected!);}
        }
        else if(_phase==6){_window.Update();if(_window.Closed&&_previewId<0)_phase=1;}
        else if(_phase==8&&_game.Fade.Step())
        {
            p.Sound.FadeOutMusic(0);_game.Globals.Director.ExitCode=0;Finished=true;return;
        }
        Draw();
    }
    private int Icon(JPowerTreeData.Node n)
    {
        if(!Data.Owned(n))return 1;
        return n.Kind switch {1=>2+(_komas.Get(n.Target)?.ShapeGroup??0),2=>13,3=>14,4=>16,5=>12,6=>17,7=>11,8 or 9 or 10=>10,11=>15,_=>1};
    }
    private void Number(IScreen s,int value,int x,int y,int start)
    {
        var str=Math.Clamp(value,0,99999).ToString();
        int right=x+(str.Length-1)*6/2;
        for(int i=0;i<str.Length;i++)VsSceneArt.Draw(_digits,0xB20000+start+str[i]-'0',right-(str.Length-1-i)*6,y,s);
    }
    private void DrawKoma(int id,IScreen screen,int x,int y,bool root)
    {
        var k=_komas.Get(id)??throw new InvalidDataException("Koma preview id");
        if(!_artCache.TryGetValue(id,out var art))
        {
            var raw=_komaResources.Read(ComicDeckDisp.ArtPath(k,i=>_game.Tables?.SeriesCodes[i]));
            art=(new DstxBank(raw),raw);_artCache.Add(id,art);
        }
        var shape=_shapes.For(k).Cells;
        int first=Array.FindIndex(shape,c=>c!=0);
        int originX=root?x-first%5*48:x,originY=root?y-first/5*48:y;
        int part=0;
        for(int i=0;i<shape.Length&&part<art.Bank.Blocks.Count;i++)
            if(shape[i]!=0)
            {
                DstxBgBlock.Draw(screen,art.Bank,part,DstxBgBlock.ReadEntry(art.Raw,part),
                    originX+i%5*48,originY+i/5*48,art.Bank.Texture.Palette);
                part++;
            }
    }
    private void CenterText(byte[] bytes,IScreen screen,int center,int y,int width)
    {
        var text=new TextCanvas(_font,width,16){Alignment=2};text.Print(bytes);text.Draw(screen,center-width/2,y);
    }
    private void DrawCost(JPowerTreeData.Node n,IScreen s)
    {
        int x=X(n)-4,y=Y(n)+10;
        VsSceneArt.Draw(_icons,Data.Affordable(n)?0xB00012:0xB00013,x,y,s);
        int row=0;
        for(int c=0;c<6;c++)if(n.Cost[c]!=0)
        {
            int dy=y+12+8*row++;
            VsSceneArt.Draw(_icons,0xB00015+c,x-7,dy,s);
            string num=n.Cost[c].ToString();int right=x+7+(num.Length-1)*7/2;
            for(int i=0;i<num.Length;i++)VsSceneArt.Draw(_icons,0xB0001B+num[i]-'0',right-7*(num.Length-1-i),dy,s);
        }
    }
    private void Draw()
    {
        var p=_game.Platform;var b=p.BottomScreen;var t=p.TopScreen;
        _bottom.Draw(b);
        _infoBackground.ScrollX=_introFrame/4;_infoBackground.ScrollY=-_introFrame/4;_infoBackground.Draw(t);
        int slide=Math.Max(0,192-24*_introFrame);
        _top.DrawAt(t,0,slide);
        VsSceneArt.Draw(_icons,0xB00002,28,78,b);
        foreach(var n in Tree.Nodes.Where(n=>n.Kind!=0&&Focusable(n)))
        {
            int link=n.Link switch{1=>3,2=>2,3=>4,_=>0};
            VsSceneArt.Draw(_icons,(Data.Owned(n)?0xB0002A:0xB00025)+link,X(n)-12,Y(n),b);
            VsSceneArt.Draw(_icons,0xB00000+Icon(n),X(n),Y(n),b);

        }
        if(_selected is {} selected)
        {
            if(!Data.Owned(selected))DrawCost(selected,b);
        }
        VsSceneArt.Draw(_icons,0xB00000,_selected is {} focus?X(focus)-12:16,_selected is {} f?Y(f):78,b);
        VsSceneArt.Draw(_buttons,0x510000,256,192,b);_unlock.Draw(b);
        DrawKoma(Tree.RootKoma,t,16,48+slide,true);
        _heading.Draw(t);
        int split=_titleSplit>0&&_titleSplit<_seriesName.Length?_titleSplit:0;
        byte[] first=split>0?_seriesName[..split]:_seriesName;
        CenterText(first,t,168,56+slide-(split>0?8:0),168);
        if(split>0)CenterText(_seriesName[split..],t,168,64+slide,152);
        int titleX=164-_font.MeasureLine(first)/2-10;
        VsSceneArt.Draw(_series,0xA01000+_root.Series-1,titleX,64+slide-(split>0?8:0),t);
        VsSceneArt.Draw(_digits,0xB20024,titleX,64+slide-(split>0?8:0),t);
        VsSceneArt.Draw(_digits,0xB20001,160,72+slide+(split>0?8:0),t);
        CenterText(_names.NameBytes(Tree.RootKoma),t,164,80+slide+(split>0?8:0),152);
        var bal=Data.Balances;
        for(int i=0;i<6;i++)
        {
            int x=60+i*34;Number(t,bal[i],x,142+slide,3);
            if(_selected is null||Data.Owned(_selected))VsSceneArt.Draw(_digits,0xB20022,x,162+slide,t);
            else if(_selected is {} n)
            {
                bool affordable=Data.Affordable(n);
                int remaining=Data.Preview(n)[i];
                if(remaining==0&&!affordable)VsSceneArt.Draw(_digits,0xB20017,x,162+slide,t);
                else if(remaining==bal[i]&&affordable)VsSceneArt.Draw(_digits,0xB20022,x,162+slide,t);
                else Number(t,remaining,x,162+slide,affordable?24:13);
            }
        }
        if(_selected is {} node&&!Data.Owned(node)&&!Data.Affordable(node))
            VsSceneArt.Draw(_digits,0xB20002,27,161+slide,t);
        if(_previewId>=0)
        {
            int px=PreviewOffset;
            _deckBackground.DrawAt(t,px,0);DrawKoma(_previewId,t,px+8,0,false);
        }
        _window.Draw(b);
    }
}
