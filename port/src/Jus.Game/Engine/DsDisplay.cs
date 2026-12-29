namespace Jus.Game.Engine;

/// <summary>DISPCNT window enables, WIN0H/V, WIN1H/V, WININ/WINOUT and BLDCNT/BLDALPHA/BLDY.
/// Coordinates are unsigned register bytes; right and bottom are exclusive and reversed ranges wrap.
/// Each scanline may override the latched register state (HBlank).</summary>
[Flags] public enum DsLayers : byte { Bg0=1,Bg1=2,Bg2=4,Bg3=8,Obj=16,Backdrop=32,All=63 }
public enum DsBlendMode { None,Alpha,Brighten,Darken }
public readonly record struct DsWindow(byte Left,byte Right,byte Top,byte Bottom)
{
    private static bool ContainsAxis(int p,int a,int b)=>a<b?p>=a&&p<b:a>b&&(p>=a||p<b);
    public bool Contains(int x,int y)=>ContainsAxis(x,Left,Right)&&ContainsAxis(y,Top,Bottom);
    // FUN_0215EE88 clamps native software window endpoints before register write.
    public static DsWindow Clamped(int x,int y,int width,int height)=>new(
        (byte)Math.Clamp(x,0,255),(byte)Math.Clamp(x+width,0,255),
        (byte)Math.Clamp(y,0,192),(byte)Math.Clamp(y+height,0,192));
}
public readonly record struct DsWindowMask(DsLayers Layers,bool Effects)
{
    public static DsWindowMask Unrestricted=>new(DsLayers.All,true);
}
public readonly record struct DsScanline(
    DsWindow? Window0,DsWindow? Window1,DsWindowMask Inside0,DsWindowMask Inside1,DsWindowMask Outside,
    DsBlendMode Blend,DsLayers First,DsLayers Second,int Eva,int Evb,int Evy)
{
    public static DsScanline Default=>new(null,null,DsWindowMask.Unrestricted,DsWindowMask.Unrestricted,
        DsWindowMask.Unrestricted,DsBlendMode.None,0,0,16,0,0);
    public bool ObjectWindowEnabled{get;init;}
    public DsWindowMask ObjectWindowMask{get;init;}
    public DsWindowMask MaskAt(int x,int y,bool objectWindow=false)=>Window0 is {} w0&&w0.Contains(x,y)?Inside0:
        Window1 is {} w1&&w1.Contains(x,y)?Inside1:ObjectWindowEnabled&&objectWindow?ObjectWindowMask:Outside;
    public static DsScanline FromRegisters(ushort win0h,ushort win0v,ushort win1h,ushort win1v,
        ushort winin,ushort winout,bool win0,bool win1,ushort bldcnt,ushort bldalpha,ushort bldy,bool objWin=false)
    {
        DsWindow W(ushort h,ushort v)=>new((byte)(h>>8),(byte)h,(byte)(v>>8),(byte)v);
        DsWindowMask M(int m)=>new((DsLayers)(m&31),(m&32)!=0);
        return new(win0?W(win0h,win0v):null,win1?W(win1h,win1v):null,M(winin),M(winin>>8),
            win0||win1||objWin?M(winout):DsWindowMask.Unrestricted,(DsBlendMode)((bldcnt>>6)&3),
            (DsLayers)(bldcnt&63),(DsLayers)((bldcnt>>8)&63),bldalpha&31,(bldalpha>>8)&31,bldy&31){ObjectWindowEnabled=objWin,ObjectWindowMask=M(winout>>8)};
    }
}
/// <summary>An offscreen 256×192 layer; 0 = nothing drawn (every colour has alpha 0xFF). It lives where the game is drawn: on the
/// graphics card when the thread has <see cref="NewTarget"/>, else in memory. Working memory, so no part of a scene's state.</summary>
[Net.SharedInSnapshots]
public sealed class DsSurface : IScreen
{
    /// <summary>Makes layers on the graphics card; set by the host on the thread that draws.</summary>
    [ThreadStatic] public static Func<IDrawTarget>? NewTarget;
    private readonly uint[]? _pixels;
    public IDrawTarget? Target{get;}
    public DsSurface()
    {
        Target=NewTarget?.Invoke();
        if(Target is null)_pixels=new uint[IScreen.Width*IScreen.Height];
    }
    public Span<uint> Pixels=>_pixels??throw new NotSupportedException("the layer is on the graphics card");
    public int Brightness{get;set;}
    public void Clear(uint bgra)=>Gfx.Fill(this,0,0,IScreen.Width,IScreen.Height,bgra);
    /// <summary>Debug texts are left out of layers.</summary>
    public void DrawText(int x,int y,string text,uint bgra=0xFFFFFFFF){}
}
public readonly record struct DsLayer(DsLayers Kind,DsSurface Surface,int Priority=0,int OffsetX=0,int OffsetY=0,bool SemiTransparent=false);
public static class DsDisplay
{
    /// <summary>Hardware BGR555 arithmetic: truncate each coefficient to 16, operate in 5-bit channels.</summary>
    public static uint Color(uint a,uint b,DsBlendMode mode,int eva,int evb,int evy)
    {
        eva=Math.Clamp(eva,0,16);evb=Math.Clamp(evb,0,16);evy=Math.Clamp(evy,0,16);
        int Ch(int shift)
        {
            int x=(int)(a>>shift&255)>>3,y=(int)(b>>shift&255)>>3;
            int n=mode switch{DsBlendMode.Alpha=>Math.Min(31,(x*eva+y*evb)>>4),
                DsBlendMode.Brighten=>x+((31-x)*evy>>4),DsBlendMode.Darken=>x-(x*evy>>4),_=>x};
            return (n<<3)|(n>>2);
        }
        return mode==DsBlendMode.None?a:0xFF000000u|(uint)(Ch(16)<<16|Ch(8)<<8|Ch(0));
    }
    /// <summary>Resolve visible top and immediate next pixel (not the next eligible blend target).
    /// OBJ is in front of BG at equal priority, BG0 before BG1. Alpha=0 means transparent.</summary>
    public static void Compose(IScreen output,IEnumerable<DsLayer> layers,uint backdrop,Func<int,DsScanline> registers,DsSurface? objectWindow=null)
    {
        var ordered=layers.OrderBy(l=>l.Priority).ThenBy(l=>l.Kind==DsLayers.Obj?0:(int)l.Kind).ToArray();
        var dst=output.Pixels;
        for(int y=0;y<192;y++)
        {
            var r=registers(y);
            for(int x=0;x<256;x++)
            {
                var m=r.MaskAt(x,y,objectWindow is not null&&(objectWindow.Pixels[y*256+x]>>24)!=0);uint first=backdrop,second=backdrop;
                DsLayers f=DsLayers.Backdrop,s=DsLayers.Backdrop;bool semi=false;
                foreach(var l in ordered)
                {
                    if((m.Layers&l.Kind)==0)continue;
                    int sx=x-l.OffsetX,sy=y-l.OffsetY;
                    if((uint)sx>=256||(uint)sy>=192)continue;
                    uint c=l.Surface.Pixels[sy*256+sx];if((c>>24)==0)continue;
                    if(f==DsLayers.Backdrop){first=c;f=l.Kind;semi=l.SemiTransparent;}
                    else{second=c;s=l.Kind;break;}
                }
                var mode=r.Blend;
                bool forcedAlpha=semi&&(r.Second&s)!=0;
                if(forcedAlpha)mode=DsBlendMode.Alpha;
                if(m.Effects&&((r.First&f)!=0||forcedAlpha)&&
                    (mode!=DsBlendMode.Alpha||(r.Second&s)!=0))
                    first=Color(first,second,mode,r.Eva,r.Evb,r.Evy);
                dst[y*256+x]=first;
            }
        }
    }
    /// <summary>Apply brightness to an already resolved layer group. Caller must draw excluded layers later.</summary>
    public static void DimGroup(IScreen screen,int amount,DsWindow? w0=null,DsWindow? w1=null)
    {
        if(amount>0)Gfx.Shade(screen,Gfx.BlendLut(-amount),false,w0 is null&&w1 is null?default:Gfx.Windows(w0,w1));
    }
    public static void WindowedOverlay(IScreen dst,IScreen source,DsLayers layer,Func<int,DsScanline> registers)
    {
        var src=source.Pixels;var output=dst.Pixels;
        for(int y=0;y<192;y++)
        {
            var r=registers(y);
            for(int x=0;x<256;x++)
            {
                uint c=src[y*256+x];
                if((r.MaskAt(x,y).Layers&layer)!=0&&(c>>24)!=0)output[y*256+x]=c;
            }
        }
    }
    public static void Overlay(IScreen dst,DsSurface source,int x,int y)
    {
        Gfx.MergeRect(dst,source,-x,-y,IScreen.Width-x,IScreen.Height-y,MergeMode.Over,x,y);
    }
}
