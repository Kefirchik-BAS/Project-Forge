using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ProjectForge.VisualLogic;
using System.Text.Json;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record ParameterChoice(int Mode,Guid Id,string Label)
    {
        public override string ToString()=>Label;
    }

    /// <summary>Edit function-local declarations in the entry inspector; the ordinary variable selectors show them in its body.</summary>
    private void BuildFunctionParameterEditor(GraphFunction function)
    {
        var panel=new StackPanel {Spacing=5};
        void Add(bool output)
        {
            string name;int n=1;
            do name=EditorLocalization.Format("GraphFunctionParameterDefault",n++);
            while(function.Inputs.Concat(function.Outputs).Any(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase)));
            _draft.AddFunctionParameter(function.Id,output,name,0);Refresh();
        }
        foreach(var output in new[]{false,true})
        {
            var parameters=output?function.Outputs:function.Inputs;
            panel.Children.Add(Label(T(output?"GraphFunctionOutput":"GraphFunctionInput")+" · "+parameters.Length,true));
            for(int i=0;i<parameters.Length;i++)
            {
                var p=parameters[i];
                var row=new StackPanel {Spacing=3};
                string suffix=(output?"Output":"Input")+i;
                var name=new TextBox{Name="GraphParameterName"+suffix,Text=p.Name,MaxLength=80};
                var def=new TextBox{Name="GraphParameterDefault"+suffix,Text=p.DefaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture),MaxLength=12};
                row.Children.Add(Label(T("GraphFunctionParameterName")));row.Children.Add(name);
                row.Children.Add(Label(T("GraphFunctionParameterValue")));row.Children.Add(def);
                var apply=MakeButton("GraphApply",()=>TryEdit(()=>
                {
                    if(!int.TryParse(def.Text,out var value))throw new InvalidOperationException(T("GraphIntInvalid"));
                    _draft.UpdateFunctionParameter(function.Id,p.Id,name.Text??"",value);Refresh();
                }));
                apply.Name="GraphParameterApply"+suffix;row.Children.Add(apply);
                var pin=MakeButton("GraphDataFocusPin",()=>PinFunctionVariableFocus(p.Id,function.Id));
                pin.IsEnabled=ResolveVariableFocus(p.Id,function.Id) is not null;
                pin.Name="GraphParameterFocus"+suffix;
                ToolTip.SetTip(pin,function.Name+" · "+p.Name+"\n"+p.Id.ToString("D"));
                row.Children.Add(pin);
                var remove=MakeButton("GraphFunctionParameterRemove",()=>TryEdit(()=>{_draft.RemoveFunctionParameter(function.Id,p.Id);Refresh();}));
                remove.Name="GraphParameterRemove"+suffix;row.Children.Add(remove);panel.Children.Add(row);
            }
            var button=MakeButton(output?"GraphFunctionAddOutput":"GraphFunctionAddInput",()=>TryEdit(()=>Add(output)));
            button.Name=output?"GraphFunctionAddOutput":"GraphFunctionAddInput";button.IsEnabled=parameters.Length<GraphFunction.MaxParameters;
            panel.Children.Add(button);
        }
        _inspector.Children.Add(new Expander{Name="GraphParameterExpander",Header=T("GraphFunctionParameters"),Content=panel,
            IsExpanded=function.Inputs.Length+function.Outputs.Length>0});
    }

    /// <summary>Expose only literal/default inputs for quick inline editing; variable links remain intact.</summary>
    private void InstallInlineCallInputs(GraphNode node,Canvas content,TextBlock summary,ContextMenu menu,double width,double height)
    {
        var function=_draft.LocalFunctions().FirstOrDefault(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id"));
        if(function is null)return;
        var literals=function.Inputs.Select(p=>(Parameter:p,Binding:SceneGraphDraft.ReadCallBinding(node,"inputs",p.Id)))
            .Where(item=>item.Binding.ValueKind==JsonValueKind.Undefined||item.Binding.ValueKind==JsonValueKind.Number&&item.Binding.TryGetInt32(out _)).ToArray();
        void Edit(GraphFunctionParameter parameter,JsonElement binding)
        {
            int value=binding.ValueKind==JsonValueKind.Number?binding.GetInt32():parameter.DefaultValue;
            EditCardInteger(content,width,height,"InlineCallLiteral",value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                EditorLocalization.Format("GraphInlineCallLiteral",parameter.Name),
                updated=>_draft.SetCallLiteral(node.Id,parameter.Id,updated));
        }
        foreach(var item in literals)
        {
            var action=new MenuItem {Name="GraphInlineCallLiteral",Header=EditorLocalization.Format("GraphInlineCallLiteral",item.Parameter.Name)};
            action.Click+=(_,_)=>{_selected=node.Id;Avalonia.Threading.Dispatcher.UIThread.Post(()=>Edit(item.Parameter,item.Binding));};
            menu.Items.Add(action);
        }
        if(function.Inputs.Length==1&&function.Outputs.Length==0&&literals.Length==1)summary.DoubleTapped+=(_,e)=>{Edit(literals[0].Parameter,literals[0].Binding);e.Handled=true;};
    }

    /// <summary>Show caller-local variable, literal or default input bindings and explicit output destinations.</summary>
    private void BuildCallParameterEditor(GraphNode node,ComboBox target,GraphFunction[] functions,StackPanel? inline=null,Action? finished=null)
    {
        var panel=new StackPanel{Spacing=5};
        var initialDocument=_draft.Document;
        var inputEditors=new List<(Guid Id,ComboBox Source,TextBox Literal)>();
        var outputEditors=new List<(Guid Id,ComboBox Target)>();
        var variables=_draft.VariablesForNode(node.Id);
        var original=SceneGraphDraft.ReadId(node,"function_id");
        JsonElement Bound(string key,Guid parameter)
        {
            if((target.SelectedItem as Choice)?.Id!=original||!node.Properties.TryGetValue(key,out var map)||map.ValueKind!=JsonValueKind.Object)
                return default;
            foreach(var field in map.EnumerateObject())
                if(Guid.TryParse(field.Name,out var id)&&id==parameter)return field.Value;
            return default;
        }
        void Rebuild()
        {
            panel.Children.Clear();inputEditors.Clear();outputEditors.Clear();
            if(target.SelectedItem is not Choice selected||functions.FirstOrDefault(f=>f.Id==selected.Id) is not { } function)return;
            for(int i=0;i<function.Inputs.Length;i++)
            {
                var p=function.Inputs[i];
                var options=new[]{new ParameterChoice(0,Guid.Empty,EditorLocalization.Format("GraphFunctionUseDefault",p.DefaultValue)),
                    new ParameterChoice(1,Guid.Empty,T("GraphFunctionLiteral"))}.Concat(variables.Select(v=>new ParameterChoice(2,v.Id,v.Name))).ToList();
                var binding=Bound("inputs",p.Id);int selectedIndex=0;
                if(binding.ValueKind==JsonValueKind.Number)selectedIndex=1;
                else if(binding.ValueKind==JsonValueKind.String&&binding.TryGetGuid(out var id))
                {
                    selectedIndex=options.FindIndex(o=>o.Mode==2&&o.Id==id);
                    if(selectedIndex<0){options.Add(new(2,id,T("GraphMissing")));selectedIndex=options.Count-1;}
                }
                var choice=new ComboBox{Name="GraphCallInput"+i,ItemsSource=options,SelectedIndex=selectedIndex};
                var literal=new TextBox{Name="GraphCallLiteral"+i,Text=binding.ValueKind==JsonValueKind.Number?binding.GetRawText():p.DefaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    IsVisible=selectedIndex==1,MaxLength=12};
                choice.SelectionChanged+=(_,_)=>literal.IsVisible=(choice.SelectedItem as ParameterChoice)?.Mode==1;
                panel.Children.Add(Label(T("GraphFunctionInput")+" · "+p.Name));panel.Children.Add(choice);panel.Children.Add(literal);
                inputEditors.Add((p.Id,choice,literal));
            }
            for(int i=0;i<function.Outputs.Length;i++)
            {
                var p=function.Outputs[i];
                var options=new[]{new Choice(Guid.Empty,T("GraphFunctionDiscard"))}.Concat(variables.Select(v=>new Choice(v.Id,v.Name))).ToList();
                var binding=Bound("outputs",p.Id);int selectedIndex=0;
                if(binding.ValueKind==JsonValueKind.String&&binding.TryGetGuid(out var id))
                {
                    selectedIndex=options.FindIndex(o=>o.Id==id);
                    if(selectedIndex<0){options.Add(new(id,T("GraphMissing")));selectedIndex=options.Count-1;}
                }
                var choice=new ComboBox{Name="GraphCallOutput"+i,ItemsSource=options,SelectedIndex=selectedIndex};
                panel.Children.Add(Label(T("GraphFunctionOutput")+" · "+p.Name));panel.Children.Add(choice);
                outputEditors.Add((p.Id,choice));
            }
        }
        target.SelectionChanged+=(_,_)=>Rebuild();Rebuild();
        if(inline is null&&functions.Any(f=>f.Id==original))
        {
            var configure=MakeButton("GraphEditCall",async()=>await ConfigureExistingCallAsync(node.Id));
            configure.Name="GraphCallConfigure";_inspector.Children.Add(configure);
        }
        (inline??_inspector).Children.Add(panel);
        var apply=MakeButton("GraphApply",()=>TryEdit(()=>
        {
            if(inline is not null&&!ReferenceEquals(initialDocument,_draft.Document))throw new InvalidOperationException(T("GraphVariableDropStale"));
            if(target.SelectedItem is not Choice selected)throw new InvalidOperationException(T("GraphFunctionMissing"));
            var inputs=new Dictionary<Guid,JsonElement>();var outputs=new Dictionary<Guid,Guid>();
            foreach(var row in inputEditors)
            {
                if(row.Source.SelectedItem is not ParameterChoice source)throw new InvalidOperationException(T("GraphFunctionBindingInvalid"));
                if(source.Mode==1)
                {
                    if(!int.TryParse(row.Literal.Text,out int value))throw new InvalidOperationException(T("GraphIntInvalid"));
                    inputs[row.Id]=JsonSerializer.SerializeToElement(value);
                }
                else if(source.Mode==2)inputs[row.Id]=JsonSerializer.SerializeToElement(source.Id);
            }
            foreach(var row in outputEditors)
                if(row.Target.SelectedItem is Choice choice&&choice.Id!=Guid.Empty)outputs[row.Id]=choice.Id;
            _draft.SetFunctionCall(node.Id,selected.Id,inputs,outputs);finished?.Invoke();Refresh();
        }));
        apply.Name="GraphFunctionApply";(inline??_inspector).Children.Add(apply);
    }
}
