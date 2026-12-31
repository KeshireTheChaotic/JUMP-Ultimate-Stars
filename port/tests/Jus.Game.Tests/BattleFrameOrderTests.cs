using System.Reflection;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;
using Xunit.Abstractions;

namespace Jus.Game.Tests;

/// <summary>The order of the tasks in one battle frame (BattleScene.EarlyTasks / StepWorld): the sprite nodes' tasks 0x80000, the deck
/// task 0x81000, the characters 0x85000, the HUD window 0x97000, the main task 0x9A000, the motions 0xA0000, the move step 0xA1000,
/// the joints 0xA2000 and the position copy 0xA6000.</summary>
public sealed class BattleFrameOrderTests(ITestOutputHelper log)
{
    private readonly FakePlatform _p = new();
    private InputState _prev;

    private void Step(BattleScene s, PadButtons held = 0)
    {
        _prev = InputState.Next(_prev, held, false, 0, 0);
        _p.Input = _prev;
        s.Update();
    }

    private BattleScene Running()
    {
        var game = new JusGame(_p, new TestExternals());
        var decks = new byte[]?[] { BattleTests.CpuDeckStatic("deck/jadv/010.bin"), BattleTests.CpuDeckStatic("deck/jadv/002.bin") };
        var arm9 = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds")).Arm9Binary;
        var s = new BattleScene(game, new BattleSetup(0, 2, 0, 0, 0, decks), new Ov06Arm9StageTable(arm9));
        for (int n = 0; n < 2000 && s.Flow!.Current != BattleFlow.State.Main; n++) Step(s);
        for (int n = 0; n < 60; n++) Step(s);
        return s;
    }

    private static T Private<T>(object o, string name) =>
        (T)o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(o)!;

    /// <summary>An effect whose motion end shows what a frame looks like while the motions run.</summary>
    private static BattleEffect Probe(BattleScene s, Action atEnd)
    {
        var e = s.Effects.Spawn(0x21000C, 0, 0)!;
        e.OnEnd = atEnd;
        return e;
    }

    private int StepToEnd(BattleScene s, BattleEffect e, PadButtons held, Action? each = null)
    {
        int n = 0;
        while (!e.Ended && n++ < 100) { each?.Invoke(); Step(s, held); }
        Assert.True(e.Ended);
        return n;
    }

    [Fact]
    public void TheMotionsRunBeforeTheMoveStep()
    {
        var s = Running();
        var m = s.Fighters[0]!.Move;
        for (int n = 0; n < 10; n++) Step(s, PadButtons.Right);
        int before = 0, seen = 0, shown = 0;
        var e = Probe(s, () => { seen = m.X; shown = m.ShownX; });
        StepToEnd(s, e, PadButtons.Right, () => before = m.X);
        Assert.Equal((before, before), (seen, shown));                        // not moved yet, and shown where it was
        Assert.True(m.X > before, "the character walks");
        Assert.Equal((m.X, m.Y), (m.ShownX, m.ShownY));                       // 0xA6000: the last thing of the frame
    }

    [Fact]
    public void AMotionThatSwitchesABoxOffReleasesTheJointInTheSameFrame()
    {
        var s = Running();
        var joints = Private<BattleHitResolver>(s, "_hits").Joints!;
        BattleHitObject a = s.Fighters[0]!.Col!, b = s.Fighters[1]!.Col!;
        BattleColNode Node(BattleHitObject o)
        {
            var n = new BattleColNode { Obj = new BattleColObj { Owner = o, Position = () => (o.Move.X << 4, o.Move.Y << 4) }, Count = 1, Flags18 = 0x21 };
            n.Rects[0] = new BattleBox(20, -10, 8, 8);
            return n;
        }
        var held = Node(a);
        var j = joints.Create(a, b, held, Node(b), 0, 0);
        Assert.NotNull(j);
        var e = Probe(s, () => held.Flags18 &= 0xFE);                          // as a CollisionEnable track does
        StepToEnd(s, e, 0, () => Assert.Contains(j, s.GrabJoints));
        Assert.DoesNotContain(j, s.GrabJoints);                               // the joint task (0xA2000) of this frame saw it
    }

    [Fact]
    public void AnEffectMadeByAMotionTakesItsFirstStepInTheNextFrameButAGeneratorsAtOnce()
    {
        var s = Running();
        BattleEffect? made = null;
        var e = Probe(s, () => made = s.Effects.Spawn(0x21000C, 0, 0));
        StepToEnd(s, e, 0);
        Assert.Equal(0, made!.Time);
        Step(s);
        Assert.Equal(1, made.Time);

        var known = new HashSet<BattleEffect>(s.Effects.Active);
        var first = new List<(uint Id, int Time)>();
        for (int n = 0; n < 240; n++)
        {
            Step(s, n % 40 < 2 ? PadButtons.Y : 0);
            foreach (var x in s.Effects.Active) if (known.Add(x)) first.Add((x.Id, x.Time));
        }
        log.WriteLine(string.Join(" ", first.Select(x => $"{x.Id:X}:{x.Time}")));
        Assert.NotEmpty(first);
        // from the character's generators: their motions run after all others (0x0206CE0C), already in the frame they are made
        Assert.All(first, x => Assert.Equal(1, x.Time));
    }

    [Fact]
    public void TheWindowShowsTheTimeOfTheFrameBefore()
    {
        var s = Running();
        var window = Private<BattleHudWindow>(s, "_window");
        int changes = 0;
        for (int n = 0; n < 5; n++)
        {
            int before = s.Flow!.Rules.Time;
            Step(s);
            Assert.Equal(before, window.Time);                                // 0x97000, the clock runs at 0x9A000
            if (s.Flow.Rules.Time != before) changes++;
        }
        Assert.Equal(5, changes);
    }

    [Fact]
    public void AStatusIconFollowsAFrameBehind()
    {
        var s = Running();
        var f = s.Fighters[0]!;
        int slot = -1, status = 0;
        while (slot < 0 && ++status < 0x20)                                    // the first status with an icon
        {
            if (!f.Link!.StartStatus((ushort)status)) continue;
            slot = Array.FindIndex(f.Chara!.StatusSlots.ToArray(), x => x.IconMotion >= 0);
            if (slot < 0) { f.Link.ClearStatusSlot(0); f.Link.ClearStatusSlot(1); }
        }
        log.WriteLine($"status {status:X}, slot {slot}");
        Step(s, PadButtons.Right);
        var icon = Private<Array>(s, "_statusIcons").GetValue(0, slot)!;
        int X() => (int)icon.GetType().GetProperty("X")!.GetValue(icon)!;
        int moved = 0;
        for (int n = 0; n < 20; n++)
        {
            int before = f.Move.ShownX >> 8;
            Step(s, PadButtons.Right);
            Assert.Equal(before, X());                                        // 0x80000: before the characters
            if (f.Move.ShownX >> 8 != before) moved++;
        }
        Assert.True(moved > 0, "the character walks");
    }
}
