using Jus.Nds;
using Jus.Sound;

namespace Jus.Game.Tests;

public sealed class SoundTests
{
    private static readonly Lazy<(SdatArchive Sdat, SoundTables Tables)> Rom = new(() =>
        (new SdatArchive(RomAssetsForTests.Instance.Read("sound/JS2_sound.sdat")), new SoundTables()));

    /// <summary>The computed tables equal the game's own sound-driver tables, entry for entry.</summary>
    [Fact]
    public void ComputedTablesEqualTheDriverTablesInTheRom()
    {
        var rom = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds"));
        byte[] a9 = rom.Arm9Binary, a7 = rom.Arm7Binary;
        int A9(int a) => a - 0x02000000;
        int A7(int a) => a - 0x037F8000 + 0x1B0;               // ARM7 WRAM block = arm7.bin + 0x1B0
        var t = new SoundTables();
        for (int i = 0; i < 128; i++)
        {
            Assert.Equal(BitConverter.ToInt16(a7, A7(0x03807CD4) + 2 * i), t.DecibelSquare[i]);
            Assert.Equal(BitConverter.ToInt16(a9, A9(0x02091DB0) + 2 * i), t.Decibel[i]);
        }
        Assert.Equal(a9.AsSpan(A9(0x02091EB0), 724).ToArray(), t.Volume);
        Assert.Equal(a7.AsSpan(A7(0x03807CB0), 33).ToArray(), t.Sine);
        Assert.Equal(a7.AsSpan(A7(0x03807DE8), 19).ToArray(), t.Attack);
    }

    private static short[] Render(SoundEngine e, double seconds)
    {
        var buf = new short[(int)(SoundEngine.OutputRate * seconds) * 2];
        e.Render(buf);
        return buf;
    }

    private static void MaybeWriteWav(string name, short[] stereo)
    {
        var dir = Environment.GetEnvironmentVariable("JUS_WAV_OUT");
        if (dir is null) return;
        using var w = new BinaryWriter(File.Create(Path.Combine(dir, name)));
        int bytes = stereo.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2);
        w.Write(SoundEngine.OutputRate); w.Write(SoundEngine.OutputRate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (var s in stereo) w.Write(s);
    }

    [Fact]
    public void ArchiveNamesMatchTheGamesSoundCalls()
    {
        var sdat = Rom.Value.Sdat;
        Assert.Equal("SEQ_BGMM_TITLE", sdat.Name(0, 0));         // Title: FUN_0207361c(0)
        Assert.Equal("SEQ_BGMM_MAINMENU", sdat.Name(0, 2));      // TopMenu: FUN_0207361c(2)
        Assert.Equal("SEQ_STATIC", sdat.Name(1, 0x78));          // FUN_0207342c(0x78, n)
        Assert.Equal("SE_KETTEI", sdat.SeqArcEntryName(0x78, 0));
        Assert.Equal("SE_BOBOOO", sdat.SeqArcEntryName(0x78, 2)); // TopMenu's locked-item buzz
    }

    [Fact]
    public void DriverTablesComeFromTheRom()
    {
        var t = Rom.Value.Tables;
        Assert.Equal(-722, t.DecibelSquare[1]);
        Assert.Equal(-421, t.Decibel[1]);
        Assert.Equal((127, 0), t.ChannelVolume(0));
        Assert.Equal(3, t.ChannelVolume(-500).Shift);
        Assert.Equal(new byte[] { 0, 1, 5, 0x0E }, t.Attack[..4]);
        Assert.Equal(127, t.SinIndex(32));
        Assert.Equal(59, SoundTables.Pitch[1]);
        Assert.Equal(0x1000 / 2, SoundTables.CalcTimer(0x1000, 768));   // one octave up halves the timer
        Assert.Equal(0x1000, SoundTables.CalcTimer(0x1000, 0));
    }

    [Fact]
    public void PlayersKeepToTheirChannelMasks()
    {
        var (sdat, tables) = Rom.Value;
        Assert.Equal(0xCFFF, sdat.Players[1].ChannelMask);     // BGM
        Assert.Equal(0x3000, sdat.Players[6].ChannelMask);     // system SE: channels 12–13
        var e = new SoundEngine(sdat, tables);
        e.StartSequence(0);
        int music = 0;
        var buf = new short[2048];
        for (int i = 0; i < 80; i++) { e.Render(buf); music |= e.ActiveChannels; }
        Assert.NotEqual(0, music);
        Assert.Equal(0, music & 0x3000);
        e.Stop();
        e.StartSequenceArchive(0x78, 0);
        int effect = 0;
        for (int i = 0; i < 20; i++) { e.Render(buf); effect |= e.ActiveChannels; }
        Assert.NotEqual(0, effect);
        Assert.Equal(0, effect & ~0x3000);
    }

    [Fact]
    public void StartingMusicMarksItHeardInTheSave()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        game.Start();
        var bgm = new Jus.Game.Engine.BgmData(RomAssetsForTests.Instance.Read("bin/bgm.bin"));
        Assert.Equal(52, bgm.Ids.Count);
        Assert.Equal(0, bgm.IndexOf(0));                       // the title theme is entry 0
        Assert.Equal(bgm.IndexOf(0x12 + 0x2A), bgm.IndexOf(0x12));   // ids 0x12–0x2E are looked up as id + 0x2A
        int menu = bgm.IndexOf(2);
        Assert.False(game.Globals.Save.BgmHeard(menu));
        game.PlayMusic(2, 0);
        Assert.True(game.Globals.Save.BgmHeard(menu));
        Assert.True(game.Globals.Save.AutoSaveRequested);      // 0x020B02AC
    }

    [Fact]
    public void MovieAudioIsQueuedAndMixed()
    {
        // the Opening hands each block's decoded audio to the sound output
        var p = new FakePlatform();
        var movie = new Jus.Game.Engine.MoviePlayer(RomAssetsForTests.Instance.Read("opening/opening.vx"), p.Sound);
        for (int i = 0; i < 120; i++) movie.Tick();               // two seconds of display frames
        Assert.True(movie.Position > 55);
        Assert.Equal(movie.AudioSamples, p.SoundLog.StreamSamples);
        Assert.InRange(movie.AudioSamples, 32000 * 22 / 10, 32000 * 26 / 10);   // 2 s plus the ring's 12-frame lead (task 0x021524C4)
        // the native mixer plays a queued stream at 32 kHz → 32768 Hz
        var (sdat, tables) = Rom.Value;
        var e = new SoundEngine(sdat, tables);
        e.QueueStream(Enumerable.Range(0, 3200).Select(i => (short)(i % 64 < 32 ? 16000 : -16000)).ToArray(), 32000);
        var outBuf = Render(e, 0.05);
        Assert.Contains(outBuf, s => Math.Abs((int)s) > 1000);
        Assert.InRange(e.QueuedStreamSamples, 1500, 1700);         // 0.05 s at 32 kHz consumed of 3200
    }

    [Fact]
    public void ConfirmSoundEffectPlaysAndEnds()
    {
        var (sdat, tables) = Rom.Value;
        var e = new SoundEngine(sdat, tables);
        e.StartSequenceArchive(0x78, 0);
        var pcm = Render(e, 3);
        MaybeWriteWav("se_kettei.wav", pcm);
        Assert.Contains(pcm, s => Math.Abs((int)s) > 200);
        Assert.Equal(0, e.ActiveSequences);
    }

    [Fact]
    public void TitleMusicIsAudibleAndDoesNotClip()
    {
        var (sdat, tables) = Rom.Value;
        var e = new SoundEngine(sdat, tables);
        e.StartSequence(0);
        var pcm = Render(e, 5);
        MaybeWriteWav("bgm_title.wav", pcm);
        double rms = Math.Sqrt(pcm.Average(s => (double)s * s));
        int clipped = pcm.Count(s => s is short.MaxValue or short.MinValue);
        Assert.InRange(rms, 100, 20000);
        Assert.True(clipped < pcm.Length / 1000, $"{clipped} clipped samples");
        Assert.Equal(1, e.ActiveSequences);
    }

    private static double Rms(short[] pcm) => Math.Sqrt(pcm.Average(s => (double)s * s));

    [Fact]
    public void HandleVolumeAttenuatesAndZeroSilences()
    {
        // FUN_0207336C: handle +0x41 and the fader both take the volume, so the level drops by 2·Decibel[v]
        var (sdat, tables) = Rom.Value;
        var full = new SoundEngine(sdat, tables);
        full.StartSequence(0);
        double rmsFull = Rms(Render(full, 2));
        var half = new SoundEngine(sdat, tables);
        half.SetVolume(half.StartSequence(0), 0x40);
        double rmsHalf = Rms(Render(half, 2));
        Assert.InRange(rmsHalf, rmsFull * 0.1, rmsFull * 0.5);
        var mute = new SoundEngine(sdat, tables);
        mute.SetVolume(mute.StartSequence(0), 0);
        Assert.All(Render(mute, 1), s => Assert.Equal(0, s));
    }

    [Fact]
    public void FadeOutStopsTheHandleWhenTheFaderEnds()
    {
        // FUN_0205B49C: fader to 0, status 2; FUN_0205B5FC stops the player once the fader is done
        var (sdat, tables) = Rom.Value;
        var e = new SoundEngine(sdat, tables);
        var h = e.StartSequence(0);
        Render(e, 0.5);
        e.Stop(h, 96);                                             // ≈0.5 s of sound frames
        Render(e, 0.4);
        Assert.False(h!.Ended);
        Render(e, 0.3);
        Assert.True(h.Ended);
        e.SetVolume(h, 127);                                       // an ended handle is ignored
    }

    [Fact]
    public void MasterPanCentresEveryChannel()
    {
        // ARM7 FUN_037FEF6C: master pan ≥ 0 writes the same pan to all channels → left ≈ right (pan 0x40
        // weighs 63/127 left, 64/127 right in the mixer)
        var (sdat, tables) = Rom.Value;
        var e = new SoundEngine(sdat, tables) { MasterPan = 0x40 };
        e.StartSequence(0);
        var pcm = Render(e, 2);
        Assert.Contains(pcm, s => Math.Abs((int)s) > 200);
        for (int i = 0; i + 1 < pcm.Length; i += 2)
            Assert.InRange(Math.Abs(pcm[i] - pcm[i + 1]), 0, Math.Abs((int)pcm[i + 1]) / 32 + 16);
    }
}
