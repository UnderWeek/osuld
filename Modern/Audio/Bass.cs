using System;
using System.Runtime.InteropServices;

namespace osum.Audio;

// Only the BASS 2.4 API used by this game. All arguments are blittable, including
// the native 32-bit BOOL and DWORD, so the generated bindings also work under AOT.
internal static partial class Bass
{
    private const string Library = "bass";
    internal const int FileMemory = 1, FileMemoryCopy = 3;
    internal const int Loop = 4, Prescan = 0x20000, SampleChannelNew = 1;
    internal const int Frequency = 1, Volume = 2;
    internal const int Decode = 0x200000, FxFreeSource = 0x10000, Tempo = 0x10000;
    internal const int ActivePlaying = 1;

    static Bass()
    {
        if (OperatingSystem.IsIOS())
            NativeLibrary.SetDllImportResolver(typeof(Bass).Assembly, (name, _, _) =>
                name == Library ? NativeLibrary.Load("@rpath/bass.framework/bass") : IntPtr.Zero);
    }

    [LibraryImport(Library)] internal static partial int BASS_Init(int device, int rate, int flags, nint window, nint clsid);
    [LibraryImport(Library)] internal static partial int BASS_Free();
    [LibraryImport(Library)] internal static partial int BASS_ErrorGetCode();
    [LibraryImport(Library)] internal static partial int BASS_SetConfig(int option, int value);
    [LibraryImport(Library)] internal static partial int BASS_StreamCreateFile(int type, ReadOnlySpan<byte> data, long offset, long length, int flags);
    [LibraryImport(Library)] internal static partial int BASS_StreamFree(int stream);
    [LibraryImport("bass_fx")] internal static partial int BASS_FX_TempoCreate(int source, int flags);
    [LibraryImport(Library)] internal static partial int BASS_SampleLoad(int type, ReadOnlySpan<byte> data, long offset, int length, int max, int flags);
    [LibraryImport(Library)] internal static partial int BASS_SampleGetChannel(int sample, int flags);
    [LibraryImport(Library)] internal static partial int BASS_SampleFree(int sample);
    [LibraryImport(Library)] internal static partial int BASS_ChannelIsActive(int channel);
    [LibraryImport(Library)] internal static partial int BASS_ChannelPlay(int channel, int restart);
    [LibraryImport(Library)] internal static partial int BASS_ChannelPause(int channel);
    [LibraryImport(Library)] internal static partial int BASS_ChannelStop(int channel);
    [LibraryImport(Library)] internal static partial int BASS_ChannelUpdate(int channel, int length);
    [LibraryImport(Library)] internal static partial int BASS_ChannelFlags(int channel, int flags, int mask);
    [LibraryImport(Library)] internal static partial int BASS_ChannelGetAttribute(int channel, int attribute, out float value);
    [LibraryImport(Library)] internal static partial int BASS_ChannelSetAttribute(int channel, int attribute, float value);
    [LibraryImport(Library)] internal static partial uint BASS_ChannelGetLevel(int channel);
    [LibraryImport(Library)] internal static partial long BASS_ChannelGetPosition(int channel, int mode);
    [LibraryImport(Library)] internal static partial int BASS_ChannelSetPosition(int channel, long position, int mode);
    [LibraryImport(Library)] internal static partial double BASS_ChannelBytes2Seconds(int channel, long position);
    [LibraryImport(Library)] internal static partial long BASS_ChannelSeconds2Bytes(int channel, double seconds);
}
