using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Refresh an independent decorative sprite from shared state at Start and every 15 fixed ticks, one undo.</summary>
    internal Guid InsertStateIndicatorRecipe(ForgeSceneManifest scene,StateIndicatorRecipeSettings options)
    {
        if(!options.IsValid)throw new InvalidOperationException(EditorLocalization.Get("GraphIndicatorInvalid"));
        if(!options.TargetAvailable(scene,Document)||!_sceneEntities.Contains(options.TargetId))
            throw new InvalidOperationException(EditorLocalization.Get("GraphIndicatorNeedsTarget"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+360;
        if(y>99000||Document.Connections.Length+10>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string label=EditorLocalization.Get("GraphIndicatorFunction"),name=label;
        for(int i=2;next.LocalFunctions().Any(f=>string.Equals(f.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=label+" "+i;
        Guid entry=next.AddFunction(name,40,y+320,1160);
        Guid function=next.LocalFunctions().Single(f=>f.EntryNodeId==entry).Id;
        Guid result=next.Document.Connections.Single(e=>e.FromNodeId==entry&&e.FromPortId=="out").ToNodeId;
        var condition=next.AddNode(GraphNodeTypes.BranchSessionInt,320,y+320);
        next.SetProperties(condition,options.StateKey,null,options.Threshold,sessionOperation:"ge");
        var met=Visibility(options.ShowWhenMet,y+320);
        var unmet=Visibility(!options.ShowWhenMet,y+580);
        next.Connect(entry,"out",condition);next.Connect(condition,"true",met);next.Connect(condition,"false",unmet);
        next.Connect(met,"out",result);next.Connect(unmet,"out",result);

        // Refresh from the carried state before the old Start, then observe later writes through a separate timer.
        var existing=next.Document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start);
        Guid start=existing?.Id??next.AddNode(GraphNodeTypes.Start,40,y);
        Guid continuation=existing is null?next.AddNode(GraphNodeTypes.End,880,y):
            next.Document.Connections.SingleOrDefault(e=>e.FromNodeId==start&&e.FromPortId=="out")?.ToNodeId
            ??throw new InvalidOperationException(EditorLocalization.Get("GraphMissionStartIncomplete"));
        var call=next.AddNode(GraphNodeTypes.CallFunction,320,y,function);
        next.Connect(start,"out",call);next.Connect(call,"out",continuation);
        var timer=next.AddNode(GraphNodeTypes.Timer,40,y+140);
        next.SetProperties(timer,"",null,StateIndicatorRecipeSettings.RefreshTicks,repeat:true);
        var timerCall=next.AddNode(GraphNodeTypes.CallFunction,320,y+140,function);
        var end=next.AddNode(GraphNodeTypes.End,600,y+140);
        next.Connect(timer,"out",timerCall);next.Connect(timerCall,"out",end);
        if(next.NotesEditable)
        {
            next.SetNodeNote(entry,EditorLocalization.Get("GraphIndicatorFunctionNote"));
            next.SetNodeNote(timer,EditorLocalization.Get("GraphMissionTimerNote"));
        }
        _=next.Compile();Change(next.Document);return entry;

        Guid Visibility(bool visible,double row)
        {
            var id=next.AddNode(GraphNodeTypes.SetVisible,600,row);
            next.SetProperties(id,"",options.TargetId,0,visible:visible);return id;
        }
    }
}
