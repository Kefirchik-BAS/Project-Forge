using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectForge.Editor;

/// <summary>A working editor view, not a game camera or scene modification.</summary>
internal sealed record ViewportBookmark(
    [property:JsonRequired] Guid Id, [property:JsonRequired] Guid SceneId,
    [property:JsonRequired] string Name, [property:JsonRequired] double CenterX,
    [property:JsonRequired] double CenterY, [property:JsonRequired] double Zoom)
{
    public override string ToString() => Name;
}

internal sealed record ViewportBookmarkSnapshot(IReadOnlyList<ViewportBookmark> Items, string? Digest);

/// <summary>Local user settings keyed by project UUID, with exact scene identity and bounded atomic edits.</summary>
internal sealed class ViewportBookmarkStore
{
    internal const int PerSceneLimit = 12, TotalLimit = 128, MaxName = 48;
    internal const double MaxCenter = 1_000_000;
    private const int MaxBytes = 128 * 1024;
    private readonly string _directory;
    private readonly Guid _projectId;
    private static readonly JsonSerializerOptions Options = new()
    { MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, WriteIndented = true };
    private sealed record Document([property:JsonRequired] int Version,
        [property:JsonRequired] Guid ProjectId, [property:JsonRequired] ViewportBookmark[] Items);

    internal ViewportBookmarkStore(string directory, Guid projectId)
    {
        if(projectId==Guid.Empty)throw Invalid();
        _projectId=projectId;_directory=Path.GetFullPath(directory);
    }

    /// <summary>Use the same application data area as editor profiles; the project itself receives no settings file.</summary>
    internal static ViewportBookmarkStore ForProject(Guid projectId)
    {
        string profile=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if(string.IsNullOrWhiteSpace(profile)||!Path.IsPathFullyQualified(profile))throw Invalid();
        return new(Path.Combine(profile,"ProjectForge","ViewportBookmarks"),projectId);
    }

    /// <summary>Validate all bookmark numbers and names without repairing or silently truncating preferences.</summary>
    internal static bool Valid(ViewportBookmark bookmark) =>
        bookmark.Id!=Guid.Empty&&bookmark.SceneId!=Guid.Empty&&ValidName(bookmark.Name)==bookmark.Name&&
        bookmark.Name is not null&&double.IsFinite(bookmark.CenterX)&&Math.Abs(bookmark.CenterX)<=MaxCenter&&
        double.IsFinite(bookmark.CenterY)&&Math.Abs(bookmark.CenterY)<=MaxCenter&&
        double.IsFinite(bookmark.Zoom)&&bookmark.Zoom is >=0.01 and <=4;

    internal static string? ValidName(string? name)
    {
        string? value=name?.Trim();
        return value is {Length:>0 and <=MaxName}&&!value.Any(char.IsControl)?value:null;
    }

    /// <summary>Read the current exact local revision. Missing storage is empty; bad data is not overwritten.</summary>
    internal ViewportBookmarkSnapshot Read()
    {
        string file=SafePath(false);
        if(!Exists(file))return new(Array.AsReadOnly(Array.Empty<ViewportBookmark>()),null);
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
        catch(JsonException error){throw new InvalidDataException(EditorLocalization.Get("ViewportBookmarkInvalid"),error);}
    }

    /// <summary>Add a new local display name, never silently replacing a same-name view.</summary>
    internal ViewportBookmarkSnapshot Add(ViewportBookmarkSnapshot expected,ViewportBookmark item)
    {
        var current=Read();
        if(current.Digest!=expected.Digest)throw Changed();
        if(current.Items.Any(b=>b.SceneId==item.SceneId&&string.Equals(b.Name,item.Name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(EditorLocalization.Get("ViewportBookmarkDuplicate"));
        return Write(current,current.Items.Append(item).ToArray());
    }

    /// <summary>Delete only the explicitly selected UUID from the exact current snapshot.</summary>
    internal ViewportBookmarkSnapshot Remove(ViewportBookmarkSnapshot expected,ViewportBookmark item)
    {
        var current=Read();
        if(current.Digest!=expected.Digest||!current.Items.Contains(item))throw Changed();
        return Write(current,current.Items.Where(b=>b.Id!=item.Id).ToArray());
    }

    private ViewportBookmarkSnapshot Write(ViewportBookmarkSnapshot expected,ViewportBookmark[] items)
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

    private static void Validate(ViewportBookmark[] items)
    {
        if(items.Length>TotalLimit||items.Any(b=>b is null||!Valid(b))||
            items.Select(b=>b.Id).Distinct().Count()!=items.Length||
            items.GroupBy(b=>b.SceneId).Any(g=>g.Count()>PerSceneLimit||
                g.Select(b=>b.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=g.Count()))throw Invalid();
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
    private static InvalidDataException Invalid()=>new(EditorLocalization.Get("ViewportBookmarkInvalid"));
    private static InvalidDataException Changed()=>new(EditorLocalization.Get("ViewportBookmarkChanged"));
}
