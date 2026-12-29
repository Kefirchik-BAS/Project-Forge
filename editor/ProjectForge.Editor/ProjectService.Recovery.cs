using System.Globalization;
using System.Text.Json;

using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>A portable preservation record, deliberately not a project or a directly loadable scene.</summary>
internal sealed record ForgeSceneRecovery(
    Guid ProjectId, string ProjectName, Guid SceneId, string SceneName, string SourceSceneFile,
    string? BaseProjectSha256, string? BaseSceneSha256, DateTimeOffset CreatedUtc, ForgeSceneManifest Scene)
{
    public string Format { get; init; } = "forge-scene-recovery";
    public int SchemaVersion { get; init; } = 1;
}

public sealed partial class ProjectService
{
    internal const string RecoveryExtension = ".forgeRecovery.json";

    /// <summary>Suggest a portable, unique filename without interpolating any user-supplied project paths or names.</summary>
    internal static string SuggestRecoveryFileName() =>
        "Forge-Recovery-" + DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) +
        "-" + Guid.NewGuid().ToString("N") + RecoveryExtension;

    /// <summary>Never follow a symlink or reparse point anywhere in the explicitly chosen destination directory.</summary>
    private static void RequireRecoveryDirectory(string directory)
    {
        for (DirectoryInfo? part = new(Path.GetFullPath(directory)); part is not null; part = part.Parent)
            if ((File.GetAttributes(part.FullName) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException(EditorLocalization.Get("RecoveryUnsafeDirectory"));
    }

    /// <summary>
    /// Preserve the live in-memory scene and its acquisition metadata in a separate, new local file.
    /// No source files are read, replaced or blessed; a conflicted or deleted source is allowed.
    /// The envelope is not a loadable scene and there is no attempt to recover external graph or asset files.
    /// </summary>
    internal static async Task<string> SaveSceneRecoveryCopyAsync(ForgeProjectManifest project, ForgeSceneManifest draft,
        string? savedSceneRevision, string destination)
    {
        if (!Path.IsPathFullyQualified(destination) ||
            OperatingSystem.IsWindows() && destination.StartsWith(@"\\", StringComparison.Ordinal))
            throw new IOException(EditorLocalization.Get("RecoveryInvalidPath"));
        string path = Path.GetFullPath(destination);
        string file = Path.GetFileName(path);
        if (!file.EndsWith(RecoveryExtension, StringComparison.OrdinalIgnoreCase) ||
            file.Length <= RecoveryExtension.Length || file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new IOException(EditorLocalization.Get("RecoveryInvalidPath"));
        string directory = Path.GetDirectoryName(path) ?? throw new IOException(EditorLocalization.Get("RecoveryInvalidPath"));
        // A recovery envelope must not become a project asset, scene, or an accidental part of an export.
        string projectDirectory = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath)) ??
            throw new InvalidDataException(EditorLocalization.Get("RecoveryMissingDraft"));
        string relative = Path.GetRelativePath(projectDirectory, path);
        if (!Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException(EditorLocalization.Get("RecoveryOutsideProject"));
        if (!Directory.Exists(directory)) throw new IOException(EditorLocalization.Get("RecoveryMissingDirectory"));
        RequireRecoveryDirectory(directory);
        if (File.Exists(path) || Directory.Exists(path))
            throw new IOException(EditorLocalization.Get("RecoveryAlreadyExists"));
        // Even a partially invalid in-memory scene is valuable as a draft. Do not normalize its contents or
        // read the conflicted source to 'repair' it. The envelope must never be treated as a project scene.
        if (project.ProjectId == Guid.Empty || draft.SceneId == Guid.Empty)
            throw new InvalidDataException(EditorLocalization.Get("RecoveryMissingDraft"));
        var recovery = new ForgeSceneRecovery(project.ProjectId, project.Name, draft.SceneId, draft.Name,
            Path.GetFileName(draft.SceneFilePath), project.SourceRevision, savedSceneRevision, DateTimeOffset.UtcNow, draft);
        // Same-directory staging and a no-overwrite rename publish a complete file. This is not a
        // cross-process CAS or a guarantee against a malicious concurrent directory replacement.
        string temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".forge-recovery.tmp");
        bool created = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, useAsync: true))
            {
                created = true;
                await JsonSerializer.SerializeAsync(stream, recovery, JsonOptions).ConfigureAwait(false);
            }
            RequireRecoveryDirectory(directory);
            RequireRegularRevisionFile(directory, temporary);
            AtomicFilePublication.MoveNoReplace(temporary, path);
            created = false;
            return path;
        }
        finally
        {
            // Only our staging path may be cleaned, and never through a redirected directory.
            if (created && File.Exists(temporary))
            {
                try
                {
                    RequireRecoveryDirectory(directory);
                    RequireRegularRevisionFile(directory, temporary);
                    File.Delete(temporary);
                }
                catch (Exception error) when (IsInspectionInputError(error))
                { Console.Error.WriteLine("Could not safely remove the temporary recovery file."); }
            }
        }
    }
}
