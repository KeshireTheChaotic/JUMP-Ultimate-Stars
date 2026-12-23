using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenuWrlsWatchWait.cpp (overlay 7): CommuMenuWrlsWatchWait_Add 0x02164344, page 5 of CommuMenu and scene 36. A machine that
/// only watches waits here while the players choose decks, stage and rules; the board <see cref="SelectStandby"/> on the top
/// screen follows the settings. It goes on (exit code 1) when the host starts the battle, and ends with 0 when the player
/// goes back or the group ends.
///
/// <para>Two tasks (0x02164B68: answer the start; 0x02164CC0: look for a lost connection) and the session messages
/// (0x02164D80).</para>
/// </summary>
public sealed class CommuWatchWait : CommuPage, ICommWindow
{
    private readonly TileBackground _map;
    private readonly Widget _panel, _banner;
    private readonly RecordedMotionPlayer _panelSlide, _bannerSlide;
    private readonly SelectStandby _board;
    private readonly IEnumerator<int> _answer, _watch;      // +0x24, +0x28
    private int _exit;                                      // +0x60
    private int _decksDone;                                 // +0x5C
    private bool _leaving;

    public CommuWatchWait(JusGame game) : base(game, "Common/button.aar", "Commu/watch_battle_obj_3d.aar")
    {
        _map = new TileBackground(DsigImage.Load(Res, "Commu/watch_battle.dig"), AltmMap.Load(Res, "Commu/watch_battle.atm"));
        SetPlayers(game.Comm.PlayerCount, game.Comm.PlayerCount);                      // 0x020AFE98 = 0, FE90 and FE94
        _board = new SelectStandby(game);
        _board.SlideIn();                                                              // 0x02164B22
        AddTitle(0x810000);
        AddBack(BackReleased);
        _panel = Stage.Add(new Widget { Y = -0xC0000 });
        _panelSlide = new RecordedMotionPlayer(_panel);
        _panelSlide.Add(new RecordedMotion(1, [(0, 0, -0xC0000), (8, 0, 0)], [(0, true)], linear: true));
        Place(_panel, Sprite(0x810000, 3, 0x80), 0x98, 0x98);
        Place(_panel, Sprite(0x810000, 2, 0x80), 0x9C, 0x6C);
        _banner = Stage.Add(new Widget());
        _banner.SetPixelPosition(-0x78, 0x54);
        _bannerSlide = new RecordedMotionPlayer(_banner);
        _bannerSlide.Add(new RecordedMotion(1, [(0, -0x78000, 0x54000), (8, 0x7C000, 0x54000)], [(0, true)], linear: true));
        Place(_banner, Sprite(0x810000, 1, 0x7E), 0, 0);
        game.PlayMusic(5, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
        game.Comm.Wrappers.SetWindow(this);                                            // FUN_02086CAC
        _panelSlide.Play(1);
        _bannerSlide.Play(1);
        _answer = Run(Answer());
        _watch = Run(Watch());
    }

    public SelectStandby Board => _board;

    private void SetPlayers(int all, int players)
    {
        var b = Game.Globals.Battle.Raw;
        BitConverter.TryWriteBytes(b.AsSpan(8), 0);
        BitConverter.TryWriteBytes(b, all);
        BitConverter.TryWriteBytes(b.AsSpan(4), players);
    }

    /// <summary>0x02164B68, 0x02164B88: once the host has started, this machine is ready.</summary>
    private IEnumerable<int> Answer()
    {
        foreach (int f in Fade()) yield return f;
        InputOn = true;
        var comm = Game.Comm;
        do yield return 0; while (!comm.IsStarted);
        comm.Wrappers.SendReady(comm.Wrappers.LocalSlot);
        SetPlayers(comm.Wrappers.PlayerCount + (sbyte)Game.Globals.Battle.Raw[0x33], comm.Wrappers.PlayerCount);
    }

    /// <summary>0x02164CC0.</summary>
    private IEnumerable<int> Watch()
    {
        var comm = Game.Comm;
        while (!Game.Fade.Done || !comm.IsDisconnected) yield return 0;
        comm.ClearDisconnected();
        Back.Locked = true;
        if (!comm.IsStarted || comm.IsEnding)
        {
            foreach (int f in ShowAndWait(comm.IsStarted ? 0x4A : 0x51)) yield return f;
            Leave();
        }
        else comm.Wrappers.RaiseError();
        comm.ClearProceed();
    }

    /// <summary>0x02164D80.</summary>
    public void OnCommMessage(CommMessage m)
    {
        var comm = Game.Comm;
        if (m.Id == CommMessageId.Error) Leave();
        if (m.Id != CommMessageId.Data) return;
        switch ((CommCode)m.Code)
        {
            case CommCode.Proceed when _decksDone < 2:                                 // the member entry's
                SetPlayers(comm.PlayerCount, comm.PlayerCount);
                comm.ClearProceed();
                break;
            case CommCode.Proceed:                                                     // the battle's
                comm.Wrappers.StopVoice();
                comm.Wrappers.BeginBarrier();
                comm.ClearReady();
                comm.ClearProceed();
                _exit = 1;
                Leave();
                break;
            case CommCode.SlotAssigned:
                BitConverter.TryWriteBytes(Game.Globals.Battle.Raw.AsSpan(8), 0);
                break;
            case CommCode.SlotLeft or CommCode.NameDone:
                BitConverter.TryWriteBytes(Game.Globals.Battle.Raw, comm.PlayerCount);
                BitConverter.TryWriteBytes(Game.Globals.Battle.Raw.AsSpan(4), comm.PlayerCount);
                break;
            case CommCode.DeckDone: _decksDone = 2; break;
        }
    }

    /// <summary>0x02164E8C, 0x02164BD0.</summary>
    private void BackReleased()
    {
        Effect(Game, 0);
        InputOn = false;
        Stop(_watch);
        Game.Comm.Wrappers.Disconnect();                                               // FUN_020871F4
        Leave();
    }

    /// <summary>0x02164E54.</summary>
    private void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        Stop(_answer);
        Stop(_watch);
        InputOn = false;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        Run(End());
    }

    /// <summary>0x02164BE4.</summary>
    private IEnumerable<int> End()
    {
        foreach (int f in Fade()) yield return f;
        var w = Game.Comm.Wrappers;
        if (_exit == 0)
        {
            if (!w.HasError) w.Close();                                                // FUN_02086D30
            else _exit = 1;
        }
        w.SetWindow(null);
        Game.Platform.Sound.ReleaseSceneSoundData();
        Game.Globals.Director.ExitCode = _exit;                                        // DAT_020AFCB8
        Finished = true;
    }

    protected override void Step()
    {
        _panelSlide.Step();
        _bannerSlide.Step();
        _board.Update();
    }

    protected override void DrawBottom(IScreen screen) => DrawMap(screen, _map, _panel);

    protected override void DrawTop(IScreen screen)
    {
        DrawBase(screen);
        _board.Draw(screen);
    }
}
