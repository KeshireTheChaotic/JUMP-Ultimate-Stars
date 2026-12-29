using Jus.Game;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Tests;

public sealed class EndingTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public EndingTests() => _game = new JusGame(_p, new TestExternals());

    private int Run(EndingScene s, Func<int, PadButtons>? input = null, int limit = 6000)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, input?.Invoke(n) ?? 0, false, 0, 0);
            _p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    /// <summary>The series with koma in the save (+0x8E4).</summary>
    private EndingPiece Piece(params int[] series)
    {
        var data = _game.Globals.Save.Image.Data;
        data.AsSpan(0x8E4, 8).Clear();
        foreach (int s in series) data[0x8E4 + s / 8] |= (byte)(1 << s % 8);
        return new EndingPiece(_game);
    }

    private void Snapshot(EndingPiece p, string name)
    {
        if (Environment.GetEnvironmentVariable("JUS_COMMU_SNAPSHOT") is not { Length: > 0 } dir) return;
        p.Draw(_p.TopScreen, _p.BottomScreen);
        Directory.CreateDirectory(dir);
        foreach (var (s, n) in new[] { (_p.TopScreen, "top"), (_p.BottomScreen, "bottom") })
            File.WriteAllBytes(Path.Combine(dir, $"{name}_{n}.bgra"), System.Runtime.InteropServices.MemoryMarshal.AsBytes<uint>(s.Pixels.ToArray()).ToArray());
    }

    [Fact]
    public void EverySeriesGetsAPageOnAlternatingScreens()
    {
        // 23 Dragon Ball (a battle character), 9 Cobra (the ending's own pictures), 1 (two lines), 41 One Piece
        var p = Piece(1, 9, 23, 41);
        Assert.Equal(4, p.SeriesCount);
        p.Start();
        var seen = new List<(int Series, bool Swapped, int? Character)>();
        string last = "";
        int n = 0;
        for (; n < 4000 && !p.RequestStaffRoll; n++)
        {
            p.Update();
            string task = p.TaskName;
            if (task != last)
            {
                if (task == "StartCharacter")
                {
                    seen.Add((p.CurrentSeries, p.ScreensSwapped, p.Character));
                    Assert.True(p.TextShown);
                    Assert.False(p.TitleShown);
                }
                if (task == "WaitTitle") { Assert.True(p.TitleShown); Assert.False(p.TextShown); }
                if (last == "LeavePage") { Assert.False(p.TitleShown); Assert.False(p.TextShown); }
                last = task;
            }
            if (n is 60 or 150 || n > 150 && n % 40 == 0) Snapshot(p, $"piece{n:D4}");
        }
        Assert.Equal([(1, false, -1), (9, true, -1), (23, false, 0), (41, true, 12)], seen);
        Assert.True(p.RequestStaffRoll);
    }

    [Fact]
    public void APageTakes16FramesThenTextThenTitleUntilFrame121()
    {
        var p = Piece(23);
        p.Start();
        var frames = new Dictionary<string, int>();
        for (int n = 0; n < 2000 && !p.RequestStaffRoll; n++) { frames[p.TaskName] = frames.GetValueOrDefault(p.TaskName) + 1; p.Update(); }
        Assert.Equal(17, frames["StartCharacter"]);                  // one whole engine frame and 16 of the task
        Assert.Equal(44, frames["ShowTitle"]);                       // counter 0x2C
        Assert.Equal(17, frames["WaitTitle"]);                       // the fader
        Assert.Equal(121 - 44 - 17, frames["HoldPage"]);             // counter 0x79, from the text on
        Assert.Equal(17, frames["LeavePage"]);
    }

    [Fact]
    public void EveryPageOfTheGameLoads()
    {
        var p = Piece([.. Enumerable.Range(1, 41)]);
        Assert.Equal(41, p.SeriesCount);
        p.Start();
        var characters = new Dictionary<int, int>();
        for (int n = 0; n < 12000 && !p.RequestStaffRoll; n++)
        {
            p.Update();
            if (p.TaskName == "HoldPage") characters[p.CurrentSeries] = p.Character ?? -2;
        }
        Assert.True(p.RequestStaffRoll);
        Assert.Equal(41, characters.Count);
        Assert.DoesNotContain(-2, characters.Values);
        Assert.Equal(38, characters[29]);                            // 0x0215FF5C: 37 → 38
        Assert.Equal(67, characters[10]);                            // 66 → 67
    }

    [Fact]
    public void WithoutKomaThePagesAreSkipped()
    {
        var p = Piece();
        Assert.Equal(0, p.SeriesCount);
        p.Start();
        int n = 0;
        while (!p.RequestStaffRoll && n < 2000) { p.Update(); n++; }
        Assert.InRange(n, 1, 1999);
    }

    [Fact]
    public void StartSkipsToTheCopyrightOnlyAfterTheEndingWasSeen()
    {
        var s = new EndingScene(_game);
        Run(s, n => n == 20 ? PadButtons.Start : 0, limit: 60);
        Assert.Equal(0, s.Part);                                     // flag 8 clear: no skip

        _game.Globals.Save.ProgressFlags |= 8;
        var t = new EndingScene(_game);
        Run(t, n => n == 20 ? PadButtons.Start : 0, limit: 60);
        Assert.Equal(2, t.Part);
        Assert.NotNull(t.Copyright);
    }

    [Fact]
    public void CopyrightStripsScrollUpAndTheSceneEnds()
    {
        _game.Globals.Save.ProgressFlags |= 8;
        var s = new EndingScene(_game);
        Run(s, n => n == 20 ? PadButtons.Start : 0, limit: 60);      // part 2 started (fade-in done after 17 frames)
        var c = s.Copyright!;
        int y0 = c.StripY(0);
        Run(s, limit: 2);
        Assert.Equal(y0 - 0x1000, c.StripY(0));                       // 0.5 px per frame
        Assert.True(c.StripVisible(0));
        Assert.False(c.StripVisible(4));
        Assert.Contains(_p.BottomScreen.Pixels.ToArray(), px => px != 0xFF000000);
        int n = Run(s);
        // the last strip starts at y = 1216 and is hidden below −256: 2944 frames, then the fade out
        Assert.InRange(n, 2900, 3000);
    }
}
