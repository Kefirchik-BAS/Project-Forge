using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private readonly Grid _eventBar = new() { Name="StudioEventBar", IsVisible=false,
        ColumnDefinitions=new("Auto,Auto,*,Auto,Auto"), ColumnSpacing=5 };
    private readonly HashSet<Guid> _eventNodes=[];
    private GraphDocument? _eventDocument;
    private LogicDebugSnapshot? _recordedEvent;
    private int _eventIndex;

    /// <summary>Bind only to nodes in the exact source verified by the preview handoff.</summary>
    internal void AttachRecordedEvent(LogicDebugSnapshot snapshot, Guid origin)
    {
        int start=Array.FindIndex(snapshot.Trace,n=>n.Id==origin);
        if(start<0 || snapshot.Trace.Any(n=>_draft.Find(n.Id)?.NodeTypeId!=n.Type))return;
        DropRecordedEvent();
        _eventDocument=_draft.Document;
        _recordedEvent=snapshot;
        _eventNodes.UnionWith(snapshot.Trace.Select(n=>n.Id));
        var title=Label("",true);
        title.Name="StudioEventProgress";
        title.Foreground=Brushes.MediumAquamarine;
        title.VerticalAlignment=VerticalAlignment.Center;
        title.TextWrapping=TextWrapping.NoWrap;
        title.TextTrimming=TextTrimming.CharacterEllipsis;
        Button Command(string name,string glyph,int column,Action action)
        {
            var button=new Button { Name=name,Content=glyph,Padding=new Thickness(9,3) };
            ToolTip.SetTip(button,T(name));
            Avalonia.Automation.AutomationProperties.SetName(button,T(name));
            button.Click+=(_,_)=>action();
            Grid.SetColumn(button,column);
            _eventBar.Children.Add(button);
            return button;
        }
        Grid.SetColumn(title,2);
        _eventBar.Children.Add(title);
        Button? previous=null,next=null;
        // Index occurrences instead of deduplicating repeated visits to a shared function.
        void Visit(int index)
        {
            if(!ReferenceEquals(_eventDocument,_draft.Document)||index<0||index>=snapshot.Trace.Length)return;
            _eventIndex=index;
            var id=snapshot.Trace[index].Id;
            previous!.IsEnabled=index>0;
            next!.IsEnabled=index+1<snapshot.Trace.Length;
            title.Text=T("StudioRecorded")+" · "+(index+1)+" / "+snapshot.Trace.Length+" · "+CardTitle(_draft.Find(id)!);
            ToolTip.SetTip(title,title.Text+"\n"+id);
            _armed=null;
            ShowRules(false);
            ShowGraphSidebar(GraphSidebarSection.Properties);
            FocusNode(id);
        }
        previous=Command("StudioEventPrevious","‹",0,()=>Visit(_eventIndex-1));
        next=Command("StudioEventNext","›",1,()=>Visit(_eventIndex+1));
        Command("StudioEventFit","⤢",3,()=>FrameCardSet(_eventNodes));
        Command("StudioEventClose","×",4,()=>{ DropRecordedEvent(); RefreshSelection(); RefreshInspector(); });
        _eventBar.IsVisible=true;
        Visit(start);
    }

    /// <summary>Never carry historical values into a modified draft.</summary>
    private void DropRecordedEvent()
    {
        _eventBar.IsVisible=false;
        _eventBar.Children.Clear();
        _eventDocument=null;
        _recordedEvent=null;
        _eventNodes.Clear();
    }

    /// <summary>Distinguish exact per-step observations from final variable values after dispatch.</summary>
    private void AddRecordedValues(Guid id)
    {
        if(_recordedEvent is not { } snapshot || !_eventNodes.Contains(id))return;
        var panel=new StackPanel { Name="StudioRecordedValues", Spacing=4 };
        var heading=Label(T("StudioRecorded")+" · "+EditorLocalization.Get(snapshot.EventType),true);
        heading.Foreground=Brushes.MediumAquamarine;
        panel.Children.Add(heading);
        var values=snapshot.NodeValues.Where(v=>v.NodeId==id).ToArray();
        foreach(var value in values)
        {
            var result=value.Condition is bool pass ? " · "+T(pass?"RuleThen":"RuleElse") : "";
            string operand=GraphNodeValuePresentation.Operand(value) is string observed?" · "+observed:"";
            var line=Label("#"+value.Step+"  "+value.Subject+"  "+value.Before+" → "+value.After+operand+result);
            line.Name="StudioRecordedValue";
            if(value.Step==_eventIndex+1)line.Foreground=Brushes.Gold;
            ToolTip.SetTip(line,value.VariableId?.ToString("D")??value.Subject);
            panel.Children.Add(line);
            var owner=Label(GraphNodeValuePresentation.Owner(value,ownerId=>_scene.Entities.FirstOrDefault(e=>e.Id==ownerId)?.Name));
            owner.Name="StudioRecordedOwner";
            if(value.EventEntryId!=Guid.Empty)ToolTip.SetTip(owner,value.EventEntryId.ToString("D")+
                (value.EventOwnerId is Guid ownerId?"\n"+ownerId.ToString("D"):""));
            panel.Children.Add(owner);
        }
        if(values.Length==0)panel.Children.Add(Label(T("StudioNoRecordedValue")));
        if(snapshot.OmittedNodeValues>0)panel.Children.Add(Label(T("StudioOmittedValues")+" "+snapshot.OmittedNodeValues));
        var references=SceneGraphDraft.VariableReferences(_draft.Find(id)!).Select(v=>v.Id).ToHashSet();
        foreach(var variable in snapshot.Variables.Where(v=>references.Contains(v.Id)))
            panel.Children.Add(Label(T("StudioEndValue")+" · "+variable.Name+" = "+variable.Value));
        _inspector.Children.Add(new Border { Background=Brush.Parse("#192F33"), CornerRadius=new CornerRadius(5),
            Padding=new Thickness(8), Child=panel });
    }
}
