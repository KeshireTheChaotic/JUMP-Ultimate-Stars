using Jus.Video.Vx;

namespace Jus.Game.Engine;

/// <summary>Optional host hook for the movie stream's volume (FUN_020567E8(1, volume, 0) on the stream
/// channel). A host's <see cref="ISound"/> may implement it; otherwise the fade-out volume is not applied.</summary>
public interface IMovieStreamVolume
{
    void SetStreamVolume(int volume);
}

/// <summary>
/// Movie.cpp (Movie_Create 0x02151C20, decode task 0x021524C4) playing an Actimagine VX movie (the decoder
/// itself is the native <see cref="VxDecoder"/>). <see cref="FrameDecoded"/> is the original's per-frame
/// callback (+0xD4), <see cref="Ended"/> its end callback (+0xD8).
///
/// Movie_Create: a4 (+0xA4) = (rate &lt;&lt; 16) / (fps16.16 &lt;&lt; 7) + 1 audio frames (128 samples) per video
/// frame, an audio ring (+0xAC) of +0xA8 = a4·12 + 1 frames.
/// The task 0x021524C4 runs as its own thread and only waits on the audio ring. One iteration per video
/// frame k (r7):
/// 1. no next packet, or stopped (+0xE4 bit 1) → end callback (unless stopped), finish;
/// 2. read the packet; for each of its audio frames: once audio has started (+0xE4 bit 2), wait while the
///    ring is full (+0xB0 written − +0xB8 played == +0xA8), then decode it into the ring, +0xB0++;
/// 3. not started yet: from k = 4 on start the stream (FUN_02152894: played = 0, channel started with the
///    alarm FUN_02152878 that counts one played frame per 128 samples); before that call the frame callback;
/// 4. k &lt; 4: next iteration (no picture);
/// 5. k ≥ 4: if written − played &gt; a4·3 (or audio not started) decode and show the picture (FUN_02152AB8),
///    else decode without showing (FUN_02152A88); then the frame callback;
/// 6. with +0xE4 bits 3 and 2 (the Opening's skip 0x0214DD90 sets bit 3 and +0xE5 = 0): stream volume =
///    trunc(table[+0xE5] / 128.0f · music volume) (ov00 table 0x02160FD0, FUN_020733A8), +0xE5++ up to 7.
/// In the port the thread runs at the start of each display frame until it would wait on the ring; the
/// played count is the stream position in real time, frames = elapsed · rate / 128 since the start.
/// Each packet's audio is decoded with <see cref="VxAudioDecoder"/> and handed to
/// <see cref="ISound.QueueStream"/> (ov00 FUN_02152D1C).
/// </summary>
public sealed class MoviePlayer
{
    /// <summary>Display refresh the game runs at.</summary>
    public const double RefreshHz = 59.8261;

    private readonly VxFile _file;
    private readonly VxDecoder _decoder;
    private readonly VxAudioDecoder _audio;
    private readonly ISound? _sound;
    private readonly uint[] _frame, _work;
    private readonly short[] _pcm = new short[VxAudioDecoder.FrameSamples];
    private readonly int _a4, _ring;
    private long _vblanks, _startVblank;
    private bool _paused, _started;
    private long _written, _played;
    // the iteration in progress (the thread can wait in the middle of a packet's audio)
    private bool _haveFrame;
    private byte[]? _packet;
    private int _audioPos, _audioDone, _audioCount;
    private short[]? _block;
    private byte[]? _fadeTable;
    private int _fadeStep, _fadeVolume;
    private bool _fading;

    public MoviePlayer(byte[] vx, ISound? sound = null)
    {
        _file = new VxFile(vx);
        _decoder = _file.CreateDecoder();
        _audio = _file.CreateAudioDecoder();
        _sound = sound;
        _frame = new uint[_file.Width * _file.Height];
        _work = new uint[_file.Width * _file.Height];
        long fps16 = (long)Math.Round(_file.FrameRate * 65536.0);
        _a4 = (int)(((long)_file.SampleRate << 16) / (fps16 << 7)) + 1;   // Movie_Create (FUN_0200d338)
        _ring = _a4 * 12 + 1;
    }

    /// <summary>Audio decoded so far, in samples (for tests).</summary>
    public long AudioSamples { get; private set; }

    public int FrameCount => _file.FrameCount;
    /// <summary>Frames processed so far (k).</summary>
    public int Position { get; private set; }
    /// <summary>Frames whose picture was shown.</summary>
    public int Shown { get; private set; }
    public bool IsFinished => Position >= _file.FrameCount;
    public bool Stopped { get; private set; }
    public ReadOnlySpan<uint> Frame => _frame;

    public event Action? FrameDecoded;
    public event Action? Ended;

    /// <summary>FUN_0214da24: stop playback (+0xE4 bit 1: no end callback afterwards); queued audio is dropped.</summary>
    public void Stop()
    {
        Stopped = true;
        _sound?.StopStream();
    }
    public void Pause(bool paused) => _paused = paused;

    /// <summary>0x0214DD90's part on the movie: +0xE4 |= 8, +0xE5 = 0 (stream volume fade, step 6). The table is
    /// ov00 0x02160FD0 (exported JUS tables); <paramref name="musicVolume"/> is FUN_020733A8's driver volume.</summary>
    public void StartVolumeFade(byte[]? table, int musicVolume)
    {
        _fadeTable = table;
        _fadeVolume = musicVolume;
        _fadeStep = 0;
        _fading = true;
    }

    /// <summary>One display frame: the decode thread runs until it waits on the ring or the movie ends.</summary>
    public void Tick()
    {
        if (Stopped || _paused) return;
        _vblanks++;
        if (_started)
            _played = (long)Math.Floor((_vblanks - _startVblank) / RefreshHz * _file.SampleRate / VxAudioDecoder.FrameSamples);
        while (!Stopped)
        {
            if (!_haveFrame)
            {
                if (IsFinished)                                                  // step 1
                {
                    Stopped = true;
                    Ended?.Invoke();
                    return;
                }
                _packet = _file.Packet(Position).ToArray();
                _audioPos = _decoder.Decode(_packet, _work);                     // the native decoder needs every frame
                _audioCount = _file.AudioFrames(Position);
                _audioDone = 0;
                _block = new short[_audioCount * VxAudioDecoder.FrameSamples];
                _haveFrame = true;
            }
            for (; _audioDone < _audioCount; _audioDone++)                       // step 2
            {
                if (_started && _written - _played >= _ring) return;            // the thread waits here
                if (_audioPos < _packet!.Length) _audioPos += _audio.DecodeFrame(_packet.AsSpan(_audioPos), _pcm);
                _pcm.CopyTo(_block!, _audioDone * VxAudioDecoder.FrameSamples);
                _written++;
            }
            AudioSamples += _block!.Length;
            _sound?.QueueStream(_block, _file.SampleRate);
            _haveFrame = false;
            int k = Position;
            if (!_started)                                                       // step 3
            {
                if (k >= 4)
                {
                    _started = true;                                             // FUN_02152894
                    _played = 0;
                    _startVblank = _vblanks;
                }
                else FrameDecoded?.Invoke();
            }
            if (k >= 4)                                                          // step 5
            {
                if (_written - _played > _a4 * 3 || !_started)
                {
                    _work.AsSpan().CopyTo(_frame);                               // FUN_02152AB8
                    Shown++;
                }
                Position++;
                FrameDecoded?.Invoke();
            }
            else Position++;                                                     // step 4
            if (_fading && _started)                                             // step 6
            {
                int t = _fadeTable is { Length: > 0 } ? _fadeTable[Math.Min(_fadeStep, _fadeTable.Length - 1)] : 0;
                if (_fadeTable is not null) (_sound as IMovieStreamVolume)?.SetStreamVolume((int)(t / 128.0f * (float)_fadeVolume));
                if (_fadeStep < 7) _fadeStep++;
            }
        }
    }

    public void Draw(IScreen screen) =>
        Gfx.Blit(screen, new Texels(_frame, 32, false, 0, IScreen.Width, false), new([]), 0, 0, IScreen.Width, IScreen.Height);
}
