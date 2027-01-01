using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Separate bounded application-local favorites for built-in preset IDs, never project paths.</summary>
internal sealed class ReadyMediaBookmarks
{
    private const int MaxBytes=32*1024;
    private readonly string? _file;
    private readonly HashSet<string> _allowed,_items=new(StringComparer.Ordinal);
    private static readonly Lazy<ReadyMediaBookmarks> Sounds=new(()=>new("Sounds",BuiltInSoundCatalog.Entries.Select(e=>e.Id)));
    private static readonly Lazy<ReadyMediaBookmarks> Animations=new(()=>new("Animations",ReadyAnimationCatalog.Entries.Select(e=>e.Id)));
    private static readonly Lazy<ReadyMediaBookmarks> Bodies=new(()=>new("Bodies",BodyMotionPresets.All.Select(e=>e.Id)));
    private static readonly Lazy<ReadyMediaBookmarks> Lights=new(()=>new("Lights",PointLightPresets.All.Select(e=>e.Id)));
    private static readonly Lazy<ReadyMediaBookmarks> Particles=new(()=>new("Particles",ParticleEmitterPresets.All.Select(e=>e.Id)));
    internal static ReadyMediaBookmarks Body=>Bodies.Value;
    internal static ReadyMediaBookmarks Light=>Lights.Value;
    internal static ReadyMediaBookmarks Particle=>Particles.Value;
    internal static ReadyMediaBookmarks Sound=>Sounds.Value;
    internal static ReadyMediaBookmarks Animation=>Animations.Value;
    private static readonly Lazy<ReadyMediaBookmarks> Materials=new(()=>new("Materials",ReadyMaterialCatalog.All.Select(e=>e.Id)));
    internal static ReadyMediaBookmarks Material=>Materials.Value;
    private static readonly Lazy<ReadyMediaBookmarks> SpritePresentations=new(()=>new("SpritePresentations",SpritePresentationPresets.All.Select(e=>e.Id)));
    internal static ReadyMediaBookmarks SpritePresentation=>SpritePresentations.Value;
    private static readonly Lazy<ReadyMediaBookmarks> Cameras=new(()=>new("Camera",CameraTrackingPresets.All.Select(e=>e.Id)));
    internal static ReadyMediaBookmarks Camera=>Cameras.Value;

    /// <summary>Read only exact current catalog IDs; stale or malformed preferences cannot produce a resource path.</summary>
    private ReadyMediaBookmarks(string category,IEnumerable<string> allowed)
    {
        _allowed=allowed.ToHashSet(StringComparer.Ordinal);
#if FORGE_EDITOR_TEST
        _file=null;
#else
        _file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"ProjectForge","Ready"+category+"Bookmarks.json");
#endif
        if(_file is null)return;
        try
        {
            if(!File.Exists(_file)||(File.GetAttributes(_file)&FileAttributes.ReparsePoint)!=0)return;
            using var stream=File.OpenRead(_file);
            if(stream.Length is <=0 or >MaxBytes)return;
            var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);
            if(JsonSerializer.Deserialize<string[]>(bytes) is not {} ids||ids.Length>_allowed.Count)return;
            foreach(string id in ids)if(_allowed.Contains(id))_items.Add(id);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException){}
    }
    internal bool Contains(string id)=>_items.Contains(id);

    /// <summary>Keep session favorites even when saving the local preference fails; project files are never written.</summary>
    internal bool Toggle(string id)
    {
        if(!_allowed.Contains(id))return false;
        if(!_items.Remove(id))_items.Add(id);
        if(_file is null)return true;
        string? temp=null;
        try
        {
            if(Path.GetDirectoryName(_file) is not {} directory)return false;
            Directory.CreateDirectory(directory);
            if(File.Exists(_file)&&(File.GetAttributes(_file)&FileAttributes.ReparsePoint)!=0)return false;
            var bytes=JsonSerializer.SerializeToUtf8Bytes(_items.Order(StringComparer.Ordinal).ToArray());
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
