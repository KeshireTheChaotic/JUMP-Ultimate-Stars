using Jus.Game;

namespace Jus.Host;

/// <summary>Maps physical devices into the original DS pad before its once-per-frame latch.</summary>
internal sealed class HostPlatform(IScreen top, IScreen bottom, ISaveStorage save, IAssetSource assets,
    ISound sound, Action<string> log) : IPlatform
{
    private readonly HashSet<int> _keys = [];
    private bool _touching, _suppress;
    private int _tx, _ty;

    public IScreen TopScreen => top;
    public IScreen BottomScreen => bottom;
    public InputState Input { get; private set; }
    public ISaveStorage Save => save;
    public IAssetSource Assets => assets;
    public ISound Sound => sound;
    public string? OwnerName { get; init; }
    /// <summary>--seed: the clock starts at this many OS ticks and counts frames instead of real time. The game seeds its random
    /// numbers with it (<see cref="JusGame.ReseedRandom"/>).</summary>
    public uint? FixedClock { get; init; }
    private long _frames;
    public TimeSpan Clock => FixedClock is { } start ? OsTicks.ToTime(start) + TimeSpan.FromSeconds(_frames / 59.8261) : TimeSpan.FromMilliseconds(Environment.TickCount64);
    public void Log(string message) => log(message);

    public void Key(int vk, bool down)
    {
        if (down) _keys.Add(vk); else _keys.Remove(vk);
    }
    public void Touch(bool down, int x, int y) => (_touching, _tx, _ty) = (down, x, y);
    public void SuppressUntilNeutral() { _suppress = true; _touching = false; }
    public void ReleaseAll() { _keys.Clear(); SuppressUntilNeutral(); }

    public void BeginFrame(PadButtons injected, bool injectedTouch, InputBindings bindings,
        IReadOnlySet<ControllerButton> controller, bool physicalEnabled)
    {
        _frames++;
        bool neutral = _keys.Count == 0 && controller.Count == 0 && !_touching;
        if (_suppress && neutral && physicalEnabled) _suppress = false;
        bool active = physicalEnabled && !_suppress;
        Input = InputState.Next(Input, (active ? bindings.Map(_keys, controller) : PadButtons.None) | injected,
            (active && _touching) || injectedTouch, _tx, _ty);
    }
}
