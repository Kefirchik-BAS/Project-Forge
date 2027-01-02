using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Author a proximity-gated, one-time inventory delivery or repeatable exchange as a single graph edit.
    /// All session writes commit together, before the optional terminal game command.</summary>
    internal Guid AttachQuestTurnIn(ForgeSceneManifest scene,ForgeSceneEntity entity,QuestTurnInSettings options)
    {
        Guid trigger=entity.Id;
        if(!options.IsValid)throw new InvalidOperationException(EditorLocalization.Get(options.Repeatable?"ScriptExchangeInvalid":"ScriptQuestInvalid"));
        if(!options.SourcesAvailable(scene,entity,Document,_sceneTargets)||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger)||
            options.Button is Guid buttonId&&!_sceneButtons.Contains(buttonId))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptQuestUnavailable"));
        // All changes are confined to a private candidate; old start, key, trigger and button events remain intact.
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(node=>node.Position.Y)+360;
        if(y>98800||Document.Connections.Length+(options.RewardKey is null?28:34)>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var inside=Local("ScriptInteractionNear");
        var amount=Local("ScriptObjectiveSnapshot");
        var enter=next.AddNode(GraphNodeTypes.TriggerEnter,40,y);next.SetProperties(enter,"",trigger,0);
        var enterFlag=next.AddNode(GraphNodeTypes.SetInt,320,y);next.SetProperties(enterFlag,"",inside,1);
        var enterPrompt=Message(options.NearPrompt,880,y+160);
        var enterEnd=next.AddNode(GraphNodeTypes.End,1160,y);
        next.Connect(enter,"out",enterFlag);
        if(options.Repeatable)next.Connect(enterFlag,"out",enterPrompt);
        else
        {
            var enterDone=Session(GraphNodeTypes.BranchSessionInt,options.CompletionKey,"ge",1,600,y);
            var enterAlready=Message(EditorLocalization.Get("ScriptQuestAlready"),880,y);
            next.Connect(enterFlag,"out",enterDone);next.Connect(enterDone,"true",enterAlready);
            next.Connect(enterDone,"false",enterPrompt);next.Connect(enterAlready,"out",enterEnd);
        }
        next.Connect(enterPrompt,"out",enterEnd);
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
        var outside=Message(EditorLocalization.Get(options.Repeatable?"ScriptExchangeOutside":"ScriptQuestOutside"),600,y+240);
        var enough=Session(GraphNodeTypes.BranchSessionInt,options.CounterKey,"ge",options.Required,880,y);
        var waiting=next.AddNode(GraphNodeTypes.End,1720,y+240);
        next.Connect(near,"false",outside);
        if(options.Repeatable)next.Connect(near,"true",enough);
        else
        {
            var complete=Session(GraphNodeTypes.BranchSessionInt,options.CompletionKey,"ge",1,600,y);
            var already=Message(EditorLocalization.Get("ScriptQuestAlready"),880,y+480);
            next.Connect(near,"true",complete);next.Connect(complete,"true",already);
            next.Connect(complete,"false",enough);next.Connect(already,"out",waiting);
        }
        var read=next.AddNode(GraphNodeTypes.LoadSessionInt,1160,y+240);next.SetProperties(read,options.CounterKey,amount,0);
        var missing=next.AddNode(GraphNodeTypes.MessageInt,1440,y+240);next.SetProperties(missing,options.MissingPrefix,amount,0);
        next.Connect(enough,"false",read);next.Connect(read,"out",missing);
        var spend=Session(GraphNodeTypes.CommandSessionInt,options.CounterKey,"subtract",options.Required,1160,y);
        var commitTail=spend;
        if(!options.Repeatable)
        {
            var mark=Session(GraphNodeTypes.CommandSessionInt,options.CompletionKey,"set",1,1440,y);
            next.Connect(spend,"out",mark);commitTail=mark;
        }
        var success=Message(options.SuccessText,1720,y);
        if(options.RewardKey is { } rewardKey)
        {
            // Reject an unrepresentable reward before any stock/flag writes. The
            // successful writes still share one graph transaction (including key quota faults).
            var capacity=Session(GraphNodeTypes.BranchSessionInt,rewardKey,"le",int.MaxValue-options.RewardAmount,1160,y-160);
            var overflow=Message(EditorLocalization.Get("ScriptQuestRewardFull"),1440,y-160);
            var award=Session(GraphNodeTypes.CommandSessionInt,rewardKey,"add",options.RewardAmount,1720,y-160);
            var overflowEnd=next.AddNode(GraphNodeTypes.End,1720,y-320);
            next.Connect(enough,"true",capacity);next.Connect(capacity,"true",spend);
            next.Connect(capacity,"false",overflow);next.Connect(overflow,"out",overflowEnd);
            next.Connect(commitTail,"out",award);next.Connect(award,"out",success);
        }
        else { next.Connect(enough,"true",spend);next.Connect(commitTail,"out",success); }
        var done=next.AddNode(GraphNodeTypes.End,2280,y);
        next.Connect(outside,"out",waiting);next.Connect(missing,"out",waiting);
        if(options.Action==QuestTurnInAction.Stay)next.Connect(success,"out",done);
        else
        {
            var terminal=next.AddNode(options.Action==QuestTurnInAction.Win?GraphNodeTypes.Win:GraphNodeTypes.ChangeScene,2000,y);
            if(options.Action==QuestTurnInAction.ChangeScene)next.SetProperties(terminal,"",options.Destination,0);
            next.Connect(success,"out",terminal);next.Connect(terminal,"out",done);
        }
        if(next.NotesEditable)
        {
            next.SetNodeNote(near,EditorLocalization.Get(options.Repeatable?"ScriptExchangeNearNote":"ScriptQuestNearNote"));
            next.SetNodeNote(commitTail,EditorLocalization.Get(options.Repeatable?"ScriptExchangeAtomicNote":options.RewardKey is null?"ScriptQuestAtomicNote":"ScriptQuestRewardAtomicNote"));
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
