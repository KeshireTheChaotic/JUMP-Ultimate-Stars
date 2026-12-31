using System.Buffers.Binary;
using System.Text;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov01;

/// <summary>Save-backed four-group ranking table (FUN_02156FB4, 0207216C/198/2244/2258/227C/22A4).
/// The row is the sorted index; participant id remains the native save slot.</summary>
public sealed class ArenaRankingData
{
    public const int Groups=4, Count=20, Stride=0xCA4;
    private readonly GameGlobals _g;
    public readonly record struct Entry(int Participant,int Rank,int Score,bool Player);
    private readonly Entry[][] _entries=new Entry[Groups][];
    private readonly int[] _playerRow=new int[Groups];
    private readonly bool[,] _flags=new bool[Groups,Count],_initial=new bool[Groups,Count];
    public ArenaRankingData(GameGlobals g)
    {
        _g=g;
        for(int group=0;group<Groups;group++)
        {
            var ids=Enumerable.Range(0,Count).ToArray();
            var scores=ids.Select(i=>(int)g.Save.Image.Data[0x4AE0+group*Stride+i]).ToArray();
            // Literal original exchange sort, followed by tied-group normalization.
            for(int i=0;i<Count;i++)for(int j=i+1;j<Count;j++)
                if(scores[ids[i]]<scores[ids[j]])(ids[i],ids[j])=(ids[j],ids[i]);
            int player=Array.FindIndex(ids,i=>Personal(group,i)[0x36]==0);
            // Native default +0x124 is zero when no player record is found.
            if(player<0)player=0;
            int[] ranks=new int[Count];int rank=0;
            for(int i=0;i<Count;i++)
            {
                ranks[i]=rank;
                if(i+1==Count||scores[ids[i]]!=scores[ids[i+1]])rank=i+1;
            }
            for(int i=0;i<Count;i++)for(int j=i+1;j<Count;j++)
                if(scores[ids[i]]==scores[ids[j]]&&(ids[j]<ids[i]||j==player))
                {
                    (ids[i],ids[j])=(ids[j],ids[i]);
                    if(j==player)player=i;
                }
            _playerRow[group]=player;
            _entries[group]=ids.Select((id,row)=>new Entry(id,ranks[row],scores[id],Personal(group,id)[0x36]==0)).ToArray();
            foreach(int id in ids)_initial[group,id]=_flags[group,id]=(BinaryPrimitives.ReadUInt32LittleEndian(g.Save.Image.Data.AsSpan(FlagOffset(group,id),4))&0x02000000)!=0;
        }
    }
    public static int PersonalOffset(int group,int id)=>0x3E60+group*Stride+id*0x40;
    public static int DeckOffset(int group,int id)=>0x4360+group*Stride+id*0x5C;
    public static int FlagOffset(int group,int id)=>0x4A90+group*Stride+id*4;
    public ReadOnlySpan<byte> Personal(int group,int id)=>_g.Save.Image.Data.AsSpan(PersonalOffset(group,id),0x40);
    public ReadOnlySpan<byte> Deck(int group,int id)=>_g.Save.Image.Data.AsSpan(DeckOffset(group,id),0x5C);
    public IReadOnlyList<Entry> Entries(int group)=>_entries[group];
    /// <summary>The row the original keeps as the player's (0x02152EF4, +0x580). Its sort of equal scores can move the player on
    /// without following, so with a tie another participant's row may be meant.</summary>
    public int PlayerRow(int group)=>_playerRow[group];
    public bool Revealed(int group)=>(_g.Save.ProgressFlags&(0x10000u<<group))!=0;
    public bool Flag(int group,int id)=>_flags[group,id];
    public bool CanToggle(int group,int id)=>Revealed(group)&&Personal(group,id)[0x36] is not (0 or 1);
    public bool Toggle(int group,int id)
    {
        if(!CanToggle(group,id))return false;
        _flags[group,id]=!_flags[group,id];return true;
    }
    public void Commit()
    {
        for(int group=0;group<Groups;group++)for(int id=0;id<Count;id++)
        {
            if(_initial[group,id]==_flags[group,id]||!CanToggle(group,id))continue;
            int o=FlagOffset(group,id);var b=_g.Save.Image.Data.AsSpan(o,4);
            BinaryPrimitives.WriteUInt32LittleEndian(b,BinaryPrimitives.ReadUInt32LittleEndian(b)^0x02000000u);
            _g.Save.Dirty.Add((o,4));_g.Save.AutoSaveRequested=true;_initial[group,id]=_flags[group,id];
        }
    }
}

/// <summary>Scene 28, JARankLst_Add 02154154. List on main/bottom; deck or personal data on sub/top.
/// Uses original ranking table art, sprites, numeric motions, and participant data.</summary>
public sealed class JArenaRankingListScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly TileBackground _info,_table,_deckBase,_personalBg;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _art,_tabs,_rows,_buttons,_personalArt;
    private readonly AlftFont _font,_smallFont;
    private readonly byte[] _names,_locations;
    private readonly PadRepeat _repeat=new();
    private readonly Ov05MessageWindow _window;
    private readonly Stage _deckStage=new();
    private readonly DeckSelectDeckDisp _deckDisplay;
    private readonly ComicDeck _deck;
    private readonly BattleAbilityTable _abilities;
    private readonly JusTables _tables;
    private readonly SpriteActor _focus,_title,_personalTitle;
    private readonly PaletteAnimation _pulse;
    private int _phase,_frame;
    /// <summary>The table and its widgets slide in from x 0x100 from the start on, 'LI' in 8 frames (0x02154A6C).</summary>
    private int _slide=9;
    /// <summary>The list 0x02154D50 at (4, 0x2C): rows of 0xE8 x 0x20, wraps, pages overlap by one row.</summary>
    private const int ListX=4,ListY=0x2C,RowHeight=0x20,VisibleRows=4;
    private readonly ListCursor _list=new(VisibleRows){Overlap=1,Count=20};
    /// <summary>0x02156364; always there.</summary>
    private readonly ScrollBar _bar=new(VisibleRows*RowHeight-1,10,0x20)
        {X=ListX+0xE8+1,Y=ListY-3,AutoHide=false,Box=(0,0,0x10,VisibleRows*RowHeight-1),ThumbBox=(0,0,0x10,0x20)};
    /// <summary>The widths of the tabs' touch boxes 0x0216C1F0 (0x0216A3B8); the tabs stand one pixel apart from x = 0x14.</summary>
    private static readonly int[] TabWidths=[0x2B,0x32,0x2F,0x3A];
    public ArenaRankingData Data{get;}
    public int Row=>_list.Row;
    public int ScrollRow=>_list.Top;
    public ScrollBar ListBar=>_bar;
    public int Group{get;private set;}
    public bool PersonalView{get;private set;}
    public bool Finished{get;private set;}
    public bool Ready=>_phase==1;
    public Ov05MessageWindow Window=>_window;
    public ArenaRankingData.Entry Selected=>Data.Entries(Group)[Row];
    public JArenaRankingListScene(JusGame game,int arg)
    {
        _game=game;Data=new(game.Globals);
        _list.Start(Math.Clamp(arg&255,0,19));Group=Math.Clamp(arg>>8&255,0,3);
        if(Group==3&&(game.Globals.Save.ProgressFlags&0x40)==0)Group=0;
        _bar.Place(_list.Top,_list.Count,VisibleRows);
        var assets=game.Platform.Assets;
        var r=new ResourceManager(assets);
        foreach(var path in new[]{"JArena/JArena.aar","JArena/ranking_obj_2d.aar","JArena/ranking_obj_3d.aar","JArena/ranking_list_obj_3d.aar","Common/button.aar","deckselect/deckselect.aar","database/database.aar","database/personal_obj.aar"})r.Mount(path);
        _info=VsSceneArt.Background(r,"info/bg");
        _table=VsSceneArt.Background(r,"JArena/ranking_table00");
        _deckBase=VsSceneArt.Background(r,"deckselect/deck_base");
        _personalBg=VsSceneArt.Background(r,"database/personal_bg2");
        _art=VsSceneArt.Bank(r,0x850000);_tabs=VsSceneArt.Bank(r,0x851000);
        _rows=VsSceneArt.Bank(r,0x8B0000);_buttons=VsSceneArt.Bank(r,0x510000);_personalArt=VsSceneArt.Bank(r,0x800000);
        _font=AlftFont.Load(assets,"font/jskfont.aft");_smallFont=AlftFont.Load(assets,"font/DSFont.aft");
        _names=r.Read("bin/pname.bin");_locations=r.Read("bin/location.bin");
        _tables=game.Tables??throw new InvalidDataException("Ranking list requires original arm9 tables");
        _deck=new ComicDeck(KomaTable.Load(assets),KomaShapes.Load(assets));
        _abilities=BattleAbilityTable.Load(assets);
        _deckDisplay=new(assets,i=>(uint)i<(uint)_tables.SeriesCodes.Length?_tables.SeriesCodes[i]:null,_deckStage);
        DeckSelectScene.ApplyPersonalColours(_personalBg,_tables.ReadRange(0x02169DE0,0x48),1,game.Platform);   // 0x02155F74: 0x0215E900(1, 1)
        _focus=new(_art.Bank,_art.Motions,0x85000C);
        _title=new(_tabs.Bank,_tabs.Motions,0x851000){X=128};
        _personalTitle=new(_personalArt.Bank,_personalArt.Motions,0x800001){X=128};
        _pulse=new(_art.Bank.Texture,0x31,0xF,5){P16=0x8DF,P1A=0x1E,Flags1C=3};
        _window=new(game,CommWinMessages.Load(assets),_font);
        _list.Moved=Refresh;_list.KeySound=()=>_game.Platform.Sound.PlayEffect(0x78,3);
        Refresh();game.PlayMusic(0x34,0);game.Fade.Start(FadeKind.FromBlack,1);
    }
    private void Refresh()
    {
        if(Data.Revealed(Group)&&!PersonalView){_deck.Load(Data.Deck(Group,Selected.Participant));_deckDisplay.Show(_deck,_abilities,_tables,_game.Platform.Log);}
        else _deckDisplay.Show(null,_abilities,_tables,_game.Platform.Log);
        int motion=Data.Revealed(Group)&&Selected.Rank<3?0x850038:0x85000C;
        if(_focus.MotionId!=motion)_focus.SetMotion(motion);
    }
    private int Groups=>(_game.Globals.Save.ProgressFlags&0x40)!=0?4:3;
    private bool _tabSound;
    /// <summary>L and R (0x02156CE4): the tab's own update 0x02156588 plays the sound.</summary>
    private void ShowGroup(int group)
    {
        Group=(group+Groups)%Groups;
        Refresh();_game.Platform.Sound.PlayEffect(0x78,3);
    }
    /// <summary>A touched tab (0x02156CB4), the open one as well: the list gets the focus back, which sounds (0x10000 in the key
    /// table 0x021D5180), and flag 4 makes 0x02156CE4 redraw the tabs in the next frame, which sounds once more.</summary>
    private void TouchGroup(int group)
    {
        Group=group;
        Refresh();_game.Platform.Sound.PlayEffect(0x78,3);_tabSound=true;
    }
    private void Press(PadButtons button)
    {
        var sound=_game.Platform.Sound;
        if(button==PadButtons.B){_phase=3;_game.Fade.Start(FadeKind.ToBlack,1);sound.PlayEffect(0x78,1);}
        else if(button==PadButtons.X)
        {
            if(!Data.CanToggle(Group,Selected.Participant))return;
            _window.Show(Data.Flag(Group,Selected.Participant)?0x5F:0x5E);_phase=2;
        }
        else{PersonalView=!PersonalView;Refresh();sound.PlayEffect(0x78,0);}
    }
    /// <summary>The buttons (boxes 0x0216C1E8 from their lower right corners), the tabs and the rows (box 0x0216C1E0).</summary>
    private void Touch(int x,int y)
    {
        if(y>=0xB0)
        {
            if(x>=0xD0)Press(PadButtons.B);
            else if(x>=0xA0)Press(PadButtons.X);
            else if(x>=0x70)Press(PadButtons.Y);
            return;
        }
        if(y>=0x18&&y<0x24)
        {
            int left=0x14;
            for(int g=0;g<4;left+=TabWidths[g++]+1)
                if(x>=left&&x<left+TabWidths[g]){if(g<Groups)TouchGroup(g);return;}
        }
        int row=(y-ListY)/RowHeight;
        if(x<ListX||x>=ListX+0xE2||y<ListY||row>=VisibleRows||_list.Top+row==Row)return;
        _list.KeySound!();_list.SetRow(_list.Top+row);
    }
    public void Update()
    {
        if(Finished)return;
        ++_frame;
        if(_slide>0)--_slide;
        if(_tabSound){_tabSound=false;_game.Platform.Sound.PlayEffect(0x78,3);}
        var p=_game.Platform;var input=p.Input;var bar=_bar.Touch(input,_phase!=1);uint keys=(uint)input.Trigger|_repeat.Update((uint)input.Held);
        if(_phase==0){if(_game.Fade.Step())_phase=1;}
        else if(_phase==1)
        {
            _list.Keys(keys);
            if((input.Trigger&PadButtons.L)!=0)ShowGroup(Group-1);
            else if((input.Trigger&PadButtons.R)!=0)ShowGroup(Group+1);
            if((input.Trigger&PadButtons.B)!=0){Press(PadButtons.B);p.Sound.PlayEffect(0x78,1);}   // the key's own sound: 0x20 → 0x10078 (0x02150074)
            else if((input.Trigger&PadButtons.X)!=0)Press(PadButtons.X);
            else if((input.Trigger&PadButtons.Y)!=0)Press(PadButtons.Y);
            else if(bar.Hit)_list.Scrolled(bar.Command,bar.Value);
            else if(input.TouchTrigger)Touch(input.TouchX,input.TouchY);
        }
        else if(_phase==2)
        {
            _window.Update();
            if(_window.Closed){if(_window.Answer==0)Data.Toggle(Group,Selected.Participant);_phase=1;}
        }
        else if(_game.Fade.Step())
        {
            Data.Commit();_game.Globals.Director.ExitCode=Row|(Group<<8);Finished=true;return;
        }
        _bar.Place(_list.Top,_list.Count,VisibleRows);
        _deckDisplay.Update();_deckStage.Update();_pulse.Update();_focus.Update();_title.Update();if(PersonalView)_personalTitle.Update();Draw();
    }
    private byte[] Lookup(byte[] data,int id,int stride)
    {
        int count=BinaryPrimitives.ReadInt32LittleEndian(data);
        if(id<0||id>=count)return [];
        int o=4+id*stride;
        int pos=o+BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(o));
        return pos>=0&&pos<data.Length?VsSceneArt.CString(data,pos):[];
    }
    private void DrawPersonal(IScreen screen)
    {
        _personalBg.Draw(screen);_personalTitle.Draw(screen);
        if(!Data.Revealed(Group))return;
        var rec=Data.Personal(Group,Selected.Participant);
        VsSceneArt.TextWide(_smallFont,rec[..0x14],screen,112,49,0);
        VsSceneArt.Text(_font,Lookup(_names,rec[0x34],4),screen,112,65,6);
        VsSceneArt.Text(_font,Lookup(_locations,rec[0x35],8),screen,48,89,0);
        VsSceneArt.Text(_font,rec.Slice(0x14,0x20).ToArray(),screen,48,105,0);
        for(int k=0;k<2;k++)
        {
            int value=BinaryPrimitives.ReadUInt16LittleEndian(rec.Slice(0x38+2*k,2));
            string digits=value.ToString("D4");
            for(int j=0;j<digits.Length;j++)VsSceneArt.Draw(_personalArt,0x800003+digits[j]-'0',32+70*k+9*j,151,screen);
        }
    }
    private void Draw()
    {
        var p=_game.Platform;var s=p.BottomScreen;
        // the picture node's callback (0x02155AC4) counts up, and it already runs in the frame the scene is made in
        _info.ScrollX=-(_frame + 1 >> 2);_info.ScrollY=_frame + 1 >> 2;_info.Draw(s);
        int x0=_slide*32;
        Gfx.Fill(s,Math.Min(x0,0xE0)+4,0x2C,0xE6,0x80,0xFF000000);   // window 0 (0x02155C90); in the slide's first frame it is one step ahead (melonDS)
        // the rows' own pictures (DrawPrio 0xFE = priority 3) lie behind the table, which covers their black right edge
        for(int i=_list.Top;i<Math.Min(_list.Top+VisibleRows,20);i++)VsSceneArt.Draw(_rows,0x8B0000,x0+111,ListY+RowHeight*(i-_list.Top)+16,s);
        _table.DrawAt(s,x0,0);
        _title.Draw(s);
        VsSceneArt.Draw(_tabs,0x851016,x0+12,30,s);VsSceneArt.Draw(_tabs,0x851017,x0+232,30,s);
        int[] tabX=[42,89,139,192];
        for(int g=0;g<4;g++)VsSceneArt.Draw(_tabs,0x851000+(g==3&&(_game.Globals.Save.ProgressFlags&0x40)==0?0x15:0x0D+2*g+(g==Group?1:0)),x0+tabX[g],36,s);
        bool revealed=Data.Revealed(Group);
        for(int i=_list.Top;i<Math.Min(_list.Top+VisibleRows,20);i++)
        {
            int y=ListY+RowHeight*(i-_list.Top);var e=Data.Entries(Group)[i];var rec=Data.Personal(Group,e.Participant);
            // back to front by DrawPrio (0x02154D50): row 0xFE (above), player 0x83, focus 0x82, the rest 0x81, medal 0x61
            if(revealed&&e.Player)VsSceneArt.Draw(_art,0x85000B,x0+119,y+16,s);
            if(i==Row){_focus.X=x0+119;_focus.Y=y+16;_focus.Draw(s);}
            if(revealed)
            {
                int rank=e.Rank+1;
                if(rank<=3)VsSceneArt.Draw(_art,0x850018+e.Rank,x0+20,y+20,s);
                else
                {
                    if(rank>=10)VsSceneArt.Draw(_art,0x85001B+rank/10,x0+18,y+16,s);
                    VsSceneArt.Draw(_art,0x85001B+rank%10,x0+(rank>=10?26:21),y+16,s);
                }
                if(Data.Flag(Group,e.Participant))VsSceneArt.Draw(_art,0x850025,x0+156,y+24,s);
                VsSceneArt.Draw(_art,0x850026+Math.Min(rec[0x36],(byte)6),x0+183,y+16,s);        // table 0x02169D2C
            }
            VsSceneArt.TextWide(_smallFont,revealed?rec[..0x14]:Encoding.Unicode.GetBytes("???"),s,x0+36,y+16,0);   // 0x02169D34
            VsSceneArt.Text(_font,revealed?Lookup(_names,rec[0x34],4):[0x81,0x48,0x81,0x48,0x81,0x48],s,x0+36,y+3,0);   // *0x0216C1A8
            int score=revealed?e.Score:0;
            string digits=score.ToString();int x=x0+(score>=100?207:score>=10?211:215);
            foreach(char d in digits){VsSceneArt.Draw(_art,0x85002D+d-'0',x,y+12,s);x+=8;}
        }
        VsSceneArt.Draw(_tabs,0x851005,x0+_bar.X+8,_bar.Y+10,s);
        VsSceneArt.Draw(_tabs,0x851009,x0+_bar.X+8,_bar.Y+_bar.Length-10,s);
        VsSceneArt.Draw(_tabs,0x851007,x0+_bar.X+9,_bar.ThumbY,s);
        VsSceneArt.Draw(_buttons,0x510000,256,192,s);
        VsSceneArt.Draw(_buttons,Data.CanToggle(Group,Selected.Participant)?0x510017:0x51002B,208,192,s);
        VsSceneArt.Draw(_buttons,0x510025,160,192,s);
        if(_window.Open)_window.Draw(s);
        if(PersonalView)DrawPersonal(p.TopScreen);
        else{_deckBase.Draw(p.TopScreen);_deckDisplay.Draw(p.TopScreen);_deckStage.Draw(p.TopScreen);}
    }
}


