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
            if(content.Children.OfType<TextBox>().Any())return;
            var field=new TextBox {Name="InlineCallLiteral",Text=(binding.ValueKind==JsonValueKind.Number?binding.GetInt32():parameter.DefaultValue).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Width=Math.Min(156,width-18),Height=32,MaxLength=11};
            Canvas.SetLeft(field,6);Canvas.SetTop(field,Math.Max(0,(height-36)/2));
            ToolTip.SetTip(field,EditorLocalization.Format("GraphInlineCallLiteral",parameter.Name));
            field.KeyDown+=(_,e)=>
            {
                if(e.Key==Key.Escape)content.Children.Remove(field);
                else if(e.Key==Key.Enter)
                {
                    if(int.TryParse(field.Text,out var value))TryEdit(()=>{_draft.SetCallLiteral(node.Id,parameter.Id,value);Refresh();});
                    else field.BorderBrush=Brushes.OrangeRed;
                }
                else return;
                e.Handled=true;
            };
            field.LostFocus+=(_,_)=>content.Children.Remove(field);
            content.Children.Add(field);field.Focus();field.SelectAll();
        }
        foreach(var item in literals)
        {
            var action=new MenuItem {Name="GraphInlineCallLiteral",Header=EditorLocalization.Format("GraphInlineCallLiteral",item.Parameter.Name)};
            action.Click+=(_,_)=>{_selected=node.Id;Avalonia.Threading.Dispatcher.UIThread.Post(()=>Edit(item.Parameter,item.Binding));};
            menu.Items.Add(action);
        }
        if(literals.Length==1)summary.DoubleTapped+=(_,e)=>{Edit(literals[0].Parameter,literals[0].Binding);e.Handled=true;};
    }

    /// <summary>Show caller-local variable, literal or default input bindings and explicit output destinations.</summary>
    private void BuildCallParameterEditor(GraphNode node,ComboBox target,GraphFunction[] functions)
    {
        var panel=new StackPanel{Spacing=5};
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
        if(functions.Any(f=>f.Id==original))
        {
            var configure=MakeButton("GraphEditCall",async()=>await ConfigureExistingCallAsync(node.Id));
            configure.Name="GraphCallConfigure";_inspector.Children.Add(configure);
        }
        _inspector.Children.Add(panel);
        var apply=MakeButton("GraphApply",()=>TryEdit(()=>
        {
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
            _draft.SetFunctionCall(node.Id,selected.Id,inputs,outputs);Refresh();
        }));
        apply.Name="GraphFunctionApply";_inspector.Children.Add(apply);
    }
}
