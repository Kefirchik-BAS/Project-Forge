using System.Security.Cryptography;
using System.Text.Json;
using ProjectForge.Gameplay;
using ProjectForge.ManagedRuntime;

namespace ProjectForge.Editor;

/// <summary>Opt-in state of standalone non-physical 2D objects and their built-in encounter routes.</summary>
internal static class SceneWorldPersistence
{
    internal static bool Eligible(ForgeSceneEntity[] entities,Guid? player,ForgeSceneEntity e)
    {
        if(!e.Enabled||e.Id==player||e.ParentId is not null||e.PrefabInstance is not null||
            entities.Any(c=>c.ParentId==e.Id||SceneDistanceJoint2D.Read(c) is {} joint&&joint.Target==e.Id)||
            ForgeSceneSprite2D.ReadAssetPath(e) is null||!e.Components.Any(c=>c.TypeId=="forge.transform2d"))return false;
        var encounter=SceneDecorBehaviour.Read(e);
        if(encounter is not null&&(encounter.Value.Mode!="encounter"||player is null||!encounter.Value.IsValid))return false;
        return e.Components.All(c=>c.TypeId is "forge.transform2d" or "forge.sprite2d" or SceneSpriteRegion.TypeId or SceneSpritePresentation.TypeId
            or SceneSpriteAnimation.TypeId or SceneMaterials.TypeId or SceneShadow2D.TypeId||
            encounter is not null&&(c.TypeId is SceneDecorBehaviour.TypeId or SceneNpcHealth2D.TypeId));
    }

    internal static string EncounterSignature(SceneDecorBehaviour movement)
    {
        // Explicit canonical field order: compare the authored movement contract, not a native pointer/cache.
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(new object[]{movement.Mode,movement.Rate,movement.Amplitude,
            movement.ApproachSpeed,movement.DetectionRadius,movement.StopDistance,movement.ActivationKey,movement.StateKey,
            movement.Route,movement.RoutePingPong,movement.NavigateTiles});
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    internal static EncounterDecoration.ResumeState Resume(SavedEncounterState s)=>new(s.OriginX,s.OriginY,s.Mode,s.Outbound,s.RouteIndex);

    internal static bool ValidSaved(ForgeSceneEntity entity,Guid? player,SavedWorldObject saved,Func<string,int> read)
    {
        var movement=SceneDecorBehaviour.Read(entity);
        if(movement is not {Mode:"encounter"} authored)return saved.Encounter is null;
        if(saved.Pose is null||player is not Guid id)return false;
        if(saved.Encounter is { } state)
            return state.Signature==EncounterSignature(authored)&&authored.Create(id) is EncounterDecoration sample&&sample.TryPrepareResume(Resume(state));
        // A defeated NPC may be restored without any movement instance. The one-way death latch is authoritative.
        return SceneNpcHealth2D.Read(entity) is not null&&read(SceneNpcHealth2D.LatchKey(entity.Id))==1&&!saved.Visible;
    }

    internal static void ValidateCatalog(ForgeSceneManifest[] scenes)
    {
        int count=0;
        foreach(var scene in scenes)foreach(var e in scene.Entities.Where(ForgeSceneTransform2D.PersistWorld))
            if(!Eligible(scene.Entities,ScenePlayer.Read(scene).Id,e)||++count>CheckpointSaveCodec.MaxWorldObjects)
                throw new InvalidDataException(ProjectItems.L("Недопустимый сохраняемый объект или превышен лимит 128 объектов проекта.","Invalid persistent object or project limit of 128 objects exceeded.")+" "+e.Name);
    }
}
