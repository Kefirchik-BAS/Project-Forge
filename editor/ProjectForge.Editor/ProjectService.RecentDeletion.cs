namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Resolve an existing dedicated manifest without following redirected parent paths.</summary>
    private static string RequireRecentDeletionPath(string manifest)
    {
        if (!Path.IsPathFullyQualified(manifest) ||
            OperatingSystem.IsWindows() && manifest.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ForgeWriteConflictException("DeleteProjectChanged");
        string path = Path.GetFullPath(manifest);
        string root = Path.GetDirectoryName(path)!;
        if (!Path.GetFileName(path).Equals("Project.forgeproj", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(root) || root == Path.GetPathRoot(root))
            throw new ForgeWriteConflictException("DeleteProjectChanged");
        // Unlike ordinary open, permanent deletion must not follow even a redirected ancestor.
        RequireRecoveryDirectory(root);
        RequireRegularRevisionFile(root, path);
        return path;
    }

    /// <summary>Refuse redirected entries anywhere in the target tree; never traverse a link while inspecting deletion.</summary>
    private static void RequireUnredirectedDeletionTree(string root)
    {
        const int entryLimit = 200_000;
        int count = 0;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out string? folder))
        {
            RequireRecoveryDirectory(folder);
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
            {
                if (++count > entryLimit) throw new ForgeWriteConflictException("DeleteProjectTreeLimit");
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new ForgeWriteConflictException("DeleteProjectChanged");
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
            }
        }
    }

    /// <summary>Read the chosen project's UUID and exact manifest bytes before displaying confirmation.</summary>
    internal static async Task<ForgeProjectManifest> InspectRecentDeletionAsync(string manifest, Guid expectedId)
    {
        try
        {
            string path = RequireRecentDeletionPath(manifest);
            string root = Path.GetDirectoryName(path)!;
            // Inventory can be long: keep it off the UI thread and read the manifest revision
            // after the scan so a replacement during that scan cannot escape this check.
            await Task.Run(() => RequireUnredirectedDeletionTree(root)).ConfigureAwait(false);
            var (project, revision) = await ReadJsonRevisionAsync<ForgeProjectManifest>(
                root, path, 32L * 1024 * 1024).ConfigureAwait(false);
            if (project is null || expectedId == Guid.Empty || project.ProjectId != expectedId)
                throw new ForgeWriteConflictException("DeleteProjectChanged");
            var snapshot = project with { ProjectFilePath = path, SourceRevision = revision };
            ValidateManifest(snapshot);
            RequireRecentDeletionPath(path);
            return snapshot;
        }
        catch (ForgeWriteConflictException) { throw; }
        catch (Exception error) when (IsInspectionInputError(error))
        { throw new ForgeWriteConflictException("DeleteProjectChanged"); }
    }

    /// <summary>Repeat the read-only identity/revision/path check immediately before the explicitly confirmed deletion.
    /// This is not an interprocess lock or an atomic compare-and-delete; never retry implicitly.</summary>
    internal static async Task DeleteConfirmedRecentAsync(ForgeProjectManifest confirmed)
    {
        var current = await InspectRecentDeletionAsync(confirmed.ProjectFilePath, confirmed.ProjectId).ConfigureAwait(false);
        if (confirmed.SourceRevision is null || current.SourceRevision != confirmed.SourceRevision)
            throw new ForgeWriteConflictException("DeleteProjectChanged");
        string path = RequireRecentDeletionPath(confirmed.ProjectFilePath);
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }
}
