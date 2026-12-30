using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>When the original seeds its random numbers (FUN_02030F24 with OS_GetTick 0x02054B44).</summary>
public sealed class RandomSeedTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;

    public RandomSeedTests() => _game = new JusGame(_p, new TestExternals());

    /// <summary>The generator's next value is the first one after a seed with the clock at this time.</summary>
    private void AssertSeededAt(double seconds)
        => Assert.Equal(new Mt19937((uint)Math.Round(seconds * 33_513_982 / 64)).Next(), _game.BattleRandom.Next());

    [Fact]
    public void EveryBootSeeds()
    {
        _p.Clock = TimeSpan.FromSeconds(3);
        _game.Start();                                                       // 0x0206DF9C
        AssertSeededAt(3);
        _p.Clock = TimeSpan.FromSeconds(7);
        _game.RequestSoftReset();
        _game.Frame();
        AssertSeededAt(7);
    }

    [Theory]
    [InlineData(0, true)]                                                    // to the menu or the new game: 0x0206E694
    [InlineData(1, false)]                                                   // back to the opening
    public void LeavingTheTitleForTheMenuSeeds(int code, bool seeds)
    {
        foreach (var s in SceneTable.All) _game.Register(s.Id, d => new FinishWith(d.G, 0));
        _game.Register(SceneId.Title, d => new FinishWith(d.G, code));
        SceneId? last = null;
        _game.Director.SceneCreated += id => last = id;
        _game.Start();
        _game.Globals.Save.ProgressFlags = 2;                                // set up before: the title leads to the menu
        for (int i = 0; i < 10 && last != SceneId.Title; i++) _game.Frame();
        Assert.Equal(SceneId.Title, last);
        _p.Clock = TimeSpan.FromSeconds(11);
        _game.BattleRandom.Seed(5);
        _game.Frame();                                                       // the title's exit
        Assert.NotEqual(SceneId.Title, last);
        if (seeds) AssertSeededAt(11);
        else Assert.Equal(new Mt19937(5).Next(), _game.BattleRandom.Next());
    }

    /// <summary>0x0206FD54: only when a scene change was asked for, not when the menu is entered again.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OpeningTheCommunicationMenuSeeds(bool changed)
    {
        _game.Start();
        _game.Globals.Director.SceneId = (int)SceneId.CommuMenu35;
        _game.Globals.Director.SceneChangeRequested = changed;
        _p.Clock = TimeSpan.FromSeconds(13);
        _game.BattleRandom.Seed(5);
        _game.Frame();
        if (changed) AssertSeededAt(13);
        else Assert.Equal(new Mt19937(5).Next(), _game.BattleRandom.Next());
    }

    /// <summary>The clock can have run for months: the low word stays exact.</summary>
    [Fact]
    public void TheLowWordOfALongTimeIsExact()
        => Assert.Equal(unchecked((uint)(10_000_000L * 33_513_982 / 64)), OsTicks.LowWord(TimeSpan.FromSeconds(10_000_000)));
}
