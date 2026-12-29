using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact local composition of related generated pickups, one delivery and optional matching mission HUD.</summary>
internal sealed record CollectionDeliveryEditShape(GraphDocument Source,QuestTurnInEditShape Quest,CollectibleEditShape[] Pickups,MissionHudEditShape? Hud)
{
    internal int Amount=>Pickups[0].Initial.Amount;
    internal string Prefix=>Pickups[0].Initial.Prefix;
    internal Guid[] Entities=>Pickups.Select(p=>p.Trigger).ToArray();
    internal int Total=>Pickups.Length*Amount;
    internal int MaximumRequired(int amount)=>Math.Min(Total,Pickups.Length*Math.Clamp(amount,0,100));
    internal bool Accepts(QuestTurnInEditValues values)=>values.IsValid&&values.Pickups is {} pickup&&
        pickup.Entities.SequenceEqual(Entities)&&new CollectibleScriptSettings(Quest.StockKey,pickup.Amount,pickup.Prefix).IsValid&&
        values.Required<=MaximumRequired(pickup.Amount)&&
        (Quest.RewardKey is null?values.RewardAmount==0:values.RewardAmount>0)&&
        (Hud is null?values.Hud is null:values.Hud is {} edit&&edit.Entry==Hud.Entry&&Hud.Accepts(edit.Apply(Hud,values.Required)));
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _deliveryEditSource;
    private ForgeSceneManifest? _deliveryEditScene;
    private CollectionDeliveryEditShape[] _deliveryEdits=[];

    /// <summary>Recognize only a bounded eligible local group, exactly one stock consumer and all known local stock writers.</summary>
    internal CollectionDeliveryEditShape[] CollectionDeliveryEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_deliveryEditSource,Document)&&ReferenceEquals(_deliveryEditScene,scene))return _deliveryEdits;
        _deliveryEditSource=Document;_deliveryEditScene=scene;
        var quests=QuestTurnInEdits(scene);var pickups=CollectibleEdits(scene);
        var usage=SceneSessionKeyCatalog.Collect(Document,SceneHud.Read(scene),scene.Entities);
        Guid? actor=ScenePlayer.Read(scene).Id;
        if(scene.Entities.SingleOrDefault(e=>e.Id==actor) is not {} player||SceneBox2D.Read(player) is not {} body)
            return _deliveryEdits=[];
        CollectionDeliveryEditShape? Recognize(QuestTurnInEditShape quest)
        {
            if(quest.Repeatable||quest.Action is not (QuestTurnInAction.Stay or QuestTurnInAction.Win)||
                quests.Count(q=>q.StockKey==quest.StockKey)!=1||
                scene.Entities.SingleOrDefault(e=>e.Id==quest.Trigger) is not {} receiver||SceneBox2D.Read(receiver) is not {} receiverZone||!body.CanCollide(receiverZone))
                return null;
            var group=pickups.Where(p=>p.Initial.CounterKey==quest.StockKey).OrderBy(p=>p.Trigger).ToArray();
            if(group.Length is <2 or >CollectibleGroupSettings.MaximumItems||
                group.Any(p=>p.Initial.Capacity.HasValue||p.Initial.Amount!=group[0].Initial.Amount||p.Initial.Prefix!=group[0].Initial.Prefix||
                    scene.Entities.SingleOrDefault(e=>e.Id==p.Trigger) is not {} item||SceneBox2D.Read(item) is not {} zone||!body.CanCollide(zone))||
                usage.Any(k=>k.Key==quest.StockKey&&k.BehaviourWrites>0)||
                !Document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt&&ReadValue(n,"key")==quest.StockKey)
                    .Select(n=>n.Id).ToHashSet().SetEquals(group.Select(p=>p.Award).Append(quest.Spend))||
                quest.Required>group.Length*group[0].Initial.Amount)
                return null;
            var linked=LinkedQuestMissionHuds(scene,quest);
            if(linked.Length>1||linked.Length==1&&linked[0].Initial.ProgressThreshold!=quest.Required)return null;
            return new(Document,quest,group,linked.SingleOrDefault());
        }
        return _deliveryEdits=quests.Select(Recognize).OfType<CollectionDeliveryEditShape>().ToArray();
    }

    /// <summary>Apply pickup balancing and delivery/HUD changes atomically through the existing guarded editors.</summary>
    internal bool ApplyCollectionDeliveryEdit(ForgeSceneManifest scene,CollectionDeliveryEditShape shape,QuestTurnInEditValues values)
    {
        if(!ReferenceEquals(shape.Source,Document)||CollectionDeliveryEdits(scene).SingleOrDefault(s=>s.Quest.Entry==shape.Quest.Entry) is not {} current||
            current.Quest.Trigger!=shape.Quest.Trigger||!current.Entities.SequenceEqual(shape.Entities)||!current.Accepts(values)||values.Pickups is not {} pickups)
            throw new InvalidOperationException(EditorLocalization.Get("ScriptCollectionDeliveryEditUnsupported"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        bool pickupChanged=next.ApplyCollectibleEdit(scene,next.Document,pickups);
        var quest=next.QuestTurnInEdits(scene).Single(q=>q.Entry==current.Quest.Entry);
        bool deliveryChanged=next.ApplyQuestTurnInEdit(scene,quest,values with{Pickups=null});
        if(!pickupChanged&&!deliveryChanged)return false;
        _=next.Compile();Change(next.Document);return true;
    }
}
