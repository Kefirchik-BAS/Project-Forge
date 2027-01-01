using System.Text;
using System.Security.Cryptography;

using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>One selected file's import result; failures leave the original and existing library entries untouched.</summary>
internal sealed record SpriteImportEntry(string SourceName, string? AssetPath, bool Reused, string? Error);

/// <summary>Bounded, non-overwriting project-local image import independent of scene history.</summary>
internal static class SpriteLibraryImporter
{
    internal const int MaxFiles = 128;
    internal const long MaxFileBytes = 32L * 1024 * 1024;
    internal const long MaxBatchBytes = 512L * 1024 * 1024;

    /// <summary>Read-only image bytes retained independently of the external source after review.</summary>
    internal sealed class ReviewedSprite
    {
        private readonly byte[] _encoded;
        internal string SourcePath { get; }
        internal string Name { get; }
        internal string Digest { get; }

        internal ReviewedSprite(string sourcePath, string name, byte[] encoded)
        {
            SourcePath=sourcePath;Name=name;_encoded=encoded;
            Digest=Convert.ToHexString(SHA256.HashData(encoded));
        }

        /// <summary>Decode the exact approved snapshot without reopening its original file.</summary>
        internal Avalonia.Media.Imaging.Bitmap CreatePreview()=>SpriteImageValidation.DecodeBoundedBitmap(_encoded);

        /// <summary>Write the exact approved bytes, leaving the snapshot inaccessible to callers.</summary>
        internal void Write(Stream output)=>output.Write(_encoded);
    }

    /// <summary>Validate an external source without creating or changing any project directory or file.</summary>
    internal static ReviewedSprite PrepareReviewed(string sourcePath)
    {
        var full=Path.GetFullPath(sourcePath);
        var name=Path.GetFileName(full);
        if(!ValidName(name))throw new InvalidDataException("Unsupported image filename.");
        var source=new FileInfo(full);
        if(!source.Exists||(source.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("Image must be a regular, nonempty file of at most 32 MB.");
        var encoded=SpriteImageValidation.ReadBoundedEncoded(full,MaxFileBytes);
        SpriteImageValidation.ValidateEncoded(encoded,MaxFileBytes,Path.GetExtension(name));
        return new ReviewedSprite(full,name,encoded);
    }

    /// <summary>Import only the reviewed bytes after explicit confirmation; never overwrite existing assets.</summary>
    internal static SpriteImportEntry PublishReviewed(string projectDirectory,ReviewedSprite reviewed)
    {
        var root=Path.GetFullPath(projectDirectory);
        var directory=PrepareDirectory(root);
        var name=reviewed.Name;
        if(!ValidName(name))throw new InvalidDataException("Unsupported image filename.");
        var comparison=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        // A selected original that already belongs to this project may only be reused if it still matches.
        if(string.Equals(Path.GetDirectoryName(reviewed.SourcePath),directory,comparison))
        {
            var asset="Assets/Sprites/"+name;
            var existing=ProjectSpritePath.Resolve(root,asset)??throw new InvalidDataException("The existing project sprite is unavailable.");
            var current=SpriteImageValidation.ReadBoundedEncoded(existing,MaxFileBytes);
            if(Convert.ToHexString(SHA256.HashData(current))!=reviewed.Digest)
                throw new InvalidDataException("The existing project sprite changed after review.");
            return new(name,asset,true,null);
        }
        var used=Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName)
            .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stage=Path.Combine(directory,$".forge-import-{Guid.NewGuid():N}.tmp");
        bool ownsStage=false;
        try
        {
            using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {ownsStage=true;reviewed.Write(output);}
            PrepareDirectory(root);
            var destination=UniqueName(directory,name,used);
            AtomicFilePublication.MoveNoReplace(stage,Path.Combine(directory,destination));
            ownsStage=false;
            return new(name,"Assets/Sprites/"+destination,false,null);
        }
        finally
        {
            if(ownsStage)
            {
                try{PrepareDirectory(root);File.Delete(stage);}
                catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidDataException){}
            }
        }
    }

    /// <summary>Validates selection size and imports each valid image atomically, reporting individual failures.</summary>
    internal static SpriteImportEntry[] Import(string projectDirectory, IReadOnlyList<string> sourcePaths)
    {
        if (sourcePaths.Count is < 1 or > MaxFiles)
            throw new InvalidDataException($"Choose 1–{MaxFiles} sprite images.");
        var root = Path.GetFullPath(projectDirectory);
        var directory = PrepareDirectory(root);
        var comparison = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var seen = new HashSet<string>(comparison);
        var used = Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName)
            .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new List<SpriteImportEntry>(sourcePaths.Count);
        long total = 0;
        foreach (var sourcePath in sourcePaths)
        {
            var name = Path.GetFileName(sourcePath) ?? "";
            string? stage = null;
            var ownsStage = false;
            try
            {
                var full = Path.GetFullPath(sourcePath);
                if (!seen.Add(full)) throw new InvalidDataException("This source was already selected.");
                if (!ValidName(name)) throw new InvalidDataException("Unsupported image filename.");
                var source = new FileInfo(full);
                if (!source.Exists || (source.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    source.Length is <= 0 or > MaxFileBytes)
                    throw new InvalidDataException("Image must be a regular, nonempty file of at most 32 MB.");
                var length = source.Length;
                if (total > MaxBatchBytes - length)
                    throw new InvalidDataException("The selected batch exceeds 512 MB.");
                total += length;

                // Reuse a selected original already in the direct, non-redirected project sprite folder.
                if (comparison.Equals(Path.GetDirectoryName(full), directory))
                {
                    if (ProjectSpritePath.Resolve(root, "Assets/Sprites/" + name) is null)
                        throw new InvalidDataException("The existing project sprite is unavailable.");
                    SpriteImageValidation.Validate(full, MaxFileBytes, Path.GetExtension(name));
                    result.Add(new(name, "Assets/Sprites/" + name, true, null));
                    continue;
                }

                // Stage beside the final asset. Invalid files are never visible as library PNG/JPEG entries.
                PrepareDirectory(root);
                stage = Path.Combine(directory, $".forge-import-{Guid.NewGuid():N}.tmp");
                using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    ownsStage = true;
                    CopyBounded(full, output, length);
                }
                SpriteImageValidation.Validate(stage, MaxFileBytes, Path.GetExtension(name));
                PrepareDirectory(root);
                var destination = UniqueName(directory, name, used);
                AtomicFilePublication.MoveNoReplace(stage, Path.Combine(directory, destination));
                stage = null;
                used.Add(destination);
                result.Add(new(name, "Assets/Sprites/" + destination, false, null));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                InvalidDataException or ArgumentException or NotSupportedException)
            {
                result.Add(new(name, null, false, error.Message));
            }
            finally
            {
                // Remove only this operation's temporary file, and never follow a replaced directory.
                if (ownsStage && stage is not null)
                {
                    try { PrepareDirectory(root); File.Delete(stage); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { }
                }
            }
        }
        return result.ToArray();
    }

    /// <summary>Checks every destination segment before creation and publication.</summary>
    private static string PrepareDirectory(string root)
    {
        if (!Directory.Exists(root) || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Project directory is unavailable or redirected.");
        var directory = root;
        foreach (var segment in new[] { "Assets", "Sprites" })
        {
            directory = Path.Combine(directory, segment);
            if (Path.Exists(directory) && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Sprite directory is redirected.");
            Directory.CreateDirectory(directory);
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Sprite directory is redirected.");
        }
        return directory;
    }

    /// <summary>Rejects unsafe or nonportable filenames and unsupported extensions.</summary>
    private static bool ValidName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || Encoding.UTF8.GetByteCount(name) > 180 ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.IndexOfAny(['\\', '/', ':', '<', '>', '"', '|', '?', '*']) >= 0 ||
            name.EndsWith('.') || name.EndsWith(' ') ||
            !ForgeSceneSprite2D.IsValidAssetPath("Assets/Sprites/" + name))
            return false;
        var stem = name.Split('.')[0].ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL") &&
            !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] is >= '1' and <= '9');
    }

    /// <summary>Never overwrites existing files, including names differing only in case.</summary>
    private static string UniqueName(string directory, string name, HashSet<string> used)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        for (var index = 0; index < 10000; index++)
        {
            var candidate = index == 0 ? name : $"{stem}_{index}{extension}";
            if (!used.Contains(candidate) && !Path.Exists(Path.Combine(directory, candidate))) return candidate;
        }
        throw new IOException("A unique sprite filename could not be generated.");
    }

    /// <summary>Copies exactly the inspected number of bytes, aborting changed or oversized inputs.</summary>
    private static void CopyBounded(string source, Stream output, long length)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length != length) throw new IOException("Source size changed during import.");
        var buffer = new byte[64 * 1024];
        long total = 0;
        int read;
        while ((read = input.Read(buffer)) != 0)
        {
            if (total > length - read) throw new IOException("Source size changed during import.");
            output.Write(buffer, 0, read);
            total += read;
        }
        if (total != length) throw new IOException("Source size changed during import.");
    }

}
