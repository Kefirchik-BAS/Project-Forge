using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Local favorites for built-in HUD artwork, keyed by stable artwork identifiers, independent of language/project.</summary>
internal sealed class ReadyHudArtFavorites
{
    private const int MaxBytes=16*1024,MaxEntries=256;
    private readonly string? _file;
    private readonly HashSet<string> _ids=new(StringComparer.Ordinal);

    internal static ReadyHudArtFavorites LoadDefault()
    {
#if FORGE_EDITOR_TEST
        return new(null);
#else
        return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ProjectForge","ready-hud-art-favorites.json"));
#endif
    }

    /// <summary>Read known bounded identifiers only; never treat stored strings as filesystem paths.</summary>
    internal ReadyHudArtFavorites(string? file)
    {
        _file=file;
        if(file is null)return;
        try
        {
            if(!File.Exists(file)||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return;
            using var input=File.OpenRead(file);
            if(input.Length is <=0 or >MaxBytes)return;
            byte[] bytes=new byte[(int)input.Length];input.ReadExactly(bytes);
            if(input.ReadByte()!=-1||JsonSerializer.Deserialize<string[]>(bytes) is not {Length:<=MaxEntries} items)return;
            foreach(var id in items)if(IsKnown(id))_ids.Add(id);
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or JsonException or ArgumentException){}
    }

    private static readonly HashSet<string> Known=ReadyHudArtCatalog.Entries().Select(e=>e.Id).ToHashSet(StringComparer.Ordinal);
    private static bool IsKnown(string? key)=>key is not null&&Known.Contains(key);

    internal bool Contains(string key)=>_ids.Contains(key);

    /// <summary>Change only a bookmark for a known built-in artwork; no HUD draft changes.</summary>
    internal bool Toggle(string key)
    {
        if(!IsKnown(key))return false;
        if(_ids.Remove(key))return true;
        return _ids.Count<MaxEntries&&_ids.Add(key);
    }

    /// <summary>Atomically save preferences, retaining valid session state if the file cannot be updated.</summary>
    internal bool TrySave()
    {
        if(_file is null)return true;
        string? temporary=null;
        try
        {
            if(Path.GetDirectoryName(_file) is not {Length:>0} folder)return false;
            Directory.CreateDirectory(folder);
            if(File.Exists(_file)&&(File.GetAttributes(_file)&FileAttributes.ReparsePoint)!=0)return false;
            byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(_ids.Order(StringComparer.Ordinal).ToArray());
            if(bytes.Length>MaxBytes)return false;
            temporary=_file+"."+Guid.NewGuid().ToString("N")+".tmp";
            using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                output.Write(bytes);
            File.Move(temporary,_file,true);temporary=null;return true;
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException){return false;}
        finally
        {
            if(temporary is not null)
                try{File.Delete(temporary);}
                catch(Exception error) when(error is IOException or UnauthorizedAccessException){}
        }
    }
}
