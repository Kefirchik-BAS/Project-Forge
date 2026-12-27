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
    private readonly HashSet<ulong> _resume = new();
    private readonly Dictionary<Guid, SceneMaterialVoice> _materials = new();
    private bool _paused;

    private SceneAudioPlayback(AudioPlayback backend) => _backend = backend;

    /// <summary>Missing device or adapter is safe silence. Only explicit graph references are loaded.</summary>
    internal static SceneAudioPlayback? Open(string directory, CompiledGraph? graph, bool silent = false, IReadOnlyDictionary<Guid, SceneMaterialVoice>? materialVoices = null)
    {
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
            result = new(backend);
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
                result._voices.Add(path, backend.Add(clip));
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
                    backend.SetVolume(voice, Math.Clamp(command.Value, 0, 100) / 100f);
                    if (_paused) _resume.Add(voice);
                    else backend.Play(voice);
                    break;
                case GraphGameCommandKind.SetAudioVolume:
                    backend.SetVolume(voice, Math.Clamp(command.Value, 0, 100) / 100f);
                    break;
                case GraphGameCommandKind.StopAudio:
                    backend.Stop(voice);
                    _resume.Remove(voice);
                    break;
            }
        }
        catch (Exception error) when (IsAudioError(error)) { Disable(error); }
    }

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
        _materials.Clear();
        _resume.Clear();
    }
}
