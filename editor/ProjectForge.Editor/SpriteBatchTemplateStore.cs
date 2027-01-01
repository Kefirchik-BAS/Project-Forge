using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectForge.Editor;

/// <summary>A reusable sprite basket and formation. Position and live file metadata are never persisted.</summary>
internal sealed record SpriteBatchTemplate(
    [property:JsonRequired] Guid Id,[property:JsonRequired] string Name,[property:JsonRequired] string[] Paths,
    [property:JsonRequired] int Columns,[property:JsonRequired] int Gap,[property:JsonRequired] bool Collider,
    [property:JsonRequired] SpriteBatchMode Mode,[property:JsonRequired] double Radius,[property:JsonRequired] double StartDegrees,
    [property:JsonRequired] double ArcDegrees,[property:JsonRequired] int Repeat)
{
    internal static SpriteBatchTemplate FromRequest(string name,SpriteBatchRequest request)=>new(Guid.NewGuid(),name,
        request.Entries.Select(e=>e.RelativePath).ToArray(),request.Columns,request.Gap,request.Collider,request.Mode,
        request.Radius,request.StartDegrees,request.ArcDegrees,request.Repeat);

    internal SpriteBatchRequest Request(ProjectResourceEntry[] entries,double x,double y)=>
        new(entries,Columns,Gap,x,y,Collider,Mode,Radius,StartDegrees,ArcDegrees,Repeat);

    /// <summary>Never substitute a same-name or case-insensitive match for a missing exact sprite.</summary>
    internal ProjectResourceEntry[]? Resolve(ProjectResourceEntry[] catalog)
    {
        if(!SpriteBatchTemplateStore.Valid(this))return null;
        var entries=new List<ProjectResourceEntry>(Paths.Length);
        foreach(string path in Paths)
        {
            var matches=catalog.Where(e=>e.Kind==ProjectResourceKind.Sprite&&e.RelativePath==path).Take(2).ToArray();
            if(matches.Length!=1)return null;
            entries.Add(matches[0]);
        }
        return entries.ToArray();
    }
    public override string ToString()=>Name;
}
internal sealed record SpriteBatchTemplateSnapshot(IReadOnlyList<SpriteBatchTemplate> Items,string? Digest);

/// <summary>Local reusable sprite order and formation, keyed by project UUID, separate from authored scene history.</summary>
internal sealed class SpriteBatchTemplateStore
{
    internal const int TotalLimit=32,MaxName=48;
    private const int MaxBytes = 4 * 1024 * 1024;
    private readonly string _directory;
    private readonly Guid _projectId;
    private static readonly JsonSerializerOptions Options = new()
    { MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, WriteIndented = true };
    private sealed record Document([property:JsonRequired] int Version,
        [property:JsonRequired] Guid ProjectId, [property:JsonRequired] SpriteBatchTemplate[] Items);

    internal SpriteBatchTemplateStore(string directory, Guid projectId)
    {
        if(projectId==Guid.Empty)throw Invalid();
        _projectId=projectId;_directory=Path.GetFullPath(directory);
    }

    /// <summary>Use the same application data area as editor profiles; the project itself receives no settings file.</summary>
    internal static SpriteBatchTemplateStore ForProject(Guid projectId)
    {
        string profile=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if(string.IsNullOrWhiteSpace(profile)||!Path.IsPathFullyQualified(profile))throw Invalid();
        return new(Path.Combine(profile,"ProjectForge","SpriteBatchTemplates"),projectId);
    }

    /// <summary>Validate only the saved direct paths and formation; current assets are resolved separately.</summary>
    internal static bool Valid(SpriteBatchTemplate template)=>
        template.Id!=Guid.Empty&&template.Name is not null&&ValidName(template.Name)==template.Name&&
        template.Paths is {Length:>=1 and <=SpriteBatchLayout.Limit}&&template.Paths.All(ValidPath)&&
        SpriteBatchLayout.Valid(template.Request(template.Paths.Select(path=>new ProjectResourceEntry(
            ProjectResourceKind.Sprite,Path.GetFileName(path),path)).ToArray(),0,0));

    private static bool ValidPath(string? path)=>path is {Length:>15 and <=512}&&path.StartsWith("Assets/Sprites/",StringComparison.Ordinal)&&
        ProjectResourceCatalog.IsSupported(ProjectResourceKind.Sprite,path[15..]);

    internal static string? ValidName(string? name)
    {
        string? value=name?.Trim();
        return value is {Length:>0 and <=MaxName}&&!value.Any(char.IsControl)?value:null;
    }

    /// <summary>Read the current exact local revision. Missing storage is empty; bad data is not overwritten.</summary>
    internal SpriteBatchTemplateSnapshot Read()
    {
        string file=SafePath(false);
        if(!Exists(file))return new(Array.AsReadOnly(Array.Empty<SpriteBatchTemplate>()),null);
        try
        {
            using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(stream.Length is <1 or >MaxBytes)throw Invalid();
            byte[] data=new byte[checked((int)stream.Length)];
            stream.ReadExactly(data);
            if(stream.ReadByte()!=-1)throw Changed();
            _=SafePath(false);
            var document=JsonSerializer.Deserialize<Document>(data,Options);
            if(document is null||document.Version!=1||document.ProjectId!=_projectId||document.Items is null)throw Invalid();
            Validate(document.Items);
            return new(Array.AsReadOnly(document.Items),Digest(data));
        }
        catch(JsonException error){throw new InvalidDataException(EditorLocalization.Get("SpriteBatchTemplateInvalid"),error);}
    }

    /// <summary>Add a named set, never silently replacing an existing set.</summary>
    internal SpriteBatchTemplateSnapshot Add(SpriteBatchTemplateSnapshot expected,SpriteBatchTemplate item)=>Modify(()=>
    {
        var current=Read();
        if(current.Digest!=expected.Digest)throw Changed();
        if(current.Items.Any(b=>string.Equals(b.Name,item.Name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(EditorLocalization.Get("SpriteBatchTemplateDuplicate"));
        return Write(current,current.Items.Append(item).ToArray());
    });

    /// <summary>Delete only the explicitly selected UUID from the exact current snapshot.</summary>
    internal SpriteBatchTemplateSnapshot Remove(SpriteBatchTemplateSnapshot expected,SpriteBatchTemplate item)=>Modify(()=>
    {
        var current=Read();
        if(current.Digest!=expected.Digest||!current.Items.Any(b=>b.Id==item.Id&&b.Name==item.Name))throw Changed();
        return Write(current,current.Items.Where(b=>b.Id!=item.Id).ToArray());
    });

    /// <summary>Serialize cooperative writers across editor instances so the digest check and publication cannot race.</summary>
    private SpriteBatchTemplateSnapshot Modify(Func<SpriteBatchTemplateSnapshot> action)
    {
        using var gate=new Mutex(false,"ProjectForge.SpriteBatchTemplates."+_projectId.ToString("N"));
        bool entered=false;
        try
        {
            try{entered=gate.WaitOne(TimeSpan.FromMilliseconds(250));}
            catch(AbandonedMutexException){entered=true;}
            if(!entered)throw Changed();
            return action();
        }
        finally{if(entered)gate.ReleaseMutex();}
    }

    private SpriteBatchTemplateSnapshot Write(SpriteBatchTemplateSnapshot expected,SpriteBatchTemplate[] items)
    {
        Validate(items);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new Document(1,_projectId,items),Options);
        if(bytes.Length>MaxBytes)throw Invalid();
        if(Read().Digest!=expected.Digest)throw Changed();
        string file=SafePath(true),temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {output.Write(bytes);output.Flush(true);}
            if(Read().Digest!=expected.Digest)throw Changed();
            _=SafePath(false);
            if(expected.Digest is null) ProjectForge.Gameplay.AtomicFilePublication.MoveNoReplace(temp,file);
            else File.Move(temp,file,overwrite:true);
            return new(Array.AsReadOnly(items),Digest(bytes));
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }

    private static void Validate(SpriteBatchTemplate[] items)
    {
        if(items.Length>TotalLimit||items.Any(b=>b is null||!Valid(b))||
            items.Select(b=>b.Id).Distinct().Count()!=items.Length||
            items.Select(b=>b.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=items.Length)throw Invalid();
    }

    /// <summary>Check all existing ancestor components and refuse redirected directories or catalog files.</summary>
    private string SafePath(bool create)
    {
        var chain=new Stack<string>();
        for(DirectoryInfo? info=new(_directory);info is not null;info=info.Parent)chain.Push(info.FullName);
        foreach(string part in chain)
        {
            if(!Exists(part))
            {
                if(!create)continue;
                Directory.CreateDirectory(part);
            }
            if((File.GetAttributes(part)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)
                throw Invalid();
        }
        string file=Path.Combine(_directory,_projectId.ToString("N")+".json");
        if(Exists(file)&&(File.GetAttributes(file)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)throw Invalid();
        return file;
    }

    private static bool Exists(string path)
    {
        try{_=File.GetAttributes(path);return true;}
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
    }
    private static string Digest(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    private static InvalidDataException Invalid()=>new(EditorLocalization.Get("SpriteBatchTemplateInvalid"));
    private static InvalidDataException Changed()=>new(EditorLocalization.Get("SpriteBatchTemplateChanged"));
}
