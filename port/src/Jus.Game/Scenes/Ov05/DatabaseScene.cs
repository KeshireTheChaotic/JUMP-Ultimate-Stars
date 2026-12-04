using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov05;

/// <summary>Original database list records (PieceData, BgmData, DemoData).
/// Entry string offsets are relative to each individual offset field.</summary>
public sealed class DatabaseRecords
{
    public enum Category { Manga, Bgm, Demo }
    private readonly SaveWork _save;
    private readonly byte[][] _data;
    private static readonly int[] Stride=[0x60,0x18,0x14],OwnedOffset=[0xA58,0xA40,0xA24],NewOffset=[0xA60,0xA4C,0xA2C];
    public DatabaseRecords(JusGame game)
    {
        _save=game.Globals.Save;
        _data=new[]{"piece","bgm","demo"}.Select(n=>Dscp.Unpack(game.Platform.Assets.Read($"bin/{n}.bin"))).ToArray();
    }
    public int Count(Category c)=>BinaryPrimitives.ReadInt32LittleEndian(_data[(int)c]);
    private int Offset(Category c,int id)
    {
        if((uint)id>=Count(c))throw new ArgumentOutOfRangeException(nameof(id));
        return 4+id*Stride[(int)c];
    }
    private byte[] String(Category c,int p)
    {
        var b=_data[(int)c];int o=p+BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(p));
        if((uint)o>=b.Length)throw new InvalidDataException("Database string offset");
        return VsSceneArt.CString(b,o);
    }
    public byte[] Name(Category c,int id)=>String(c,Offset(c,id));
    public int PlaybackId(Category c,int id)
    {
        int o=Offset(c,id);
        return c switch{Category.Bgm=>BinaryPrimitives.ReadUInt16LittleEndian(_data[1].AsSpan(o+16)),Category.Demo=>(sbyte)_data[2][o+16],_=>id};
    }
    public int StoryLineCount(int id)=>Math.Clamp((int)BinaryPrimitives.ReadInt16LittleEndian(_data[0].AsSpan(Offset(Category.Manga,id)+0x5C)),0,18);
    public byte[] StoryLine(int id,int line)
    {
        if((uint)line>=22)throw new ArgumentOutOfRangeException(nameof(line));
        return String(Category.Manga,Offset(Category.Manga,id)+4+4*line);
    }
    public bool Owned(Category c,int id)=>(uint)id<Count(c)&&(_save.Image.Data[OwnedOffset[(int)c]+id/8]&(1<<(id%8)))!=0;
    public bool IsNew(Category c,int id)=>(uint)id<Count(c)&&(_save.Image.Data[NewOffset[(int)c]+id/8]&(1<<(id%8)))!=0;
    public int[] Unlocked(Category c)=>Enumerable.Range(0,Count(c)).Where(i=>Owned(c,i)).ToArray();
    public void MarkRead(Category c,int id)
    {
        if(!Owned(c,id)||!IsNew(c,id))return;
        int o=NewOffset[(int)c];_save.Image.Data[o+id/8]&=(byte)~(1<<(id%8));
        _save.Dirty.Add((o+(id/32)*4,4));_save.AutoSaveRequested=true;
    }
}

/// <summary>Scene 32 Database_Add 02166CF0, menu 0216774C, lists 021685F4,
/// manga data 0216A280, external routes through Scene32 exit wrapper.</summary>
public sealed class DatabaseScene : ISceneTask
{
    public enum Page { Menu, Personal, Manga, Bgm, Demo, Story, Location }
    private readonly JusGame _game;
    private readonly AlftFont _font;
    private readonly ResourceManager _resources;
    private readonly TileBackground _menu,_infoBg,_listBg,_personal,_playing,_story,_storyTop,_home,_homeList;
    private TileBackground? _comic;
    private readonly TileBackground[] _categoryBg;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _menuBank,_buttons,_personalBank,_homeBank,_storyBank,_seriesBank,_scrollBank;
    private readonly (DstxBank Bank,AlmtMotionSet Motions)[] _listBanks;
    private CommonInfo _info;
    private readonly SpriteActor _title;
    private int[] _entries=[];
    private int _phase,_exitCode,_scroll,_storyPage,_menuCursor,_frame;
    private int _storyId=-1,_playingId=-1,_personalFocus,_locationFocus,_locationScroll,_locationGroup,_lastMid=4,_lastBottom=7;
    private int[] _locations=[];
    private readonly byte[] _locationData,_popularNames;
    private readonly JPowerTreeData _power;
    private static readonly int[] PersonalX=[72,72,128,128,8,69,110,8,52,142,190],PersonalY=[48,64,88,104,140,140,140,164,164,164,164];
    private static readonly int[,] StatLayout={{2,19,145,3,1},{2,36,145,3,1},{2,53,145,3,1},{3,83,145,3,0},{5,130,139,13,0},{5,171,139,13,0},{5,213,139,13,0},{5,130,146,13,0},{5,171,146,13,0},{5,213,146,13,0},{3,25,169,3,0},{4,58,169,3,0},{4,96,169,3,0},{3,164,169,3,0},{4,206,169,3,0}};
    public int PersonalFocus=>_personalFocus;
    public int LocationFocus=>_locations.Length==0?-1:_locations[_locationFocus];
    public int LocationGroup=>_locationGroup;
    public IReadOnlyList<int> LocationEntries=>_locations;
    private static readonly int[] LocationGroupX=[21,38,54,70,86,102,118,134,150,166,197,231];
    private void SetLocationGroup(int group)
    {
        _locationGroup=(group+12)%12;_locationFocus=_locationScroll=0;
        var raw=_game.Globals.Save.Image.Data;
        _locations=Enumerable.Range(0,LocationCount).Where(id=>
        {
            int o=4+id*8;
            int ordinal=BinaryPrimitives.ReadInt16LittleEndian(_locationData.AsSpan(o+4));
            int series=BinaryPrimitives.ReadInt16LittleEndian(_locationData.AsSpan(o+6));
            bool available=series is 0 or 42||(series>0&&series<64&&(raw[0x8E4+series/8]&(1<<(series%8)))!=0);
            return available&&(_locationGroup<10?ordinal/10==_locationGroup:_locationGroup==10?series==0:series!=0);
        }).ToArray();
    }
    public const int VisibleRows=7,ListY=48,LocationY=56,RowHeight=16;
    public int LocationCount=>BitConverter.ToInt32(_locationData,0);
    public byte[] LocationName(int id)=>RelativeString(_locationData,4+Math.Clamp(id,0,LocationCount-1)*8);
    private static byte[] RelativeString(byte[] b,int p)
    {if(p<0||p+4>b.Length)return [];int o=p+BitConverter.ToInt32(b,p);return o>=0&&o<b.Length?VsSceneArt.CString(b,o):[];}

    private static readonly int[] MenuX=[68,188,68,188,68],MenuY=[72,72,108,108,144];
    private static readonly int[,] Neighbors={{4,2,1,1},{3,3,0,0},{0,4,3,3},{1,1,2,2},{2,0,4,4}};
    public DatabaseRecords Records {get;}
    private Page _page;
    private int _pageFrame=8;
    private readonly DsSurface _pageSurface=new(),_topSurface=new();
    private Page? _nextPage;
    private Action? _preparePage;
    private int _swapFrame;
    private bool _bothScreens;
    private int _playingSlide=256;
    private bool _playingClosing;
    private int _playingDim;
    public bool PageSwapActive=>_nextPage.HasValue;
    public bool PlayingTransitionActive=>_playingId>=0&&(_playingSlide!=0||_playingClosing);
    public int PageFade=>_nextPage.HasValue?(_swapFrame<=4?_swapFrame*4:_swapFrame<=7?16:Math.Max(0,(11-_swapFrame)*4)):0;
    private void ChangePage(Page next,Action? prepare=null)
    {
        if(next==_page){prepare?.Invoke();return;}
        _nextPage=next;_preparePage=prepare;_swapFrame=1;
        // 0217154C rows 4,5 also destroy/create CommonInfo on the other LCD.
        _bothScreens=next==Page.Story||_page==Page.Story;
        AlWidgetState.InputLockAll=true;
    }
    private void AdvancePageSwap()
    {
        if(++_swapFrame==7)
        {
            bool wasStory=CurrentPage==Page.Story;
            CurrentPage=_nextPage!.Value;
            if(wasStory)_info=new(_game,0x18,0,-1,engine:1);
            _preparePage?.Invoke();_preparePage=null;
        }
        if(_swapFrame>=12){_nextPage=null;AlWidgetState.InputLockAll=PageTransitionActive;}
    }
    public Page CurrentPage
    {
        get=>_page;
        private set
        {
            if(_page==value)return;
            _page=value;
            _pageFrame=0;
        }
    }
    // Native position motion 0x810001 (personal) / 0x820001 (list/location).
    public int PageOffset=>CurrentPage==Page.Personal?(8-_pageFrame)*24:CurrentPage==Page.Menu?0:-(8-_pageFrame)*24;
    public int PageOffsetX=>CurrentPage==Page.Menu?-(8-_pageFrame)*24:0;
    public bool PageTransitionActive=>_pageFrame<8;
    public int Cursor{get;private set;}
    public IReadOnlyList<int> Entries=>_entries;
    public bool Ready=>_phase==1&&!PageSwapActive&&!PageTransitionActive&&!PlayingTransitionActive;
    public bool Finished{get;private set;}
    public int PlayingId=>_playingId;
    public DatabaseScene(JusGame game,int arg)
    {
        _game=game;var a=game.Platform.Assets;Records=new(game);_power=new(game);
        _font=AlftFont.Load(a,"font/jskfont.aft");
        _locationData=Dscp.Unpack(a.Read("bin/location.bin"));_popularNames=Dscp.Unpack(a.Read("bin/pname.bin"));
        _resources=new(a);_resources.Mount("database/database.aar");_resources.Mount("database/top_obj.aar");_resources.Mount("Common/button.aar");
        _menu=VsSceneArt.Background(_resources,"database/top_bg");
        _infoBg=VsSceneArt.Background(_resources,"info/bg");
        _listBg=VsSceneArt.Background(_resources,"database/list");
        _personal=VsSceneArt.Background(_resources,"database/personal_bg");
        _playing=VsSceneArt.Background(_resources,"database/playing");
        _story=VsSceneArt.Background(_resources,"database/story_bg1");
        _storyTop=VsSceneArt.Background(_resources,"database/story_bg0");
        _home=VsSceneArt.Background(_resources,"database/home_bg");
        _homeList=new(DsigImage.Load(_resources,"database/home_bg.dig"),AltmMap.Load(_resources,"database/home_list.atm"));
        (DstxBank,AlmtMotionSet) Bank(string archive,int id)
        {var r=new ResourceManager(a);r.Mount("database/database.aar");r.Mount(archive);return VsSceneArt.Bank(r,id);}
        _personalBank=Bank("database/personal_obj.aar",0x800000);
        _homeBank=Bank("database/home_obj.aar",0x810000);
        _storyBank=Bank("database/story_obj1.aar",0x810000);
        _scrollBank=Bank("database/scroll_obj.aar",0x800000);
        _resources.Mount("Common/title_icon_2d.aar");
        _seriesBank=VsSceneArt.Bank(_resources,0xA01000);
        _menuBank=VsSceneArt.Bank(_resources,0x800000);_buttons=VsSceneArt.Bank(_resources,0x510000);
        _title=new(_menuBank.Bank,_menuBank.Motions,0x800000){X=128,Y=0};
        _categoryBg=Enumerable.Range(0,3).Select(i=>VsSceneArt.Background(_resources,$"database/list_bg{i}")).ToArray();
        _listBanks=Enumerable.Range(0,3).Select(i=>{var r=new ResourceManager(a);r.Mount("database/database.aar");r.Mount($"database/list_obj{i}.aar");return VsSceneArt.Bank(r,0x810000);}).ToArray();
        _info=new(game,0x18,0,-1,engine:1);
        if(arg==0)game.Globals.Save.Image.Data.AsSpan(0xAB8,PlayerRecordWork.Size).CopyTo(game.Globals.PlayerRecords.Of(0));
        switch(arg&0xFFFF)
        {
            case 1:_menuCursor=1;ShowMenu();break;
            case 2:_menuCursor=4;OpenList(DatabaseRecords.Category.Demo,(int)((uint)arg>>16));break;
            case 3:_menuCursor=0;_personalFocus=3;CurrentPage=Page.Personal;_info.SetIcon(0x19);_info.Show(0x45);break;
            default:ShowMenu();break;
        }
        if(_nextPage is {} initial){CurrentPage=initial;_nextPage=null;_preparePage?.Invoke();_preparePage=null;}
        game.PlayMusic(6,0);game.Fade.Start(FadeKind.FromBlack,1);
    }
    public bool Enabled(int menu)=>menu switch{2=>(_game.Globals.Save.ProgressFlags&0x400)!=0,3=>(_game.Globals.Save.ProgressFlags&0x100)!=0,4=>(_game.Globals.Save.ProgressFlags&0x800)!=0,_=>true};
    private void ShowMenu()
    {
        ChangePage(Page.Menu,()=>{Cursor=_menuCursor;_info.SetIcon(0x18);_info.Show(Enabled(Cursor)?0x45+Cursor:0x4A);});
    }
    private DatabaseRecords.Category Category=>(DatabaseRecords.Category)((int)CurrentPage-(int)Page.Manga);
    private void OpenList(DatabaseRecords.Category c,int playback=-1)
    {
        ChangePage((Page)((int)Page.Manga+(int)c),()=>{
            _entries=Records.Unlocked(c);Cursor=Math.Max(0,Array.FindIndex(_entries,i=>Records.PlaybackId(c,i)==playback));
            _scroll=Math.Max(0,Cursor-(VisibleRows-2));_info.SetIcon(0x1B+(int)c);_info.Show(0x45+(int)c+2);
        });
    }
    private void Exit(int code)
    {
        // 02166F6C / 0207260C and 0207265C: only introduction and location.
        var save=_game.Globals.Save;var record=_game.Globals.PlayerRecords.Of(0);
        var destination=save.Image.Data.AsSpan(0xAB8,PlayerRecordWork.Size);
        if(!record.Slice(0x14,0x20).SequenceEqual(destination.Slice(0x14,0x20)))
        {
            record.Slice(0x14,0x20).CopyTo(destination.Slice(0x14,0x20));save.Dirty.Add((0xACC,0x20));save.AutoSaveRequested=true;
        }
        if(record[0x35]!=destination[0x35]){destination[0x35]=record[0x35];save.Dirty.Add((0xAED,1));save.AutoSaveRequested=true;}
        _exitCode=code;_game.Fade.Start(FadeKind.ToBlack,1);_phase=2;
    }
    private void SelectMenu()
    {
        if(!Enabled(Cursor)){_game.Platform.Sound.PlayEffect(0x78,2);return;}
        _menuCursor=Cursor;
        switch(Cursor)
        {
            case 0:ChangePage(Page.Personal,()=>{_personalFocus=0;_info.SetIcon(0x19);_info.Show(0x45);});break;
            case 1:Exit(1);break;
            case 2:case 3:case 4:OpenList((DatabaseRecords.Category)(Cursor-2));break;
        }
    }
    private void SelectEntry()
    {
        if(_entries.Length==0)return;
        var c=Category;int id=_entries[Cursor];Records.MarkRead(c,id);
        if(c==DatabaseRecords.Category.Demo)Exit((Records.PlaybackId(c,id)<<16)|2);
        else if(c==DatabaseRecords.Category.Bgm)
        {
            _playingId=id;_playingSlide=256;_playingClosing=false;_playingDim=0;_game.PlayMusic(Records.PlaybackId(c,id),0);
        }
        else
        {
            _storyId=id;_storyPage=0;ChangePage(Page.Story);_info.Show(0x47);
            string? series=Scenes.Ov00.CommonInfo.SeriesCode(id+1);
            _comic=null;
            if(!string.IsNullOrEmpty(series))
            {
                var r=new ResourceManager(_game.Platform.Assets);r.Mount("database/comic/comic.aar");
                _comic=VsSceneArt.Background(r,"database/comic/"+series);
            }
        }
    }
    private void Back()
    {
        if(_playingId>=0){_playingClosing=true;_game.PlayMusic(6,0);return;}
        if(CurrentPage==Page.Menu)
        {
            Exit(0);
        }
        else if(CurrentPage==Page.Story){ChangePage(Page.Manga,()=>{_info.SetIcon(0x1B);_info.Show(0x47);});}
        else if(CurrentPage==Page.Location){ChangePage(Page.Personal,()=>{_personalFocus=2;_info.SetIcon(0x19);_info.Show(0x45);});}
        else ShowMenu();
    }
    public void Update()
    {
        if(Finished)return;
        var p=_game.Platform;var i=p.Input;++_frame;
        bool swapping=PageSwapActive;
        if(swapping)AdvancePageSwap();
        bool transition=PageTransitionActive;
        if(transition&&(!swapping||_swapFrame>7))_pageFrame++;
        if(!PageTransitionActive&&!PageSwapActive)AlWidgetState.InputLockAll=false;
        bool playingMoving=PlayingTransitionActive;
        if(_playingId>=0)
        {
            if(_playingClosing){_playingDim=Math.Max(0,_playingDim-2);_playingSlide-=42;if(_playingSlide< -256){_playingId=-1;_playingClosing=false;_playingSlide=256;}}
            else if(_playingSlide>0){_playingDim=Math.Min(8,_playingDim+2);_playingSlide=Math.Max(0,_playingSlide-42);}
        }
        if(_phase==0){if(_game.Fade.Step())_phase=1;}
        else if(_phase==2)
        {
            if(_game.Fade.Step()){p.Sound.FadeOutMusic(0);_game.Globals.Director.ExitCode=_exitCode;Finished=true;return;}
        }
        else if(transition||swapping||playingMoving){ /* Original entrance callback unlocks the widgets after frame 8. */ }
        else if((i.Trigger&PadButtons.B)!=0||(i.TouchEdge()&&i.TouchX>=224&&i.TouchY>=168))Back();
        else if(CurrentPage==Page.Menu)
        {
            int direction=(i.Trigger&PadButtons.Up)!=0?0:(i.Trigger&PadButtons.Down)!=0?1:(i.Trigger&PadButtons.Right)!=0?2:(i.Trigger&PadButtons.Left)!=0?3:-1;
            if(direction>=0){Cursor=Neighbors[Cursor,direction];_info.Show(Enabled(Cursor)?0x45+Cursor:0x4A);}
            if((i.Trigger&PadButtons.A)!=0)SelectMenu();
            else if(i.TouchEdge())
            {
                for(int k=0;k<5;k++)if(Math.Abs(i.TouchX-MenuX[k])<55&&Math.Abs(i.TouchY-MenuY[k])<16){bool activate=Cursor==k;Cursor=k;_info.Show(Enabled(k)?0x45+k:0x4A);if(activate)SelectMenu();break;}
            }
        }
        else if(CurrentPage==Page.Personal)
        {
            int f=_personalFocus;
            if(f is >=4 and <=6)_lastMid=f;
            if(f>=7)_lastBottom=f;
            if((i.Trigger&PadButtons.Up)!=0)_personalFocus=f switch{0=>_lastBottom,>=4 and <=6=>3,7=>4,8=>5,>=9=>6,_=>f-1};
            if((i.Trigger&PadButtons.Down)!=0)_personalFocus=f switch{3=>_lastMid,>=7=>0,>=4=>f+3,_=>f+1};
            if((i.Trigger&PadButtons.Right)!=0&&f is 4 or 5 or 7 or 8 or 9)_personalFocus=f+1;
            if((i.Trigger&PadButtons.Left)!=0&&f is 5 or 6 or 8 or 9 or 10)_personalFocus=f-1;
            bool activateTouch=false;
            if(i.TouchEdge())
            {
                int hit=-1;
                for(int k=0;k<11;k++)if(Math.Abs(i.TouchX-PersonalX[k])<16&&Math.Abs(i.TouchY-PersonalY[k])<8){hit=k;break;}
                if(hit>=0){activateTouch=hit==_personalFocus;_personalFocus=hit;}
            }
            if((i.Trigger&PadButtons.A)!=0||activateTouch)
            {
                if(_personalFocus==2)
                {
                    SetLocationGroup(0);
                    ChangePage(Page.Location,()=>_info.SetIcon(0x1A));
                }
                else if(_personalFocus==3)Exit(3);
            }
        }
        else if(CurrentPage==Page.Location)
        {
            if((i.Trigger&(PadButtons.Left|PadButtons.L))!=0)SetLocationGroup(_locationGroup-1);
            if((i.Trigger&(PadButtons.Right|PadButtons.R))!=0)SetLocationGroup(_locationGroup+1);
            if(i.TouchEdge()&&i.TouchY>=16&&i.TouchY<48)SetLocationGroup(Enumerable.Range(0,12).MinBy(k=>Math.Abs(LocationGroupX[k]-i.TouchX)));
            if(_locations.Length>0&&(i.Trigger&PadButtons.Up)!=0)_locationFocus=(_locationFocus+_locations.Length-1)%_locations.Length;
            if(_locations.Length>0&&(i.Trigger&PadButtons.Down)!=0)_locationFocus=(_locationFocus+1)%_locations.Length;
            _locationScroll=ScrollFor(_locationScroll,_locationFocus,_locations.Length);
            bool touch=false;
            if(i.TouchEdge()&&i.TouchX>=16&&i.TouchX<222&&i.TouchY>=LocationY&&i.TouchY<LocationY+VisibleRows*RowHeight)
            {int n=_locationScroll+(i.TouchY-LocationY)/RowHeight;if(n<_locations.Length){touch=n==_locationFocus;_locationFocus=n;}}
            if(_locations.Length>0&&((i.Trigger&PadButtons.A)!=0||touch))
            {_game.Globals.PlayerRecords.Of(0)[0x35]=(byte)LocationFocus;Back();}
        }
        else if(CurrentPage==Page.Story)
        {
            if((i.Trigger&(PadButtons.A|PadButtons.Right))!=0)_storyPage=Math.Min(Math.Max(0,(Records.StoryLineCount(_storyId)-1)/9),_storyPage+1);
            else if((i.Trigger&PadButtons.Left)!=0)_storyPage=Math.Max(0,_storyPage-1);
        }
        else if(_playingId<0)
        {
            if(_entries.Length>0)
            {
                if((i.Trigger&PadButtons.Up)!=0)Cursor=Math.Max(0,Cursor-1);
                if((i.Trigger&PadButtons.Down)!=0)Cursor=Math.Min(_entries.Length-1,Cursor+1);
                _scroll=ScrollFor(_scroll,Cursor,_entries.Length);
                if((i.Trigger&PadButtons.A)!=0)SelectEntry();
                else if(i.TouchEdge()&&i.TouchX<238&&i.TouchY>=ListY&&i.TouchY<ListY+VisibleRows*RowHeight)
                {
                    int pos=_scroll+(i.TouchY-ListY)/RowHeight;
                    if(pos<_entries.Length){if(Cursor==pos)SelectEntry();else Cursor=pos;}
                }
            }
        }
        Draw();
    }
    // Native list widget: seven 16px rows, one-row scroll margin (021685F4 / 0216C038).
    private static int ScrollFor(int scroll,int cursor,int count)
    {
        if(cursor<scroll+1)scroll=cursor-1;
        if(cursor>=scroll+VisibleRows-1)scroll=cursor-VisibleRows+2;
        return Math.Clamp(scroll,0,Math.Max(0,count-VisibleRows));
    }
    private void DrawRow(byte[] text,IScreen screen,int x,int y,int palette,int left,int top,int right)
    {
        var canvas=new TextCanvas(_font,224,16){PaletteIndex=palette};canvas.Print(text);
        canvas.DrawClipped(screen,x,y,left,top,right,top+VisibleRows*RowHeight);
    }
    private void Draw()
    {
        var p=_game.Platform;var s=p.BottomScreen;
        if(CurrentPage!=Page.Story){_info.Update();_info.Draw(p.TopScreen);}
        _infoBg.ScrollX=-(_frame>>2);_infoBg.ScrollY=_frame>>2;_infoBg.Draw(s);
        var output=s;
        if(PageTransitionActive){_pageSurface.Clear(0);s=_pageSurface;}
        if(CurrentPage==Page.Menu)
        {
            _menu.DrawOver(s);_title.Update();_title.Draw(s);
            for(int k=0;k<5;k++)
                VsSceneArt.Draw(_menuBank,Enabled(k)?0x800002+k:0x800007,MenuX[k],MenuY[k],s);
            VsSceneArt.Draw(_menuBank,0x800008,MenuX[Cursor],MenuY[Cursor],s);
        }
        else if(CurrentPage==Page.Personal)
        {
            _personal.DrawOver(s);
            var record=_game.Globals.PlayerRecords.Of(0).ToArray();
            VsSceneArt.Draw(_personalBank,0x800000,128,0,s);
            VsSceneArt.Text(_font,VsSceneArt.CString(record,0),s,112,41,0);
            VsSceneArt.Text(_font,RelativeString(_popularNames,4+Math.Min(record[0x34],BitConverter.ToInt32(_popularNames,0)-1)*4),s,112,57,6);
            VsSceneArt.Text(_font,LocationName(record[0x35]),s,48,81,6);
            VsSceneArt.Text(_font,VsSceneArt.CString(record,0x14),s,48,97,0);
            var image=_game.Globals.Save.Image;var raw=image.Data;int o=SaveImage.RecordsOffset+image.Record*SaveImage.RecordSize;
            int seconds=BitConverter.ToInt32(raw,o+0x24)/60;
            int[] values=[seconds/3600%100,seconds/60%60,seconds%60,_game.Globals.Save.KomaOwnedCount(),
                .._power.Balances,BitConverter.ToUInt16(raw,o+6),BitConverter.ToUInt16(raw,o+2),BitConverter.ToUInt16(raw,o+4),BitConverter.ToUInt16(raw,0x8E0),BitConverter.ToUInt16(raw,0x8E2)];
            for(int k=0;k<15;k++)
            {
                int width=StatLayout[k,0],x=StatLayout[k,1],y=StatLayout[k,2],motion=StatLayout[k,3],step=motion==3?7:6;
                string digits=Math.Max(0,values[k]).ToString().PadLeft(width,'0');if(digits.Length>width)digits=digits[^width..];
                for(int d=0;d<width;d++)if(StatLayout[k,4]!=0||d==width-1||digits[..(d+1)].Any(c=>c!='0'))
                    VsSceneArt.Draw(_personalBank,0x800000+motion+digits[d]-'0',x+d*step,y,s);
            }
            VsSceneArt.Draw(_personalBank,_personalFocus<4?0x800017:0x800018,PersonalX[_personalFocus],PersonalY[_personalFocus],s);
        }
        else if(CurrentPage==Page.Location)
        {
            _home.DrawOver(s);_homeList.DrawOver(s);VsSceneArt.Draw(_homeBank,0x810000,128,0,s);
            VsSceneArt.Draw(_homeBank,0x810001+_locationGroup,LocationGroupX[_locationGroup],33,s);
            for(int k=0;k<VisibleRows&&_locationScroll+k<_locations.Length;k++)
            {
                int id=_locations[_locationScroll+k],y=LocationY+k*RowHeight;
                int series=BinaryPrimitives.ReadInt16LittleEndian(_locationData.AsSpan(4+id*8+6));
                if(series>=0&&series<=42)VsSceneArt.Draw(_seriesBank,series==0?0xA0102A:0xA01000+series-1,30,y+8,s);
                DrawRow(LocationName(id),s,42,y,id==LocationFocus?6:0,16,LocationY,222);
                if(id==LocationFocus)VsSceneArt.Draw(_homeBank,0x81000D,120,y+8,s);
            }
        }
        else if(CurrentPage==Page.Story)
        {
            _story.DrawOver(s);
            var top=p.TopScreen;top.Clear(0xFF000000);
            _comic?.DrawAt(top,0,(8-_pageFrame)*24);
            _topSurface.Clear(0);_storyTop.DrawOver(_topSurface);
            for(int k=0;k<4;k++)
            {
                var line=new TextCanvas(_font,240,16){Alignment=2,PaletteIndex=6};
                line.Print(Records.StoryLine(_storyId,k));line.Draw(_topSurface,8,new[]{72,96,136,152}[k]);
            }
            DsDisplay.Overlay(top,_topSurface,Math.Max(0,256-32*_pageFrame),0);
            VsSceneArt.Draw(_storyBank,0x810002,138,174,s);
            VsSceneArt.Draw(_storyBank,0x810002+_storyPage,154,174,s);
            for(int k=0;k<9&&_storyPage*9+k<Records.StoryLineCount(_storyId);k++)
                VsSceneArt.Text(_font,Records.StoryLine(_storyId,4+_storyPage*9+k),s,8,24+16*k,0);
        }
        else
        {
            var c=Category;_categoryBg[(int)c].DrawOver(s);_listBg.DrawAt(s,0,0);
            VsSceneArt.Draw(_listBanks[(int)c],0x810000,128,0,s);
            for(int k=0;k<VisibleRows&&_scroll+k<_entries.Length;k++)
            {
                int pos=_scroll+k,id=_entries[pos];
                DrawRow(Records.Name(c,id),s,28,ListY+RowHeight*k,pos==Cursor?6:0,0,ListY,238);
                if(Records.IsNew(c,id))VsSceneArt.Draw(_scrollBank,0x800006,16,ListY+RowHeight*k+8,s);
                if(pos==Cursor)VsSceneArt.Draw(_scrollBank,0x800007,128,ListY+RowHeight*k+8,s);
            }
            if(_playingId>=0){DsDisplay.DimGroup(s,_playingDim);_playing.DrawAt(s,_playingSlide,0);VsSceneArt.Text(_font,Records.Name(c,_playingId),s,16+_playingSlide,96,0);}
        }
        if(PageTransitionActive){DsDisplay.Overlay(output,_pageSurface,PageOffsetX,PageOffset);s=output;}
        VsSceneArt.Draw(_buttons,0x510000,256,192,s);
        if(PageSwapActive){DsDisplay.DimGroup(s,PageFade);if(_bothScreens)DsDisplay.DimGroup(p.TopScreen,PageFade);}

    }
}
