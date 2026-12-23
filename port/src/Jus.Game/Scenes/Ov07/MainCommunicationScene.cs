using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// Scene 43, CommunicationWait.cpp (overlay 7): Main_CommunicationAdd 0x02167FCC. The console that gave the game to others by
/// Download Play waits here for them before each battle (scene 44); the result (scene 45) comes back to it. Its exit code
/// is 0 for the battle, 1 when the player stops, 2 after a communication error.
///
/// <para>Three tasks: the main one (0x021684DC, 0x0216856C, 0x021686A4, 0x02168858), this machine's answer (0x02168944) and
/// the text on the top screen (0x0216889C). A fourth (0x02168938) only asks for the state of the synchronised input.</para>
///
/// <para>The flag 0x0216C6E8, set by the end of the menu's page 6 (0x02167FB8), leaves the first question out. Nobody can join
/// that page in the port (<see cref="CommuDownloadPage"/>), so the question always comes. StageData_Create (+0x40) only
/// loads data that this scene does not use.</para>
/// </summary>
public sealed class MainCommunicationScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly Ov05MessageWindow _window;              // +0x44: func_0x021BA49C(1, 0, 1), the bottom screen
    private readonly TextCanvas _text;                       // +0x34
    private readonly byte[] _wait, _dot;                     // 0x0216AC7C, 0x0216AC74
    private readonly int _textX;
    private readonly IEnumerator<int> _answer, _main, _print;
    private int _counter = 10;                               // +0x28
    private bool _answered;                                  // +0x30
    private int _exit;                                       // +0x24

    public MainCommunicationScene(JusGame game)
    {
        _game = game;
        var assets = game.Platform.Assets;
        _window = new Ov05MessageWindow(game, CommWinMessages.Load(assets), AlftFont.Load(assets, "font/jskfont.aft"));
        _text = new TextCanvas(AlftFont.Load(assets, "font/DSFont.aft"), 0x100, 0x10);
        _wait = game.Tables?.CommunicationWait ?? [];
        _dot = game.Tables?.CommunicationWaitDot ?? [];
        _textX = 0x80 - (Length(_wait) * 0xB >> 1);
        game.Fade.Start(FadeKind.FromBlack, 1);
        (_answer, _main, _print) = (Answer().GetEnumerator(), Main().GetEnumerator(), Print().GetEnumerator());
    }

    public bool Finished { get; private set; }
    public int? Message => _window.Open ? _window.MessageId : null;
    /// <summary>The text is on the screen (after the question).</summary>
    public bool Waiting { get; private set; }

    private static int Length(byte[] utf16)
    {
        int n = 0;
        while (n * 2 + 1 < utf16.Length && (utf16[n * 2] | utf16[n * 2 + 1]) != 0) n++;
        return n;
    }

    /// <summary>FUN_02168674.</summary>
    private static IEnumerable<int> Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return 0;
    }

    /// <summary>0x02168944.</summary>
    private IEnumerable<int> Answer()
    {
        foreach (int f in Frames(0x3C)) yield return f;
        var w = _game.Comm.Wrappers;
        w.SendReady(w.LocalSlot);
        _answered = true;
    }

    /// <summary>0x0216889C: the text, then a dot every 0x14 frames, three times over; then from the start.</summary>
    private IEnumerable<int> Print()
    {
        while (true)
        {
            _text.Clear();
            _text.PrintWide(_wait);
            for (int i = 0; i < 3; i++)
            {
                foreach (int f in Frames(0x14)) yield return f;
                _text.PrintWide(_dot);
            }
            foreach (int f in Frames(0x14)) yield return f;
            yield return 0;
        }
    }

    private IEnumerable<int> Main()
    {
        var comm = _game.Comm;
        var w = comm.Wrappers;
        var setup = _game.Globals.Battle.Raw;
        bool ended = false;
        while (true)                                                                   // 0x021684DC
        {
            if (ended = Broken(true)) break;
            if (_counter != 0) _counter--;
            if (_counter == 0 && _game.Fade.Step()) break;
            yield return 0;
        }
        if (!ended)
        {
            _window.Show(0x53);
            _window.SetInitialFocus(0);                                                // func_0x021BAD18(w, 1): on "yes"
            do                                                                         // 0x0216856C
            {
                yield return 0;
                ended = Broken(true);
            }
            while (!ended && !_window.Closed);
            if (!ended && _window.Answer != 0)
            {
                comm.SendEnding();                                                     // FUN_0208BFDC
                foreach (int f in Frames(2)) yield return f;
                comm.Disconnect();                                                     // FUN_0208C17C
                comm.Close();                                                          // FUN_0208B784(1)
                setup[0x29] = 0;                                                       // 0x020AFEB9
                w.SleepAllowed = true;                                                 // FUN_02086C24
                foreach (int f in Frames(0x1E)) yield return f;
                _window.Show(0x52);
                while (!_window.Closed) yield return 0;
                _exit = 1;
                ended = true;
            }
        }
        if (!ended)
        {
            Waiting = true;
            while (true)                                                               // 0x021686A4
            {
                yield return 0;
                if (!w.IsHost)
                {
                    if (comm.MayProceed)
                    {
                        comm.ClearProceed();                                           // FUN_02088330
                        break;
                    }
                }
                else if (_answered && Enumerable.Range(1, Math.Max(0, w.PlayerCount - 1)).All(comm.IsReady))
                {
                    w.SendRecord(_game.Globals.PlayerRecords.Of(w.LocalSlot), w.LocalSlot);   // FUN_02086E04
                    yield return 0;
                    w.SendSeed((uint)(_game.Platform.Clock.Ticks * 33513982L / 64 / TimeSpan.TicksPerSecond));   // OS_GetTick
                    foreach (int f in Frames(8)) yield return f;
                    w.StartSync();                                                     // FUN_020872D4
                    foreach (int f in Frames(8)) yield return f;
                    w.SendProceed();                                                   // FUN_02087160
                    comm.ClearReady();                                                 // FUN_020882E0
                    break;
                }
                if (Broken(false))
                {
                    ended = true;
                    break;
                }
            }
            if (!ended)
            {
                comm.CountPlayers();                                                   // FUN_0208C1F0
                int players = BitConverter.ToInt32(setup);
                for (int i = players - (sbyte)setup[0x33]; i < players; i++) setup[0x32] |= (byte)(1 << i);
            }
        }
        yield return 0;
        if (_counter == 0)                                                             // 0x02168858
        {
            _game.Fade.Start(FadeKind.ToBlack, 1);
            while (!_game.Fade.Step()) yield return 0;
        }
        foreach (int f in Frames(2)) yield return f;
        _game.Globals.Director.ExitCode = _exit;                                       // 0x02168350
        Finished = true;
    }

    /// <summary>0x02168454, and the same at the end of 0x021686A4 (which leaves the sleep setting alone): the communication has
    /// an error.</summary>
    private bool Broken(bool allowSleep)
    {
        var comm = _game.Comm;
        if (!comm.HasError) return false;                                              // FUN_0208C220
        var setup = _game.Globals.Battle.Raw;
        if (setup[0x29] == 0)
        {
            comm.Close();
            if (allowSleep) comm.Wrappers.SleepAllowed = true;
            setup[0x28] = 0;
        }
        setup[0x29] = 0;
        _exit = 2;
        return true;
    }

    public void Update()
    {
        if (Finished) return;
        var p = _game.Platform;
        _window.Update();
        _answer.MoveNext();
        _main.MoveNext();
        if (Waiting) _print.MoveNext();
        p.TopScreen.Clear(0xFF000000);
        p.BottomScreen.Clear(0xFF000000);
        if (Waiting) _text.Draw(p.TopScreen, _textX, 0x52);
        _window.Draw(p.BottomScreen);
    }
}
