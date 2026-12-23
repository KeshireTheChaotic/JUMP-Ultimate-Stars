using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// SelectStandbyBar.cpp (overlay 1, create 0x021651CC, work 0x88): the scene's window object of the communication session,
/// and the bar at the bottom of the screen that shows which of the other players are ready. Bank 0x886000: base motion
/// 0x885FFE + players (at least 2), per other player 0x886017 + slot waiting or 0x88601B + slot ready. The bar slides in
/// from the left in 16 frames ('LI'); the plates follow the session's state after that (0x02165A20, 0x021657F0).
/// Type 0 lies at (0, 180), type 1 at (45, 180), type 2 has no picture (positions: static initializer 0x0216AF5C).
/// <para>Type 1 (Wi-Fi) counts down on four digits (0x886003 + digit, 0x88600D + digit in the last ten seconds): 30 seconds
/// for the host, 90 for a guest, in real time from the moment the bar has come in. It pauses while a newcomer joins
/// (<see cref="NewComer"/>) and stops when the group ends (<see cref="Disconnect"/>); at the end it calls
/// <see cref="TimeUp"/> once (0x02165A7C). The marks of a player's voice chat are the plate motions + 8 / + 0x10.</para>
/// </summary>
public sealed class SelectStandbyBar : ICommWindow
{
    private readonly JusGame _game;
    private readonly Stage _stage = new();
    private readonly Widget? _root;                           // +8
    private readonly SpriteWidget? _base;                     // +0x20
    private readonly SpriteWidget[] _plates = [];             // +0x10
    private readonly Tween? _slide;
    private readonly SpriteWidget[] _digits = [];             // +0x24
    private readonly int _limit;                              // +0x84, seconds
    private TimeSpan _start, _pausedAt;                       // +0x5C, +0x64
    private bool _started, _paused;                           // the task 0x02165A7C, +0x71

    /// <summary>+0x70: the countdown runs.</summary>
    public bool Counting { get; private set; }
    /// <summary>+0x38: the time is up.</summary>
    public Action? TimeUp { get; set; }
    /// <summary>+0x54.</summary>
    public CommWrapDisconnect? Disconnect { get; set; }
    /// <summary>+0x58.</summary>
    public CommWrapNewComer? NewComer { get; set; }
    /// <summary>The seconds and hundredths on the bar (for tests).</summary>
    public (int Seconds, int Hundredths) Shown { get; private set; }

    /// <summary>+0x3C: everybody goes on (<see cref="CommCode.Proceed"/>).</summary>
    public Action? Proceed { get; set; }
    /// <summary>+0x40: a slot left, or the host is gone.</summary>
    public Action? Left { get; set; }
    /// <summary>+0x44: a player is ready.</summary>
    public Action? Ready { get; set; }
    /// <summary>+0x48: custom message 0x123.</summary>
    public Action? Custom { get; set; }
    /// <summary>+0x4C: the session is broken.</summary>
    public Action? Error { get; set; }
    /// <summary>+0x86 (0x02165CB8): custom message 0x123 has come.</summary>
    public bool CustomSeen { get; private set; }

    public SelectStandbyBar(JusGame game, int prio, int type)
    {
        _game = game;
        game.Comm.Wrappers.SetWindow(this);
        _limit = game.Comm.Wrappers.IsHost ? 0x1E : 0x5A;
        if (type == 2) return;
        var res = new ResourceManager(game.Platform.Assets);
        res.Mount("deckselect/deckselect.aar");
        res.Mount("deckselect/standby_c_obj.aar");
        var (bank, motions) = VsSceneArt.Bank(res, 0x886000);
        SpriteWidget Sprite(int motion, int x, int p)
        {
            var w = _root!.Add(new SpriteWidget(bank, motions, motion) { DrawPrio = p << 12 });
            w.SetPixelPosition(x, 0);
            return w;
        }
        _root = _stage.Add(new Widget { DrawPrio = prio << 12 });
        int left = type == 1 ? 0x2D : 0;
        _root.SetPixelPosition(left - 0x100, 0xB4);
        _slide = _root.Attach(Tween.Position(_root, left << 12, 0xB4 << 12, 0x10, Tween.FlagWrap, repeat: false));
        _base = Sprite(0x886000, 0, prio);
        _plates = new SpriteWidget[4];
        for (int i = 0, k = 0; i < 4; i++)
        {
            _plates[i] = Sprite(Plate(i), 0x30 + 0x18 * k, prio - 1);                  // 0x0216D5E8 + k * 0xC
            _plates[i].Visible = i < game.Globals.Battle.I32(4) && i != game.Globals.Battle.I32(8);
            if (_plates[i].Visible) k++;
        }
        if (type == 1)
        {
            int[] at = [-0x25, -0x1D, -0x10, -8];                                      // 0x0216D624
            _digits = [.. at.Select(x => Sprite(0x886003, x, prio - 1))];
            Counting = true;
            _start = game.Platform.Clock;
        }
        Refresh();
        if (type == 1) ShowTime(_limit, 0, 0x886003);
    }

    /// <summary>The motion a player's plate shows, null when it is hidden (for tests).</summary>
    public int? PlateMotion(int slot) => _plates[slot].Visible ? _plates[slot].MotionId : null;

    private int Plate(int slot) => (_game.Comm.IsReady(slot) ? 0x88601B : 0x886017) + slot
        + _game.Comm.Wrappers.VoiceOf(slot) switch { 1 => 8, 2 => 0x10, _ => 0 };      // FUN_020872B0

    /// <summary>+0x70 = 0.</summary>
    public void StopCountdown() => Counting = false;

    /// <summary>0x02165BA4, twice: a leading zero of the seconds is hidden.</summary>
    private void ShowTime(int seconds, int hundredths, int motion)
    {
        Shown = (seconds, hundredths);
        _digits[0].Visible = seconds >= 10;
        if (_digits[0].Visible) Show(_digits[0], motion + seconds / 10);
        Show(_digits[1], motion + seconds % 10);
        Show(_digits[2], motion + hundredths / 10);
        Show(_digits[3], motion + hundredths % 10);
    }

    /// <summary>0x02165A7C.</summary>
    private void Count()
    {
        var now = _game.Platform.Clock;
        if (Disconnect is { Triggered: true }) Counting = false;
        if (NewComer is { Busy: true })
        {
            if (!_paused) (_paused, _pausedAt) = (true, now);
        }
        else if (_paused)
        {
            _paused = false;
            _start += now - _pausedAt;
        }
        Refresh();
        if (!Counting || _paused) return;
        long left = _limit * 1000L - (long)(now - _start).TotalMilliseconds;
        if (left <= 0) ShowTime(0, 0, 0x88600D);
        else ShowTime((int)(left / 1000), (int)(left % 1000 / 10), left < 10000 ? 0x88600D : 0x886003);
        if (now - _start <= TimeSpan.FromSeconds(_limit)) return;
        TimeUp?.Invoke();
        Counting = false;
    }

    /// <summary>0x021657F0.</summary>
    private void Refresh()
    {
        int players = Math.Max(_game.Globals.Battle.I32(4), 2), local = _game.Globals.Battle.I32(8);
        Show(_base!, 0x885FFE + players);
        for (int i = 0; i < 4; i++)
        {
            _plates[i].Visible = i < players && i != local;
            if (_plates[i].Visible) Show(_plates[i], Plate(i));
        }
    }

    private static void Show(SpriteWidget w, int motion)
    {
        if (w.MotionId != motion) w.SetMotion(motion);
    }

    public void Update()
    {
        if (_root is null) return;
        if (_started) Count();
        else if (!_slide!.Running)                                                     // 0x02165A20
        {
            _start = _game.Platform.Clock;
            _started = true;
        }
        _stage.Update();
    }

    public void Draw(IScreen screen)
    {
        if (_root is not null) _stage.Draw(screen);
    }

    /// <summary>0x02165CCC.</summary>
    public void OnCommMessage(CommMessage m)
    {
        var comm = _game.Comm.Wrappers;
        if (comm.Role != CommRole.Watcher)
        {
            var save = _game.Globals.Save.Image.Data;
            int deck = _game.Globals.Battle.Raw[0x24 + _game.Globals.Battle.I32(8)];
            comm.AnswerExchange(m, save.AsSpan(0xAB8, 0x4C), save.AsSpan(0xB04 + deck * 0x5C, 0x5C));   // FUN_020884E4
        }
        switch (m.Id)
        {
            case CommMessageId.Data when (CommCode)m.Code == CommCode.Ready && (uint)m.Value < 4:
                if (_root is not null) _plates[m.Value].SetMotion(0x88601B + m.Value);
                Ready?.Invoke();
                break;
            case CommMessageId.Data when (CommCode)m.Code == CommCode.Proceed: Proceed?.Invoke(); break;
            case CommMessageId.Data when (CommCode)m.Code == CommCode.SlotLeft: Left?.Invoke(); break;
            case CommMessageId.Custom when m.Code == 0x123:
                if (m.Data.Length < 2 || BitConverter.ToUInt16(m.Data) > 3) break;
                Custom?.Invoke();
                CustomSeen = true;
                break;
            case CommMessageId.Disconnected: Left?.Invoke(); break;
            case CommMessageId.Error: Error?.Invoke(); break;
        }
    }

    /// <summary>0x02165C6C.</summary>
    public static void SendCustom(JusGame game) =>
        game.Comm.Wrappers.SendCustom(0x123, BitConverter.GetBytes((ushort)game.Comm.Wrappers.LocalSlot));

    /// <summary>0x02165634.</summary>
    public void End() => _game.Comm.Wrappers.SetWindow(null);
}
