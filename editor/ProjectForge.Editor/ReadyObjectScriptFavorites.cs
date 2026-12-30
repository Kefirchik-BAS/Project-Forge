using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Local favorites for built-in scenarios, independent of language and project files.</summary>
internal sealed class ReadyObjectScriptFavorites
{
    private const int MaxBytes=16*1024,MaxEntries=512;
    private readonly string? _file;
    private readonly HashSet<string> _ids=new(StringComparer.Ordinal);

    /// <summary>Use an isolated session for editor tests; real preferences are shared across projects.</summary>
    internal static ReadyObjectScriptFavorites LoadDefault()
    {
#if FORGE_EDITOR_TEST
        return new(null);
#else
        return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ProjectForge","ready-script-favorites.json"));
#endif
    }

    /// <summary>Read only bounded known identifiers; never interpret an entry as a path.</summary>
    internal ReadyObjectScriptFavorites(string? file)
    {
        _file=file;
        if(file is null)return;
        try
        {
            if(!File.Exists(file)||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return;
            using var input=File.OpenRead(file);
            if(input.Length is <=0 or >MaxBytes)return;
            byte[] bytes=new byte[(int)input.Length];
            input.ReadExactly(bytes);
            if(input.ReadByte()!=-1||JsonSerializer.Deserialize<string[]>(bytes) is not {Length:<=MaxEntries} items)return;
            foreach(var id in items)if(ReadyObjectScriptGuide.IsKnownId(id))_ids.Add(id);
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or JsonException or ArgumentException){}
    }

    internal int Count=>_ids.Count;

    /// <summary>Only built-in rows can match; a user package with the same filename cannot become a favorite.</summary>
    internal bool Contains(ProjectObjectScriptLibrary.Entry entry)=>entry.IsBuiltIn&&_ids.Contains(entry.File);

    /// <summary>Toggle a known scenario without touching the selected graph or its parameters.</summary>
    internal bool Toggle(ProjectObjectScriptLibrary.Entry entry)
    {
        if(entry.Package is null||!entry.IsBuiltIn||!ReadyObjectScriptGuide.IsKnownId(entry.File))return false;
        if(_ids.Remove(entry.File))return true;
        return _ids.Count<MaxEntries&&_ids.Add(entry.File);
    }

    /// <summary>Replace the local preferences atomically, retaining memory on write failure.</summary>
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
            File.Move(temporary,_file,true);
            temporary=null;
            return true;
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
