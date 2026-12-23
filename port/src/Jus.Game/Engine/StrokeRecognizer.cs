namespace Jus.Game.Engine;

/// <summary>The stroke recognizer of overlay 12 (0x021C167C–0x021C2488), which compares a drawn figure with stored ones.
///
/// A pattern is a list of points in screen pixels; x = -1 ends a stroke. For every point the features are the length and
/// angle of the line that leads to it and that line's share of the stroke (0x021C167C). A drawn figure is first
/// reduced to its corners (method 3, 0x021C2488), then compared with each stored figure of the same number of strokes by
/// walking both outlines together (0x021C20CC). Neither side is moved or scaled with "normalize" 0, the only value the
/// game passes, so the place on the screen counts too. The other reduction methods (0x021C2A8C, 0x021C2958, 0x021C2744)
/// have no caller with other parameters here and are not translated.</summary>
public sealed class StrokeRecognizer
{
    /// <summary>The fixed-point helpers of the main program that the recognizer uses.</summary>
    public static class Fx
    {
        /// <summary>FUN_02050DB0: a·b in 20.12, rounded.</summary>
        public static int Mul(int a, int b) => (int)(((long)a * b + 0x800) >> 12);

        /// <summary>FUN_02050970 (divider set up by FUN_02050800, read by FUN_020508A0): a / b in 20.12, rounded.</summary>
        public static int Div(int a, int b) => b == 0 ? 0 : (int)((((long)a << 32) / b + 0x80000) >> 20);

        /// <summary>FUN_02050904: the square root of a 20.12 number, rounded; 0 for v ≤ 0.</summary>
        public static int Sqrt(int v)
        {
            if (v < 1) return 0;
            ulong n = (ulong)v << 32, root = (ulong)Math.Sqrt(n);
            while (root * root > n) root--;
            while ((root + 1) * (root + 1) <= n) root++;
            return (int)((root + 0x200) >> 10);
        }

        /// <summary>Entry <paramref name="i"/> (0..128) of the table 0x02091CAC: atan(i / 128) as a 16-bit angle.</summary>
        public static int AtanEntry(int i) => (int)Math.Floor(Math.Atan(i / 128.0) * 32768 / Math.PI + 0.5);

        /// <summary>FUN_02050BAC(y, x): the angle of (x, y), 0x10000 to the full turn.</summary>
        public static ushort Atan2(int y, int x)
        {
            if (y == 0) return (ushort)(x < 0 ? 0x8000 : 0);
            int ax = Math.Abs(x), ay = Math.Abs(y);
            if (x == 0) return (ushort)(y > 0 ? 0x4000 : 0xC000);
            int angle = ax == ay ? 0x2000
                : ax > ay ? AtanEntry(Div(ay, ax) >> 5)
                : 0x4000 - AtanEntry(Div(ax, ay) >> 5);
            if (x < 0) angle = 0x8000 - angle;
            return (ushort)(y > 0 ? angle : -angle);
        }
    }

    /// <summary>A stored figure's record in the data file (0x18 bytes).</summary>
    public readonly record struct Entry(bool Enabled, uint Kind, ushort Code, short Correction, int FirstPoint, int PointCount, int StrokeCount);

    /// <summary>The 0x38-byte pattern structure. All arrays are indexed from <see cref="Base"/> / <see cref="StrokeBase"/>:
    /// the stored figures share one set of arrays (0x021C1DFC).</summary>
    private sealed class Pattern(int points, int strokes)
    {
        public int Base, StrokeBase;
        public int StrokeCount;                                  // +0
        public int PointCount;                                   // +2
        public (short X, short Y)[] Points = new (short, short)[points];   // +4
        public int[] Start = new int[strokes];                   // +8
        public int[] Size = new int[strokes];                    // +0xC
        public int[] LineLength = new int[points];               // +0x10
        public short[] LineShare = new short[points];            // +0x14
        public ushort[] LineAngle = new ushort[points];          // +0x18
        public int[] StrokeLength = new int[strokes];            // +0x1C
        public short[] StrokeShare = new short[strokes];         // +0x20
        public int Total;                                        // +0x24
        public int Left, Top, Right, Bottom;                     // +0x2C..+0x32
        public int Extent;                                       // +0x34
        public Entry Record;

        public Pattern Share(int first, int stroke) => new(0, 0)
        {
            Base = first, StrokeBase = stroke, Points = Points, Start = Start, Size = Size, LineLength = LineLength,
            LineShare = LineShare, LineAngle = LineAngle, StrokeLength = StrokeLength, StrokeShare = StrokeShare,
        };

        /// <summary>0x021C167C: the features from the points.</summary>
        public void Measure()
        {
            Total = 0;
            Left = Top = 0x200;
            Right = Bottom = -0x200;
            var p = Points.AsSpan(Base);
            int count = PointCount;
            int px, py;                                          // the previous point; before the first one, its mirror image
            if (count < 2 || p[1].X == -1) (px, py) = p[0];
            else (px, py) = ((short)(p[0].X * 2 - p[1].X), (short)(p[0].Y * 2 - p[1].Y));
            bool first = true;
            int stroke = StrokeBase, size = 0, length = 0;
            int left = 0, top = 0, right = 0, bottom = 0;
            for (int i = 0; i < count; i++)
            {
                int line;
                ushort angle;
                var (x, y) = p[i];
                if (x == -1)
                {
                    if (length == 0) length = 1;
                    StrokeLength[stroke] = length;
                    Size[stroke] = size;
                    if (i + 1 < count)                           // the way to the next stroke
                    {
                        var next = p[i + 1];
                        int dx = px - next.X, dy = py - next.Y;
                        line = Math.Max(1, Fx.Sqrt((dx * dx + dy * dy) * 0x1000));
                        angle = Fx.Atan2(next.Y - py, next.X - px);
                    }
                    else
                    {
                        line = 0;
                        angle = i < 2 || p[i - 2].X != -1 || p[i - 1].X != -1 ? (ushort)0 : Fx.Atan2(p[i - 1].Y - p[i - 2].Y, 0);
                    }
                    Left = Math.Min(Left, left);
                    Right = Math.Max(Right, right);
                    Top = Math.Min(Top, top);
                    Bottom = Math.Max(Bottom, bottom);
                    Total += length;
                    stroke++;
                    first = true;
                }
                else
                {
                    if (first)
                    {
                        Start[stroke] = i;
                        size = 0;
                        length = 0;
                        (left, top, right, bottom) = (x, y, x, y);
                        line = 0;
                    }
                    else
                    {
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                        int dx = px - x, dy = py - y;
                        line = Math.Max(1, Fx.Sqrt((dx * dx + dy * dy) * 0x1000));
                    }
                    angle = Fx.Atan2(y - py, x - px);
                    length += line;
                    size++;
                    (px, py) = (x, y);
                    first = false;
                }
                LineLength[Base + i] = line;
                LineAngle[Base + i] = angle;
            }
            if (Total == 0) Total = 1;

            int way = 0, strokes = 0;
            short share = 0, strokeShare = 0;
            stroke = StrokeBase;
            first = true;
            for (int i = 0; i < count; i++)
            {
                way += LineLength[Base + i];                     // not cleared between strokes
                short now = (short)Fx.Div(way, StrokeLength[stroke]);
                LineShare[Base + i] = (short)(now - share);
                share = now;
                if (p[i].X == -1)
                {
                    stroke++;
                    first = true;
                }
                else if (first)
                {
                    strokes += StrokeLength[stroke];
                    short s = (short)Fx.Div(strokes, Total);
                    StrokeShare[stroke] = (short)(s - strokeShare);
                    strokeShare = s;
                    first = false;
                }
            }
        }
    }

    /// <summary>Room behind the point arrays: the walk of <see cref="Score"/> can look past a figure's end mark when one
    /// side's shares run out early through rounding. The original then reads what lies behind in memory.</summary>
    private const int Slack = 0x40;

    private readonly Pattern[] _stored;
    private readonly Pattern _drawn;
    private readonly int _maxPoints, _maxStrokes, _extent;

    /// <summary>0x021C2024 / 0x021C1DFC: measure the stored figures. <paramref name="extent"/> is the data file's size
    /// (+0x10), <paramref name="maxPoints"/> / <paramref name="maxStrokes"/> the limits for a drawn figure.</summary>
    public StrokeRecognizer(IReadOnlyList<Entry> entries, ReadOnlySpan<(short X, short Y)> points, int extent, int maxPoints, int maxStrokes)
    {
        (_extent, _maxPoints, _maxStrokes) = (extent, maxPoints, maxStrokes);
        _drawn = new Pattern(maxPoints + Slack, maxStrokes + 1);
        var used = entries.Where(e => e.Enabled).ToArray();
        var all = new Pattern(used.Sum(e => e.PointCount) + maxPoints + Slack, used.Sum(e => e.StrokeCount) + 1);
        _stored = new Pattern[used.Length];
        int at = 0, stroke = 0;
        for (int i = 0; i < used.Length; i++)
        {
            var e = used[i];
            var s = _stored[i] = all.Share(at, stroke);
            (s.Record, s.StrokeCount, s.PointCount) = (e, e.StrokeCount, e.PointCount);
            points.Slice(e.FirstPoint, e.PointCount).CopyTo(all.Points.AsSpan(at));
            s.Measure();
            at += e.PointCount;
            stroke += e.StrokeCount;
        }
    }

    /// <summary>0x021C1FC4 + 0x021C20CC with room for one result: the most similar stored figure and its score (20.12,
    /// 0x1000 = the same). Null when the drawing has no line or nothing scores above 0.</summary>
    public (Entry Entry, int Score)? Recognize(ReadOnlySpan<(short X, short Y)> drawing, int tolerance)
    {
        if (!Reduce(drawing, tolerance)) return null;
        (Entry, int)? best = null;
        int bestScore = 0;
        foreach (var s in _stored)
        {
            if (s.StrokeCount != _drawn.StrokeCount) continue;
            int score = Score(_drawn, s, Math.Max(_extent, _drawn.Extent) * 2);
            if (score <= bestScore) continue;
            bestScore = score;
            best = (s.Record, score);
        }
        return best;
    }

    /// <summary>0x021C19D0 with "normalize" 0: keep the corner points, drop repeated points and strokes of one point, then
    /// measure. The figure's extent is the longer side of its box.</summary>
    private bool Reduce(ReadOnlySpan<(short X, short Y)> src, int tolerance)
    {
        var d = _drawn;
        var corners = Corners(src, _maxPoints, _maxStrokes, tolerance);
        int count = 0, strokes = 0, size = 0;
        (short X, short Y) last = (-1, -1);
        foreach (ushort c in corners)
        {
            if (c == 0xFFFF || src[c].X == -1)
            {
                if (size < 2) count -= size;
                else
                {
                    last = (-1, -1);
                    d.Points[count++] = last;
                    strokes++;
                }
                size = 0;
            }
            else if (src[c] != last)
            {
                last = src[c];
                d.Points[count++] = last;
                size++;
            }
        }
        (d.PointCount, d.StrokeCount) = (count, strokes);
        if (count == 0) return false;
        d.Measure();
        d.Extent = Math.Max(d.Right - d.Left, d.Bottom - d.Top);
        return true;
    }

    /// <summary>0x021C2488 (method 3): each stroke keeps its end points; a section between two kept points is split at the
    /// point farthest from their line when that is at least <paramref name="tolerance"/> pixels away. Returns the indices
    /// in drawing order, with the end mark of each stroke (0xFFFF when the drawing ends without one).</summary>
    private static ushort[] Corners(ReadOnlySpan<(short X, short Y)> src, int maxPoints, int maxStrokes, int tolerance)
    {
        var kept = new List<ushort>();
        var from = new ushort[maxPoints];                        // two rings of maxPoints entries
        var to = new ushort[maxPoints];
        int at = 0, strokes = 0;
        while (maxPoints >= kept.Count + 3 && maxStrokes >= strokes)
        {
            while (at < src.Length && src[at].X == -1) at++;
            if (at >= src.Length) break;
            int start = at;
            while (at < src.Length && src[at].X != -1) at++;
            kept.Add((ushort)(at < src.Length ? at : 0xFFFF));
            kept.Add((ushort)start);
            kept.Add((ushort)(at - 1));
            strokes++;
            if (maxPoints <= kept.Count) break;
            if (at - start <= 2) continue;
            from[0] = (ushort)start;
            to[0] = (ushort)(at - 1);
            int open = 1, read = 0, write = 1;
            do
            {
                ushort a = from[read], b = to[read];
                if (++read >= maxPoints) read = 0;
                open--;
                if (b - a <= 1) continue;
                var (ax, ay) = src[a];
                var (bx, by) = src[b];
                int dx = bx - ax, dy = by - ay, farthest = -1, lastX = -1, lastY = -1;
                ushort corner = 0xFFFF;
                for (int i = a + 1; i < b; i++)
                {
                    int x = src[i].X, y = src[i].Y;
                    if (lastX == x && lastY == y) continue;
                    int area = Math.Abs(dy * x - dx * y - (by * ax - ay * bx));
                    (lastX, lastY) = (x, y);
                    if (farthest < area) (farthest, corner) = (area, (ushort)i);
                }
                // 32-bit products, as in the original (they wrap for areas above 46340)
                if (unchecked((dx * dx + dy * dy) * tolerance * tolerance) > unchecked(farthest * farthest)) continue;
                kept.Add(corner);
                (from[write], to[write]) = (corner, b);
                if (++write >= maxPoints) write = 0;
                (from[write], to[write]) = (a, corner);
                if (++write >= maxPoints) write = 0;
                open += 2;
                if (maxPoints <= kept.Count) break;
            }
            while (open > 0);
        }
        kept.Sort();
        return kept.ToArray();
    }

    /// <summary>The comparison in 0x021C20CC. Both strokes are cut at every corner of either one; each piece counts by its
    /// share of the stroke, by how close the matching corners are (city-block distance against
    /// <paramref name="reach"/>, twice the extent) and by how close the directions are.</summary>
    private static int Score(Pattern drawn, Pattern stored, int reach)
    {
        int sum = 0, weight = 0;
        for (int k = 0; k < drawn.StrokeCount; k++)
        {
            int ds = drawn.StrokeBase + k, ss = stored.StrokeBase + k;
            int d0 = drawn.Base + drawn.Start[ds], s0 = stored.Base + stored.Start[ss];
            int di = 1, si = 1;
            int dShare = drawn.LineShare[d0 + 1], sShare = stored.LineShare[s0 + 1];
            int part = 0;
            for (int n = stored.Size[ss] + drawn.Size[ds] - 3; n > 0; n--)
            {
                int turn = Math.Abs((int)(short)(stored.LineAngle[s0 + si] - drawn.LineAngle[d0 + di]));
                int alike = (0x8000 - turn) / 0x80;
                if (dShare < sShare)                             // the drawn corner comes first
                {
                    sShare = (short)(sShare - dShare);
                    int near = sShare < stored.LineShare[s0 + si] / 2 ? si : si - 1;
                    part = unchecked(part + (reach - Distance(drawn.Points[d0 + di], stored.Points[s0 + near])) * alike * dShare);
                    dShare = drawn.LineShare[d0 + ++di];
                }
                else
                {
                    dShare = (short)(dShare - sShare);
                    int near = dShare < drawn.LineShare[d0 + di] / 2 ? di : di - 1;
                    part = unchecked(part + (reach - Distance(drawn.Points[d0 + near], stored.Points[s0 + si])) * alike * sShare);
                    sShare = stored.LineShare[s0 + ++si];
                }
            }
            int most = Math.Max(stored.StrokeShare[ss], drawn.StrokeShare[ds]);
            sum = unchecked(sum + Fx.Mul(part, most));
            weight += most;
        }
        int score = Fx.Div(sum, weight * reach) / 0x100;
        if (stored.Record.Correction is var c and not 0) score = Fx.Mul(score, 0x1000 - c) + c;
        return Math.Clamp(score, 0, 0x1000);
    }

    private static int Distance((short X, short Y) a, (short X, short Y) b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
}
