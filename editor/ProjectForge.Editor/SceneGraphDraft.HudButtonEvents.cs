using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal enum HudButtonAction { Empty, Message, ClearMessage, ShowElement, HideElement, EnableButton, DisableButton, ChangeScene }

internal sealed partial class SceneGraphDraft
{
    /// <summary>Find the event by saved button identity, never by its potentially duplicate caption.</summary>
    internal Guid? HudButtonEvent(Guid button) => Document.Nodes.FirstOrDefault(n =>
        n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id")==button)?.Id;

    internal const int MaxHudActionTargets=16;

    internal static bool IsHudTargetGroup(HudButtonAction action)=>action is HudButtonAction.ShowElement or HudButtonAction.HideElement or
        HudButtonAction.EnableButton or HudButtonAction.DisableButton;

    internal static int HudButtonActionCount(HudButtonAction action,int targets)=>action==HudButtonAction.Empty?0:IsHudTargetGroup(action)?targets:1;

    internal bool CanCreateHudButtonEvent(Guid button,HudButtonAction action=HudButtonAction.Empty,Guid? target=null,string text="") =>
        CanCreateHudButtonEventForTargets(button,action,target is Guid id?[id]:[],text);

    /// <summary>Each checked item becomes one ordinary action in the exact reviewed list order.</summary>
    internal bool CanCreateHudButtonEventForTargets(Guid button,HudButtonAction action,IReadOnlyList<Guid> targets,string text)
    {
        if(targets.Count>MaxHudActionTargets||targets.Distinct().Count()!=targets.Count)return false;
        int count=HudButtonActionCount(action,targets.Count);
        return _sceneButtons.Contains(button)&&HudButtonEvent(button) is null&&Document.Events.Length<64&&
            Document.Nodes.Length<=GraphCompiler.MaxGraphNodes-2-count&&Document.Connections.Length<=GraphCompiler.MaxGraphConnections-1-count&&
            (action switch
            {
                HudButtonAction.Empty or HudButtonAction.ClearMessage=>targets.Count==0,
                HudButtonAction.Message=>targets.Count==0&&!string.IsNullOrWhiteSpace(text)&&text.Length<=300,
                HudButtonAction.ShowElement or HudButtonAction.HideElement=>targets.Count>0&&targets.All(_hudElements.Contains),
                HudButtonAction.EnableButton or HudButtonAction.DisableButton=>targets.Count>0&&targets.All(_sceneButtons.Contains),
                HudButtonAction.ChangeScene=>targets.Count==1&&_sceneTargets.Contains(targets[0]),
                _=>false
            });
    }

    internal static string? HudButtonActionNode(HudButtonAction action)=>action switch
    {
        HudButtonAction.Message=>GraphNodeTypes.Message,
        HudButtonAction.ClearMessage=>GraphNodeTypes.ClearMessage,
        HudButtonAction.ShowElement or HudButtonAction.HideElement=>GraphNodeTypes.SetHudVisible,
        HudButtonAction.EnableButton or HudButtonAction.DisableButton=>GraphNodeTypes.SetHudButtonEnabled,
        HudButtonAction.ChangeScene=>GraphNodeTypes.ChangeScene,
        _=>null
    };

    /// <summary>Insert one explicit event recipe atomically. Empty is the default, with no implicit gameplay action.</summary>
    internal Guid CreateHudButtonEvent(Guid button,double x,double y,double endX,HudButtonAction action=HudButtonAction.Empty,
        Guid? target=null,string text="",double actionX=0) =>
        CreateHudButtonEventForTargets(button,x,y,endX,action,target is Guid id?[id]:[],text,
            action==HudButtonAction.Empty?[]:[actionX]);

    internal Guid CreateHudButtonEventForTargets(Guid button,double x,double y,double endX,HudButtonAction action,
        IReadOnlyList<Guid> targets,string text,IReadOnlyList<double> actionPositions)
    {
        if(!CanCreateHudButtonEventForTargets(button,action,targets,text))throw new InvalidOperationException(EditorLocalization.Get("GraphUiInvalid"));
        static bool ValidCoordinate(double value)=>double.IsFinite(value)&&value is >= -100000 and <= 100000;
        int count=HudButtonActionCount(action,targets.Count);
        if(!ValidCoordinate(x)||!ValidCoordinate(y)||!ValidCoordinate(endX)||actionPositions.Count!=count||!actionPositions.All(ValidCoordinate))
            throw new InvalidOperationException(EditorLocalization.Get("GraphPlacementUnavailable"));
        var next=CreateIsolatedDraft();
        var entry=next.AddNode(GraphNodeTypes.UiClick,x,y);
        next.SetProperties(entry,"",button,0);
        var end=next.AddNode(GraphNodeTypes.End,endX,y);
        Guid previous=entry;
        if(HudButtonActionNode(action) is string type)
            for(int i=0;i<count;i++)
            {
                Guid operation=next.AddNode(type,actionPositions[i],y);
                Guid? target=targets.Count==0?null:targets[IsHudTargetGroup(action)?i:0];
                if(action!=HudButtonAction.ClearMessage)
                    next.SetProperties(operation,text,target,0,visible:action is HudButtonAction.ShowElement or HudButtonAction.EnableButton);
                next.Connect(previous,"out",operation);previous=operation;
            }
        next.Connect(previous,"out",end);
        Change(next.Document);
        return entry;
    }
}
