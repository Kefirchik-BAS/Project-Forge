using System.Security.Cryptography;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Saving a stale or redirected source would discard someone else's work; the live editor draft remains intact.</summary>
internal sealed class ForgeWriteConflictException(string explanation) : IOException(EditorLocalization.Get(explanation))
{
    internal string Explanation { get; } = explanation;
}

public sealed partial class ProjectService
{
    /// <summary>Check the project root and every intermediate directory/file; never follow a redirected authoring target.</summary>
    private static void RequireRegularRevisionFile(string root, string path)
    {
        root = Path.GetFullPath(root);
        path = Path.GetFullPath(path);
        string relative = Path.GetRelativePath(root, path);
        var segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (segments.Length == 0 || Path.IsPathRooted(relative) || segments.Any(segment => segment is "" or "." or "..") ||
            (File.GetAttributes(root) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new InvalidDataException("Unsafe authoring file root.");
        string current = root;
        for (int i = 0; i < segments.Length; i++)
        {
            current = Path.Combine(current, segments[i]);
            var expected = i + 1 == segments.Length ? (FileAttributes)0 : FileAttributes.Directory;
            if ((File.GetAttributes(current) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != expected)
                throw new InvalidDataException("The authoring file or directory is redirected.");
        }
    }

    /// <summary>Capture the digest of the same stream consumed by the JSON reader, not a later unrelated file read.</summary>
    private static async Task<(T? Value, string Revision)> ReadJsonRevisionAsync<T>(string root, string path, long? maxBytes = null)
    {
        RequireRegularRevisionFile(root, path);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, useAsync: true);
        long length = stream.Length;
        if (maxBytes is long limit && (length < 1 || length > limit))
            throw new InvalidDataException("The authoring file exceeds its allowed size.");
        using var sha = SHA256.Create();
        await using var input = new CryptoStream(stream, sha, CryptoStreamMode.Read, leaveOpen: true);
        var value = await JsonSerializer.DeserializeAsync<T>(input, JsonOptions).ConfigureAwait(false);
        // Ensure EOF finalizes the hash even when the JSON reader made its last read at an exact buffer boundary.
        await input.CopyToAsync(Stream.Null).ConfigureAwait(false);
        if (stream.Position != length || stream.Length != length || sha.Hash is not { } digest)
            throw new IOException("The authoring file changed while being read.");
        RequireRegularRevisionFile(root, path);
        return (value, Convert.ToHexString(digest));
    }

    /// <summary>Read-only streaming digest; no filesystem timestamps or JSON reserialization stand in for source bytes.</summary>
    private static async Task<string> ReadFileRevisionAsync(string root, string path)
    {
        RequireRegularRevisionFile(root, path);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, useAsync: true);
        long length = stream.Length;
        var digest = await SHA256.HashDataAsync(stream).ConfigureAwait(false);
        if (stream.Position != length || stream.Length != length)
            throw new IOException("The authoring file changed while being read.");
        RequireRegularRevisionFile(root, path);
        return Convert.ToHexString(digest);
    }

    /// <summary>Fail closed for a missing, redirected, unreadable or stale source; never refresh its expected revision implicitly.</summary>
    private static async Task RequireRevisionAsync(string root, string path, string? expected, string explanation)
    {
        if (expected is null) throw new ForgeWriteConflictException(explanation);
        string revision;
        try { revision = await ReadFileRevisionAsync(root, path).ConfigureAwait(false); }
        catch (Exception error) when (IsInspectionInputError(error))
        { throw new ForgeWriteConflictException(explanation); }
        if (!string.Equals(revision, expected, StringComparison.Ordinal))
            throw new ForgeWriteConflictException(explanation);
    }

    /// <summary>Stage validated JSON beside the source, then recheck revisions and paths immediately before single-file replacement.</summary>
    private static async Task<string> WriteJsonRevisionAsync<T>(string root, string path, T value, string? expected,
        string explanation, Func<Task>? verifyOtherSource = null)
    {
        await RequireRevisionAsync(root, path, expected, explanation).ConfigureAwait(false);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, useAsync: true))
            {
                created = true;
                await JsonSerializer.SerializeAsync(stream, value, JsonOptions).ConfigureAwait(false);
            }
            string revision = await ReadFileRevisionAsync(root, temporary).ConfigureAwait(false);
            // No source write has happened yet. Check any dependent manifest and the exact destination again.
            if (verifyOtherSource is not null) await verifyOtherSource().ConfigureAwait(false);
            await RequireRevisionAsync(root, path, expected, explanation).ConfigureAwait(false);
            RequireRegularRevisionFile(root, temporary);
            try { RequireRegularRevisionFile(root, path); }
            catch (Exception error) when (IsInspectionInputError(error))
            { throw new ForgeWriteConflictException(explanation); }
            // This publishes a complete file, not a cross-file transaction or a guaranteed interprocess CAS.
            File.Move(temporary, path, overwrite: true);
            return revision;
        }
        finally
        {
            // Only our uniquely named staging file, never the existing author's source. If the
            // parent was redirected mid-operation, leave the file alone rather than following it.
            if (created && File.Exists(temporary))
            {
                try { RequireRegularRevisionFile(root, temporary); File.Delete(temporary); }
                catch (Exception error) when (IsInspectionInputError(error))
                { Console.Error.WriteLine("Could not safely remove the temporary authoring file."); }
            }
        }
    }

    /// <summary>Ordinary Ctrl+S is a scene operation; the persisted project manifest must still match its loaded bytes.</summary>
    internal static Task VerifyProjectRevisionAsync(ForgeProjectManifest project)
    {
        string path = Path.GetFullPath(project.ProjectFilePath);
        return RequireRevisionAsync(Path.GetDirectoryName(path)!, path, project.SourceRevision, "SaveConflictProject");
    }

    /// <summary>Manifest changes are explicit; the returned snapshot carries the revision actually written by this editor.</summary>
    internal static async Task<ForgeProjectManifest> SaveProjectRevisionAsync(ForgeProjectManifest original, ForgeProjectManifest updated)
    {
        ValidateManifest(original);
        ValidateManifest(updated);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string path = Path.GetFullPath(original.ProjectFilePath);
        if (original.ProjectId != updated.ProjectId || !path.Equals(Path.GetFullPath(updated.ProjectFilePath), comparison))
            throw new ForgeWriteConflictException("SaveConflictProject");
        string revision = await WriteJsonRevisionAsync(Path.GetDirectoryName(path)!, path, updated,
            original.SourceRevision, "SaveConflictProject").ConfigureAwait(false);
        return updated with { SourceRevision = revision };
    }

    /// <summary>Check the saved snapshot identity and exact scene revision before saving, including no-op Ctrl+S.</summary>
    internal async Task<string> SaveSceneRevisionAsync(ForgeProjectManifest project, ForgeSceneManifest saved,
        ForgeSceneManifest draft, string? expectedRevision)
    {
        string root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        await VerifyProjectRevisionAsync(project).ConfigureAwait(false);
        string path;
        try
        {
            path = ScenePath(project, Path.GetFileName(draft.SceneFilePath));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (saved.SceneId != draft.SceneId || !Path.GetFullPath(saved.SceneFilePath).Equals(path, comparison) ||
                !Path.GetFullPath(draft.SceneFilePath).Equals(path, comparison))
                throw new InvalidDataException("Acquired scene identity changed.");
        }
        catch (Exception error) when (IsInspectionInputError(error))
        { throw new ForgeWriteConflictException("SaveConflictScene"); }
        if (ReferenceEquals(saved, draft))
        {
            await RequireRevisionAsync(root, path, expectedRevision, "SaveConflictScene").ConfigureAwait(false);
            return expectedRevision!; // Preserve original JSON bytes, including formatting, on a clean save.
        }

        ValidateSceneWriteContents(draft);
        return await WriteJsonRevisionAsync(root, path, draft, expectedRevision, "SaveConflictScene",
            () => VerifyProjectRevisionAsync(project)).ConfigureAwait(false);
    }
}
