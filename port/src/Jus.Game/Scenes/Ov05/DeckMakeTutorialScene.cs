using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov02;

namespace Jus.Game.Scenes.Ov05;

/// <summary>DeckMakeTutorial_Add 0x02161184. Plays the authored tutorial.bin using CommonTutorial.
/// The tutorial owns a temporary deck and its own eight-koma pool; it never edits the player's deck collection.</summary>
public sealed class DeckMakeTutorialScene : ISceneTask
{
    private static readonly HashSet<int> Pool=[0x334,0x337,0x1f1,500,0x1c2,0x1c3,0x5f,0x2e2];
    private readonly JusGame _game;
    private readonly ResourceManager _res;
    private readonly CommonInfo _info;
    private readonly AlftFont _font;
    private readonly KomaText _names;
    private readonly TileBackground _listBg;
    private readonly TileBackground _editBg,_editWords,_listTabs;
    private readonly DstxBank _listTabBank,_listPanelBank;
    private Stage? _deckObjs;
    private readonly BattleAbilityTable _abilities;
    private readonly SpriteActor _arrow,_next,_tabFocus,_sortFocus,_filterFocus;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _editArt,_stockArt,_listArt;
    private readonly SessionWork _session=new();
    private readonly int[] _stock=Enumerable.Repeat(-1,6).ToArray();
    private readonly Dictionary<int,int> _heldFlags=new();
    private static readonly (int X,int Y)[] Directions=[(0,1),(-1,0),(0,-1),(1,0)];
    public int HelpAssignments{get;private set;}
    public int StockTransfers{get;private set;}
    public int ReturnedKoma{get;private set;}
    public int FilteredCount{get;private set;}
    public int SortChanges{get;private set;}
    private ComicDeckDisp? _display;
    private KomaList? _list;
    private InputState _virtual;
    private int _filterTab,_filterX,_filterY;
    private int _phase,_x,_y,_held=-1,_seal=-1,_panel,_panelCursor,_selectedSeal,_lastSelected,_grabX,_grabY,_helpX,_helpY,_direction,_stockIndex;
    private bool _waitA,_arrowVisible,_rebuild=true,_helpDirection;
    private int _frames;
    public ComicDeck Deck{get;}
    public CommonTutorial Script{get;}
    public bool Finished{get;private set;}
    public bool WaitingForAdvance=>_waitA;
    public int MessageCount{get;private set;}
    public int PlacementCount{get;private set;}
    public bool Editing=>_list==null;
    public string TraceState=>$"pc={Script.Pc:X} list={_list?.Cursor}:{_list?.Current?.Id:X} pos={_x},{_y} held={_held:X} panel={_panel}/{_panelCursor} seal={_seal} help={_helpDirection} stock={string.Join(",",_stock)} deck={string.Join(",",Deck.Placed.Select(n=>$"{n.Koma.Id:X}@{n.X},{n.Y}:{n.Flags:X}"))}";
    public IReadOnlyList<int> Stock=>_stock.Where(id=>id>=0).ToArray();
    public DeckMakeTutorialScene(JusGame game)
    {
        _game=game;
        var assets=game.Platform.Assets;_res=new(assets);
        _res.Mount("deckmake/deckmake.aar");
        _res.Mount("deckmake/tutorial_d.aar");
        foreach(var n in new[]{"Common/title_icon_2d.aar","Common/button.aar","deckmake/list_obj.aar","deckmake/list_koma1.aar"})_res.Mount(n);
        _listBg=VsSceneArt.Background(_res,"deckmake/list00");
        _listTabBank=new DstxBank(_res.Read("deckmake/list01.dtx"));
        _listTabs=new TileBackground(_listTabBank.Texture,AltmMap.Load(_res,"deckmake/list01.atm"));
        _listPanelBank=new DstxBank(_res.Read("deckmake/list02.dtx"));
        _abilities=BattleAbilityTable.Load(assets);
        _res.Mount("deckmake/edit_obj.aar");
        _res.Mount("deckmake/cdeck_obj.aar");
        _editArt=VsSceneArt.Bank(_res,0x820000);_stockArt=VsSceneArt.Bank(_res,0x810000);_listArt=VsSceneArt.Bank(_res,0x800000);
        _tabFocus=new(_listArt.Bank,_listArt.Motions,0x80002F);
        _sortFocus=new(_listArt.Bank,_listArt.Motions,0x800032);
        _filterFocus=new(_listArt.Bank,_listArt.Motions,0x800030);
        _editBg=VsSceneArt.Background(_res,"deckmake/edit_bg");
        _editWords=VsSceneArt.Background(_res,"deckmake/edit_words");
        var bank=VsSceneArt.Bank(_res,0x6b0000);
        _arrow=new SpriteActor(bank.Item1,bank.Item2,0x6b0000);
        _next=new SpriteActor(bank.Item1,bank.Item2,0x6b0002){X=232,Y=180};
        _font=AlftFont.Load(assets,"font/jskfont.aft");_names=KomaText.Load(assets);
        _info=new CommonInfo(game,0x15,0);
        Deck=new ComicDeck(KomaTable.Load(assets),KomaShapes.Load(assets));
        _session.ResetSlots();OpenList(0);
        Script=new CommonTutorial(_res.Read("deckmake/tutorial.bin"));
        Script.AttachSlot0();Script.Event=Event;
        Script.Message=b=>{MessageCount++;_info.SetScriptText(b);};
        Script.End=()=>{_waitA=false;_phase=2;_game.Fade.Start(FadeKind.ToBlack,1);};
        game.PlayMusic(4,0);game.Fade.Start(FadeKind.FromBlack,1);
    }
    private void OpenList(int selected)
    {
        for(int j=0;j<6;j++)_session.Unk04[j]=Math.Max(0,_stock[j]);
        _list=new KomaList(_game,Deck,_names,_font,0,selected,_session,_res,k=>Pool.Contains(k.Id));
        _list.SetCallback((ev,arg,entry)=>
        {
            if(ev==2&&entry!=null){_lastSelected=_held=entry.Value.Id;EnterEdit();return true;}
            if(ev==0&&arg==1){_held=-1;EnterEdit();return true;}
            return false;
        });
        _list.Enable();_panel=0;
    }
    private void EnterEdit()
    {
        _list?.StoreState(_session);_list=null;_panel=0;_grabX=_grabY=0;
        if(_x>=5){_x=4;_y=_stockIndex<0?1:_stockIndex<3?2:3;}
        if(_held>=0){var shape=Deck.Shapes.For(Deck.Komas.Get(_held)!.Value);_grabX=Array.IndexOf(shape.Cells,(byte)1)%5;ClampHeld();}
        _game.Platform.Sound.PlayEffect(0x78,6);AlWidgetState.InputLockAll=false;
    }
    private bool Event(int code,int arg)
    {
        switch(code)
        {
            case 0:
                _waitA=(_game.Platform.Input.Trigger&PadButtons.A)==0;
                if(!_waitA)_game.Platform.Sound.PlayEffect(0x78,7);
                return _waitA;
            case 1:_arrowVisible=true;break;
            case 2:_arrowVisible=false;break;
            case 3:_arrow.X=arg;break;
            case 4:_arrow.Y=arg;break;
            case 5:break;
        }
        return false;
    }
    private void HandleList(InputState input)
    {
        var key=input.Trigger;
        if(_panel==0)
        {
            if((key&PadButtons.L)!=0){_panel=1;_panelCursor=0;return;}
            if((key&PadButtons.R)!=0){_panel=2;_panelCursor=_list!.Sort;return;}
            _list!.Update(input);return;
        }
        if((key&PadButtons.B)!=0){_panel=0;_list!.FocusList();return;}
        if(_panel==1)
        {
            if((key&PadButtons.Right)!=0)_panelCursor=(_panelCursor+1)%7;
            if((key&PadButtons.Left)!=0)_panelCursor=(_panelCursor+6)%7;
            if((key&PadButtons.Down)!=0){_panel=0;return;}
            if((key&PadButtons.A)!=0)
            {
                if(_panelCursor==6){_list!.ResetFilters();_panel=0;return;}
                _filterTab=_panelCursor;_filterX=_filterY=0;_panel=3;
            }
            return;
        }
        if(_panel==3)
        {
            // 02152EBC: the letter grid is two rows of five; row*5+column is the index.
            int columns=_filterTab==1?5:(_filterTab==0?11:4);
            int rows=_filterTab==1?2:(_filterTab==0?4:1);
            if((key&PadButtons.Right)!=0)_filterX=Math.Min(columns-1,_filterX+1);
            if((key&PadButtons.Left)!=0)_filterX=Math.Max(0,_filterX-1);
            if((key&PadButtons.Down)!=0)_filterY=Math.Min(rows-1,_filterY+1);
            if((key&PadButtons.Up)!=0)_filterY=Math.Max(0,_filterY-1);
            if((key&PadButtons.A)!=0)
            {
                int value=_filterY*columns+_filterX;
                _list!.ApplyFilter(_filterTab,value,_filterX|_filterY<<16);
                FilteredCount=_list.Entries.Count;_panel=1;_panelCursor=_filterTab;
            }
            return;
        }
        if(_panel==2)
        {
            if((key&PadButtons.Down)!=0)_panelCursor=(_panelCursor+1)%6;
            if((key&PadButtons.Up)!=0)_panelCursor=(_panelCursor+5)%6;
            if((key&PadButtons.A)!=0)
            {
                if(_panelCursor<5){_list!.ApplySort(_panelCursor);SortChanges++;}
                _panel=0;_list!.FocusList();
            }
        }
    }
    private void ClampHeld()
    {
        if(_held<0||_x>=5)return;
        var shape=Deck.Shapes.For(Deck.Komas.Get(_held)!.Value);
        int w=Enumerable.Range(0,20).Where(i=>shape.Cells[i]!=0).Max(i=>i%5);
        int h=Enumerable.Range(0,20).Where(i=>shape.Cells[i]!=0).Max(i=>i/5);
        _x=Math.Clamp(_x,_grabX,4-w+_grabX);_y=Math.Clamp(_y,_grabY,3-h+_grabY);
    }
    private bool AddStock(int id)
    {
        int slot=Array.IndexOf(_stock,-1);
        if(slot<0)return false;
        _stock[slot]=id;StockTransfers++;return true;
    }
    private void ReturnList()
    {
        if(_held>=0&&!AddStock(_held))return;
        _held=-1;_seal=-1;_panel=0;_helpDirection=false;
        OpenList(_lastSelected);
    }
    private bool DirectionAllowed(int d)=>Deck.At(_helpX+Directions[d].X,_helpY+Directions[d].Y)!=null ||
        _helpX+Directions[d].X is >=0 and <5 && _helpY+Directions[d].Y is >=0 and <4;
    private void BeginHelp(int x,int y)
    {
        _helpX=x;_helpY=y;_helpDirection=true;
        _direction=Enumerable.Range(0,4).First(DirectionAllowed);
    }
    private void HandleEdit(InputState input)
    {
        var key=input.Trigger;
        if(_helpDirection)
        {
            if((key&PadButtons.B)!=0){_helpDirection=false;return;}
            int d=key switch{PadButtons.Down=>0,PadButtons.Left=>1,PadButtons.Up=>2,PadButtons.Right=>3,_=>-1};
            if(d>=0&&DirectionAllowed(d))_direction=d;
            if((key&PadButtons.A)!=0){Deck.AssignHelp(_helpX,_helpY,_direction+1);HelpAssignments++;_helpDirection=false;_rebuild=true;}
            return;
        }
        if((key&PadButtons.B)!=0){if(_panel!=0){_panel=0;return;}ReturnList();return;}
        if((key&(PadButtons.L|PadButtons.R))!=0){_panel=5;_selectedSeal=0;return;}
        if(_panel==5)
        {
            if((key&PadButtons.Right)!=0)_selectedSeal=_selectedSeal==0?1:2;
            if((key&PadButtons.Left)!=0)_selectedSeal=0;
            if((key&PadButtons.Down)!=0)_selectedSeal=2;
            if((key&PadButtons.Up)!=0)_selectedSeal=1;
            if((key&PadButtons.A)!=0){_seal=_selectedSeal;_panel=0;}
            return;
        }
        if(_x>=5)
        {
            // Native right-hand column: return/clear at y=88, six stock cells at y=104+16*i.
            if((key&PadButtons.Up)!=0)_stockIndex=Math.Max(-1,_stockIndex-1);
            if((key&PadButtons.Down)!=0)_stockIndex=Math.Min(5,_stockIndex+1);
            if((key&PadButtons.Left)!=0){_x=4;_y=_stockIndex<0?1:_stockIndex<3?2:3;ClampHeld();}
            if(_x>=5&&(key&PadButtons.A)!=0)
            {
                if(_stockIndex==-1)
                {
                    if(_held>=0){_heldFlags.Remove(_held);_held=-1;ReturnedKoma++;}
                    else {Deck.Reset();Array.Fill(_stock,-1);_rebuild=true;}
                }
                else {int old=_stock[_stockIndex];_stock[_stockIndex]=_held;_held=old;_grabX=_grabY=0;StockTransfers++;}
            }
            return;
        }
        if((key&PadButtons.Right)!=0)
        {
            int old=_x;_x++;ClampHeld();
            if(_x==old||_x>=5){_x=5;_stockIndex=_y<2?-1:(_y-2)*3;}
        }
        if((key&PadButtons.Left)!=0){_x=Math.Max(0,_x-1);ClampHeld();}
        if((key&PadButtons.Up)!=0){_y=Math.Max(0,_y-1);ClampHeld();}
        if((key&PadButtons.Down)!=0){_y=Math.Min(3,_y+1);ClampHeld();}
        if((key&PadButtons.A)==0)return;
        if(_seal>=0)
        {
            if(Deck.Seal(_seal,_x,_y)){_seal=-1;_rebuild=true;}
            return;
        }
        if(_held>=0)
        {
            int ax=_x-_grabX,ay=_y-_grabY;
            var k=Deck.Komas.Get(_held)!.Value;var shape=Deck.Shapes.For(k);
            var overlaps=new HashSet<DeckNode>();
            for(int i=0;i<20;i++)if(shape.Cells[i]!=0&&Deck.At(ax+i%5,ay+i/5) is {} n)overlaps.Add(n);
            if(overlaps.Count>_stock.Count(id=>id<0))return;
            foreach(var n in overlaps){_heldFlags[n.Koma.Id]=n.Flags;Deck.Remove(n.X,n.Y);AddStock(n.Koma.Id);}
            if(Deck.PlaceAndUpdate(_held,ax,ay,_heldFlags.GetValueOrDefault(_held)&0xF)==ComicDeck.PlaceOk)
            {
                PlacementCount++;if(k.Kind==2&&k.Character<_abilities.Count){var(type,sub,_)=_abilities[k.Character];if(type!=2||sub is 3 or 5 or 6)BeginHelp(ax,ay);}_held=-1;_rebuild=true;
            }
            return;
        }
        if(Deck.At(_x,_y) is { } node)
        {
            _held=node.Koma.Id;_heldFlags[_held]=node.Flags;_grabX=_x-node.X;_grabY=_y-node.Y;Deck.Remove(_x,_y);_rebuild=true;
        }
        else ReturnList();
    }
    public void Update() => Step(true);
    public void Step(bool draw)
    {
        if(Finished)return;
        _frames++;
        if(_phase==0){if(_game.Fade.Step()){_phase=1;Script.Resume();}}
        else if(_phase==1)
        {
            Script.LatchDevices();_virtual=InputState.Next(_virtual,(PadButtons)Script.Pads[0].Current,false,0,0);
            if(_list!=null){if(_panel!=0)_list.AdvanceFocusArt();HandleList(_virtual);}else HandleEdit(_virtual);
            Script.Update((uint)_game.Platform.Input.Trigger);
        }
        else if(_game.Fade.Step())
        {
            Script.Destroy();AlWidgetState.InputLockAll=false;
            var g=_game.Globals;g.Stage.Raw[8]=1;g.Stage.Raw[0x12]=0xc;
            g.Stage.Raw[0x4c]=0;
            int progress=0x3dcc+g.Save.CurrentMission;
            for(int i=0;i<Math.Min(8,(int)g.Stage.Raw[0x4b]);i++)
                if((g.Save.Image.Data[progress]&(1<<i))==0&&g.Stage.Raw[0x4d+i]==0)g.Stage.Raw[0x4c]|=(byte)(1<<i);
            g.Save.SetProgressFlags(4,true);g.Save.SetProgressFlags(0x10,true);
            _game.Platform.Sound.FadeOutMusic(0);g.Director.ExitCode=0;Finished=true;return;
        }
        _info.Update();_arrow.Update();_next.Update();_tabFocus.Update();_sortFocus.Update();_filterFocus.Update();
        if(_arrowVisible&&_frames%23==0)_game.Platform.Sound.PlayEffect(0x78,0xb);
        if(draw)Draw();
    }
    private static void Art((DstxBank Bank,AlmtMotionSet Motions) bank,int motion,int x,int y,IScreen screen)
    {
        if(bank.Motions.Motions.Any(m=>m.Id==motion))VsSceneArt.Draw(bank,motion,x,y,screen);
    }
    private void DrawEditorOverlay(IScreen screen)
    {
        // KomaEdit's native coordinates: deck centres (24+48*x,24+48*y), stock at (248,104+16*i).
        int x=_x>=5?248:24+48*_x,y=_x>=5?104+16*_stockIndex:24+48*_y;
        for(int i=0;i<6;i++)
        {
            if(_stock[i]<0)continue;
            var k=Deck.Komas.Get(_stock[i])!.Value;
            int[] offsets=[0,1,3,9,29,49,69,89];
            if(k.ShapeGroup>=0&&k.ShapeGroup<offsets.Length)Art(_stockArt,0x810000+offsets[k.ShapeGroup]+k.ShapeIndex,248,104+i*16,screen);
        }
        Art(_editArt,0x820019,248,88,screen);
        if(_panel==5)
        {
            // FUN_02159AFC moves toolbar parent to x=0xe8000 (232 px).
            // Widget child x=4, parent y=16; seal children are spaced 16 px.
            int[] sx=[236,236,236],sy=[32,48,64];
            for(int i=0;i<3;i++)Art(_editArt,0x82000D+i*3+(i==_selectedSeal?1:0),sx[i],sy[i],screen);
        }
        if(_helpDirection)
            for(int d=0;d<4;d++)if(DirectionAllowed(d))
                Art(_editArt,(d==_direction?0x82001F:0x82001B)+d,
                    24+48*_helpX+16*Directions[d].X,24+48*_helpY+16*Directions[d].Y,screen);
        // Original edit cursor sprite 0x820000 / selected stock return sprite.
        if(!_helpDirection)Art(_editArt,_x>=5?0x82001A:0x820000,x,y,screen);
        if(_held>=0)
        {
            var k=Deck.Komas.Get(_held)!.Value;
            int[] offsets=[0,1,3,9,29,49,69,89];
            if(k.ShapeGroup>=0&&k.ShapeGroup<offsets.Length)
                Art(_stockArt,0x810000+offsets[k.ShapeGroup]+k.ShapeIndex,x,y,screen);
        }
    }
    private static void DrawBlock(DstxBank bank,int cell,int x,int y,IScreen screen)
    {
        // DSTX type 5/6 cell maps are already decoded to one part per tile, including flip/palette bits.
        foreach(var part in bank.Cells[cell])
        {
            for(int dy=0;dy<8;dy++)for(int dx=0;dx<8;dx++)
            {
                int px=x+part.X+dx,py=y+part.Y+dy;
                if((uint)px>=256||(uint)py>=192)continue;
                int c=bank.Texture.Pixel(part.Tile,(part.Size&0x10)!=0?7-dx:dx,(part.Size&0x20)!=0?7-dy:dy);
                int index=bank.Texture.Is8Bpp?c:part.Palette*16+c;
                if(c!=0&&(uint)index<bank.Texture.Palette.Length)screen.Pixels[py*256+px]=bank.Texture.Palette[index];
            }
        }
    }
    private void DrawListPanel(IScreen screen)
    {
        // 02151CD8, table 0216F6BC. Original list01 map and active filter cell.
        _listTabs.DrawOver(screen);
        int[] xs=[0,24,136,152,168,200,216];
        // FUN_0215224C changes tab pattern on active filters, not mere focus.
        for(int i=0;i<6;i++)if(_list!.FilterActive(i))DrawBlock(_listTabBank,8+i,xs[i],0,screen);
        if(_panel==1)
        {
            // FUN_02150570: group 2 cursor at child (+4,+8), motion 0x2F.
            _tabFocus.X=xs[_panelCursor]+4;_tabFocus.Y=8;_tabFocus.Draw(screen);
        }
        else if(_panel==3&&_filterTab==1)
        {
            // Table 0216D558[1]: DSTX cell 6, x48,y24; two rows of five at spacing 24.
            DrawBlock(_listPanelBank,6,48,24,screen);
            for(int j=0;j<10;j++)
            {
                int x=64+24*(j%5),y=40+24*(j/5);
                Art(_listArt,0x800015+j,x,y,screen);
                if(j==_filterY*5+_filterX){_filterFocus.X=x;_filterFocus.Y=y;_filterFocus.Draw(screen);}
            }
        }
        else if(_panel==2)
        {
            // 021522E4/02152894: slide to x192,y16; list02 block 0 carries the ROM sort labels.
            DrawBlock(_listPanelBank,0,192,16,screen);
            // FUN_021505E8 / 021522E4: group-4 cursor uses motion 0x32,
            // child x=36, y=28+19*i, cursor offset (0,-1).
            _sortFocus.X=228;_sortFocus.Y=43+19*_panelCursor;_sortFocus.Draw(screen);
        }
    }
    private void Draw()
    {
        var p=_game.Platform;_info.Draw(p.TopScreen);
        if(_list!=null){_list.DrawRowsBackground(_listBg,p.BottomScreen);_list.Draw(p.BottomScreen,_panel==0);DrawListPanel(p.BottomScreen);}
        else
        {
            _editBg.Draw(p.BottomScreen);_editWords.DrawAt(p.BottomScreen,0,0);
            if(_rebuild)
            {
                var battleDeck=new BattleDeck(Deck);_display=new ComicDeckDisp(p.Assets,battleDeck,CommonInfo.SeriesCode,deckMake:true);
                _deckObjs=new Stage();
                var objs=new ComicDeckDispObjs(p.Assets,_deckObjs,Deck,battleDeck,_abilities,
                    _game.Tables?.ReadRange(0x02092E34,8)??new byte[]{0,1,255,0,0,255,1,0},
                    _game.Tables?.ReadRange(0x02092E3C,8)??new byte[]{0,20,236,0,0,236,20,0},0x60);
                objs.Node.SetPixelPosition(0,0);_rebuild=false;
            }
            _display?.Draw(p.BottomScreen);_deckObjs?.Draw(p.BottomScreen);
            DrawEditorOverlay(p.BottomScreen);
        }
        if(_arrowVisible)_arrow.Draw(p.BottomScreen);
        if(_waitA)_next.Draw(p.TopScreen);
    }
}

