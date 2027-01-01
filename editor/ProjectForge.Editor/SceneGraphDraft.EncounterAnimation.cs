using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Bind the four committed encounter states to exact existing clip UUIDs on one NPC.</summary>
internal sealed record EncounterAnimationSettings(Guid EntityId,string StateKey,Guid[] Clips)
{
    internal bool IsValid=>EntityId!=Guid.Empty&&GraphNodeTypes.IsSessionWatchKey(StateKey)&&
        Clips is {Length:4}&&Clips.All(id=>id!=Guid.Empty);

    /// <summary>NPC frames advance independently of player movement. Completion transitions would override the selected state.</summary>
    internal static NamedSpriteClip[] AvailableClips(ForgeSceneEntity entity)=>
        SceneAnimationLibrary.Read(entity)?.Clips.Where(clip=>!clip.Clip.MotionOnly&&
            (clip.Clip.Loop||clip.NextId is null)).ToArray()??[];

    /// <summary>For unknown state, select the authored default only when it is safe for independent NPC playback.</summary>
    internal static Guid? FallbackClip(ForgeSceneEntity entity)
    {
        var library=SceneAnimationLibrary.Read(entity);
        return library is not null&&AvailableClips(entity).Any(c=>c.Id==library.DefaultId)?library.DefaultId:null;
    }

    /// <summary>Only a live nonphysical NPC with a single known state writer can own the animation route.</summary>
    internal static ForgeSceneEntity[] AvailableEntities(ForgeSceneManifest scene,GraphDocument source)
    {
        if(ScenePlayer.Read(scene).Id is not Guid player||!scene.Entities.Any(e=>e.Id==player&&e.Enabled))return [];
        var owned=source.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.SelectAnimation or GraphNodeTypes.ControlAnimation)
            .Select(n=>SceneGraphDraft.ReadId(n,"entity_id")).OfType<Guid>().ToHashSet();
        // Inspect even disabled authored writers conservatively; enabling them later must not create ambiguous state.
        var keys=SceneSessionKeyCatalog.Collect(source,SceneHud.Read(scene),scene.Entities)
            .ToDictionary(k=>k.Key,StringComparer.Ordinal);
        return scene.Entities.Where(e=>e.Enabled&&e.Id!=player&&!owned.Contains(e.Id)&&SceneBox2D.Read(e) is null&&
            SceneDecorBehaviour.Read(e) is {Mode:"encounter"} settings&&GraphNodeTypes.IsSessionWatchKey(settings.StateKey)&&
            keys.TryGetValue(settings.StateKey,out var usage)&&usage.GraphWrites==0&&usage.BehaviourWrites==1&&AvailableClips(e).Length>0).ToArray();
    }

    /// <summary>Re-read the exact current scene, key, graph ownership and clip eligibility before insertion.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument source)
    {
        if(!IsValid||AvailableEntities(scene,source).SingleOrDefault(e=>e.Id==EntityId) is not {} entity||
            SceneDecorBehaviour.Read(entity) is not {Mode:"encounter"} behaviour||behaviour.StateKey!=StateKey)return false;
        var available=AvailableClips(entity).Select(c=>c.Id).ToHashSet();
        return Clips.All(available.Contains);
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Generate one shared read-only function for scene startup and any committed state change.
    /// The original Start continuation, scene, authored clips and all other event routes remain intact.</summary>
    internal Guid InsertEncounterAnimation(ForgeSceneManifest scene,EncounterAnimationSettings options)
    {
        if(!options.SourcesAvailable(scene,Document)||!_sceneEntities.Contains(options.EntityId)||
            !_sceneAnimations.Contains(options.EntityId)||!_animationClips.TryGetValue(options.EntityId,out var clips)||
            !options.Clips.All(clips.Contains))
            throw new InvalidOperationException(EditorLocalization.Get("EncounterAnimationUnavailable"));
        var entity=scene.Entities.Single(e=>e.Id==options.EntityId);
        Guid? fallback=EncounterAnimationSettings.FallbackClip(entity);
        if(fallback is Guid defaultClip&&!clips.Contains(defaultClip))
            throw new InvalidOperationException(EditorLocalization.Get("EncounterAnimationUnavailable"));
        var next=CreateIsolatedDraft();double y=Document.Nodes.Length==0?50:Math.Max(50,Document.Nodes.Max(n=>n.Position.Y)+360);
        if(y+1400>100000)throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string label=EditorLocalization.Get("EncounterAnimationFunction"),name=label;
        for(int i=2;next.LocalFunctions().Any(f=>string.Equals(f.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=label+" "+i;
        Guid entry=next.AddFunction(name,40,y+300,1440);
        Guid function=next.LocalFunctions().Single(f=>f.EntryNodeId==entry).Id;
        Guid result=next.Document.Connections.Single(e=>e.FromNodeId==entry&&e.FromPortId=="out").ToNodeId;
        Guid prior=entry;string port="out";
        for(int i=0;i<options.Clips.Length;i++)
        {
            double row=y+300+220*i;
            Guid branch=next.AddNode(GraphNodeTypes.BranchSessionInt,320,row);
            next.SetProperties(branch,options.StateKey,null,i,sessionOperation:"eq");
            next.Connect(prior,port,branch);
            next.Connect(branch,"true",Selection(options.Clips[i],row));
            prior=branch;port="false";
        }
        // Unknown values either select the safe authored default or leave the active clip untouched.
        next.Connect(prior,port,fallback is Guid selected?Selection(selected,y+1180):result);
        var existing=next.Document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start);
        Guid start=existing?.Id??next.AddNode(GraphNodeTypes.Start,40,y);
        Guid continuation=existing is null?next.AddNode(GraphNodeTypes.End,880,y):
            next.Document.Connections.SingleOrDefault(e=>e.FromNodeId==start&&e.FromPortId=="out")?.ToNodeId
            ??throw new InvalidOperationException(EditorLocalization.Get("GraphMissionStartIncomplete"));
        Guid init=next.AddNode(GraphNodeTypes.CallFunction,320,y,function);
        next.Connect(start,"out",init);next.Connect(init,"out",continuation);
        Guid watch=next.AddNode(GraphNodeTypes.SessionIntChanged,40,y+150);
        next.SetProperties(watch,options.StateKey,null,0,sessionOperation:"0");
        Guid watchCall=next.AddNode(GraphNodeTypes.CallFunction,320,y+150,function);
        Guid end=next.AddNode(GraphNodeTypes.End,880,y+150);
        next.Connect(watch,"out",watchCall);next.Connect(watchCall,"out",end);
        if(next.NotesEditable)next.SetNodeNote(entry,EditorLocalization.Get("EncounterAnimationHelp"));
        _=next.Compile();Change(next.Document);return entry;

        Guid Selection(Guid clip,double row)
        {
            Guid id=next.AddNode(GraphNodeTypes.SelectAnimation,880,row);
            next.SetProperties(id,"",options.EntityId,0,animationClipId:clip);next.Connect(id,"out",result);return id;
        }
    }
}
