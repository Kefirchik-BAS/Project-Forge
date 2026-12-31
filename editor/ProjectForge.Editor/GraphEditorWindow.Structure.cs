using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Threading;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
#if FORGE_EDITOR_TEST
    internal Guid? StructureSelectedNodeForSmoke=>_selected;
#endif
    private enum StructureKind { Node, Variable, Object, ReportOnly }
    private sealed record StructureEntry(StructureKind Kind,Guid Id,Guid Parent,string Caption,string Search,
        StructureEntry[] Children)
    {
        internal (StructureKind,Guid,Guid) Key=>(Kind,Id,Parent);
    }
    private readonly TextBox _structureFilter=new(){Name="GraphStructureFilter",MaxLength=120};
    private readonly TreeView _structureTree=new(){Name="GraphStructureTree",Height=235};
    private Expander? _structureSection;
    private Button? _structureGo;
    private GraphDocument? _structureDocument;
    private string? _structureQuery;

    /// <summary>Declarations and direct references, separate from the existing execution-chain outline and node finder.</summary>
    private Control BuildStructureNavigator()
    {
        _structureFilter.PlaceholderText=T("GraphStructureFilter");
        ToolTip.SetTip(_structureFilter,T("GraphStructureSearchHelp"));
        ScrollViewer.SetHorizontalScrollBarVisibility(_structureTree,ScrollBarVisibility.Disabled);
        _structureGo=MakeButton("GraphStructureGo",async()=>await NavigateStructureAsync());
        _structureGo.Name="GraphStructureGo";_structureGo.IsEnabled=false;
        var create=BuildStructureCreateButton();
        var panel=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=4,Children={create,_structureFilter,_structureTree,_structureGo}};
        Grid.SetRow(_structureFilter,1);Grid.SetRow(_structureTree,2);Grid.SetRow(_structureGo,3);
        _structureTree.MinHeight=64;
        _structureSection=new Expander{Name="GraphStructureSection",Header=T("GraphStructureTitle"),IsExpanded=false,
            HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            VerticalAlignment=VerticalAlignment.Top,VerticalContentAlignment=VerticalAlignment.Stretch,Content=panel};
        // Give the real title, search and count room even at compact desktop widths. The native
        // Fluent chevron still expands the same declaration tree and retains keyboard behavior.
        _structureSection.Resources["ExpanderChevronMargin"]=new Thickness(4,0,3,0);
        _structureSection.Resources["ExpanderChevronButtonSize"]=24d;
        _structureSection.Resources["ExpanderHeaderPadding"]=new Thickness(7,3,0,3);
        _structureSection.Padding=new Thickness(5,5);
        ToolTip.SetTip(_structureSection,T("GraphStructureHelp"));
        _structureFilter.TextChanged+=(_,_)=>RefreshStructureNavigator();
        _structureTree.SelectionChanged+=(_,_)=>UpdateStructureAction();
        _structureSection.PropertyChanged+=(_,args)=>
        {
            if(args.Property==Expander.IsExpandedProperty&&_structureSection.IsExpanded)RefreshStructureNavigator();
        };
        return _structureSection;
    }

    /// <summary>Creation uses the same graph draft and its existing transactions, not a separate library or model.</summary>
    private bool CanCreateFromStructure() => IsVisible && _structureSection?.IsEffectivelyVisible == true &&
        !_saving && !_closePromptPending && !_quickAddPending && !_groupDeletePending &&
        !_groupDisconnectPending && !_variablePastePending && !_canvasPointerBusy;

    /// <summary>Expose creation beside the declarations without crowding the graph toolbar.</summary>
    private Button BuildStructureCreateButton()
    {
        var button = new Button { Name="GraphStructureCreate", Content=T("GraphStructureCreate"),
            HorizontalAlignment=HorizontalAlignment.Stretch, HorizontalContentAlignment=HorizontalAlignment.Center };
        button.Classes.Add("primary");
        ToolTip.SetTip(button,T("GraphStructureCreateHelp"));
        var menu = new ContextMenu();
        var addEvent = new MenuItem { Name="GraphStructureNewEvent", Header=T("GraphStructureNewEvent") };
        addEvent.Click += async (_,_) =>
        {
            if (!CanCreateFromStructure()) return;
            menu.Close();
            await ShowQuickAddAsync(_scroll.Offset.X/_zoom-_originX+30,
                _scroll.Offset.Y/_zoom-_originY+30, eventsOnly:true);
        };
        var addFunction = new MenuItem { Name="GraphStructureNewFunction", Header=T("GraphAddFunction") };
        addFunction.Click += (_,_) =>
        {
            if (!CanCreateFromStructure()) return;
            menu.Close();
            TryEdit(() =>
            {
                ShowRules(false); ShowGraphSidebar(GraphSidebarSection.Properties);
                AddLocalFunction();
                if (_selected is Guid id) RevealCreatedStructureNode(id, "GraphStructureFunctions");
            });
        };
        var addVariable = new MenuItem { Name="GraphStructureNewVariable", Header=T("GraphStructureNewVariable") };
        addVariable.Click += (_,_) =>
        {
            if (!CanCreateFromStructure()) return;
            menu.Close();
            _variablePicker.SelectedIndex=-1;
            _variableName.Text=""; _variableInitial.Text="0";
            ShowGraphSidebar(GraphSidebarSection.Data);
            // The common inspector restores its saved scroll offset at Loaded, so focus afterwards.
            Dispatcher.UIThread.Post(() =>
            {
                if (!IsVisible || _sidebarSection!=GraphSidebarSection.Data || _variablePicker.SelectedItem is not null) return;
                _variableName.BringIntoView(); _variableName.Focus();
            },DispatcherPriority.Loaded);
        };
        menu.Items.Add(addEvent); menu.Items.Add(addFunction); menu.Items.Add(addVariable);
        button.ContextMenu=menu;
        button.Click += (_,_) => { if (CanCreateFromStructure()) menu.Open(button); };
        return button;
    }

    /// <summary>After a successful insertion, clear stale filtering and select the new exact declaration where visible.</summary>
    private void RevealCreatedStructureNode(Guid id, string groupName)
    {
        if (!_studioStructureDocked && _sidebarSection!=GraphSidebarSection.Navigation) return;
        _structureFilter.Text="";
        RefreshStructureNavigator();
        if (_structureTree.Items.OfType<TreeViewItem>().FirstOrDefault(item=>item.Name==groupName) is not {} group ||
            group.Items.OfType<TreeViewItem>().FirstOrDefault(item=>item.Tag is StructureEntry row && row.Id==id) is not {} created) return;
        group.IsExpanded=true;
        _structureTree.SelectedItem=created;
        created.BringIntoView();
    }

    private IEnumerable<TreeViewItem> StructureRows(IEnumerable<object?> items)
    {
        foreach(var item in items.OfType<TreeViewItem>())
        {
            yield return item;
            foreach(var child in StructureRows(item.Items))yield return child;
        }
    }

    /// <summary>Object-rule titles are stored as node notes, while some event declarations have an authored name.
    /// Show a bounded title instead of treating the note marker as the title itself.</summary>
    private string StudioNodeCaption(Guid id,string type,string? authoredName=null,string? internalName=null)
    {
        string? title=!string.IsNullOrWhiteSpace(authoredName)&&
            !string.Equals(authoredName,internalName,StringComparison.OrdinalIgnoreCase)&&
            !string.Equals(authoredName,type,StringComparison.OrdinalIgnoreCase)
            ?authoredName:_draft.NodeNote(id);
        if(string.IsNullOrWhiteSpace(title))return type;
        string preview=GraphNodeNotes.Preview(title,48);
        return string.Equals(preview,type,StringComparison.OrdinalIgnoreCase)?type:preview+" · "+type;
    }

    /// <summary>Only the open navigation section builds an index; unchanged drafts/queries retain their actual controls.</summary>
    private void RefreshStructureNavigator()
    {
        if(_structureSection?.IsExpanded!=true||(!_studioStructureDocked&&_sidebarSection!=GraphSidebarSection.Navigation))return;
        var document=_draft.Document;
        string query=_structureFilter.Text?.Trim()??"";
        if(ReferenceEquals(document,_structureDocument)&&query==_structureQuery)return;
        var previous=(_structureTree.SelectedItem as TreeViewItem)?.Tag as StructureEntry;
        var expanded=StructureRows(_structureTree.Items).Where(i=>i.IsExpanded&&i.Tag is StructureEntry)
            .Select(i=>((StructureEntry)i.Tag!).Key).ToHashSet();
        var expandedGroups=_structureTree.Items.OfType<TreeViewItem>().Where(i=>i.IsExpanded)
            .Select(i=>i.Name).ToHashSet(StringComparer.Ordinal);
        string[] words=query.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        bool Matches(string s)=>words.All(w=>s.Contains(w,StringComparison.OrdinalIgnoreCase));
        string Full(Guid id)=>id.ToString("D")+" "+id.ToString("N");
        StructureEntry Node(GraphNode node,Guid parent)=>new(StructureKind.Node,node.Id,parent,
            StudioNodeCaption(node.Id,NodeLabel(node.NodeTypeId)),
            string.Join(" ",NodeLabel(node.NodeTypeId),node.NodeTypeId,_draft.NodeNote(node.Id),Summary(node),Full(node.Id)),[]);
        var nodes=document.Nodes.ToDictionary(n=>n.Id);
        var functionCalls=document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction)
            .Select(n=>(Node:n,Id:SceneGraphDraft.ReadId(n,"function_id")))
            .Where(x=>x.Id.HasValue).ToLookup(x=>x.Id!.Value,x=>x.Node);
        var variableUses=document.Nodes.SelectMany(n=>SceneGraphDraft.VariableReferences(n).Select(v=>(v.Id,Node:n)))
            .ToLookup(x=>x.Id,x=>x.Node);
        // Only known object-reference fields; a variable, function, marker or HUD UUID is not an object link.
        var ruleOwners=SceneGraphDraft.ObjectRuleOwners(document);
        var objectUses=document.Nodes.SelectMany(n=>new[]{"entity_id","other_entity_id"}
            .Select(key=>SceneGraphDraft.ReadId(n,key)).OfType<Guid>()
            .Concat(ruleOwners.TryGetValue(n.Id,out var ownerId)?new[]{ownerId}:Array.Empty<Guid>()).Distinct().Select(id=>(Id:id,Node:n)))
            .ToLookup(x=>x.Id,x=>x.Node);
        var entities=_scene.Entities.ToDictionary(e=>e.Id);
        var objects3D=ScenePrimitives3D.Read(_scene).ToDictionary(e=>e.Id);
        StructureEntry[] NodeChildren(IEnumerable<GraphNode> refs,Guid parent)=>refs.DistinctBy(n=>n.Id).Select(n=>Node(n,parent)).ToArray();
        var events=document.Events.Where(e=>nodes.ContainsKey(e.EntryNodeId)).Select(e=>
        {
            var n=Node(nodes[e.EntryNodeId],e.Id);
            // Prefer the actual authored name or object-rule title, while keeping type and exact IDs searchable.
            string caption=StudioNodeCaption(e.EntryNodeId,NodeLabel(e.EventTypeId),e.Name,e.EventTypeId);
            return n with{Caption=caption, Search=n.Search+" "+e.Name+" "+Full(e.Id)};
        });
        var functions=_draft.LocalFunctions().Where(f=>nodes.ContainsKey(f.EntryNodeId)).Select(f=>
            new StructureEntry(StructureKind.Node,f.EntryNodeId,f.Id,f.Name,
                f.Name+" "+f.Description+" "+Full(f.Id)+" "+Full(f.EntryNodeId),
                NodeChildren(functionCalls[f.Id],f.Id)));
        var variables=document.Variables.Select(v=>new StructureEntry(StructureKind.Variable,v.Id,Guid.Empty,
            v.Name+" = "+(v.DefaultValue?.ToString()??"0"),
            v.Name+" "+Full(v.Id),NodeChildren(variableUses[v.Id],v.Id)));
        var objects=objectUses.Select(group=>
        {
            Guid id=group.Key;
            bool authored=entities.TryGetValue(id,out var entity);
            string label=authored?entity!.Name:objects3D.TryGetValue(id,out var primitive)?primitive.Name:T("GraphMissing");
            return new StructureEntry(authored?StructureKind.Object:StructureKind.ReportOnly,id,Guid.Empty,
                label,label+" "+Full(id),NodeChildren(group,id));
        });
        var groups=new[]{("GraphStructureEvents",events),("GraphStructureFunctions",functions),
            ("GraphStructureVariables",variables),("GraphStructureObjects",objects)};
        var roots=new List<TreeViewItem>();
        // Duplicate captions receive a short identity only within the original sibling group.
        // Search and navigation always retain the original independent IDs, including while filtered.
        static HashSet<string> Duplicates(IEnumerable<StructureEntry> entries)=>entries
            .GroupBy(row=>row.Caption,StringComparer.OrdinalIgnoreCase)
            .Where(group=>group.Count()>1).Select(group=>group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        TreeViewItem Render(StructureEntry row,bool direct,HashSet<string> duplicates)
        {
            string caption=duplicates.Contains(row.Caption)?row.Caption+" ["+row.Id.ToString("N")[..8]+"]":row.Caption;
            var item=new TreeViewItem{Header=new TextBlock{Text=caption,TextWrapping=TextWrapping.Wrap},
                Tag=row,IsExpanded=expanded.Contains(row.Key)||query.Length>0};
            ToolTip.SetTip(item,row.Caption+"\n"+row.Id.ToString("D")+(row.Kind==StructureKind.Node&&_draft.NodeNote(row.Id) is {} note?"\n"+note:""));
            var childDuplicates=Duplicates(row.Children);
            foreach(var child in row.Children.Where(c=>direct||Matches(c.Search)))item.Items.Add(Render(child,true,childDuplicates));
            return item;
        }
        foreach(var (key,entries) in groups)
        {
            var all=entries.ToArray();
            var duplicates=Duplicates(all);
            var visible=all.Where(row=>Matches(row.Search)||row.Children.Any(c=>Matches(c.Search))).ToArray();
            if(query.Length!=0&&visible.Length==0)continue;
            var root=new TreeViewItem{Name=key,Header=EditorLocalization.Format("GraphStructureGroup",T(key),visible.Length),
                IsExpanded=query.Length>0||expandedGroups.Contains(key)||(_studioStructureDocked&&expandedGroups.Count==0&&key=="GraphStructureEvents")};
            foreach(var row in visible)root.Items.Add(Render(row,Matches(row.Search),duplicates));
            roots.Add(root);
        }
        _structureDocument=document;_structureQuery=query;
        _structureTree.ItemsSource=roots;
        if(previous is not null)
            _structureTree.SelectedItem=StructureRows(_structureTree.Items).FirstOrDefault(i=>i.Tag is StructureEntry row&&row.Key==previous.Key);
        UpdateStructureAction();
    }

    private StructureEntry? CurrentStructureEntry() =>
        ReferenceEquals(_structureDocument,_draft.Document)&&_structureQuery==(_structureFilter.Text?.Trim()??"")&&
        _structureTree.SelectedItem is TreeViewItem {Tag:StructureEntry row}&&row.Kind!=StructureKind.ReportOnly?row:null;

    private void UpdateStructureAction()
    {
        if(_structureGo is null)return;
        var row=CurrentStructureEntry();
        _structureGo.IsEnabled=row is not null;
        _structureGo.Content=T(row?.Kind switch
        {StructureKind.Variable=>"GraphStructureVariableGo",StructureKind.Object=>"ObjScripts",_=>"GraphStructureGo"});
    }

    /// <summary>Only explicit navigation changes the selection; no graph alteration, history edit or implicit save.</summary>
    private async Task NavigateStructureAsync()
    {
        if(CurrentStructureEntry() is not {} row){RefreshStructureNavigator();return;}
        switch(row.Kind)
        {
            case StructureKind.Node when _draft.Find(row.Id) is not null:
                _armed=null;FocusNode(row.Id);break;
            case StructureKind.Variable:
                if(_variablePicker.Items.OfType<Choice>().FirstOrDefault(c=>c.Id==row.Id) is {} variable)
                {
                    _variablePicker.SelectedItem=variable;
                    ShowGraphSidebar(GraphSidebarSection.Data);
                    _variablePicker.BringIntoView();
                }
                break;
            case StructureKind.Object when _scene.Entities.Any(e=>e.Id==row.Id):
                try{await ObjectScriptsAsync(row.Id);}catch(Exception error){_status.Text=error.Message;}
                break;
        }
    }
}
