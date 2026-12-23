using Jus.Game;

namespace Jus.Host;

/// <summary>Maps physical devices into the original DS pad before its once-per-frame latch.</summary>
internal sealed class HostPlatform(GdiScreen top, GdiScreen bottom, ISaveStorage save, IAssetSource assets,
    ISound sound, Action<string> log) : IPlatform
{
    private readonly HashSet<int> _keys = [];
    private bool _touching, _suppress;
    private int _tx, _ty;

    public GdiScreen Top => top;
    public GdiScreen Bottom => bottom;
    public IScreen TopScreen => top;
    public IScreen BottomScreen => bottom;
    public InputState Input { get; private set; }
    public ISaveStorage Save => save;
    public IAssetSource Assets => assets;
    public ISound Sound => sound;
    public string? OwnerName { get; init; }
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
        bool neutral = _keys.Count == 0 && controller.Count == 0 && !_touching;
        if (_suppress && neutral && physicalEnabled) _suppress = false;
        bool active = physicalEnabled && !_suppress;
        Input = InputState.Next(Input, (active ? bindings.Map(_keys, controller) : PadButtons.None) | injected,
            (active && _touching) || injectedTouch, _tx, _ty);
    }
}
