using Jus.Game.Engine;
using Jus.Game.Scenes.Ov03;

namespace Jus.Game.Tests;

/// <summary>J Arena menu (JATopMenu_Add 0x0214D958) on the ALWidget state engine.</summary>
public sealed class JArenaMenuFlowTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public JArenaMenuFlowTests()
    {
        _game = new JusGame(_p, new TestExternals());
        AlWidgetState.InputLockAll = false;
    }

    private int Run(JArenaScene s, Func<int, PadButtons> keys, int limit = 200, Func<bool>? until = null)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, keys(n), false, 0, 0);
            _p.Input = prev;
            s.Update();
            if (s.Finished || (until?.Invoke() ?? false)) return n;
        }
        return -1;
    }

    private static JArenaTopMenu Menu(JArenaScene s) => Assert.IsType<JArenaTopMenu>(s.CurrentJob);

    [Fact]
    public void ArenaSlidesThenItemsArriveAndInputTurnsOn()
    {
        var s = new JArenaScene(_game, 0);
        s.Update();                                                   // FUN_0214CFF8 starts job 0
        var m = Menu(s);
        Assert.Equal(0x10, m.ArenaGroupFlags & 0x10);
        Assert.False(m.InputEnabled);
        int n = Run(s, _ => 0, until: () => m.InputEnabled);
        Assert.True(n > 0);
        Assert.Equal(0, m.ArenaX);
        for (int i = 0; i < 4; i++) Assert.Equal((JArenaTopMenu.ItemX, JArenaTopMenu.ItemYOf(i)), m.ItemPosition(i));
        Assert.Equal(0, m.ArenaGroupFlags & 0x10);
        Assert.Equal(0, m.ItemGroupFlags & 0x10);
        // the items arrive 0, 4, 8, 12 frames apart (+0x140 = 4): input comes after the last one's 8-frame slide
        Assert.True(n >= 8 + 12 + 8, $"input after {n} frames");
        // title show motion 2k (0x800000: 86 frames, not looping) restarts with 0x10; once it ends 0x10 clears
        // and FUN_021B3E54 binds the idle motion 2k + 1
        Assert.Equal(0x800000, m.TitleMotion(0));
        Run(s, _ => 0, limit: 90);
        Assert.Equal(0x800001, m.TitleMotion(0));
    }

    [Fact]
    public void DownMovesTheFocusAndADecidesWithTheFourFrameWait()
    {
        var s = new JArenaScene(_game, 0);
        s.Update();
        var m = Menu(s);
        Run(s, _ => 0, until: () => m.InputEnabled);
        Run(s, n => n == 1 ? PadButtons.Down : 0, limit: 2);
        Assert.Equal(1, m.Cursor);
        Assert.Contains((0x78, 3), _p.SoundLog.Effects);
        Assert.Equal(0x2A, m.Info.Message);                          // 0x0214ED04 → message 0x29 + 1
        int n = Run(s, k => k == 1 ? PadButtons.A : 0, limit: 200);
        Assert.True(n > 4);
        Assert.Contains((0x78, 0), _p.SoundLog.Effects);
        Assert.Equal(2 << 16 | 1 << 8, _game.Globals.Director.ExitCode);
    }

    /// <summary>All J Arena jobs use CommonInfo (0x021BCF1C) with title strip 1; the icon differs per job.</summary>
    [Theory]
    [InlineData(0, 0x29)]
    [InlineData(1, 0x2D)]
    [InlineData(5, 0x32)]
    [InlineData(9, 0x36)]
    [InlineData(0x11, 0x3A)]
    [InlineData(0x12, 0x3C)]
    [InlineData(0x13, 0x37)]
    public void EveryJobShowsItsHelpWindow(int job, int message)
    {
        _game.Globals.Save.SetBits(0xD, 0x9DC, 0x9E4);                // the stage every save starts with (FUN_020712C8)
        var s = new JArenaScene(_game, job);
        Run(s, _ => 0, limit: 70);
        var info = Assert.IsType<Scenes.Ov00.CommonInfo>(s.CurrentJob!.Info);
        Assert.Equal(message, info.Message);
        Assert.NotEqual("", info.LineText(0));
        if (job == 5)                                                 // 0x02151330: the round number in full-width digits
            Assert.Contains("１", string.Concat(Enumerable.Range(0, 3).Select(info.LineText)));
        CommuFriendPagesTests.Snapshot(_p, $"arena_{job:X2}");
        // the note panel (0x021BCF1C: x 0x80000) lies under the whole text line: its two edges are drawn
        uint left = _p.TopScreen.Pixels[150 * IScreen.Width + 2], right = _p.TopScreen.Pixels[150 * IScreen.Width + 253];
        Assert.Equal(left, right);
    }

    /// <summary>0x02151330..0x02151434.</summary>
    [Theory]
    [InlineData(1, "１")]
    [InlineData(9, "９")]
    [InlineData(10, "１０")]
    [InlineData(20, "２０")]
    public void TheRoundNumberIsWrittenInFullWidthDigits(int round, string expected)
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        Assert.Equal(expected, System.Text.Encoding.GetEncoding(932).GetString(JArenaRankBeforeJob.RoundText(round)));
    }

    [Theory]
    [InlineData(false, 4)]                                            // table 0x0215D498, entry 3
    [InlineData(true, 0x30)]                                          // FUN_021502D8
    public void TheFourthTournamentExplainsWhetherItIsOpen(bool open, int message)
    {
        if (open) _game.Globals.Save.Image.Data[SaveImage.ProgressFlagsOffset] |= 0x40;
        var s = new JArenaScene(_game, 1);
        s.Update();
        var m = Assert.IsType<JArenaRankMenuJob>(s.CurrentJob);
        Run(s, _ => 0, until: () => m.InputEnabled);
        Run(s, n => n % 6 == 1 ? PadButtons.Down : 0, limit: 200, until: () => m.FocusedItem == 3);
        Assert.Equal(message, m.Message);
        Run(s, _ => 0, limit: 10);
        CommuFriendPagesTests.Snapshot(_p, open ? "arena_fourth_open" : "arena_fourth_locked");
        Run(s, n => n == 1 ? PadButtons.Down : 0, limit: 4);
        Assert.Equal(0x31, m.Message);
    }

    [Fact]
    public void VsAiResetsTheBattleSetup()
    {
        var s = new JArenaScene(_game, 2 << 8);                      // cursor 2 remembered
        s.Update();
        var m = Menu(s);
        Assert.Equal(2, m.Cursor);
        Run(s, _ => 0, until: () => m.InputEnabled);
        Run(s, k => k == 1 ? PadButtons.A : 0);
        Assert.Equal(3 << 16 | 2 << 8, _game.Globals.Director.ExitCode);
        Assert.Equal(1, _game.Globals.Battle.I32(0));
        Assert.Equal(0x116F, _game.Globals.Battle.I32(0x1C));
    }

    [Fact]
    public void RankingStartsJob1InsideTheScene()
    {
        var s = new JArenaScene(_game, 0);
        s.Update();
        var m = Menu(s);
        Run(s, _ => 0, until: () => m.InputEnabled);
        Run(s, k => k == 1 ? PadButtons.A : 0, until: () => s.CurrentJob is not JArenaTopMenu);
        s.Update();
        Assert.IsType<JArenaRankMenuJob>(s.CurrentJob);
        Assert.Equal(1, s.Job);
        Assert.False(s.Finished);
    }

    [Fact]
    public void BPressesTheBackButtonAfterItsPressMotion()
    {
        var s = new JArenaScene(_game, 1 << 8);
        s.Update();
        var m = Menu(s);
        Run(s, _ => 0, until: () => m.InputEnabled);
        int n = Run(s, k => k == 1 ? PadButtons.B : 0);
        Assert.True(n > 4);
        Assert.Equal(0x20 << 16 | 1 << 8, _game.Globals.Director.ExitCode);
        Assert.Equal([(0x78, 1), (0x78, 1)], _p.SoundLog.Effects);
    }

    [Fact]
    public void HoldingDownRepeatsAfterFifteenFramesThenEveryFour()
    {
        var s = new JArenaScene(_game, 0);
        s.Update();
        var m = Menu(s);
        Run(s, _ => 0, until: () => m.InputEnabled);
        var cursors = new List<int>();
        var prev = default(InputState);
        for (int n = 1; n <= 20; n++)
        {
            prev = InputState.Next(prev, PadButtons.Down, false, 0, 0);
            _p.Input = prev;
            s.Update();
            cursors.Add(m.Cursor);
        }
        // frame 1: trigger; held > 0xF frames: repeat at 16, then when (count − 0xF) % 4 == 0 (19)
        Assert.Equal(1, cursors[0]);
        Assert.Equal(1, cursors[14]);
        Assert.Equal(2, cursors[15]);
        Assert.Equal(2, cursors[17]);
        Assert.Equal(3, cursors[18]);
    }

    /// <summary>One stylus tap (down for a frame, then up for a frame).</summary>
    private void Tap(JArenaScene s, int x, int y)
    {
        _p.Input = InputState.Next(InputState.Next(default, 0, false, 0, 0), 0, true, x, y);
        s.Update();
        _p.Input = InputState.Next(_p.Input, 0, false, 0, 0);
        s.Update();
    }

    /// <summary>FUN_021B6FE4: an item takes the focus with the first tap (box 0x0215DB50) and is pressed by the second; the
    /// back button (0x0215DB58) is pressed at once.</summary>
    [Fact]
    public void TheTopMenuTakesTheStylus()
    {
        var s = new JArenaScene(_game, 0);
        s.Update();
        var m = Menu(s);
        Run(s, _ => 0, until: () => m.InputEnabled);
        var (x, y) = m.ItemPosition(2);
        Tap(s, x + 0x40, y);                                          // the right edge is outside
        Assert.Equal(0, m.Cursor);
        Tap(s, x + 0x3F, y + 0xE);
        Assert.Equal(2, m.Cursor);
        Assert.True(m.InputEnabled);
        Tap(s, x - 0x40, y - 0xE);
        Assert.Contains((0x78, 0), _p.SoundLog.Effects);
        Assert.True(Run(s, _ => 0, limit: 200) > 0);

        s = new JArenaScene(_game, 0);
        s.Update();
        var back = Menu(s);
        Run(s, _ => 0, until: () => back.InputEnabled);
        Tap(s, 0xD0, 0xB0);
        Assert.Contains((0x78, 1), _p.SoundLog.Effects);
        Assert.True(Run(s, _ => 0, limit: 200) > 0);
    }

    /// <summary>Boxes 0x0215DCD8 / 0x0215DCE0 (rank menu) and 0x0215E738 (the choice after a match).</summary>
    [Fact]
    public void TheOtherMenusTakeTheStylusToo()
    {
        _game.Globals.Save.SetBits(0xD, 0x9DC, 0x9E4);
        var s = new JArenaScene(_game, 1);
        s.Update();
        var rank = Assert.IsType<JArenaRankMenuJob>(s.CurrentJob);
        Run(s, _ => 0, until: () => rank.InputEnabled);
        Tap(s, 184, 42 + 27 * 2);
        Assert.Equal(2, rank.FocusedItem);
        Tap(s, 0xFF, 0xBF);
        Assert.Contains((0x78, 1), _p.SoundLog.Effects);
        Assert.True(Run(s, _ => 0, until: () => s.CurrentJob is JArenaTopMenu) > 0);

        s = new JArenaScene(_game, 0x12);
        s.Update();
        var choice = Assert.IsType<JArenaAfterSelectJob>(s.CurrentJob);
        Run(s, _ => 0, until: () => choice.InputEnabled);
        int first = choice.Cursor, other = first == 0 ? 1 : 0;
        Tap(s, 168, 76 + 32 * other);
        Assert.Equal(other, choice.Cursor);
        _p.SoundLog.Effects.Clear();
        Tap(s, 168, 76 + 32 * other);
        Assert.Contains((0x78, 0), _p.SoundLog.Effects);
        Assert.False(choice.InputEnabled);
    }

    /// <summary>JARankBtlBef_Add 0x021503E0: direction plate and emblem first, then the three plates 4 frames apart, the digits on
    /// the number plate, the round-20 plate last; input only then.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    [InlineData(20)]
    public void TheMatchAnnouncementArrivesInOrder(int round)
    {
        _game.Globals.Save.SetBits(0xD, 0x9DC, 0x9E4);
        ArenaTournamentWork.Refresh(_game.Globals);
        if (round > 1)
        {
            ArenaTournamentSetup.Prepare(_game, 0);
            for (int i = 0; i < 20; i++)                              // the round before has ended
            {
                var entry = _game.Globals.Save.Image.Data.AsSpan(ArenaTournamentSetup.Base(0) + 0xC30 + 4 * i, 4);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(entry,
                    System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(entry) & ~ArenaTournamentSetup.UsedBit);
            }
            _game.Globals.Save.Image.Data[ArenaTournamentWork.Offset(0)] = (byte)(round - 1);
            ArenaTournamentWork.Refresh(_game.Globals);
        }
        var s = new JArenaScene(_game, 5);
        s.Update();
        var m = Assert.IsType<JArenaRankBeforeJob>(s.CurrentJob);
        Assert.Equal(round, m.Round);
        Assert.Equal(round < 10 ? [-12] : new[] { -6, -20 }, m.DigitOffsets);
        Assert.Null(m.EmblemAngle);
        Assert.True(Run(s, _ => 0, until: () => m.DirectionX == 0) >= 8);
        Assert.Equal(172 + 0xC0, m.PlatePosition(2).X);
        Assert.False(m.Ready);
        Run(s, _ => 0, until: () => m.PlatePosition(0).X == 172);
        Assert.NotNull(m.EmblemAngle);
        Assert.True(m.PlatePosition(1).X > 172 && m.PlatePosition(2).X > m.PlatePosition(1).X);
        Assert.False(m.Ready);
        Run(s, _ => 0, until: () => m.Ready);
        Assert.True(m.Ready);
        Assert.Equal(172, m.PlatePosition(2).X);
        Assert.Equal(round >= 20, m.FinalShown);
        CommuFriendPagesTests.Snapshot(_p, $"arena_round{round}");
        Run(s, n => n == 1 ? PadButtons.A : 0, limit: 200);
        Assert.True(s.Finished);
        Assert.False(AlWidgetState.InputLockAll);
    }

    /// <summary>"2DRot" keys 0 / 0x4000 / 0x8000 / 0xC000 at 0 / 0x1E / 0x3C / 0x5A of 0x78 frames.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(15, 0x2000)]
    [InlineData(0x1E, 0x4000)]
    [InlineData(0x5A, 0xC000)]
    public void TheEmblemTurnsOnceIn120Frames(int frame, int angle) => Assert.Equal(angle, JArenaDirectionPage.Turn(frame));

    /// <summary>JARankBtlAft_Add 0x021517CC: the button works as soon as the direction plate is there; the second plate follows the
    /// first one's motion; leaving fades the auxiliary sequence out (0x02152334).</summary>
    [Fact]
    public void TheCountingPageCanBeLeftBeforeItsPlatesAreThere()
    {
        var s = new JArenaScene(_game, 9);
        s.Update();
        var m = Assert.IsType<JArenaRankAfterJob>(s.CurrentJob);
        Run(s, _ => 0, until: () => m.Ready);
        Assert.Equal(0, m.DirectionX);
        Assert.False(m.SecondShown);
        Assert.Equal(0x820011, m.PlateMotion);
        Run(s, _ => 0, until: () => m.SecondShown);
        Assert.True(m.SecondShown);
        Run(s, _ => 0, limit: 3);
        Assert.Equal(0x820012, m.PlateMotion);
        CommuFriendPagesTests.Snapshot(_p, "arena_after");
    }
}
