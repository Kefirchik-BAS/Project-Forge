using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Inspects saved graph references and bounded WAV header metadata without compilation, playback or edits.</summary>
    internal async Task<AssetAuditEntry[]> InspectAudioAssetsAsync(ForgeProjectManifest project)
    {
        var scenes = await LoadSceneCatalogAsync(project).ConfigureAwait(false);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var references = new Dictionary<string, List<string>>(comparer);
        var invalidPaths = new HashSet<string>(comparer);
        // Authoring material references count even if no graph currently uses them.
        SceneMaterials.Validate(project.Materials);
        foreach (var material in project.Materials)
        {
            if (material.Sound is not { } sound) continue;
            if (!references.TryGetValue(sound.AssetPath, out var uses)) references.Add(sound.AssetPath, uses = []);
            uses.Add("Materials · " + material.Name + " · " + material.Id.ToString("D"));
        }
        long totalGraphBytes = 0;
        foreach (var scene in scenes)
        {
            // Compilation requires all referenced clips to exist. Read source instead so missing files remain reportable.
            var source = await ReadSceneGraphSourceAsync(project, scene).ConfigureAwait(false);
            if (source is null) continue;
            var document = source.Document;
            if ((totalGraphBytes += source.Bytes.Length) > 16L * 1024 * 1024 ||
                document.Format != "forge-graph" || document.SchemaVersion != 1 ||
                document.Nodes is null || document.Nodes.Length > GraphCompiler.MaxGraphNodes ||
                !SceneGraphDraft.SupportedFunctions(document.Functions) || document.ExposedParameters is not { Length: 0 })
                throw new InvalidDataException("Audio audit: unsupported graph or graph catalog limit exceeded.");
            foreach (var node in document.Nodes)
            {
                if (node is null || string.IsNullOrEmpty(node.NodeTypeId) || node.Properties is null) throw new InvalidDataException("Audio audit: incomplete graph node.");
                if (node.NodeTypeId is not (GraphNodeTypes.PlayAudio or GraphNodeTypes.StopAudio or GraphNodeTypes.SetAudioVolume)) continue;
                if (!node.Properties.TryGetValue("asset_path", out var value) || value.ValueKind != JsonValueKind.String ||
                    value.GetString() is not { Length: > 0 and <= 256 } path)
                    throw new InvalidDataException("Audio audit: missing or invalid graph asset path.");
                if (!references.TryGetValue(path, out var uses)) references.Add(path, uses = []);
                uses.Add("Scenes/" + Path.GetFileName(scene.SceneFilePath) + " · " + node.NodeTypeId + " · " + node.Id.ToString("D"));
                if (!GraphCompiler.IsAudioAssetPath(path)) invalidPaths.Add(path);
                if (references.Count > 4096) throw new InvalidDataException("Audio audit reference path limit (4096).");
            }
        }

        // Match the flat audio library; never follow redirected folders or read noncanonical paths.
        var paths = new HashSet<string>(references.Keys, comparer);
        var audio = ProjectAudioAssets.AudioDirectory(directory, false);
        if (audio is not null)
        {
            int files = 0, waves = 0;
            foreach (var file in Directory.EnumerateFiles(audio))
            {
                if (++files > 4096) throw new InvalidDataException("Audio audit directory limit (4096).");
                if (!Path.GetExtension(file).Equals(".wav", StringComparison.OrdinalIgnoreCase)) continue;
                if (++waves > ProjectAudioAssets.MaxFiles) throw new InvalidDataException("Audio audit WAV limit exceeded.");
                paths.Add("Assets/Audio/" + Path.GetFileName(file));
            }
        }

        if (paths.Count > 4096) throw new InvalidDataException("Audio audit path limit (4096).");
        return paths.Select(path =>
        {
            references.TryGetValue(path, out var uses);
            string? diagnostic = null;
            try
            {
                if (invalidPaths.Contains(path)) throw new InvalidDataException("Invalid graph audio asset path.");
                _ = ProjectAudioAssets.ReadGraphClip(directory, path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            { diagnostic = error.Message; }
            var status = diagnostic is not null ? AssetAuditStatus.MissingOrUnsafe :
                uses is { Count: > 0 } ? AssetAuditStatus.Used : AssetAuditStatus.NoKnownReferences;
            return new AssetAuditEntry(path, status, uses?.Order(StringComparer.Ordinal).ToArray() ?? [], diagnostic);
        }).OrderBy(entry => entry.Status == AssetAuditStatus.MissingOrUnsafe ? 0 : entry.Status == AssetAuditStatus.NoKnownReferences ? 1 : 2)
            .ThenBy(entry => entry.AssetPath, comparer).ToArray();
    }
}
