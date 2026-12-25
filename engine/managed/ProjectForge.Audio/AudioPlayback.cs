using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ProjectForge.Audio;

/// <summary>Existing PCM data; never generates or downloads sound.</summary>
public sealed record PcmClip(short[] Samples, int Channels, int SampleRate);

/// <summary>Bounded native context. Operations are serialized by its owner.</summary>
public sealed partial class AudioPlayback : IDisposable
{
    private const string Library = "forge_audio";
    private readonly AudioHandle _handle;
    private static readonly Lazy<bool> Available = new(LoadBackend);
    private sealed class AudioHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        internal AudioHandle(nint value) : base(true) => SetHandle(value);
        protected override bool ReleaseHandle() { Destroy(handle); return true; }
    }
    private AudioPlayback(AudioHandle handle, bool silent) { _handle = handle; IsSilent = silent; }
    public bool IsSilent { get; }

    /// <summary>Initializes a device only on request; missing native support is a recoverable status.</summary>
    public static bool TryOpen(bool silent, out AudioPlayback? result)
    {
        result = null;
        if (!Available.Value) return false;
        nint pointer = 0;
        AudioHandle? owned = null;
        try
        {
            if (Version() != 1 || Create(silent ? 1U : 0U, out pointer) != 0 || pointer == 0) return false;
            owned = new AudioHandle(pointer);
            pointer = 0;
            if (Mode(owned, out uint mode) != 0) return false;
            result = new(owned, mode != 0);
            owned = null;
            return true;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { return false; }
        finally { owned?.Dispose(); if (pointer != 0) Destroy(pointer); }
    }

    /// <summary>Loads only an explicit application-local optional native library, never the project directory.</summary>
    private static bool LoadBackend()
    {
        var name = OperatingSystem.IsWindows() ? "forge_audio.dll" : OperatingSystem.IsLinux() ? "libforge_audio.so" : null;
        if (name is null) return false;
        string path = Path.Combine(AppContext.BaseDirectory, name);
        try
        {
            if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                !NativeLibrary.TryLoad(path, out nint library)) return false;
            // Keep the handle alive so safe-handle finalization never calls unloaded code.
            NativeLibrary.SetDllImportResolver(typeof(AudioPlayback).Assembly,
                (requested, _, _) => requested == Library ? library : 0);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DllNotFoundException or BadImageFormatException)
        { return false; }
    }
    /// <summary>Copies validated existing PCM samples into native ownership.</summary>
    public unsafe ulong Add(PcmClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(clip.Samples);
        fixed (short* samples = clip.Samples)
        {
            Check(AddPcm(_handle, (nint)samples, checked((uint)clip.Samples.Length),
                checked((uint)clip.Channels), checked((uint)clip.SampleRate), out ulong voice));
            return voice;
        }
    }
    public void Play(ulong voice) => Check(PlayNative(_handle, voice));
    public void Pause(ulong voice) => Check(PauseNative(_handle, voice));
    public void Stop(ulong voice) => Check(StopNative(_handle, voice));
    public void SetLoop(ulong voice, bool loop) => Check(LoopNative(_handle, voice, loop ? 1U : 0U));
    public void SetVolume(ulong voice, float volume) => Check(VolumeNative(_handle, voice, volume));
    public void Release(ulong voice) => Check(ReleaseNative(_handle, voice));
    /// <summary>Copies cursor and playback flags.</summary>
    public (ulong Frame, bool Playing, bool Ended) State(ulong voice)
    {
        Check(StateNative(_handle, voice, out ulong frame, out uint playing, out uint ended));
        return (frame, playing != 0, ended != 0);
    }
    /// <summary>Advances the explicit silent backend, discarding mixed output.</summary>
    public void AdvanceSilent(uint frames) => Check(AdvanceNative(_handle, frames));
    /// <summary>Releases device and voices via safe handle.</summary>
    public void Dispose() => _handle.Dispose();
    private static void Check(int status)
    {
        if (status != 0) throw new InvalidOperationException("Audio backend status: " + status);
    }
    [LibraryImport(Library, EntryPoint = "forge_audio_version")]
    private static partial uint Version();
    [LibraryImport(Library, EntryPoint = "forge_audio_create")]
    private static partial int Create(uint silent, out nint engine);
    [LibraryImport(Library, EntryPoint = "forge_audio_destroy")]
    private static partial void Destroy(nint engine);
    [LibraryImport(Library, EntryPoint = "forge_audio_mode")]
    private static partial int Mode(AudioHandle engine, out uint mode);
    [LibraryImport(Library, EntryPoint = "forge_audio_add_pcm16")]
    private static partial int AddPcm(AudioHandle engine, nint samples, uint count, uint channels, uint rate, out ulong voice);
    [LibraryImport(Library, EntryPoint = "forge_audio_play")]
    private static partial int PlayNative(AudioHandle engine, ulong voice);
    [LibraryImport(Library, EntryPoint = "forge_audio_pause")]
    private static partial int PauseNative(AudioHandle engine, ulong voice);
    [LibraryImport(Library, EntryPoint = "forge_audio_stop")]
    private static partial int StopNative(AudioHandle engine, ulong voice);
    [LibraryImport(Library, EntryPoint = "forge_audio_release")]
    private static partial int ReleaseNative(AudioHandle engine, ulong voice);
    [LibraryImport(Library, EntryPoint = "forge_audio_loop")]
    private static partial int LoopNative(AudioHandle engine, ulong voice, uint loop);
    [LibraryImport(Library, EntryPoint = "forge_audio_volume")]
    private static partial int VolumeNative(AudioHandle engine, ulong voice, float volume);
    [LibraryImport(Library, EntryPoint = "forge_audio_state")]
    private static partial int StateNative(AudioHandle engine, ulong voice, out ulong frame, out uint playing, out uint ended);
    [LibraryImport(Library, EntryPoint = "forge_audio_advance_silent")]
    private static partial int AdvanceNative(AudioHandle engine, uint frames);
}
