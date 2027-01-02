using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectForge.Editor;

/// <summary>Named, detached authoring snapshots. Export uses ordinary compiled graph nodes, not these files.</summary>
internal static class ProjectDialogueLibrary
{
    internal const string RelativeFolder="Scripts/Dialogues",Extension=".forge-dialogue.json";
    private const int MaxBytes=1024*1024,MaxAssets=128,MaxEntries=512;
    private const long MaxCatalogBytes=16L*MaxBytes;
    private static readonly SemaphoreSlim UpdateGate=new(1,1);
    private static readonly JsonSerializerOptions Json=new(){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=32};
    internal sealed record Asset(int Version,Guid Id,string Name,DialoguePlan Plan);
    internal sealed record Entry(Guid Id,string Name,string Digest,int PageCount)
    {public override string ToString()=>Name+"  ·  "+PageCount+"  ·  "+Id.ToString("N")[..8];}
    internal sealed record Listing(Entry[] Entries,int Skipped,bool Incomplete);
    private static InvalidDataException Invalid()=>new(EditorLocalization.Get("DialogueInvalid"));
    private static InvalidDataException Unsafe()=>new(EditorLocalization.Get("ObjScriptLibraryUnsafe"));
    private static InvalidDataException Stale()=>new(EditorLocalization.Get("ObjScriptLibraryStale"));
    private static bool SafeDirectory(string path,bool create)
    {
        FileAttributes a;
        try{a=File.GetAttributes(path);}
        catch(Exception e)when(e is FileNotFoundException or DirectoryNotFoundException)
        {if(!create)return false;Directory.CreateDirectory(path);a=File.GetAttributes(path);}
        if((a&FileAttributes.Directory)==0||(a&FileAttributes.ReparsePoint)!=0)throw Unsafe();return true;
    }
    internal static string? Folder(ForgeProjectManifest project,bool create)
    {
        string root=Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        if(!SafeDirectory(root,false))throw Unsafe();string scripts=Path.Combine(root,"Scripts");
        if(!SafeDirectory(scripts,create))return null;string folder=Path.Combine(scripts,"Dialogues");
        return SafeDirectory(folder,create)?folder:null;
    }
    private static string PathFor(string folder,Guid id)
    {if(id==Guid.Empty)throw Invalid();return Path.Combine(folder,id.ToString("N")+Extension);}
    private static bool ValidName(string name)=>!string.IsNullOrWhiteSpace(name)&&name==name.Trim()&&name.Length<=80&&!name.Any(char.IsControl);
    internal static void ValidatePlan(DialoguePlan plan)
    {
        if(plan.Key is null||plan.ReplyKeys is null||plan.Condition is null||plan.Comparison is null||plan.Pages is null||plan.Pages.Any(p=>p is null||p.Speaker is null||p.Line is null||p.Answers is null||p.Answers.Any(a=>a is null||a.Text is null||a.Actions is null||a.Requirement is {} requirement&&(requirement.Key is null||requirement.Operation is null)||a.Actions.Any(e=>e is null||e.Key is null||e.Operation is null))))throw Invalid();
        plan.Check(true);
    }
    private static void CheckDuplicates(JsonElement element)
    {
        if(element.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);foreach(var p in element.EnumerateObject()){if(!names.Add(p.Name))throw Invalid();CheckDuplicates(p.Value);}}
        else if(element.ValueKind==JsonValueKind.Array)foreach(var child in element.EnumerateArray())CheckDuplicates(child);
    }
    private static JsonDocument ReadJson(byte[] bytes)
    {
        if(bytes.Length is <1 or >MaxBytes)throw Invalid();var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=32});
        try{CheckDuplicates(doc.RootElement);return doc;}catch{doc.Dispose();throw;}
    }
    private static Asset Parse(byte[] bytes,Guid expected)
    {
        using var doc=ReadJson(bytes);
        if(doc.RootElement.ValueKind!=JsonValueKind.Object||!doc.RootElement.TryGetProperty("Version",out _)||!doc.RootElement.TryGetProperty("Id",out _)||!doc.RootElement.TryGetProperty("Name",out _)||!doc.RootElement.TryGetProperty("Plan",out _))throw Invalid();
        var asset=doc.RootElement.Deserialize<Asset>(Json);
        if(asset is null||asset.Version!=1||asset.Id==Guid.Empty||asset.Id!=expected||asset.Name is null||!ValidName(asset.Name)||asset.Plan is null)throw Invalid();
        ValidatePlan(asset.Plan);return asset;
    }
    internal static DialoguePlan ParseLegacy(byte[] bytes)
    {using var doc=ReadJson(bytes);if(doc.RootElement.ValueKind!=JsonValueKind.Object||!doc.RootElement.TryGetProperty("Pages",out _))throw Invalid();var value=doc.RootElement.Deserialize<DialoguePlan>(Json)??throw Invalid();ValidatePlan(value);return value;}
    internal static DialoguePlan Copy(DialoguePlan source)
    {ValidatePlan(source);return ParseLegacy(JsonSerializer.SerializeToUtf8Bytes(source,Json));}
    internal static async Task<byte[]> ReadBoundedAsync(Stream stream)
    {
        using var result=new MemoryStream();var buffer=new byte[8192];
        while(true){int n=await stream.ReadAsync(buffer.AsMemory(0,Math.Min(buffer.Length,MaxBytes+1-(int)result.Length))).ConfigureAwait(false);if(n==0)break;result.Write(buffer,0,n);if(result.Length>MaxBytes)throw Invalid();}
        if(result.Length==0)throw Invalid();return result.ToArray();
    }
    private static async Task<(Asset Asset,string Digest)> ReadAsync(string path,Guid id,long remaining)
    {
        if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)throw Unsafe();
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,true);
        if(stream.Length is <1 or >MaxBytes||stream.Length>remaining)throw Invalid();byte[] bytes=new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);if(stream.ReadByte()!=-1)throw Invalid();return(Parse(bytes,id),Convert.ToHexString(SHA256.HashData(bytes)));
    }
    internal static async Task<Listing> ReadCatalogAsync(ForgeProjectManifest project)
    {
        string? folder=Folder(project,false);if(folder is null)return new([],0,false);
        string[] paths=Directory.EnumerateFileSystemEntries(folder).Take(MaxEntries+1).ToArray();
        var candidates=paths.Take(MaxEntries).Select(Path.GetFileName).OfType<string>().Where(n=>n.EndsWith(Extension,StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();
        bool incomplete=paths.Length>MaxEntries||candidates.Length>MaxAssets;int skipped=0;long remaining=MaxCatalogBytes;var rows=new List<Entry>();
        foreach(string file in candidates.Take(MaxAssets))
        {
            if(!Guid.TryParseExact(file[..^Extension.Length],"N",out Guid id)||id==Guid.Empty||file!=id.ToString("N")+Extension){skipped++;continue;}
            try{string path=PathFor(folder,id);if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)throw Unsafe();
                long length=new FileInfo(path).Length;if(length>remaining){incomplete=true;break;}remaining-=Math.Max(0,length);
                var read=await ReadAsync(path,id,length).ConfigureAwait(false);rows.Add(new(id,read.Asset.Name,read.Digest,read.Asset.Plan.Pages.Count));}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidOperationException or InvalidDataException){skipped++;}
        }
        return new(rows.OrderBy(r=>r.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(r=>r.Id).ToArray(),skipped,incomplete);
    }
    internal static async Task<Asset> ReadSelectedAsync(ForgeProjectManifest project,Entry entry)
    {
        string folder=Folder(project,false)??throw Stale();
        try{var read=await ReadAsync(PathFor(folder,entry.Id),entry.Id,MaxBytes).ConfigureAwait(false);if(read.Digest!=entry.Digest)throw Stale();return read.Asset;}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidOperationException or InvalidDataException){throw Stale();}
    }
    /// <summary>Replace only the explicitly selected revision; existing compiled graph snapshots are unaffected.</summary>
    internal static async Task<Entry> UpdateAsync(ForgeProjectManifest project,Entry expected,string name,DialoguePlan plan)
    {
        name=name.Trim();if(!ValidName(name))throw Invalid();ValidatePlan(plan);
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(new Asset(1,expected.Id,name,plan),Json);
        int pageCount=Parse(bytes,expected.Id).Plan.Pages.Count;
        await UpdateGate.WaitAsync().ConfigureAwait(false);
        try
        {
            _=await ReadSelectedAsync(project,expected).ConfigureAwait(false);
            string folder=Folder(project,false)??throw Stale();string path=PathFor(folder,expected.Id);
            string temporary=Path.Combine(folder,"."+Guid.NewGuid().ToString("N")+".tmp");
            bool created=false;
            try
            {
                await using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,true))
                {created=true;await stream.WriteAsync(bytes).ConfigureAwait(false);await stream.FlushAsync().ConfigureAwait(false);}
                _=await ReadSelectedAsync(project,expected).ConfigureAwait(false);
                if(Folder(project,false)!=folder||(File.GetAttributes(temporary)&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)throw Unsafe();
                // Publish a complete file after exact revision recheck, not a cross-process compare-and-swap.
                File.Move(temporary,path,true);
                return new(expected.Id,name,Convert.ToHexString(SHA256.HashData(bytes)),pageCount);
            }
            finally
            {
                if(created&&File.Exists(temporary))
                {
                    try{if(Folder(project,false)==folder&&(File.GetAttributes(temporary)&(FileAttributes.ReparsePoint|FileAttributes.Directory))==0)File.Delete(temporary);}
                    catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){}
                }
            }
        }
        finally{UpdateGate.Release();}
    }
    /// <summary>Save a new explicitly named snapshot, never truncate or overwrite previous revisions.</summary>
    internal static async Task<Entry> SaveNewAsync(ForgeProjectManifest project,string name,DialoguePlan plan)
    {
        name=name.Trim();if(!ValidName(name))throw Invalid();ValidatePlan(plan);
        Guid id=Guid.NewGuid();var asset=new Asset(1,id,name,plan);byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(asset,Json);int pageCount=Parse(bytes,id).Plan.Pages.Count;
        string folder=Folder(project,true)!;string path=PathFor(folder,id);string temporary=Path.Combine(folder,"."+Guid.NewGuid().ToString("N")+".tmp");bool created=false;
        try{await using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,true)){created=true;await stream.WriteAsync(bytes).ConfigureAwait(false);await stream.FlushAsync().ConfigureAwait(false);}File.Move(temporary,path,false);}
        finally{if(created&&File.Exists(temporary))File.Delete(temporary);}
        return new(id,name,Convert.ToHexString(SHA256.HashData(bytes)),pageCount);
    }
}
