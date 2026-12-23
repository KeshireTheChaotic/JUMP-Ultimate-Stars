using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// CommWrapNewComer.cpp (overlay 1, create 0x021692F4, work 0x60): a friend joins the Wi-Fi group while the others are
/// already in the deck select. Only the friends' kind of group does that (FUN_02087770 = 2); for all others the object
/// waits for ever.
/// <list type="bullet">
/// <item>0x021697A4 waits for a slot in the queue (FUN_020888E4) or for somebody on the way (FUN_0219D794). Message 0x4E
/// takes the place of an open message, the scene is locked and the picture comes in with SE 0x78/0xB.</item>
/// <item>0x021698BC: still on the way. When nobody comes after all, the picture leaves again.</item>
/// <item>A new slot: the leader sends all settings again and a machine that was ready says so again (0x02169684); the
/// player's name (record copy, FUN_02070CDC) stays for 180 frames (0x021699C4, 0x02169A14).</item>
/// <item>0x02169A38, when the picture has gone: the next one, or the message closes and the scene goes on.</item>
/// </list>
/// The picture is Commu/challenge_3d.aar, bank 0x8FF000, on the 3D layer (the top screen) at (128, 96): motion 0 comes in,
/// 1 waits, 2 with the name, 3 leaves (0x02169B5C, 0x02169B94, 0x02169BD0, 0x02169C78). The name (font/DSFont.aft, black)
/// comes from x = 256 to 73 in 8 frames, y = 148, and leaves to -110 in the frames 6 to 18 of its second motion.
/// </summary>
public sealed class CommWrapNewComer
{
    private readonly JusGame _game;
    private readonly Ov05MessageWindow _window;               // +0x30
    private readonly CommWrapDisconnect? _disconnect;         // FUN_0208678C, 0x0214BE18
    private readonly Action _lock, _unlock;                   // +0x24, +0x28
    private readonly Stage _stage = new();
    private readonly SpriteWidget _picture;                   // +0x10
    private readonly NameWidget _name;                        // +0xC
    private readonly IEnumerator<int> _task;                  // +0
    private IEnumerator<int>? _show;
    private bool _hasName;                                    // +0x3A
    private bool _leave;                                      // +0x5C

    public CommWrapNewComer(JusGame game, Ov05MessageWindow window, CommWrapDisconnect? disconnect, Action @lock, Action unlock)
    {
        _game = game;
        _window = window;
        _disconnect = disconnect;
        _lock = @lock;
        _unlock = unlock;
        var res = new ResourceManager(game.Platform.Assets);
        res.Mount("Commu/challenge_3d.aar");
        _picture = _stage.Add(new SpriteWidget(new DstxBank(res.Read(0x8FF000, (byte)'@')),
            new AlmtMotionSet(res.Read(0x8FF000, (byte)'A')), 0x8FF000) { DrawPrio = 0x21000, Visible = false });
        _picture.SetPixelPosition(0x80, 0x60);
        _name = _stage.Add(new NameWidget(AlftFont.Load(game.Platform.Assets, "font/DSFont.aft"), 7) { DrawPrio = 0x20000, Visible = false });
        _name.SetPixelPosition(0x100, 0x94);
        _task = Main().GetEnumerator();
    }

    /// <summary>+0x50 (0x0216964C): 1 somebody is on the way, 2 a player has come. The countdown pauses meanwhile.</summary>
    public int State { get; private set; }
    public bool Busy => State != 0;
    /// <summary>+0x34 (0x02169660): the scene waits for the host; its message 0x4B stays.</summary>
    public bool Quiet { get; set; }
    /// <summary>+0x58: the picture is on screen.</summary>
    public bool PictureShown => _show is not null;
    public string ShownName => _hasName ? _name.Text : "";

    public void Update()
    {
        _task.MoveNext();
        if (_show is { } s && !s.MoveNext() && _show == s) _show = null;
        _stage.Update();
    }

    public void Draw(IScreen screen) => _stage.Draw(screen);

    /// <summary>0x02169784, 0x021697A4.</summary>
    private IEnumerable<int> Main()
    {
        while (!_game.Fade.Done) yield return 0;                                       // FUN_02073FE4
        yield return 0;
        var comm = _game.Comm;
        while (true)
        {
            yield return 0;
            State = 0;
            if (_disconnect is { Triggered: true }) yield break;                       // 0x02169780
            if (comm.Wrappers.WiFiMode != 2) continue;
            bool come = comm.HasQueuedSlot;
            if (!come && !comm.Wrappers.MoreAreComing) continue;
            State = come ? 2 : 1;
            yield return 0;
            if (!come && _disconnect is { Triggered: true }) yield break;              // 0x02169818
            if (!Quiet)                                                                // 0x02169908
            {
                if (_window.Open)
                {
                    _window.RequestClose();
                    while (_window.Open) yield return 0;
                }
                _window.Show(0x4E);
            }
            while (true)
            {
                if (!Quiet) _lock();                                                   // 0x02169670
                if (come) foreach (int f in SendAgain()) yield return f;               // 0x02169998
                Picture();
                if (!come)                                                             // 0x021698BC
                {
                    do yield return 0; while (!comm.HasQueuedSlot && comm.Wrappers.MoreAreComing);
                    if (comm.HasQueuedSlot)
                    {
                        come = true;
                        foreach (int f in SendAgain()) yield return f;
                        State = 2;
                        yield return 0;
                    }
                }
                if (come)                                                              // 0x021699C4
                {
                    int slot = comm.TakeQueuedSlot();
                    comm.Wrappers.DateFriend(slot);
                    if (slot >= 0) _name.Set(_game.Globals.PlayerRecords.Of(slot)[..0x14]);
                    _hasName = _name.Text.Length > 0;
                    for (int i = 0; i < 0xB4; i++) yield return 0;                     // 0x02169A14
                }
                _leave = true;
                do yield return 0; while (_show is not null);                          // 0x02169A38
                _hasName = false;
                _name.Set([]);
                come = comm.HasQueuedSlot;
                if (come) continue;
                if (!comm.Wrappers.MoreAreComing) break;
                State = 1;
            }
            if (Quiet) continue;
            _window.RequestClose();
            _unlock();
        }
    }

    /// <summary>0x02169684.</summary>
    private IEnumerable<int> SendAgain()
    {
        var comm = _game.Comm.Wrappers;
        var battle = _game.Globals.Battle;
        if (comm.IsHost)
        {
            comm.SendStage(battle.I32(0xC));
            comm.SendRule(battle.I32(0x10));
            comm.SendSetting1C(battle.I32(0x1C));
            comm.SendSetting2B(battle.Raw[0x2B]);
            comm.SendSetting2C(battle.Raw[0x2C]);
            comm.SendTeamFlag(battle.Raw[0x2D]);
            for (int i = 0; i < battle.I32(4); i++) comm.SendTeam(i, (sbyte)battle.Raw[0x2E + i]);
            yield return 0;
            int cpu = battle.I32(0) - battle.I32(4);
            comm.SendCpuCount(cpu);
            for (int i = 0; i < cpu; i++) comm.SendCpuLevel(battle.I32(4) + i, (sbyte)battle.Raw[0x34 + battle.I32(4) + i]);
            comm.SendCpuPlayers();
        }
        if (_game.Comm.IsReady(comm.LocalSlot)) comm.SendReady(comm.LocalSlot);
    }

    /// <summary>0x02169B38.</summary>
    private void Picture()
    {
        _leave = false;
        _show = PictureTask().GetEnumerator();
        _game.Platform.Sound.PlayEffect(0x78, 0xB);
    }

    private IEnumerable<int> PictureTask()
    {
        yield return 0;
        _picture.SetMotion(0x8FF000);
        _picture.Visible = true;
        do yield return 0; while (!_picture.AtEnd);
        _picture.SetMotion(0x8FF001);
        while (!_hasName && !_leave) yield return 0;
        if (_hasName)
        {
            _picture.SetMotion(0x8FF002);
            _name.Visible = true;
            for (int i = 0; i <= 8; i++)
            {
                _name.X = 0x100000 + (0x49000 - 0x100000) * i / 8;
                yield return 0;
            }
            while (!_leave) yield return 0;
        }
        _leave = false;
        _picture.SetMotion(0x8FF003);
        for (int i = 0; i <= 0x12; i++)
        {
            _name.X = i <= 6 ? 0x49000 : 0x49000 + (-0x6E000 - 0x49000) * (i - 6) / 12;
            yield return 0;
        }
        _name.Visible = _picture.Visible = false;
    }
}
