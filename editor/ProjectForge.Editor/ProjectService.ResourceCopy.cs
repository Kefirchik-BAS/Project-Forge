using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Separate resource duplication; no existing authored reference or file is rewritten.</summary>
public sealed partial class ProjectService
{
    /// <summary>Check the portable name and exact source/project bytes without reading unrelated metadata.
    /// The shared preview shape uses CanRename only as a no-blockers confirmation predicate.</summary>
    internal async Task<ResourceRenamePreview> InspectResourceCopyAsync(ForgeProjectManifest project, ProjectResourceEntry entry, string stem)
    {
        string? destination = RenameDestination(entry, stem);
        ResourceRenamePreview Block(string key) =>
            new(entry.RelativePath, destination ?? "", [], [EditorLocalization.Get(key)], null);
        if (destination is null) return Block("RenameInvalidName");
        string root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        try
        {
            if (OperatingSystem.IsWindows() && root.StartsWith(@"\\", StringComparison.Ordinal))
                return Block("CopyResourceChanged");
            if (!ProjectResourceCatalog.IsAvailable(root, entry)) return Block("RenameUnavailable");
            string source = Path.Combine(root, entry.RelativePath);
            RequireRecoveryDirectory(Path.GetDirectoryName(source)!);
            if (await ReadRenameRevisionAsync(root, project.ProjectFilePath, RenameMetadataLimit).ConfigureAwait(false) != project.SourceRevision)
                return Block("CopyResourceChanged");
            if (!CopyNameAvailable(root, destination)) return Block("RenameExists");
            string digest = await ReadRenameRevisionAsync(root, source, RenameAssetLimit).ConfigureAwait(false);
            return new(entry.RelativePath, destination, [], [], digest, digest);
        }
        catch (Exception error) when (IsInspectionInputError(error) || error is InvalidOperationException)
        { return Block("CopyResourceChanged"); }
    }

    /// <summary>Bound direct sibling inspection; no overwrite, case-only collision or overfilled catalog.</summary>
    private static bool CopyNameAvailable(string root, string relative, string? ignore = null)
    {
        string path = Path.Combine(root, relative), folder = Path.GetDirectoryName(path)!;
        RequireRecoveryDirectory(folder);
        var siblings = Directory.EnumerateFileSystemEntries(folder).Where(sibling => !string.Equals(sibling, ignore, StringComparison.Ordinal)).Take(RenameEntryLimit).ToArray();
        return siblings.Length < RenameEntryLimit &&
            !siblings.Any(sibling => Path.GetFileName(sibling).Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Stage only the approved bounded source bytes and publish a new file without replacement.
    /// Recheck the project, source and destination; this is not a cross-process file lock or CAS.</summary>
    internal async Task<bool> ApplyResourceCopyAsync(ForgeProjectManifest project, ProjectResourceEntry entry, string stem,
        ResourceRenamePreview preview, Func<Task<bool>>? stillCurrent = null)
    {
        if (!preview.CanRename) return false;
        var current = await InspectResourceCopyAsync(project, entry, stem).ConfigureAwait(false);
        if (!current.CanRename || current.Source != preview.Source || current.Destination != preview.Destination ||
            current.Digest != preview.Digest) return false;
        string root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        string source = Path.Combine(root, current.Source), destination = Path.Combine(root, current.Destination);
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".forge-copy-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool created = false;
        try
        {
            RequireRecoveryDirectory(Path.GetDirectoryName(source)!);
            RequireRegularRevisionFile(root, source);
            await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, useAsync: true))
            {
                long length = input.Length;
                if (length <= 0 || length > RenameAssetLimit) return false;
                await using var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, useAsync: true);
                created = true;
                var buffer = new byte[8192];
                for (long remaining = length; remaining > 0;)
                {
                    int count = (int)Math.Min(remaining, buffer.Length);
                    await input.ReadExactlyAsync(buffer.AsMemory(0, count)).ConfigureAwait(false);
                    await output.WriteAsync(buffer.AsMemory(0, count)).ConfigureAwait(false);
                    remaining -= count;
                }
                if (input.ReadByte() != -1) return false;
            }
            if (stillCurrent is not null && !await stillCurrent().ConfigureAwait(false)) return false;
            if (await ReadRenameRevisionAsync(root, temporary, RenameAssetLimit).ConfigureAwait(false) != current.SourceDigest ||
                await ReadRenameRevisionAsync(root, source, RenameAssetLimit).ConfigureAwait(false) != current.SourceDigest ||
                await ReadRenameRevisionAsync(root, project.ProjectFilePath, RenameMetadataLimit).ConfigureAwait(false) != project.SourceRevision)
                return false;
            if (!CopyNameAvailable(root, current.Destination, temporary)) return false;
            RequireRegularRevisionFile(root, temporary);
            AtomicFilePublication.MoveNoReplace(temporary, destination);
            return true;
        }
        catch (Exception error) when (IsInspectionInputError(error) || error is InvalidOperationException)
        { return false; }
        finally
        {
            // Never delete source or destination; clean only our temporary file, refusing redirected ancestry.
            if (created && File.Exists(temporary))
            {
                try { RequireRecoveryDirectory(Path.GetDirectoryName(temporary)!); RequireRegularRevisionFile(root, temporary); File.Delete(temporary); }
                catch (Exception error) when (IsInspectionInputError(error))
                { Console.Error.WriteLine("Could not safely remove the temporary resource copy."); }
            }
        }
    }
}
