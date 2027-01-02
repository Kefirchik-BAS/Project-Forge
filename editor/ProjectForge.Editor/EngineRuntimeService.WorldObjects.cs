using ProjectForge.Gameplay;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Session-only snapshots of explicitly marked free sprites, isolated by exact scene and object UUID.</summary>
internal sealed partial class EngineRuntimeService
{
    private Guid? _worldSceneId;
    private Guid[] _persistentWorldIds=[];
    private SavedWorldObject[] _entryWorldObjects=[];
    internal SavedWorldObject[] RetryEntryWorldObjects()=>_entryWorldObjects.ToArray();
    internal SavedWorldObject[] CaptureWorldObjects()
    {
        if(_worldSceneId is not Guid scene)return _entryWorldObjects.ToArray();
        var result=_entryWorldObjects.Where(x=>x.SceneId!=scene).ToList();
        foreach(var id in _persistentWorldIds)
        {
            if(!((IGraphTransformReader)this).TryReadTransform(id,out var pose)||!double.IsFinite(pose.X)||!double.IsFinite(pose.Y)||Math.Abs(pose.X)>10000||Math.Abs(pose.Y)>10000)
                throw new InvalidDataException("Invalid live persistent object pose.");
            result.Add(new(){SceneId=scene,EntityId=id,X=pose.X,Y=pose.Y,Visible=!_hiddenVisuals.Contains(id)});
        }
        if(result.Count>CheckpointSaveCodec.MaxWorldObjects)throw new InvalidDataException("Persistent object limit.");
        return result.OrderBy(x=>x.SceneId).ThenBy(x=>x.EntityId).ToArray();
    }
    private bool TryCaptureWorldObjects(out SavedWorldObject[] state)
    {
        try {state=CaptureWorldObjects();return true;}
        catch(InvalidDataException)
        {
            state=[];
            _logicMessage=ProjectItems.L("Снимок не обновлён: недопустимое положение сохраняемого объекта.","Snapshot not updated: invalid persistent object position.");
            return false;
        }
    }
    private void InitializeWorldObjects(Guid? sceneId,ForgeSceneEntity[] entities,Guid? player,SavedWorldObject[]? source)
    {
        _worldSceneId=sceneId;
        _entryWorldObjects=source?.ToArray()??[];
        if(sceneId is null)return;
        _persistentWorldIds=entities.Where(e=>ForgeSceneTransform2D.PersistWorld(e)&&SceneWorldPersistence.Eligible(entities,player,e)).Select(e=>e.Id).ToArray();
        RestoreWorldObjects();
    }
    // A restore takes priority over authored startup position/visibility commands on returning to a scene.
    internal void RestoreWorldObjects()
    {
        foreach(var saved in _entryWorldObjects.Where(x=>x.SceneId==_worldSceneId&&_persistentWorldIds.Contains(x.EntityId)))
        {
            if(!TryFindGraphBody(saved.EntityId,out ulong handle))throw new InvalidDataException("Missing persistent object.");
            var pose=new ForgeAbiTransform2D{StructSize=Transform2DSize};
            ThrowIfFailed(ForgeNative.GetEntityTransform2D(_engine,_world,handle,ref pose),"Read saved object");
            pose.PositionX=saved.X;pose.PositionY=saved.Y;
            ThrowIfFailed(ForgeNative.SetEntityTransform2D(_engine,_world,handle,ref pose),"Restore saved object");
            SetPreviewVisibility(saved.EntityId,saved.Visible);
        }
    }
}
