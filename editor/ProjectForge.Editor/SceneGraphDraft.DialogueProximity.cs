using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Convert a recognized global dialogue to exact passive-zone entry/exit. One undo, no scene mutation.</summary>
    internal Guid InsertDialogueProximity(ForgeSceneManifest scene,DialogueTextShape source,DialogueProximitySettings settings)
    {
        if(!ReferenceEquals(source.Source,Document)||DialogueText() is not { } shape||shape.Topology.Zone.HasValue||
            !settings.IsValid(scene,Document)||!_triggers.Contains(settings.Zone))
            throw new InvalidOperationException(EditorLocalization.Get("DialogueProximityInvalid"));
        var t=shape.Topology;
        // Outside is -1; the existing choice/continue guards already reject it. R needs an explicit nonnegative-state guard.
        // All original dialogue text/condition nodes keep their IDs. Only the Start/R/Reset entry wires are replaced.
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+380;
        if(y>99000||Document.Nodes.Length+14>GraphCompiler.MaxGraphNodes||Document.Connections.Length+18>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        Guid Node(string type,double x,double py,Guid? target=null,int value=0,string text="",bool flag=true)
        {
            Guid node=next.AddNode(type,x,py);
            if(type!=GraphNodeTypes.End)next.SetProperties(node,text,target,value,visible:flag);return node;
        }
        void Link(params Guid[] nodes){for(int i=1;i<nodes.Length;i++)next.Connect(nodes[i-1],"out",nodes[i]);}
        var enter=Node(GraphNodeTypes.TriggerEnter,40,y,settings.Zone);
        var exit=Node(GraphNodeTypes.TriggerExit,40,y+260,settings.Zone);
        var outside=Node(GraphNodeTypes.SetInt,340,y+260,t.State,-1);
        Guid caption=ReadId(Document.Nodes.Single(n=>n.Id==shape.Welcome),"element_id")!.Value;
        var prompt=Node(GraphNodeTypes.SetHudText,640,y+260,caption,text:settings.OutsideText);
        var left=Node(GraphNodeTypes.SetHudButtonEnabled,940,y+260,t.LeftButton,flag:false);
        var right=Node(GraphNodeTypes.SetHudButtonEnabled,1240,y+260,t.RightButton,flag:false);
        var advance=Node(GraphNodeTypes.SetHudButtonEnabled,1540,y+260,t.NextButton,flag:false);
        var restart=Node(GraphNodeTypes.SetHudButtonEnabled,1840,y+260,t.ResetButton,flag:false);
        var firstSprite=Node(GraphNodeTypes.SetVisible,2140,y+260,t.Sprite1,flag:true);
        var secondSprite=Node(GraphNodeTypes.SetVisible,2440,y+260,t.Sprite2,flag:true);
        var done=Node(GraphNodeTypes.End,2740,y+260);
        Link(exit,outside,prompt,left,right,advance,restart,firstSprite,secondSprite,done);
        Link(t.StartMessage,outside);Link(enter,t.Reset);
        var guard=Node(GraphNodeTypes.BranchIntGe,340,y+560,t.State,0);
        var ignored=Node(GraphNodeTypes.End,640,y+560);Link(t.ResetKey,guard);Link(t.ResetClick,guard);
        next.Connect(guard,"true",t.Reset);next.Connect(guard,"false",ignored);
        var enableReset=Node(GraphNodeTypes.SetHudButtonEnabled,940,y+560,t.ResetButton,flag:true);
        Link(shape.Welcome,enableReset,t.ResetEnableLeft);
        _=next.Compile();
        if(next.DialogueText()?.Topology.Zone!=settings.Zone)throw new InvalidOperationException(EditorLocalization.Get("DialogueProximityInvalid"));
        Change(next.Document);return enter;
    }
}
