using System.Buffers.Binary;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov00;

/// <summary>PassMark.cpp (overlay 0, PassMark_Create 0x02151570): the figure drawn with the stylus as a password.
///
/// <c>opening/pattern.bin</c>: +0 point count, +8 figure count, +0x10 extent, +0x14 the points (s16 x, y; x = -1 ends a
/// stroke), the figures (0x18 bytes each, see <see cref="StrokeRecognizer.Entry"/>), then one figure id per code.
/// <c>opening/PassMark.bin</c>: count, then {result, figure id} pairs.
///
/// The object's own task (0x02151B88) stays suspended here: the Opening feeds it (0x0214DEB0).</summary>
public sealed class PassMark
{
    private const int MaxDrawing = 0x400;                        // +0x3C
    private const int MaxPoints = 0x40, MaxStrokes = 8;          // the arguments of 0x021C201C / 0x021C2484
    private const int Tolerance = 2;                             // 0x02151AC0: parameters {0, 3, 2}
    private const int Threshold = 0xCCC;                         // 0x02151AC0: a score has to be above this

    private readonly StrokeRecognizer _recognizer;
    private readonly (int Result, int Id)[] _results;
    private readonly int[] _ids;
    private readonly List<(short X, short Y)> _drawing = [];     // +0x34, count +0x38
    private bool _done, _drawingNow;                             // +0x1094 bits 0 and 1

    /// <summary>+8: called with the result number of a recognised figure.</summary>
    public event Action<int>? Recognized;

    public PassMark(IAssetSource assets)
    {
        byte[] marks = assets.Read("opening/PassMark.bin"), data = assets.Read("opening/pattern.bin");
        int Int(byte[] d, int o) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o));
        short Short(int o) => BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(o));
        _results = new (int, int)[Int(marks, 0)];
        for (int i = 0; i < _results.Length; i++) _results[i] = (Int(marks, 4 + i * 8), Int(marks, 8 + i * 8));
        int points = Int(data, 0), figures = Int(data, 8);
        Points = new (short, short)[points];
        for (int i = 0; i < points; i++) Points[i] = (Short(0x14 + i * 4), Short(0x16 + i * 4));
        int at = 0x14 + points * 4;
        var entries = new StrokeRecognizer.Entry[figures];
        for (int i = 0; i < figures; i++, at += 0x18)
            entries[i] = new(Int(data, at) != 0, (uint)Int(data, at + 4), (ushort)Short(at + 8), Short(at + 0xA),
                Int(data, at + 0x10), (ushort)Short(at + 0x14), (ushort)Short(at + 0x16));
        Figures = entries;
        _ids = new int[figures];
        for (int i = 0; i < figures; i++) _ids[i] = Int(data, at + i * 4);
        _recognizer = new StrokeRecognizer(entries, Points, Int(data, 0x10), MaxPoints, MaxStrokes);
    }

    /// <summary>The stored figures and their points, for tests.</summary>
    public IReadOnlyList<StrokeRecognizer.Entry> Figures { get; }
    public (short X, short Y)[] Points { get; }

    /// <summary>The result a figure code stands for, or -1.</summary>
    public int ResultOf(int code)
    {
        foreach (var (result, id) in _results)
            if (code >= 0 && id == _ids[code]) return result;
        return -1;
    }

    /// <summary>FUN_021518C4: one sample of the stylus. Lifting it compares the figure; after that nothing more is taken
    /// until <see cref="Reset"/>, recognised or not.</summary>
    public void Feed(int x, int y, bool touching)
    {
        if (_done) return;
        if (touching)
        {
            _drawingNow = true;
            if (_drawing.Count < MaxDrawing) _drawing.Add(((short)x, (short)y));
            return;
        }
        if (!_drawingNow) return;
        _drawingNow = false;
        if (_drawing.Count < MaxDrawing) _drawing.Add((-1, -1));
        int result = ResultOf(Compare());
        _done = true;
        if (result != -1) Recognized?.Invoke(result);
    }

    /// <summary>0x02151AC0: the code of the figure that was drawn, or -1.</summary>
    private int Compare() =>
        _recognizer.Recognize(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_drawing), Tolerance) is { } best
        && best.Score > Threshold ? best.Entry.Code : -1;

    /// <summary>FUN_02151898.</summary>
    public void Reset()
    {
        _drawing.Clear();
        _done = _drawingNow = false;
    }
}
