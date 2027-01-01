using System.Security.Cryptography;

namespace ProjectForge.Editor;

/// <summary>Bounded catalog summary; a missing digest denotes an unreadable or damaged source.</summary>
internal sealed record PrefabCatalogRow(string File,string Name,int Version,int Count,Guid Id,string? Digest,PrefabComponentCoverage[]? Coverage=null)
{
    public override string ToString()=>Name+" · "+File;
}
internal sealed record PrefabCatalogListing(PrefabCatalogRow[] Rows,bool Truncated);
/// <summary>Number of distinct authored objects carrying a known component, not a runtime capability guess.</summary>
internal sealed record PrefabComponentCoverage(string Type,int Count)
{
    internal static readonly string[] Types=["forge.sprite2d","forge.collider2d.box","forge.material2d","forge.sprite_animation2d",
        "forge.csharp_behaviour2d","forge.point_light2d","forge.particle_emitter2d","forge.sprite_region2d"];
    internal static PrefabComponentCoverage[] Read(ForgeSceneEntity[] entities)=>Types.Select(type=>new PrefabComponentCoverage(type,
        entities.Count(entity=>entity.Components.Any(component=>component.TypeId==type)))).Where(item=>item.Count>0).ToArray();
}
internal sealed record PrefabCatalogDependency(string Label,string? Path,string? Digest,bool Available);
internal sealed record PrefabCatalogPreview(PrefabCatalogRow Row,byte[] Bytes,ForgeSceneEntity[] Entities,
    PrefabCatalogDependency[] Dependencies,bool ValidRegions,bool CanLink)
{
    internal bool Available=>ValidRegions&&Dependencies.All(d=>d.Available);
}

public sealed partial class ProjectService
{
    /// <summary>Read direct saved sources only, bounded by entries, source count and aggregate JSON size.</summary>
    internal async Task<PrefabCatalogListing> ReadPrefabCatalogAsync(ForgeProjectManifest project)
    {
        const int fileLimit=256;const long byteLimit=16L*1024*1024;
        string folder=PrefabDirectory(project,false);
        if(!Directory.Exists(folder))return new([],false);
        var entries=Directory.EnumerateFileSystemEntries(folder).Take(4097).ToArray();
        var files=entries.Take(4096).Where(path=>string.Equals(Path.GetExtension(path),PrefabExtension,StringComparison.OrdinalIgnoreCase)&&
            (File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Directory))==0).Select(Path.GetFileName).OfType<string>()
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        bool truncated=entries.Length>4096||files.Length>fileLimit;
        var rows=new List<PrefabCatalogRow>();long remaining=byteLimit;
        foreach(string file in files.Take(fileLimit))
        {
            try
            {
                long length=new FileInfo(Path.Combine(folder,file)).Length;
                if(length>remaining){truncated=true;break;}
                remaining-=Math.Max(0,length);
                var source=await ReadPrefabSourceAsync(project,file).ConfigureAwait(false);
                remaining+=length-source.Bytes.LongLength;
                if(remaining<0){truncated=true;break;}
                var manifest=source.Manifest;
                var entities=manifest.OrderedEntities();
                rows.Add(new(file,manifest.Name,manifest.SchemaVersion,entities.Length,manifest.PrefabId,Digest(source.Bytes),PrefabComponentCoverage.Read(entities)));
            }
            catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
            {rows.Add(new(file,Path.GetFileNameWithoutExtension(file),0,0,Guid.Empty,null));}
        }
        return new(rows.ToArray(),truncated);
    }

    /// <summary>Read the selected exact source revision and current project-local dependencies; do not instantiate scene objects.</summary>
    internal async Task<PrefabCatalogPreview> ReadPrefabCatalogPreviewAsync(ForgeProjectManifest project,PrefabCatalogRow row)
    {
        var source=await ReadPrefabSourceAsync(project,row.File).ConfigureAwait(false);
        if(row.Digest is null||source.Manifest.PrefabId!=row.Id||Digest(source.Bytes)!=row.Digest)
            throw new InvalidDataException(EditorLocalization.Get("PrefabCatalogStale"));
        var entities=source.Manifest.OrderedEntities();
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var dependencies=new List<PrefabCatalogDependency>();
        foreach(Guid id in entities.Select(SceneMaterials.Read).OfType<Guid>().Distinct())
        {
            var material=project.Materials.FirstOrDefault(m=>m.Id==id);
            dependencies.Add(new((material?.Name??EditorLocalization.Get("PrefabMaterialMissing"))+" · "+id.ToString("D"),null,null,material is not null));
        }
        var paths=entities.SelectMany(entity=>SceneAnimationLibrary.AllFrames(entity).Select(path=>(string?)path).Append(ForgeSceneSprite2D.ReadAssetPath(entity)))
            .OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        long remaining=64L*1024*1024;
        foreach(string path in paths.Take(32))
        {
            string? digest=null;
            try{digest=await ReviewPrefabCatalogAssetAsync(directory,path,remaining).ConfigureAwait(false);}
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException){}
            if(digest is not null&&ProjectSpritePath.Resolve(directory,path) is {} full)
                remaining-=new FileInfo(full).Length;
            dependencies.Add(new(path,path,digest,digest is not null));
        }
        if(paths.Length>32)dependencies.Add(new(EditorLocalization.Get("PrefabCatalogAssetLimit"),null,null,false));
        bool rectangles=paths.Length<=32&&!SceneSpriteRegion.InvalidAssets(directory,entities).Any();
        var resolved=SceneMaterials.ResolvePrefabEntities(entities,project.Materials,preview:true);
        bool canLink=false;
        if(source.Manifest.SchemaVersion==1)
        {
            try
            {
                var linked=await ResolvePrefabSourcesAsync(project,new HashSet<Guid>{source.Manifest.PrefabId}).ConfigureAwait(false);
                canLink=linked[source.Manifest.PrefabId].Bytes.AsSpan().SequenceEqual(source.Bytes);
            }
            catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException){}
        }
        return new(row,source.Bytes,resolved,dependencies.ToArray(),rectangles,canLink);
    }

    /// <summary>Recheck reviewed source, and when placing, every sprite byte revision and linked identity.</summary>
    internal async Task ConfirmPrefabCatalogPreviewAsync(ForgeProjectManifest project,PrefabCatalogPreview review,bool placement)
    {
        var source=await ReadPrefabSourceAsync(project,review.Row.File).ConfigureAwait(false);
        if(source.Manifest.PrefabId!=review.Row.Id||!source.Bytes.AsSpan().SequenceEqual(review.Bytes))
            throw new InvalidDataException(EditorLocalization.Get("PrefabCatalogStale"));
        if(!placement)return;
        if(!review.Available)throw new InvalidDataException(EditorLocalization.Get("PrefabCatalogDependenciesInvalid"));
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;long remaining=64L*1024*1024;
        foreach(var dependency in review.Dependencies.Where(d=>d.Path is not null))
        {
            string? digest=await ReviewPrefabCatalogAssetAsync(directory,dependency.Path!,remaining).ConfigureAwait(false);
            if(digest is null||digest!=dependency.Digest)throw new InvalidDataException(EditorLocalization.Get("PrefabCatalogStale"));
            if(ProjectSpritePath.Resolve(directory,dependency.Path!) is not {} full)throw new InvalidDataException(EditorLocalization.Get("PrefabCatalogStale"));
            remaining-=new FileInfo(full).Length;
        }
    }

    /// <summary>Hash a direct validated asset through bounded reads, never following redirected paths.</summary>
    private static async Task<string?> ReviewPrefabCatalogAssetAsync(string directory,string relative,long remaining)
    {
        if(ProjectSpritePath.Resolve(directory,relative) is not {} path)return null;
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        long length=stream.Length;
        if(length<=0||length>remaining||length>64L*1024*1024)return null;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer=new byte[65536];long unread=length;
        while(unread>0)
        {
            int read=await stream.ReadAsync(buffer.AsMemory(0,(int)Math.Min(unread,buffer.Length))).ConfigureAwait(false);
            if(read==0)return null;
            hash.AppendData(buffer,0,read);unread-=read;
        }
        if(stream.ReadByte()!=-1||ProjectSpritePath.Resolve(directory,relative)!=path)return null;
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    private static string Digest(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
}
