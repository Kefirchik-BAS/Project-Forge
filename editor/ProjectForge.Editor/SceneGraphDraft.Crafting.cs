using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Attach one repeatable two-material craft. Both inputs and output capacity are checked before any write.</summary>
    internal Guid AttachCrafting(ForgeSceneManifest scene,ForgeSceneEntity entity,CraftingSettings options)
    {
        Guid trigger=entity.Id;
        if(!options.SourcesAvailable(scene,entity,Document)||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger)||
            options.Button is Guid button&&!_sceneButtons.Contains(button))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptCraftInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(node=>node.Position.Y)+360;
        if(y>98600||Document.Connections.Length+(options.OutputCapacity.HasValue?38:36)>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        Guid Local(string label)
        {
            string root=EditorLocalization.Get(label)+" "+trigger.ToString("N"),name=root;
            for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            return next.AddVariable(name,0);
        }
        Guid Node(string type,double x,double py,string text="",Guid? reference=null,int value=0,string? operation=null)
        {
            var id=next.AddNode(type,x,py);
            if(type!=GraphNodeTypes.End)next.SetProperties(id,text,reference,value,sessionOperation:operation);
            return id;
        }
        void Link(params Guid[] ids){for(int i=1;i<ids.Length;i++)next.Connect(ids[i-1],"out",ids[i]);}
        var inside=Local("ScriptInteractionNear");var available=Local("ScriptObjectiveSnapshot");
        var enter=Node(GraphNodeTypes.TriggerEnter,40,y,reference:trigger);
        Link(enter,Node(GraphNodeTypes.SetInt,320,y,reference:inside,value:1),
            Node(GraphNodeTypes.Message,600,y,options.NearPrompt),Node(GraphNodeTypes.End,880,y));
        Link(Node(GraphNodeTypes.TriggerExit,40,y+320,reference:trigger),Node(GraphNodeTypes.SetInt,320,y+320,reference:inside),
            Node(GraphNodeTypes.End,600,y+320));
        y+=640;
        var near=Node(GraphNodeTypes.BranchIntEq,320,y,reference:inside,value:1);
        if(options.Key is {} key)Link(Node(GraphNodeTypes.KeyDown,40,y,key),near);
        if(options.Button is Guid hud)Link(Node(GraphNodeTypes.UiClick,40,y+200,reference:hud),near);
        var first=Node(GraphNodeTypes.BranchSessionInt,600,y,options.FirstKey,value:options.FirstAmount,operation:"ge");
        var second=Node(GraphNodeTypes.BranchSessionInt,880,y,options.SecondKey,value:options.SecondAmount,operation:"ge");
        var capacity=Node(GraphNodeTypes.BranchSessionInt,1160,y,options.OutputKey,value:options.Capacity-options.OutputAmount,operation:"le");
        next.Connect(near,"true",first);next.Connect(first,"true",second);
        Guid? nonnegative=null;
        if(options.OutputCapacity.HasValue)
        {
            nonnegative=Node(GraphNodeTypes.BranchSessionInt,1160,y-180,options.OutputKey,value:0,operation:"ge");
            next.Connect(second,"true",nonnegative.Value);next.Connect(nonnegative.Value,"true",capacity);
        }
        else next.Connect(second,"true",capacity);
        var outside=Node(GraphNodeTypes.Message,600,y+240,EditorLocalization.Get("ScriptCraftOutside"));
        next.Connect(near,"false",outside);Link(outside,Node(GraphNodeTypes.End,880,y+240));
        void Missing(Guid condition,string stock,int amount,double py)
        {
            var read=Node(GraphNodeTypes.LoadSessionInt,1160,py,stock,available);
            var message=Node(GraphNodeTypes.MessageInt,1440,py,options.Missing(stock,amount),available);
            next.Connect(condition,"false",read);Link(read,message,Node(GraphNodeTypes.End,1720,py));
        }
        Missing(first,options.FirstKey,options.FirstAmount,y+480);
        Missing(second,options.SecondKey,options.SecondAmount,y+720);
        var full=Node(GraphNodeTypes.Message,1440,y+240,EditorLocalization.Get("ScriptQuestRewardFull"));
        next.Connect(capacity,"false",full);
        if(nonnegative is Guid lower)next.Connect(lower,"false",full);
        Link(full,Node(GraphNodeTypes.End,1720,y+240));
        var spendFirst=Node(GraphNodeTypes.CommandSessionInt,1440,y,options.FirstKey,value:options.FirstAmount,operation:"subtract");
        var spendSecond=Node(GraphNodeTypes.CommandSessionInt,1720,y,options.SecondKey,value:options.SecondAmount,operation:"subtract");
        var produce=Node(GraphNodeTypes.CommandSessionInt,2000,y,options.OutputKey,value:options.OutputAmount,operation:"add");
        next.Connect(capacity,"true",spendFirst);
        // Existing graph session transaction commits all three operations together, including when a key quota faults.
        Link(spendFirst,spendSecond,produce,Node(GraphNodeTypes.Message,2280,y,options.SuccessText),Node(GraphNodeTypes.End,2560,y));
        if(next.NotesEditable)next.SetNodeNote(produce,EditorLocalization.Get("ScriptCraftAtomicNote"));
        _=next.Compile();Change(next.Document);return enter;
    }
}
