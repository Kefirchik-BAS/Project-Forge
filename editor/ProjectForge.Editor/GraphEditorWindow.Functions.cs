using Avalonia.Controls;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Allocate space for a complete function skeleton and select its entry for naming.</summary>
    private void AddLocalFunction(double? preferredX = null, double? preferredY = null)
    {
        string name=NextFunctionName();
        double width=NodeWidth(GraphNodeTypes.FunctionEntry)+60;
        var position=FindFreePosition(preferredX ?? (_scroll.Offset.X/_zoom-_originX+30), preferredY ?? (_scroll.Offset.Y/_zoom-_originY+30),
            width+NodeWidth(GraphNodeTypes.ReturnFunction),Math.Max(260,Math.Max(NodeHeight(GraphNodeTypes.FunctionEntry),NodeHeight(GraphNodeTypes.ReturnFunction))));
        _selected=_draft.AddFunction(name,position.X,position.Y,position.X+width);
        _armed=null; Refresh(); FocusNode(_selected.Value);
    }

    /// <summary>Generate a localized unique name without changing the existing definitions.</summary>
    private string NextFunctionName()
    {
        var functions=_draft.LocalFunctions();
        int n=1;
        string name;
        do name=EditorLocalization.Format("GraphFunctionDefault",n++);
        while(functions.Any(f=>string.Equals(f.Name,name,StringComparison.OrdinalIgnoreCase)));
        return name;
    }

    /// <summary>Extract a chosen single-entry linear sequence while retaining every original node ID.</summary>
    private void BuildExtractFunctionTools(GraphNode node)
    {
        var chain=_draft.ExtractableChain(node.Id);
        if(chain.Length==0)return;
        var panel=new StackPanel {Spacing=5};
        var choices=chain.Select((n,i)=>new Choice(n.Id,$"{i+1}. {NodeLabel(n.NodeTypeId)} · {Summary(n)}")).ToArray();
        var last=new ComboBox {Name="GraphExtractLast",ItemsSource=choices,SelectedIndex=0,MaxWidth=320};
        var name=new TextBox {Name="GraphExtractName",Text=NextFunctionName(),MaxLength=80};
        panel.Children.Add(Label(T("GraphExtractHelp")));
        panel.Children.Add(Label(T("GraphExtractLast")));panel.Children.Add(last);
        panel.Children.Add(Label(T("GraphFunctionName")));panel.Children.Add(name);
        var extract=MakeButton("GraphExtractApply",()=>TryEdit(()=>
        {
            var end=last.SelectedItem as Choice??throw new InvalidOperationException(T("GraphExtractInvalid"));
            var nodes=chain.Take(Array.FindIndex(chain,n=>n.Id==end.Id)+1).ToArray();
            double Width(GraphNode n)=>_nodeLayouts.GetValueOrDefault(n.Id)?.Width??NodeWidth(n.NodeTypeId,n.Id);
            double Height(GraphNode n)=>_nodeLayouts.GetValueOrDefault(n.Id)?.Height??NodeHeight(n.NodeTypeId,n.Id);
            double entryWidth=NodeWidth(GraphNodeTypes.FunctionEntry),returnWidth=NodeWidth(GraphNodeTypes.ReturnFunction);
            double width=entryWidth+returnWidth+60*(nodes.Length+1)+nodes.Sum(Width);
            double height=Math.Max(260,nodes.Max(Height));
            var position=FindFreePosition(node.Position.X,node.Position.Y+height+60,width,height);
            double x=position.X+entryWidth+60;
            var placements=new Dictionary<Guid,GraphPosition>();
            foreach(var item in nodes)
            {
                placements[item.Id]=new GraphPosition {X=x,Y=position.Y};
                x+=Width(item)+60;
            }
            var exit=new GraphPosition {X=x,Y=position.Y};
            _selected=_draft.ExtractFunction(node.Id,end.Id,name.Text??"",position,exit,placements);
            _armed=null;Refresh();FocusNode(_selected.Value);
        }));
        extract.Name="GraphExtractApply";panel.Children.Add(extract);
        _inspector.Children.Add(new Expander {Name="GraphExtractExpander",Header=T("GraphExtractFunction"),Content=panel});
    }

    /// <summary>Expose function management directly at the entry and stable declaration references at call nodes.</summary>
    private void BuildFunctionInspector(GraphNode node)
    {
        var functions=_draft.LocalFunctions();
        _inspector.Children.Add(Label(T("GraphFunctionScopeHelp")));
        if(node.NodeTypeId==GraphNodeTypes.FunctionEntry)
        {
            var function=functions.FirstOrDefault(f=>f.EntryNodeId==node.Id);
            if(function is null){_inspector.Children.Add(Label(T("GraphMissing")));return;}
            _inspector.Children.Add(Label(T("GraphFunctionName")));
            var name=new TextBox { Name="GraphFunctionName", Text=function.Name, MaxLength=80 };
            _inspector.Children.Add(name);
            var rename=MakeButton("GraphFunctionRename",()=>TryEdit(()=>{_draft.RenameFunction(function.Id,name.Text??"");Refresh();}));
            rename.Name="GraphFunctionRename";_inspector.Children.Add(rename);
            _inspector.Children.Add(Label(T("GraphFunctionDescription")));
            var description=new TextBox {Name="GraphFunctionDescription",Text=function.Description??"",MaxLength=512,
                AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=60,MaxHeight=130};
            _inspector.Children.Add(description);
            var applyDescription=MakeButton("GraphFunctionDescriptionApply",()=>TryEdit(()=>
            {_draft.SetFunctionDescription(function.Id,description.Text);Refresh();}));
            applyDescription.Name="GraphFunctionDescriptionApply";_inspector.Children.Add(applyDescription);
            var remove=MakeButton("GraphFunctionDelete",()=>TryEdit(()=>
            {
                _draft.RemoveFunction(function.Id);_selected=null;_armed=null;Refresh();
            }));
            remove.Name="GraphFunctionDelete";_inspector.Children.Add(remove);
            BuildFunctionParameterEditor(function);
            var test=MakeButton("GraphFunctionTest",async()=>await ShowFunctionTestAsync(this,()=>GraphFunctionPackage.Capture(_draft.Document,function.Id)));
            test.Name="GraphFunctionTest";_inspector.Children.Add(test);
            var calls=_draft.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction &&
                SceneGraphDraft.ReadId(n,"function_id")==function.Id).Select(n=>new Choice(n.Id,
                    NodeLabel(n.NodeTypeId)+" · "+n.Id.ToString("N")[..8])).ToArray();
            _inspector.Children.Add(Label(EditorLocalization.Format("GraphFunctionCallSites",calls.Length)));
            if(calls.Length>0)
            {
                var sites=new ComboBox {Name="GraphFunctionCallSites",ItemsSource=calls,SelectedIndex=0};
                _inspector.Children.Add(sites);
                var go=MakeButton("GraphFunctionGoCall",()=>{if(sites.SelectedItem is Choice call)FocusNode(call.Id);});
                go.Name="GraphFunctionGoCall";_inspector.Children.Add(go);
            }
        }
        else if(node.NodeTypeId==GraphNodeTypes.CallFunction)
        {
            _inspector.Children.Add(Label(T("GraphFunctionTarget")));
            var items=functions.Select(f=>new Choice(f.Id,f.Name)).ToArray();
            var target=new ComboBox { Name="GraphFunctionTarget",ItemsSource=items,
                SelectedItem=items.FirstOrDefault(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id")) };
            _inspector.Children.Add(target);
            BuildCallParameterEditor(node,target,functions);
            var current=functions.FirstOrDefault(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id"));
            if(current is not null)
            {
                var go=MakeButton("GraphFunctionGoDefinition",()=>FocusNode(current.EntryNodeId));
                go.Name="GraphFunctionGoDefinition";_inspector.Children.Add(go);
                if (_draft.FunctionScope(node.Id)?.Id != current.Id)
                    BuildFunctionBodyAction(node, current, target: true);
            }
        }
    }
}
