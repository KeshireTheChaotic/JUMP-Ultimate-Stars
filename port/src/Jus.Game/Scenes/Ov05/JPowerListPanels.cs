using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov05;

/// <summary>List index and sort panels, native list01/list02 banks and table 0216D558.
/// Mode 1 uses owned help koma to derive valid filter choices.</summary>
public sealed class JPowerListPanels
{
    private readonly KomaList _list;
    private readonly DstxBank _tabs,_panels;
    private readonly TileBackground _tabMap;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _art,_series;
    private readonly AlftFont _font;
    private readonly JusGame _game;
    private readonly DsSurface _underlay=new(),_paneSurface=new();
    private int _tab,_cursor,_slide,_effectFrame,_exitMode;
    private bool _closing,_transition;
    public bool TransitionActive=>_transition;
    public int DimAmount=>_closing?Math.Max(0,_effectFrame*2):Math.Min(8,(4-_effectFrame)*2);
    public int SlideOffset=>_closing?(4-_slide)*16:_slide*16;
    private void StartTransition(bool closing,int target=0)
    {
        _transition=true;_closing=closing;_exitMode=target;_slide=Mode==2?4:0;_effectFrame=4;
        AlWidgetState.InputLockAll=true;
    }
    private void EndTransition()
    {
        if(_closing){Mode=_exitMode;_closing=false;if(Mode==1)_cursor=_tab;else _list.FocusList();}
        _transition=false;AlWidgetState.InputLockAll=false;
    }
    private readonly int[] SortIds;
    public IReadOnlyList<int> AvailableSorts=>SortIds;
    // 02151CD8 explicitly disables filter tabs 2..5 in mode 1.
    private readonly int[] EnabledTabs;
    private readonly int _listMode;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _shape;
    public IReadOnlyList<int> AvailableTabs=>EnabledTabs;
    private int TouchTab(int x)
    {
        // 0216F6BC: series 0..23, kana 24..135, reset 216..255.
        return x<24?0:x<136?1:x>=216?6:_listMode==1?-1:x<152?2:x<168?3:x<200?4:5;
    }
    private int StepTab(int delta)=>EnabledTabs[(Array.IndexOf(EnabledTabs,_cursor)+delta+EnabledTabs.Length)%EnabledTabs.Length];
    private int[] _choices=[];
    private int[] _shapeGroups=[];
    private int _shapeGroup,_shapeFocus;
    public int ShapeGroup=>_shapeGroup;
    public IReadOnlyList<int> Choices=>_choices;
    private void SelectShapeGroup(int group)
    {
        _shapeGroup=group;_choices=_list.FilterChoices(3).Where(v=>(v>>8)==group).ToArray();
        _cursor=0;_shapeFocus=0;
    }
    private static readonly int[] TabX=[0,24,136,152,168,200,216];
    private static readonly int[] Cell=[2,6,7,9,11,12], X=[16,48,104,16,104,128], Y=[24,24,24,24,24,24],
        OffsetX=[12,16,16,16,24,16], OffsetY=[40,16,16,16,16,16], StepX=[20,24,24,20,40,24], StepY=[24,24,24,20,24,24], Cols=[11,5,4,10,3,4];
    public int Mode{get;private set;} // 0 rows, 1 tabs, 2 sort, 3 filter grid
    public int Cursor=>_cursor;
    public JPowerListPanels(JusGame game,KomaList list,ResourceManager res,AlftFont font,int mode=1)
    {
        _game=game;_list=list;_font=font;_listMode=mode;
        SortIds=mode==1?[0,1,5]:[0,1,2,3,4,5];EnabledTabs=mode==1?[0,1,6]:[0,1,2,3,4,5,6];
        _shape=VsSceneArt.Bank(res,0x810000);
        _tabs=new(res.Read("deckmake/list01.dtx"));
        _panels=new(res.Read("deckmake/list02.dtx"));
        _tabMap=new(_tabs.Texture,AltmMap.Load(res,"deckmake/list01.atm"));
        _art=VsSceneArt.Bank(res,0x800000);_series=VsSceneArt.Bank(res,0xA01000);
        list.PanelRequested+=kind=>Open(kind==5?2:1);
    }
    private void Open(int mode){Mode=mode;_cursor=mode==2?Math.Max(0,Array.IndexOf(SortIds,_list.Sort)):0;if(mode==2)StartTransition(false);else AlWidgetState.InputLockAll=false;}
    private void Close(){if(Mode is 2 or 3){StartTransition(true);return;}Mode=0;_list.FocusList();AlWidgetState.InputLockAll=false;}
    public bool Update(InputState i)
    {
        if(Mode==0)
        {
            if((i.Trigger&PadButtons.L)!=0){Open(1);return true;}
            if((i.Trigger&PadButtons.R)!=0){Open(2);return true;}
            if(i.TouchEdge()&&i.TouchY<16)
            {int tab=TouchTab(i.TouchX);if(tab>=0){Open(1);_cursor=tab;}return true;}
            return false;
        }
        _list.AdvanceFocusArt();
        if(TransitionActive)
        {
            if(_slide>0)_slide--;
            if(_effectFrame>0){_effectFrame--;return true;}
            EndTransition();return true;
        }
        if((i.Trigger&PadButtons.B)!=0){if(Mode==3)StartTransition(true,1);else Close();return true;}
        if(Mode==1)
        {
            if((i.Trigger&PadButtons.Right)!=0)_cursor=StepTab(1);
            if((i.Trigger&PadButtons.Left)!=0)_cursor=StepTab(-1);
            if((i.Trigger&PadButtons.Down)!=0){Close();return true;}
            bool activate=false;
            if(i.TouchEdge()&&i.TouchY<16){int tab=TouchTab(i.TouchX);if(tab<0)return true;activate=NativeTouch.Dispatch(i,true,tab==_cursor)==TouchDispatch.Activate;_cursor=tab;}
            if((i.Trigger&PadButtons.A)!=0||activate)
            {
                if(_cursor==6){_list.ResetFilters();Close();return true;}
                _tab=_cursor;_choices=_list.FilterChoices(_tab);
                if(_tab==3){_shapeGroups=_choices.Select(v=>v>>8).Distinct().ToArray();if(_shapeGroups.Length>0)SelectShapeGroup(_shapeGroups[0]);}_cursor=0;Mode=3;StartTransition(false);
            }
        }
        else if(Mode==2)
        {
            if((i.Trigger&PadButtons.Down)!=0)_cursor=(_cursor+1)%SortIds.Length;
            if((i.Trigger&PadButtons.Up)!=0)_cursor=(_cursor+SortIds.Length-1)%SortIds.Length;
            bool activate=false;
            if(i.TouchEdge()&&i.TouchX>=192&&i.TouchY>=33&&i.TouchY<33+19*SortIds.Length){int target=Math.Clamp((i.TouchY-33)/19,0,SortIds.Length-1);activate=NativeTouch.Dispatch(i,true,target==_cursor)==TouchDispatch.Activate;_cursor=target;}
            if((i.Trigger&PadButtons.A)!=0||activate)
            {if(SortIds[_cursor]!=5)_list.ApplySort(SortIds[_cursor]);Close();}
        }
        else if(_tab==3&&_shapeGroups.Length>0)
        {
            int groupIndex=Array.IndexOf(_shapeGroups,_shapeGroup);
            if(_shapeFocus==0)
            {
                if((i.Trigger&PadButtons.Right)!=0)SelectShapeGroup(_shapeGroups[Math.Min(_shapeGroups.Length-1,groupIndex+1)]);
                if((i.Trigger&PadButtons.Left)!=0)SelectShapeGroup(_shapeGroups[Math.Max(0,groupIndex-1)]);
                if((i.Trigger&(PadButtons.Down|PadButtons.A))!=0)_shapeFocus=1;
            }
            else
            {
                if((i.Trigger&PadButtons.Right)!=0)_cursor=Math.Min(_choices.Length-1,_cursor+1);
                if((i.Trigger&PadButtons.Left)!=0)_cursor=Math.Max(0,_cursor-1);
                if((i.Trigger&PadButtons.Down)!=0)_cursor=Math.Min(_choices.Length-1,_cursor+10);
                if((i.Trigger&PadButtons.Up)!=0){if(_cursor<10)_shapeFocus=0;else _cursor-=10;}
                if((i.Trigger&PadButtons.A)!=0){_list.ApplyFilter(3,_choices[_cursor],_cursor|(_shapeGroup<<16));StartTransition(true,1);}
            }
            if(i.TouchEdge())
            {
                int gx=(i.TouchX-28+10)/20;
                if(i.TouchY>=30&&i.TouchY<50&&gx>=0&&gx<_shapeGroups.Length)SelectShapeGroup(_shapeGroups[gx]);
                else if(i.TouchY>=50&&i.TouchY<90&&gx>=0&&gx<10)
                {
                    int index=(i.TouchY>=70?10:0)+gx;
                    if(index<_choices.Length)
                    {
                        bool activate=_shapeFocus==1&&_cursor==index;
                        _shapeFocus=1;_cursor=index;
                        if(activate){_list.ApplyFilter(3,_choices[_cursor],_cursor|(_shapeGroup<<16));StartTransition(true,1);}
                    }
                }
            }
        }
        else if(_choices.Length>0)
        {
            int cols=Cols[_tab];
            if((i.Trigger&PadButtons.Right)!=0)_cursor=Math.Min(_choices.Length-1,_cursor+1);
            if((i.Trigger&PadButtons.Left)!=0)_cursor=Math.Max(0,_cursor-1);
            if((i.Trigger&PadButtons.Down)!=0)_cursor=Math.Min(_choices.Length-1,_cursor+cols);
            if((i.Trigger&PadButtons.Up)!=0)_cursor=Math.Max(0,_cursor-cols);
            bool touch=false;
            if(i.TouchEdge())for(int k=0;k<_choices.Length;k++)
                if(Math.Abs(i.TouchX-GX(k))<=8&&Math.Abs(i.TouchY-GY(k))<=8){touch=NativeTouch.Dispatch(i,true,k==_cursor)==TouchDispatch.Activate;_cursor=k;break;}
            if((i.Trigger&PadButtons.A)!=0||touch)
            {_list.ApplyFilter(_tab,_choices[_cursor],_cursor%cols|(_cursor/cols)<<16);StartTransition(true,1);}
        }
        return true;
    }
    private int GX(int i)=>X[_tab]+OffsetX[_tab]+i%Cols[_tab]*StepX[_tab];
    private int GY(int i)=>Y[_tab]+OffsetY[_tab]+i/Cols[_tab]*StepY[_tab];
    private static void Block(DstxBank bank,int cell,int x,int y,IScreen screen)
    {
        foreach(var part in bank.Cells[cell])for(int dy=0;dy<8;dy++)for(int dx=0;dx<8;dx++)
        {
            int px=x+part.X+dx,py=y+part.Y+dy;
            if((uint)px>=256||(uint)py>=192)continue;
            int c=bank.Texture.Pixel(part.Tile,(part.Size&0x10)!=0?7-dx:dx,(part.Size&0x20)!=0?7-dy:dy);
            int index=bank.Texture.Is8Bpp?c:part.Palette*16+c;
            if(c!=0&&(uint)index<bank.Texture.Palette.Length)screen.Pixels[py*256+px]=bank.Texture.Palette[index];
        }
    }
    public void Draw(IScreen s)
    {
        _tabMap.DrawOver(s);
        for(int k=0;k<6;k++)if(_list.FilterActive(k))Block(_tabs,8+k,TabX[k],0,s);
        for(int k=2;k<=5;k++)if(_listMode==1&&14+k<_tabs.Cells.Count)Block(_tabs,14+k,TabX[k],0,s);
        bool modal=Mode is 2 or 3;
        IScreen output=s;
        DsScanline registers=DsScanline.Default;
        if(modal)
        {
            // FUN_0215ED18/0215EE88: WIN0/WIN1 layers 0x1F, effects off inside,
            // effects on outside. 0216F6CC/D4's mode-1 WIN1 extents are zero.
            DsWindow? pane=null,tab=null;
            if(!_closing||Mode==2)
                pane=Mode==2?DsWindow.Clamped(196+SlideOffset,24,64,_listMode==1?68:124):
                    DsWindow.Clamped(X[_tab]+2,Y[_tab]+(_tab==0?24:0),(_tab==0?240:_tab==3?224:144)-20,
                        (_tab==0?48+24*(_choices.Length/11):_tab==3?(_choices.Length>10?88:68):72)+4);
            if(Mode==3&&!_closing)tab=DsWindow.Clamped(TabX[_tab],0,0,0);
            registers=DsScanline.Default with {Window0=pane,Window1=tab,
                Inside0=new((DsLayers)0x1f,false),Inside1=new((DsLayers)0x1f,false),
                Outside=new((DsLayers)0x1f,true),Blend=DsBlendMode.Darken,
                First=(DsLayers)0x1e,Evy=DimAmount};
            output.Pixels.CopyTo(_underlay.Pixels);
            _paneSurface.Clear(0);s=_paneSurface;
        }
        if(Mode==1)VsSceneArt.Draw(_art,0x80002F,TabX[_cursor]+4,8,s);
        else if(Mode==2)
        {
            Block(_panels,_listMode==1?1:0,192+SlideOffset,16,s);
            VsSceneArt.Draw(_art,0x800032,228+SlideOffset,43+19*_cursor,s);
        }
        else if(Mode==3&&!_closing)
        {
            Block(_panels,_tab==0?2+_choices.Length/11:_tab==3&&_choices.Length>10?10:Cell[_tab],X[_tab],Y[_tab],s);
            if(_tab==3)
            {
                for(int k=0;k<_shapeGroups.Length;k++)
                {
                    int g=_shapeGroups[k],x=28+20*k;
                    VsSceneArt.Draw(_art,(g==_shapeGroup?0x800027:0x80001F)+g,x,40,s);
                    if(_shapeFocus==0&&g==_shapeGroup)VsSceneArt.Draw(_art,0x800030,x,40,s);
                }
            }
            for(int k=0;k<_choices.Length;k++)
            {
                int v=_choices[k],x=_tab==3?28+20*(k%10):GX(k),y=_tab==3?60+20*(k/10):GY(k);
                if(_tab==1)VsSceneArt.Draw(_art,0x800015+v,x,y,s);
                else if(_tab==0)
                {
                    VsSceneArt.Draw(_series,0xA01000+Math.Max(0,v-1),x,y,s);
                }
                else if(_tab==2)VsSceneArt.Draw(_art,0x800006+v,x,y,s);
                else if(_tab==3)
                {
                    int[] starts=[0,1,3,9,29,49,69,89];
                    VsSceneArt.Draw(_shape,0x810000+starts[v>>8]+(v&255),x,y,s);
                }
                else if(_tab==4)VsSceneArt.Draw(_art,0x800012+v,x,y,s);
                else if(_tab==5)VsSceneArt.Draw(_art,0x80000E+v,x,y,s);
                if(k==_cursor&&(_tab!=3||_shapeFocus==1))VsSceneArt.Draw(_art,0x800030,x,y,s);
            }
        }
        if(modal)DsDisplay.Compose(output,[new(DsLayers.Bg0,_paneSurface,0),
            new(DsLayers.Bg1,_underlay,1)],0xFF000000,_=>registers);
    }
}
