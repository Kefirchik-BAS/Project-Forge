using System.Runtime.CompilerServices;

namespace ProjectForge.Editor;

/// <summary>Exact authored reference counts; an object using the same sprite in multiple clips is counted once as an object.</summary>
internal readonly record struct SceneResourceUse(int Objects=0,int BaseSprites=0,int Frames=0,int HudImages=0,int Tiles=0,int Materials=0)
{
    internal int Total=>BaseSprites+Frames+HudImages+Tiles+Materials;
    internal SceneResourceUse Plus(SceneResourceUse other)=>new(Objects+other.Objects,BaseSprites+other.BaseSprites,
        Frames+other.Frames,HudImages+other.HudImages,Tiles+other.Tiles,Materials+other.Materials);
}

/// <summary>Read-only usage index of supported references in the exact immutable live scene; never reads assets, graphs or files.</summary>
internal static class SceneResourceUsageIndex
{
    internal static readonly IReadOnlyDictionary<string,SceneResourceUse> Empty=new Dictionary<string,SceneResourceUse>(StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string,int> NoFrames=new Dictionary<string,int>(StringComparer.Ordinal);
    // Weak keys preserve shared immutable source components/settings across pose-only edits without retaining old history snapshots.
    private static readonly ConditionalWeakTable<ForgeSceneManifest,Dictionary<string,SceneResourceUse>> SceneCache=new();
    private static readonly ConditionalWeakTable<ForgeSceneComponent,Dictionary<string,int>> FrameCache=new();
    private static readonly ConditionalWeakTable<SceneTileMap,Dictionary<string,int>> TileCache=new();

    internal static string AssetKey(string path)=>path.Replace('\\','/');

    /// <summary>Parse each unchanged animation payload once; collect exact authored frame multiplicity, not playback loops or holds.</summary>
    private static IReadOnlyDictionary<string,int> FrameCounts(ForgeSceneEntity entity)
    {
        var component=entity.Components.FirstOrDefault(c=>c.TypeId==SceneSpriteAnimation.TypeId);
        if(component is null)return NoFrames;
        if(FrameCache.TryGetValue(component,out var cached))return cached;
        return FrameCache.GetValue(component,_=>
        {
            var counts=new Dictionary<string,int>(StringComparer.Ordinal);
            var library=SceneAnimationLibrary.Read(entity);
            if(library is not null)
                foreach(var clip in library.Clips)
                    foreach(string path in clip.Clip.Frames)
                    {
                        string key=AssetKey(path);
                        counts[key]=counts.GetValueOrDefault(key)+1;
                    }
            return counts;
        });
    }

    /// <summary>Count every direct sprite, authored animation frame, HUD image, sparse tile and material reference once.</summary>
    private static Dictionary<string,SceneResourceUse> Build(ForgeSceneManifest scene)
    {
        var result=new Dictionary<string,SceneResourceUse>(StringComparer.Ordinal);
        void Count(string key,SceneResourceUse delta)=>result[key]=result.GetValueOrDefault(key).Plus(delta);
        foreach(var entity in scene.Entities)
        {
            string? baseSprite=ForgeSceneSprite2D.ReadAssetPath(entity) is string path?AssetKey(path):null;
            if(baseSprite is not null)Count(baseSprite,new(Objects:1,BaseSprites:1));
            foreach(var pair in FrameCounts(entity))
                Count(pair.Key,new(Objects:pair.Key==baseSprite?0:1,Frames:pair.Value));
            if(SceneMaterials.Read(entity) is Guid material)
                Count(ProjectResourceCatalog.MaterialKey(material),new(Objects:1,Materials:1));
        }
        foreach(var image in SceneHud.Read(scene).Images)Count(AssetKey(image.AssetPath),new(HudImages:1));
        var map=SceneTileMap.Read(scene);
        foreach(var pair in TileCache.GetValue(map,static value=>
        {
            var counts=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var tile in value.Cells)
            {
                string key=AssetKey(tile.AssetPath);counts[key]=counts.GetValueOrDefault(key)+1;
            }
            return counts;
        }))Count(pair.Key,new(Tiles:pair.Value));
        return result;
    }

    /// <summary>Only the exact immutable scene snapshot is reusable. A new draft, Undo or scene switch gets its own view.</summary>
    internal static IReadOnlyDictionary<string,SceneResourceUse> For(ForgeSceneManifest scene)=>SceneCache.GetValue(scene,Build);

    /// <summary>Return unique scene object UUIDs in stored order, independent of visibility, locks and disabled runtime state.</summary>
    internal static Guid[] ObjectUsers(ForgeSceneManifest scene,ProjectResourceEntry entry)
    {
        string key=AssetKey(entry.RelativePath);
        return scene.Entities.Where(entity=>entry.Kind switch
        {
            ProjectResourceKind.Sprite=>(ForgeSceneSprite2D.ReadAssetPath(entity) is string path&&AssetKey(path)==key)||
                FrameCounts(entity).ContainsKey(key),
            ProjectResourceKind.Material=>entry.Identity is Guid material&&SceneMaterials.Read(entity)==material,
            _=>false
        }).Select(entity=>entity.Id).ToArray();
    }

    /// <summary>Keep reference and distinct-object count meanings explicit in the compact/floating views and status.</summary>
    internal static string Describe(ProjectResourceKind kind,SceneResourceUse use)=>kind==ProjectResourceKind.Material?
        EditorLocalization.Format("DockMaterialUsage",use.Objects):
        EditorLocalization.Format("DockSpriteUsage",use.Objects,use.BaseSprites,use.Frames,use.HudImages,use.Tiles);
}
