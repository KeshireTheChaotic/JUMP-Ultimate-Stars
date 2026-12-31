using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Tests;

/// <summary>Checks for the stand-ins replaced from the RE code (motion time step FUN_0201BDEC, the ov12 list
/// box FUN_021AE8DC / FUN_021AE228, AutoSave_Add 0x02075A84).</summary>
public sealed class Ov00EngineStandInTests
{
    [Fact]
    public void LoopingMotionWrapsAtItsLengthAndOthersHold()
    {
        // FUN_0201BDEC: loop → time −= length once time ≥ length (FUN_02013A3C); otherwise clamp to the length
        var loop = new SpriteMotion(1, 3, [(0, 0)], Loop: true);
        var hold = new SpriteMotion(2, 3, [(0, 0)]);
        SpriteMotionTime a = default, b = default;
        var seqA = new List<int>();
        var seqB = new List<int>();
        var ended = new List<bool>();
        for (int i = 0; i < 5; i++)
        {
            a.Step(loop, loop.Loop);
            b.Step(hold, hold.Loop);
            seqA.Add(a.Frame);
            seqB.Add(b.Frame);
            ended.Add(b.Ended);
        }
        Assert.Equal([1, 2, 0, 1, 2], seqA);
        Assert.Equal([1, 2, 3, 3, 3], seqB);
        Assert.Equal([false, false, false, true, true], ended);          // one step after the last frame was reached
        Assert.False(a.Ended);
    }

    [Fact]
    public void AMotionRunsBetweenItsMarkersUntilItIsSentOn()
    {
        // 0x0201F7EC on the guard motion's markers (0: 0, 4: FF00, 6: FF80, length 12), then vfunc 0xFC = 0x0201C06C
        var m = new SpriteMotion(3, 12, [(0, 0)]) { Markers = [(0, 0), (4, 0xFF00), (6, 0xFF80)] };
        SpriteMotionTime t = default;
        var times = new List<int>();
        var shown = new List<int>();
        for (int i = 0; i < 10; i++)
        {
            t.Step(m, m.Loop);
            times.Add(t.Frame);
            shown.Add(t.Shown);
        }
        Assert.Equal([1, 2, 3, 4, 5, 4, 5, 4, 5, 4], times);
        Assert.Equal([0, 1, 2, 3, 4, 4, 4, 4, 4, 4], shown);             // evaluated again after going back
        t.NextMarker(m);
        Assert.Equal((6, 6), (t.Frame, t.Previous));
        for (int i = 0; i < 6; i++) t.Step(m, m.Loop);
        Assert.Equal((12, false), (t.Frame, t.Ended));
        t.Step(m, m.Loop);
        Assert.Equal((12, true), (t.Frame, t.Ended));
    }

    [Fact]
    public void HelperListWrapsWithUpBecauseWrapFlagIsSet()
    {
        // OptionInfoChara_Create sets list box +0x140 = 1: Up on the first entry goes to the last (FUN_021AE8DC)
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new OptionScene(game);
        var keys = new Dictionary<int, PadButtons> { [20] = PadButtons.Down, [22] = PadButtons.Down, [24] = PadButtons.Down, [26] = PadButtons.A };
        var prev = default(InputState);
        for (int n = 1; n <= 50; n++)
        {
            prev = InputState.Next(prev, keys.GetValueOrDefault(n), false, 0, 0);
            p.Input = prev;
            s.Update();
        }
        var sub = Assert.IsType<InfoCharaScreen>(s.SubScreen);
        Assert.Equal(0, sub.Selected);
        for (int n = 1; n <= 3; n++)
        {
            prev = InputState.Next(prev, n == 2 ? PadButtons.Up : 0, false, 0, 0);
            p.Input = prev;
            s.Update();
        }
        Assert.Equal(sub.Entries.Count, sub.Selected);                // the close entry (last row)
    }

    private static int RunOption(FakePlatform p, OptionScene s, Func<int, PadButtons> keys, int limit)
    {
        var prev = p.Input;
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, keys(n), false, 0, 0);
            p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    [Fact]
    public void EraseConfirmationStartsOnNoAndNeedsLeftThenA()
    {
        // CommonWindow type 1 (bin/commwin.bin 0x79 / 0x7A): cursor 1 = no (FUN_021BAD90); yes = button 0 (FUN_021BACFC)
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new OptionScene(game);
        RunOption(p, s, n => n switch { 20 => PadButtons.Up, 22 => PadButtons.A, _ => 0 }, 50);
        var sub = Assert.IsType<SaveDeleteScreen>(s.SubScreen);
        RunOption(p, s, n => n == 2 ? PadButtons.A : 0, 3);
        Assert.Equal(0x79, sub.ConfirmMessage);
        RunOption(p, s, _ => 0, 12);                                  // open slide (8 frames) + setup
        Assert.True(sub.Window.Waiting);
        Assert.Equal(1, sub.Window.Cursor);
        RunOption(p, s, n => n switch { 1 => PadButtons.Left, 3 => PadButtons.A, _ => 0 }, 20);
        Assert.Equal(0x7A, sub.ConfirmMessage);
        int n = RunOption(p, s, n => n switch { 14 => PadButtons.Left, 16 => PadButtons.A, _ => 0 }, 300);
        Assert.True(n > 0);
        Assert.Equal(5, game.Globals.Director.ExitCode);
    }

    [Fact]
    public void EraseConfirmationAWithoutMovingAnswersNo()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new OptionScene(game);
        RunOption(p, s, n => n switch { 20 => PadButtons.Up, 22 => PadButtons.A, _ => 0 }, 50);
        var sub = Assert.IsType<SaveDeleteScreen>(s.SubScreen);
        RunOption(p, s, n => n switch { 2 => PadButtons.A, 16 => PadButtons.A, _ => 0 }, 40);
        Assert.Equal(0, sub.ConfirmMessage);                         // closed with "no"
        Assert.False(s.Finished);
    }

    [Fact]
    public void TopMenuBackRunsItsHandlerWhenThePressMotionEnds()
    {
        // B → SetState(4) starts 0x510001; 0x021B54C4 clears flag 4 at the motion's end → 0x02155C00 (SE 0x78/1)
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var s = new TopMenuScene(game, 0);
        var prev = default(InputState);
        int pressFrame = 40, seFrame = -1, n;
        for (n = 1; n <= 400 && !s.Finished; n++)
        {
            prev = InputState.Next(prev, n == pressFrame ? PadButtons.B : 0, false, 0, 0);
            p.Input = prev;
            s.Update();
            if (seFrame < 0 && p.SoundLog.Effects.Contains((0x78, 1))) seFrame = n;
        }
        Assert.True(s.Finished);
        Assert.Equal(8, game.Globals.Director.ExitCode);
        Assert.True(seFrame > pressFrame);                            // not in the press frame
        Assert.False(AlWidgetState.InputLockAll);                     // released by 0x02155C00 (FUN_021B65CC)
    }

    private static Widget ShowChild(int fromX)
    {
        // OptionSaveDelete-style code-built show motion: Position keys at frames 0 and 8 ('LI'), id 1, states 0x10..
        var w = new Widget();
        var m = new DynamicMotionSet();
        w.DynamicMotions = m;
        w.SetPixelPosition(fromX, 0);
        m.AddPositionKey(w, 0);
        w.SetPixelPosition(0, 0);
        m.AddPositionKey(w, 8);
        m.SetCurve(LinearInterpolator.Linear);
        m.SetId(1);
        w.State.SetShowMotion(1);
        return w;
    }

    [Fact]
    public void GroupShowStaggersChildrenAndClearsWhenAllMotionsEnd()
    {
        var stage = new Stage();
        var group = stage.Add(new Widget { IsGroup = true, ChildDelay = 2 });
        var kids = new[] { group.Add(ShowChild(100)), group.Add(ShowChild(100)), group.Add(ShowChild(100)) };
        // the group's own show motion (a group without one never ends: the shared null motion DMOT 0x0209CD90
        // keeps its ended flag clear, so 0x021B54C4 never clears the parent)
        var gm = new DynamicMotionSet();
        group.DynamicMotions = gm;
        gm.AddPositionKey(group, 0);
        gm.AddPositionKey(group, 1);
        gm.SetId(1);
        group.State.SetShowMotion(1);
        int ended = 0;
        group.State.OnEnd(0x10, () => ended++);
        Assert.True(group.State.SetState(group, 0x10));               // 0x021B7B4C: delays 0, 2, 4
        var started = new int[3];
        for (int f = 1; f <= 30; f++)
        {
            stage.Update();
            for (int i = 0; i < 3; i++)
                if (started[i] == 0 && (kids[i].State.Flags & 0x10) != 0) started[i] = f;
        }
        Assert.Equal([1, 3, 5], started);                             // delay 0 handled in the posting frame
        Assert.All(kids, k => Assert.Equal(0, k.State.Flags & 0x10));
        Assert.All(kids, k => Assert.Equal(0, k.X));                  // keys end at x = 0
        Assert.Equal(0, group.State.Flags & 0x10);
        Assert.Equal(1, ended);
    }

    [Fact]
    public void ReverseOrderWhenChildDelayIsNegative()
    {
        var stage = new Stage();
        var group = stage.Add(new Widget { IsGroup = true, ChildDelay = -3 });
        var kids = new[] { group.Add(ShowChild(50)), group.Add(ShowChild(50)) };
        group.State.SetState(group, 0x10);
        stage.Update();
        Assert.NotEqual(0, kids[1].State.Flags & 0x10);                // last child first
        Assert.Equal(0, kids[0].State.Flags & 0x10);
        for (int f = 0; f < 3; f++) stage.Update();
        Assert.NotEqual(0, kids[0].State.Flags & 0x10);
    }

    [Fact]
    public void LeafWithoutStateMotionClearsShowAtOnce()
    {
        var w = new Widget();
        int ends = 0;
        w.State.OnEnd(0x10, () => ends++);
        w.State.SetState(w, 0x10);
        Assert.Equal(0, w.State.Flags & 0x10);
        Assert.Equal(1, ends);
    }

    [Fact]
    public void PadRepeatStartsAfter15FramesThenEvery4()
    {
        var r = new PadRepeat();
        var hits = new List<int>();
        for (int f = 1; f <= 30; f++) if (r.Update(1) != 0) hits.Add(f);
        Assert.Equal([16, 19, 23, 27], hits);
    }

    private static List<int?> RunAutoSave(JusGame game, AutoSaveTask t, Func<int, PadButtons>? press = null, int limit = 400)
    {
        var p = (FakePlatform)game.Platform;
        var seen = new List<int?>();
        for (int n = 0; !t.Finished && !game.Halted && n < limit; n++)
        {
            p.Input = InputState.Next(p.Input, press?.Invoke(n) ?? 0, false, 0, 0);
            t.Update();
            if (seen.Count == 0 || seen[^1] != t.Message) seen.Add(t.Message);
        }
        return seen;
    }

    [Fact]
    public void AutoSaveFadesInSavesThenFadesOut()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        game.Globals.Save.AutoSaveRequested = true;
        var t = new AutoSaveTask(game, 0);
        Assert.False(game.Globals.SoftResetEnabled);                  // FUN_0206dcdc(0)
        Assert.Equal([0x10, null], RunAutoSave(game, t));
        Assert.True(t.Finished);
        Assert.Equal(1, p.SaveFile.Flushes);
        Assert.False(game.Globals.Save.AutoSaveRequested);
        Assert.True(game.Globals.SoftResetEnabled);                   // FUN_0206dcdc(1)
    }

    [Fact]
    public void AutoSaveWithArgumentOneWaitsForItsMessage()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        var t = new AutoSaveTask(game, 1);
        RunAutoSave(game, t);
        Assert.False(t.Finished);                                     // 0x02075D00 waits for the window
        Assert.Equal(0x7B, t.Message);
        Assert.Equal([(0x78, 0xB)], p.SoundLog.Effects);
        RunAutoSave(game, t, n => n == 1 ? PadButtons.A : 0, 60);
        Assert.True(t.Finished);
    }

    [Fact]
    public void TheWaitMarksDotsStayWhenTheSaveIsDone()
    {
        var p = new FakePlatform();
        var t = new AutoSaveTask(new JusGame(p, new TestExternals()), 0);
        var dots = new List<int>();                                   // 9 orange pixels each
        for (int n = 0; n < 400 && t.Message is not null; n++)
        {
            t.Update();
            int count = 0;
            foreach (uint c in p.BottomScreen.Pixels) if ((c >> 16 & 0xFF) > 200 && (c >> 8 & 0xFF) < 110 && (c & 0xFF) < 80) count++;
            dots.Add(count);
        }
        while (dots[^1] == 0) dots.RemoveAt(dots.Count - 1);
        Assert.True(dots.Distinct().Count() > 2);                     // it counts while the save is written
        Assert.All(dots[^12..], c => Assert.Equal(dots[^1], c));      // 0x021BAD88(0) only stops that: 8 frames, then it slides out
    }

    private sealed class NoSave : ISaveStorage
    {
        public int Size => 0;
        public void Read(int offset, Span<byte> destination) => destination.Clear();
        public void Write(int offset, ReadOnlySpan<byte> source) => throw new InvalidOperationException();
        public void Flush() { }
    }

    [Fact]
    public void AFailedAutoSaveStopsTheGame()
    {
        var p = new FakePlatformWithSave(new NoSave());
        var game = new JusGame(p, new TestExternals());
        var t = new AutoSaveTask(game, 0);
        for (int n = 0; n < 400 && !game.Halted; n++) t.Update();
        Assert.True(game.Halted);
        Assert.False(t.Finished);
        Assert.Equal(0x11, t.Message);
        Assert.Equal(1, ((RecordingSound)p.Sound).StopAlls);
    }
}
