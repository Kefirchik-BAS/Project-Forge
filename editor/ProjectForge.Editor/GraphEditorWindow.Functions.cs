using Avalonia.Controls;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Allocate space for a complete function skeleton and select its entry for naming.</summary>
    private void AddLocalFunction()
    {
        var functions=_draft.LocalFunctions();
        int n=1;
        string name;
        do name=EditorLocalization.Format("GraphFunctionDefault",n++);
        while(functions.Any(f=>string.Equals(f.Name,name,StringComparison.OrdinalIgnoreCase)));
        double width=NodeWidth(GraphNodeTypes.FunctionEntry)+60;
        var position=FindFreePosition(_scroll.Offset.X/_zoom-_originX+30,_scroll.Offset.Y/_zoom-_originY+30,
            width+NodeWidth(GraphNodeTypes.ReturnFunction),Math.Max(260,Math.Max(NodeHeight(GraphNodeTypes.FunctionEntry),NodeHeight(GraphNodeTypes.ReturnFunction))));
        _selected=_draft.AddFunction(name,position.X,position.Y,position.X+width);
        _armed=null; Refresh(); FocusNode(_selected.Value);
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
            var remove=MakeButton("GraphFunctionDelete",()=>TryEdit(()=>
            {
                _draft.RemoveFunction(function.Id);_selected=null;_armed=null;Refresh();
            }));
            remove.Name="GraphFunctionDelete";_inspector.Children.Add(remove);
        }
        else if(node.NodeTypeId==GraphNodeTypes.CallFunction)
        {
            _inspector.Children.Add(Label(T("GraphFunctionTarget")));
            var items=functions.Select(f=>new Choice(f.Id,f.Name)).ToArray();
            var target=new ComboBox { Name="GraphFunctionTarget",ItemsSource=items,
                SelectedItem=items.FirstOrDefault(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id")) };
            _inspector.Children.Add(target);
            var apply=MakeButton("GraphApply",()=>TryEdit(()=>
            {
                _draft.SetProperties(node.Id,"",(target.SelectedItem as Choice)?.Id,0);Refresh();
            }));
            apply.Name="GraphFunctionApply";_inspector.Children.Add(apply);
        }
    }
}
