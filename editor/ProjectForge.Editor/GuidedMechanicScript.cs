using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Bridge the actual object preset to its existing authored trigger recipe, with an isolated validated graph draft.</summary>
internal static class GuidedMechanicScript
{
    internal static int? Recipe(string id)=>id switch
    {
        "Loot"=>1,"Level"=>2,"Interact"=>3,"PersistentPickup"=>4,"ObjectiveGate"=>5,"QuestTurnIn"=>6,
        "LockedPortal"=>7,"RepeatableExchange"=>8,"SharedSwitch"=>9,"CompositeGate"=>10,"ProgressZone"=>11,
        "TimedActivation"=>12,"StagedConversation"=>13,"BranchConversation"=>14,"ChoicePortal"=>15,
        "TwoResourceCrafting"=>16,"StorageTransfer"=>17,_=>null
    };

    /// <summary>These recipes execute graph logic only. Native pickup/consumption is intentionally excluded.</summary>
    internal static bool SupportsIndependentZone(MechanicPreset preset)=>preset.Kind=="scripttrigger"&&
        Recipe(preset.Id) is >=2 and <=17 and not 4;

    internal static ForgeSceneEntity PrepareTrigger(ForgeSceneEntity entity,MechanicPreset preset)
    {
        if(preset.Kind!="scripttrigger"||Recipe(preset.Id) is null)throw new InvalidOperationException(EditorLocalization.Get("PresetInvalid"));
        if(SceneTriggerZone2D.Read(entity).HasValue)
        {
            if(!SupportsIndependentZone(preset))throw new InvalidOperationException(EditorLocalization.Get("PresetIndependentZoneNativeConflict"));
            return entity;
        }
        var old=SceneBox2D.Read(entity);var box=old??new SceneBox2D(64,48);
        var next=box with{IsTrigger=true,Dynamic=false,Platformer=false,OneWay=false,TravelX=0,TravelY=0,
            TriggerAction=(int)preset.Value,TriggerAmount=25,TargetScene=null,PreserveCheckpointHealth=false};
        return old==next?entity:SceneBox2D.Write(entity,next);
    }

    /// <summary>Never choose arbitrarily between two existing event IDs, or replace existing authored logic.</summary>
    internal static Guid? ExistingEntry(GraphDocument? graph,Guid entity)
    {
        var ids=graph?.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==entity)
            .Select(n=>n.Id).ToArray()??[];
        if(ids.Length>1)throw new InvalidOperationException(EditorLocalization.Get("PresetGuidedExistingAmbiguous"));
        return ids.Length==1?ids[0]:null;
    }

    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);

    /// <summary>Use the exact authoring context and the same attach methods as the ordinary graph editor. No disk writes.</summary>
    internal static Prepared Prepare(ForgeSceneManifest scene,ForgeSceneManifest[] catalog,SceneGraphSource? source,Guid owner,TriggerScriptSelection selection,IReadOnlyList<ForgeItemDefinition>? items=null)
    {
        var entity=scene.Entities.Single(e=>e.Id==owner);
        if(ExistingEntry(source?.Document,owner) is not null)throw new InvalidOperationException(EditorLocalization.Get("PresetGuidedExistingAmbiguous"));
        var colliders=ProjectService.GraphColliderTargets(scene);
        var targetIds=ProjectService.GraphSceneTargets(scene,catalog.Where(level=>level.SceneId!=scene.SceneId).ToArray());
        var entities=ProjectService.GraphEntities(scene);
        var buttons=ProjectService.GraphButtons(scene);var hud=ProjectService.GraphHudElements(scene);var hudTexts=ProjectService.GraphHudTexts(scene);
        var behaviours=ProjectService.GraphBehaviourKinds(scene);var animation=ProjectService.GraphAnimationTargets(scene);
        var transforms=ProjectService.GraphTransformTargets(scene);var lights=ProjectService.GraphLights(scene);var emitters=ProjectService.GraphEmitters(scene);
        var objects3D=ProjectService.GraphObjects3D(scene);var dynamic3D=ProjectService.GraphDynamicBodies3D(scene);
        var physical3D=ProjectService.GraphPhysicalBodies3D(scene);var position3D=ProjectService.GraphPositionTargets3D(scene);
        var draft=source is null?SceneGraphDraft.Create(scene.Name,colliders.Triggers,targetIds,entities,buttons,hud,animation.Animations,
            animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
            animation.Markers,hudTexts,behaviours,explicitEnd:false,nativeSensors:colliders.NativeSensors):
            new SceneGraphDraft(source.Document,colliders.Triggers,targetIds,entities,buttons,hud,animation.Animations,
            animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
            animation.Markers,hudTexts,behaviours,nativeSensors:colliders.NativeSensors);
        var baseline=draft.Document;
        Guid entry=selection.Recipe switch
        {
            4=>draft.AttachPersistentCollectible(entity,selection.Collectible??throw Invalid()),
            5=>draft.AttachObjectiveGate(entity,selection.Objective??throw Invalid()),
            6 or 8=>draft.AttachQuestTurnIn(scene,entity,selection.Quest??throw Invalid()),
            17=>draft.AttachStorageTransfer(scene,entity,selection.StorageTransfer??throw Invalid(),items),
            16=>draft.AttachCrafting(scene,entity,selection.Crafting??throw Invalid()),
            15=>draft.AttachChoicePortal(entity,selection.ChoicePortal??throw Invalid()),
            14=>draft.AttachBranchConversation(scene,entity,selection.BranchConversation??throw Invalid()),
            13=>draft.AttachStagedConversation(scene,entity,selection.StagedConversation??throw Invalid()),
            12=>draft.AttachTimedActivation(scene,entity,selection.TimedActivation??throw Invalid()),
            11=>draft.AttachProgressZone(scene,entity,selection.ProgressZone??throw Invalid()),
            10=>draft.AttachCompositeGate(entity,selection.CompositeGate??throw Invalid()),
            9=>draft.AttachSharedSwitch(scene,entity,selection.SharedSwitch??throw Invalid()),
            7=>draft.AttachLockedPortal(scene,entity,selection.LockedPortal??throw Invalid()),
            1 or 2 or 3=>draft.AttachTriggerScript(owner,selection.Recipe,selection.Interaction),
            _=>throw Invalid()
        };
        draft.Compile();SceneHud.ValidateBindings(scene,draft.Document);
        return new(draft,baseline,entry);
    }

    private static InvalidOperationException Invalid()=>new(EditorLocalization.Get("PresetGuidedInvalid"));
}
