using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using System.Text.Json;
using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Optional managed source rectangle for an authored static Sprite2D. Native ECS retains the original path.</summary>
internal static class SceneSpriteRegion
{
    internal const string TypeId="forge.sprite_region2d";

    /// <summary>Read strict integral pixel coordinates; a region must refer to an existing sprite component.</summary>
    internal static TileSourceRect? Read(ForgeSceneEntity entity)
    {
        var c=entity.Components.FirstOrDefault(c=>c.TypeId==TypeId);
        if(c is null) return null;
        if(c.SchemaVersion!=1||c.Data.Count!=4||!ForgeSceneSprite2D.IsValidAssetPath(ForgeSceneSprite2D.ReadAssetPath(entity)))
            throw Invalid();
        int Integer(string key)=>c.Data.TryGetValue(key,out var raw)?raw switch
        {int n=>n,JsonElement{ValueKind:JsonValueKind.Number} j when j.TryGetInt32(out int n)=>n,_=>-1}:-1;
        var region=new TileSourceRect(Integer("x"),Integer("y"),Integer("width"),Integer("height"));
        if(!region.IsValid) throw Invalid();
        return region;
    }

    /// <summary>Use the initial animation frame region when animated, otherwise the authored static region.</summary>
    internal static TileSourceRect? Displayed(ForgeSceneEntity entity)=>SceneSpriteAnimation.Read(entity) is {} clip?clip.InitialRegion:Read(entity);

    /// <summary>Keep sprite identity and all other components intact when setting or clearing the source rectangle.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity,TileSourceRect? region)
    {
        var components=entity.Components.Where(c=>c.TypeId!=TypeId);
        if(region is not {} r) return entity with{Components=components.ToArray()};
        if(!r.IsValid||!ForgeSceneSprite2D.IsValidAssetPath(ForgeSceneSprite2D.ReadAssetPath(entity))) throw Invalid();
        var c=new ForgeSceneComponent{TypeId=TypeId,SchemaVersion=1,Data=new()
        {["x"]=r.X,["y"]=r.Y,["width"]=r.Width,["height"]=r.Height}};
        return entity with{Components=components.Append(c).ToArray()};
    }

    /// <summary>Use the actual crop aspect and dimensions, without resizing or copying the texture.</summary>
    internal static PixelSize? Pixels(Bitmap? bitmap,TileSourceRect? region)
    {
        if(bitmap is null) return null;
        if(region is not {} crop) return bitmap.PixelSize;
        return crop.Fits(bitmap.PixelSize)?new PixelSize(crop.Width,crop.Height):null;
    }

    /// <summary>Avalonia image view over the same cached Bitmap; no derived PNG or second decode.</summary>
    internal static IImage Image(Bitmap bitmap,TileSourceRect? region)=>region is {} crop
        ?new CroppedBitmap{Source=bitmap,SourceRect=new PixelRect(crop.X,crop.Y,crop.Width,crop.Height)}:bitmap;

    /// <summary>Validate all source rectangles against current project files, once per atlas.</summary>
    internal static IEnumerable<Guid> InvalidAssets(string directory,IEnumerable<ForgeSceneEntity> entities)=>
        InvalidAssetsCore(directory,entities,null);

    /// <summary>Keep the original complete strict read and group order; optionally transfer enabled parsed libraries to startup.</summary>
    private static IEnumerable<Guid> InvalidAssetsCore(string directory,IEnumerable<ForgeSceneEntity> entities,
        Dictionary<ForgeSceneEntity,SceneAnimationLibrary>? startupAnimations)
    {
        SpriteFrameReference[] Frames(ForgeSceneEntity entity)
        {
            if(startupAnimations is null)return SceneAnimationLibrary.AllVisualFrames(entity);
            var library=SceneAnimationLibrary.Read(entity);
            if(entity.Enabled&&library is not null)startupAnimations.TryAdd(entity,library);
            return SceneAnimationLibrary.AllVisualFrames(library);
        }
        var regions=entities.SelectMany(e=>Frames(e)
            .Select(f=>(e.Id,Asset:(string?)f.Path,f.Region))
            .Append((e.Id,Asset:ForgeSceneSprite2D.ReadAssetPath(e),Region:Read(e))))
            .Where(item=>item.Region.HasValue).Distinct().GroupBy(item=>item.Asset!,StringComparer.Ordinal);
        var invalid=new HashSet<Guid>();
        foreach(var group in regions)
        {
            PixelSize size=default;
            var path=ProjectSpritePath.Resolve(directory,group.Key);
            if(path is not null)
            {
                try
                {
                    if(new FileInfo(path).Length is >0 and <=32L*1024*1024)
                    {
                        using var codec=SKCodec.Create(path);
                        if(codec is not null) size=new PixelSize(codec.Info.Width,codec.Info.Height);
                    }
                }
                catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){}
            }
            foreach(var item in group) if(!item.Region!.Value.Fits(size)&&invalid.Add(item.Id)) yield return item.Id;
        }
    }

    /// <summary>Fail launch/export before allocating the renderer for a missing or resized static source.</summary>
    internal static void ValidateAssets(string directory,IEnumerable<ForgeSceneEntity> entities,
        Dictionary<ForgeSceneEntity,SceneAnimationLibrary>? startupAnimations=null)
    {
        foreach(var id in InvalidAssetsCore(directory,entities,startupAnimations))
            throw new InvalidDataException(EditorLocalization.Get("SpriteRegionInvalid")+": "+id);
    }

    private static InvalidDataException Invalid()=>new(EditorLocalization.Get("SpriteRegionInvalid"));
}
