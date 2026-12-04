using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov01;

/// <summary>JArenaMissionResult::JAMisnResult_Add 0x0215277C.
/// ResultMission_Create(1) on the top display; the three stored ranking records
/// are rendered on the bottom (0x02071D00/1C/3C, 0x021540AC).
/// FUN_02153D70 starts the result panel after fading in; FUN_02154098
/// unlocks the A button when the banner starts. The scene exits to Params[25].Next.
/// Record mutation belongs to jus_Scene25_Create (ArenaMissionRecords), not this display.
/// </summary>
public sealed class JArenaMissionResultScene : ISceneTask
{
    public readonly record struct Record(int Value,bool New);
    private readonly JusGame _game;
    private readonly TileBackground _info,_bg;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _bank,_buttons;
    private readonly Record[] _records;
    private int _phase,_frames,_slide;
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
        _buttons=VsSceneArt.Bank(res,0x510000);
        MissionId=game.Globals.Stage.S8(0);
        _records=Enumerable.Range(0,3).Select(i=>ReadRecord(game.Globals.Save.Image.Data,MissionId,i)).ToArray();
        Panel = new ResultMissionPanel(game,1) { OnBanner=()=>{_next=true;_slide=8;} };
        game.Fade.Start(FadeKind.FromBlack,1);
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
            if(_game.Fade.Step()) {Panel.Destroy();Finished=true;return;}
        }
        else if(_next)
        {
            if (_slide>0) --_slide;
            var input=_game.Platform.Input;
            if ((input.Trigger&PadButtons.A)!=0 || (input.TouchTrigger && input.TouchX>=208 && input.TouchY>=176))
            {
                _game.Platform.Sound.PlayEffect(0x78,0);
                _game.Fade.Start(FadeKind.ToBlack,1);
                _phase=2;
            }
        }
        Panel.Update();
        Draw();
    }
    private void Draw()
    {
        var p=_game.Platform;
        Panel.Draw(p.TopScreen);
        _info.ScrollX=-(_frames>>2);
        _info.ScrollY=_frames>>2;
        _info.Draw(p.BottomScreen);
        VsSceneArt.Draw(_bank,0x8A1000,128,0,p.BottomScreen);
        if(!_next) return;
        int x=-(32*_slide);
        _bg.DrawAt(p.BottomScreen,0,-24*_slide);
        for(int i=0;i<3;i++)
        {
            int y=i==0?80:i==1?112:136;
            int cx=128+x;
            VsSceneArt.Draw(_bank,0x8A1001+i,cx,y,p.BottomScreen);
            DrawValue(i,cx,y,p.BottomScreen);
            if(_records[i].New)
                VsSceneArt.Draw(_bank,0x8A1004,cx+(i==0?-96:-80),y,p.BottomScreen);
        }
        VsSceneArt.Draw(_buttons,0x510014,256,192,p.BottomScreen);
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
