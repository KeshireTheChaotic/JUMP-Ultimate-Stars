using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// CommWrapDisconnect.cpp (ARM9, create 0x02086798, work 0x28): leaving the group in the deck, stage and rule select, and
/// noticing that it ended.
/// <list type="bullet">
/// <item>The watch task (0x02086A14, then 0x02086A4C every frame once the screen has faded in): a guest's request to end
/// (0x020882A8) makes the host end the communication (0x02086ACC); a disconnect (0x020882C4) ends the scene
/// (0x020868A8).</item>
/// <item>The question task (0x02086B04, started by the back button through 0x020869EC): message 0x49; "yes" makes the host
/// end the communication and a guest ask the host for it (0x020871D0).</item>
/// </list>
/// 0x020869C8 (+0x23: notice both, but do nothing) is only called by J Quiz.
/// </summary>
public sealed class CommWrapDisconnect
{
    private readonly JusGame _game;
    private readonly Ov05MessageWindow _window;                // +8 = +0x1C
    private readonly Action _end;                              // +0x10
    private readonly Action? _lock, _unlock;                   // +0x14, +0x18
    private IEnumerator<int>? _watch, _question;               // +0, +4
    private bool _asked;                                       // +0x21: this machine asked for the end, no message then
    private bool _ended;                                       // +0x22
    private bool _finished;                                    // +0x24
    private bool _closeQuestion;                               // +0x25

    public CommWrapDisconnect(JusGame game, Ov05MessageWindow window, Action end, Action? @lock, Action? unlock)
    {
        _game = game;
        _window = window;
        _end = end;
        _lock = @lock;
        _unlock = unlock;
        _watch = Watch().GetEnumerator();
    }

    /// <summary>+0x20 (0x020869B8): the group ends; the scene is about to leave.</summary>
    public bool Triggered { get; private set; }

    /// <summary>0x020869D0: the scene leaves for another reason and the watch stops. False when the group ends already.</summary>
    public bool TryFinish()
    {
        if (Triggered) return false;
        _finished = true;
        return true;
    }

    /// <summary>+0x23 (0x020869C8).</summary>
    public bool Ignore { get; set; }

    /// <summary>0x0208689C, the time limit 0x0215CB54: the question goes away without an answer.</summary>
    public void CloseQuestion() => _closeQuestion = true;

    /// <summary>0x020869EC, the back button: ask whether to leave the group.</summary>
    public void Ask()
    {
        if (Triggered) return;
        _lock?.Invoke();
        _question = Question().GetEnumerator();
    }

    public void Update()
    {
        if (_watch is { } w && !w.MoveNext() && _watch == w) _watch = null;
        if (_question is { } q && !q.MoveNext() && _question == q) _question = null;
    }

    /// <summary>0x02086A14, 0x02086A4C.</summary>
    private IEnumerable<int> Watch()
    {
        while (!_game.Fade.Done) yield return 0;                                       // FUN_02073FE4
        yield return 0;
        var comm = _game.Comm;
        if (comm.Wrappers.TakeGroupClosed()) comm.Wrappers.Disconnect();               // F_0219A8E0, FUN_020871F4, F_0219A920
        while (true)
        {
            yield return 0;
            if (_finished) continue;
            if (comm.Wrappers.IsHost && comm.IsEndRequested)
            {
                comm.ClearEndRequested();
                if (Ignore) continue;
                Triggered = true;
                _lock?.Invoke();                                                       // FUN_02086998
                _asked = false;
                yield return 0;
                foreach (int f in EndGroup()) yield return f;
                yield break;
            }
            if (!comm.IsDisconnected) continue;
            comm.ClearDisconnected();
            if (Ignore) continue;
            Triggered = true;
            foreach (int f in Ended()) yield return f;
            yield break;
        }
    }

    /// <summary>0x02086ACC: the host tells the others and leaves.</summary>
    private IEnumerable<int> EndGroup()
    {
        var comm = _game.Comm.Wrappers;
        if (!comm.IsWiFi)
        {
            comm.SendEnding();
            yield return 0;
            yield return 0;
        }
        comm.Disconnect();
        foreach (int f in Ended()) yield return f;
    }

    /// <summary>0x020868A8: message 0x4A (Wi-Fi 0x48) unless this machine asked for it, then the scene's end.</summary>
    private IEnumerable<int> Ended()
    {
        _ended = true;
        _lock?.Invoke();
        bool wifi = _game.Comm.Wrappers.IsWiFi;
        if ((wifi || _game.Comm.IsEnding) && !_asked)
        {
            if (_window.Open)                                                          // func_0x021BACF4
            {
                _window.RequestClose();
                while (!_window.Closed) yield return 0;
            }
            _game.Platform.Sound.PlayEffect(0x78, 0xB);
            _window.Show(wifi ? 0x48 : 0x4A);
            while (!_window.Closed) yield return 0;
        }
        _end();
    }

    /// <summary>0x02086B04.</summary>
    private IEnumerable<int> Question()
    {
        _window.Show(0x49);
        while (!_window.Closed)
        {
            if (_window.Decided && _window.Answer == 0) _closeQuestion = false;        // func_0x021BACEC
            if (_closeQuestion) { _window.RequestClose(); break; }
            yield return 0;
        }
        if (_closeQuestion || _ended) yield break;
        if (_window.Answer != 0) { _unlock?.Invoke(); yield break; }                   // func_0x021BACFC
        Triggered = true;
        _asked = true;
        if (_game.Comm.Wrappers.IsHost) _watch = EndGroup().GetEnumerator();
        else _game.Comm.Wrappers.SendEndRequest();
    }

    /// <summary>0x02086838, when the scene is torn down: a group that ended as announced is closed, any other loss is a
    /// communication error (the director then goes to scene 42).</summary>
    public void End()
    {
        var comm = _game.Comm.Wrappers;
        comm.SetWindow(null);
        if (!_ended) return;
        if (!comm.IsWiFi && !_game.Comm.IsEnding) { comm.RaiseError(); return; }
        comm.Close();
        if (!comm.IsWiFi) comm.SleepAllowed = true;                                    // FUN_02086C24
    }
}
