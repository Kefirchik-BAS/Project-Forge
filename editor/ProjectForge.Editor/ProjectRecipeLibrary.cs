using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectForge.Editor;

/// <summary>Detached project recipe sets. Persist exact item identity and quantity keys, never stock or graph identities.</summary>
internal static class ProjectRecipeLibrary
{
    internal const string Extension=".forge-recipes.json";
    private const int MaxBytes=64*1024,MaxAssets=128,MaxEntries=512;
    private static readonly JsonSerializerOptions Json=new(){UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=12};
    private static readonly SemaphoreSlim Writes=new(1,1);
    internal sealed record ItemRef([property:JsonRequired] Guid Id,[property:JsonRequired] string Key,[property:JsonRequired] int Amount);
    internal sealed record Recipe([property:JsonRequired] ItemRef Output,[property:JsonRequired] ItemRef[] Inputs,[property:JsonRequired] SharedValueRequirement? Requirement);
    internal sealed record Asset([property:JsonRequired] int Version,[property:JsonRequired] Guid Id,[property:JsonRequired] string Name,[property:JsonRequired] Recipe[] Recipes);
    internal sealed record Entry(Guid Id,string Name,string Digest,int Count)
    {public override string ToString()=>Name+" · "+Count+" · "+Id.ToString("N")[..8];}
    internal sealed record Listing(Entry[] Entries,int Skipped,bool Incomplete);
    private static string L(string ru,string en)=>ProjectItems.L(ru,en);
    private static InvalidDataException Invalid()=>new(L("Некорректный набор рецептов.","Invalid recipe set."));
    private static InvalidDataException Unsafe()=>new(EditorLocalization.Get("ObjScriptLibraryUnsafe"));
    private static InvalidDataException Stale()=>new(EditorLocalization.Get("ObjScriptLibraryStale"));
    internal static bool ValidName(string? name)=>name is {Length:>0 and <=80}&&name==name.Trim()&&!string.IsNullOrWhiteSpace(name)&&!name.Any(char.IsControl);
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
        if(!SafeDirectory(scripts,create))return null;string folder=Path.Combine(scripts,"Recipes");
        return SafeDirectory(folder,create)?folder:null;
    }
    private static string PathFor(string folder,Guid id)=>id!=Guid.Empty?Path.Combine(folder,id.ToString("N")+Extension):throw Invalid();
    private static bool Valid(ItemRef? item)=>item is {Id:var id,Amount:>=1 and <=1_000_000,Key:not null}&&id!=Guid.Empty&&CollectibleScriptSettings.IsCounterKey(item.Key);
    private static void Validate(Asset asset,Guid id)
    {
        if(asset.Version!=1||id==Guid.Empty||asset.Id!=id||!ValidName(asset.Name)||asset.Recipes is not {Length:>=1 and <=4}||
            asset.Recipes.Any(r=>r is null||!Valid(r.Output)||r.Inputs is not {Length:>=1 and <=3}||r.Inputs.Any(i=>!Valid(i))||
                r.Inputs.Select(i=>i.Id).Append(r.Output.Id).Distinct().Count()!=r.Inputs.Length+1||
                r.Inputs.Select(i=>i.Key).Append(r.Output.Key).Distinct(StringComparer.Ordinal).Count()!=r.Inputs.Length+1||
                r.Requirement is {} requirement&&(requirement.Key is null||!requirement.IsValid))||
            asset.Recipes.Select(r=>r.Output.Id).Distinct().Count()!=asset.Recipes.Length||
            asset.Recipes.Select(r=>r.Output.Key).Distinct(StringComparer.Ordinal).Count()!=asset.Recipes.Length)throw Invalid();
    }
    private static void CheckDuplicates(JsonElement element)
    {
        if(element.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);foreach(var p in element.EnumerateObject()){if(!names.Add(p.Name))throw Invalid();CheckDuplicates(p.Value);}}
        else if(element.ValueKind==JsonValueKind.Array)foreach(var child in element.EnumerateArray())CheckDuplicates(child);
    }
    private static Asset Parse(byte[] bytes,Guid expected)
    {
        if(bytes.Length is <1 or >MaxBytes)throw Invalid();using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=12});
        CheckDuplicates(doc.RootElement);var asset=doc.RootElement.Deserialize<Asset>(Json)??throw Invalid();Validate(asset,expected);return asset;
    }
    internal static CraftStationSettings Resolve(Asset asset,IReadOnlyList<ForgeItemDefinition> items,ProjectSharedKeyReport report)
    {
        Validate(asset,asset.Id);
        ForgeItemDefinition Item(ItemRef reference)
        {
            var item=items.SingleOrDefault(i=>i.Id==reference.Id&&i.QuantityKey==reference.Key);
            if(item is null||!item.Valid)throw new InvalidDataException(L("Предмет отсутствует или изменил ключ: ","Missing item or changed key: ")+reference.Key);
            if(reference.Amount>(item.Capacity??int.MaxValue))throw new InvalidDataException(L("Количество превышает вместимость: ","Quantity exceeds capacity: ")+item.Name);
            if(!report.Rows.Any(row=>row.Key==reference.Key))throw new InvalidDataException(L("Нет общего параметра: ","Shared parameter unavailable: ")+reference.Key);
            return item;
        }
        if(report.Incomplete)throw new InvalidDataException(L("Сначала проверьте общие данные проекта.","Review project shared data first."));
        var recipes=asset.Recipes.Select(r=>{
            if(r.Requirement is {} gate&&!gate.Known(report))throw new InvalidDataException(L("Требование не найдено: ","Requirement unavailable: ")+gate.Key);
            return new CraftStationRecipe(r.Inputs.Select(i=>new CraftIngredient(Item(i),i.Amount)).ToArray(),Item(r.Output),r.Output.Amount,r.Requirement);
        }).ToArray();
        var result=new CraftStationSettings(recipes);if(!result.SourcesAvailable(report,items))throw Invalid();return result;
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
        bool incomplete=paths.Length>MaxEntries||candidates.Length>MaxAssets;int skipped=0;long remaining=MaxAssets*(long)MaxBytes;var rows=new List<Entry>();
        foreach(string file in candidates.Take(MaxAssets))
        {
            if(!Guid.TryParseExact(file[..^Extension.Length],"N",out Guid id)||id==Guid.Empty||file!=id.ToString("N")+Extension){skipped++;continue;}
            try{var read=await ReadAsync(PathFor(folder,id),id,remaining).ConfigureAwait(false);remaining-=new FileInfo(PathFor(folder,id)).Length;rows.Add(new(id,read.Asset.Name,read.Digest,read.Asset.Recipes.Length));}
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
    /// <summary>Explicitly create a new copy. Existing scenes, library files, graph and inventory remain untouched.</summary>
    internal static async Task<Entry> SaveNewAsync(ForgeProjectManifest project,string name,CraftStationSettings settings,ProjectSharedKeyReport report)
    {
        name=name.Trim();if(!ValidName(name)||!settings.SourcesAvailable(report,ProjectItems.List(project)))throw Invalid();
        Guid id=Guid.NewGuid();var asset=new Asset(1,id,name,settings.Recipes.Select(r=>new Recipe(new(r.Output.Id,r.Output.QuantityKey,r.Amount),
            r.Inputs.Select(i=>new ItemRef(i.Item.Id,i.Item.QuantityKey,i.Amount)).ToArray(),r.Requirement)).ToArray());
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(asset,Json);_=Parse(bytes,id);
        await Writes.WaitAsync().ConfigureAwait(false);
        try
        {
            await ProjectService.VerifyProjectRevisionAsync(project).ConfigureAwait(false);
            string folder=Folder(project,true)!;var all=Directory.EnumerateFileSystemEntries(folder).Take(MaxEntries+1).ToArray();
            if(all.Length>=MaxEntries||all.Count(p=>p.EndsWith(Extension,StringComparison.Ordinal))>=MaxAssets)throw new InvalidDataException(L("Библиотека рецептов заполнена.","Recipe library is full."));
            string temporary=Path.Combine(folder,"."+Guid.NewGuid().ToString("N")+".tmp");bool created=false;
            try
            {
                await using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,true))
                {created=true;await stream.WriteAsync(bytes).ConfigureAwait(false);await stream.FlushAsync().ConfigureAwait(false);}
                if(Folder(project,false)!=folder||(File.GetAttributes(temporary)&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)throw Unsafe();
                File.Move(temporary,PathFor(folder,id),false);
            }
            finally{if(created&&File.Exists(temporary)){try{if(Folder(project,false)==folder&&(File.GetAttributes(temporary)&(FileAttributes.ReparsePoint|FileAttributes.Directory))==0)File.Delete(temporary);}catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){}}}
            return new(id,name,Convert.ToHexString(SHA256.HashData(bytes)),asset.Recipes.Length);
        }
        finally{Writes.Release();}
    }
}
