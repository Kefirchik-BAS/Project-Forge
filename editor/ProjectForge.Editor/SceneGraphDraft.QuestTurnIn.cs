using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Author a proximity-gated, one-time inventory delivery as a single graph edit.
    /// Both session writes commit together, before the optional terminal game command.</summary>
    internal Guid AttachQuestTurnIn(ForgeSceneManifest scene,ForgeSceneEntity entity,QuestTurnInSettings options)
    {
        Guid trigger=entity.Id;
        if(!options.IsValid)throw new InvalidOperationException(EditorLocalization.Get("ScriptQuestInvalid"));
        if(!options.SourcesAvailable(scene,entity,Document,_sceneTargets)||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger)||
            options.Button is Guid buttonId&&!_sceneButtons.Contains(buttonId))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptQuestUnavailable"));
        // All changes are confined to a private candidate; old start, key, trigger and button events remain intact.
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(node=>node.Position.Y)+360;
        if(y>98800||Document.Connections.Length+28>GraphCompiler.MaxNodes*2)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var inside=Local("ScriptInteractionNear");
        var amount=Local("ScriptObjectiveSnapshot");
        var enter=next.AddNode(GraphNodeTypes.TriggerEnter,40,y);next.SetProperties(enter,"",trigger,0);
        var enterFlag=next.AddNode(GraphNodeTypes.SetInt,320,y);next.SetProperties(enterFlag,"",inside,1);
        var enterDone=Session(GraphNodeTypes.BranchSessionInt,options.CompletionKey,"ge",1,600,y);
        var enterPrompt=Message(options.NearPrompt,880,y+160);
        var enterAlready=Message(EditorLocalization.Get("ScriptQuestAlready"),880,y);
        var enterEnd=next.AddNode(GraphNodeTypes.End,1160,y);
        next.Connect(enter,"out",enterFlag);next.Connect(enterFlag,"out",enterDone);
        next.Connect(enterDone,"true",enterAlready);next.Connect(enterDone,"false",enterPrompt);
        next.Connect(enterAlready,"out",enterEnd);next.Connect(enterPrompt,"out",enterEnd);
        var exit=next.AddNode(GraphNodeTypes.TriggerExit,40,y+320);next.SetProperties(exit,"",trigger,0);
        var exitFlag=next.AddNode(GraphNodeTypes.SetInt,320,y+320);next.SetProperties(exitFlag,"",inside,0);
        var exitEnd=next.AddNode(GraphNodeTypes.End,600,y+320);
        next.Connect(exit,"out",exitFlag);next.Connect(exitFlag,"out",exitEnd);

        // Independent, fresh keyboard and HUD edges converge in a single transaction-protected flow.
        y+=640;
        var near=next.AddNode(GraphNodeTypes.BranchIntEq,320,y);next.SetProperties(near,"",inside,1);
        if(options.Key is { } key)
        {
            var entry=next.AddNode(GraphNodeTypes.KeyDown,40,y);next.SetProperties(entry,key,null,0);next.Connect(entry,"out",near);
        }
        if(options.Button is Guid button)
        {
            var entry=next.AddNode(GraphNodeTypes.UiClick,40,y+(options.Key is null?0:200));
            next.SetProperties(entry,"",button,0);next.Connect(entry,"out",near);
        }
        var outside=Message(EditorLocalization.Get("ScriptQuestOutside"),600,y+240);
        var complete=Session(GraphNodeTypes.BranchSessionInt,options.CompletionKey,"ge",1,600,y);
        var already=Message(EditorLocalization.Get("ScriptQuestAlready"),880,y+480);
        var enough=Session(GraphNodeTypes.BranchSessionInt,options.CounterKey,"ge",options.Required,880,y);
        next.Connect(near,"false",outside);next.Connect(near,"true",complete);next.Connect(complete,"true",already);next.Connect(complete,"false",enough);
        var read=next.AddNode(GraphNodeTypes.LoadSessionInt,1160,y+240);next.SetProperties(read,options.CounterKey,amount,0);
        var missing=next.AddNode(GraphNodeTypes.MessageInt,1440,y+240);next.SetProperties(missing,options.MissingPrefix,amount,0);
        next.Connect(enough,"false",read);next.Connect(read,"out",missing);
        var spend=Session(GraphNodeTypes.CommandSessionInt,options.CounterKey,"subtract",options.Required,1160,y);
        var mark=Session(GraphNodeTypes.CommandSessionInt,options.CompletionKey,"set",1,1440,y);
        var success=Message(options.SuccessText,1720,y);
        next.Connect(enough,"true",spend);next.Connect(spend,"out",mark);next.Connect(mark,"out",success);
        var done=next.AddNode(GraphNodeTypes.End,2280,y);
        var waiting=next.AddNode(GraphNodeTypes.End,1720,y+240);
        next.Connect(outside,"out",waiting);next.Connect(already,"out",waiting);next.Connect(missing,"out",waiting);
        if(options.Action==QuestTurnInAction.Stay)next.Connect(success,"out",done);
        else
        {
            var terminal=next.AddNode(options.Action==QuestTurnInAction.Win?GraphNodeTypes.Win:GraphNodeTypes.ChangeScene,2000,y);
            if(options.Action==QuestTurnInAction.ChangeScene)next.SetProperties(terminal,"",options.Destination,0);
            next.Connect(success,"out",terminal);next.Connect(terminal,"out",done);
        }
        if(next.NotesEditable)
        {
            next.SetNodeNote(near,EditorLocalization.Get("ScriptQuestNearNote"));
            next.SetNodeNote(mark,EditorLocalization.Get("ScriptQuestAtomicNote"));
        }
        _=next.Compile();
        Change(next.Document);
        return enter;

        Guid Local(string label)
        {
            string root=EditorLocalization.Get(label)+" "+trigger.ToString("N"),name=root;
            for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            return next.AddVariable(name,0);
        }

        Guid Message(string text,double x,double py)
        {
            Guid id=next.AddNode(GraphNodeTypes.Message,x,py);next.SetProperties(id,text,null,0);return id;
        }

        Guid Session(string type,string key,string operation,int value,double x,double py)
        {
            Guid id=next.AddNode(type,x,py);next.SetProperties(id,key,null,value,sessionOperation:operation);return id;
        }
    }
}
