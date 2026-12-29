using Jus.Game.Assets;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Net;

/// <summary>
/// The battle scene of a group: a <see cref="BattleScene"/> under a <see cref="RollbackSession"/> between the machines of
/// the communication session. In the original the scenes from the start of the synchronised input (FUN_020872D4: rule select
/// 0x02164274, scene 43 0x02168764) to the result screen (FUN_0208730C in Result_Add) run in lockstep; only the battle has
/// anything in it that has to agree, so the port's exchange covers only the battle.
/// </summary>
/// <remarks>Battle_PauseWiFiCreate 0x0214F524 (only on Wi-Fi) holds the battle until every machine is there and again when
/// input is missing; the session does that here. Its task 0x0214F740 shows the loading icon when it has waited for 0x3C
/// frames and hides it as the battle goes on.</remarks>
public sealed class NetBattle(JusGame game, BattleSetup setup, IOv06StageTable? stages, RollbackOptions? options = null)
    : NetPlay<BattleScene>(game, "network battle", () => new BattleScene(game, setup, stages), options)
{
    private readonly JusGame _game = game;
    private int _waited;                                                              // +0xA

    protected override void AfterTick(bool waiting)
    {
        if (_game.Comm.WiFi is null) return;
        if (!waiting) _waited = 0;
        else if (_waited < 0x3C)
        {
            _waited++;
            return;
        }
        _game.Comm.Wrappers.Loading.Visible = waiting;
        // the port waits before the first frame, where the screens are still dark; the original after the fade
        if (waiting && Session is { Running: false }) _game.Platform.TopScreen.Brightness = 0;
    }
}

/// <summary>An <see cref="INetScene"/> under a <see cref="RollbackSession"/> between the machines of the communication
/// session.</summary>
public class NetPlay<T> : ISceneTask, IDisposable where T : class, INetScene
{
    /// <summary>The link by place in the session instead of by aid. Places are the slots in order: players first, then
    /// watchers. Every machine knows all slots (<see cref="CommCode.SlotAssigned"/>).</summary>
    private sealed class PlaceLink(IRollbackLink link, int[] aids) : IRollbackLink
    {
        public void Send(int peer, ReadOnlySpan<byte> packet) => link.Send(aids[peer], packet);

        public bool TryReceive(out int peer, out ReadOnlySpan<byte> packet)
        {
            bool any = link.TryReceive(out int aid, out packet);
            peer = any ? Array.IndexOf(aids, aid) : -1;                               // the session ignores packets from -1
            return any;
        }
    }

    private readonly JusGame _game;
    private readonly string _name;                                                    // in the log
    private readonly SceneRollback<T> _simulation;
    private readonly RollbackSession? _session;
    private readonly NetInput[] _nothing;
    private readonly int[] _aids = [];                                                // by place
    private bool _broken;
    private int _frame;

    /// <param name="create">Makes the scene; the random generator is seeded and the platform is the rollback one.</param>
    public NetPlay(JusGame game, string name, Func<T> create, RollbackOptions? options = null)
    {
        _game = game;
        _name = name;
        var comm = game.Comm.Wrappers;
        // Everybody has the seed from the host's message (FUN_020870E8). The scenes in between run free in the port, so the
        // generator is put back to it here instead of relying on them to have drawn equally often.
        game.BattleRandom.Seed(comm.Seed);
        _simulation = new SceneRollback<T>(game, create);

        var places = Enumerable.Range(0, CommSession.Machines).Select(aid => (Aid: aid, Slot: comm.SlotOfAid(aid)))
            .Where(m => m.Slot >= 0).OrderBy(m => m.Slot).ToArray();
        int players = places.Count(m => m.Slot < CommSession.Players), self = Array.FindIndex(places, m => m.Slot == comm.LocalSlot);
        _nothing = new NetInput[Math.Max(players, 1)];
        bool inOrder = places.Take(players).Select((m, i) => m.Slot == i).All(ok => ok);
        if (comm.Link is { } link && self >= 0 && players > 0 && inOrder && !comm.HasError)
        {
            _aids = [.. places.Select(m => m.Aid)];
            _session = new RollbackSession(_simulation, new PlaceLink(link, _aids), comm.Seed * 0x9E3779B1 ^ comm.GroupId, players, self,
                places.Length, (options ?? new()) with { PlayOnWithoutLost = game.Comm.WiFi is not null });
        }
        else Break($"no complete group (slots {string.Join(' ', places.Select(m => m.Slot))}, own {comm.LocalSlot})", RollbackError.NoStart);
    }

    public T Scene => _simulation.Scene;
    public RollbackSession? Session => _session;
    public bool Finished { get; private set; }

    public void Update()
    {
        if (Finished) return;
        var comm = _game.Comm;
        if (!_broken && _session is { } s)
        {
            if (comm.Wrappers.HasError) Break("the group broke up", RollbackError.PeerLost);
            else
            {
                if (comm.WiFi is { } wifi) FollowGroup(s, wifi);
                s.Tick(s.Watching ? default : NetInput.From(_game.Platform.Input));
                _frame = s.Frame;
                if (s.Running) comm.SetSyncRunning();
                if (s.Error != RollbackError.None) Break($"{s.Error}, machine {s.ErrorPeer}, frame {s.Frame}", s.Error);
                else if (s.Finished) End();
                AfterTick(!_broken && !Finished && s.Waiting);
            }
        }
        if (!_broken || Finished) return;
        // without the others the scene only runs to its end (a battle with code 1, FUN_0214DEEC); the director then goes to
        // scene 42
        Scene.CommunicationError = true;
        if (!Scene.Finished) _simulation.Step(_frame++, _nothing, replay: false);
        if (Scene.Finished) End();
    }

    /// <summary>Called once per frame while the machines are together; <paramref name="waiting"/> = the scene stands still.</summary>
    protected virtual void AfterTick(bool waiting) { }

    /// <summary>On Wi-Fi the scene goes on without a machine that is gone (<see cref="RollbackOptions.PlayOnWithoutLost"/>); one
    /// that only some machines have lost is put out by all.</summary>
    private void FollowGroup(RollbackSession s, IWiFiGame wifi)
    {
        for (int i = 0; i < _aids.Length; i++)
        {
            if (i == s.Self) continue;
            bool here = (wifi.MemberMask >> _aids[i] & 1) != 0;
            if ((s.LostMachines >> i & 1) != 0)
            {
                if (here) wifi.CloseConnection(_aids[i]);
            }
            else if (!here) s.Lose(i);
        }
    }

    private void Break(string why, RollbackError error)
    {
        _broken = true;
        AfterTick(false);
        _game.Platform.Log($"{_name}: {why}");
        if (error != RollbackError.None) _game.Comm.Wrappers.SyncFailed(error, why);
        _session?.Leave();
    }

    private void End()
    {
        if (_session is { } s) _game.Platform.Log($"{_name}: {s.Frame} frames, {s.Rollbacks} rollbacks, {s.ReplayedFrames} frames replayed");
        Finished = true;
        Dispose();
    }

    /// <summary>Give the game its own platform back; also when the scene is dropped before its end (soft reset).</summary>
    public void Dispose() => _simulation.Dispose();
}
