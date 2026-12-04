namespace Jus.Game.Engine;
public enum TouchDispatch { None,Focus,Activate }
/// <summary>ALWidget FUN_021B6FE4 and list FUN_021ADD64. Default +A5=0 (press);
/// +AA nonzero bypasses prior focus, otherwise the widget must have both focus bits.
/// A lock discards the edge, never queues it for the next unlocked frame.</summary>
public static class NativeTouch
{
    public static TouchDispatch Dispatch(InputState input,bool hit,bool focused,bool immediate=false,bool release=false,bool locked=false)
        =>locked||!hit||!input.TouchEdge(release)?TouchDispatch.None:
            immediate||focused?TouchDispatch.Activate:TouchDispatch.Focus;
}


// FUN_02060F50 stores a ring of 8-byte TPData records from ARM7 shared memory 027FFFAA/AC.
// This describes raw ADC samples; the host already supplies calibrated 256x192 coordinates.
public readonly record struct DsRawTouchSample(ushort X,ushort Y,bool PenDown,byte Validity)
{
    public static DsRawTouchSample Decode(ushort low,ushort high)
    {
        uint raw=(uint)low|((uint)high<<16);
        return new((ushort)(raw&0xfff),(ushort)((raw>>12)&0xfff),(raw&0x1000000)!=0,(byte)((raw>>25)&3));
    }
    public bool XValid=>(Validity&1)==0;
    public bool YValid=>(Validity&2)==0;
}
