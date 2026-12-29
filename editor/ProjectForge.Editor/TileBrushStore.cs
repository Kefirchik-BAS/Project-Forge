using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>A reusable authoring brush, independent of any particular scene or map history.</summary>
internal sealed record TileBrushPreset(
    [property:JsonRequired] string Name,
    [property:JsonRequired] string AssetPath,
    [property:JsonRequired] bool Solid,
    [property:JsonRequired] int Layer,
    TileSourceRect? Region=null,
    TileOrientation Orientation=default)
{
    public override string ToString()=>Name;
}

/// <summary>Exact catalog snapshot, used to reject overwriting an externally changed file.</summary>
internal sealed record TileBrushSnapshot(IReadOnlyList<TileBrushPreset> Brushes,string? Digest);

/// <summary>Bounded, versioned project-local editor settings. Never writes scene or runtime files.</summary>
internal static class TileBrushStore
{
    internal const string RelativePath="Settings/TileBrushes.json";
    internal const int Limit=32,MaxName=48,MaxBytes=128*1024;
    private static readonly JsonSerializerOptions Options=new()
    {
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        MaxDepth=8,WriteIndented=true
    };
    private sealed record Catalog([property:JsonRequired] int Version,[property:JsonRequired] TileBrushPreset[] Brushes);

    /// <summary>Read a bounded snapshot; absent catalog is empty, malformed data is never silently replaced.</summary>
    internal static TileBrushSnapshot Read(string directory)
    {
        var path=SafePath(directory,false);
        if(!Exists(path)) return new(Array.AsReadOnly(Array.Empty<TileBrushPreset>()),null);
        try
        {
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(stream.Length is <1 or >MaxBytes) throw Invalid();
            var bytes=new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            if(stream.ReadByte()!=-1) throw Changed();
            var catalog=JsonSerializer.Deserialize<Catalog>(bytes,Options);
            if(catalog is null||catalog.Version!=1||catalog.Brushes is null) throw Invalid();
            Validate(catalog.Brushes);
            return new(Array.AsReadOnly(catalog.Brushes),Digest(bytes));
        }
        catch(JsonException error){throw new InvalidDataException(EditorLocalization.Get("TileBrushCatalogInvalid"),error);}
    }

    /// <summary>Validate, write a sibling temporary file and publish only against the expected snapshot.</summary>
    internal static TileBrushSnapshot Save(string directory,TileBrushSnapshot expected,IEnumerable<TileBrushPreset> brushes)
    {
        var copy=brushes.Take(Limit+1).ToArray();
        Validate(copy);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new Catalog(1,copy),Options);
        if(bytes.Length>MaxBytes) throw Invalid();
        if(Read(directory).Digest!=expected.Digest) throw Changed();
        var path=SafePath(directory,true);
        var temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {stream.Write(bytes);stream.Flush(true);}
            if(Read(directory).Digest!=expected.Digest) throw Changed();
            _=SafePath(directory,false);
            if(expected.Digest is null) ProjectForge.Gameplay.AtomicFilePublication.MoveNoReplace(temporary,path);
            else File.Move(temporary,path,overwrite:true);
            return new(Array.AsReadOnly(copy),Digest(bytes));
        }
        finally {if(File.Exists(temporary)) File.Delete(temporary);}
    }

    /// <summary>Reject invalid names, paths, coordinates, layers, and duplicate identity before persistence.</summary>
    private static void Validate(TileBrushPreset[] brushes)
    {
        if(brushes.Length>Limit||brushes.Any(b=>b is null||string.IsNullOrWhiteSpace(b.Name)||
            b.Name.Length>MaxName||b.Name!=b.Name.Trim()||b.Name.Any(char.IsControl)||
            b.AssetPath is null||b.AssetPath.Length>1024||b.AssetPath.Contains('\\')||b.AssetPath.Contains('\0')||
            !ForgeSceneSprite2D.IsValidAssetPath(b.AssetPath)||b.Layer is <0 or >=SceneTileMap.LayerCount||
            b.Region is {IsValid:false}||!b.Orientation.IsValid)||
            brushes.Select(b=>b.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=brushes.Length) throw Invalid();
    }

    /// <summary>Check the existing source and region without decoding full image pixels.</summary>
    internal static bool SourceAvailable(string directory,TileBrushPreset brush)
    {
        var path=ProjectSpritePath.Resolve(directory,brush.AssetPath);
        if(path is null) return false;
        try
        {
            var info=new FileInfo(path);
            if(info.Length is <1 or >64L*1024*1024) return false;
            using var codec=SKCodec.Create(path);
            if(codec is null) return false;
            var size=new PixelSize(codec.Info.Width,codec.Info.Height);
            return size.Width is >0 and <=8192&&size.Height is >0 and <=8192&&
                (long)size.Width*size.Height<=64_000_000&&(!brush.Region.HasValue||brush.Region.Value.Fits(size));
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {return false;}
    }

    /// <summary>Never follow a redirected root, settings directory or catalog file.</summary>
    private static string SafePath(string directory,bool create)
    {
        var root=Path.GetFullPath(directory);
        RequireDirectory(root);
        var settings=Path.Combine(root,"Settings");
        if(Exists(settings)) RequireDirectory(settings);
        else if(create){Directory.CreateDirectory(settings);RequireDirectory(settings);}
        var path=Path.Combine(settings,"TileBrushes.json");
        if(Exists(path)&&(File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
            throw Invalid();
        return path;
    }

    /// <summary>Attribute-based existence also catches dangling redirected paths.</summary>
    private static bool Exists(string path)
    {
        try{_=File.GetAttributes(path);return true;}
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
    }

    private static void RequireDirectory(string path)
    {
        var attributes=File.GetAttributes(path);
        if((attributes&FileAttributes.Directory)==0||(attributes&FileAttributes.ReparsePoint)!=0) throw Invalid();
    }

    private static string Digest(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    private static InvalidDataException Invalid()=>new(EditorLocalization.Get("TileBrushCatalogInvalid"));
    private static InvalidDataException Changed()=>new(EditorLocalization.Get("TileBrushCatalogChanged"));
}
