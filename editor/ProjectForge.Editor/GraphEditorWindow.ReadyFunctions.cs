using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Capture the built-in catalog once per palette; show only packages fitting the selected route.</summary>
    private PaletteChoice[] ReadyFunctionChoices(Guid source,string port)
    {
        if(_workspace.HiddenCategories.Contains(PaletteCategory(GraphNodeTypes.CallFunction)))return [];
        IEnumerable<PaletteChoice> Group(GraphDocument catalog,string? label=null)=>
            new SceneGraphDraft(catalog,[]).LocalFunctions().Select(f=>GraphFunctionPackage.Capture(catalog,f.Id))
                .Where(package=>_draft.CanInsertReadyFunction(package,source,port))
                .Select(package=>new PaletteChoice(GraphNodeTypes.CallFunction,label is null?package.Root.Name:label+" · "+package.Root.Name,package.Root,package));
        return Group(GraphFunctionRecipeCatalog.Create()).Concat(Group(GraphFunctionRecipeCatalog.CreateGameplay(),T("GraphFunctionLibraryGameplay"))).ToArray();
    }

    /// <summary>Reserve a common empty rectangle for the connected call and its independent function body.</summary>
    private (GraphPosition Body,GraphPosition Call) ReadyFunctionPositions(GraphFunctionPackage package,double x,double y)
    {
        double left=package.Nodes.Min(n=>n.Position.X),top=package.Nodes.Min(n=>n.Position.Y);
        double width=package.Nodes.Max(n=>n.Position.X+NodeWidth(n.NodeTypeId))-left;
        double height=package.Nodes.Max(n=>n.Position.Y+Math.Max(260,NodeHeight(n.NodeTypeId)))-top;
        double callHeight=Math.Max(360,NodeHeight(GraphNodeTypes.CallFunction)+32*(package.Root.Inputs.Length+package.Root.Outputs.Length));
        var call=FindFreePosition(x,y,Math.Max(width,NodeWidth(GraphNodeTypes.CallFunction)),height+callHeight+60);
        return (new GraphPosition{X=call.X,Y=call.Y+callHeight+60},call);
    }

    /// <summary>Review literal or exact-variable inputs and result destinations for an imported or existing function.</summary>
    private async Task<ReadyFunctionBindings?> ConfigureFunctionAsync(GraphFunction root,Guid source,GraphDocument original,
        Func<bool> canInsert,bool importing)
    {
        if(!ReferenceEquals(original,_draft.Document)||!canInsert())return null;
        var owners=SceneGraphDraft.ParameterOwners(original);
        var choices=_draft.VariablesForNode(source).Select(v=>new Choice(v.Id,
            (owners.TryGetValue(v.Id,out var own)?((_scene.Entities.FirstOrDefault(e=>e.Id==own.Entity)?.Name??T("GraphMissing"))+" · "+own.Label):v.Name)+
            " ["+v.Id.ToString("N")[..8]+"]")).ToArray();
        var dialog=new Window {Name="GraphReadyFunctionWindow",Title=T("GraphReadyConfigure"),Width=640,Height=580,
            MinWidth=420,MinHeight=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var fields=new StackPanel{Spacing=8};
        var header=Label(root.Name,true);header.Foreground=Brush.Parse("#FFC070");fields.Children.Add(header);
        fields.Children.Add(Label(root.Description??""));
        fields.Children.Add(Label(T(importing?"GraphReadyHelp":"GraphExistingFunctionHelp")));
        var inputFields=new List<(GraphFunctionParameter Parameter,ComboBox Mode,TextBox Literal)>();
        var outputFields=new List<(GraphFunctionParameter Parameter,ComboBox Mode,TextBox Name)>();
        var literal=new Choice(Guid.Empty,T("GraphFunctionLiteral"));
        var discard=new Choice(Guid.Empty,T("GraphFunctionDiscard"));
        var create=new Choice(Guid.NewGuid(),T("GraphReadyNewVariable"));
        var inputModes=new[]{literal}.Concat(choices).ToArray();
        var outputModes=new[]{discard,create}.Concat(choices).ToArray();
        var reserved=original.Variables.Select(v=>v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Suggest(string parameter)
        {
            var baseName=root.Name+" · "+parameter;
            if(baseName.Length>72)baseName=baseName[..72];
            string name=baseName;int suffix=2;
            while(!reserved.Add(name))name=baseName+" "+suffix++;
            return name;
        }
        fields.Children.Add(Label(T("GraphFunctionLibraryInputs"),true));
        foreach(var p in root.Inputs)
        {
            int i=inputFields.Count;
            var mode=new ComboBox{Name="GraphReadyInputMode"+i,ItemsSource=inputModes,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
            var value=new TextBox{Name="GraphReadyInputValue"+i,Text=p.DefaultValue.ToString(CultureInfo.InvariantCulture),MaxLength=12};
            var row=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=8};row.Children.Add(mode);Grid.SetColumn(value,1);row.Children.Add(value);
            fields.Children.Add(Label(p.Name));fields.Children.Add(row);inputFields.Add((p,mode,value));
        }
        fields.Children.Add(Label(T("GraphFunctionLibraryResults"),true));
        foreach(var p in root.Outputs)
        {
            int i=outputFields.Count;
            bool makeNew=choices.Length==0&&original.Variables.Length+i<32;
            var mode=new ComboBox{Name="GraphReadyOutputMode"+i,ItemsSource=outputModes,SelectedIndex=makeNew?1:0,HorizontalAlignment=HorizontalAlignment.Stretch};
            var name=new TextBox{Name="GraphReadyOutputName"+i,Text=Suggest(p.Name),MaxLength=80,IsVisible=makeNew};
            fields.Children.Add(Label(p.Name));fields.Children.Add(mode);fields.Children.Add(name);outputFields.Add((p,mode,name));
        }
        var status=Label("");status.Name="GraphReadyStatus";status.Foreground=Brush.Parse("#FFC070");
        var apply=new Button{Name="GraphReadyApply",Content=T("GraphReadyInsert"),Background=Brush.Parse("#FFC070"),Foreground=Brushes.Black};
        var cancel=new Button{Name="GraphReadyCancel",Content=T("Cancel"),IsCancel=true};
        ReadyFunctionBindings? Read()
        {
            if(!ReferenceEquals(original,_draft.Document)||!canInsert())return null;
            var inputs=new Dictionary<Guid,JsonElement>();var outputs=new Dictionary<Guid,Guid>();var added=new Dictionary<Guid,string>();
            foreach(var field in inputFields)
            {
                if(field.Mode.SelectedItem is not Choice mode)return null;
                if(mode.Id==Guid.Empty)
                {
                    if(!int.TryParse(field.Literal.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int number))return null;
                    inputs.Add(field.Parameter.Id,JsonSerializer.SerializeToElement(number));
                }
                else inputs.Add(field.Parameter.Id,JsonSerializer.SerializeToElement(mode.Id));
            }
            var names=original.Variables.Select(v=>v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var field in outputFields)
            {
                if(field.Mode.SelectedItem is not Choice mode)return null;
                if(mode.Id==create.Id)
                {
                    var name=field.Name.Text?.Trim()??"";
                    if(name.Length is <1 or >80||!names.Add(name))return null;
                    added.Add(field.Parameter.Id,name);
                }
                else if(mode.Id!=Guid.Empty)outputs.Add(field.Parameter.Id,mode.Id);
            }
            if(original.Variables.Length+added.Count>32||outputs.Values.Distinct().Count()!=outputs.Count)return null;
            return new(inputs,outputs,added);
        }
        void Update()
        {
            foreach(var field in inputFields)field.Literal.IsVisible=(field.Mode.SelectedItem as Choice)?.Id==Guid.Empty;
            foreach(var field in outputFields)field.Name.IsVisible=(field.Mode.SelectedItem as Choice)?.Id==create.Id;
            var bindings=Read();apply.IsEnabled=bindings is not null;
            status.Text=bindings is null?T("GraphReadyInvalid"):
                root.Outputs.Length!=0&&bindings.Outputs.Count+bindings.NewOutputs.Count==0?T("GraphReadyDiscardWarning"):T(importing?"GraphReadyOneUndo":"GraphExistingFunctionOneUndo");
        }
        foreach(var field in inputFields){field.Mode.SelectionChanged+=(_,_)=>Update();field.Literal.TextChanged+=(_,_)=>Update();}
        foreach(var field in outputFields){field.Mode.SelectionChanged+=(_,_)=>Update();field.Name.TextChanged+=(_,_)=>Update();}
        apply.Click+=(_,_)=>{if(Read() is { } reviewed)dialog.Close(reviewed);else Update();};
        cancel.Click+=(_,_)=>dialog.Close(null);
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=10};
        layout.Children.Add(new ScrollViewer{Content=fields});Grid.SetRow(status,1);layout.Children.Add(status);
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};Grid.SetRow(buttons,2);layout.Children.Add(buttons);
        dialog.Content=layout;Update();return await dialog.ShowDialog<ReadyFunctionBindings?>(this);
    }
}
