using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Jump to the exact graph variable without confusing locals or same-named object parameters.</summary>
    private void AddVariableLinks(GraphNode node)
    {
        foreach(var id in SceneGraphDraft.VariableReferences(node).Select(pair=>pair.Id).Distinct())
        {
            var variable=_draft.Document.Variables.FirstOrDefault(v=>v.Id==id);
            var owner=variable is null?_draft.FunctionScope(node.Id):null;
            var declaration=ResolveVariableFocus(id,owner?.Id);
            if(declaration is not {} resolved)continue;
            var link=new Button { Name="StudioVariableLink", Tag=id, Padding=new Thickness(6,4),
                HorizontalAlignment=HorizontalAlignment.Stretch, HorizontalContentAlignment=HorizontalAlignment.Left,
                Content=new TextBlock { Text="$ "+resolved.Name+"  ·  "+(variable is null?resolved.Scope:T("GraphInitial")+" "+variable.DefaultValue),
                    TextWrapping=TextWrapping.Wrap, Foreground=Brush.Parse("#A9DBF5") } };
            ToolTip.SetTip(link,T(owner is null?"StudioVariableLinkHelp":"GraphDataFocusHelp")+"\n"+id);
            link.Click+=(_,_)=>{
                if(owner is not null)
                {
                    PinFunctionVariableFocus(id,owner.Id);
                    return;
                }
                var choice=_variablePicker.Items.OfType<Choice>().FirstOrDefault(c=>c.Id==id);
                if(choice is null)return;
                _variablePicker.SelectedItem=choice;
                ShowGraphSidebar(GraphSidebarSection.Data);
                _variablePicker.BringIntoView();
                _variablePicker.Focus();
            };
            _inspector.Children.Add(link);
        }
    }
}
