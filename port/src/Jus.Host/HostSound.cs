using System.Runtime.InteropServices;
using Jus.Game;
using Jus.Sound;

namespace Jus.Host;

/// <summary>
/// Game sound through the native SDAT player (<see cref="SoundEngine"/>), played on the default Windows
/// output device with winmm waveOut (4 × 1024-frame buffers, ≈125 ms latency).
/// PlayEffect(id, arg) = NNS_SndArcPlayerStartSeqArc(id, arg) (FUN_0207342c → FUN_0205daac);
/// PlayMusic(id) = NNS_SndArcPlayerStartSeq(id) (FUN_0207361c → FUN_0205db34).
/// The driver wrappers keep three handles (0x0214BCB4 music, 0x0214BCB8 auxiliary, 0x0214BCBC the last
/// effect) and two volumes (0x0214BD4C music, 0x0214BD4D effects; 0x7F at FUN_02073134), applied to each
/// new sequence and by the Option setters.
/// </summary>
internal sealed partial class HostSound : ISound, IDisposable, Jus.Game.Engine.IMovieStreamVolume,
    Jus.Game.Scenes.Ov00.IOptionSoundSettings
{
    private const int Buffers = 4, FramesPerBuffer = 1024;
    private readonly SoundEngine _engine;
    private readonly SdatArchive _sdat;
    private readonly Action<string> _log;
    private readonly Thread? _thread;
    private volatile bool _stop;
    private int _musicId = -1;                       // DAT_0214BC20
    private int _bgmId = -1;                         // DAT_0214BC1C (the BGM whose data is loaded)
    private int _musicVolume = 0x7F, _effectVolume = 0x7F;   // DAT_0214BD4C / DAT_0214BD4D
    private SoundHandle? _music, _aux, _effect;         // 0x0214BCB4 / 0x0214BCB8 / 0x0214BCBC

    private HostSound(SdatArchive sdat, SoundTables tables, bool output, Action<string> log)
    {
        _sdat = sdat;
        _engine = new SoundEngine(sdat, tables);
        _log = log;
        if (output)
        {
            _thread = new Thread(Pump) { IsBackground = true, Name = "JUS audio", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }
    }

    /// <summary>The sound player, or null when the sound archive is not available from <paramref name="assets"/>.</summary>
    public static HostSound? TryCreate(IAssetSource assets, bool output, Action<string> log)
    {
        try
        {
            var sdat = new SdatArchive(assets.Read("sound/JS2_sound.sdat"));
            return new HostSound(sdat, new SoundTables(), output, log);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException)
        {
            log($"sound: disabled ({ex.Message})");
            return null;
        }
    }

    /// <summary>Display frames (the ARM9 runs the NNS fader once per frame) to sound frames (≈3.2 each).</summary>
    private static int SoundFrames(int frames) => frames * 192 / 60;

    // FUN_0207342c / FUN_0207330c: effects started recently (list 0x0214BD40, free pool 0x0214BD44 of 8
    // entries at 0x0214BCC0, 0x10 bytes each: +8 key = arg << 16 | id & 0xFFFF, +0xC age)
    private readonly List<(uint Key, int Age)> _recent = [];
    private const int RecentPool = 8;

    /// <summary>FUN_0207342c: an effect whose key is in the recent list does not start again. Otherwise it
    /// is recorded (when a pool entry is free) and started on handle 0x0214BCBC with the effect volume.</summary>
    public void PlayEffect(int id, int arg)
    {
        uint key = (uint)arg << 16 | (uint)id & 0xFFFF;
        foreach (var r in _recent) if (r.Key == key) return;
        if (_recent.Count < RecentPool) _recent.Add((key, 0));
        _effect = _engine.StartSequenceArchive(id, arg);
        _engine.SetVolume(_effect, _effectVolume);
    }

    public void PauseSequences(bool paused) => _engine.PauseSequences(paused);

    /// <summary>FUN_0207330c: every entry's age goes up by one; an entry whose age was already above 2 is
    /// returned to the pool (so an effect is blocked for four ticks).</summary>
    public void FrameTick()
    {
        for (int i = 0; i < _recent.Count; i++)
        {
            var (key, age) = _recent[i];
            if (age > 2) { _recent.RemoveAt(i--); continue; }
            _recent[i] = (key, age + 1);
        }
    }

    /// <summary>FUN_0207361c(id, frames): nothing if <paramref name="id"/> is already the current music
    /// (DAT_0214BC20); else start it on 0x0214BCB4 and move its fader from 0 to the music volume over
    /// <paramref name="arg"/> frames (a new handle's fader reads 0 until its first update, FUN_0205B3C4).</summary>
    public void PlayMusic(int id, int arg)
    {
        if (_bgmId != id)                                // FUN_020734e0: a new BGM (DAT_0214BC1C)
        {
            _bgmId = id;
            _musicId = -1;
            _engine.Stop(_music, 0);                     // FUN_0205b910(&bcb4, 0) + FUN_0205b9e0(&bcb4, 0): stop at once
        }
        if (_musicId == id) return;
        _musicId = id;
        _music = _engine.StartSequence(id);
        _engine.SetVolume(_music, _musicVolume, SoundFrames(arg));
    }

    /// <summary>FUN_020736E4(id, frames): the same on handle 0x0214BCB8, without touching DAT_0214BC20.</summary>
    public void PlayAuxiliarySequence(int id)
    {
        _aux = _engine.StartSequence(id);
        _engine.SetVolume(_aux, _musicVolume);
    }

    /// <summary>FUN_0207367c(frames): fade handle 0x0214BCB4 out (FUN_0205B49C; 0 = stop now) and forget the
    /// current music id.</summary>
    public void FadeOutMusic(int frames)
    {
        _engine.Stop(_music, SoundFrames(frames));
        _musicId = -1;
    }

    /// <summary>FUN_02073410 (soft reset; the reboot's FUN_02073134 then clears DAT_0214BC20).</summary>
    public void StopAll()
    {
        _musicId = -1;
        _bgmId = -1;
        _recent.Clear();                             // FUN_02073134 rebuilds the pool on reboot
        _engine.Stop();
        _engine.StopStream();
    }

    /// <summary>FUN_0207372c(frames): FUN_0205b9e0 on the auxiliary handle 0x0214BCB8.</summary>
    public void FadeOutAuxiliary(int frames) => _engine.Stop(_aux, SoundFrames(frames));

    /// <summary>FUN_0207336c: DAT_0214BD4C = volume, applied to the music handle at once.</summary>
    public void SetMusicVolume(int volume)
    {
        _musicVolume = Math.Clamp(volume, 0, 127);
        _engine.SetVolume(_music, _musicVolume);
    }

    /// <summary>FUN_020733b8: DAT_0214BD4D = volume, applied to the last effect's handle at once.</summary>
    public void SetEffectVolume(int volume)
    {
        _effectVolume = Math.Clamp(volume, 0, 127);
        _engine.SetVolume(_effect, _effectVolume);
    }

    /// <summary>FUN_0205af08: mono = SND master pan 0x40 (FUN_020566ac), stereo = reset (FUN_02056680).</summary>
    public void SetMono(bool mono) => _engine.MasterPan = mono ? 0x40 : -1;

    public void QueueStream(short[] samples, int rate) => _engine.QueueStream(samples, rate);
    public void SetStreamVolume(int volume) => _engine.StreamVolume = Math.Clamp(volume, 0, 127);
    public void StopStream() => _engine.StopStream();

    private void Pump()
    {
        var fmt = new WaveFormat { FormatTag = 1, Channels = 2, SamplesPerSec = SoundEngine.OutputRate,
            AvgBytesPerSec = SoundEngine.OutputRate * 4, BlockAlign = 4, BitsPerSample = 16 };
        if (waveOutOpen(out nint dev, -1, ref fmt, 0, 0, 0) != 0) { _log("sound: no output device"); return; }
        int bytes = FramesPerBuffer * 4;
        var hdr = new nint[Buffers];
        var pcm = new short[FramesPerBuffer * 2];
        int size = Marshal.SizeOf<WaveHdr>();
        try
        {
            for (int i = 0; i < Buffers; i++)
            {
                hdr[i] = Marshal.AllocHGlobal(size);
                var h = new WaveHdr { Data = Marshal.AllocHGlobal(bytes), BufferLength = (uint)bytes };
                Marshal.StructureToPtr(h, hdr[i], false);
                waveOutPrepareHeader(dev, hdr[i], size);
                Fill(hdr[i], pcm, bytes);
                waveOutWrite(dev, hdr[i], size);
            }
            while (!_stop)
            {
                bool wrote = false;
                for (int i = 0; i < Buffers; i++)
                {
                    var h = Marshal.PtrToStructure<WaveHdr>(hdr[i]);
                    if ((h.Flags & 1) == 0) continue;          // WHDR_DONE
                    Fill(hdr[i], pcm, bytes);
                    waveOutWrite(dev, hdr[i], size);
                    wrote = true;
                }
                if (!wrote) Thread.Sleep(4);
            }
        }
        finally
        {
            waveOutReset(dev);
            foreach (var p in hdr.Where(p => p != 0))
            {
                waveOutUnprepareHeader(dev, p, size);
                Marshal.FreeHGlobal(Marshal.PtrToStructure<WaveHdr>(p).Data);
                Marshal.FreeHGlobal(p);
            }
            waveOutClose(dev);
        }
    }

    private void Fill(nint hdr, short[] pcm, int bytes)
    {
        _engine.Render(pcm);
        var h = Marshal.PtrToStructure<WaveHdr>(hdr);
        Marshal.Copy(pcm, 0, h.Data, pcm.Length);
        h.Flags &= ~1u;
        Marshal.StructureToPtr(h, hdr, false);
    }

    public void Dispose()
    {
        _stop = true;
        _thread?.Join(500);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort FormatTag, Channels;
        public int SamplesPerSec, AvgBytesPerSec;
        public ushort BlockAlign, BitsPerSample, Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public nint Data;
        public uint BufferLength, BytesRecorded;
        public nint User;
        public uint Flags, Loops;
        public nint Next, Reserved;
    }

    [LibraryImport("winmm.dll")] private static partial int waveOutOpen(out nint device, int deviceId, ref WaveFormat format, nint callback, nint instance, int flags);
    [LibraryImport("winmm.dll")] private static partial int waveOutPrepareHeader(nint device, nint header, int size);
    [LibraryImport("winmm.dll")] private static partial int waveOutUnprepareHeader(nint device, nint header, int size);
    [LibraryImport("winmm.dll")] private static partial int waveOutWrite(nint device, nint header, int size);
    [LibraryImport("winmm.dll")] private static partial int waveOutReset(nint device);
    [LibraryImport("winmm.dll")] private static partial int waveOutClose(nint device);
}
