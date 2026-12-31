using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov01;

/// <summary>JArenaMissionResult::JAMisnResult_Add 0x0215277C.
/// ResultMission_Create(1) on the top display; the three stored ranking records
/// are rendered on the bottom (0x02071D00/1C/3C, 0x021540AC).
/// FUN_02153D70 starts the result panel after fading in; FUN_02154098
/// unlocks the A button (shown from the start) when the banner starts. The scene exits to Params[25].Next.
/// The lower picture slides in from y -0xC0 in 8 frames from the start on (group +0x28); when it has arrived (0x02153FF4) the
/// three records slide in from x -0x80, each four frames after the one before (group +0x2C), and a record's "new" mark appears
/// when it has arrived (0x02154024 / 0x02154048).
/// Record mutation belongs to jus_Scene25_Create (ArenaMissionRecords), not this display.
/// </summary>
public sealed class JArenaMissionResultScene : ISceneTask
{
    public readonly record struct Record(int Value,bool New);
    private readonly JusGame _game;
    private readonly TileBackground _info,_bg;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _bank,_buttons;
    private readonly SpriteActor _title;
    private readonly Record[] _records;
    private int _phase,_frames,_arrived;
    private readonly Stage _stage=new();
    private readonly Widget _picture;
    private readonly Widget[] _rows=new Widget[3];
    private bool _next;
    public ResultMissionPanel Panel { get; }
    public bool Finished { get; private set; }
    public bool NextEnabled => _phase==1 && _next;
    public IReadOnlyList<Record> Records => _records;
    public int MissionId { get; }
    public JArenaMissionResultScene(JusGame game)
    {
        _game=game;
        var res = new ResourceManager(game.Platform.Assets);
        res.Mount("JArena/JArena.aar");
        res.Mount("JArena/a_result01_obj_2d.aar");
        res.Mount("Common/button.aar");
        _info=VsSceneArt.Background(res,"info/bg");
        _bg=VsSceneArt.Background(res,"JArena/a_result01");
        _bank=VsSceneArt.Bank(res,0x8A1000);
        _title=new(_bank.Bank,_bank.Motions,0x8A1000){X=128};
        _buttons=VsSceneArt.Bank(res,0x510000);
        MissionId=game.Globals.Stage.S8(0);
        _records=Enumerable.Range(0,3).Select(i=>ReadRecord(game.Globals.Save.Image.Data,MissionId,i)).ToArray();
        Panel = new ResultMissionPanel(game,1) { OnBanner=()=>_next=true };
        var pictureGroup=_stage.Add(new Widget { IsGroup=true });
        var recordGroup=_stage.Add(new Widget { IsGroup=true, ChildDelay=4 });
        _picture=Sliding(pictureGroup,(0,-0xC0),(0,0));
        _picture.State.OnEnd(0x10,()=>recordGroup.State.SetState(recordGroup,0x10));      // 0x02153FF4
        for(int i=0;i<3;i++)
        {
            int place=i,y=i==0?0x50:0x58+0x18*i;
            _rows[i]=Sliding(recordGroup,(-0x80,y),(0x80,y));
            _rows[i].State.OnEnd(0x10,()=>_arrived|=1<<place);                            // 0x02154024
        }
        pictureGroup.State.SetState(pictureGroup,0x10);
        game.Fade.Start(FadeKind.FromBlack,1);
    }
    /// <summary>A hidden child that slides to its place in 8 frames when its group is shown (FUN_02023940, 'LI').</summary>
    private static Widget Sliding(Widget group,(int X,int Y) from,(int X,int Y) to)
    {
        var w=group.Add(new Widget { Visible=false });
        var slide=w.DynamicMotions=new DynamicMotionSet();
        w.SetPixelPosition(from.X,from.Y);
        slide.AddPositionKey(w,0);
        w.SetPixelPosition(to.X,to.Y);
        slide.AddPositionKey(w,8);
        slide.SetCurve(LinearInterpolator.Linear);
        slide.SetId(1);
        w.State.SetShowMotion(1);
        w.SetPixelPosition(from.X,from.Y);
        return w;
    }
    /// <summary>FUN_02071D00/1C/3C: lower 30 bits are the value, bit 30 marks a valid record, bit 31 a new record.</summary>
    public static Record ReadRecord(byte[] save,int mission,int place)
    {
        if (mission<0 || mission>=64 || place<0 || place>=3) return new(-1,false);
        int o=0x70F0+mission*12+place*4;
        uint raw=BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(o));
        return new((raw&0x40000000)!=0?(int)(raw&0x3FFFFFFF):-1,(raw&0x80000000)!=0);
    }
    public void Update()
    {
        if (Finished) return;
        ++_frames;
        if(_phase==0)
        {
            if(_game.Fade.Step()) {Panel.Start();_phase=1;}
        }
        else if(_phase==2)
        {
            if(_game.Fade.Step())                                            // 0x02153DB0
            {
                Panel.Destroy();
                _game.Platform.Sound.FadeOutMusic(8);
                _game.Platform.Sound.FadeOutAuxiliary(8);
                _game.Platform.Sound.ReleaseSceneSoundData();
                Finished=true;return;
            }
        }
        else if(_next)
        {
            var input=_game.Platform.Input;
            if ((input.Trigger&PadButtons.A)!=0 || (input.TouchTrigger && input.TouchX>=208 && input.TouchY>=176))
            {
                _game.Platform.Sound.PlayEffect(0x78,0);
                _game.Fade.Start(FadeKind.ToBlack,1);
                _phase=2;
            }
        }
        Panel.Update();
        _stage.Update();
        _title.Update();
        Draw();
    }
    private void Draw()
    {
        var p=_game.Platform;
        Panel.Draw(p.TopScreen);
        // the picture node's callback (0x02153F00) counts up, and it already runs in the frame the scene is made in
        _info.ScrollX=-(_frames + 1 >> 2);
        _info.ScrollY=_frames + 1 >> 2;
        _info.Draw(p.BottomScreen);
        _title.Draw(p.BottomScreen);
        VsSceneArt.Draw(_buttons,0x510014,256,192,p.BottomScreen);
        if(_picture.Visible) _bg.DrawAt(p.BottomScreen,0,_picture.Y>>12);
        for(int i=0;i<3;i++)
        {
            if(!_rows[i].Visible) continue;
            int cx=_rows[i].X>>12,y=_rows[i].Y>>12;
            VsSceneArt.Draw(_bank,0x8A1001+i,cx,y,p.BottomScreen);
            DrawValue(i,cx,y,p.BottomScreen);
            if(_records[i].New && (_arrived>>i&1)!=0)
                VsSceneArt.Draw(_bank,0x8A1004,cx+(i==0?-96:-80),y,p.BottomScreen);
        }
    }

    private void DrawValue(int place,int x,int y,IScreen screen)
    {
        int value=_records[place].Value, digitBase=place==0?7:0x13;
        void S(int id,int dx)=>VsSceneArt.Draw(_bank,0x8A1000+id,x+dx,y,screen);
        void D(int digit,int dx)=>S(digitBase+digit,dx);
        if(Panel.DisplayKind==1)
        {
            var (m,s,h)=ResultMissionPanel.Time(Math.Max(0,value));
            if(m>59){m=59;s=59;h=99;}
            int Digit(int d)=>value<0?10:d;
            // 0x0215277C: first place uses larger digits than the other two.
            int[] offsets=place==0?[-14,-2,19,31,52,64]:[-12,-2,15,25,42,52];
            int[] digits=[m/10,m%10,s/10,s%10,h/10,h%10];
            for(int i=0;i<6;i++)D(Digit(digits[i]),offsets[i]);
            S(place==0?0x12:0x1E,place==0?9:7);
            S(place==0?0x12:0x1E,place==0?42:34);
        }
        else if(Panel.DisplayKind==2)
        {
            int v=Math.Clamp(value,0,99);
            if(value<0 || v>=10) D(value<0?10:v/10,place==0?18:10);
            D(value<0?10:v%10,place==0?30:20);
        }
        else
        {
            int v=Math.Clamp(value,0,999);
            int[] ds=[v/100,v/10%10,v%10];
            int[] dx=place==0?[6,18,30]:[0,10,20];
            for(int i=0;i<3;i++)
                if(value<0 || i==2 || (i==0?v>=100:v>=10))D(value<0?10:ds[i],dx[i]);
            if(Panel.DisplayKind==0)S(place==0?5:6,place==0?54:40);
        }
    }
}
