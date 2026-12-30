using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal enum HudButtonAction { Empty, Message, ClearMessage, ShowElement, HideElement, EnableButton, DisableButton, ChangeScene }

internal sealed partial class SceneGraphDraft
{
    /// <summary>Find the event by saved button identity, never by its potentially duplicate caption.</summary>
    internal Guid? HudButtonEvent(Guid button) => Document.Nodes.FirstOrDefault(n =>
        n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id")==button)?.Id;

    internal bool CanCreateHudButtonEvent(Guid button,HudButtonAction action=HudButtonAction.Empty,Guid? target=null,string text="") =>
        _sceneButtons.Contains(button)&&HudButtonEvent(button) is null&&Document.Events.Length<64&&
        Document.Nodes.Length<=GraphCompiler.MaxNodes-(action==HudButtonAction.Empty?2:3)&&
        Document.Connections.Length<=GraphCompiler.MaxNodes*2-(action==HudButtonAction.Empty?1:2)&&
        (action switch
        {
            HudButtonAction.Empty or HudButtonAction.ClearMessage=>true,
            HudButtonAction.Message=>!string.IsNullOrWhiteSpace(text)&&text.Length<=300,
            HudButtonAction.ShowElement or HudButtonAction.HideElement=>target is Guid element&&_hudElements.Contains(element),
            HudButtonAction.EnableButton or HudButtonAction.DisableButton=>target is Guid other&&_sceneButtons.Contains(other),
            HudButtonAction.ChangeScene=>target is Guid scene&&_sceneTargets.Contains(scene),
            _=>false
        });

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
        Guid? target=null,string text="",double actionX=0)
    {
        if(!CanCreateHudButtonEvent(button,action,target,text))throw new InvalidOperationException(EditorLocalization.Get("GraphUiInvalid"));
        static bool ValidCoordinate(double value)=>double.IsFinite(value)&&value is >= -100000 and <= 100000;
        if(!ValidCoordinate(x)||!ValidCoordinate(y)||!ValidCoordinate(endX)||(action!=HudButtonAction.Empty&&!ValidCoordinate(actionX)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphPlacementUnavailable"));
        var next=CreateIsolatedDraft();
        var entry=next.AddNode(GraphNodeTypes.UiClick,x,y);
        next.SetProperties(entry,"",button,0);
        var end=next.AddNode(GraphNodeTypes.End,endX,y);
        if(HudButtonActionNode(action) is string type)
        {
            Guid operation=next.AddNode(type,actionX,y);
            if(action!=HudButtonAction.ClearMessage)
                next.SetProperties(operation,text,target,0,visible:action is HudButtonAction.ShowElement or HudButtonAction.EnableButton);
            next.Connect(entry,"out",operation);next.Connect(operation,"out",end);
        }
        else next.Connect(entry,"out",end);
        Change(next.Document);
        return entry;
    }
}
