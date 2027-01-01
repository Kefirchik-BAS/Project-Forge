using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Application-local bookmarks for original built-in sprites; never reference a project path or import an asset.</summary>
internal sealed class ReadySpriteBookmarks
{
    private const int MaxBytes=32*1024;
    private readonly string? _file;
    private readonly HashSet<PrototypeShape> _items=[];
    private static readonly Lazy<ReadySpriteBookmarks> Instance=new(()=>
#if FORGE_EDITOR_TEST
        new(null)
#else
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"ProjectForge","ReadySpriteBookmarks.json"))
#endif
    );
    internal static ReadySpriteBookmarks Shared=>Instance.Value;

    /// <summary>Read only bounded known enum names; stale or malformed entries never resolve as filenames.</summary>
    internal ReadySpriteBookmarks(string? file)
    {
        _file=file;
        if(file is null)return;
        try
        {
            if(!File.Exists(file)||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return;
            using var stream=File.OpenRead(file);
            if(stream.Length is <=0 or >MaxBytes)return;
            var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);
            if(JsonSerializer.Deserialize<string[]>(bytes) is not {} items||items.Length>Enum.GetValues<PrototypeShape>().Length)return;
            foreach(string item in items)
                if(Enum.TryParse<PrototypeShape>(item,false,out var shape)&&Enum.IsDefined(shape)&&shape.ToString()==item)_items.Add(shape);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException){}
    }
    internal bool Contains(PrototypeShape shape)=>_items.Contains(shape);

    /// <summary>Keep session bookmarks if the private preference cannot be written; no project is changed.</summary>
    internal bool Toggle(PrototypeShape shape)
    {
        if(!Enum.IsDefined(shape))return false;
        if(!_items.Remove(shape))_items.Add(shape);
        if(_file is null)return true;
        string? temp=null;
        try
        {
            if(Path.GetDirectoryName(_file) is not {} directory)return false;
            Directory.CreateDirectory(directory);
            if(File.Exists(_file)&&(File.GetAttributes(_file)&FileAttributes.ReparsePoint)!=0)return false;
            var bytes=JsonSerializer.SerializeToUtf8Bytes(_items.Select(shape=>shape.ToString()).Order(StringComparer.Ordinal).ToArray());
            if(bytes.Length>MaxBytes)return false;
            temp=_file+"."+Guid.NewGuid().ToString("N")+".tmp";
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))output.Write(bytes);
            File.Move(temp,_file,true);temp=null;return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){return false;}
        finally
        {
            if(temp is not null)try{File.Delete(temp);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
    }
}
