using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Net;

/// <summary>A <see cref="BattleScene"/> as <see cref="RollbackSession"/> runs it.</summary>
public sealed class BattleRollback(JusGame game, Func<BattleScene> create) : SceneRollback<BattleScene>(game, create);

/// <summary>A scene of several machines as <see cref="RollbackSession"/> runs it. Nothing the scene refers to may lead to the
/// session itself, because all of it is saved and restored.</summary>
public class SceneRollback<T> : IRollbackSimulation, IDisposable where T : class, INetScene
{
    /// <summary>The state outside the scene's own objects. <see cref="Widget.Sequence"/>'s counter is not part of it: it only
    /// ever has to grow for widgets to keep their order.</summary>
    private sealed class Slot(SnapshotPolicy policy)
    {
        public readonly ObjectSnapshot Objects = new(policy);
        public int Music, TopBrightness, BottomBrightness;
    }

    private readonly JusGame _game;
    private readonly RollbackPlatform _platform;
    private readonly IDisposable _platformUse;
    private readonly SnapshotPolicy _policy = NewPolicy();
    private readonly Dictionary<int, Slot> _slots = [];
    private readonly Stack<Slot> _free = new();

    /// <param name="create">Makes the scene; the game's platform is already the rollback one.</param>
    public SceneRollback(JusGame game, Func<T> create)
    {
        _game = game;
        _platform = new RollbackPlatform(game.Platform);
        _platformUse = game.UsePlatform(_platform);
        Scene = create();
    }

    public static SnapshotPolicy NewPolicy() => new(typeof(JusGame), typeof(IPlatform), typeof(IScreen), typeof(ISound),
        typeof(IAssetSource), typeof(ISaveStorage), typeof(JusTables));

    public T Scene { get; }
    public bool Finished => Scene.Finished;
    public ulong Checksum() => Scene.SyncHash();

    public void Step(int frame, ReadOnlySpan<NetInput> inputs, bool replay)
    {
        _platform.BeginFrame(frame, replay);
        try { Scene.RunNetFrame(inputs, draw: !replay); }
        finally { _platform.EndFrame(); }
    }

    public void SaveState(int frame)
    {
        if (!_slots.Remove(frame, out var s) && !_free.TryPop(out s)) s = new Slot(_policy);
        s.Objects.Save(Scene, _game.Globals, _game.BattleRandom, _game.Fade);
        s.Music = _game.LoadedMusic;
        s.TopBrightness = _platform.TopScreen.Brightness;
        s.BottomBrightness = _platform.BottomScreen.Brightness;
        _slots[frame] = s;
    }

    public void LoadState(int frame)
    {
        var s = _slots[frame];
        s.Objects.Restore();
        _game.LoadedMusic = s.Music;
        _platform.TopScreen.Brightness = s.TopBrightness;
        _platform.BottomScreen.Brightness = s.BottomBrightness;
    }

    public void DropState(int frame)
    {
        if (_slots.Remove(frame, out var s)) _free.Push(s);
    }

    /// <summary>Give the game its own platform back.</summary>
    public void Dispose() => _platformUse.Dispose();
}
