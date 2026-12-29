using ProjectForge.Audio;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One resolved material sound; authored paths and gain are validated before preloading.</summary>
internal readonly record struct SceneMaterialVoice(string AssetPath, int Volume);

/// <summary>Scene-owned, bounded preloaded voices. Graph dispatch never accesses the filesystem.</summary>
internal sealed class SceneAudioPlayback : IDisposable
{
    private AudioPlayback? _backend;
    private readonly Dictionary<string, ulong> _voices = new(StringComparer.Ordinal);
    private readonly Dictionary<ulong,(int Authored,float Effective)> _gains=new();
    private int _masterVolume=100;
    private readonly HashSet<ulong> _resume = new();
    private readonly Dictionary<Guid, SceneMaterialVoice> _materials = new();
    private bool _paused;

    private SceneAudioPlayback(AudioPlayback backend) => _backend = backend;

    /// <summary>Missing device or adapter is safe silence. Only explicit graph references are loaded.</summary>
    internal static SceneAudioPlayback? Open(string directory, CompiledGraph? graph, bool silent = false, IReadOnlyDictionary<Guid, SceneMaterialVoice>? materialVoices = null,int masterVolume=100)
    {
        if(masterVolume is <0 or >100)throw new ArgumentOutOfRangeException(nameof(masterVolume));
        if (graph is null) return null;
        SceneAudioPlayback? result = null;
        try
        {
            var targets = graph.MaterialAudioTargets.ToHashSet();
            // Derive the permitted mapping from compiled target identities, not arbitrary supplied handles.
            var selected = (materialVoices ?? new Dictionary<Guid, SceneMaterialVoice>())
                .Where(pair => targets.Contains(pair.Key)).ToArray();
            if (selected.Any(pair => pair.Value.Volume is < 0 or > 100))
                throw new InvalidDataException("Invalid material sound volume.");
            var materialPaths = selected.Select(pair => pair.Value.AssetPath).ToArray();
            var paths = ProjectAudioAssets.GraphClipPaths(graph, materialPaths);
            if (paths.Length == 0) return null;
            ProjectAudioAssets.ValidateGraphClips(directory, graph, materialPaths);
            if (!AudioPlayback.TryOpen(silent, out var backend) || backend is null)
                return null;
            result = new(backend){_masterVolume=masterVolume};
            if (backend.IsSilent && !silent)
            {
                result.Dispose();
                return null;
            }
            long total = 0;
            foreach (var pair in selected) result._materials.Add(pair.Key, pair.Value);
            foreach (var path in paths)
            {
                var clip = ProjectAudioAssets.ReadForPlayback(directory, path);
                if ((total += (long)clip.Samples.Length * sizeof(short)) > WaveClip.MaxFileBytes)
                    throw new InvalidDataException("Scene audio budget exceeded.");
                ulong voice=backend.Add(clip);result._voices.Add(path,voice);
                // Establish master gain before any Start/OnCreate graph event can play this voice.
                result.ApplyGain(backend,voice,100);
            }
            return result;
        }
        catch (Exception error) when (IsAudioError(error))
        {
            result?.Dispose();
            Console.Error.WriteLine("Scene audio unavailable: " + error.Message);
            return null;
        }
    }

    /// <summary>Starts a clip from its beginning, or stops and rewinds it; missing references are inert.</summary>
    internal void Apply(GraphGameCommand command)
    {
        if (command.Kind == GraphGameCommandKind.PlayMaterialAudio)
        {
            if (command.EntityId is not Guid id || !_materials.TryGetValue(id, out var material)) return;
            command = new(GraphGameCommandKind.PlayAudio, material.Volume, AudioAsset: material.AssetPath);
        }
        if (_backend is not { } backend || command.AudioAsset is not { } path ||
            !_voices.TryGetValue(path, out var voice)) return;
        try
        {
            switch (command.Kind)
            {
                case GraphGameCommandKind.PlayAudio:
                    backend.Stop(voice);
                    backend.SetLoop(voice, command.LoopAudio);
                    ApplyGain(backend,voice,command.Value);
                    if (_paused) _resume.Add(voice);
                    else backend.Play(voice);
                    break;
                case GraphGameCommandKind.SetAudioVolume:
                    ApplyGain(backend,voice,command.Value);
                    break;
                case GraphGameCommandKind.StopAudio:
                    backend.Stop(voice);
                    _resume.Remove(voice);
                    break;
            }
        }
        catch (Exception error) when (IsAudioError(error)) { Disable(error); }
    }

    /// <summary>Keep authored gain separate from the player's current master level, including while muted.</summary>
    private void ApplyGain(AudioPlayback backend,ulong voice,int authored)
    {
        int bounded=Math.Clamp(authored,0,100);
        float effective=(bounded/100f)*(_masterVolume/100f);
        backend.SetVolume(voice,effective);
        _gains[voice]=(bounded,effective); // Only record a gain successfully accepted by the native adapter.
    }

    /// <summary>Update existing voices without restarting, unpausing or changing authored graph/material gains.</summary>
    internal void SetMasterVolume(int volume)
    {
        if(volume is <0 or >100)throw new ArgumentOutOfRangeException(nameof(volume));
        if(volume==_masterVolume)return;
        _masterVolume=volume;
        if(_backend is not {} backend)return;
        try
        {
            foreach(var pair in _gains.ToArray())ApplyGain(backend,pair.Key,pair.Value.Authored);
        }
        catch(Exception error) when(IsAudioError(error)){Disable(error);}
    }

    /// <summary>Inspect the last gain successfully sent to an actual silent backend; not measured device amplitude.</summary>
    internal (int Authored,float Effective)? InspectGain(string path)=>
        _backend is {IsSilent:true}&&_voices.TryGetValue(path,out var voice)&&_gains.TryGetValue(voice,out var gain)?gain:null;

    /// <summary>Pauses playing voices and resumes only those that were playing or requested while paused.</summary>
    internal void SetPaused(bool paused)
    {
        if (_backend is not { } backend || _paused == paused) return;
        try
        {
            _paused = paused;
            if (paused)
            {
                foreach (var voice in _voices.Values)
                {
                    if (!backend.State(voice).Playing) continue;
                    backend.Pause(voice);
                    _resume.Add(voice);
                }
            }
            else
            {
                foreach (var voice in _resume) backend.Play(voice);
                _resume.Clear();
            }
        }
        catch (Exception error) when (IsAudioError(error)) { Disable(error); }
    }

    /// <summary>Returns state for deterministic silent integration checks; does not drive a real device.</summary>
    internal (ulong Frame, bool Playing, bool Ended)? Inspect(string path) =>
        _backend is { IsSilent: true } backend && _voices.TryGetValue(path, out var voice) ? backend.State(voice) : null;

    /// <summary>Advances the explicit silent backend without delivering sound.</summary>
    internal void AdvanceSilent(uint frames)
    {
        if (!_paused && _backend is { IsSilent: true } backend) backend.AdvanceSilent(frames);
    }

    /// <summary>Audio faults are isolated from the game simulation.</summary>
    private static bool IsAudioError(Exception error) => error is IOException or InvalidDataException or
        UnauthorizedAccessException or InvalidOperationException or ArgumentException or
        PlatformNotSupportedException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;

    /// <summary>Drop a failed adapter once, keeping the scene alive.</summary>
    private void Disable(Exception error)
    {
        Console.Error.WriteLine("Scene audio stopped: " + error.Message);
        Dispose();
    }

    /// <summary>Scene changes, checkpoint restart, and window exit all release native voices.</summary>
    public void Dispose()
    {
        _backend?.Dispose();
        _backend = null;
        _voices.Clear();
        _gains.Clear();
        _materials.Clear();
        _resume.Clear();
    }
}
