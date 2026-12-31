using System.Buffers.Binary;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Tests;

/// <summary>Menu sounds and music as the original plays them (compared in melonDS, 2026-12-30). Besides a button's own sound, the
/// key itself has one in some scenes: table 0x021D5180, filled by 0x021B7260 and played by 0x021B7714.</summary>
public sealed class MenuSoundTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private InputState _prev;

    public MenuSoundTests() => _game = new JusGame(_p, new TestExternals());

    private void Run(Action update, int frames, PadButtons held = 0, (int X, int Y)? pen = null)
    {
        for (int n = 0; n < frames; n++)
        {
            _prev = InputState.Next(_prev, held, pen is not null, pen?.X ?? 0, pen?.Y ?? 0);
            _p.Input = _prev;
            update();
        }
    }

    private int Count(int sound) => _p.SoundLog.Effects.Count(e => e == (0x78, sound));

    [Theory]                                                                   // 0x02158A00, jump table 0x02158A18
    [InlineData(0, 0x2F)]
    [InlineData(5, 0x2F)]
    [InlineData(7, 4)]
    [InlineData(8, 5)]
    [InlineData(10, 5)]                                                        // the password page
    public void TheDeckListsMusicDependsOnItsMode(int mode, int music)
    {
        _ = new DeckSelectScene(_game, mode);
        Assert.Equal(("music", music, 0), Assert.Single(_p.SoundLog.AudioCalls, c => c.Kind == "music"));
    }

    [Fact]
    public void LeftAndRightInTheOptionsSoundTwiceOnAnArrowRow()
    {
        var s = new OptionScene(_game);
        Run(s.Update, 20);
        Run(s.Update, 1, PadButtons.Down);
        Run(s.Update, 1);
        Assert.Equal(1, s.Focus);
        int before = Count(3);
        Run(s.Update, 1, PadButtons.Right);
        Assert.Equal(before + 2, Count(3));                                    // the arrow's own, and 0x10 -> 0x30078 (0x02157138)
    }

    [Fact]
    public void TheRankingListsTabsAndBackKeySoundTwice()
    {
        _game.Globals.Save.ProgressFlags |= 0xF0040;
        var s = new JArenaRankingListScene(_game, 0x0102);
        Run(s.Update, 30);
        int before = Count(3);
        Run(s.Update, 1, pen: (0x14 + 4, 0x1C));                                 // the first tab
        Assert.Equal((0, before + 1), (s.Group, Count(3)));                    // the list gets the focus back
        Run(s.Update, 1);
        Assert.Equal(before + 2, Count(3));                                    // 0x02156CE4 redraws the tabs
        Run(s.Update, 10);
        Assert.Equal(before + 2, Count(3));
        Run(s.Update, 1, PadButtons.B);
        Assert.Equal(2, Count(1));                                             // the button's own, and 0x20 -> 0x10078 (0x02154154)
    }

    [Fact]
    public void TheMissionPagesBackKeySoundsTwiceButNotATouch()
    {
        var save = _game.Globals.Save.Image.Data;
        (save[0xA80], save[0xA88]) = (0x05, 0x04);
        var s = new JArenaMissionTryScene(_game, 0);
        Run(s.Update, 40);
        Run(s.Update, 1, PadButtons.B);
        Assert.Equal(2, Count(1));                                             // 0x0214FE1C
    }

    [Fact]
    public void LeavingTheMissionResultFadesTheMusic()
    {
        _game.Globals.Stage.Raw[0] = 2;
        BinaryPrimitives.WriteInt32LittleEndian(_game.Globals.Battle.Raw.AsSpan(0x10), 0);
        var s = new JArenaMissionResultScene(_game);
        Run(s.Update, 20);
        _p.Clock += ResultMissionPanel.BannerDelay + TimeSpan.FromMilliseconds(1);
        Run(s.Update, 20);
        Run(s.Update, 1, PadButtons.A);
        for (int n = 0; n < 60 && !s.Finished; n++) Run(s.Update, 1);
        Assert.True(s.Finished);
        Assert.Contains(("fade", 8, 0), _p.SoundLog.AudioCalls);               // 0x02153DB0
    }
}
