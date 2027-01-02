using Avalonia.Controls;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private void InsertLocalSignal(Guid? receiver)
    {
        var type=receiver.HasValue?GraphNodeTypes.EmitUserEvent:GraphNodeTypes.UserEvent;
        var pos=FindFreePosition(_scroll.Offset.X/_zoom-_originX+30,_scroll.Offset.Y/_zoom-_originY+30,NodeWidth(type)+(receiver.HasValue?0:80+NodeWidth(GraphNodeTypes.End)),Math.Max(260,NodeHeight(type)));
        Guid added=receiver is Guid target?_draft.AddUserEventEmitter(target,pos.X,pos.Y):_draft.AddUserEventReceiver(pos.X,pos.Y,pos.X+NodeWidth(type)+80);
        _selected=added;_groupNodes.Clear();_armed=null;Refresh();FocusNode(added);ShowGraphSidebar(GraphSidebarSection.Properties);
    }
    private void BuildUserEventInspector(GraphNode node)
    {
        var source=_draft.Document;
        void RequireCurrent(){if(!ReferenceEquals(source,_draft.Document))throw new InvalidOperationException(T("GraphVariableDropStale"));}
        _inspector.Children.Add(Label(T("GraphUserEventHelp")));
        if(node.NodeTypeId==GraphNodeTypes.UserEvent)
        {
            var entry=_draft.UserEvents().SingleOrDefault(e=>e.EntryNodeId==node.Id);if(entry is null)return;
            var name=new TextBox{Name="GraphUserEventName",Text=entry.Name,MaxLength=GraphNodeTypes.MaxUserEventNameLength};
            _inspector.Children.Add(Label(T("GraphUserEventNameLabel")));_inspector.Children.Add(name);
            var apply=MakeButton("GraphApply",()=>TryEdit(()=>{RequireCurrent();_draft.RenameUserEvent(node.Id,name.Text??"");Refresh();}));apply.Name="GraphUserEventApply";_inspector.Children.Add(apply);
            var count=_draft.UserEventReferences(node.Id);
            _inspector.Children.Add(Label(EditorLocalization.Format("GraphUserEventReferences",count)));
            if(count>0)_inspector.Children.Add(Label(T("GraphUserEventRemoveBlocked")));
            var insert=MakeButton("GraphUserEventMakeEmitter",()=>TryEdit(()=>{RequireCurrent();InsertLocalSignal(node.Id);}));insert.Name="GraphUserEventMakeEmitter";_inspector.Children.Add(insert);
            var sites=_draft.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.EmitUserEvent&&SceneGraphDraft.ReadId(n,"event_id")==node.Id).Select(n=>new Choice(n.Id,n.Id.ToString("N")[..8])).ToArray();
            if(sites.Length>0)
            {
                var list=new ComboBox{ItemsSource=sites,SelectedIndex=0};_inspector.Children.Add(list);
                _inspector.Children.Add(MakeButton("GraphUserEventGoEmitter",()=>{if(list.SelectedItem is Choice choice&&_draft.Find(choice.Id) is not null)FocusNode(choice.Id);}));
            }
        }
        else
        {
            var choices=_draft.UserEvents().OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).Select(e=>new Choice(e.EntryNodeId,e.Name)).ToArray();
            var target=new ComboBox{Name="GraphUserEventTarget",ItemsSource=choices,SelectedIndex=Array.FindIndex(choices,c=>c.Id==SceneGraphDraft.ReadId(node,"event_id")),HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch};
            _inspector.Children.Add(Label(T("GraphUserEventReceiver")));_inspector.Children.Add(target);
            var apply=MakeButton("GraphApply",()=>TryEdit(()=>{RequireCurrent();if(target.SelectedItem is not Choice c)throw new InvalidOperationException(T("GraphUserEventInvalid"));_draft.SetUserEventTarget(node.Id,c.Id);Refresh();}));apply.Name="GraphUserEventApply";apply.IsEnabled=choices.Length>0;_inspector.Children.Add(apply);
            var go=MakeButton("GraphUserEventGoReceiver",()=>{if(SceneGraphDraft.ReadId(node,"event_id") is Guid receiver&&_draft.Find(receiver) is not null)FocusNode(receiver);});go.Name="GraphUserEventGoReceiver";go.IsEnabled=target.SelectedIndex>=0;_inspector.Children.Add(go);
        }
    }
}
