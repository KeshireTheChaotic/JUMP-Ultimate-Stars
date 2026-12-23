using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Jus.Game.Assets;
using Jus.Game.Net;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>Compares two object graphs built by separate runs, field by field.</summary>
internal sealed class GraphCompare(SnapshotPolicy policy, Func<string, bool> ignore)
{
    private readonly HashSet<(object, object)> _seen = new(new PairComparer());
    public List<string> Differences { get; } = [];
    public int Compared => _seen.Count;

    private sealed class PairComparer : IEqualityComparer<(object, object)>
    {
        public bool Equals((object, object) a, (object, object) b) => ReferenceEquals(a.Item1, b.Item1) && ReferenceEquals(a.Item2, b.Item2);
        public int GetHashCode((object, object) p) => HashCode.Combine(
            System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(p.Item1), System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(p.Item2));
    }

    public void Compare(object? rootA, object? rootB, string name)
    {
        var todo = new Queue<(object?, object?, string)>();
        todo.Enqueue((rootA, rootB, name));
        while (todo.TryDequeue(out var t) && Differences.Count < 40)
        {
            var (a, b, path) = t;
            if (ReferenceEquals(a, b)) continue;
            if (a is null || b is null || a.GetType() != b.GetType()) { Add(path, a?.GetType().Name, b?.GetType().Name); continue; }
            var type = a.GetType();
            if (type.IsPrimitive || type.IsEnum || a is string) { if (!a.Equals(b)) Add(path, a, b); continue; }
            if (a is Delegate da)
            {
                var db = (Delegate)b;
                if (da.Method != db.Method) Add(path, da.Method, db.Method);
                todo.Enqueue((da.Target, db.Target, path + "→"));
                continue;
            }
            if (policy.IsShared(type)) continue;
            if (!type.IsValueType && !_seen.Add((a, b))) continue;
            // lists and tables by their contents: capacities and hash codes differ between runs
            if (type.IsArray || a is IEnumerable && type.Namespace?.StartsWith("System.Collections") == true)
            {
                var ea = ((IEnumerable)a).Cast<object?>().ToArray();
                var eb = ((IEnumerable)b).Cast<object?>().ToArray();
                if (ea.Length != eb.Length) { Add(path + ".Count", ea.Length, eb.Length); continue; }
                for (int i = 0; i < ea.Length; i++)
                    if (ea[i] is { } x && x.GetType().IsPrimitive) { if (!x.Equals(eb[i])) { Add($"{path}[{i}]", x, eb[i]); break; } }
                    else todo.Enqueue((ea[i], eb[i], $"{path}[{i}]"));
                continue;
            }
            for (Type? c = type; c is not null && c != typeof(object) && c != typeof(ValueType); c = c.BaseType)
                foreach (var f in c.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (SnapshotPolicy.IsSharedField(f)) continue;
                    var p = $"{path}.{(f.Name[0] == '<' ? f.Name[1..f.Name.IndexOf('>')] : f.Name)}";
                    if (!ignore(p)) todo.Enqueue((f.GetValue(a), f.GetValue(b), p));
                }
        }
    }

    private void Add(string path, object? a, object? b) => Differences.Add($"{path}: {a} / {b}");
}

public sealed class BattleRollbackTests
{
    private const uint Seed = 0x12345678;
    private static readonly string[] Decks = ["deck/jadv/001.bin", "deck/jadv/002.bin", "deck/jadv/008.bin", "deck/jadv/010.bin"];

    private sealed class Machine : IDisposable
    {
        public readonly FakePlatform Platform = new();
        public readonly JusGame Game;
        public readonly BattleRollback Battle;
        public BattleScene Scene => Battle.Scene;

        public Machine(int players, int local, int cpus = 0, int stage = 0, int time = 0x4000)
        {
            Game = new JusGame(Platform, new TestExternals());
            Game.BattleRandom.Seed(Seed);                                          // data id 0x12: the shared seed
            Game.Globals.Battle.Raw[0x33] = (byte)cpus;
            BitConverter.TryWriteBytes(Game.Globals.Battle.Raw.AsSpan(0x1C), time);   // 0x020AFEAC, the time limit in frames
            for (int i = players - cpus; i < players; i++) Game.Globals.Battle.Raw[0x32] |= (byte)(1 << i);
            var decks = Decks.Take(players).Select(d => (byte[]?)BattleTests.CpuDeckStatic(d)).ToArray();
            var tables = new Ov06JusTablesStageTable(Game.Tables!);
            Battle = new BattleRollback(Game, () => new BattleScene(Game, new BattleSetup(6, players, local, stage, 0, decks) { Net = true }, tables));
        }

        public void Dispose() => Battle.Dispose();
    }

    /// <summary>Player p's pad on frame f: directions held for a while, buttons tapped, sometimes a deck touch.</summary>
    private static NetInput Press(int p, int f, int salt = 0)
    {
        static uint Mix(uint r) { r = (r ^ r >> 15) * 0x85EBCA6B; r = (r ^ r >> 13) * 0xC2B2AE35; return r ^ r >> 16; }
        uint move = Mix((uint)(f / 20 * 31 + p * 977 + salt * 7001 + 3)), tap = Mix((uint)(f / 6 * 131 + p * 389 + salt * 5003 + 11));
        var pad = (move % 5) switch { 0 or 1 => PadButtons.Right, 2 or 3 => PadButtons.Left, _ => PadButtons.None };
        if ((move >> 8) % 4 == 0) pad |= PadButtons.Up;
        if ((move >> 8) % 4 == 1) pad |= PadButtons.Down;
        if (f % 6 < 3) pad |= (tap % 7) switch { 0 => PadButtons.A, 1 => PadButtons.B, 2 => PadButtons.X, 3 => PadButtons.Y, 4 => PadButtons.L, 5 => PadButtons.R, _ => 0 };
        bool touch = f % 90 < 4;
        return new NetInput((ushort)((uint)pad | (touch ? 0x1000u : 0)), (byte)(tap >> 8), (byte)((tap >> 16) % 192));
    }

    private static NetInput[] Inputs(int players, int f, int salt = 0) => [.. Enumerable.Range(0, players).Select(p => Press(p, f, salt))];

    [Theory]
    [InlineData(2, 0)]
    [InlineData(4, 0)]
    [InlineData(3, 1)]                            // a CPU player
    public void ReplayedFramesLeaveTheSameStateAsAnUndisturbedRun(int players, int cpus)
    {
        using var plain = new Machine(players, 0, cpus);
        using var rolled = new Machine(players, 0, cpus);
        const int frames = 1000, back = 7;
        for (int f = 0; f < frames; f++)
        {
            plain.Battle.Step(f, Inputs(players, f), replay: false);
            if (f % 10 == 0 && f + back <= frames)
            {
                // run ahead on wrong inputs, then go back to before them
                rolled.Battle.SaveState(f);
                for (int k = 0; k < back; k++) rolled.Battle.Step(f + k, Inputs(players, f + k, salt: 1), replay: k % 2 == 0);
                rolled.Battle.LoadState(f);
                rolled.Battle.DropState(f);
            }
            rolled.Battle.Step(f, Inputs(players, f), replay: f % 10 < back && f % 10 != 9);
            Assert.True(plain.Battle.Checksum() == rolled.Battle.Checksum(), $"frame {f}");
        }
        Assert.Contains(plain.Scene.Fighters, x => x!.Chara!.Slot.Id != 0 || x.X != plain.Scene.Fighters[0]!.X);
        var compare = new GraphCompare(BattleRollback.NewPolicy(), 
            p => p.EndsWith(".Sequence")                                             // counted for the whole process
                || p.EndsWith(".Actor.X") || p.EndsWith(".Actor.Y"));                // where a widget was last drawn
        compare.Compare(plain.Scene, rolled.Scene, "scene");
        compare.Compare(plain.Game.Globals, rolled.Game.Globals, "globals");
        compare.Compare(plain.Game.BattleRandom, rolled.Game.BattleRandom, "random");
        Assert.True(compare.Differences.Count == 0, string.Join('\n', compare.Differences));
        Assert.True(compare.Compared > 1500);
        Assert.Equal(plain.Platform.TopScreen.Pixels.ToArray(), rolled.Platform.TopScreen.Pixels.ToArray());
        Assert.Equal(plain.Platform.BottomScreen.Pixels.ToArray(), rolled.Platform.BottomScreen.Pixels.ToArray());
    }

    [Fact]
    public void EveryPlayersMachineComputesTheSameBattle()
    {
        const int players = 4;
        var machines = Enumerable.Range(0, players).Select(i => new Machine(players, i, cpus: 1)).ToArray();
        try
        {
            for (int f = 0; f < 2400; f++)
            {
                foreach (var m in machines) m.Battle.Step(f, Inputs(players, f), replay: f % 60 != 0);   // drawing is not compared
                for (int i = 1; i < players; i++)
                    Assert.True(machines[0].Battle.Checksum() == machines[i].Battle.Checksum(), $"machine {i}, frame {f}");
            }
        }
        finally { foreach (var m in machines) m.Dispose(); }
    }

    /// <summary>A whole battle with a short time limit: both machines must end it on the same frame with the same result.</summary>
    [Theory]
    [InlineData(2, 2, 1, 0)]
    [InlineData(2, 6, 4, 10)]
    public void MachinesFinishABattleOverABadNetwork(int players, int delay, int jitter, int loss)
    {
        var net = new TestNetwork(players, 9, delay, jitter, loss);
        var machines = Enumerable.Range(0, players).Select(i => new Machine(players, i, time: 1200)).ToArray();
        try
        {
            var sessions = machines.Select((m, i) => new RollbackSession(m.Battle, net.Link(i), 77, players, i, players)).ToArray();
            var pressed = new int[players];
            for (int t = 0; t < 4000 && !sessions.All(s => s.Finished); t++)
            {
                net.NextTick();
                for (int i = 0; i < players; i++)
                    if (sessions[i].Tick(Press(i, pressed[i]))) pressed[i]++;
                Assert.All(sessions, s => Assert.Equal(RollbackError.None, s.Error));
            }
            Assert.All(sessions, s => Assert.True(s.Finished && s.Frame > 1200, $"{s.Frame} frames"));
            Assert.All(machines, m => Assert.Equal((sessions[0].Frame, machines[0].Game.Globals.Director.ExitCode, machines[0].Battle.Checksum()),
                (sessions[Array.IndexOf(machines, m)].Frame, m.Game.Globals.Director.ExitCode, m.Battle.Checksum())));
            Assert.All(sessions, s => Assert.True(s.LastCheckedFrame > s.Frame - 64));
            if (delay > 2) Assert.All(sessions, s => Assert.True(s.Rollbacks > 0));
        }
        finally { foreach (var m in machines) m.Dispose(); }
    }

    [Fact]
    public void AReplayedFrameDoesNotRepeatItsSounds()
    {
        using var a = new Machine(2, 0);
        using var b = new Machine(2, 0);
        for (int f = 0; f < 600; f++)
        {
            a.Battle.Step(f, Inputs(2, f), false);
            if (f % 4 == 0) b.Battle.SaveState(f);
            b.Battle.Step(f, Inputs(2, f), false);
            if (f % 4 != 3) continue;
            b.Battle.LoadState(f - 3);
            b.Battle.DropState(f - 3);
            for (int k = f - 3; k <= f; k++) b.Battle.Step(k, Inputs(2, k), replay: true);
        }
        Assert.NotEmpty(a.Platform.SoundLog.Effects);
        Assert.Equal(a.Platform.SoundLog.Effects, b.Platform.SoundLog.Effects);
    }
}
