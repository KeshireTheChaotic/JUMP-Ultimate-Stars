using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov03;

/// <summary>JARBAftLstSel_Add 02155940: personal results and five-row ranking list.
/// FUN_02158688 stores the player row; FUN_02155B4C chooses the next job.</summary>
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
    private int _phase,_slide,_scroll,_delay;
    public ArenaTournamentResult.RoundResult Result{get;}
    public int Group=>Result.Group;
    public int PlayerRow{get;}
    public int Row{get;private set;}
    public bool Ready=>_phase==1&&_slide==8;
    public JArenaPersonalResultsJob(JArenaScene host)
    {
        _host=host;_game=host.Game;
        Result=host.TournamentResult??throw new InvalidOperationException("Personal results require job D");
        _data=new(_game.Globals);
        int player=_game.Globals.Save.Image.Data[ArenaTournamentSetup.MetaOffset(Group)+1];
        PlayerRow=Array.FindIndex(_data.Entries(Group).ToArray(),e=>e.Participant==player);
        Row=PlayerRow;_scroll=Math.Clamp(Row-2,0,15);
        var r=new ResourceManager(_game.Platform.Assets);
        foreach(var path in new[]{"JArena/JArena.aar","JArena/ranking_obj_2d.aar","JArena/result_per_obj.aar","JArena/ranking_list_obj_2d.aar","Common/button.aar"})r.Mount(path);
        _bg=VsSceneArt.Background(r,"info/bg");_personal=VsSceneArt.Background(r,"JArena/result_per");_table=VsSceneArt.Background(r,"JArena/ranking_table03");
        _art=VsSceneArt.Bank(r,0x840000);_rank=VsSceneArt.Bank(r,0x851000);_rows=VsSceneArt.Bank(r,0x8B1000);_buttons=VsSceneArt.Bank(r,0x510000);
        _font=host.Font;_small=AlftFont.Load(_game.Platform.Assets,"font/DSFont.aft");_names=r.Read("bin/pname.bin");
        _focus=new(_rank.Bank,_rank.Motions,0x85100C);_button=new(_buttons.Bank,_buttons.Motions,0x510014){X=256,Y=192};
        _game.Fade.Start(FadeKind.FromBlack,1);
    }
    public static bool HasReward(ArenaTournamentResult.RoundResult result)=>result.Round==20&&result.PlayerRank<4;
    public static int ExitCursor(ArenaTournamentResult.RoundResult result)=>result.Status==ArenaTournamentResult.Outcome.Champion?2:result.OutcomeEnded()?1:0;
    private void Move(int row)
    {
        row=Math.Clamp(row,0,19);if(row==Row)return;
        Row=row;_scroll=Math.Clamp(_scroll,Math.Max(0,Row-4),Math.Min(Row,15));
        _game.Platform.Sound.PlayEffect(0x78,3);
    }
    public void Update()
    {
        if(_slide<8)_slide++;
        var input=_game.Platform.Input;uint keys=(uint)input.Trigger|_repeat.Update((uint)input.Held);
        if(_phase==0){if(_game.Fade.Step())_phase=1;}
        else if(Ready)
        {
            if((keys&(uint)PadButtons.Up)!=0)Move(Row-1);
            else if((keys&(uint)PadButtons.Down)!=0)Move(Row+1);
            if((input.Trigger&PadButtons.A)!=0){_button.SetMotion(0x510015);_game.Platform.Sound.PlayEffect(0x78,0);_phase=2;_delay=4;}
        }
        else if(_phase==2&&--_delay<=0){_game.Fade.Start(FadeKind.ToBlack,1);_phase=3;}
        else if(_phase==3&&_game.Fade.Step())
        {
            var save=_game.Globals.Save;int m=ArenaTournamentSetup.MetaOffset(Group);
            save.Image.Data[m+3]=(byte)PlayerRow;save.Dirty.Add((m+3,1));
            _host.EndJob(0xE,HasReward(Result)?0xF:0x10,HasReward(Result)?0:ExitCursor(Result));return;
        }
        Draw();
    }
    private byte[] Title(int id)
    {
        int n=BinaryPrimitives.ReadInt32LittleEndian(_names);if(id<0||id>=n)return [];
        int o=4+id*4;return VsSceneArt.CString(_names,o+BinaryPrimitives.ReadInt32LittleEndian(_names.AsSpan(o)));
    }
    private void Number(IScreen s,int value,int bank,int x,int y,bool pad=false)
    {
        var digits=value.ToString(pad?"D2":"D");
        int dx=digits.Length==1?6:0;
        foreach(char d in digits){VsSceneArt.Draw(_art,bank+d-'0',x+dx,y,s);dx+=13;}
    }
    private void Draw()
    {
        var p=_game.Platform;var s=p.TopScreen;var save=_game.Globals.Save.Image.Data;int m=ArenaTournamentSetup.MetaOffset(Group),dx=32*(8-_slide);
        _bg.Draw(s);_personal.DrawAt(s,dx,0);
        VsSceneArt.Draw(_art,0x840000+Group,128+dx,0,s);
        var round=new List<byte>{0x91,0xE6};
        foreach(char d in Result.Round.ToString()){round.Add(0x82);round.Add((byte)(0x4F+d-'0'));}
        round.AddRange(new byte[]{0x90,0xED,0x96,0xDA});
        VsSceneArt.Text(_font,round.ToArray(),s,21+dx,40,6);
        Number(s,save[m+3]+1,0x840004,18+dx,70);
        Number(s,Result.PlayerRank+1,0x84000E,68+dx,70);
        for(int i=0;i<4;i++)Number(s,save[m+4+i],0x840004,202+dx,72+19*i,true);
        Number(s,Result.Scores[save[m+1]],0x840004,196+dx,176);
        s=p.BottomScreen;_bg.Draw(s);_table.DrawOver(s);
        for(int i=_scroll;i<Math.Min(_scroll+5,20);i++)
        {
            int y=12+32*(i-_scroll);
            var e=_data.Entries(Group)[i];var rec=_data.Personal(Group,e.Participant);
            VsSceneArt.Draw(_rows,0x8B1000,116,y+16,s);
            if(i==Row)
            {
                int motion=e.Rank<3?0x851038:0x85100C;if(_focus.MotionId!=motion)_focus.SetMotion(motion);
                _focus.X=116;_focus.Y=y+16;_focus.Update();_focus.Draw(s);
            }
            if(i==PlayerRow)VsSceneArt.Draw(_rank,0x85100B,116,y+16,s);
            int rank=e.Rank+1;
            if(rank<=3)VsSceneArt.Draw(_rank,0x851018+e.Rank,20,y+17,s);
            else
            {
                if(rank>=10)VsSceneArt.Draw(_rank,0x85101B+rank/10,18,y+16,s);
                VsSceneArt.Draw(_rank,0x85101B+rank%10,rank>=10?26:21,y+16,s);
            }
            VsSceneArt.Text(_font,Title(rec[0x34]),s,36,y,0);
            VsSceneArt.Text(_small,rec[..0x14].ToArray(),s,36,y+16,0);
            VsSceneArt.Draw(_rank,0x851026+Math.Min(rec[0x36],(byte)6),193,y+16,s);
            var digits=e.Score.ToString();int x=224-4*(digits.Length-1);
            foreach(char d in digits){VsSceneArt.Draw(_rank,0x85102D+d-'0',x,y+13,s);x+=8;}
        }
        VsSceneArt.Draw(_rank,0x851005,240,12,s);VsSceneArt.Draw(_rank,0x851009,240,172,s);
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
