using Jus.Game.Engine;
using Jus.Game.Net;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov03;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov07;
using Xunit.Abstractions;

namespace Jus.Game.Tests;

/// <summary>Complete games in one group, driven only by their buttons: from the communication menu through deck, stage and
/// rule select, the battle and the result back to the deck select.</summary>
public sealed class WirelessLoopTests(ITestOutputHelper output)
{
    private readonly WirelessGroup _group = new();

    private const int BattleTime = 600;
    private static readonly string[] Names = ["Anna", "Bert", "Cleo", "Dora"];

    private void Setup(int players, int watchers)
    {
        for (int i = 0; i < players + watchers; i++) _group.Add(Names[i], i);
        _group.Form(watchers);
        _group.Press(_group.All[0], PadButtons.Start);
        _group.Until(() => _group.All.Take(players).All(m => m.Task is DeckSelectScene));
        _group.Frames(40);
    }

    /// <summary>The host is in the rule select, everybody else waits.</summary>
    private void ToRules(int players)
    {
        var host = _group.All[0];
        _group.Press(host, PadButtons.A);
        _group.Until(() => host.Task is VsStageSelectScene { InputEnabled: true });
        foreach (var m in _group.All.Take(players).Skip(1))
        {
            _group.Press(m, PadButtons.Start);
            _group.Until(() => m.Message == 0x4B);
        }
        _group.Press(host, PadButtons.Down);
        _group.Press(host, PadButtons.A);
        _group.Until(() => host.Task is VsRuleSelectScene { InputEnabled: true });
    }

    [Theory]
    [InlineData(2, 0, 2)]
    [InlineData(3, 1, 1)]
    public void AGroupPlaysFromTheMenuToTheResultAndAgain(int players, int watchers, int rounds)
    {
        var all = _group.All;
        Setup(players, watchers);
        var host = all[0];
        var won = new int[all.Count];
        for (int round = 0; round < rounds; round++)
        {
            ToRules(players);
            int cpu = round == rounds - 1 ? 1 : 0;
            if (cpu == 1)
                foreach (var key in new[] { PadButtons.Right, PadButtons.Right, PadButtons.A }) _group.Press(host, key);
            Assert.All(all.Skip(players), w => Assert.Equal(36, w.Scene));
            BitConverter.TryWriteBytes(host.Globals.Battle.Raw.AsSpan(0x1C), BattleTime);      // shorter than the menu offers
            host.Game.Comm.Wrappers.SendSetting1C(BattleTime);
            _group.Press(host, PadButtons.Start);
            _group.Until(() => all.All(m => m.Task is VsCallScene));
            var first = Settings(host);
            Assert.All(all, m => Assert.Equal(first, Settings(m)));
            Assert.Equal(Enumerable.Range(0, players), all.Take(players).Select(m => m.Globals.Battle.I32(8)));
            Assert.Single(all.Select(m => m.Game.Comm.Seed).Distinct());
            Assert.Equal((players, players + cpu), (host.Globals.Battle.I32(4), host.Globals.Battle.I32(0)));
            for (int i = 0; i < players + cpu; i++)
            {
                var deck = BattleDeckCopies.Of(host.Globals)[i]!;
                Assert.All(all, m => Assert.Equal(deck, BattleDeckCopies.Of(m.Globals)[i]));
                if (i == players) continue;
                Assert.Equal(all[i].Globals.Save.Image.Data.AsSpan(0xB04, 0x5C).ToArray(), deck);
                Assert.All(all, m => Assert.Equal(Names[i], System.Text.Encoding.Unicode.GetString(m.Globals.PlayerRecords.Of(i)[..8])));
            }
            _group.Until(() => all.All(m => m.Task is NetBattle));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _group.Until(() => all.All(m => m.Task is NetBattle { Session.Running: true }));
            for (int t = 0; !all.All(m => m.Task is ResultScene); t++)
            {
                Assert.True(t < 9000, string.Join(" | ", all));
                for (int i = 0; i < all.Count; i++) all[i].Frame(Fight(t, i));
            }
            output.WriteLine($"battle {clock.Elapsed}");
            Assert.Single(all.Select(m => Convert.ToHexString(m.Globals.Stage.Raw)).Distinct());
            Assert.All(all, m => Assert.False(m.Game.Comm.Wrappers.HasError));
            for (int i = 0; i < all.Count; i++)                                         // a watcher counts nothing
            {
                if (i < players && host.Globals.Stage.Raw[0xA + i] == 0) won[i]++;
                Assert.Equal((i < players ? round + 1 : 0, won[i]), GroupRecord(all[i]));
            }
            var who = round == 0 && rounds > 1 ? host : all[1];                     // a guest's button asks the host (0x02165C6C)
            _group.Until(() => all.Take(players).All(m => ((ResultScene)m.Task!).NextEnabled));
            _group.Press(who, PadButtons.A);
            _group.Until(() => all.Take(players).All(m => m.Task is DeckSelectScene) && all.Skip(players).All(m => m.Task is CommuWatchWait));
            _group.Frames(40);
        }
        Assert.All(all.Take(players), m => Assert.True(Balances(m) > 0));             // the points of the battles
        Assert.All(all.Skip(players), m => Assert.Equal(0, Balances(m)));
        KeepDecks(players);
    }

    /// <summary>Group battles played and won, in the own player record the others get.</summary>
    private static (int, int) GroupRecord(WirelessMachine m) =>
        (BitConverter.ToUInt16(m.Globals.Save.Image.Data, 0xAB8 + 0x38), BitConverter.ToUInt16(m.Globals.Save.Image.Data, 0xAB8 + 0x3A));

    /// <summary>The back button, and "yes" to the question whether to leave; "no" has the focus first.</summary>
    private void Leave(WirelessMachine who)
    {
        _group.Press(who, PadButtons.B);
        _group.Until(() => who.Message == 0x49);
        _group.Frames(20);
        _group.Press(who, PadButtons.Left);
        _group.Press(who, PadButtons.A);
    }

    /// <summary>The host ends the group; every player keeps the decks of the others (scene 37).</summary>
    private void KeepDecks(int players)
    {
        var all = _group.All;
        Leave(all[0]);
        var open = new (int? Message, int Frames)[all.Count];
        // every question is answered with "yes"; the menu opens where it was left (codes 2 and 3)
        for (int f = 0; !all.Take(players).All(m => m.Page is CommuMenuTopPage) || !all.Skip(players).All(m => m.Page is CommuLeaderSelPage); f++)
        {
            Assert.True(f < 3000, string.Join(" | ", all));
            for (int i = 0; i < all.Count; i++)
            {
                open[i] = (all[i].Message, all[i].Message == open[i].Message ? open[i].Frames % 40 + 1 : 0);
                all[i].Frame(open[i].Message is null ? 0 : open[i].Frames switch { 24 => PadButtons.Left, 28 => PadButtons.A, _ => 0 });
            }
        }
        for (int i = 0; i < players; i++)
        {
            var save = all[i].Globals.Save.Image.Data;
            Assert.Equal(players - 1, save[0xAB5]);
            int at = 0;
            for (int j = 0; j < players; j++)
            {
                if (j == i) continue;
                Assert.Equal(Names[j], System.Text.Encoding.Unicode.GetString(save, 0x1CFC + at * 0x4C, 8));
                Assert.Equal(all[j].Globals.Save.Image.Data.AsSpan(0xB04, 0x5C).ToArray(), save.AsSpan(0x2BD4 + at * 0x5C, 0x5C).ToArray());
                at++;
            }
        }
    }

    /// <summary>With 50 received decks scene 37 leads to the deck select (mode 12), where one is deleted; scene 37 then stores
    /// the new one without asking again. After B in the list it starts over.</summary>
    [Fact]
    public void AFullDeckListMakesRoomForANewDeck()
    {
        Setup(2, 0);
        var (host, guest) = (_group.All[0], _group.All[1]);
        var save = guest.Globals.Save.Image.Data;
        for (int i = 0; i < 50; i++)
        {
            save.AsSpan(0xB04, 0x5C).CopyTo(save.AsSpan(0x2BD4 + i * 0x5C));
            save[0x1CFC + i * 0x4C] = (byte)('A' + i % 26);
            BitConverter.TryWriteBytes(save.AsSpan(0x1CFC + i * 0x4C + 0x3C), 0x5000 + i);
        }
        save[0xAB5] = 50;
        PlayBattle(2);
        Leave(host);
        _group.Until(() => guest.Message == 0x4A);
        _group.Frames(20);
        _group.Press(guest, PadButtons.A);
        ToList();
        _group.Press(guest, PadButtons.B);
        _group.Until(() => guest.Task is EntryDataScene);
        Assert.Equal(2, guest.Globals.Director.Params[37].Arg);
        ToList();
        _group.Press(guest, PadButtons.A);
        _group.Until(() => guest.Message == 0x58);
        Yes(guest);
        _group.Until(() => guest.Task is EntryDataScene { Message: 0x73 });
        Assert.Equal(1, guest.Globals.Director.Params[37].Arg);
        Assert.Equal((byte)'B', save[0x1CFC]);
        Assert.Equal("Anna", System.Text.Encoding.Unicode.GetString(save, 0x1CFC + 49 * 0x4C, 8));
        Assert.Equal(50, save[0xAB5]);

        void ToList()
        {
            foreach (int message in new[] { 0x6E, 0x72 })
            {
                _group.Until(() => guest.Task is EntryDataScene && guest.Message == message);
                Yes(guest);
            }
            _group.Until(() => guest.Task is DeckSelectScene { Mode: 12 });
            _group.Frames(40);
        }
    }

    private void Yes(WirelessMachine who)
    {
        _group.Frames(20);
        _group.Press(who, PadButtons.Left);
        _group.Press(who, PadButtons.A);
    }

    /// <summary>One battle, and back to the deck select.</summary>
    private void PlayBattle(int players)
    {
        var all = _group.All;
        ToRules(players);
        BitConverter.TryWriteBytes(all[0].Globals.Battle.Raw.AsSpan(0x1C), BattleTime);
        all[0].Game.Comm.Wrappers.SendSetting1C(BattleTime);
        _group.Press(all[0], PadButtons.Start);
        _group.Until(() => all.All(m => m.Task is NetBattle { Session.Running: true }), 2000);
        for (int t = 0; !all.All(m => m.Task is ResultScene); t++)
        {
            Assert.True(t < 9000, string.Join(" | ", all));
            for (int i = 0; i < all.Count; i++) all[i].Frame(Fight(t, i));
        }
        _group.Until(() => all.All(m => ((ResultScene)m.Task!).NextEnabled));
        _group.Press(all[0], PadButtons.A);
        _group.Until(() => all.All(m => m.Task is DeckSelectScene));
        _group.Frames(40);
    }

    /// <summary>Scene 43 (0x02167FCC) for the machines of a group: the host waits for the others' answers, then everybody
    /// goes to the battle with the same seed.</summary>
    [Fact]
    public void AGroupMeetsInTheMainCommunication()
    {
        Setup(2, 0);
        var all = _group.All;
        foreach (var m in all)
        {
            m.Game.Comm.Wrappers.SetWindow(null);                                 // the deck select's
            m.Game.Comm.ClearReady();
            m.Game.Comm.ClearProceed();
        }
        var scenes = all.Select(m => new MainCommunicationScene(m.Game)).ToArray();
        for (int f = 0; !scenes.All(s => s.Finished); f++)
        {
            Assert.True(f < 600);
            if (f == 40) Assert.All(scenes, s => Assert.Equal((0x53, false), (s.Message, s.Waiting)));
            for (int i = 0; i < 2; i++)
            {
                all[i].Platform.Clock += TimeSpan.FromSeconds(1 / 60.0);
                all[i].Platform.Input = InputState.Next(all[i].Platform.Input, f == 50 + 60 * i ? PadButtons.A : 0, false, 0, 0);
                all[i].Game.Comm.Update();
                scenes[i].Update();
            }
        }
        Assert.All(all, m => Assert.Equal(0, m.Globals.Director.ExitCode));
        Assert.Single(all.Select(m => m.Game.Comm.Seed).Distinct());
        Assert.All(all, m => Assert.True(m.Game.Comm.IsSyncOn));
    }

    /// <summary>The sum of the six J Power balances of the current record.</summary>
    private static int Balances(WirelessMachine m)
    {
        var image = m.Globals.Save.Image;
        return Enumerable.Range(0, 6).Sum(i => BitConverter.ToInt32(image.Data, SaveImage.RecordsOffset + image.Record * SaveImage.RecordSize + 8 + i * 4));
    }

    /// <summary>The back button of a guest's deck select ends the group for everybody; without a battle there is nothing
    /// to store afterwards.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void LeavingTheDeckSelectEndsTheGroup(int who)
    {
        Setup(3, 0);
        var all = _group.All;
        var leaver = all[who];
        Leave(leaver);
        var others = all.Where(m => m != leaver).ToArray();
        _group.Until(() => others.All(m => m.Message == 0x4A));
        _group.Frames(20);
        foreach (var m in others) _group.Press(m, PadButtons.A);
        _group.Until(() => all.All(m => m.Task is EntryDataScene { Message: 0x6F }));
        Assert.All(all, m => Assert.False(m.Game.Comm.Wrappers.IsActive));
        _group.Frames(20);
        foreach (var m in all) _group.Press(m, PadButtons.A);
        _group.Until(() => all.All(m => m.Page is CommuMenuTopPage));
    }

    /// <summary>A machine that is suddenly gone is a communication error for the others: scene 42, then the menu.</summary>
    [Theory]
    [InlineData("deck", 0)]
    [InlineData("deck", 1)]
    [InlineData("stage", 1)]
    [InlineData("rules", 1)]
    [InlineData("wait", 0)]
    public void LosingAMachineLeadsToTheErrorScene(string where, int who)
    {
        Setup(2, 0);
        var all = _group.All;
        if (where == "stage")
        {
            _group.Press(all[0], PadButtons.A);
            _group.Until(() => all[0].Task is VsStageSelectScene { InputEnabled: true });
        }
        else if (where is "rules" or "wait") ToRules(2);
        all[who].Game.Comm.Network!.Close();
        all.RemoveAt(who);
        _group.Until(() => all[0].Task is WirelessErrorScene);
        Assert.False(all[0].Game.Comm.Wrappers.IsActive);
        _group.Frames(40);
        _group.Press(all[0], PadButtons.A);
        _group.Until(() => all[0].Page is CommuMenuTopPage);
    }

    /// <summary>The result alone: the points go to the save, and a machine that is gone ends it with a communication error
    /// (0x021676A0).</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void LosingAMachineInTheResultIsAnError(int who)
    {
        Setup(2, 0);
        var all = _group.All;
        foreach (var m in all) m.Globals.Stage.Raw[0xA + 1] = 1;                  // the guest is second
        var scenes = all.Select(m => new ResultScene(m.Game, 1)).ToArray();
        var table = all[0].Game.Tables!.ReadRange(0x0216A078, 24);
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(Enumerable.Range(i * 6, 6).Select(n => (int)BitConverter.ToUInt16(table, n * 2)), scenes[i].Points);
            Assert.Equal(scenes[i].Points.Sum(), Balances(all[i]));
        }
        all[who].Game.Comm.Network!.Close();
        var (rest, scene) = (all[1 - who], scenes[1 - who]);
        for (int f = 0; !scene.Finished; f++)
        {
            Assert.True(f < 600);
            rest.Platform.Clock += TimeSpan.FromSeconds(1 / 60.0);
            rest.Game.Comm.Update();
            scene.Update();
        }
        Assert.Equal((1, true), (rest.Globals.Director.ExitCode, rest.Game.Comm.Wrappers.HasError));
    }

    /// <summary>The stage and the rules of the host appear on the guests as it moves.</summary>
    [Fact]
    public void TheHostsChoicesAreSeenByTheOthers()
    {
        Setup(2, 1);
        var (host, guest, watcher) = (_group.All[0], _group.All[1], _group.All[2]);
        ToRules(2);
        var stage = host.Globals.Battle.I32(0xC);
        Assert.All(_group.All, m => Assert.Equal(stage, m.Globals.Battle.I32(0xC)));
        foreach (var key in new[] { PadButtons.A, PadButtons.Right, PadButtons.A, PadButtons.Right, PadButtons.A, PadButtons.A, PadButtons.A })
            _group.Press(host, key);                                              // rule, time, 2 CPU players and back to 0
        _group.Frames(3);
        Assert.Equal((2, 2, 0), (host.Globals.Battle.I32(0), host.Globals.Battle.I32(4), host.Globals.Battle.Raw[0x33]));
        _group.Press(host, PadButtons.A);
        _group.Frames(3);
        Assert.Equal((3, 2, 1, 1), (host.Globals.Battle.I32(0), host.Globals.Battle.I32(4), host.Globals.Battle.Raw[0x33], host.Globals.Battle.I32(0x10)));
        foreach (var key in new[] { PadButtons.Down, PadButtons.A, PadButtons.Down, PadButtons.A }) _group.Press(host, key);
        _group.Frames(3);                                                         // team battle, the guest from the second team (its default, FUN_02070414) to the first
        Assert.Equal((1, 0), (host.Globals.Battle.Raw[0x2D], host.Globals.Battle.Raw[0x2F]));
        host.Globals.Battle.Raw.AsSpan(0x34, 4).Clear();                          // the level is only sent at the start (0x0208865C)
        Assert.Equal(Settings(host), Settings(guest));
        Assert.Equal(Settings(host), Settings(watcher));
        _group.Press(host, PadButtons.B);                                         // back to the stage select
        _group.Until(() => host.Task is VsStageSelectScene { InputEnabled: true });
        Assert.Equal(0x4B, ((DeckSelectScene)guest.Task!).Message);
        Assert.False(guest.Game.Comm.MayProceed);
    }

    private static PadButtons Fight(int t, int i)
    {
        var pad = ((t / 25 + i) % 4) switch { 0 => PadButtons.Right, 1 => PadButtons.Left | PadButtons.B, 2 => PadButtons.Y, _ => PadButtons.Up };
        return t % 5 > 2 ? pad & ~(PadButtons.B | PadButtons.Y) : pad;
    }

    /// <summary>The settings block 0x020AFE90 without the own slot (+8), the choice of decks (+0x20, +0x24; the copies are
    /// compared) and the levels of slots without a CPU player (+0x34), which nobody sends.</summary>
    private static string Settings(WirelessMachine m)
    {
        var raw = m.Globals.Battle.Raw.ToArray();
        raw.AsSpan(8, 4).Clear();
        raw.AsSpan(0x20, 8).Clear();
        for (int i = 0; i < 4; i++) if (i < m.Globals.Battle.I32(4) || i >= m.Globals.Battle.I32(0)) raw[0x34 + i] = 0;
        return Convert.ToHexString(raw);
    }
}
