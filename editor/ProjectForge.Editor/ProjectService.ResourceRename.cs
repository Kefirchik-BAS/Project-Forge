using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A bounded, read-only rename preview; the exact file and metadata revisions are private to the operation.</summary>
internal sealed record ResourceRenamePreview(string Source, string Destination, string[] References,
    string[] Blockers, string? Digest, string? SourceDigest = null)
{
    internal bool CanRename => Digest is not null && References.Length == 0 && Blockers.Length == 0;
}

public sealed partial class ProjectService
{
    private const int RenameEntryLimit = 4096;
    private const long RenameMetadataLimit = 32L * 1024 * 1024;
    private const long RenameAssetLimit = 64L * 1024 * 1024;

    /// <summary>Same extension, direct portable names; deny case-only, device and alternate-stream names on all platforms.</summary>
    internal static string? RenameDestination(ProjectResourceEntry entry, string stem)
    {
        string prefix = entry.Kind switch
        { ProjectResourceKind.Sprite => "Assets/Sprites/", ProjectResourceKind.Audio => "Assets/Audio/", _ => "" };
        if (prefix.Length == 0 || !entry.RelativePath.StartsWith(prefix, StringComparison.Ordinal)) return null;
        string original = entry.RelativePath[prefix.Length..];
        bool Portable(string name) => name.Length is > 0 and <= 100 && name == name.Trim() &&
            !name.EndsWith('.') && name.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' or '.') &&
            name.Split('.')[0].TrimEnd().ToUpperInvariant() is not ("CON" or "PRN" or "AUX" or "NUL") &&
            !(name.Split('.')[0].TrimEnd().ToUpperInvariant() is { Length: 4 } device &&
                (device.StartsWith("COM") || device.StartsWith("LPT")) && char.IsDigit(device[3]));
        if (!Portable(original) || !ProjectResourceCatalog.IsSupported(entry.Kind, original) || !Portable(stem)) return null;
        string renamed = stem + Path.GetExtension(original);
        string relative = prefix + renamed;
        if (!Portable(renamed) || original.Equals(renamed, StringComparison.OrdinalIgnoreCase) ||
            !ProjectResourceCatalog.IsSupported(entry.Kind, renamed) ||
            (entry.Kind == ProjectResourceKind.Audio ? !GraphCompiler.IsAudioAssetPath(relative) :
                !ForgeSceneSprite2D.IsValidAssetPath(relative))) return null;
        return relative;
    }

    /// <summary>Enumerate only the supported project layout. Unknown content is a blocker, not evidence of absence.</summary>
    private static (string[] Metadata, string[] Inventory, string[] Blockers) RenameInventory(string root)
    {
        string[] directories = ["Assets", "Assets/Sprites", "Assets/Audio", "Assets/Meshes", "Scenes",
            "Scenes/Archive", "Prefabs", "Scripts", "Scripts/Logic", "Scripts/Recipes", "Settings"];
        var metadata = new List<string>();
        var inventory = new List<string>();
        var blockers = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int count = 0;
        void Walk(string relative)
        {
            string folder = relative.Length == 0 ? root : Path.Combine(root, relative);
            RequireRecoveryDirectory(folder);
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                if (++count > RenameEntryLimit) throw new InvalidDataException("Rename inventory limit.");
                string name = Path.GetFileName(path);
                string child = relative.Length == 0 ? name : relative + "/" + name;
                if (!seen.Add(child) || name.Any(char.IsControl) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                { blockers.Add(child); continue; }
                bool isDirectory = (File.GetAttributes(path) & FileAttributes.Directory) != 0;
                inventory.Add((isDirectory ? "D:" : "F:") + child);
                if (isDirectory)
                {
                    if (directories.Contains(child, StringComparer.Ordinal)) Walk(child); else blockers.Add(child);
                    continue;
                }
                bool isMetadata = child == "Project.forgeproj" || child == TileBrushStore.RelativePath || child == TileStampStore.RelativePath ||
                    (relative is "Scenes" or "Scenes/Archive" && ProjectResourceCatalog.IsSupported(ProjectResourceKind.Scene, name)) ||
                    (relative == "Scripts/Logic" && ProjectResourceCatalog.IsSupported(ProjectResourceKind.Graph, name)) ||
                    (relative == "Scripts/Recipes" && name.EndsWith(ProjectRecipeLibrary.Extension,StringComparison.Ordinal) &&
                        Guid.TryParseExact(name[..^ProjectRecipeLibrary.Extension.Length],"N",out Guid recipeId) &&
                        recipeId!=Guid.Empty && name==recipeId.ToString("N")+ProjectRecipeLibrary.Extension) ||
                    (relative == "Prefabs" && (ProjectResourceCatalog.IsSupported(ProjectResourceKind.Prefab, name) ||
                        name.Length > 37 && ProjectResourceCatalog.IsSupported(ProjectResourceKind.Prefab, name[..^37]) &&
                        IsPrefabBackupName(name[..^37], name)));
                if (isMetadata) { metadata.Add(child); continue; }
                bool knownAsset = relative switch
                {
                    "Assets/Sprites" => ProjectResourceCatalog.IsSupported(ProjectResourceKind.Sprite, name),
                    "Assets/Audio" => GraphCompiler.IsAudioAssetPath(child),
                    "Assets/Meshes" => ProjectMeshAssets.IsPath(child),
                    _ => false
                };
                if (!knownAsset && child != "README.md") blockers.Add(child);
            }
        }
        Walk("");
        return (metadata.Order(StringComparer.Ordinal).ToArray(), inventory.Order(StringComparer.Ordinal).ToArray(),
            blockers.Order(StringComparer.Ordinal).ToArray());
    }

    /// <summary>Inspect decoded strings, including unknown component properties, archive and backup metadata.
    /// A filename substring is conservatively considered a possible reference, even if it is only a label.</summary>
    private static bool RenameJsonMentions(JsonElement element, string sourceName, string destinationName)
    {
        bool Mentions(string text) => text.Contains(sourceName, StringComparison.OrdinalIgnoreCase) ||
            text.Contains(destinationName, StringComparison.OrdinalIgnoreCase);
        bool any = false;
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate metadata field.");
                    any |= Mentions(property.Name) | RenameJsonMentions(property.Value, sourceName, destinationName);
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray()) any |= RenameJsonMentions(item, sourceName, destinationName);
                break;
            case JsonValueKind.String: any = Mentions(element.GetString()!); break;
        }
        return any;
    }

    /// <summary>Hash a single bounded regular stream; do not rely on a separately obtained file size.</summary>
    private static async Task<string> ReadRenameRevisionAsync(string root, string path, long maximum)
    {
        RequireRegularRevisionFile(root, path);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, useAsync: true);
        long length = stream.Length;
        if (length < 1 || length > maximum) throw new InvalidDataException("Rename revision byte limit.");
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[8192];
        long read = 0;
        while (true)
        {
            int amount = await stream.ReadAsync(buffer).ConfigureAwait(false);
            if (amount == 0) break;
            if ((read += amount) > length) throw new IOException("Rename revision changed while reading.");
            sha.AppendData(buffer.AsSpan(0, amount));
        }
        if (read != length || stream.Length != length) throw new IOException("Rename revision changed while reading.");
        RequireRegularRevisionFile(root, path);
        return Convert.ToHexString(sha.GetHashAndReset());
    }

    /// <summary>Capture exact bytes under the bounded authoring scope, without reading unrelated asset contents.</summary>
    internal async Task<ResourceRenamePreview> InspectResourceRenameAsync(ForgeProjectManifest project, ForgeSceneManifest saved,
        string? savedRevision, ProjectResourceEntry entry, string stem)
    {
        string? destination = RenameDestination(entry, stem);
        ResourceRenamePreview Block(string key, string[]? details = null) =>
            new(entry.RelativePath, destination ?? "", [], [EditorLocalization.Get(key), .. (details ?? [])], null);
        if (destination is null) return Block("RenameInvalidName");
        string root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        try
        {
            if (OperatingSystem.IsWindows() && root.StartsWith(@"\\", StringComparison.Ordinal))
                return Block("RenameUnknownScope");
            RequireRecoveryDirectory(root);
            if (await ReadRenameRevisionAsync(root, project.ProjectFilePath, RenameMetadataLimit).ConfigureAwait(false) != project.SourceRevision ||
                await ReadRenameRevisionAsync(root, saved.SceneFilePath, RenameMetadataLimit).ConfigureAwait(false) != savedRevision)
                return Block("RenameChanged");
            var (metadata, inventory, blockers) = RenameInventory(root);
            if (blockers.Length != 0 || !metadata.Contains("Project.forgeproj", StringComparer.Ordinal) ||
                ProjectResourceCatalog.Scan(root).Incomplete)
                return Block("RenameUnknownScope", blockers.Take(40).ToArray());
            if (!inventory.Contains("F:" + entry.RelativePath, StringComparer.Ordinal) ||
                !ProjectResourceCatalog.IsAvailable(root, entry)) return Block("RenameUnavailable");
            if (inventory.Any(item => item[2..].Equals(destination, StringComparison.OrdinalIgnoreCase)))
                return Block("RenameExists");
            string source = Path.Combine(root, entry.RelativePath);
            RequireRegularRevisionFile(root, source);
            if (new FileInfo(source).Length is <= 0 or > RenameAssetLimit) return Block("RenameUnavailable");

            var references = new HashSet<string>(StringComparer.Ordinal);
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            void Append(string text) => digest.AppendData(Encoding.UTF8.GetBytes(text + "\0"));
            Append(project.ProjectId.ToString("D")); Append(entry.RelativePath); Append(destination);
            foreach (string item in inventory) Append(item);
            string sourceDigest = await ReadRenameRevisionAsync(root, source, RenameAssetLimit).ConfigureAwait(false);
            Append(sourceDigest);
            var revisions = new Dictionary<string, string>(StringComparer.Ordinal);
            long remaining = RenameMetadataLimit;
            foreach (string relative in metadata)
            {
                string path = Path.Combine(root, relative);
                RequireRegularRevisionFile(root, path);
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, useAsync: true);
                long length = stream.Length;
                if (length < 1 || length > remaining) return Block("RenameUnknownScope");
                remaining -= length;
                byte[] bytes = new byte[checked((int)length)];
                await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
                if (stream.ReadByte() != -1) return Block("RenameChanged");
                RequireRegularRevisionFile(root, path);
                string revision = Convert.ToHexString(SHA256.HashData(bytes));
                revisions.Add(relative, revision);
                Append(relative); Append(revision);
                using var document = JsonDocument.Parse(bytes);
                if (document.RootElement.ValueKind != JsonValueKind.Object) return Block("RenameUnknownScope", [relative]);
                if (RenameJsonMentions(document.RootElement, SceneCSharpBehaviour.TypeId, SceneCSharpBehaviour.TypeId))
                    return Block("RenameUnknownScope", [relative]);
                if (RenameJsonMentions(document.RootElement, Path.GetFileName(entry.RelativePath), Path.GetFileName(destination)))
                    references.Add(relative);
            }
            // Existing typed validators independently cover live and archived scene/prefab/graph semantics.
            _ = TileBrushStore.Read(root);
            _ = TileStampStore.Read(root);
            _ = await ReadArchivedSceneCatalogAsync(project).ConfigureAwait(false);
            foreach (string relative in metadata.Where(p => p.StartsWith("Prefabs/", StringComparison.Ordinal)))
                _ = await ReadPrefabDocumentAsync(Path.Combine(root, relative)).ConfigureAwait(false);
            var graphs = await InspectGraphDependenciesAsync(project, null).ConfigureAwait(false);
            if (graphs.Incomplete || graphs.Entries.Any(e => e.Status == AssetAuditStatus.MissingOrUnsafe))
                return Block("RenameUnknownScope");
            var audit = entry.Kind == ProjectResourceKind.Sprite
                ? await InspectSpriteAssetsAsync(project).ConfigureAwait(false)
                : await InspectAudioAssetsAsync(project).ConfigureAwait(false);
            var old = audit.SingleOrDefault(e => e.AssetPath.Equals(entry.RelativePath, StringComparison.OrdinalIgnoreCase));
            if (old is null || old.Status == AssetAuditStatus.MissingOrUnsafe) return Block("RenameUnavailable");
            foreach (var reference in old.References) references.Add(reference);
            foreach (var target in audit.Where(e => e.AssetPath.Equals(destination, StringComparison.OrdinalIgnoreCase)))
                foreach (var reference in target.References) references.Add(reference);
            // Reading metadata has not modified it; require the exact loaded project and scene revision again.
            if (await ReadRenameRevisionAsync(root, project.ProjectFilePath, RenameMetadataLimit).ConfigureAwait(false) != project.SourceRevision ||
                await ReadRenameRevisionAsync(root, saved.SceneFilePath, RenameMetadataLimit).ConfigureAwait(false) != savedRevision)
                return Block("RenameChanged");
            foreach (var (relative, revision) in revisions)
                if (await ReadRenameRevisionAsync(root, Path.Combine(root, relative), RenameMetadataLimit).ConfigureAwait(false) != revision)
                    return Block("RenameChanged");
            var after = RenameInventory(root);
            if (after.Blockers.Length != 0 || !inventory.SequenceEqual(after.Inventory)) return Block("RenameChanged");
            return new(entry.RelativePath, destination, references.Order(StringComparer.Ordinal).Take(100).ToArray(), [],
                Convert.ToHexString(digest.GetHashAndReset()), sourceDigest);
        }
        catch (ForgeWriteConflictException) { return Block("RenameChanged"); }
        catch (Exception error) when (IsInspectionInputError(error) || error is InvalidOperationException)
        { return Block("RenameUnknownScope"); }
    }

    /// <summary>Reinspect the whole bounded scope immediately before moving the exact file. No reference is rewritten.
    /// An ordinary no-overwrite move is not a cross-process transaction or guaranteed filesystem CAS.</summary>
    internal async Task<bool> ApplyResourceRenameAsync(ForgeProjectManifest project, ForgeSceneManifest saved,
        string? savedRevision, ProjectResourceEntry entry, string stem, ResourceRenamePreview preview, Func<Task<bool>>? stillCurrent = null)
    {
        if (!preview.CanRename) return false;
        var current = await InspectResourceRenameAsync(project, saved, savedRevision, entry, stem).ConfigureAwait(false);
        if (!current.CanRename || current.Source != preview.Source || current.Destination != preview.Destination ||
            current.Digest != preview.Digest) return false;
        if (stillCurrent is not null && !await stillCurrent().ConfigureAwait(false)) return false;
        string root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        string source = Path.Combine(root, current.Source), destination = Path.Combine(root, current.Destination);
        RequireRecoveryDirectory(Path.GetDirectoryName(source)!);
        RequireRegularRevisionFile(root, source);
        if (await ReadRenameRevisionAsync(root, source, RenameAssetLimit).ConfigureAwait(false) != current.SourceDigest) return false;
        var siblings = Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(destination)!).Take(RenameEntryLimit + 1).ToArray();
        if (siblings.Length > RenameEntryLimit || siblings.Any(p => Path.GetFileName(p).Equals(Path.GetFileName(destination), StringComparison.OrdinalIgnoreCase))) return false;
        File.Move(source, destination, overwrite: false);
        return true;
    }
}
