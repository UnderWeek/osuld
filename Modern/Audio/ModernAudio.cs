using System;
using System.Collections.Generic;
using Osuld;
using osum.AssetManager;
using static osum.Audio.Bass;

namespace osum.Audio;

public static class ModernAudio
{
    private static bool initialized;

    internal static void Initialize()
    {
        if (initialized) return;
        // A no-sound device still provides the real playback clock on headless machines.
        if (BASS_Init(-1, 44100, 0, 0, 0) == 0)
        {
            Console.Error.WriteLine($"Audio output unavailable (BASS {BASS_ErrorGetCode()}). Running silently.");
            if (BASS_Init(0, 44100, 0, 0, 0) == 0)
                throw new InvalidOperationException($"BASS initialization failed ({BASS_ErrorGetCode()}).");
        }

        BASS_SetConfig(1, 10); // BASS_CONFIG_UPDATEPERIOD
        BASS_SetConfig(0, 100); // BASS_CONFIG_BUFFER
        initialized = true;
        if (Osuld.GameHost.Controls is { } settings) SetMasterVolume(settings.EffectiveVolume);
    }

    internal static void SetMasterVolume(int percent)
    {
        if (!initialized) return;
        // Per-process sample and stream gains, independent of OS device volume.
        int level = Math.Clamp(percent, 0, 100) * 100;
        BASS_SetConfig(4, level); // BASS_CONFIG_GVOL_SAMPLE
        BASS_SetConfig(5, level); // BASS_CONFIG_GVOL_STREAM
    }

    public static void Shutdown()
    {
        if (!initialized) return;
        BASS_Free(); // releases all streams, channels and cached samples
        initialized = false;
    }
}

internal sealed class ModernMusic : BackgroundAudioPlayer
{
    private int stream;
    private bool loop;

    public ModernMusic() => ModernAudio.Initialize();

    public override bool Load(string filename, bool looping)
    {
        // Options and the main menu share the same background track. Avoid
        // copying the entire embedded MP3 before discovering it is active.
        if (stream != 0 && filename == LastLoaded && loop == looping) return false;
        return base.Load(filename, looping);
    }

    public override bool Load(byte[] audio, bool looping, string identifier = null)
    {
        if (identifier != null && LastLoaded == identifier && loop == looping) return false;
        Unload();
        if (audio == null || audio.Length == 0) return false;
        // Let BASS detect the format. Lazer files and map identifiers often lack extensions.
        // MEMCOPY lets the caller release the managed buffer immediately after this call.
        stream = BASS_StreamCreateFile(FileMemoryCopy, audio, 0, audio.Length, Prescan | (looping ? Loop : 0));
        if (stream == 0)
        {
            Console.Error.WriteLine($"Cannot decode audio for {identifier} (BASS {BASS_ErrorGetCode()}).");
            return false;
        }
        loop = looping;
        LastLoaded = identifier;
        updateVolume();
        return true;
    }

    internal Prepared PrepareTrack(byte[] bytes, string id, PlayMods mods = PlayMods.None)
    {
        if (bytes == null || bytes.Length == 0) return null;
        // Mobile bundles core BASS only. Use its frequency control for
        // speed mods there so the track still follows the beatmap clock.
        bool stretch = !GameHost.Mobile && mods.Has(PlayMods.DT | PlayMods.HT);
        int handle = BASS_StreamCreateFile(FileMemoryCopy, bytes, 0, bytes.Length, Prescan | (stretch ? Decode : 0));
        if (handle == 0) return null;
        try
        {
            if (stretch)
            {
                // BASS_FX reports playback positions in source seconds even
                // when the tempo is changed. The tempo stream owns the source.
                int output = BASS_FX_TempoCreate(handle, FxFreeSource);
                if (output == 0) return null;
                handle = output;
                if (BASS_ChannelSetAttribute(handle, Tempo, (float)((mods.Rate() - 1) * 100)) == 0) return null;
            }
            else if (mods.Has(PlayMods.NC | PlayMods.DT | PlayMods.HT))
            {
                if (BASS_ChannelGetAttribute(handle, Frequency, out float hz) == 0 ||
                    BASS_ChannelSetAttribute(handle, Frequency, hz * (float)mods.Rate()) == 0) return null;
            }
            var prepared = new Prepared(this, handle, id);
            handle = 0;
            return prepared;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return null;
        }
        finally
        {
            if (handle != 0) BASS_StreamFree(handle);
        }
    }

    internal sealed class Prepared(ModernMusic owner, int handle, string id) : IDisposable
    {
        public void Activate()
        {
            owner.Unload();
            owner.stream = handle;
            handle = 0;
            owner.loop = false;
            owner.LastLoaded = id;
            owner.updateVolume();
        }
        public void Dispose()
        {
            if (handle != 0) BASS_StreamFree(handle);
            handle = 0;
        }
    }

    public override bool Unload()
    {
        LastLoaded = null;
        int previous = stream;
        stream = 0;
        return previous == 0 || BASS_StreamFree(previous) != 0;
    }

    public override bool Prepare() => stream != 0 && BASS_ChannelUpdate(stream, 0) != 0;
    public override bool Play() => stream != 0 && BASS_ChannelPlay(stream, 0) != 0;
    public override bool Pause() => stream != 0 && BASS_ChannelPause(stream) != 0;

    public override bool Stop(bool reset = true)
    {
        if (stream == 0 || BASS_ChannelStop(stream) == 0) return false;
        return !reset || SeekTo(0);
    }

    public override bool SeekTo(int milliseconds)
    {
        if (stream == 0) return false;
        milliseconds = Math.Max(0, milliseconds);
        long position = BASS_ChannelSeconds2Bytes(stream, milliseconds / 1000d);
        return position >= 0 && BASS_ChannelSetPosition(stream, position, 0) != 0 && base.SeekTo(milliseconds);
    }

    public override double CurrentTime
    {
        get
        {
            if (stream == 0) return 0;
            long position = BASS_ChannelGetPosition(stream, 0);
            return position < 0 ? 0 : BASS_ChannelBytes2Seconds(stream, position);
        }
    }

    public override float CurrentPower
    {
        get
        {
            if (!IsElapsing) return 0;
            uint level = BASS_ChannelGetLevel(stream);
            return level == uint.MaxValue ? 0 : ((level & 0xffff) + (level >> 16)) / 32768f;
        }
    }

    public override bool IsElapsing => stream != 0 && BASS_ChannelIsActive(stream) == ActivePlaying;

    protected override void updateVolume()
    {
        if (stream != 0)
            BASS_ChannelSetAttribute(stream, Volume, Math.Clamp(MaxVolume * DimmableVolume, 0, 1));
    }

    public override void Update() { }
}

internal sealed class ModernEffects : SoundEffectPlayer
{
    // Only the finite set of skin samples is cached. Each playback gets a separate
    // channel so overlapping hits never share volume, looping or pitch state.
    private readonly Dictionary<string, int> samples = new(StringComparer.Ordinal);

    public ModernEffects()
    {
        ModernAudio.Initialize();
        sourceInfo = new Source[MAX_SOURCES];
        for (int i = 0; i < sourceInfo.Length; i++)
            sourceInfo[i] = new Voice();
    }

    public override int Load(string filename)
    {
        if (samples.TryGetValue(filename, out int sample)) return sample;
        var assets = NativeAssetManager.Instance;
        if (!assets.FileExists(filename)) return -1;
        byte[] bytes = assets.GetFileBytes(filename);
        sample = BASS_SampleLoad(FileMemory, bytes, 0, bytes.Length, MAX_SOURCES, 0);
        if (sample == 0) return -1;
        return samples[filename] = sample;
    }

    private sealed class Voice : Source
    {
        private float originalFrequency;

        public Voice() : base(0) { }

        public override bool Playing => sourceId != 0 && BASS_ChannelIsActive(sourceId) == ActivePlaying;

        internal override void Play()
        {
            Stop();
            if (bufferId == 0 || bufferId == -1) return;
            sourceId = BASS_SampleGetChannel(bufferId, SampleChannelNew | (Looping ? Loop : 0));
            if (sourceId == 0) return;
            BASS_ChannelGetAttribute(sourceId, Frequency, out originalFrequency);
            BASS_ChannelSetAttribute(sourceId, Frequency, originalFrequency * Pitch);
            BASS_ChannelSetAttribute(sourceId, Bass.Volume, Volume);
            BASS_ChannelPlay(sourceId, 1);
        }

        internal override void Stop()
        {
            if (sourceId != 0) BASS_ChannelStop(sourceId);
            sourceId = 0;
        }

        internal override void DeleteBuffer()
        {
            Stop();
            Reserved = false;
            base.DeleteBuffer();
        }

        public override float Volume
        {
            get => base.Volume;
            set
            {
                base.Volume = Math.Clamp(value, 0, 1);
                if (sourceId != 0) BASS_ChannelSetAttribute(sourceId, Bass.Volume, base.Volume);
            }
        }

        public override float Pitch
        {
            get => base.Pitch;
            set
            {
                base.Pitch = value;
                if (sourceId != 0) BASS_ChannelSetAttribute(sourceId, Frequency, originalFrequency * base.Pitch);
            }
        }

        public override bool Looping
        {
            get => base.Looping;
            set
            {
                base.Looping = value;
                if (sourceId != 0) BASS_ChannelFlags(sourceId, value ? Loop : 0, Loop);
            }
        }
    }
}
