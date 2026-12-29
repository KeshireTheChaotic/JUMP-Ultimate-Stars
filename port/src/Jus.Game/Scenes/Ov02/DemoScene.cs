using System.Buffers.Binary;
using System.Text;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov02;

/// <summary>Demo.cpp, ov02 0x02157220 / 0x02157988. MDF has independent command streams for the two engines.
/// Resource loads, motion, waits and layer changes are evaluated at runtime, not converted into screenshots.
/// Reviewed against the original 2026-12-29. Command table 0x0215C664: 0 load 0x0215818C, 1 show 0x0215898C, 2 move
/// 0x02158BC4, 3 unload 0x0215906C, 4 scale 0x021591B8, 5 fade / shake 0x02159358, 6 wait 0x021595B0, 7 / 8 nothing, 9 / 11
/// captions 0x02159624 / 0x02159924 (no demo file uses them), 10 motion 0x02159854, 12 sound 0x02159A34, 13 music 0x02159AC0,
/// 15 layer set-up 0x02159B44. A finished track stops completely, its asynchronous effects included.</summary>
public sealed class MdfPlayer
{
    public static readonly string[] Names = ("opening db op na sk jj hh yh yo rk bc bl bu dg bb kk gt tr pj ds to es sd dn ig mr nn hk ss kn oj ct hs rb tc mo is nb cb tz nk tl space_00 space_01 galaxy_00 galaxy_01 blackhole_00 blackhole_01 quiz world_00 world_01 world_02 world_03").Split(' ');
    private readonly JusGame _game;
    private readonly ResourceManager _res;
    private readonly string[] _textures;
    private readonly Dictionary<string,DsigImage> _images = [];
    private readonly Dictionary<string,AltmMap> _maps = [];
    private readonly Dictionary<(string,int),(DstxBank,AlmtMotionSet)> _banks = [];
    private readonly Track[] _tracks;
    private int _frame,_loads;
    // ov02 work +0xA88 bit 0: only opcode 13 owns the primary BGM.
    public bool MusicActive { get; private set; }
    public int Frame=>_frame;
    public bool Finished=>_tracks.All(t=>t.Done);
    public int VisibleCount=>_tracks.Sum(t=>t.Slots.Count(s=>s?.Visible==true));
    public int[] CommandCounts=>_tracks.Select(t=>t.Commands.Length).ToArray();
    public int[] Positions=>_tracks.Select(t=>t.Pc).ToArray();
    private sealed class Track(byte[][] commands)
    {
        public readonly byte[][] Commands=commands;
        public readonly Slot?[] Slots=new Slot?[14];
        public readonly int[] Priority=[0,1,2,3];
        public int Pc,Wait,Shake,ShakeX,ShakeY,ShakeMask,ShakeRangeX,ShakeRangeY,FadeCounter,FadeShift,FadeEffect,FadeMask,Brightness;
        public bool FadeDone=true,FadeAsync,ShakeAsync;
        public int EffectBarrier=-1;
        public Slot? MotionBarrier,ScaleBarrier;
        public SpriteActor? Barrier;
        public bool Done=>Pc>=Commands.Length && Wait<=0 && Barrier==null && EffectBarrier<0 && MotionBarrier==null && ScaleBarrier==null;
    }
    private sealed class Slot
    {
        public TileBackground? Bg;
        public SpriteActor? Sprite;
        public int Base,Layer,Priority,Width,Height,OriginY,Order;
        public bool Visible,DoubleMove,Wrap;
        public int CanonicalX,CanonicalY,StoredScale=100;
        public int X,Y,TargetX,TargetY,Scale=100,TargetScale=100; // coordinates 20.12, scale u16 percent
        public int Move,Zoom;
        public void MoveStep()
        {
            X+=PositionDelta(X,TargetX,Move,DoubleMove);Y+=PositionDelta(Y,TargetY,Move,DoubleMove);
            if(--Move==0){CanonicalX=TargetX<<12;CanonicalY=TargetY<<12;}
        }
        public void ScaleStep()
        {
            Scale=(ushort)(Scale+ScaleDelta(Scale,TargetScale,Zoom));Zoom--;
        }
    }
    // FUN_0207387C plus 02073B58..02073E68: actual blend levels on selected display layers.
    public static int EffectLevel(int effect,int level)=>effect switch
    {
        0=>16-level,1=>level,2=>level-16,3=>-level,4=>(level-16)>>1,5=>(-level)>>1,6=>(level>>1)-16,
        _=>throw new ArgumentOutOfRangeException(nameof(effect))
    };
    private static bool FadeStep(Track t)
    {
        if(t.FadeDone)return true;
        t.FadeCounter=(ushort)(t.FadeCounter+4);
        int level=t.FadeCounter>>t.FadeShift;
        if(level>=16){level=16;t.FadeDone=true;}
        t.Brightness=EffectLevel(t.FadeEffect,level);return false;
    }
    private bool ShakeStep(Track t)
    {
        t.ShakeX=t.ShakeRangeX==0?0:(int)(_game.BattleRandom.Next()%(uint)t.ShakeRangeX);
        t.ShakeY=t.ShakeRangeY==0?0:(int)(_game.BattleRandom.Next()%(uint)t.ShakeRangeY);
        if(--t.Shake<=0){t.ShakeX=t.ShakeY=0;return true;}
        return false;
    }
    // 02158E64 / 02159DB4: native signed quotient/remainder, half ties truncate.
    public static int PositionDelta(int current,int target,int remaining,bool doubleMove=false)
    {
        int n=unchecked((target<<12)-current);if(doubleMove&&remaining>0)n=unchecked(n*2);
        if(remaining==0)return n;
        int r=(n/4096)%remaining,v=n/remaining;
        if(Math.Abs(r)>(remaining>>1))v=unchecked(((v+(n>0?4096:-4096))/4096)<<16)>>4;
        return v;
    }
    public static int ScaleDelta(int current,int target,int remaining)
    {
        int n=(short)(target-current);
        if(remaining==0)return n;
        int q=n/remaining,r=n%remaining;
        return Math.Abs(r)>(remaining>>1)?q+(n>0?1:-1):q;
    }
    /// <summary>02159DB4: percent / 100.0f * 4096.0f as an integer = the node's 20.12 scale.</summary>
    public static int NodeScale(int percent)=>(int)((ushort)percent/100f*4096f);
    /// <summary>What is drawn on a track's screen, from back to front: slot and layer (0 = sprites).</summary>
    public (int Slot,int Layer)[] DrawOrder(int track)
    {
        var t=_tracks[track];
        return [..Visible(t).Select(s=>(Array.IndexOf(t.Slots,s),s.Bg==null?0:s.Layer))];
    }
    private static int U16(byte[] b,int o)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o));
    private static int S16(byte[] b,int o)=>BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(o));
    private static int I32(byte[] b,int o)=>BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o));
    private static string Name(byte[] b,int start,int length)
    {
        var s=b.AsSpan(start,length);int z=s.IndexOf((byte)0);
        return Encoding.ASCII.GetString(z<0?s:s[..z]);
    }
    private static string PathFor(string n)=>n.StartsWith("demo/",StringComparison.OrdinalIgnoreCase)?n:"demo/"+n;
    public MdfPlayer(JusGame game,int id)
    {
        if((uint)id>=Names.Length)throw new ArgumentOutOfRangeException(nameof(id));
        _game=game;_res=new(game.Platform.Assets);_res.Mount("demo/demo.aar");
        var data=_res.Read("demo/"+Names[id]+".mdf");
        int count=U16(data,0),end=U16(data,8),start=U16(data,10),p=12;
        if(count!=2||start<12||end>data.Length||start>end)throw new InvalidDataException("MDF track header");
        _textures=new string[data[4]];
        for(int i=0;i<_textures.Length;i++){int len=data[p++];_textures[i]=PathFor(Name(data,p,len));p+=len;}
        if(p>start)throw new InvalidDataException("MDF texture table");
        p=start;_tracks=new Track[count];
        for(int i=0;i<count;i++)
        {
            int size=I32(data,p),n=U16(data,p+4),q=p+U16(data,p+6);
            if(size<8||p+size>end||q<p+8||q>p+size)throw new InvalidDataException("MDF track extent");
            var cmds=new byte[n][];
            for(int j=0;j<n;j++)
            {
                int len=U16(data,q+2);
                if(len<4||q+len>p+size)throw new InvalidDataException("MDF command extent");
                cmds[j]=data.AsSpan(q,len).ToArray();q+=len;
            }
            if(q!=p+size)throw new InvalidDataException("MDF track command count");
            _tracks[i]=new(cmds);p+=size;
        }
        if(p!=end)throw new InvalidDataException("MDF track table");
    }
    private void Load(Track t,byte[] c)
    {
        int i=c[4];string n=PathFor(Name(c,20,c.Length-20));var s=new Slot();
        if(i<4)
        {
            string tex=_textures[c[15]];
            if(!_images.TryGetValue(tex,out var img))_images[tex]=img=DsigImage.Load(_res,tex);
            if(!_maps.TryGetValue(n,out var map))_maps[n]=map=AltmMap.Load(_res,n);
            s.Bg=new TileBackground(img,map);s.Width=U16(c,6);s.Height=U16(c,8);
            s.Priority=c[11];s.OriginY=c[13];s.Layer=c[14];t.Priority[s.Layer]=s.Priority;
        }
        else
        {
            s.Base=I32(c,16)&0xffffff;
            if(!_banks.TryGetValue((n,s.Base),out var bank))
            {
                var a=_res.Mount(n);
                try{_banks[(n,s.Base)]=bank=VsSceneArt.Bank(_res,s.Base);}
                finally{_res.Unmount(a);}
            }
            s.Sprite=new SpriteActor(bank.Item1,bank.Item2,s.Base+c[12]);
            s.Priority=c[11];                                                // DrawPrio {0x20,0x60,0xA0,0xE0} << 12 (0x0215B08B)
        }
        s.Order=_loads++;
        t.Slots[i]=s;
    }
    private void Command(Track t,byte[] c)
    {
        int op=c[0],i=c[4];Slot? s=i<14?t.Slots[i]:null;
        switch(op)
        {
            case 0:Load(t,c);break;
            case 1:
                if(s!=null)
                {
                    s.X=s.CanonicalX=S16(c,6)<<12;s.Y=s.CanonicalY=S16(c,8)<<12;s.Visible=true;
                    if(s.Bg!=null){s.StoredScale=s.Scale=100;if(t.Pc<t.Commands.Length&&t.Commands[t.Pc][0]==4)s.StoredScale=s.Scale=U16(t.Commands[t.Pc],8);s.Wrap=(c[5]&2)!=0;}
                }
                if((c[5]&1)!=0 && t.Pc<t.Commands.Length)Command(t,t.Commands[t.Pc++]);
                break;
            case 2:
                if(s!=null)
                {
                    s.X=s.CanonicalX;s.Y=s.CanonicalY;s.TargetX=S16(c,6);s.TargetY=S16(c,8);
                    s.Move=Math.Max(1,S16(c,10));s.DoubleMove=(c[5]&1)!=0;
                    if((c[5]&2)!=0){s.MoveStep();if(s.Move>0)t.MotionBarrier=s;}
                }
                break;
            case 3:t.Slots[i]=null;break;
            case 4:
                if(s!=null)
                {
                    s.Scale=s.StoredScale;s.TargetScale=U16(c,8);s.Zoom=S16(c,6);
                    s.ScaleStep();s.StoredScale=s.Scale;
                    if((c[5]&1)!=0&&s.Zoom>0)t.ScaleBarrier=s;
                }
                break;
            case 5:
                if(c[6]<7)
                {
                    t.FadeEffect=c[6];t.FadeShift=c[4];t.FadeCounter=0;t.FadeDone=false;t.FadeMask=c[7]&31;
                    t.Brightness=EffectLevel(t.FadeEffect,0);
                    if((c[7]&32)!=0)t.EffectBarrier=0;else t.FadeAsync=true;
                }
                else
                {
                    t.Shake=S16(c,4);int idx=c[8];
                    t.ShakeRangeX=new[]{2,4,6,0}[idx];t.ShakeRangeY=new[]{4,8,12,0}[idx];t.ShakeMask=c[9];
                    if((c[7]&32)!=0)t.EffectBarrier=1;else t.ShakeAsync=true;
                }
                break;
            case 6:t.Wait=Math.Max(1,S16(c,4)-1);break;
            case 10:
                if(s?.Sprite is { } actor)
                {
                    actor.SetMotion(s.Base+c[5]);
                    if((c[6]&1)!=0)t.Barrier=actor;
                }
                break;
            case 12:
                switch(i){case 0:_game.Platform.Sound.PlayAuxiliarySequence(55);break;case 1:_game.Platform.Sound.PlayEffect(125,0);break;case 2:_game.Platform.Sound.PlayEffect(125,1);break;case 3:_game.Platform.Sound.PlayEffect(125,2);break;}
                break;
            case 13:
                // FUN_02159AC0: stop/fade clears work +0xA88 bit 0.
                // A new sequence replaces the old primary BGM; auxiliary effects do not own it.
                if(i==6){_game.Platform.Sound.FadeOutMusic(c[5]);MusicActive=false;}
                else if(i<6)
                {
                    if(MusicActive)_game.Platform.Sound.FadeOutMusic(0);
                    _game.PlayMusic(12+i,c[5]);MusicActive=true;
                }
                break;
            case 15:
                // 0x02159B44, per layer BG1-BG3 {tile memory in KB (layer vfunc 0x90 0x0203DAE0), map width, map height, 4 / 8
                // bits per pixel}: memory layout and format only. The layer priority comes from the load command (+0xB).
                break;
            default:throw new InvalidDataException($"Unsupported MDF opcode {op} at track command {t.Pc-1}");
        }
    }
    public event Action<int,int,int>? Dispatched;
    private void Dispatch(Track t,int track)
    {
        Dispatched?.Invoke(track,t.Pc,_frame-1);Command(t,t.Commands[t.Pc++]);
    }
    public void Step()
    {
        _frame++;
        for(int index=0;index<_tracks.Length;index++)
        {
            var t=_tracks[index];if(t.Done)continue;
            // 02157988: callback (if installed), then async fade/shake/transforms.
            // Even when a callback finishes, do not dispatch next command until next tick.
            if(t.Wait>0)t.Wait--;
            else if(t.Barrier!=null){if(t.Barrier.Ended)t.Barrier=null;}
            else if(t.EffectBarrier>=0)
            {
                if(t.EffectBarrier==0?FadeStep(t):ShakeStep(t))t.EffectBarrier=-1;
            }
            else if(t.MotionBarrier is {} moving)
            {
                moving.MoveStep();if(moving.Move<=0)t.MotionBarrier=null;
            }
            else if(t.ScaleBarrier is {} scaling)
            {
                scaling.ScaleStep();scaling.StoredScale=scaling.Scale;if(scaling.Zoom<=0)t.ScaleBarrier=null;
            }
            else
            {
                while(!t.Done&&t.Wait<=0&&t.Barrier==null&&t.EffectBarrier<0&&t.MotionBarrier==null&&t.ScaleBarrier==null)
                    Dispatch(t,index);
            }
            if(t.FadeAsync&&FadeStep(t))t.FadeAsync=false;
            if(t.ShakeAsync&&ShakeStep(t))t.ShakeAsync=false;
            foreach(var s in t.Slots)
            {
                if(s==null)continue;
                if(s.Move>0&&s!=t.MotionBarrier)s.MoveStep();
                if(s.Zoom>0&&s!=t.ScaleBarrier)s.ScaleStep();
            }
        }
        Animate();
    }
    /// <summary>The sprites' own motions: the engine runs them whether or not the interpreter does.</summary>
    public void Animate(){foreach(var t in _tracks)foreach(var s in t.Slots)s?.Sprite?.Update();}
    /// <summary>FUN_02157DC0: only an active opcode-13 BGM gets the 8-frame cleanup fade.
    /// An authored fade must not be replaced by an unconditional immediate stop.</summary>
    public void Cleanup()
    {
        if(MusicActive){_game.Platform.Sound.FadeOutMusic(8);MusicActive=false;}
        foreach(var t in _tracks)Array.Clear(t.Slots);
        _images.Clear();_maps.Clear();_banks.Clear();
    }
    public void Draw(bool brightness=true)
    {
        DrawTrack(_tracks[0],_game.Platform.TopScreen,brightness);
        DrawTrack(_tracks[1],_game.Platform.BottomScreen,brightness);
    }
    private readonly DsSurface _layer=new();
    // DS BGR555 brightness increase/decrease (BLDCNT selected first targets).
    public static uint Brighten(uint color,int level)
    {
        int Channel(int shift)
        {
            int v=(int)(color>>shift&255)>>3;
            v=level>=0?v+((31-v)*level>>4):v-(v*-level>>4);
            return v<<3|v>>2;
        }
        return 0xff000000u|(uint)(Channel(16)<<16|Channel(8)<<8|Channel(0));
    }
    /// <summary>Back to front: priority, then at equal priority BG3..BG1 below the sprites, the sprite loaded last in front.</summary>
    private static IEnumerable<Slot> Visible(Track t)=>t.Slots.OfType<Slot>().Where(s=>s.Visible)
        .OrderByDescending(s=>s.Bg!=null?t.Priority[s.Layer]:s.Priority).ThenBy(s=>s.Bg==null?1:0).ThenByDescending(s=>s.Layer).ThenBy(s=>s.Order);
    private void DrawTrack(Track t,IScreen screen,bool brightness)
    {
        screen.Clear(0xff000000);
        if(brightness)screen.Brightness=0;
        foreach(var s in Visible(t))
        {
            int mask=s.Sprite!=null?16:1<<Array.IndexOf(t.Slots,s);
            int shakeX=(t.ShakeMask&mask)!=0?t.ShakeX:0,shakeY=(t.ShakeMask&mask)!=0?t.ShakeY:0;
            bool blend=t.Brightness!=0&&(t.FadeMask&(s.Sprite!=null?16:1<<s.Layer))!=0;
            IScreen target=blend?_layer:screen;if(blend)_layer.Clear(0);
            int x=(s.X>>12)+shakeX,y=(s.Y>>12)+shakeY;
            if(s.Sprite!=null){s.Sprite.X=x;s.Sprite.Y=y;s.Sprite.Scale=1;s.Sprite.Draw(target);}
            else if(s.Bg!=null&&s.Scale>0)
            {
                // FUN_0204781C: the shake is the parent node's offset, the centre is (width / 2, +0xD + height / 2) (vfunc 0x124)
                int posX=s.X+(shakeX<<12),posY=s.Y+(shakeY<<12),centreX=s.Width/2,centreY=s.OriginY+s.Height/2;
                if(s.Scale==100&&!s.Wrap)s.Bg.DrawAt(target,-(((centreX<<12)-posX)/0x1000),-(((centreY<<12)-posY)/0x1000));
                else
                {
                    var r=JGalaxyWarp.Registers(posX,posY,centreX<<12,centreY<<12,NodeScale(s.Scale));
                    s.Bg.DrawAffine(target,r.RefX,r.RefY,r.Pa,r.Pb,r.Pc,r.Pd,s.Wrap);
                }
            }
            if(blend)
            {
                Gfx.Shade(_layer,Gfx.BlendLut(t.Brightness));
                Gfx.Merge(screen,_layer);
            }
        }
    }

}

/// <summary>Scene 14 wrapper: skips only previously seen demos; mark seen on completion (0x020713F0).</summary>
public sealed class DemoScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly int _id;
    private readonly bool _embedded;
    private int _phase;
    public MdfPlayer Player{get;}
    public bool Finished{get;private set;}
    private int Offset=>0xA1C+(_id>>5)*4;
    private uint Mask=>1u<<(_id&31);
    public bool Seen=>(BinaryPrimitives.ReadUInt32LittleEndian(_game.Globals.Save.Image.Data.AsSpan(Offset))&Mask)!=0;
    public DemoScene(JusGame game,int id,bool embedded=false)
    {
        _game=game;_id=id;_embedded=embedded;Player=new(game,id);
        _game.Fade.Start(FadeKind.FromBlack,1);
    }
    public void Update()
    {
        if(Finished)return;
        if(_phase==0){Player.Draw(false);if(_game.Fade.Step())_phase=1;return;}
        if(_phase==1)
        {
            Player.Step();Player.Draw();
            var input=_game.Platform.Input;
            if(Player.Finished||Seen&&((input.Trigger&PadButtons.Start)!=0||input.TouchTrigger))
            {_game.Fade.Start(FadeKind.ToBlack,1);_phase=2;}
            return;
        }
        Player.Animate();Player.Draw(false);
        if(!_game.Fade.Step())return;
        if(!Seen)
        {
            var save=_game.Globals.Save;var b=save.Image.Data.AsSpan(Offset);
            BinaryPrimitives.WriteUInt32LittleEndian(b,BinaryPrimitives.ReadUInt32LittleEndian(b)|Mask);
            save.Dirty.Add((Offset,4));save.AutoSaveRequested=true;
        }
        Player.Cleanup();if(!_embedded)_game.Globals.Director.ExitCode=0;Finished=true;
    }
}

