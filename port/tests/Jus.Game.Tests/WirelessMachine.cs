using System.Text;
using Jus.Game.Engine;
using Jus.Game.Net;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

/// <summary>A complete game that is started in the communication menu (scene 35) and only gets pad and touch input. Its save
/// has a name and one of the game's own decks.</summary>
internal sealed class WirelessMachine
{
    public readonly FakePlatform Platform = new();
    public readonly JusGame Game;
    public readonly string Name;
    private bool _inputLock;                                  // DAT_021D5160 is one variable per game

    public WirelessMachine(ICommNetwork network, string name, int deck)
    {
        Name = name;
        Game = new JusGame(Platform, new TestExternals { CommBoot = true });
        Game.Comm.Network = network;
        Game.Start();
        Game.Globals.Director.CommuCode = 0;                                            // entered from the main menu, not after a boot
        BattleSetup.FillCopy(Game, 0, 1, deck);
        var save = Game.Globals.Save.Image.Data;
        BattleDeckCopies.Of(Game.Globals)[0]!.CopyTo(save, 0xB04);
        BattleDeckCopies.Of(Game.Globals)[0] = null;
        save[0xAB4] = 1;
        Encoding.Unicode.GetBytes(name).CopyTo(save, 0xAB8);
        BitConverter.TryWriteBytes(save.AsSpan(0xAB8 + 0x3C), 0x1000 + deck);           // the record's id: a person was entered
        save.AsSpan(0x9DC, 5).Fill(0xFF);                                               // every stage is open
        WiFiGame.MakeAccountData(Game);                                                 // the menu was opened before
    }

    public GameGlobals Globals => Game.Globals;
    public int Scene => Globals.Director.SceneId;
    public ISceneTask? Task => Game.Director.Current;
    public ISceneTask? Page => (Task as CommuMenuScene)?.CurrentPage;

    public void Frame(PadButtons pad = 0, (int X, int Y)? touch = null)
    {
        AlWidgetState.InputLockAll = _inputLock;
        Platform.Clock += TimeSpan.FromSeconds(1 / 60.0);
        Platform.Input = InputState.Next(Platform.Input, pad, touch is not null, touch?.X ?? 0, touch?.Y ?? 0);
        Game.Frame();
        _inputLock = AlWidgetState.InputLockAll;
    }

    /// <summary>The message window of the page or scene, null when it is closed.</summary>
    public int? Message => (Page ?? Task) switch
    {
        CommuPage p => p.Message,
        WiFiErrorScene e => (e.Page as CommuPage)?.Message,
        DeckSelectScene d => d.Message,
        VsStageSelectScene s => s.Message,
        VsRuleSelectScene r => r.Message,
        _ => null
    };

    public override string ToString() => $"{Name}: scene {Scene} {(Page ?? Task)?.GetType().Name} {Message:X}";
}

/// <summary>Machines that run frame by frame side by side.</summary>
internal sealed class WirelessGroup
{
    public readonly FakeCommHub Hub = new();
    public readonly List<WirelessMachine> All = [];

    public WirelessMachine Add(string name, int deck = 0)
    {
        All.Add(new(Hub.Machine(), name, deck));
        return All[^1];
    }

    /// <summary>One frame in which <paramref name="who"/> gets the input.</summary>
    public void Frame(WirelessMachine? who = null, PadButtons pad = 0, (int, int)? touch = null)
    {
        foreach (var m in All) m.Frame(m == who ? pad : 0, m == who ? touch : null);
    }

    public void Frames(int n) { while (n-- > 0) Frame(); }

    public void Until(Func<bool> done, int limit = 600)
    {
        for (int i = 0; !done(); i++)
        {
            Assert.True(i < limit, string.Join(" | ", All));
            Frame();
        }
    }

    public void Press(WirelessMachine who, PadButtons key)
    {
        Frame(who, key);
        Frame();
    }

    /// <summary>From the communication menu to the list of hosts.</summary>
    public void OpenList(WirelessMachine who)
    {
        Until(() => who.Page is CommuMenuTopPage);
        Frames(40);
        Press(who, PadButtons.A);
        Press(who, PadButtons.A);
        Until(() => who.Page is CommuLeaderSelPage { AcceptsInput: true });
    }

    /// <summary>The first machine becomes the host, the others join; the last ones only watch.</summary>
    public void Form(int watchers = 0)
    {
        OpenList(All[0]);
        Press(All[0], PadButtons.A);
        Until(() => All[0].Page is CommuMemberEntPage { AcceptsInput: true });
        for (int i = 1; i < All.Count; i++)
        {
            var m = All[i];
            OpenList(m);
            Until(() => ((CommuLeaderSelPage)m.Page!).RowName(0) == All[0].Name);
            Frames(2);
            Press(m, PadButtons.Up);
            if (i >= All.Count - watchers) Press(m, PadButtons.Right);
            Press(m, PadButtons.A);
            if (i >= All.Count - watchers) Until(() => m.Task is CommuWatchWait { AcceptsInput: true });
            else Until(() => m.Page is CommuMemberEntPage { AcceptsInput: true });
        }
        Frames(5);
    }
}
