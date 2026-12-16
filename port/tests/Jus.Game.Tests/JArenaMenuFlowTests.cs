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
}
