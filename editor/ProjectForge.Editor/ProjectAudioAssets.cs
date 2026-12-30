using ProjectForge.Audio;
using ProjectForge.VisualLogic;

using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Project-local audio metadata or a diagnostic for malformed assets.</summary>
internal sealed record ProjectAudioAsset(string RelativePath, WaveClipInfo? Clip, string? Error);

/// <summary>Authoring-only, non-overwriting WAV import. No sound device is opened.</summary>
internal static class ProjectAudioAssets
{
    internal const int MaxFiles = 1024;
    internal const long MaxLibraryBytes = 512L * 1024 * 1024;

    /// <summary>Resolves the flat audio library without following a symlink or junction.</summary>
    internal static string? AudioDirectory(string projectDirectory, bool create)
    {
        string root = Path.GetFullPath(projectDirectory);
        CheckDirectory(root);
        foreach (string segment in new[] { "Assets", "Audio" })
        {
            root = Path.Combine(root, segment);
            if (!Directory.Exists(root))
            {
                if (!create) return null;
                Directory.CreateDirectory(root);
            }
            CheckDirectory(root);
        }
        return root;
    }

    /// <summary>Refuses redirected directories.</summary>
    private static void CheckDirectory(string path)
    {
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new InvalidDataException("Audio directory must be a regular project folder.");
    }

    /// <summary>Lists bounded metadata and leaves invalid files visible as diagnostics.</summary>
    internal static ProjectAudioAsset[] List(string projectDirectory)
    {
        var directory = AudioDirectory(projectDirectory, false);
        if (directory is null) return [];
        var files = Directory.EnumerateFiles(directory).Where(IsWave).Take(MaxFiles + 1).ToArray();
        if (files.Length > MaxFiles) throw new InvalidDataException("Audio file limit exceeded.");
        return files.OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase).Select(path =>
        {
            string relative = "Assets/Audio/" + Path.GetFileName(path);
            try
            {
                using var stream = OpenRegular(path);
                return new ProjectAudioAsset(relative, WaveClip.Read(stream), null);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            { return new ProjectAudioAsset(relative, null, error.Message); }
        }).ToArray();
    }

    /// <summary>Validates a selected WAV, copies it to a unique staging file, and atomically publishes it.</summary>
    internal static async Task<ProjectAudioAsset> ImportAsync(string projectDirectory, string sourcePath)
    {
        if (!IsWave(sourcePath)) throw new InvalidDataException("Choose a WAV file.");
        using var source = OpenRegular(sourcePath);
        return await ImportStreamAsync(projectDirectory,source,Path.GetFileNameWithoutExtension(sourcePath));
    }

    /// <summary>Import an explicitly selected original effect through the same bounded atomic publication path.</summary>
    internal static async Task<ProjectAudioAsset> ImportReadyAsync(string projectDirectory,BuiltInSoundCatalog.Entry entry)
    {
        using var source=new MemoryStream(BuiltInSoundCatalog.Encode(entry),writable:false);
        return await ImportStreamAsync(projectDirectory,source,"forge-"+entry.Id.ToLowerInvariant());
    }

    /// <summary>Preserves the original WAV checks, staged copy and unique filename for either source.</summary>
    private static async Task<ProjectAudioAsset> ImportStreamAsync(string projectDirectory,Stream source,string sourceStem)
    {
        _ = WaveClip.Read(source);
        var directory = AudioDirectory(projectDirectory, true)!;
        long bytes = 0;
        int count = 0;
        foreach (var file in Directory.EnumerateFiles(directory).Where(IsWave))
        {
            if (++count >= MaxFiles) throw new InvalidDataException("Audio library file limit exceeded.");
            var info = new FileInfo(file);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                (bytes += info.Length) > MaxLibraryBytes)
                throw new InvalidDataException("Audio library contains redirected or oversized assets.");
        }
        if (source.Length > MaxLibraryBytes - bytes) throw new InvalidDataException("Audio library size limit exceeded.");
        string safe = new string(sourceStem.Take(80)
            .Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' ? c : '_').ToArray()).Trim();
        if (safe.Length == 0) safe = "audio";
        string stem = "clip-" + safe;
        string stage = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".tmp");
        bool ownedStage = false;
        try
        {
            WaveClipInfo clip;
            using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, useAsync: true))
            {
                ownedStage = true;
                source.Position = 0;
                var buffer = new byte[65536];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory())) > 0)
                {
                    total += read;
                    if (total > WaveClip.MaxFileBytes || total > MaxLibraryBytes - bytes)
                        throw new InvalidDataException("Audio source grew beyond its import limit.");
                    await output.WriteAsync(buffer.AsMemory(0, read));
                }
                await output.FlushAsync();
                clip = WaveClip.Read(output);
            }
            for (int suffix = 1; suffix <= MaxFiles + 1; suffix++)
            {
                var name = stem + (suffix == 1 ? "" : "-" + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture)) + ".wav";
                var destination = Path.Combine(directory, name);
                if (File.Exists(destination) || Directory.Exists(destination)) continue;
                try { AtomicFilePublication.MoveNoReplace(stage, destination); }
                catch (IOException) when (File.Exists(destination) || Directory.Exists(destination)) { continue; }
                return new("Assets/Audio/" + name, clip, null);
            }
            throw new IOException("Unable to allocate a unique audio asset name.");
        }
        finally { if (ownedStage && File.Exists(stage)) File.Delete(stage); }
    }

    /// <summary>Copies validated clips into a new template directory without changing filenames.</summary>
    internal static void CopyTemplate(string sourceRoot, string targetRoot)
    {
        var entries = List(sourceRoot);
        if (entries.Length == 0) return;
        var source = AudioDirectory(sourceRoot, false)!;
        var target = AudioDirectory(targetRoot, true)!;
        long bytes = 0;
        foreach (var entry in entries)
        {
            if (entry.Clip is null) throw new InvalidDataException(entry.Error);
            string name = Path.GetFileName(entry.RelativePath);
            using var input = OpenRegular(Path.Combine(source, name));
            if ((bytes += input.Length) > MaxLibraryBytes) throw new InvalidDataException("Template audio library exceeds size limit.");
            using var output = new FileStream(Path.Combine(target, name), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            input.CopyTo(output);
            _ = WaveClip.Read(output);
        }
    }

    /// <summary>Returns metadata for a graph clip without loading its PCM payload.</summary>
    internal static WaveClipInfo ReadGraphClip(string projectDirectory, string relative)
    {
        using var stream = OpenGraphClip(projectDirectory, relative);
        return WaveClip.Read(stream);
    }

    /// <summary>Opens a validated canonical graph asset path under the flat project library.</summary>
    internal static FileStream OpenGraphClip(string projectDirectory, string relative)
    {
        if (!GraphCompiler.IsAudioAssetPath(relative))
            throw new InvalidDataException("Invalid graph audio asset path.");
        var directory = AudioDirectory(projectDirectory, false) ??
            throw new InvalidDataException("Audio folder missing.");
        return OpenRegular(Path.Combine(directory, relative["Assets/Audio/".Length..]));
    }

    /// <summary>Combine explicit WAV nodes and resolved material sounds, retaining the shared scene clip limit.</summary>
    internal static string[] GraphClipPaths(CompiledGraph graph, IEnumerable<string>? materialPaths = null)
    {
        var paths = graph.AudioAssets.Concat(materialPaths ?? []).Distinct(StringComparer.Ordinal).ToArray();
        if (paths.Length > GraphCompiler.MaxAudioClips || paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Length ||
            paths.Any(path => !GraphCompiler.IsAudioAssetPath(path)))
            throw new InvalidDataException("Scene audio clip limit or ambiguous filename.");
        return paths;
    }

    /// <summary>Validates graph and material references under a single aggregate PCM budget.</summary>
    internal static void ValidateGraphClips(string directory, CompiledGraph graph, IEnumerable<string>? materialPaths = null)
    {
        long total = 0;
        foreach (var path in GraphClipPaths(graph, materialPaths))
            if ((total += ReadGraphClip(directory, path).DataBytes) > WaveClip.MaxFileBytes)
                throw new InvalidDataException("Scene audio exceeds its 64 MiB PCM budget.");
    }

    /// <summary>Loads only the selected validated local WAV payload, not arbitrary paths.</summary>
    internal static PcmClip ReadForPlayback(string projectDirectory, string relative)
    {
        const string prefix = "Assets/Audio/";
        if (!relative.StartsWith(prefix, StringComparison.Ordinal) || relative[prefix.Length..] is not { Length: > 0 } name ||
            name is "." or ".." || name.Any(c => c is '/' or '\\' or ':') || Path.GetFileName(name) != name || !IsWave(name))
            throw new InvalidDataException("Invalid audio asset path.");
        var directory = AudioDirectory(projectDirectory, false) ?? throw new InvalidDataException("Audio folder missing.");
        using var stream = OpenRegular(Path.Combine(directory, name));
        var clip = WaveClip.Read(stream);
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("PCM16 playback requires little endian.");
        var samples = new short[clip.DataBytes / 2];
        stream.Position = clip.DataOffset;
        stream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan()));
        return new(samples, clip.Channels, clip.SampleRate);
    }

    /// <summary>Only WAV extension is recognized; header validation is independent.</summary>
    private static bool IsWave(string path) => string.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase);

    /// <summary>Opens a regular bounded file without following explicit redirects.</summary>
    private static FileStream OpenRegular(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
            info.Length is <= 0 or > WaveClip.MaxFileBytes)
            throw new InvalidDataException("Audio file is missing, redirected or too large.");
        return File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    }
}
