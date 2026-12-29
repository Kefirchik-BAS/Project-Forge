using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Recognized finite local key source and a read-only portal, optionally with its exact mission caption.</summary>
internal sealed record CollectionPortalEditShape(GraphDocument Source,LockedPortalEditShape Portal,CollectibleEditShape[] Pickups,MissionHudEditShape? Mission)
{
    internal int Amount=>Pickups[0].Initial.Amount;
    internal string Prefix=>Pickups[0].Initial.Prefix;
    internal Guid[] Entities=>Pickups.Select(p=>p.Trigger).ToArray();
    internal int MaximumRequired(int amount)=>Pickups.Length*Math.Min(Amount,Math.Clamp(amount,0,100));
    internal bool Accepts(CollectionPortalEditValues values)=>new CollectibleScriptSettings(Portal.CounterKey,values.Amount,values.Prefix).IsValid&&
        values.Required>=1&&values.Required<=MaximumRequired(values.Amount)&&
        (Portal.Initial with{Required=values.Required,BlockMessage=values.Hint}).IsValid&&
        (Mission is null?values.InitialCaption is null:GraphNodeTypes.ValidHudText(values.InitialCaption));
    internal CollectionPortalEditValues Initial=>new(Amount,Prefix,Portal.Required,Portal.Hint,Mission?.Initial.InitialText);
}
internal sealed record CollectionPortalEditValues(int Amount,string Prefix,int Required,string Hint,string? InitialCaption);

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _collectionPortalSource;
    private ForgeSceneManifest? _collectionPortalScene;
    private CollectionPortalEditShape[] _collectionPortalEdits=[];
#if FORGE_EDITOR_TEST
    // A cold independent draft can still run the prior full scan for exact A/B coverage.
    internal bool PreviousCollectionPortalScanForSmoke {get;set;}
#endif

    /// <summary>Only complete eligible local groups, one portal and all known writers/condition readers may be linked.</summary>
    internal CollectionPortalEditShape[] CollectionPortalEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_collectionPortalSource,Document)&&ReferenceEquals(_collectionPortalScene,scene))return _collectionPortalEdits;
        _collectionPortalSource=Document;_collectionPortalScene=scene;
#if FORGE_EDITOR_TEST
        bool fast=!PreviousCollectionPortalScanForSmoke;
#else
        const bool fast=true;
#endif
        // Every recognized locked portal has both these exact node types. Unrelated graphs need no shape/key scans.
        if(fast)
        {
            bool transition=false,trigger=false;
            foreach(var node in Document.Nodes)
            {
                transition|=node.NodeTypeId==GraphNodeTypes.ChangeScene;
                trigger|=node.NodeTypeId==GraphNodeTypes.TriggerEnter;
                if(transition&&trigger)break;
            }
            if(!transition||!trigger)return _collectionPortalEdits=[];
        }
        var portals=LockedPortalEdits(scene);
        if(fast&&portals.Length==0)return _collectionPortalEdits=[];
        var pickups=CollectibleEdits(scene);
        // The existing recipe requires at least two recognized pickups with the portal's exact key.
        // Leave every subsequent topology, writer, layer, capacity, threshold and HUD guard intact.
        if(fast)
        {
            if(pickups.Length<2)return _collectionPortalEdits=[];
            bool matchingGroup=false;
            foreach(var portal in portals)
            {
                int matches=0;
                foreach(var pickup in pickups)
                    if(pickup.Initial.CounterKey==portal.CounterKey&&++matches>=2){matchingGroup=true;break;}
                if(matchingGroup)break;
            }
            if(!matchingGroup)return _collectionPortalEdits=[];
        }
        var usage=SceneSessionKeyCatalog.Collect(Document,SceneHud.Read(scene),scene.Entities);
        var missions=!SupportedFunctions(Document.Functions)?Array.Empty<MissionHudEditShape>():LocalFunctions().Select(f=>RecognizeMissionHudEdit(scene,f,true)).OfType<MissionHudEditShape>().ToArray();
        if(scene.Entities.SingleOrDefault(e=>e.Id==ScenePlayer.Read(scene).Id) is not {} actor||SceneBox2D.Read(actor) is not {} body)
            return _collectionPortalEdits=[];
        CollectionPortalEditShape? Recognize(LockedPortalEditShape portal)
        {
            string key=portal.CounterKey;
            var group=pickups.Where(p=>p.Initial.CounterKey==key).OrderBy(p=>p.Trigger).ToArray();
            if(portals.Count(p=>p.CounterKey==key)!=1||group.Length is <2 or >CollectibleGroupSettings.MaximumItems||
                group.Any(p=>p.Initial.Capacity.HasValue||p.Initial.Amount!=group[0].Initial.Amount||p.Initial.Prefix!=group[0].Initial.Prefix||
                    scene.Entities.SingleOrDefault(e=>e.Id==p.Trigger) is not {} item||SceneBox2D.Read(item) is not {} zone||!body.CanCollide(zone))||
                scene.Entities.SingleOrDefault(e=>e.Id==portal.Trigger) is not {} station||SceneBox2D.Read(station) is not {} receiver||!body.CanCollide(receiver)||
                portal.Required>group.Length*group[0].Initial.Amount||usage.Any(k=>k.Key==key&&k.BehaviourWrites>0)||
                !Document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt&&ReadValue(n,"key")==key)
                    .Select(n=>n.Id).ToHashSet().SetEquals(group.Select(p=>p.Award)))return null;
            var linked=missions.Where(m=>m.ProgressKey==key||m.ReadyKey==key).ToArray();
            // The common two-counter case: opened route is the intermediate mission, a different resource completes it.
            if(linked.Length>1||linked.Length==1&&(!linked[0].TwoKeys||linked[0].ProgressKey!=key||linked[0].Initial.ProgressThreshold!=portal.Required))return null;
            var conditions=new HashSet<Guid>{portal.Condition};
            if(linked.SingleOrDefault() is {} hud)conditions.Add(hud.ProgressCondition);
            if(!Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&ReadValue(n,"key")==key).Select(n=>n.Id).ToHashSet().SetEquals(conditions))return null;
            return new(Document,portal,group,linked.SingleOrDefault());
        }
        return _collectionPortalEdits=portals.Select(Recognize).OfType<CollectionPortalEditShape>().ToArray();
    }

    /// <summary>Publish all approved amount, threshold and caption literals in one history entry, never rewriting saves.</summary>
    internal bool ApplyCollectionPortalEdit(ForgeSceneManifest scene,CollectionPortalEditShape shape,CollectionPortalEditValues values)
    {
        if(!ReferenceEquals(shape.Source,Document)||CollectionPortalEdits(scene).SingleOrDefault(s=>s.Portal.Entry==shape.Portal.Entry) is not {} current||
            !current.Entities.SequenceEqual(shape.Entities)||!current.Accepts(values))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptCollectionPortalInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        bool pickup=next.ApplyCollectibleEdit(scene,next.Document,new(current.Entities,values.Amount,values.Prefix));
        var portal=next.LockedPortalEdits(scene).Single(p=>p.Entry==current.Portal.Entry);
        bool gate=next.ApplyLockedPortalEdit(scene,portal,portal.Initial with{Required=values.Required,BlockMessage=values.Hint});
        var candidate=next.Document;
        if(current.Mission is {} hud)
        {
            var changes=hud.Changes(hud.Initial with{ProgressThreshold=values.Required,InitialText=values.InitialCaption!}).ToDictionary(c=>c.Id);
            if(changes.Count>0)candidate=candidate with{Nodes=candidate.Nodes.Select(n=>changes.TryGetValue(n.Id,out var change)?n with
                {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){[change.Property]=change.After}}:n).ToArray()};
        }
        if(!pickup&&!gate&&ReferenceEquals(candidate,Document))return false;
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
