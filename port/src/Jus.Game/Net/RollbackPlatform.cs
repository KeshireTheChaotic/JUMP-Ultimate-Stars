namespace Jus.Game.Net;

/// <summary>
/// The platform a rollback battle runs on. It passes everything through, except that a frame that runs again plays only the
/// sounds it did not play the first time, and that the screens' brightness is part of the saved state.
/// </summary>
internal sealed class RollbackPlatform(IPlatform inner) : IPlatform, ISound
{
    private const int Ring = 256;
    private readonly record struct Call(int Kind, int A, int B);
    private readonly List<Call>[] _played = [.. Enumerable.Range(0, Ring).Select(_ => new List<Call>())];
    private readonly int[] _playedFrame = new int[Ring];
    private readonly List<Call> _before = [];
    private List<Call>? _now;

    public IPlatform Inner => inner;
    public IScreen TopScreen => inner.TopScreen;
    public IScreen BottomScreen => inner.BottomScreen;
    public InputState Input => inner.Input;
    public ISaveStorage Save => inner.Save;
    public IAssetSource Assets { get; } = new CachedAssets(inner.Assets);
    public ISound Sound => this;
    public TimeSpan Clock => inner.Clock;
    public string? OwnerName => inner.OwnerName;
    public void Log(string message) { if (!Replaying) inner.Log(message); }

    /// <summary>The frame that runs now ran before.</summary>
    public bool Replaying { get; private set; }

    /// <summary>Start of a frame. In a replay, the calls the frame made before are matched against the new ones.</summary>
    public void BeginFrame(int frame, bool replay)
    {
        int slot = frame % Ring;
        _before.Clear();
        if (replay && _playedFrame[slot] == frame) _before.AddRange(_played[slot]);
        Replaying = replay;
        _playedFrame[slot] = frame;
        _now = _played[slot];
        _now.Clear();
    }

    public void EndFrame()
    {
        _now = null;
        Replaying = false;
    }

    /// <summary>True when the call has to reach the sound output.</summary>
    private bool First(int kind, int a = 0, int b = 0)
    {
        var c = new Call(kind, a, b);
        _now?.Add(c);
        return !_before.Remove(c);
    }

    public void PlayEffect(int id, int arg) { if (First(0, id, arg)) inner.Sound.PlayEffect(id, arg); }
    public void PlayMusic(int id, int arg) { if (First(1, id, arg)) inner.Sound.PlayMusic(id, arg); }
    public void PauseSequences(bool paused) { if (First(2, paused ? 1 : 0)) inner.Sound.PauseSequences(paused); }
    public void PlayAuxiliarySequence(int id) { if (First(3, id)) inner.Sound.PlayAuxiliarySequence(id); }
    public void FadeOutMusic(int frames) { if (First(4, frames)) inner.Sound.FadeOutMusic(frames); }
    public void FadeOutAuxiliary(int frames) { if (First(5, frames)) inner.Sound.FadeOutAuxiliary(frames); }
    public void ReleaseSceneSoundData() { if (First(6)) inner.Sound.ReleaseSceneSoundData(); }
    public void StopAll() { if (First(7)) inner.Sound.StopAll(); }
    public void FrameTick() => inner.Sound.FrameTick();
    public void QueueStream(short[] samples, int rate) => inner.Sound.QueueStream(samples, rate);
    public void StopStream() => inner.Sound.StopStream();

    /// <summary>A koma switch loads the new character's files; a replay must not read them from disk again.</summary>
    private sealed class CachedAssets(IAssetSource files) : IAssetSource
    {
        private readonly Dictionary<string, byte[]> _read = [];
        public byte[] Read(string path) => _read.TryGetValue(path, out var d) ? d : _read[path] = files.Read(path);
    }
}
