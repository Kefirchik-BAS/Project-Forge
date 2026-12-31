using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>A reusable authoring-only layer pattern. Destination layer and hole policy are defaults, not hidden map edits.</summary>
internal sealed record TileStampPreset(
    [property:JsonRequired] string Name,
    [property:JsonRequired] int CellSize,
    [property:JsonRequired] int Layer,
    [property:JsonRequired] bool Holes,
    [property:JsonRequired] int Width,
    [property:JsonRequired] int Height,
    [property:JsonRequired] TileCell[] Tiles,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool AllLayers=false)
{
    internal TileMapStamp ToStamp() => new(Width, Height, Array.AsReadOnly(Tiles.ToArray()),AllLayers);
    public override string ToString() => Name;
}

internal sealed record TileStampSnapshot(IReadOnlyList<TileStampPreset> Presets, string? Digest);
internal sealed record TileStampAssetRevision(string Path, string Digest, PixelSize Size);

/// <summary>Strict, bounded, project-local stamp catalog and exact reviewed sprite revisions.</summary>
internal static class TileStampStore
{
    internal const string RelativePath = "Settings/TileStamps.json";
    internal const int Limit = 32, MaxName = 48, MaxBytes = 2 * 1024 * 1024, MaxAssets = 32;
    private const long AssetByteBudget = 64L * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 10, WriteIndented = true
    };
    private sealed record Catalog([property:JsonRequired] int Version, [property:JsonRequired] TileStampPreset[] Presets);

    /// <summary>Read exact bytes; invalid, future or redirected catalogs must never be silently replaced.</summary>
    internal static TileStampSnapshot Read(string directory)
    {
        var path = SafePath(directory, false);
        if (!Exists(path)) return new(Array.AsReadOnly(Array.Empty<TileStampPreset>()), null);
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is <1 or >MaxBytes) throw Invalid();
            var bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw Changed();
            _ = SafePath(directory, false);
            var catalog = JsonSerializer.Deserialize<Catalog>(bytes, Options);
            if (catalog is null || catalog.Version is not (1 or 2) || catalog.Presets is null) throw Invalid();
            Validate(catalog.Presets);
            if(catalog.Version==1&&catalog.Presets.Any(p=>p.AllLayers))throw Invalid();
            return new(Array.AsReadOnly(catalog.Presets), Digest(bytes));
        }
        catch (JsonException error) { throw new InvalidDataException(EditorLocalization.Get("TileStampCatalogInvalid"), error); }
    }

    /// <summary>Add only a new name to the exact current catalog; no existing named preset can be overwritten.</summary>
    internal static TileStampSnapshot Append(string directory, TileStampSnapshot expected, TileStampPreset preset)
    {
        var current = Read(directory);
        if (current.Digest != expected.Digest) throw Changed();
        if (current.Presets.Any(p => string.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(EditorLocalization.Get("TileStampDuplicate"));
        var copy=current.Presets.Append(preset).Take(Limit+1).ToArray();
        return Publish(directory,expected,copy);
    }

    /// <summary>Rename only the exact existing entry in the reviewed catalog; map cells and assets are not touched.</summary>
    internal static TileStampSnapshot Rename(string directory,TileStampSnapshot expected,string oldName,string newName)
    {
        var current=Read(directory);
        if(current.Digest!=expected.Digest)throw Changed();
        if(!current.Presets.Any(p=>p.Name==oldName))throw Changed();
        if(oldName==newName)return current;
        if(current.Presets.Any(p=>p.Name!=oldName&&string.Equals(p.Name,newName,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(EditorLocalization.Get("TileStampDuplicate"));
        var copy=current.Presets.Select(p=>p.Name==oldName?p with{Name=newName}:p).ToArray();
        return Publish(directory,expected,copy);
    }

    /// <summary>Remove only the named catalog entry; textures, copied stamps and placed cells remain independent.</summary>
    internal static TileStampSnapshot Remove(string directory,TileStampSnapshot expected,string name)
    {
        var current=Read(directory);
        if(current.Digest!=expected.Digest||!current.Presets.Any(p=>p.Name==name))throw Changed();
        return Publish(directory,expected,current.Presets.Where(p=>p.Name!=name).ToArray());
    }

    /// <summary>Validate and atomically replace exactly the reviewed catalog revision.</summary>
    private static TileStampSnapshot Publish(string directory,TileStampSnapshot expected,TileStampPreset[] copy)
    {
        Validate(copy);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Catalog(copy.Any(p=>p.AllLayers)?2:1, copy), Options);
        if (bytes.Length > MaxBytes) throw Invalid();
        var path = SafePath(directory, true);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(true); }
            if (Read(directory).Digest != expected.Digest) throw Changed();
            _ = SafePath(directory, false);
            if (expected.Digest is null) ProjectForge.Gameplay.AtomicFilePublication.MoveNoReplace(temporary, path);
            else File.Move(temporary, path, overwrite: true);
            return new(Array.AsReadOnly(copy), Digest(bytes));
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    /// <summary>Validate names, relative coordinates, layer, exact project paths and atlas metadata before persistence.</summary>
    private static void Validate(TileStampPreset[] presets)
    {
        if (presets.Length > Limit || presets.Any(p => p is null || string.IsNullOrWhiteSpace(p.Name) ||
            p.Name.Length > MaxName || p.Name != p.Name.Trim() || p.Name.Any(char.IsControl) ||
            p.CellSize is <SceneTileMap.MinCellSize or >SceneTileMap.MaxCellSize ||
            p.Layer is <0 or >=SceneTileMap.LayerCount || p.AllLayers&&p.Layer!=0 || p.Tiles is null ||
            !p.ToStamp().Fits((0,0), p.CellSize) || p.Tiles.Any(t => t.AssetPath.Contains('\\') || t.AssetPath.Any(char.IsControl)) ||
            p.Tiles.Select(t => t.AssetPath).Distinct(StringComparer.OrdinalIgnoreCase).Count() > MaxAssets ||
            p.Tiles.Select(t => t.AssetPath).Distinct(StringComparer.Ordinal).Count() !=
                p.Tiles.Select(t => t.AssetPath).Distinct(StringComparer.OrdinalIgnoreCase).Count()) ||
            presets.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != presets.Length)
            throw Invalid();
    }

    /// <summary>Review the exact current bytes for every distinct image, including terrain's complete atlas dimensions.</summary>
    internal static TileStampAssetRevision[] ReviewAssets(string directory, TileStampPreset preset)
    {
        Validate([preset]);
        var revisions = new List<TileStampAssetRevision>();
        long remaining = AssetByteBudget;
        foreach (var group in preset.Tiles.GroupBy(t => t.AssetPath, StringComparer.Ordinal))
        {
            string path = ProjectSpritePath.Resolve(directory, group.Key) ?? throw SourceError(group.Key);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length <= 0 || stream.Length > remaining) throw SourceError(group.Key);
            var bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1 || ProjectSpritePath.Resolve(directory, group.Key) != path) throw SourceError(group.Key);
            remaining -= bytes.Length;
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);
            if (codec is null) throw SourceError(group.Key);
            var size = new PixelSize(codec.Info.Width, codec.Info.Height);
            if (size.Width is <1 or >8192 || size.Height is <1 or >8192 ||
                (long)size.Width * size.Height > 64_000_000 ||
                group.Any(t => t.Region.HasValue && !TileAutoTerrain.Fits(t, size))) throw SourceError(group.Key);
            revisions.Add(new(group.Key, Digest(bytes), size));
        }
        return revisions.ToArray();
    }

    /// <summary>Report-only source header and crop validation for the project inspection, without pixel decoding.</summary>
    internal static bool SourceAvailable(string directory,string asset,IEnumerable<TileCell> tiles)
    {
        if(ProjectSpritePath.Resolve(directory,asset) is not { } path)return false;
        try
        {
            if(new FileInfo(path).Length is <1 or >AssetByteBudget)return false;
            using var codec=SKCodec.Create(path);
            if(codec is null)return false;
            var size=new PixelSize(codec.Info.Width,codec.Info.Height);
            return size.Width is >0 and <=8192&&size.Height is >0 and <=8192&&
                (long)size.Width*size.Height<=64_000_000&&tiles.All(t=>!t.Region.HasValue||TileAutoTerrain.Fits(t,size));
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {return false;}
    }

    /// <summary>Validate the same reviewed sprite revisions again before an authored stamp placement.</summary>
    internal static void ConfirmAssets(string directory, TileStampAssetRevision[] expected)
    {
        long remaining = AssetByteBudget;
        foreach (var revision in expected)
        {
            var path = ProjectSpritePath.Resolve(directory, revision.Path) ?? throw SourceError(revision.Path);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length <= 0 || stream.Length > remaining) throw SourceError(revision.Path);
            long length = stream.Length, unread = length;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[64 * 1024];
            while (unread > 0)
            {
                int count = stream.Read(buffer, 0, (int)Math.Min(unread, buffer.Length));
                if (count == 0) throw SourceError(revision.Path);
                hash.AppendData(buffer, 0, count);
                unread -= count;
            }
            string digest = Convert.ToHexString(hash.GetHashAndReset());
            if (stream.ReadByte() != -1 || stream.Length != length ||
                ProjectSpritePath.Resolve(directory, revision.Path) != path || digest != revision.Digest)
                throw SourceError(revision.Path);
            remaining -= length;
        }
    }

    /// <summary>Never follow a redirected root, settings directory or catalog file.</summary>
    private static string SafePath(string directory, bool create)
    {
        var root = Path.GetFullPath(directory);
        RequireDirectory(root);
        var settings = Path.Combine(root, "Settings");
        if (Exists(settings)) RequireDirectory(settings);
        else if (create) { Directory.CreateDirectory(settings); RequireDirectory(settings); }
        var path = Path.Combine(settings, "TileStamps.json");
        if (Exists(path) && (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) throw Invalid();
        return path;
    }

    private static bool Exists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static void RequireDirectory(string path)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.Directory) == 0 || (attributes & FileAttributes.ReparsePoint) != 0) throw Invalid();
    }

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static InvalidDataException Invalid() => new(EditorLocalization.Get("TileStampCatalogInvalid"));
    private static InvalidDataException Changed() => new(EditorLocalization.Get("TileStampCatalogChanged"));
    private static InvalidDataException SourceError(string path) => new(EditorLocalization.Get("TileStampSourceInvalid") + " " + path);
}
