using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov03;

/// <summary>JARBAftLstSel_Add 02155940: personal results and five-row ranking list.
/// FUN_02158688 stores the player row; FUN_02155B4C chooses the next job.
/// <para>The list 0x02156DE8 at (4, 0xC): rows of 0xE0 x 0x20, five on screen, wraps, pages overlap by one row; its scroll bar
/// 0x021581A4 (thumb 0x021583F8) is always there. The top panel, the table and the list hang from one node (+0x98,
/// 0x021564A0) that slides in from x = 0x100 over 8 frames; both star backgrounds scroll by a quarter pixel (0x0215872C).
/// The leader (stage +0x12) stands at (0x30, 0xA0) and plays its motion 0x19 when the rank held or rose, else 0x1A, once the
/// slide has ended (0x02158800).</para></summary>
public sealed class JArenaPersonalResultsJob : IJArenaJob
{
    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly ArenaRankingData _data;
    private readonly TileBackground _bg,_personal,_table;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _art,_rank,_rows,_buttons;
    private readonly AlftFont _font,_small;
    private readonly byte[] _names;
    private readonly SpriteActor _focus,_button;
    private readonly PadRepeat _repeat=new();
    private const int ListX=4,ListY=0xC,RowHeight=0x20,VisibleRows=5;
    private readonly ListCursor _list=new(VisibleRows){Overlap=1,Count=20};
    private readonly ScrollBar _bar=new(VisibleRows*RowHeight-0x10,10,0x20)
        {X=ListX+0xE0+9,Y=ListY+0xC,AutoHide=false,Box=(0,0,0x10,VisibleRows*RowHeight-0x10),ThumbBox=(0,0,0x10,0x20)};
    private readonly Ov06CharaSprite? _chara;
    private readonly int _charaBase;
    private int _phase,_slide,_delay,_frame;
    public ArenaTournamentResult.RoundResult Result{get;}
    public int Group=>Result.Group;
    public int PlayerRow{get;}
    public int Row=>_list.Row;
    public int ScrollRow=>_list.Top;
    public ScrollBar ListBar=>_bar;
    public bool Ready=>_phase==1&&_slide==8;
    public JArenaPersonalResultsJob(JArenaScene host)
    {
        _host=host;_game=host.Game;
        Result=host.TournamentResult??throw new InvalidOperationException("Personal results require job D");
        _data=new(_game.Globals);
        int player=_game.Globals.Save.Image.Data[ArenaTournamentSetup.MetaOffset(Group)+1];
        PlayerRow=Array.FindIndex(_data.Entries(Group).ToArray(),e=>e.Participant==player);
        _list.Start(PlayerRow);_list.KeySound=()=>_game.Platform.Sound.PlayEffect(0x78,3);   // 0x0214D1B0
        _bar.Place(_list.Top,_list.Count,VisibleRows);
        var r=new ResourceManager(_game.Platform.Assets);
        foreach(var path in new[]{"JArena/JArena.aar","JArena/ranking_obj_2d.aar","JArena/result_per_obj.aar","JArena/ranking_list_obj_2d.aar","Common/button.aar"})r.Mount(path);
        _bg=VsSceneArt.Background(r,"info/bg");_personal=VsSceneArt.Background(r,"JArena/result_per");_table=VsSceneArt.Background(r,"JArena/ranking_table03");
        _art=VsSceneArt.Bank(r,0x840000);_rank=VsSceneArt.Bank(r,0x851000);_rows=VsSceneArt.Bank(r,0x8B1000);_buttons=VsSceneArt.Bank(r,0x510000);
        _font=host.Font;_small=AlftFont.Load(_game.Platform.Assets,"font/DSFont.aft");_names=r.Read("bin/pname.bin");
        _focus=new(_rank.Bank,_rank.Motions,0x85100C);_button=new(_buttons.Bank,_buttons.Motions,0x510014){X=256,Y=192};
        _chara=ResultMissionPanel.LoadChara(_game,r,(sbyte)_game.Globals.Stage.Raw[0x12],"JArena results",out _charaBase);
        _chara?.SetMotion(_charaBase);
        _game.Fade.Start(FadeKind.FromBlack,1);
    }
    /// <summary>The leader's motion number (-1 without a character).</summary>
    public int CharaMotion=>_chara is null?-1:_chara.MotionId-_charaBase;
    public static bool HasReward(ArenaTournamentResult.RoundResult result)=>result.Round==20&&result.PlayerRank<4;
    public static int ExitCursor(ArenaTournamentResult.RoundResult result)=>result.Status==ArenaTournamentResult.Outcome.Champion?2:result.OutcomeEnded()?1:0;
    /// <summary>The rows, box 0x0215E474, and the button, box 0x0215E46C from (0x100, 0xC0) (both 0x0215D99C).</summary>
    private bool Touch(int x,int y)
    {
        if(JArenaScene.TouchesButton(_game.Platform.Input))return true;
        int row=(y-ListY)/RowHeight;
        if(x<ListX||x>=ListX+0xE2||y<ListY||row>=VisibleRows||_list.Top+row==Row)return false;
        _list.KeySound!();_list.SetRow(_list.Top+row);
        return false;
    }
    public void Update()
    {
        ++_frame;
        if(_slide<8&&++_slide==8)
            _chara?.SetMotion(_charaBase+(_game.Globals.Save.Image.Data[ArenaTournamentSetup.MetaOffset(Group)+3]<Result.PlayerRank?0x1A:0x19));
        _chara?.Update();
        var input=_game.Platform.Input;uint keys=(uint)input.Trigger|_repeat.Update((uint)input.Held);
        var bar=_bar.Touch(input,!Ready);
        if(_phase==0){if(_game.Fade.Step())_phase=1;}
        else if(Ready)
        {
            _list.Keys(keys);
            if(bar.Hit)_list.Scrolled(bar.Command,bar.Value);
            if((input.Trigger&PadButtons.A)!=0||!bar.Hit&&input.TouchTrigger&&Touch(input.TouchX,input.TouchY)){_button.SetMotion(0x510015);_game.Platform.Sound.PlayEffect(0x78,0);_phase=2;_delay=4;}
        }
        else if(_phase==2&&--_delay<=0){_game.Fade.Start(FadeKind.ToBlack,1);_phase=3;}
        else if(_phase==3&&_game.Fade.Step())
        {
            var save=_game.Globals.Save;int m=ArenaTournamentSetup.MetaOffset(Group);
            save.Image.Data[m+3]=(byte)PlayerRow;save.Dirty.Add((m+3,1));
            _host.EndJob(0xE,HasReward(Result)?0xF:0x10,HasReward(Result)?0:ExitCursor(Result));return;
        }
        _bar.Place(_list.Top,_list.Count,VisibleRows);
        Draw();
    }
    private byte[] Title(int id)
    {
        int n=BinaryPrimitives.ReadInt32LittleEndian(_names);if(id<0||id>=n)return [];
        int o=4+id*4;return VsSceneArt.CString(_names,o+BinaryPrimitives.ReadInt32LittleEndian(_names.AsSpan(o)));
    }
    /// <summary>The digits of a number: the first at x + <paramref name="first"/>, the others <paramref name="step"/> on.</summary>
    private void Number(IScreen s,string digits,int bank,int x,int y,int first,int step)
    {
        for(int i=0;i<digits.Length;i++)VsSceneArt.Draw(_art,bank+digits[i]-'0',x+first+i*step,y,s);
    }
    private void Draw()
    {
        var p=_game.Platform;var s=p.TopScreen;var save=_game.Globals.Save.Image.Data;int m=ArenaTournamentSetup.MetaOffset(Group),dx=32*(8-_slide);
        _bg.ScrollX=-(_frame>>2);_bg.ScrollY=_frame>>2;
        _bg.Draw(s);_personal.DrawAt(s,dx,0);
        VsSceneArt.Draw(_art,0x840000+Group,128+dx,0,s);
        var round=new List<byte>{0x91,0xE6};
        foreach(char d in Result.Round.ToString()){round.Add(0x82);round.Add((byte)(0x4F+d-'0'));}
        round.AddRange(new byte[]{0x90,0xED,0x96,0xDA});
        _chara?.Draw(s,0x30+dx,0xA0);                                                       // DrawPrio 0x80, the numbers 0x20
        VsSceneArt.Text(_font,round.ToArray(),s,21+dx+(Result.Round<10?6:0),40,6);
        string before=(save[m+3]+1).ToString(),now=(Result.PlayerRank+1).ToString(),total=Result.Scores[save[m+1]].ToString();
        Number(s,before,0x840004,18+dx,70,before.Length==1?6:0,10);
        Number(s,now,0x84000E,68+dx,70,now.Length==1?6:0,10);
        for(int i=0;i<4;i++)Number(s,save[m+4+i].ToString("D2"),0x840004,202+dx,72+19*i,0,13);
        Number(s,total,0x840004,196+dx,176,total.Length==1?12:total.Length==2?8:0,12);
        s=p.BottomScreen;_bg.Draw(s);_table.DrawAt(s,dx,0);
        int listX=ListX+dx;
        for(int i=_list.Top;i<Math.Min(_list.Top+VisibleRows,20);i++)                            // 0x02156DE8
        {
            int y=ListY+RowHeight*(i-_list.Top);
            var e=_data.Entries(Group)[i];var rec=_data.Personal(Group,e.Participant);
            VsSceneArt.Draw(_rows,0x8B1000,listX+108,y+16,s);
            if(i==Row&&_slide==8)                                                               // focused by 0x02158800
            {
                int motion=e.Rank<3?0x851038:0x85100C;if(_focus.MotionId!=motion)_focus.SetMotion(motion);
                _focus.X=listX+116;_focus.Y=y+16;_focus.Update();_focus.Draw(s);
            }
            if(i==PlayerRow)VsSceneArt.Draw(_rank,0x85100B,listX+116,y+16,s);
            int rank=e.Rank+1;
            if(rank<=3)VsSceneArt.Draw(_rank,0x851018+e.Rank,listX+17,y+20,s);
            else
            {
                if(rank>=10)VsSceneArt.Draw(_rank,0x85101B+rank/10,listX+14,y+16,s);
                VsSceneArt.Draw(_rank,0x85101B+rank%10,listX+(rank>=10?22:18),y+16,s);
            }
            VsSceneArt.Text(_font,[0x81,0x40,..Title(rec[0x34])],s,26+dx,y+3,0);                 // 0x0215E714, a wide space
            VsSceneArt.TextWide(_small,(byte[])[0x00,0x30,..rec[..0x14]],s,26+dx,y+16,0);
            VsSceneArt.Draw(_rank,0x851026+Math.Min(rec[0x36],(byte)6),listX+180,y+16,s);        // table 0x0215E450
            if(_data.Flag(Group,e.Participant))VsSceneArt.Draw(_rank,0x851025,listX+152,y+24,s);
            var digits=e.Score.ToString();int x=listX+199+(digits.Length==3?4:digits.Length==2?8:12);
            foreach(char d in digits){VsSceneArt.Draw(_rank,0x85102D+d-'0',x,y+13,s);x+=8;}
        }
        VsSceneArt.Draw(_rank,0x851005,_bar.X+8+dx,_bar.Y+10,s);VsSceneArt.Draw(_rank,0x851009,_bar.X+8+dx,_bar.Y+_bar.Length-10,s);
        VsSceneArt.Draw(_rank,0x851007,_bar.X+9+dx,_bar.ThumbY,s);
        _button.Update();_button.Draw(s);
    }
}

/// <summary>JAGetJPower_Add 0215B44C, 0215B550 and 0215B6F0.
/// Native reward table 0215D648; only the six positive channels are shown and persisted.</summary>
public sealed class JArenaJPowerJob : IJArenaJob
{
    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly Ov05MessageWindow _window;
    private int _phase;
    public ArenaTournamentResult.RoundResult Result{get;}
    public int[] Rewards{get;}
    public bool Ready=>_phase==1&&_window.Waiting;
    public JArenaJPowerJob(JArenaScene host)
    {
        _host=host;_game=host.Game;Result=host.TournamentResult??throw new InvalidOperationException("Reward requires tournament results");
        Rewards=Reward(Result.Group,Result.PlayerRank);
        _window=new(_game,CommWinMessages.Load(_game.Platform.Assets),host.Font);
        _game.Fade.Start(FadeKind.FromBlack,1);
    }
    public static int[] Reward(int group,int rank)
    {
        if(group is <0 or >3)throw new ArgumentOutOfRangeException(nameof(group));
        rank=Math.Clamp(rank,0,3);
        int[] result=new int[6];int v=new[]{900,800,600,300}[rank];
        switch(group)
        {
            case 0:result[1]=v;break;
            case 1:result[0]=v;break;
            case 2:result[2]=v;break;
            case 3:return rank switch{0=>[500,500,500,200,200,400],1=>[400,400,400,150,150,300],2=>[200,200,200,100,100,200],_=>[100,100,100,50,50,100]};
        }
        return result;
    }
    public void Update()
    {
        var p=_game.Platform;p.TopScreen.Clear(0xFF000000);p.BottomScreen.Clear(0xFF000000);
        if(_phase==0&&_game.Fade.Step())
        {
            var save=_game.Globals.Save;int o=SaveImage.RecordsOffset+save.Image.Record*SaveImage.RecordSize+8;
            for(int i=0;i<6;i++)
            {
                if(Rewards[i]<=0)continue;
                var b=save.Image.Data.AsSpan(o+i*4,4);
                BinaryPrimitives.WriteInt32LittleEndian(b,(int)Math.Clamp((long)BinaryPrimitives.ReadInt32LittleEndian(b)+Rewards[i],0,99999));
            }
            save.Dirty.Add((o,0x18));save.AutoSaveRequested=true;
            _window.ShowJPower(Rewards);_phase=1;
        }
        else if(_phase==1)
        {
            _window.Update();_window.Draw(p.BottomScreen);
            if(_window.Closed){_game.Fade.Start(FadeKind.ToBlack,1);_phase=2;}
        }
        else if(_phase==2&&_game.Fade.Step())_host.EndJob(0xE,0x10,JArenaPersonalResultsJob.ExitCursor(Result));
    }
}
