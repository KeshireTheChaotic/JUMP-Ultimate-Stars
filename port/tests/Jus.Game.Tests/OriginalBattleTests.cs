using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov06;
using Xunit.Abstractions;

namespace Jus.Game.Tests;

/// <summary>Whole battles that ran in the port exactly as in the original (melonDS, 2026-12-30): position, speed, motion time and every
/// collision box of each frame, and the random numbers. OriginalBattles.txt holds one checksum per frame; a change that makes one of
/// these battles run differently makes it differ from the original. After a change that was compared again (harness/melonds/fight.py
/// shows 0 differences), write the file anew: set JUS_BATTLES_OUT to a folder, run this class and take the file from there; the full
/// text of every frame is written next to it.</summary>
public sealed class OriginalBattleTests(ITestOutputHelper log)
{
    /// <summary>The setup block 0x020AFE90 as the deck check leaves it for tutorial 2's level (stage 13, players 2, CPU 1).</summary>
    private const string Setup = "0200000000000000000000000D0000000000000000000000020000004F220000040401011F1100000000000001000001010102010003";

    /// <summary>Eight touches on support koma, the cells of the two decks below.</summary>
    private const string Supports = "2 @24,24 86 @24,72 86 @24,120 86 @120,24 86 @168,120 86 @168,168 86 @24,168 86 @120,120 86";
    /// <summary>The tutorial's messages, closed with A.</summary>
    private const string Talk = "40 A*3 3 40 A*3 3 40 A*3 3 40 A*3 3 40 A*3 3 40 A*3 3 40 A*3 3 40 A*3 3 40 A*3 3 ";
    private const string Round = "2 120 A*4 Right*50 A*4 Right*60 Y*4 60 A*4 Left*70 A*4 Left*80 Down+A*4 90";
    private const string DeckEnd = "ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff000082b182dc825000000000000000000000000000000000000000000000";

    /// <summary>Name, rule selector (0x020AFEA0), both decks (source : index, or a save deck's 0x5C bytes), steps.
    /// Steps: stage:n = the stage (otherwise 13), n = frames, keys*n = held, @x,y = pen for 4 frames.</summary>
    public static TheoryData<string, int, string, string, string> Battles => new()
    {
        { "decks 031 017, touches", 0x00, "4:31", "4:17", "2 @120,24 56 @24,24 56 @24,72 56 @24,120 56 @168,24 56" },
        { "decks 014 017, touches", 0x00, "7:14", "4:17", "2 @24,24 56 @120,24 56 @168,120 56 @24,120 56 @168,24 56" },
        // the CPU charges its gauge (AI action 9), a support shot is blocked and still near while it goes out, a motion jumps to its own time
        { "supports 117-123", 0x00, "6c030310070000000a0010000d0020000100020010002300130033002200300004002200" + DeckEnd, "4:17", Supports },
        { "supports 155-162", 0x00, "6c030310860000008f00100095002000a1000200980023009b0033009e003000a6002200" + DeckEnd, "4:17", Supports },
        { "support deck 27", 0x00, "610000007e012310940032044a001240310010004d00112056000300ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff000083698362834e838b8341815b83800000000000000000000000000000", "4:17", "2 @24,24 86 @120,72 86 @24,72 86 @72,72 86 @168,24 86" },   // an air attack that ends on the ground lands with its own motion
        { "support deck 29", 0x00, "7f0000007e012310940032047c001240990010009f00112073000300ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff000083698362834e838b8341815b83800000000000000000000000000000", "4:17", "2 @24,24 86 @120,72 86 @24,72 86 @72,72 86 @168,24 86" },   // a held character is turned upside down
        { "support deck 33", 0x00, "c10000007e01231094003204d3001240450110004d011120b2000300ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff000083698362834e838b8341815b83800000000000000000000000000000", "4:17", "2 @24,24 86 @120,72 86 @24,72 86 @72,72 86 @168,24 86" },   // a second probe of the CPU's support koma moves the first
        { "support deck 34", 0x00, "ef0000007e01231094003204f20012405001100053011120c4000300ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff0000ffff000083698362834e838b8341815b83800000000000000000000000000000", "4:17", "2 @24,24 86 @120,72 86 @24,72 86 @72,72 86 @168,24 86" },   // a hit sends the next koma in
        // tutorial 2 itself (rule selector 3 = rule 0xC)
        { "ground attacks", 0x03, "4:18", "7:28", Talk + "2 Y*4 36 X*4 36 B*4 36 Right+Y*4 36 Right+X*4 36 Right+B*4 36 Up+Y*4 36 Up+X*4 36 Up+B*4 36 Down+Y*4 36 Down+X*4 36 Down+B*4 36" },
        { "air attacks", 0x03, "4:18", "7:28", Talk + "2 Y*4 8 Y*4 8 Y*4 8 Y*4 8 40 A*4 10 Y*4 10 40 A*4 10 X*4 10 40 A*4 10 B*4 10 40 A*4 10 Down+Y*4 10 40 A*4 10 Up+Y*4 10 40" },
        { "held keys", 0x03, "3:24", "4:1", Talk + "2 L*30 20 R*30 20 Right*4 3 Right*40 Right+Y*4 40 Left*4 3 Left*40 Left+X*4 40 Down+A*4 40 Select*4 36 Left+Y*4 36 Left+B*4 36 Left+X*4 36" },   // walk, dash, drop through the platform, change koma
        // trampolines: an air attack uses up the air jump, a jump that starts on one does not bounce
        { "trampolines, stage 8", 0x00, "4:31", "4:17", "stage:8 " + Round },
        // switches that go on and off: none of them stays in the CPU's way while it is off
        { "switches, stage 11", 0x00, "4:31", "4:17", "stage:11 " + Round },
        // floors that vanish and come back
        { "vanishing floors, stage 14", 0x00, "4:31", "4:17", "stage:14 2 60 A*4 Right*20 A*4 Right*40 60 A*4 Left*30 A*4 Left*60 90 Down+A*4 60" },
        // the CPU lands with a character in reach and attacks at once
        { "landing CPU, stage 29", 0x00, "4:31", "4:17", "stage:29 " + Round },
    };

    [Theory]
    [MemberData(nameof(Battles))]
    public void RunsAsTheOriginal(string name, int rule, string deck0, string deck1, string steps)
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var raw = game.Globals.Battle.Raw;
        Convert.FromHexString(Setup).CopyTo(raw, 0);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(0x10), rule);
        if (steps.StartsWith("stage:"))
        {
            int end = steps.IndexOf(' ');
            raw[0xC] = byte.Parse(steps[6..end]);
            steps = steps[(end + 1)..];
        }
        foreach (var (deck, i) in new[] { deck0, deck1 }.Select((d, i) => (d, i)))
        {
            if (!deck.Contains(':'))
            {
                Convert.FromHexString(deck).CopyTo(game.Globals.Save.Image.Data, 0xB04);     // save deck 0 = source 0, index 0
                (raw[0x20 + i], raw[0x24 + i]) = (0, 0);
                continue;
            }
            var d = deck.Split(':');
            (raw[0x20 + i], raw[0x24 + i]) = (byte.Parse(d[0]), byte.Parse(d[1]));
        }
        game.Globals.Save.SetCurrentMission(2, false);
        game.Globals.Save.ProgressFlags = 0x17;
        (game.Globals.PlayerRecords.Of(0)[0x34], game.Globals.PlayerRecords.Of(1)[0x34]) = (0x2F, 0x0A);    // the CPU's parameters (FUN_0207538C)
        game.Director.Init(false);
        game.Director.RequestScene(true, (int)SceneId.Battle12, -1, -1, 0);          // battle kind 0: the rule table 0x02170D9C

        InputState input = default;
        PadButtons last = 0;
        bool lag = false;
        void Step(PadButtons held = 0, (int X, int Y)? pen = null)
        {
            if (lag) (held, last) = (last, held);                               // the original sees the keys a frame later
            p.Input = input = InputState.Next(input, held, pen is not null, pen?.X ?? 0, pen?.Y ?? 0);
            game.Frame();
        }
        Step();                                                                 // creates the scene
        game.BattleRandom.Seed(0x12345678);
        lag = true;
        for (int n = rule == 0 ? 200 : 0; n > 0; n--) Step();
        var lines = new List<string>();
        void Record() { if (game.Director.Current is BattleScene) lines.Add(Frame(game)); }     // not the frame that loads it
        foreach (var s in steps.Split(' '))
        {
            var g = s.Split('*');
            if (s[0] == '@')
            {
                var at = s[1..].Split(',').Select(int.Parse).ToArray();
                for (int n = 0; n < 4; n++) { Step(0, (at[0], at[1])); Record(); }
            }
            else
            {
                var held = g.Length == 1 ? 0 : g[0].Split('+').Aggregate((PadButtons)0, (a, k) => a | Enum.Parse<PadButtons>(k));
                for (int n = int.Parse(g[^1]); n > 0; n--) { Step(held); Record(); }
            }
        }
        string sums = string.Join(" ", lines.Select(l => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(l)), 0, 3)));
        if (Environment.GetEnvironmentVariable("JUS_BATTLES_OUT") is { Length: > 0 } dir)
        {
            File.WriteAllLines(Path.Combine(dir, name + ".frames.txt"), lines);
            lock (typeof(OriginalBattleTests)) File.AppendAllText(Path.Combine(dir, "OriginalBattles.txt"), name + "|" + sums + "\n");
            return;
        }
        var want = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "OriginalBattles.txt")).Select(l => l.Split('|')).Single(l => l[0] == name)[1].Split(' ');
        Assert.Equal(want.Length, lines.Count);
        var got = sums.Split(' ');
        int first = Enumerable.Range(0, want.Length).FirstOrDefault(i => want[i] != got[i], -1);
        if (first >= 0) log.WriteLine(lines[first]);
        Assert.True(first < 0, $"frame {first} of {want.Length} differs from the original");
    }

    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static T Field<T>(object o, string name) => (T)o.GetType().GetField(name, Private)!.GetValue(o)!;

    /// <summary>The state of a frame, the port's side of harness/melonds/port_runner's line (without the frame number).</summary>
    private static string Frame(JusGame game)
    {
        var b = Assert.IsType<BattleScene>(game.Director.Current);
        var o = new List<string>();
        var own = new Dictionary<object, int>();
        for (int i = 0; i < b.Fighters.Count; i++)
        {
            if (b.Fighters[i] is not { Col: { } c } f) continue;
            own[c] = i;
            o.Add($"P{i} m{f.Motion} t{f.Sprite.Frame} s{f.Chara?.Slot.Id} ({f.Move.X},{f.Move.Y}) v({f.Move.Vx},{f.Move.Vy}) d{(f.FacingLeft ? 1 : 0)}"
                + $" k{c.Class175:x},{c.Flags40:x},{c.Flags44:x},{(ushort)c.Rate184:x},{(ushort)c.Rate186:x}");
        }
        o.Add($"r{Field<int>(game.BattleRandom, "_left")},{Field<uint[]>(game.BattleRandom, "_mt")[0]:x}");
        var boxes = new List<string>();
        foreach (var c in Field<BattleColManager>(b, "_colMan").Objects)
        {
            var on = c.Works.Where(n => (n.Flags18 & 1) != 0 && (n.Flags18 & 0x12) == 0 && n.Count != 0)
                .Select(n => $"{(ushort)n.Type:x}:{n.Cur.X},{n.Cur.Y},{n.Cur.HalfWidth},{n.Cur.HalfHeight}").Order(StringComparer.Ordinal).ToArray();
            if (on.Length > 0 || own.ContainsKey(c.Owner))
                boxes.Add($"[{(own.TryGetValue(c.Owner, out int i) ? $"P{i}" : $"O{c.Owner.Flags34:x}")} {c.LatchedX},{c.LatchedY} dmg{c.Owner.Damage} {string.Join(' ', on)}]");
        }
        return string.Join(' ', o.Concat(boxes.OrderBy(t => t[1] != 'P').ThenBy(t => t, StringComparer.Ordinal)));
    }
}
