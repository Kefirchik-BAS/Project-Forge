namespace ProjectForge.Editor;

/// <summary>Opt-in bounded state of free standalone 2D sprites; no native physics snapshot.</summary>
internal static class SceneWorldPersistence
{
    internal static bool Eligible(ForgeSceneEntity[] entities,Guid? player,ForgeSceneEntity e)=>
        e.Enabled && e.Id!=player && e.ParentId is null && e.PrefabInstance is null && !entities.Any(c=>c.ParentId==e.Id) &&
        ForgeSceneSprite2D.ReadAssetPath(e) is not null && e.Components.Any(c=>c.TypeId=="forge.transform2d") &&
        e.Components.All(c=>c.TypeId is "forge.transform2d" or "forge.sprite2d" or SceneSpriteRegion.TypeId or SceneSpritePresentation.TypeId);
    internal static void ValidateCatalog(ForgeSceneManifest[] scenes)
    {
        int count=0;
        foreach(var scene in scenes)foreach(var e in scene.Entities.Where(ForgeSceneTransform2D.PersistWorld))
            if(!Eligible(scene.Entities,ScenePlayer.Read(scene).Id,e)||++count>ProjectForge.Gameplay.CheckpointSaveCodec.MaxWorldObjects)
                throw new InvalidDataException(ProjectItems.L("Недопустимый сохраняемый объект или превышен лимит 128 объектов проекта.","Invalid persistent object or project limit of 128 objects exceeded.")+" "+e.Name);
    }
}
