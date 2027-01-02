using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One declared keyboard or HUD event; flags describe authored input only, never runtime reachability.</summary>
internal sealed record SceneControlRow(Guid? NodeId, string Kind, string Input, Guid? ButtonId, string[] Warnings, bool CanOpen,string? Owner=null)
{
    internal string Label => Kind + " · " + Input + (ButtonId is Guid button ? "\nHUD: "+button.ToString("D") : "") +
        (Owner is not null?"\n"+Owner:"")+(NodeId is Guid node ? "\n"+node.ToString("D") : "");
    public override string ToString() => Label + (Warnings.Length==0 ? "" : "\n"+string.Join(" · ",Warnings.Select(EditorLocalization.Get)));
}
internal sealed record SceneControlMapChoice(Guid? NodeId=null,bool EditLabels=false);
internal sealed record SceneControlReport(string Movement, bool PlayerPresent, SceneControlRow[] Rows, string? GraphDigest, bool Partial, bool NoGraph)
{
    internal bool CanNavigate => GraphDigest is not null;
}

/// <summary>Inspect the current scene's live movement/HUD and bounded saved graph structure without executing anything.</summary>
internal static class SceneControlMap
{
    private static bool IsInput(string? type) => type is GraphNodeTypes.KeyDown or GraphNodeTypes.KeyUp or GraphNodeTypes.UiClick;
    private static string Text(GraphNode node,string field) => node.Properties?.TryGetValue(field,out var value)==true &&
        value.ValueKind==JsonValueKind.String ? value.GetString() ?? "" : "";
    private static string Short(string text) => text.Length>120 ? text[..120]+"…" : text;

    /// <summary>Only duplicate same event/physical target, not a press+release pair; movement overlap can be intentional.</summary>
    internal static SceneControlReport Build(ForgeSceneManifest scene,SceneGraphSource? source,bool unreadable=false)
    {
        string movement=SceneMovementKeys.Read(scene);
        var player=ScenePlayer.Read(scene).Id;
        bool playerPresent=player is Guid id&&scene.Entities.Any(e=>e.Id==id&&e.Enabled);
        var buttons=SceneHud.Read(scene).Buttons.ToDictionary(b=>b.Id);
        var graph=source?.Document;
        Dictionary<Guid,Guid> owners=[];
        if(graph is not null&&!GraphEventOwnership.TryRead(graph,out owners))owners.Clear();
        bool partial=unreadable||graph is not null&&(graph.Format!="forge-graph"||graph.SchemaVersion!=1||
            graph.Nodes is null||graph.Nodes.Length>GraphCompiler.MaxGraphNodes||graph.Events is null||graph.Events.Length>GraphCompiler.MaxEvents);
        var allNodes=graph?.Nodes??[];
        var nodes=allNodes.Take(GraphCompiler.MaxGraphNodes).Where(n=>n is not null&&IsInput(n.NodeTypeId)).ToArray();
        var events=(graph?.Events??[]).Take(GraphCompiler.MaxEvents).Where(e=>e is not null).ToArray();
        var ids=allNodes.Where(n=>n is not null).GroupBy(n=>n.Id).ToDictionary(g=>g.Key,g=>g.Count());
        bool IsRegistered(GraphNode node)=>events.Count(e=>e.EntryNodeId==node.Id&&e.EventTypeId==node.NodeTypeId)==1&&
            events.Count(e=>e.EntryNodeId==node.Id)==1;
        string? Key(GraphNode node)=>GraphInputKeys.IsSupported(Text(node,"key"))?Text(node,"key"):null;
        Guid? Button(GraphNode node)=>Guid.TryParse(Text(node,"button_id"),out var value)&&value!=Guid.Empty?value:null;
        var pressedMovement=movement.Select(c=>c.ToString()).Concat(new[]{"Up","Left","Down","Right"}).ToHashSet(StringComparer.Ordinal);
        var rows=new List<SceneControlRow>();
        var clicked=new HashSet<Guid>();
        foreach(var node in nodes)
        {
            var warnings=new List<string>();
            bool unique=node.Id!=Guid.Empty&&ids.GetValueOrDefault(node.Id)==1;
            if(!unique||!IsRegistered(node)) warnings.Add("ControlMapUnregistered");
            string kind=node.NodeTypeId==GraphNodeTypes.KeyDown?"GraphKeyDown":node.NodeTypeId==GraphNodeTypes.KeyUp?"GraphKeyUp":"GraphUiClick";
            string input;Guid? button=null;
            if(node.NodeTypeId==GraphNodeTypes.UiClick)
            {
                button=Button(node);
                if(button is Guid target&&buttons.TryGetValue(target,out var hud))
                {
                    input=Short(hud.Text);
                    if(unique&&IsRegistered(node)) clicked.Add(target);
                }
                else {input=Short(Text(node,"button_id"));if(input.Length==0)input="—";warnings.Add("ControlMapMissingButton");}
                if(button.HasValue&&nodes.Count(n=>n.NodeTypeId==node.NodeTypeId&&Button(n)==button)>1)
                    warnings.Add("ControlMapDuplicate");
            }
            else
            {
                var key=Key(node);input=key is null?Short(Text(node,"key")):GraphEditorWindow.KeyLabel(key);
                if(input.Length==0)input="—";
                if(key is null)warnings.Add("ControlMapUnsupported");
                else
                {
                    if(pressedMovement.Contains(key))warnings.Add("ControlMapOverlap");
                    Guid? owner=owners.TryGetValue(node.Id,out var authoredOwner)?authoredOwner:null;
                    if(nodes.Any(n=>n.Id!=node.Id&&n.NodeTypeId==node.NodeTypeId&&Key(n)==key&&
                        GraphEventOwnership.Conflicts(owners,owner,n.Id)))warnings.Add("ControlMapDuplicate");
                }
            }
            string? ownerLabel=owners.TryGetValue(node.Id,out var ownerId)?
                (scene.Entities.FirstOrDefault(e=>e.Id==ownerId)?.Name??EditorLocalization.Get("ObjUnavailable"))+" ["+ownerId.ToString("D")+"]":null;
            rows.Add(new(node.Id,EditorLocalization.Get(kind),input,button,warnings.ToArray(),unique&&!partial,ownerLabel));
        }
        foreach(var button in buttons.Values.Where(b=>!clicked.Contains(b.Id)))
            rows.Add(new(null,EditorLocalization.Get("ControlMapHudOnly"),Short(button.Text),button.Id,
                [partial?"ControlMapUnknownHandler":"ControlMapNoHandler"],false));
        // A declared input entry with a missing/mismatched node is itself an authored diagnostic.
        foreach(var entry in events.Where(e=>IsInput(e.EventTypeId)&&!nodes.Any(n=>n.Id==e.EntryNodeId&&n.NodeTypeId==e.EventTypeId)))
            rows.Add(new(entry.EntryNodeId,EditorLocalization.Get("ControlMapMissingEntry"),Short(entry.Name??""),null,["ControlMapUnregistered"],false));
        return new(movement,playerPresent,rows.ToArray(),source?.Digest,partial,source is null&&!unreadable);
    }
}

/// <summary>One read-only active-scene control map with exact selected graph-node navigation.</summary>
internal sealed class SceneControlMapWindow:Window
{
    private readonly SceneControlReport _report;
    private readonly bool _allowNavigate;
    private readonly TextBox _search=new(){Name="ControlMapSearch",MaxLength=160,PlaceholderText=T("ControlMapSearch")};
    private readonly ComboBox _filter=new(){Name="ControlMapFilter",MinWidth=150};
    private readonly ListBox _rows=new(){Name="ControlMapRows"};
    private readonly Button _open=new(){Name="ControlMapOpen",Content=T("ControlMapOpen"),IsEnabled=false};
    private readonly Button _labels=new(){Name="ControlMapEditLabels",Content=T("GameInputLabelsTitle")};
    private static string T(string key)=>EditorLocalization.Get(key);
    internal SceneControlMapWindow(ForgeSceneManifest scene,SceneControlReport report,bool allowNavigate)
    {
        _report=report;_allowNavigate=allowNavigate;
        Title=T("ControlMapTitle")+" · "+scene.Name;Width=840;Height=585;MinWidth=560;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        var header=new StackPanel{Spacing=5};
        header.Children.Add(new TextBlock{Text=T("ControlMapHelp"),TextWrapping=TextWrapping.Wrap});
        header.Children.Add(new TextBlock{Name="ControlMapMovement",Text=EditorLocalization.Format("ControlMapMovement",
            report.Movement[0],report.Movement[1],report.Movement[2],report.Movement[3]),TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold});
        if(!report.PlayerPresent)header.Children.Add(new TextBlock{Text=T("ControlMapNoPlayer"),Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap});
        var notices=new List<string>();
        if(report.Partial)notices.Add(T("ControlMapPartial"));
        if(report.NoGraph)notices.Add(T("ControlMapNoGraph"));
        if(!allowNavigate)notices.Add(T("GraphSaveSceneFirst"));
        header.Children.Add(new TextBlock{Name="ControlMapNotice",Text=string.Join("\n",notices),Foreground=Brushes.Gold,
            IsVisible=notices.Count>0,TextWrapping=TextWrapping.Wrap});
        _filter.ItemsSource=new[]{"ControlMapAll","ControlMapKeyboard","ControlMapHud","ControlMapWarnings"}.Select(T).ToArray();
        _filter.SelectedIndex=0;
        var fields=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=7};
        fields.Children.Add(_filter);Grid.SetColumn(_search,1);fields.Children.Add(_search);header.Children.Add(fields);
        root.Children.Add(header);
        _rows.ItemTemplate=new FuncDataTemplate<SceneControlRow>((row,_)=>
        {
            var panel=new StackPanel{Spacing=2,Margin=new Thickness(4)};
            if(row is null)return panel;
            panel.Children.Add(new TextBlock{Text=row.Label,TextWrapping=TextWrapping.Wrap});
            if(row.Warnings.Length>0)panel.Children.Add(new TextBlock{Text=string.Join(" · ",row.Warnings.Select(T)),
                Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap,FontSize=11});
            return panel;
        });
        Grid.SetRow(_rows,1);root.Children.Add(_rows);
        var close=new Button{Name="ControlMapClose",Content=T("Cancel"),IsCancel=true};close.Click+=(_,_)=>Close();
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Spacing=8,Children={close,_labels,_open}};
        Grid.SetRow(buttons,2);root.Children.Add(buttons);Content=root;
        _filter.SelectionChanged+=(_,_)=>Refresh();_search.TextChanged+=(_,_)=>Refresh();
        _rows.SelectionChanged+=(_,_)=>_open.IsEnabled=CanOpen();
        _open.Click+=(_,_)=>{if(CanOpen()&&_rows.SelectedItem is SceneControlRow {NodeId:Guid id})Close(new SceneControlMapChoice(id));};
        _labels.IsEnabled=report.CanNavigate&&!report.Partial&&report.Rows.Any(row=>row.CanOpen&&
            (row.Kind==T("GraphKeyDown")||row.Kind==T("GraphKeyUp"))&&!row.Warnings.Any(w=>w is "ControlMapDuplicate" or "ControlMapUnsupported" or "ControlMapUnregistered"));
        _labels.Click+=(_,_)=>{if(_labels.IsEnabled)Close(new SceneControlMapChoice(EditLabels:true));};
        Refresh();
    }

    private bool VisibleRow(SceneControlRow row)
    {
        string query=_search.Text?.Trim()??"";
        bool hud=row.ButtonId.HasValue||row.Kind==T("GraphUiClick")||row.Kind==T("ControlMapHudOnly");
        bool matches=_filter.SelectedIndex switch{1=>!hud,2=>hud,3=>row.Warnings.Length>0,_=>true};
        return matches&&row.ToString().Contains(query,StringComparison.OrdinalIgnoreCase);
    }
    private bool CanOpen()=>_allowNavigate&&_report.CanNavigate&&_rows.SelectedItem is SceneControlRow{CanOpen:true,NodeId:not null} row&&VisibleRow(row);
    private void Refresh()
    {
        var selected=_rows.SelectedItem as SceneControlRow;
        var rows=_report.Rows.Where(VisibleRow).ToArray();
        _rows.ItemsSource=rows;_rows.SelectedItem=rows.FirstOrDefault(row=>row==selected)??rows.FirstOrDefault();
        _open.IsEnabled=CanOpen();
    }
}

public partial class MainWindow
{
    private bool _controlMapBusy;
    /// <summary>Use the captured live scene and saved graph digest. Dirty scenes may inspect and open their current graph draft without saving.</summary>
    private async void OnSceneControlMapClick(object? sender,Avalonia.Interactivity.RoutedEventArgs args)
    {
        if(_controlMapBusy||_currentProject is not { } project||_currentScene is not { } scene||_saving||_switching||
            _confirming||_dragEntityId.HasValue||_runtimeService is not null||_boundPreviewBusy||_bindingBusy)return;
        _controlMapBusy=true;
        try
        {
            SceneGraphSource? source=null;bool unreadable=false;
            try {source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);}
            catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidDataException or
                JsonException or ArgumentException or NotSupportedException)
            {unreadable=true;Log(error.Message);}
            if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))return;
            var report=SceneControlMap.Build(scene,source,unreadable);
            var choice=await new SceneControlMapWindow(scene,report,allowNavigate:true).ShowDialog<SceneControlMapChoice?>(this);
            if(choice is null||report.GraphDigest is not { } digest||
                !ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))return;
            if(choice.EditLabels){await EditGameInputLabelsAsync(project,scene,digest);return;}
            if(choice.NodeId is not Guid node)return;
            await ShowSceneGraphAsync(node,digest);
        }
        catch(Exception error){ReportError(EditorLocalization.Get("ControlMapTitle"),error);}
        finally{_controlMapBusy=false;}
    }
}
