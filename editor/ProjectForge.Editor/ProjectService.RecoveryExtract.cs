using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProjectForge.VisualLogic;

using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>A bounded, read-only preview. RawScene is exactly the nested scene JSON, not a rewritten project document.</summary>
internal sealed record RecoveryExtractPreview(string InputPath, ForgeSceneRecovery Metadata, byte[] RawScene,
    string Fingerprint, Guid CurrentProjectId, string? CurrentProjectSha, Guid? CurrentSceneId, string? CurrentSceneSha,
    string? CurrentGraphSha, bool CanExtract, string[] Warnings);

public sealed partial class ProjectService
{
    internal const int RecoveryReadLimit = 20 * 1024 * 1024;
    private const int RecoveryCatalogLimit = 16 * 1024 * 1024;

    /// <summary>Read only an explicit regular file; the initial size bounds allocation and concurrent growth is rejected.</summary>
    private static async Task<byte[]> ReadRecoveryBytesAsync(string root, string path, long limit)
    {
        RequireRegularRevisionFile(root, path);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, useAsync: true);
        long length = stream.Length;
        if (length is < 1 || length > limit)
            throw new InvalidDataException(EditorLocalization.Get("RecoveryExtractSize"));
        byte[] bytes = new byte[checked((int)length)];
        await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new IOException(EditorLocalization.Get("RecoveryExtractChanged"));
        RequireRegularRevisionFile(root, path);
        return bytes;
    }

    /// <summary>Reject ambiguous duplicate JSON keys before binding any document or component data.</summary>
    private static void RequireUniqueRecoveryJson(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in value.EnumerateObject())
            {
                if (!names.Add(member.Name) || names.Count > 100_000)
                    throw new InvalidDataException(EditorLocalization.Get("RecoveryExtractInvalid"));
                RequireUniqueRecoveryJson(member.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            if (value.GetArrayLength() > 100_000) throw new InvalidDataException(EditorLocalization.Get("RecoveryExtractInvalid"));
            foreach (var item in value.EnumerateArray()) RequireUniqueRecoveryJson(item);
        }
    }

    /// <summary>Check required fields and reject unknown fields for envelope/scene/entity/component shapes.</summary>
    private static void RequireRecoveryShape(JsonElement value, string[] required, string[]? optional = null)
    {
        if (value.ValueKind != JsonValueKind.Object ||
            required.Any(name => !value.TryGetProperty(name, out _)) ||
            value.EnumerateObject().Any(member => !required.Contains(member.Name, StringComparer.Ordinal) &&
                !(optional?.Contains(member.Name, StringComparer.Ordinal) ?? false)))
            throw new InvalidDataException(EditorLocalization.Get("RecoveryExtractInvalid"));
    }

    /// <summary>Reader accepts only the v1 envelope and valid nested scene identity, preserving its original JSON bytes.</summary>
    private static (ForgeSceneRecovery Metadata, byte[] RawScene) ParseRecovery(byte[] bytes)
    {
        using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
        var root = json.RootElement;
        RequireUniqueRecoveryJson(root);
        RequireRecoveryShape(root, ["format", "schema_version", "project_id", "project_name", "scene_id", "scene_name",
            "source_scene_file", "base_project_sha256", "base_scene_sha256", "created_utc", "scene"]);
        var sceneJson = root.GetProperty("scene");
        RequireRecoveryShape(sceneJson, ["format", "schema_version", "scene_id", "name", "settings", "entities"], ["metadata"]);
        if (sceneJson.GetProperty("settings").ValueKind != JsonValueKind.Object ||
            sceneJson.GetProperty("entities").ValueKind != JsonValueKind.Array ||
            sceneJson.TryGetProperty("metadata", out var sceneMetadata) && sceneMetadata.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException(EditorLocalization.Get("RecoveryExtractInvalid"));
        foreach (var entity in sceneJson.GetProperty("entities").EnumerateArray())
        {
            RequireRecoveryShape(entity, ["id", "name", "parent_id", "enabled", "components"], ["prefab_instance", "metadata"]);
            if (entity.GetProperty("components").ValueKind != JsonValueKind.Array ||
                entity.TryGetProperty("metadata", out var entityMetadata) && entityMetadata.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException(EditorLocalization.Get("RecoveryExtractInvalid"));
            foreach (var component in entity.GetProperty("components").EnumerateArray())
                RequireRecoveryShape(component, ["type_id", "schema_version", "data"]);
        }
        var copy = root.Deserialize<ForgeSceneRecovery>(JsonOptions);
        static bool Text(string? text, int limit) => !string.IsNullOrWhiteSpace(text) && text.Length <= limit && !text.Any(char.IsControl);
        static bool Sha(string? hash) => hash is null || hash.Length == 64 && hash.All(Uri.IsHexDigit);
        if (copy is null || copy.Format != "forge-scene-recovery" || copy.SchemaVersion != 1 ||
            copy.ProjectId == Guid.Empty || copy.SceneId == Guid.Empty || !Text(copy.ProjectName, 256) ||
            !Text(copy.SceneName, 256) || copy.Scene is null || copy.Scene.SceneId != copy.SceneId ||
            copy.Scene.Name != copy.SceneName || !Text(copy.SourceSceneFile, 260) ||
            copy.SourceSceneFile.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 ||
            copy.SourceSceneFile != Path.GetFileName(copy.SourceSceneFile) ||
            copy.SourceSceneFile.Length <= SceneExtension.Length ||
            !copy.SourceSceneFile.EndsWith(SceneExtension, StringComparison.OrdinalIgnoreCase) ||
            IsReservedWindowsName(Path.GetFileNameWithoutExtension(copy.SourceSceneFile)) ||
            !Sha(copy.BaseProjectSha256) || !Sha(copy.BaseSceneSha256) ||
            copy.CreatedUtc == default || copy.CreatedUtc.Offset != TimeSpan.Zero)
            throw new InvalidDataException(EditorLocalization.Get("RecoveryExtractInvalid"));
        ValidateSceneWriteContents(copy.Scene);
        return (copy, Encoding.UTF8.GetBytes(sceneJson.GetRawText()));
    }

    /// <summary>Exact digest of the bytes actually acquired, never of reconstructed JSON.</summary>
    private static string RecoveryHash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>Inspect the selected envelope and only the active project's bounded known sources, without writing or starting runtime.</summary>
    internal static async Task<RecoveryExtractPreview> InspectRecoveryAsync(ForgeProjectManifest active, string source)
    {
        if (!Path.IsPathFullyQualified(source) || OperatingSystem.IsWindows() && source.StartsWith(@"\\", StringComparison.Ordinal) ||
            !source.EndsWith(RecoveryExtension, StringComparison.OrdinalIgnoreCase))
            throw new IOException(EditorLocalization.Get("RecoveryExtractInputPath"));
        string input = Path.GetFullPath(source);
        string inputRoot = Path.GetDirectoryName(input)!;
        RequireRecoveryDirectory(inputRoot);
        byte[] recoveryBytes = await ReadRecoveryBytesAsync(inputRoot, input, RecoveryReadLimit).ConfigureAwait(false);
        var (copy, rawScene) = ParseRecovery(recoveryBytes);
        var fingerprint = new List<string> { RecoveryHash(recoveryBytes), active.ProjectId.ToString("D") };
        var warnings = new List<string>();
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        Guid currentProjectId = active.ProjectId;
        Guid? currentSceneId = null;
        string? projectSha = null, sceneSha = null, graphSha = null;
        bool match = active.ProjectId == copy.ProjectId;
        if (!match) warnings.Add("RecoveryExtractWrongProject");
        ForgeProjectManifest? disk = null;
        string projectPath = Path.GetFullPath(active.ProjectFilePath), projectRoot = Path.GetDirectoryName(projectPath)!;
        if (match && Directory.Exists(projectRoot))
        {
            try { RequireRecoveryDirectory(projectRoot); }
            catch (Exception error) when (IsInspectionInputError(error))
            { match = false; warnings.Add("RecoveryExtractProjectPathUnsafe"); }
        }
        if (match)
        {
            try
            {
                RequireRecoveryDirectory(projectRoot);
                byte[] bytes = await ReadRecoveryBytesAsync(projectRoot, projectPath, 4L * 1024 * 1024).ConfigureAwait(false);
                projectSha = RecoveryHash(bytes);
                disk = JsonSerializer.Deserialize<ForgeProjectManifest>(bytes, JsonOptions) ??
                    throw new InvalidDataException();
                disk = disk with { ProjectFilePath = projectPath, SourceRevision = projectSha };
                ValidateManifest(disk);
                currentProjectId = disk.ProjectId;
                if (disk.ProjectId != copy.ProjectId) { match = false; warnings.Add("RecoveryExtractWrongProject"); }
            }
            catch (Exception error) when (IsInspectionInputError(error))
            { disk = null; warnings.Add("RecoveryExtractProjectUnavailable"); }
        }

        // Inspect only the direct scene catalog, with bounded directory entries, file count and aggregate bytes.
        var targets = new HashSet<Guid>();
        bool catalogComplete = false;
        string sceneFolder = Path.Combine(projectRoot, "Scenes");
        if (match && disk is not null)
        {
            try
            {
                RequireRecoveryDirectory(sceneFolder);
                var entries = Directory.EnumerateFileSystemEntries(sceneFolder).Take(4097).ToArray();
                var files = entries.Where(path => Path.GetExtension(path).Equals(SceneExtension, StringComparison.OrdinalIgnoreCase))
                    .Order(StringComparer.OrdinalIgnoreCase).ThenBy(path => path, StringComparer.Ordinal).ToArray();
                if (entries.Length > 4096 || files.Length > 256) throw new InvalidDataException();
                long remaining = RecoveryCatalogLimit;
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                catalogComplete = true;
                foreach (string file in files)
                {
                    string name = Path.GetFileName(file);
                    try
                    {
                        if (!names.Add(name)) throw new InvalidDataException();
                        byte[] bytes = await ReadRecoveryBytesAsync(projectRoot, file, remaining).ConfigureAwait(false);
                        remaining -= bytes.Length;
                        string digest = RecoveryHash(bytes);
                        fingerprint.Add(name + ":" + digest);
                        var scene = JsonSerializer.Deserialize<ForgeSceneManifest>(bytes, JsonOptions) ??
                            throw new InvalidDataException();
                        if (name.Equals(copy.SourceSceneFile, comparison))
                        {
                            currentSceneId = scene.SceneId; sceneSha = digest;
                            if (scene.SceneId != copy.SceneId) { match = false; warnings.Add("RecoveryExtractWrongScene"); }
                        }
                        else if (scene.SceneId == copy.SceneId)
                        { match = false; warnings.Add("RecoveryExtractWrongScene"); }
                        ValidateSceneWriteContents(scene);
                        if (!targets.Add(scene.SceneId))
                        {
                            if (scene.SceneId == copy.SceneId) { match = false; warnings.Add("RecoveryExtractWrongScene"); }
                            throw new InvalidDataException();
                        }
                    }
                    catch (Exception error) when (IsInspectionInputError(error))
                    { catalogComplete = false; fingerprint.Add(name + ":unavailable"); }
                }
            }
            catch (Exception error) when (IsInspectionInputError(error)) { catalogComplete = false; }
        }
        if (match && currentSceneId is null) warnings.Add("RecoveryExtractSceneUnavailable");
        if (match && !catalogComplete) warnings.Add("RecoveryExtractCatalogUnavailable");
        targets.Remove(copy.SceneId);

        if (match && disk is not null)
        {
            try
            {
                string graph = GraphFilePath(disk, copy.SceneId, false);
                if (File.Exists(graph))
                    graphSha = RecoveryHash(await ReadRecoveryBytesAsync(projectRoot, graph, GraphJson.MaxBytes).ConfigureAwait(false));
                var compiled = await LoadSceneGraphAsync(disk, copy.Scene, targets).ConfigureAwait(false);
                if (compiled?.Digest != graphSha) throw new IOException(EditorLocalization.Get("RecoveryExtractChanged"));
            }
            catch (Exception error) when (IsInspectionInputError(error) || error is GraphDiagnosticException)
            { warnings.Add("RecoveryExtractGraphWarning"); }

            try
            {
                SceneHud.ValidateImageReferences(projectRoot, copy.Scene);
                SceneTileMap.ValidateAssets(projectRoot, copy.Scene);
                SceneSpriteRegion.ValidateAssets(projectRoot, copy.Scene.Entities);
                ProjectMeshAssets.ValidateCatalog(projectRoot, [copy.Scene]);
                var spritePaths = copy.Scene.Entities.SelectMany(entity => SceneAnimationLibrary.AllFrames(entity)
                    .Append(ForgeSceneSprite2D.ReadAssetPath(entity))).OfType<string>().Distinct(StringComparer.Ordinal).Take(4097).ToArray();
                if (spritePaths.Length > 4096 || spritePaths.Any(path => ProjectSpritePath.Resolve(projectRoot, path) is null) ||
                    copy.Scene.Entities.Any(entity => SceneMaterials.Read(entity) is Guid id && !disk.Materials.Any(material => material.Id == id)) ||
                    copy.Scene.Entities.Any(entity => entity.Enabled && SceneBox2D.Read(entity) is { TriggerAction: 7, TargetScene: Guid target } &&
                        !targets.Contains(target)))
                    throw new InvalidDataException();
            }
            catch (Exception error) when (IsInspectionInputError(error))
            { warnings.Add("RecoveryExtractAssetsWarning"); }
        }

        if (match && disk is null) warnings.Add("RecoveryExtractBindingsUnavailable");
        fingerprint.AddRange([projectSha ?? "-", sceneSha ?? "-", graphSha ?? "-", currentProjectId.ToString("D"),
            currentSceneId?.ToString("D") ?? "-", match.ToString(), ..warnings]);
        return new(input, copy, rawScene, RecoveryHash(JsonSerializer.SerializeToUtf8Bytes(fingerprint)),
            currentProjectId, projectSha, currentSceneId, sceneSha, graphSha, match, warnings.Distinct().ToArray());
    }

    /// <summary>Publish only the extracted scene JSON outside the current project, without replacing anything.</summary>
    internal static async Task<string> ExtractRecoverySceneAsync(ForgeProjectManifest active, RecoveryExtractPreview preview, string destination,
        Func<bool>? stillCurrent = null)
    {
        if (!preview.CanExtract || !Path.IsPathFullyQualified(destination) ||
            OperatingSystem.IsWindows() && destination.StartsWith(@"\\", StringComparison.Ordinal) ||
            !destination.EndsWith(SceneExtension, StringComparison.OrdinalIgnoreCase))
            throw new IOException(EditorLocalization.Get("RecoveryExtractOutputPath"));
        string path = Path.GetFullPath(destination), directory = Path.GetDirectoryName(path)!;
        string file = Path.GetFileName(path);
        if (file.Length <= SceneExtension.Length || file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            IsReservedWindowsName(Path.GetFileNameWithoutExtension(file)))
            throw new IOException(EditorLocalization.Get("RecoveryExtractOutputPath"));
        string projectRoot = Path.GetDirectoryName(Path.GetFullPath(active.ProjectFilePath))!;
        if (Directory.Exists(projectRoot)) RequireRecoveryDirectory(projectRoot);
        string relative = Path.GetRelativePath(projectRoot, path);
        if (!Path.IsPathRooted(relative) && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException(EditorLocalization.Get("RecoveryOutsideProject"));
        if (!Directory.Exists(directory)) throw new IOException(EditorLocalization.Get("RecoveryMissingDirectory"));
        RequireRecoveryDirectory(directory);
        if (File.Exists(path) || Directory.Exists(path)) throw new IOException(EditorLocalization.Get("RecoveryAlreadyExists"));
        string temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".forge-extract.tmp");
        bool owned = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, useAsync: true))
            {
                owned = true;
                await stream.WriteAsync(preview.RawScene).ConfigureAwait(false);
            }
            // Reinspect after staging; any changed envelope, known source revision or binding result invalidates the preview.
            var latest = await InspectRecoveryAsync(active, preview.InputPath).ConfigureAwait(false);
            if (!latest.CanExtract || latest.Fingerprint != preview.Fingerprint ||
                !latest.RawScene.AsSpan().SequenceEqual(preview.RawScene) ||
                stillCurrent is not null && !stillCurrent())
                throw new IOException(EditorLocalization.Get("RecoveryExtractChanged"));
            RequireRecoveryDirectory(directory);
            RequireRegularRevisionFile(directory, temporary);
            AtomicFilePublication.MoveNoReplace(temporary, path); owned = false;
            return path;
        }
        finally
        {
            if (owned && File.Exists(temporary))
            {
                try { RequireRecoveryDirectory(directory); RequireRegularRevisionFile(directory, temporary); File.Delete(temporary); }
                catch (Exception error) when (IsInspectionInputError(error)) { Console.Error.WriteLine("Recovery extraction staging cleanup failed."); }
            }
        }
    }
}
