namespace Jus.Game.Net;

/// <summary>
/// One player's input for one frame, with the fields of the original's 8-byte sync packet (0x0214CA20, built by
/// FUN_0208BB64): u16 pad word (FUN_0208BCC4) with the touch flag in bit 12, touch x, touch y. The receiving side's
/// devices read the pad as word &amp; 0xEFFF (0x0208A29C) and the pointer as x, y and bit 12 (0x0208A2C0). The packet's
/// first field, the low 16 bits of the frame counter, is carried by <see cref="RollbackSession"/>'s own packets.
/// </summary>
public readonly record struct NetInput(ushort Word, byte X, byte Y)
{
    public const int Size = 4;

    /// <summary>FUN_0208BB64: pad | touch &lt;&lt; 12, x, y.</summary>
    public static NetInput From(in InputState s) =>
        new((ushort)(((uint)s.Held & 0xEFFF) | (s.Touching ? 0x1000u : 0)), (byte)s.TouchX, (byte)s.TouchY);

    /// <summary>0x0208A29C.</summary>
    public PadButtons Pad => (PadButtons)(Word & 0xEFFFu);
    /// <summary>0x0208A2C0: (byte 3 &gt;&gt; 4) &amp; 1.</summary>
    public bool Touch => (Word & 0x1000) != 0;

    /// <summary>The device state after this input, given the state of the frame before.</summary>
    public InputState After(in InputState previous) => InputState.Next(previous, Pad, Touch, X, Y);

    public void Write(Span<byte> d)
    {
        d[0] = (byte)Word;
        d[1] = (byte)(Word >> 8);
        d[2] = X;
        d[3] = Y;
    }

    public static NetInput Read(ReadOnlySpan<byte> s) => new((ushort)(s[0] | s[1] << 8), s[2], s[3]);
}
