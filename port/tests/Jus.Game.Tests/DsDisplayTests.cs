using Jus.Game.Engine;
namespace Jus.Game.Tests;
public sealed class DsDisplayTests
{
    [Fact]
    public void Win0PrecedesWin1AndObjectWindow()
    {
        var r=DsScanline.FromRegisters(0x1464,0x1464,0x2878,0x2878,
            0x2211,0x0408,true,true,0,0,0,true);
        Assert.Equal(DsLayers.Bg0|DsLayers.Obj,r.MaskAt(50,50,true).Layers);
        Assert.False(r.MaskAt(50,50,true).Effects);
        Assert.Equal(DsLayers.Bg1,r.MaskAt(110,110,true).Layers);
        Assert.True(r.MaskAt(110,110,true).Effects);
        Assert.Equal(DsLayers.Bg2,r.MaskAt(0,0,true).Layers);
        Assert.Equal(DsLayers.Bg3,r.MaskAt(0,0).Layers);
    }
    [Fact]
    public void RegisterWindowWrapAndClamp()
    {
        var w=new DsWindow(240,10,0,192);
        Assert.True(w.Contains(250,100));Assert.True(w.Contains(0,100));Assert.False(w.Contains(10,100));
        Assert.False(w.Contains(200,100));Assert.False(w.Contains(0,192));
        Assert.False(DsWindow.Clamped(300,0,40,192).Contains(255,0));
        Assert.False(new DsWindow(20,20,0,192).Contains(20,0));
    }
    [Fact]
    public void NativeFiveBitBlendSaturatesAndTruncates()
    {
        Assert.Equal(0xFF8C008Cu,DsDisplay.Color(0xFFFF0000,0xFF0000FF,DsBlendMode.Alpha,9,9,0));
        Assert.Equal(0xFF840000u,DsDisplay.Color(0xFFFF0000,0,DsBlendMode.Darken,0,0,8));
        Assert.Equal(0xFF7B7B7Bu,DsDisplay.Color(0xFF000000,0,DsBlendMode.Brighten,0,0,8));
        Assert.Equal(0xFFFFFFFFu,DsDisplay.Color(0xFF808080,0xFF808080,DsBlendMode.Alpha,31,31,0));
    }
    [Fact]
    public void AlphaUsesOnlyImmediateSecondPixelAndWindowMask()
    {
        var a=new DsSurface();a.Clear(0xFFFF0000);var b=new DsSurface();b.Clear(0xFF00FF00);
        var c=new DsSurface();c.Clear(0xFF0000FF);var output=new DsSurface();
        var r=DsScanline.Default with {Blend=DsBlendMode.Alpha,First=DsLayers.Obj,Second=DsLayers.Bg2,Eva=8,Evb=8};
        DsDisplay.Compose(output,[new(DsLayers.Obj,a),new(DsLayers.Bg1,b,1),new(DsLayers.Bg2,c,2)],0xFF000000,_=>r);
        Assert.Equal(0xFFFF0000u,output.Pixels[0]);
        r=r with{Window0=new DsWindow(0,32,0,32),Inside0=new(DsLayers.Obj|DsLayers.Bg2,true)};
        DsDisplay.Compose(output,[new(DsLayers.Obj,a),new(DsLayers.Bg1,b,1),new(DsLayers.Bg2,c,2)],0xFF000000,_=>r);
        Assert.Equal(0xFF7B007Bu,output.Pixels[0]);Assert.Equal(0xFFFF0000u,output.Pixels[32]);
    }
    [Fact]
    public void HblankWindowChangesEachScanlineWithoutLeaking()
    {
        var src=new DsSurface();src.Clear(0xFFFF0000);var dst=new DsSurface();dst.Clear(0xFF0000FF);
        DsDisplay.WindowedOverlay(dst,src,DsLayers.Obj,y=>DsScanline.Default with{
            Window0=DsWindow.Clamped(y,0,2,192),Inside0=new(DsLayers.Obj,false),Outside=new(0,false)});
        Assert.Equal(0xFFFF0000u,dst.Pixels[0]);Assert.Equal(0xFF0000FFu,dst.Pixels[2]);
        Assert.Equal(0xFF0000FFu,dst.Pixels[256]);Assert.Equal(0xFFFF0000u,dst.Pixels[257]);
    }
    [Fact]
    public void TransparentShiftedChildDoesNotMoveUnderlyingLayer()
    {
        var page=new DsSurface();page.Clear(0);page.Pixels[0]=0xFFFF0000;
        var dst=new DsSurface();dst.Clear(0xFF0000FF);
        DsDisplay.Overlay(dst,page,3,4);
        Assert.Equal(0xFFFF0000u,dst.Pixels[4*256+3]);
        Assert.Equal(0xFF0000FFu,dst.Pixels[4*256+4]);
        Assert.Equal(0xFF0000FFu,dst.Pixels[0]);
    }
    [Fact]
    public void TouchMasksAndFocusBeforeActivation()
    {
        var down=InputState.Next(default,0,true,60,100);
        var held=InputState.Next(down,0,true,80,110);
        var up=InputState.Next(held,0,false,0,0);
        Assert.Equal(0x10000u,down.TouchEvents);Assert.Equal(0u,held.TouchEvents);
        Assert.Equal(0x20000u,up.TouchEvents);Assert.Equal((80,110),(up.TouchX,up.TouchY));
        Assert.Equal(TouchDispatch.Focus,NativeTouch.Dispatch(down,true,false));
        Assert.Equal(TouchDispatch.Activate,NativeTouch.Dispatch(down,true,true));
        Assert.Equal(TouchDispatch.None,NativeTouch.Dispatch(held,true,true));
        Assert.Equal(TouchDispatch.None,NativeTouch.Dispatch(up,true,true));
        Assert.Equal(TouchDispatch.Activate,NativeTouch.Dispatch(up,true,true,release:true));
        Assert.Equal(TouchDispatch.None,NativeTouch.Dispatch(down,true,true,locked:true));
        Assert.Equal(TouchDispatch.Activate,NativeTouch.Dispatch(down,true,false,immediate:true));
    }
    [Fact]
    public void RawTouchRecordMatchesArm7SharedMemoryLayout()
    {
        uint raw=0x345u|(0x678u<<12)|(1u<<24)|(2u<<25);
        var t=DsRawTouchSample.Decode((ushort)raw,(ushort)(raw>>16));
        Assert.Equal(0x345,t.X);Assert.Equal(0x678,t.Y);Assert.True(t.PenDown);
        Assert.True(t.XValid);Assert.False(t.YValid);
    }
}
