using Jus.Game.Engine;
using Jus.Game.Net;
using Jus.Game.Scenes.Ov04;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

/// <summary>The J Quiz battle: scene 40 with a wireless group, from the communication menu.</summary>
public sealed class JQuizBattleTests
{
    private static readonly PadButtons[] Rows = [PadButtons.X, PadButtons.Y, PadButtons.A, PadButtons.B];
    private readonly WirelessGroup _group = new();
    private List<WirelessMachine> All => _group.All;

    private static JQuizScene Quiz(WirelessMachine m) => Assert.IsType<JQuizScene>(m.Task);
    private static JQuizBattleMain Battle(WirelessMachine m) => Quiz(m).Battle!;
    private static bool Shows<T>(WirelessMachine m) where T : JQuizPage => (m.Task as JQuizScene)?.Page is T { AcceptsInput: true };
    private static void Snapshot(WirelessMachine m, string name) => CommuFriendPagesTests.Snapshot(m.Platform, name);

    /// <summary>From the menu (its fifth item) to the rules.</summary>
    private void Rules(int players)
    {
        for (int i = 0; i < players; i++)
        {
            var m = _group.Add(new[] { "Anna", "Bert", "Cleo", "Dora" }[i], i % 3);
            m.Globals.Save.SetProgressFlags(0x20, true);                                // the quiz was won before
            _group.Until(() => m.Page is CommuMenuTopPage);
            _group.Frames(40);
            _group.Press(m, PadButtons.A);
            for (int k = 0; k < 4; k++) _group.Press(m, PadButtons.Down);
            _group.Press(m, PadButtons.A);
            _group.Until(() => m.Page is CommuNearbyHostsPage { AcceptsInput: true });
            if (i > 0)
            {
                _group.Until(() => ((CommuNearbyHostsPage)m.Page!).RowName(0) == "Anna");
                _group.Frames(2);
                _group.Press(m, PadButtons.Up);
            }
            _group.Press(m, PadButtons.A);
            _group.Until(() => m.Page is CommuMemberEntPage { AcceptsInput: true });
        }
        _group.Until(() => All.All(m => ((CommuMemberEntPage)m.Page!).MemberCount == players));
        _group.Press(All[0], PadButtons.Start);
        _group.Until(() => All.All(Shows<JQuizRulesPage>));
        Assert.All(All, m => Assert.True(m.Game.Fade.Done));                            // the screen is lit
        Assert.All(All, m => Assert.Equal((0, 0), (m.Platform.TopScreen.Brightness, m.Platform.BottomScreen.Brightness)));
        _group.Frames(40);
    }

    /// <summary>On to the first question.</summary>
    private void Questions(int players)
    {
        Rules(players);
        _group.Press(All[0], PadButtons.Start);
        _group.Until(() => All.All(Shows<JQuizStartPage>));
        _group.Frames(30);
        Snapshot(All[0], "q6");
        _group.Press(All[^1], PadButtons.A);                                            // anybody may go on
        _group.Until(() => All.All(m => Quiz(m).Battle is { TakesAnswers: true }));
    }

    /// <summary>One frame with the input of every machine.</summary>
    private void Frame(params PadButtons[] pads)
    {
        for (int i = 0; i < All.Count; i++) All[i].Frame(i < pads.Length ? pads[i] : 0);
    }

    [Fact]
    public void TheSignalIconFollowsTheSession()
    {
        Rules(2);
        var m = All[0];
        var icon = m.Game.Comm.Wrappers.Antenna;
        Assert.True(icon is { Shown: true, IsWiFi: false, Level: 3, Position: (0xF7, 0xB7) });
        var net = (FakeCommNetwork)m.Game.Comm.Network!;
        var pictures = new HashSet<string>();
        for (int level = 3; level >= 0; level--)
        {
            net.Level = level;
            Frame();
            Assert.Equal(level, icon.Level);
            var px = m.Platform.TopScreen.Pixels.ToArray();                             // two 8x8-tile parts around (0xF7, 0xB7)
            pictures.Add(string.Join(",", Enumerable.Range(0, 256).Select(i => px[(0xAF + i / 16) * IScreen.Width + 0xEF + i % 16])));
            Snapshot(m, "antenna" + level);
        }
        Assert.Equal(4, pictures.Count);

        _group.Press(m, PadButtons.Start);
        _group.Until(() => All.All(Shows<JQuizStartPage>));
        Assert.Equal((0xF7, 0xB7), icon.Position);
        _group.Frames(30);
        _group.Press(m, PadButtons.A);
        _group.Until(() => Quiz(m).Battle is not null);
        Assert.Equal((0xF7, 0x0D), icon.Position);                                      // 0x0215F5A4
        _group.Until(() => Quiz(m).Battle is { TakesAnswers: true });
        Snapshot(m, "antenna_quiz");
        m.Game.Comm.Close();
        Assert.False(icon.Shown);
    }

    private int[] Scores(WirelessMachine m) => [.. Enumerable.Range(0, All.Count).Select(p => Battle(m).ScoreOf(p))];

    [Fact]
    public void TheHostsRoundReachesEverybody()
    {
        Rules(3);
        Assert.Equal([3, 3, 3], All.Select(m => m.Globals.Battle.I32(0)));
        Assert.Equal([0x74, 0x75, 0x75], All.Select(m => Quiz(m).Page!.InfoMessage));
        var round = ((JQuizRulesPage)Quiz(All[0]).Page!).Round;
        Assert.Equal(20, round.Length);
        Assert.True(round.Distinct().Count() > 1);
        foreach (var m in All) Assert.Equal(round, ((JQuizRulesPage)Quiz(m).Page!).Round);
        Snapshot(All[0], "q5");
        Snapshot(All[1], "q5b");
    }

    [Fact]
    public void FasterAnswersGetMorePoints()
    {
        Questions(4);
        int right = Battle(All[0]).RightRow;
        Assert.All(All, m => Assert.Equal(right, Battle(m).RightRow));
        PadButtons good = Rows[right], bad = Rows[(right + 1) % 4];
        _group.Frames(30);
        Snapshot(All[0], "q7a");
        // both in the same frame of the round (the machines may be a frame apart): they share the first place
        int at = All.Max(m => Quiz(m).Play!.Session!.Frame) + 2;
        for (int i = 0; i < 6; i++)
            Frame([.. All.Select((m, p) => p is 1 or 3 && Quiz(m).Play!.Session!.Frame == at ? good : 0)]);
        Frame(0, 0, bad);
        _group.Frames(20);
        Frame(good);
        _group.Frames(8);
        Snapshot(All[0], "q7b");
        _group.Until(() => Battle(All[0]).ScoreOf(1) != 0);
        Assert.Equal([2, 5, 0, 5], Scores(All[0]));                                     // 5, 5, then the third place's 2
        _group.Frames(60);
        Snapshot(All[0], "q7c");
        Snapshot(All[2], "q7d");
        _group.Until(() => All.All(m => Battle(m) is { QuestionIndex: 1, TakesAnswers: true }));
        foreach (var m in All) Assert.Equal([2, 5, 0, 5], Scores(m));
        Assert.All(All, m => Assert.False(Quiz(m).Play!.Finished));
    }

    [Fact]
    public void NobodyScoresWhenTheTimeIsUp()
    {
        Questions(2);
        var sounds = All[0].Platform.SoundLog.Effects;
        sounds.Clear();
        _group.Until(() => All.All(m => Battle(m) is { QuestionIndex: 1, TakesAnswers: true }), 1200);
        Assert.Equal([0, 0], Scores(All[0]));
        Assert.Equal(600, Battle(All[1]).TotalTime);
        // the last five seconds, time up, wrong, the next question
        Assert.Equal([4, 4, 4, 4, 5, 3, 0], sounds.Where(e => e.Id == 0x7C).Select(e => e.Arg));
    }

    [Fact]
    public void AWholeRoundEndsWithTheResultAndTheRulesAgain()
    {
        Questions(2);
        for (int q = 0; q < 20; q++)
        {
            _group.Until(() => All.All(m => Battle(m) is { TakesAnswers: true } b && b.QuestionIndex == q));
            Frame(Rows[Battle(All[0]).RightRow]);
            Frame();
            Frame(0, Rows[Battle(All[1]).RightRow]);
        }
        _group.Until(() => All.All(Shows<JQuizBattleResultPage>));
        foreach (var m in All)
        {
            Assert.Equal((0xF7, 0xB7), m.Game.Comm.Wrappers.Antenna.Position);          // FUN_020879F8
            Assert.Equal([100, 60], new[] { 0, 1 }.Select(p => (int)m.Globals.Stage.Raw[0x16 + 2 * p]));
            Assert.Equal([0, 1], new[] { 0, 1 }.Select(p => (int)m.Globals.Stage.Raw[0x0A + p]));
        }
        Assert.Contains(("music", 0x30, 0), All[0].Platform.SoundLog.AudioCalls);
        Assert.Contains(("music", 0x31, 0), All[1].Platform.SoundLog.AudioCalls);
        _group.Frames(60);
        Snapshot(All[0], "q8a");
        Snapshot(All[1], "q8b");
        int before = JPower(All[1]);
        _group.Press(All[1], PadButtons.A);
        _group.Until(() => All.All(Shows<JQuizRulesPage>));
        Assert.Equal(before + 300, JPower(All[1]));                                     // 60 points · 5
    }

    /// <summary>The first J Power counter of the save's current record.</summary>
    private static int JPower(WirelessMachine m)
    {
        var image = m.Globals.Save.Image;
        return BitConverter.ToInt32(image.Data, SaveImage.RecordsOffset + image.Record * SaveImage.RecordSize + 8);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ThePlayersCanLeaveFromTheRules(int who)
    {
        Rules(2);
        _group.Press(All[who], PadButtons.B);
        _group.Until(() => Quiz(All[who]).Page!.Message == 0x49);
        _group.Frames(40);
        _group.Press(All[who], PadButtons.A);                                           // "no" comes first
        _group.Until(() => Quiz(All[who]).Page is { Message: null, AcceptsInput: true });
        _group.Press(All[who], PadButtons.B);
        _group.Until(() => Quiz(All[who]).Page!.Message == 0x49);
        _group.Frames(40);
        _group.Press(All[who], PadButtons.Left);
        _group.Press(All[who], PadButtons.A);
        for (int i = 0; i < 600 && All.Any(m => m.Scene == 40); i++)
        {
            if (All[1 - who].Task is JQuizScene { Page.Message: 0x4A }) _group.Press(All[1 - who], PadButtons.A);
            _group.Frame();
        }
        Assert.True(All.All(m => m.Scene == 35), string.Join(" | ", All.Select(m => $"{m} {(m.Task as JQuizScene)?.Page?.Message:X} next {(m.Task as JQuizScene)?.Page?.Next} err {m.Game.Comm.Wrappers.HasError} ending {m.Game.Comm.IsEnding} disc {m.Game.Comm.IsDisconnected}")));
    }

    [Fact]
    public void WithoutTheHostTheGuestsGoToTheErrorScene()
    {
        Questions(2);
        ((FakeCommNetwork)All[0].Game.Comm.Network!).Close();
        for (int i = 0; i < 600 && All[1].Scene == 40; i++) All[1].Frame();
        Assert.Equal(42, All[1].Scene);
    }
}
