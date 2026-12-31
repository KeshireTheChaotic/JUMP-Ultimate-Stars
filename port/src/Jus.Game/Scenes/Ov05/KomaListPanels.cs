using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// KomaList's index tabs, sort panel and filter panels (KomaList.cpp, ov05), shared by DeckMake (9), DeckMakeTutorial
/// (10), JPowerKomaList (29) and KomaBook (33). Records and layout rows come through JusTablesExport:
/// <list type="bullet">
/// <item>Tabs +0x94 (FUN_02151CD8, records 0x0216F6BC; group +0x90): Left / Right go round, disabled tabs (2–5 in list mode
/// 1) are skipped; key FUN_0215201C: Down goes to the list with its row event (SE 3); +0xE4 FUN_02152094: the L button
/// +0x88 is off while a tab has the focus. +0xAA = +0xAB = 1: a touch takes the focus and presses. Handler FUN_021520C8:
/// tab 6 clears every filter, the others light up (+0x546) and open their panel (SE 4).</item>
/// <item>Sort panel +0xB0 (FUN_021522E4; ids 0x0216D52A, records 0x0216F5E4, y = 19·i + 0x1C in the panel, Up / Down go
/// round), opened by the R button (0x02151270, kind 5) on the current sort id (+0x438). Handler FUN_02152764: ids 0–4 sort
/// the list, 5 only closes; B closes (FUN_02152714, SE 1). FUN_021527C8 closes: SE 5, focus back on the list. Window 0
/// FUN_02152894: (x + 4, y + 8, 0x40, 20·count + 8).</item>
/// <item>Filter panels (group +0xCC with 4 × 11 cells +0xD0 and the close button +0x180, FUN_021529A8) by the rows 0x0216D558
/// (6 × 0x14): +0 the builder (FUN_02153EF4, FUN_02153FCC, FUN_02154050, FUN_02154318, FUN_02154504, FUN_02154588), +8 the
/// panel cell (created by FUN_021533B0, drawn at (−8, −16) from the group: FUN_021520C8), +9 / +0xA the group's x / y, +0xB /
/// +0xC the window size (+0x46D), +0xD / +0xE the grid origin, +0xF / +0x10 its steps. FUN_02153EA0 fills the rows,
/// FUN_02153B7C places the cells and the close button and focuses the remembered cell (+0x454) or, when it is not there, the
/// close button. Windows: FUN_021532C4.</item>
/// <item>Cells: links to the four neighbours, cells that are not there skipped; key FUN_02152C7C: B or Down without a cell
/// below goes to the close button; with shapes (tab 3) L / R change the size group (FUN_02154108) and Up does not leave the
/// first shape row. Handler FUN_02152EBC: the value, close, SE 0. Close button: Up goes back to the last row, B closes and
/// keeps the filter (FUN_02153070, SE 1; L / R change the size the other way round than on a cell, as in the original), A
/// clears it (FUN_02153120, SE 0). FUN_02153174 closes: SE 5, focus on the tab.</item>
/// <item>The series panel shows the focused title (FUN_02152E60 → FUN_02153AF8) in its black band.</item>
/// <item>Focus skins FUN_02150570 / FUN_021505AC (tabs 0x80002F at (4, 8), tab 0 at (8, 8)), FUN_021505E8 (sort and close
/// buttons 0x800032 at (0, −1)), FUN_02150624 (cells 0x800030, tab 4 0x800031: FUN_02152D9C); their follow function
/// FUN_02150724 plays SE 3 unless input is locked.</item>
/// <item>Shape filter motions: 0x810000 + s8 0x0216D5D0[group] + index (FUN_021533B0); group icons 0x80001F / 0x800027
/// + group (FUN_021541C0).</item>
/// </list>
/// </summary>
public sealed class KomaListPanels
{
    private readonly record struct Record(int X,int Y,int X0,int Y0,int X1,int Y1)
    {
        public static Record Read(byte[] d,int i)
        {
            int S(int o)=>BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(i*0x24+o));
            return new(S(0x10),S(0x12),S(0x14),S(0x16),S(0x18),S(0x1A));
        }
        /// <summary>The box (+0x14) around (x, y), as <see cref="Widget.Contains"/>.</summary>
        public bool Hit(int x,int y,InputState i)=>Widget.InBox(i.TouchX,i.TouchY,(x<<12,y<<12),(X0,Y0,X1,Y1));
    }
    private readonly KomaList _list;
    private readonly (DstxBank Bank,byte[] Raw) _tabs,_panels;
    private readonly TileBackground _tabMap;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _art,_series,_shape;
    private readonly AlftFont _font;
    private readonly JusGame _game;
    private readonly DsSurface _paneSurface=new();
    private readonly FocusFollow<object> _follow=new();
    private readonly byte[] _titles;
    private int _slide,_effectFrame,_exitMode;
    private bool _closing,_transition;
    public bool TransitionActive=>_transition;
    public int DimAmount=>_closing?Math.Max(0,_effectFrame*2):Math.Min(8,(4-_effectFrame)*2);
    public int SlideOffset=>_closing?(4-_slide)*16:_slide*16;
    /// <summary>FUN_02073F24(0x12 / 0x11, 0, 0x1E) with the sort panel's slide 0x802001 / 0x802002; input stays locked until
    /// its end (FUN_02153228, FUN_02153270, FUN_021527A8, FUN_02152848).</summary>
    private void StartTransition(bool closing,int target=0)
    {
        _transition=true;_closing=closing;_exitMode=target;_slide=Mode==2?4:0;_effectFrame=4;
        AlWidgetState.InputLockAll=true;
    }
    private void EndTransition()
    {
        if(_closing){Mode=_exitMode;_closing=false;}
        _transition=false;AlWidgetState.InputLockAll=false;
    }
    private readonly int[] SortIds;
    public IReadOnlyList<int> AvailableSorts=>SortIds;
    // 02151CD8 explicitly disables filter tabs 2..5 in mode 1.
    private readonly int[] EnabledTabs;
    private readonly int _listMode;
    public IReadOnlyList<int> AvailableTabs=>EnabledTabs;
    private readonly Record[] _tabRecords,_sortRecords;
    private readonly Record _cellRecord,_closeRecord;
    private readonly byte[] _rows,_shapeStarts;
    private int TabX(int k)=>_tabRecords[k].X;
    private int Row(int tab,int offset)=>_rows[tab*0x14+offset];
    private int X(int tab)=>Row(tab,9);
    private int Y(int tab)=>Row(tab,0xA);

    private int _tabFocus,_sortFocus;                // the focused child of the groups +0x90 and +0xB0
    // the open filter panel: +0x439 tab, +0x46E cells per row, the focused cell, the close button +0x180, +0x542 group
    private int _tab,_cellRow,_cellCol,_group;
    private bool _onClose;
    private readonly int[] _count=new int[4];
    private int[] _choices=[],_shapeGroups=[];
    public int ShapeGroup=>_shapeGroups.Length==0?-1:_shapeGroups[_group];
    public IReadOnlyList<int> Choices=>_choices;
    /// <summary>The close button of the open filter panel has the focus.</summary>
    public bool OnClose=>Mode==3&&_onClose;
    /// <summary>FUN_02153EA0's column count as each builder passes it (immediates).</summary>
    private static int Cols(int tab)=>tab switch{0=>0xB,1=>5,2=>4,3=>10,4=>3,_=>4};
    /// <summary>+0x46D: row +0xC, grown by the builders.</summary>
    private int PaneHeight()=>Row(_tab,0xC)+_tab switch
    {
        0=>0x18*(_choices.Length/0xB),                // FUN_02153EF4
        2=>_choices.Length>4?0x18:0,                  // FUN_02154050
        3=>_choices.Length>10?0x10:0,                 // FUN_021541C0
        _=>0,
    };
    /// <summary>The panel cell (FUN_0214D4BC on +0x188 + 4·tab).</summary>
    private int PanelCell()=>_tab switch
    {
        0=>_choices.Length/0xB+2,                     // FUN_021533B0
        2=>_choices.Length>4?8:7,                     // FUN_021533B0
        3=>_choices.Length>10?10:9,                   // FUN_021541C0
        _=>Row(_tab,8),
    };
    /// <summary>FUN_02153B7C: a cell's place.</summary>
    private int CellX(int col)=>X(_tab)+Row(_tab,0xD)+col*Row(_tab,0xF)+0xC;
    private int CellY(int row)=>Y(_tab)+Row(_tab,0xE)+row*Row(_tab,0x10)+0x10;
    private int CloseX=>X(_tab)+(Row(_tab,0xB)-0x10)/2;
    private int CloseY=>Y(_tab)+PaneHeight()-8+Row(_tab,0xE);
    private int SortX(int i)=>192+_sortRecords[SortIds[i]].X+SlideOffset;
    private static int SortY(int i)=>16+0x1C+19*i;
    /// <summary>The choice behind a cell; tab 3's are the rows under the groups.</summary>
    private int ChoiceIndex(int row,int col)=>_tab==3?(row-1)*10+col:row*Cols(_tab)+col;

    /// <summary>0 the list, 1 the tabs, 2 the sort panel, 3 a filter panel has the focus.</summary>
    public int Mode{get;private set;}
    public int Cursor=>Mode switch{1=>_tabFocus,2=>_sortFocus,3=>ChoiceIndex(_cellRow,_cellCol),_=>0};

    public KomaListPanels(JusGame game,KomaList list,ResourceManager res,AlftFont font,int mode=1)
    {
        _game=game;_list=list;_font=font;_listMode=mode;
        var t=game.Tables??throw new InvalidDataException("KomaList panels need the JUS tables (re-run jus extract)");
        byte[] Table(uint a,int n)=>t.ReadOv05(a,n)??throw new InvalidDataException($"ov05 0x{a:X8} not exported (re-run jus extract)");
        var tabs=Table(0x0216F6BC,7*0x24);var sorts=Table(0x0216F5E4,6*0x24);var cells=Table(0x0216F528,2*0x24);
        _tabRecords=[..Enumerable.Range(0,7).Select(i=>Record.Read(tabs,i))];
        _sortRecords=[..Enumerable.Range(0,6).Select(i=>Record.Read(sorts,i))];
        _cellRecord=Record.Read(cells,0);_closeRecord=Record.Read(cells,1);
        _rows=Table(0x0216D558,6*0x14);
        _shapeStarts=Table(0x0216D5D0,8);
        var ids=Table(0x0216D52A,21);
        SortIds=[..ids.Skip(mode*7+1).Take(ids[mode*7]).Select(b=>(int)b)];
        EnabledTabs=mode==1?[0,1,6]:[0,1,2,3,4,5,6];
        _shape=VsSceneArt.Bank(res,0x810000);
        _tabs=Load("deckmake/list01.dtx");
        _panels=Load("deckmake/list02.dtx");
        (DstxBank,byte[]) Load(string path){var raw=res.Read(path);return (new(raw),raw);}
        _tabMap=new(_tabs.Bank.Texture,AltmMap.Load(res,"deckmake/list01.atm"));
        _art=list.Art??VsSceneArt.Bank(res,0x800000);_series=VsSceneArt.Bank(res,0xA01000);
        _titles=game.Platform.Assets.Read("bin/title.bin");
        list.PanelRequested+=kind=>{if(kind==5)OpenSort();else FocusTabs();};
        list.FocusTaken+=()=>{if(Mode==1)Mode=0;};
    }

    private void Sound(int n)=>_game.Platform.Sound.PlayEffect(0x78,n);

    // ---- the tabs ----

    private void FocusTabs(){Mode=1;_list.TabFocused();_follow.Request(_tabRecords);}
    private void TabKeys(InputState i,uint trg,uint rep)
    {
        if((trg&(uint)PadButtons.A)!=0)PressTab();
        else if((rep&(uint)(PadButtons.Right|PadButtons.Left))!=0)
        {
            int step=(rep&(uint)PadButtons.Right)!=0?1:-1,n=EnabledTabs.Length;
            _tabFocus=EnabledTabs[(Array.IndexOf(EnabledTabs,_tabFocus)+step+n)%n];
            FocusTabs();
        }
        else if((rep&(uint)PadButtons.Down)!=0){ToList();Sound(3);}       // FUN_0215201C
    }
    /// <summary>A touch on a tab from the list or the tabs. False when there is none.</summary>
    private bool TouchTab(InputState i)
    {
        if(_list.InputBlocked||!i.TouchEdge())return false;
        foreach(int k in EnabledTabs)
            if(_tabRecords[k].Hit(TabX(k),_tabRecords[k].Y,i)){_tabFocus=k;FocusTabs();PressTab();return true;}
        return false;
    }
    private void ToList(){Mode=0;_list.FocusList();_list.RowEvent();}
    private bool _tabPressed;
    private void PressTab()
    {
        _tabPressed=true;
        if(_tabFocus==6){_list.ResetFilters();Sound(0);return;}
        AlWidgetState.InputLockAll=true;
        _tab=_tabFocus;
        int at=_list.FilterPosition(_tab);
        if(_tab==3)
        {
            _shapeGroups=[.._list.FilterChoices(3).Select(v=>v>>8).Distinct()];
            _group=Math.Clamp(at>>16,0,Math.Max(0,_shapeGroups.Length-1));
            at&=0xFFFF;
            at=(at/10+1)<<16|at%10;
        }
        FillCells();
        Mode=3;
        FocusCell(at>>16,at&0xFFFF);
        StartTransition(false);
        Sound(4);
    }

    // ---- the filter panels ----

    /// <summary>The builders: the choices and the cells per row (+0x46E).</summary>
    private void FillCells()
    {
        _choices=_list.FilterChoices(_tab);
        Array.Clear(_count);
        if(_tab==3)                                                       // FUN_021541C0
        {
            _choices=[.._choices.Where(v=>v>>8==ShapeGroup)];
            _count[0]=_shapeGroups.Length;
            _count[1]=Math.Min(10,_choices.Length);
            _count[2]=Math.Max(0,_choices.Length-10);
            return;
        }
        for(int r=0,left=_choices.Length,cols=Cols(_tab);r<4&&left>0;r++){_count[r]=Math.Min(cols,left);left-=_count[r];}
    }
    private bool HasCell(int row,int col)=>row is >=0 and <4&&col>=0&&col<_count[row];
    private void FocusCell(int row,int col)
    {
        if(!HasCell(row,col)){FocusClose();return;}
        if(!_onClose&&(_cellRow,_cellCol)==(row,col)&&!_transition&&Mode==3)return;
        _onClose=false;(_cellRow,_cellCol)=(row,col);_follow.Request(_rows);
    }
    private void FocusClose(){if(_onClose&&Mode==3&&!_transition)return;_onClose=true;_follow.Request(_rows);}
    /// <summary>FUN_02154108: by <paramref name="delta"/>, or to a group (a touch on its icon).</summary>
    private void SwitchGroup(int delta,int? to=null)
    {
        int next=to??_group+delta;
        _group=Math.Clamp(next,0,_shapeGroups.Length-1);
        if(next==_group)Sound(3);
        FillCells();
        FocusCell(1,0);
    }
    private void FilterKeys(uint trg,uint rep)
    {
        bool Has(PadButtons b)=>(rep&(uint)b)!=0;
        if((trg&(uint)PadButtons.A)!=0){if(_onClose)PressClose();else PressCell();return;}
        if(_onClose)                                                      // FUN_02153070
        {
            if(Has(PadButtons.B)){Close();Sound(1);}
            else if(_tab==3&&Has(PadButtons.L))SwitchGroup(1);
            else if(_tab==3&&Has(PadButtons.R))SwitchGroup(-1);
            else if(Has(PadButtons.Up))                                   // the link FUN_02153B7C sets
            {
                int row=Array.FindLastIndex(_count,n=>n!=0);
                if(row>=0)FocusCell(row,Math.Min(_count[row]-1,(_count.Max()-1)/2));
            }
            return;
        }
        // FUN_02152C7C
        if(Has(PadButtons.B))FocusClose();
        else if(_tab==3&&Has(PadButtons.L))SwitchGroup(-1);
        else if(_tab==3&&Has(PadButtons.R))SwitchGroup(1);
        else if(Has(PadButtons.Down))
        {
            int row=_cellRow+1;
            while(row<4&&!HasCell(row,_cellCol))row++;
            FocusCell(row,_cellCol);
        }
        else if(Has(PadButtons.Up))
        {
            int row=_cellRow-1;
            if(HasCell(row,_cellCol)&&!(_tab==3&&_cellRow==1))FocusCell(row,_cellCol);
        }
        else if(Has(PadButtons.Right)){if(HasCell(_cellRow,_cellCol+1))FocusCell(_cellRow,_cellCol+1);}
        else if(Has(PadButtons.Left)){if(HasCell(_cellRow,_cellCol-1))FocusCell(_cellRow,_cellCol-1);}
    }
    private void FilterTouch(InputState i)
    {
        if(!i.TouchEdge())return;
        if(_closeRecord.Hit(CloseX,CloseY,i)){if(_onClose)PressClose();else FocusClose();return;}
        int half=_tab==4?0x10:8;                                          // FUN_02153B7C's boxes
        for(int r=0;r<4;r++)for(int c=0;c<_count[r];c++)
        {
            if(!Widget.InBox(i.TouchX,i.TouchY,(CellX(c)<<12,CellY(r)<<12),(-half,-8,half,8)))continue;
            if(_tab==3&&r==0)SwitchGroup(0,c);                            // +0xAA = 1, +0xAB = 0 (FUN_02154318)
            else if(!_onClose&&(_cellRow,_cellCol)==(r,c))PressCell();
            else FocusCell(r,c);
            return;
        }
    }
    private void PressCell()                                              // FUN_02152EBC
    {
        int index=ChoiceIndex(_cellRow,_cellCol);
        AlWidgetState.InputLockAll=true;
        _list.ApplyFilter(_tab,_choices[index],_tab==3?_group<<16|index:_cellRow<<16|_cellCol);
        Close();Sound(0);
    }
    private void PressClose()                                             // FUN_02153120
    {
        AlWidgetState.InputLockAll=true;
        Close();
        _list.ApplyFilter(_tab,-1,0);
        Sound(0);
    }
    private void Close(){StartTransition(true,1);Sound(5);}               // FUN_02153174

    // ---- the sort panel ----

    private void OpenSort()                                               // 0x02151270, kind 5
    {
        Mode=2;_sortFocus=Math.Max(0,Array.IndexOf(SortIds,_list.Sort));
        _follow.Request(_sortRecords);
        StartTransition(false);Sound(4);
    }
    private void SortKeys(InputState i,uint trg,uint rep)
    {
        if((trg&(uint)PadButtons.A)!=0){PressSort();return;}
        if((rep&(uint)PadButtons.B)!=0){CloseSort();Sound(1);return;}     // FUN_02152714
        int step=(rep&(uint)PadButtons.Down)!=0?1:(rep&(uint)PadButtons.Up)!=0?-1:0;
        if(step!=0){_sortFocus=(_sortFocus+step+SortIds.Length)%SortIds.Length;_follow.Request(_sortRecords);return;}
        if(!i.TouchEdge())return;
        for(int k=0;k<SortIds.Length;k++)
            if(_sortRecords[SortIds[k]].Hit(SortX(k),SortY(k),i))
            {
                if(k==_sortFocus)PressSort();else{_sortFocus=k;_follow.Request(_sortRecords);}
                return;
            }
    }
    private void PressSort()                                              // FUN_02152764
    {
        AlWidgetState.InputLockAll=true;
        if(SortIds[_sortFocus]!=5)_list.ApplySort(SortIds[_sortFocus]);
        CloseSort();Sound(0);
    }
    /// <summary>FUN_021527C8: the list has the focus at once, but it stays locked until the panel is gone.</summary>
    private void CloseSort(){_list.FocusList();_list.RowEvent();StartTransition(true);Sound(5);}

    /// <summary>One frame. False when the list has the focus and must be updated by the caller.</summary>
    public bool Update(InputState i)
    {
        _tabPressed=false;
        bool touched=Mode is 0 or 1&&TouchTab(i);                         // one message per touch
        if(Mode==0&&!touched)return false;
        // the bottom buttons' group stays on with the tabs, off while a panel is open (+0x64's +0xA8)
        var (trg,rep)=_list.UpdateUnfocused(i,Mode==1&&!_transition);
        if(_transition)
        {
            if(_slide>0)_slide--;
            if(_effectFrame>0)_effectFrame--;else EndTransition();
        }
        else if(!_list.InputBlocked)
        {
            if(Mode==1){if(!touched)TabKeys(i,trg,rep);}
            else if(Mode==2)SortKeys(i,trg,rep);
            else if(Mode==3){FilterKeys(trg,rep);if(!_transition)FilterTouch(i);}
        }
        // FUN_02150724; the press of a tab holds the input lock until its handler FUN_021520DC, so it silences the cursor
        _follow.Update((_,_)=>{if(!_list.InputBlocked&&!_tabPressed)Sound(3);});
        return true;
    }

    /// <summary>A cell of list01 / list02 (types 5 and 6: a map per cell, palettes from the first used one on).</summary>
    private static void Block((DstxBank Bank,byte[] Raw) art,int cell,int x,int y,IScreen screen)=>
        DstxBgBlock.Draw(screen,art.Bank,cell,DstxBgBlock.ReadEntry(art.Raw,cell),x,y,art.Bank.Texture.Palette);
    /// <summary>FUN_0207452C(TitleData, series − 1).</summary>
    private byte[] Title(int series)
    {
        int at=(series-1)*4;
        at+=BinaryPrimitives.ReadInt32LittleEndian(_titles.AsSpan(at));
        return _titles[at..Array.IndexOf(_titles,(byte)0,at)];
    }
    public void Draw(IScreen s)
    {
        bool open=Mode==3&&!_closing;
        _tabMap.DrawOver(s);
        // the heads are states of the tab widgets, on the map's own layer: the focus frame is in front of them
        for(int k=0;k<6;k++)if(_list.FilterActive(k)||open&&k==_tab)Block(_tabs,8+k,TabX(k),0,s);   // FUN_0215224C, +0x546
        for(int k=2;k<=5;k++)if(_listMode==1&&14+k<_tabs.Bank.Blocks.Count)Block(_tabs,14+k,TabX(k),0,s);
        _list.DrawFocus(s);
        _list.DrawButtons(s);
        bool modal=Mode is 2 or 3;
        DsWindow? pane=null,tab=null;
        IScreen output=s;
        if(modal)
        {
            // FUN_0215ED18/0215EE88: WIN0/WIN1 layers 0x1F, effects off inside, effects on outside
            if(Mode==2)pane=DsWindow.Clamped(196+SlideOffset,24,0x40,20*SortIds.Length+8);            // FUN_02152894
            else if(open)                                                                            // FUN_021532C4
            {
                pane=DsWindow.Clamped(X(_tab)+2,Y(_tab)+Row(_tab,0xE),Row(_tab,0xB)-0x14,PaneHeight()+4);
                tab=DsWindow.Clamped(TabX(_tab),_tabRecords[_tab].Y,_tabRecords[_tab].X1,_tabRecords[_tab].Y1);
            }
            DsDisplay.DimGroup(output,DimAmount,pane,tab);                                        // everything but the 3D layer
            _paneSurface.Clear(0);s=_paneSurface;
        }
        if(Mode==1&&_list.TabMark is {} mark){(mark.X,mark.Y)=(TabX(_tabFocus)+(_tabFocus==0?8:4),8);mark.Draw(s);}
        else if(Mode==2)
        {
            Block(_panels,_listMode==1?1:0,192+SlideOffset,16,s);
            VsSceneArt.Draw(_art,0x800032,SortX(_sortFocus),SortY(_sortFocus)-1,s);
        }
        else if(open)
        {
            Block(_panels,PanelCell(),X(_tab)-8,Y(_tab)-16,s);
            if(_tab==3)
            {
                for(int k=0;k<_shapeGroups.Length;k++)
                    VsSceneArt.Draw(_art,(k==_group?0x800027:0x80001F)+_shapeGroups[k],CellX(k),CellY(0),s);   // FUN_021541C0
                if(_shapeGroups.Length>2)                                 // FUN_021533B0: the L and R marks
                {
                    VsSceneArt.Draw(_art,0x800035,CellX(0)-4,CellY(0)-11,s);
                    VsSceneArt.Draw(_art,0x800036,CellX(_shapeGroups.Length-1)+4,CellY(0)-11,s);
                }
            }
            else if(_tab==0&&!_onClose)
            {
                var name=new TextCanvas(_font,0xD8,0x10,tiles:true){PaletteIndex=0,Background=TileBackground.Black};   // FUN_0215E7BC(…, 0xD8, 0)
                name.Print(Title(_choices[ChoiceIndex(_cellRow,_cellCol)]));
                name.Draw(s,X(_tab),Y(_tab)+8);                           // FUN_021533B0: (8, 0x18) in the panel
            }
            for(int k=0;k<_choices.Length;k++)
            {
                int v=_choices[k],cols=Cols(_tab),x=CellX(k%cols),y=CellY(k/cols+(_tab==3?1:0));
                var (art,motion)=_tab switch
                {
                    0=>(_series,0xA01000+v-1),
                    1=>(_art,0x800015+v),
                    2=>(_art,0x80001F+v),
                    3=>(_shape,0x810000+(sbyte)_shapeStarts[v>>8]+(v&255)),
                    4=>(_art,0x800012+v),
                    _=>(_art,0x80000E+v),
                };
                VsSceneArt.Draw(art,motion,x,y,s);
            }
            if(_onClose)VsSceneArt.Draw(_art,0x800032,CloseX,CloseY-1,s);
            else VsSceneArt.Draw(_art,_tab==4?0x800031:0x800030,CellX(_cellCol),CellY(_cellRow),s);
        }
        if(modal)Gfx.Merge(output,_paneSurface);
    }
}
