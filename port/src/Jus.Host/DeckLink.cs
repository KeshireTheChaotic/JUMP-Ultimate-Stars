using System.Buffers.Binary;
using System.IO.Compression;
using Jus.Game;

namespace Jus.Host;

/// <summary>One outstanding screen at a time. Big-endian compressed size + zlib of XOR
/// against the last RGB565 frame (first frame against black). A new connection resets both ends.</summary>
internal sealed class DeckEncoder
{
    private readonly ushort[] _previous = new ushort[IScreen.Width * IScreen.Height];
    private readonly byte[] _delta = new byte[IScreen.Width * IScreen.Height * 2];
    public byte[] Encode(ReadOnlySpan<uint> pixels)
    {
        if (pixels.Length != _previous.Length) throw new ArgumentException("Expected one touch screen");
        for (int i = 0; i < pixels.Length; i++)
        {
            uint p = pixels[i];
            ushort rgb = (ushort)((p >> 8 & 0xF800) | (p >> 5 & 0x7E0) | (p >> 3 & 31));
            BinaryPrimitives.WriteUInt16BigEndian(_delta.AsSpan(i * 2), (ushort)(_previous[i] ^ rgb));
            _previous[i] = rgb;
        }
        using var buffer = new MemoryStream();
        buffer.Position = 4;
        using (var z = new ZLibStream(buffer, CompressionLevel.Fastest, true)) z.Write(_delta);
        byte[] frame = buffer.ToArray();
        BinaryPrimitives.WriteInt32BigEndian(frame, frame.Length - 4);
        return frame;
    }
}

/// <summary>Three-byte reports: state, x, y. Keep brief press/release pairs even between game ticks.</summary>
internal sealed class DeckTouch
{
    private readonly Queue<(bool, int, int)> _edges = [];
    private (bool Down, int X, int Y) _last;
    private bool _ignore;
    public void Receive(byte state, byte x, byte y)
    {
        if (state > 1 || y >= IScreen.Height) throw new InvalidDataException("Invalid touch report");
        lock (_edges)
        {
            if (_ignore) { _ignore = state != 0; return; }
            if (_edges.Count >= 16) throw new InvalidDataException("Touch queue full");
            if (_last.Down != (state != 0)) _edges.Enqueue((state != 0, x, y));
            _last = (state != 0, x, y);
        }
    }

    public (bool Down, int X, int Y) Take(bool active)
    {
        lock (_edges)
        {
            if (!active) { _ignore |= _last.Down; _last = default; _edges.Clear(); }
            return _edges.TryDequeue(out var e) ? e : _last;
        }
    }
}
