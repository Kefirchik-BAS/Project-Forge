using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>One repeatable storage station, with both capacity guards preceding atomic transfers.</summary>
    internal Guid AttachStorageTransfer(ForgeSceneManifest scene,ForgeSceneEntity entity,StorageTransferSettings options)
    {
        if(!options.SourcesAvailable(scene,entity,Document)||!_triggers.Contains(entity.Id)||!_sceneEntities.Contains(entity.Id)||
            new[]{options.DepositButton,options.WithdrawButton}.OfType<Guid>().Any(id=>!_sceneButtons.Contains(id)))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptStorageInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+360;
        if(y>97800||Document.Connections.Length+40>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string root=EditorLocalization.Get("ScriptInteractionNear")+" "+entity.Id.ToString("N"),name=root;
        for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
        Guid inside=next.AddVariable(name,0);
        Guid Node(string type,double x,double row,string text="",Guid? reference=null,int value=0,string? operation=null)
        {
            var id=next.AddNode(type,x,row);
            if(type!=GraphNodeTypes.End)next.SetProperties(id,text,reference,value,sessionOperation:operation);
            return id;
        }
        void Link(params Guid[] ids){for(int i=1;i<ids.Length;i++)next.Connect(ids[i-1],"out",ids[i]);}
        var enter=Node(GraphNodeTypes.TriggerEnter,40,y,reference:entity.Id);
        Link(enter,Node(GraphNodeTypes.SetInt,320,y,reference:inside,value:1),Node(GraphNodeTypes.Message,600,y,options.NearPrompt),Node(GraphNodeTypes.End,880,y));
        Link(Node(GraphNodeTypes.TriggerExit,40,y+260,reference:entity.Id),Node(GraphNodeTypes.SetInt,320,y+260,reference:inside),Node(GraphNodeTypes.End,600,y+260));
        var outside=Node(GraphNodeTypes.Message,600,y+520,EditorLocalization.Get("ScriptStorageOutside"));
        Link(outside,Node(GraphNodeTypes.End,880,y+520));
        Transfer(true,y+800);Transfer(false,y+1500);
        _=next.Compile();Change(next.Document);return enter;

        void Transfer(bool deposit,double row)
        {
            string from=deposit?options.CarryKey:options.StoredKey,to=deposit?options.StoredKey:options.CarryKey;
            string? key=deposit?options.DepositKey:options.WithdrawKey;
            Guid? button=deposit?options.DepositButton:options.WithdrawButton;
            var near=Node(GraphNodeTypes.BranchIntEq,320,row,reference:inside,value:1);
            if(key is not null)Link(Node(GraphNodeTypes.KeyDown,40,row,key),near);
            if(button is Guid hud)Link(Node(GraphNodeTypes.UiClick,40,row+200,reference:hud),near);
            next.Connect(near,"false",outside);
            var enough=Node(GraphNodeTypes.BranchSessionInt,600,row,from,value:options.Amount,operation:"ge");
            var capacity=Node(GraphNodeTypes.BranchSessionInt,880,row,to,value:options.Limit(deposit)-options.Amount,operation:"le");
            next.Connect(near,"true",enough);next.Connect(enough,"true",capacity);
            var missing=Node(GraphNodeTypes.Message,880,row+240,options.Missing(deposit));
            next.Connect(enough,"false",missing);Link(missing,Node(GraphNodeTypes.End,1160,row+240));
            var full=Node(GraphNodeTypes.Message,1160,row+440,options.Full(deposit));
            next.Connect(capacity,"false",full);Link(full,Node(GraphNodeTypes.End,1440,row+440));
            var spend=Node(GraphNodeTypes.CommandSessionInt,1160,row,from,value:options.Amount,operation:"subtract");
            var add=Node(GraphNodeTypes.CommandSessionInt,1440,row,to,value:options.Amount,operation:"add");
            next.Connect(capacity,"true",spend);
            // Existing graph transaction publishes both session changes only after the whole dispatch succeeds.
            Link(spend,add,Node(GraphNodeTypes.Message,1720,row,options.Success(deposit)),Node(GraphNodeTypes.End,2000,row));
            if(next.NotesEditable)next.SetNodeNote(add,EditorLocalization.Get("ScriptStorageAtomicNote"));
        }
    }
}
