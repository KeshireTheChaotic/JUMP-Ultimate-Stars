using System.Buffers.Binary;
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
    private readonly SpriteActor _focus;
    private readonly PaletteAnimation _pulse;
    private int _phase,_frame,_scroll;
    public ArenaRankingData Data{get;}
    public int Row{get;private set;}
    public int Group{get;private set;}
    public bool PersonalView{get;private set;}
    public bool Finished{get;private set;}
    public bool Ready=>_phase==1;
    public Ov05MessageWindow Window=>_window;
    public ArenaRankingData.Entry Selected=>Data.Entries(Group)[Row];
    public JArenaRankingListScene(JusGame game,int arg)
    {
        _game=game;Data=new(game.Globals);
        Row=Math.Clamp(arg&255,0,19);Group=Math.Clamp(arg>>8&255,0,3);
        if(Group==3&&(game.Globals.Save.ProgressFlags&0x40)==0)Group=0;
        _scroll=Math.Clamp(Row-1,0,16);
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
        _focus=new(_art.Bank,_art.Motions,0x85000C);
        _pulse=new(_art.Bank.Texture,0x31,0xF,5){P16=0x8DF,P1A=0x1E,Flags1C=3};
        _window=new(game,CommWinMessages.Load(assets),_font);
        Refresh();game.PlayMusic(0x34,0);game.Fade.Start(FadeKind.FromBlack,1);
    }
    private void Refresh()
    {
        if(Data.Revealed(Group)&&!PersonalView){_deck.Load(Data.Deck(Group,Selected.Participant));_deckDisplay.Show(_deck,_abilities,_tables,_game.Platform.Log);}
        else _deckDisplay.Show(null,_abilities,_tables,_game.Platform.Log);
        int motion=Data.Revealed(Group)&&Selected.Rank<3?0x850038:0x85000C;
        if(_focus.MotionId!=motion)_focus.SetMotion(motion);
    }
    private void Move(int row,int group)
    {
        int max=(_game.Globals.Save.ProgressFlags&0x40)!=0?4:3;
        group=(group+max)%max;row=Math.Clamp(row,0,19);
        if(row==Row&&group==Group)return;
        Row=row;Group=group;
        _scroll=Math.Clamp(_scroll,Math.Max(0,Row-2),Math.Min(Row,16));
        Refresh();_game.Platform.Sound.PlayEffect(0x78,3);
    }
    public void Update()
    {
        if(Finished)return;
        ++_frame;
        var p=_game.Platform;var input=p.Input;uint keys=(uint)input.Trigger|_repeat.Update((uint)input.Held);
        if(_phase==0){if(_game.Fade.Step())_phase=1;}
        else if(_phase==1)
        {
            if((keys&(uint)PadButtons.Up)!=0)Move(Row-1,Group);
            else if((keys&(uint)PadButtons.Down)!=0)Move(Row+1,Group);
            if((input.Trigger&PadButtons.L)!=0)Move(Row,Group-1);
            else if((input.Trigger&PadButtons.R)!=0)Move(Row,Group+1);
            if((input.Trigger&PadButtons.B)!=0){_phase=3;_game.Fade.Start(FadeKind.ToBlack,1);p.Sound.PlayEffect(0x78,1);}
            else if((input.Trigger&PadButtons.X)!=0&&Data.CanToggle(Group,Selected.Participant))
            {
                _window.Show(Data.Flag(Group,Selected.Participant)?0x5F:0x5E);_phase=2;
            }
            else if((input.Trigger&PadButtons.Y)!=0){PersonalView=!PersonalView;Refresh();p.Sound.PlayEffect(0x78,0);}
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
        _deckDisplay.Update();_deckStage.Update();_pulse.Update();_focus.Update();Draw();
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
        _personalBg.Draw(screen);VsSceneArt.Draw(_personalArt,0x800001,128,0,screen);
        if(!Data.Revealed(Group))return;
        var rec=Data.Personal(Group,Selected.Participant);
        VsSceneArt.Text(_smallFont,rec[..0x14].ToArray(),screen,112,49,0);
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
        _info.ScrollX=-(_frame>>2);_info.ScrollY=_frame>>2;_info.Draw(s);
        _table.DrawOver(s);
        VsSceneArt.Draw(_tabs,0x851000,128,0,s);
        VsSceneArt.Draw(_tabs,0x851016,12,30,s);VsSceneArt.Draw(_tabs,0x851017,232,30,s);
        int[] tabX=[42,89,139,192];
        for(int g=0;g<4;g++)VsSceneArt.Draw(_tabs,0x851000+(g==3&&(_game.Globals.Save.ProgressFlags&0x40)==0?0x15:0x0D+2*g+(g==Group?1:0)),tabX[g],36,s);
        bool revealed=Data.Revealed(Group);
        for(int i=_scroll;i<Math.Min(_scroll+4,20);i++)
        {
            int y=44+32*(i-_scroll);var e=Data.Entries(Group)[i];var rec=Data.Personal(Group,e.Participant);
            VsSceneArt.Draw(_rows,0x8B0000,111,y+16,s);
            if(i==Row){_focus.X=119;_focus.Y=y+16;_focus.Draw(s);}
            if(revealed)
            {
                int rank=e.Rank+1;
                if(rank<=3)VsSceneArt.Draw(_art,0x850018+e.Rank,20,y+20,s);
                else
                {
                    if(rank>=10)VsSceneArt.Draw(_art,0x85001B+rank/10,18,y+16,s);
                    VsSceneArt.Draw(_art,0x85001B+rank%10,rank>=10?26:21,y+16,s);
                }
                if(Data.Flag(Group,e.Participant))VsSceneArt.Draw(_art,0x850025,156,y+24,s);
                if(e.Player)VsSceneArt.Draw(_art,0x85000B,119,y+16,s);
                VsSceneArt.Draw(_art,0x850026+Math.Min(rec[0x36],(byte)6),39,y+16,s);
            }
            VsSceneArt.Text(_smallFont,revealed?rec[..0x14].ToArray():new byte[]{0x3F,0,0},s,36,y+16,0);
            VsSceneArt.Text(_font,revealed?Lookup(_names,rec[0x34],4):new byte[]{0x3F,0,0},s,36,y+3,0);
            int score=revealed?e.Score:0;
            string digits=score.ToString();int x=score>=100?207:score>=10?211:215;
            foreach(char d in digits){VsSceneArt.Draw(_art,0x85002D+d-'0',x,y+12,s);x+=8;}
        }
        VsSceneArt.Draw(_buttons,0x510000,256,192,s);
        VsSceneArt.Draw(_buttons,Data.CanToggle(Group,Selected.Participant)?0x510017:0x51002B,208,192,s);
        VsSceneArt.Draw(_buttons,0x510025,160,192,s);
        if(_window.Open)_window.Draw(s);
        if(PersonalView)DrawPersonal(p.TopScreen);
        else{_deckBase.Draw(p.TopScreen);_deckDisplay.Draw(p.TopScreen);_deckStage.Draw(p.TopScreen);}
    }
}


