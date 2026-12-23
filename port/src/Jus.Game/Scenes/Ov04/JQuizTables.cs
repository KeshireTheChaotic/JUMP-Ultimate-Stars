using System.Buffers.Binary;
using System.Text.Json;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov04;

/// <summary>
/// The J Quiz tables of overlay 4, read from the "jquiz" section of <c>jus/arm9tables.json</c> (written by
/// <c>jus extract</c>, <c>Jus.Nds.JusTablesExport</c>). No table is copied into the source.
/// - 0x021603E4: 3 × u32, the question count of each top-menu item (FUN_0214F518 stores
///   <c>table[item]</c> as the round length through FUN_0214F568; FUN_0214F554 reads its low byte).
/// - 0x02160520: 10 × s16, the categories JQuizJGalaxyMode_Add 0x0215A128 draws the story round from.
/// - The main screen: time gauge 0x02160410, time plate 0x02160500, marker colours 0x021603F4. The
///   single result: pictures 0x0216055C. The battle: rank bubble
///   0x02160510, J Power graph 0x02160534, answer sign 0x021605A8 / 0x021605B0, points by rank 0x021605B8, rules 0x021619D8.
/// </summary>
[Net.SharedInSnapshots]
public sealed class JQuizTables
{
    public required int[] QuestionCounts { get; init; }
    public required short[] StoryCategories { get; init; }
    /// <summary>0x02160410: the 60 pieces of the time gauge {x, y, kind, 1}.</summary>
    public required (int X, int Y, int Kind)[] Gauge { get; init; }
    /// <summary>0x02160500: plate, point and three digits {x, y, motion}.</summary>
    public required (int X, int Y, int Motion)[] TimePlate { get; init; }
    /// <summary>0x0216055C: the back plate's picture of the single result for each item.</summary>
    public required int[] ResultPictures { get; init; }
    /// <summary>0x021603F4: the marker's three colours, for set 0 and 1.</summary>
    public required ushort[] MarkerColours { get; init; }
    /// <summary>0x02160510 {x, y, prio}.</summary>
    public required (int X, int Y, int Prio)[] Bubble { get; init; }
    /// <summary>0x02160534.</summary>
    public required (int X, int Y)[] JPowerGraph { get; init; }
    /// <summary>0x021605A8 / 0x021605B0: x of the two signs at the start and in place.</summary>
    public required int[] AnswerSign { get; init; }
    /// <summary>0x021605B8: the points of each rank.</summary>
    public required sbyte[] Points { get; init; }
    /// <summary>0x021619D8: a title and eight lines for 2, 3 and 4 players.</summary>
    public required string[][] Rules { get; init; }

    public static JQuizTables Parse(byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        var q = doc.RootElement.GetProperty("jquiz");
        byte[] counts = Convert.FromHexString(q.GetProperty("021603E4").GetString() ?? "");
        byte[] cats = Convert.FromHexString(q.GetProperty("02160520").GetString() ?? "");
        byte[] Raw(string name) => Convert.FromHexString(q.GetProperty(name).GetString() ?? "");
        (int, int, int)[] Triples(string name, int stride)
        {
            var b = Raw(name);
            return [.. Enumerable.Range(0, b.Length / stride).Select(i => ((int)(sbyte)b[i * stride], (int)(sbyte)b[i * stride + 1], (int)(sbyte)b[i * stride + 2]))];
        }
        short S16(byte[] b, int i) => BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(i * 2));
        byte[] colours = Raw("021603F4"), graph = Raw("02160534"), sign = Raw("021605A8");
        return new JQuizTables
        {
            Gauge = Triples("02160410", 4),
            TimePlate = Triples("02160500", 3),
            Bubble = Triples("02160510", 3),
            MarkerColours = [.. Enumerable.Range(0, colours.Length / 2).Select(i => (ushort)S16(colours, i))],
            JPowerGraph = [.. Enumerable.Range(0, graph.Length / 4).Select(i => ((int)S16(graph, i * 2), (int)S16(graph, i * 2 + 1)))],
            AnswerSign = [.. Enumerable.Range(0, sign.Length / 4).Select(i => BinaryPrimitives.ReadInt32LittleEndian(sign.AsSpan(i * 4)))],
            Points = [.. Raw("021605B8").Select(b => (sbyte)b)],
            Rules = [.. q.GetProperty("rules").EnumerateArray().Select(r => r.EnumerateArray().Select(l => l.GetString() ?? "").ToArray())],
            QuestionCounts = [.. Enumerable.Range(0, counts.Length / 4).Select(i => (int)BinaryPrimitives.ReadUInt32LittleEndian(counts.AsSpan(i * 4)))],
            ResultPictures = [.. Enumerable.Range(0, 3).Select(i => BinaryPrimitives.ReadInt32LittleEndian(Raw("0216055C").AsSpan(i * 4)))],
            StoryCategories = [.. Enumerable.Range(0, cats.Length / 2).Select(i => BinaryPrimitives.ReadInt16LittleEndian(cats.AsSpan(i * 2)))],
        };
    }

    /// <summary>The tables, or an exception naming the fix when the data predates them.</summary>
    public static JQuizTables Load(IAssetSource assets)
    {
        try { return Parse(assets.Read(JusTables.FileName)); }
        catch (Exception e) when (e is KeyNotFoundException or IOException or JsonException or FormatException or InvalidOperationException)
        {
            throw new InvalidDataException("J Quiz tables (ov04 0x021603E4 … 0x021619D8) missing from jus/arm9tables.json; re-run jus extract", e);
        }
    }
}

/// <summary>
/// <c>JQuizMainCommon::JQuizMainCommon_ListRandomMix</c> 0x021531D0 and its callers' use of the game RNG
/// (MT19937 FUN_02031070 on *(0x020A0DA8)+4).
/// </summary>
public static class JQuizRandom
{
    /// <summary>0x021531D0(dst, picks, src, n): for each pick i, r = rand() mod (n − i) (unsigned remainder
    /// FUN_0200D338; a zero divisor leaves 0), take the r-th unused source slot. When every slot is used the
    /// scan ends at index n, so <c>src[n]</c> is taken (in the game that is the next element of the caller's
    /// buffer — Shuffle_Core's pool is extended to the round length, see <see cref="ShuffleCore"/>); the
    /// "used" mark it then writes past its buffer is not reproduced.</summary>
    public static short[] ListRandomMix(Scenes.Ov06.Mt19937 rng, int picks, IReadOnlyList<short> src, int n)
    {
        var used = new bool[Math.Max(n, 0)];
        var dst = new short[Math.Max(picks, 0)];
        for (int i = 0; i < picks; i++)
        {
            uint r = Scenes.Ov06.BattleDiv.UMod(rng.Next(), (uint)(n - i));
            int k = 0;
            for (; k < n; k++)
            {
                if (used[k]) continue;
                if (r == 0) break;
                r--;
            }
            if (k >= src.Count)
                throw new InvalidDataException($"ListRandomMix reads past its source ({k} of {src.Count})");
            dst[i] = src[k];
            if (k < n) used[k] = true;
        }
        return dst;
    }

    /// <summary><c>JQuizCommonWork_Quiz_Shuffle_Core</c> 0x0214F380: the indices of every record that passes
    /// FUN_0214F310 (in file order); when fewer than the round length but not zero, the pool is extended with
    /// <c>pool[i % eligible]</c>; then <c>count</c> picks from the eligible part, and those are mixed once more
    /// into the round list (work +0x50).</summary>
    public static short[] ShuffleCore(Scenes.Ov06.Mt19937 rng, JQuizData data, ReadOnlySpan<byte> save, int count)
    {
        var eligible = new HashSet<int>(data.Eligible(save).Select(q => q.Index));
        var pool = new List<short>();
        for (int i = 0; i < data.Questions.Count; i++) if (eligible.Contains(i)) pool.Add((short)i);
        int n = pool.Count;
        if (n < count && n > 0)
            for (int i = n; i < count; i++) pool.Add(pool[i % n]);
        var picked = ListRandomMix(rng, count, pool, n);
        return ListRandomMix(rng, count, picked, count);
    }

    /// <summary><c>JQuizJGalaxyMode_Add</c> 0x0215A128: 9 categories drawn from the 10-entry table, slot 9 =
    /// 0xFF; a category with no record becomes 0x17; then for each distinct category, its difficulty-0 records
    /// are mixed and handed to its slots in order (round length 10, FUN_0214F568(10)).</summary>
    public static short[] StoryRound(Scenes.Ov06.Mt19937 rng, JQuizData data, IReadOnlyList<short> categories)
    {
        var slots = new short[10];
        Array.Copy(ListRandomMix(rng, 9, categories, 10), slots, 9);
        slots[9] = 0xFF;
        for (int i = 0; i < 10; i++)
            if (!data.Questions.Any(q => q.Category == (byte)slots[i])) slots[i] = 0x17;
        var picked = new short[10];
        var done = new bool[10];
        for (int i = 0; i < 10; i++)
        {
            if (done[i]) continue;
            int same = 1;
            for (int j = i + 1; j < 10; j++) if (slots[j] == slots[i]) same++;
            var records = data.Questions.Where(q => q.Category == (byte)slots[i] && q.Difficulty == 0)
                .Select(q => (short)q.Index).ToList();
            var mix = ListRandomMix(rng, same, records, records.Count);
            picked[i] = mix[0];
            done[i] = true;
            int m = 1;
            for (int j = i + 1; j < 10; j++)
                if (slots[j] == slots[i]) { picked[j] = mix[m++]; done[j] = true; }
        }
        return picked;
    }
}
