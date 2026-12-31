using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov02;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>Scene 5, DeckCheck (ov02 DeckCheck_Add 0x0215A038 and its tasks).</summary>
public sealed class DeckCheckTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public DeckCheckTests() => _game = new JusGame(_p, new TestExternals());

    /// <summary>A J Galaxy fixed deck (FUN_020708E4 source 3) in battle deck copy 0, as the stage-info confirm leaves it.</summary>
    private DeckCheckScene New(int mode = 0, int deck = 0)
    {
        BattleSetup.FillCopy(_game, 0, 3, deck);
        return new DeckCheckScene(_game, mode);
    }

    private int Run(DeckCheckScene s, Func<int, PadButtons>? input = null, int limit = 300, (int X, int Y)? touchAt = null, int touchFrame = -1)
    {
        var prev = default(InputState);
        for (int n = 1; n <= limit; n++)
        {
            prev = InputState.Next(prev, input?.Invoke(n) ?? 0, n == touchFrame, touchAt?.X ?? 0, touchAt?.Y ?? 0);
            _p.Input = prev;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    [Fact]
    public void TheWindowSlidesInBeforeInputIsAccepted()
    {
        var s = New();
        Assert.Equal(DeckCheckScene.WindowStartX, s.WindowX);
        // Start on frame 5 comes while the window is still sliding (0x0215AC14: +0x20000 per frame)
        Assert.Equal(-1, Run(s, n => n == 5 ? PadButtons.Start : 0, limit: 8));
        Assert.Equal(DeckCheckScene.WindowStartX + 8 * DeckCheckScene.WindowStep, s.WindowX);
        Assert.Equal(DeckCheckScene.Phase.Slide, s.State);
        Assert.Empty(_p.SoundLog.Effects);
        Run(s, limit: 1);                                       // frame 9: x would be +32 px → 0, input on
        Assert.Equal(0, s.WindowX);
        Assert.Equal(DeckCheckScene.Phase.Ready, s.State);
        Assert.Equal(9, s.Counter);                             // 0x0215ACB0 ran every frame
        CommuFriendPagesTests.Snapshot(_p, "deckcheck");
    }

    [Fact]
    public void StartConfirmsWithExitOne()
    {
        var s = New();
        Run(s, limit: 10);
        int n = Run(s, n => n == 1 ? PadButtons.Start : 0);
        Assert.True(n > 0);
        Assert.Equal(1, s.ExitCode);
        Assert.Equal(1, _game.Globals.Director.ExitCode);       // DAT_020AFCB8 = +0x54
        Assert.Equal([(0x78, 0)], _p.SoundLog.Effects);
        // pressed motion 0x800003 (4 frames) → handler, one frame for 0x0215AD08, then the fade to black (9 frames)
        Assert.InRange(n, 4 + 1 + 9, 4 + 2 + 9);
        Assert.False(AlWidgetState.InputLockAll);
    }

    [Fact]
    public void BGoesBackWithExitZeroAndTheBackgroundStopsAfterThePress()
    {
        var s = New();
        Run(s, limit: 10);
        Run(s, n => n == 1 ? PadButtons.B : 0, limit: 1);
        Assert.Equal(DeckCheckScene.Phase.Pressed, s.State);    // pressed motion 0x510001 plays, the task is still 0x0215ACB0
        for (int i = 0; i < 100 && s.State == DeckCheckScene.Phase.Pressed; i++) Run(s, limit: 1);
        Run(s, limit: 1);                                       // 0x0215AD08
        Assert.Equal(DeckCheckScene.Phase.FadeOut, s.State);
        int counter = s.Counter;
        Assert.True(Run(s) > 0);
        Assert.Equal(counter, s.Counter);                       // the task left 0x0215ACB0
        Assert.Equal(0, _game.Globals.Director.ExitCode);
        Assert.Equal([(0x78, 1)], _p.SoundLog.Effects);
    }

    [Fact]
    public void TouchPressesTheButtonsInsideTheirBoxes()
    {
        var s = New();
        Run(s, limit: 10);
        Assert.Equal(-1, Run(s, touchAt: (100, 100), touchFrame: 1, limit: 20));   // outside both boxes
        Assert.Equal(-1, Run(s, touchAt: (DeckCheckScene.OkX - 0x74, DeckCheckScene.OkY + 10), touchFrame: 1, limit: 20));   // 0x021B1398: the bottom edge is outside
        Assert.True(Run(s, touchAt: (DeckCheckScene.OkX - 0x74, DeckCheckScene.OkY + 9), touchFrame: 1) > 0);
        Assert.Equal(1, _game.Globals.Director.ExitCode);

        var t = new DeckCheckScene(new JusGame(_p, new TestExternals()), 0);
        Run(t, limit: 10);
        Assert.True(Run(t, touchAt: (DeckCheckScene.BackX - 0x31, DeckCheckScene.BackY - 0x11), touchFrame: 1) > 0);
        Assert.Equal(0, t.ExitCode);
    }

    [Fact]
    public void TheDeckComesFromBattleCopyZero()
    {
        var s = New(deck: 5);
        var record = BattleDeckCopies.Of(_game.Globals)[0]!;
        var page = new ComicDeck(KomaTable.Load(_p.Assets), KomaShapes.Load(_p.Assets));
        page.Load(record);
        Assert.Equal(page.Name, s.Page.Name);
        Assert.Equal(record.AsSpan(0x40, 0x1A).ToArray(), s.Page.Name);
        Assert.True(s.Page.Count > 0);
        // widgets 2–4: 0x800006 + battle / support / help counts (deck +0x5E0..+0x5E2); widget 0 the title
        var motions = s.ObjMotions.ToArray();
        Assert.Equal(0x800000, motions[0]);
        Assert.Equal([0x800006 + page.BattleCount, 0x800006 + page.SupportCount, 0x800006 + page.HelpCount], motions[2..]);
        Assert.Equal(0x800001, New(mode: 1).ObjMotions.First());
    }

    [Fact]
    public void SealAndHelpObjsFollowTheDeckPage()
    {
        var s = New();
        var shown = s.Objs.Shown;
        (int X, int Y)[] cells = [s.Page.LeaderCell, s.Page.Seal20Cell, s.Page.Seal40Cell];
        for (int i = 0; i < 3; i++)
        {
            var o = shown.Where(x => x.Motion == i + 4).ToList();
            if (cells[i].X == 0xFF) { Assert.Empty(o); continue; }
            var (x, y) = i == 0 ? (cells[i].X * 0x30 + 0x1C, cells[i].Y * 0x30 + 0x1C) : (cells[i].X * 0x30 + 0x10, cells[i].Y * 0x30 + 8);
            Assert.Equal((x, y, 0x60000), (o.Single().X, o.Single().Y, o.Single().DrawPrio));
        }
        var arrows = shown.Where(o => o.Motion >= 7).ToList();
        Assert.True(arrows.Count <= s.Page.HelpCount);
        Assert.All(arrows, a => { Assert.InRange(a.Motion, 7, 0xE); Assert.Equal(0x5F000, a.DrawPrio); });
    }

    [Fact]
    public void TheDirectorCreatesDeckCheckAndRoutesBackToStageInfo()
    {
        BattleSetup.FillCopy(_game, 0, 3, 0);
        _game.Director.RequestScene(true, 5, 0xC, 0x11, 0);   // scene 17's exit for a fixed-deck mission
        _game.Frame();
        var s = Assert.IsType<DeckCheckScene>(_game.Director.Current);
        Assert.Equal(0, s.Mode);
        var prev = default(InputState);
        for (int n = 0; n < 200 && _game.Director.Current == s; n++)
        {
            prev = InputState.Next(prev, n == 12 ? PadButtons.B : 0, false, 0, 0);
            _p.Input = prev;
            _game.Frame();
        }
        Assert.Equal(0x11, _game.Globals.Director.SceneId);   // exit 0x0206EA84: code ≠ 1 → Back
        Assert.IsType<JGalaxyStageInfoScene>(_game.Director.Current);
    }
}
