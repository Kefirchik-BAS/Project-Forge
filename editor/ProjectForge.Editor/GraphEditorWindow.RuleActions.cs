using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record PendingRuleResult(Guid Id,string Name);

    /// <summary>One editable card in a new rule, with typed read and live caption.</summary>
    private sealed record RuleActionCard(Control View,TextBlock Number,Button Up,Button Down,Button Remove,
        Func<SceneGraphDraft.RuleAction> Read,Func<string> Describe,Func<IEnumerable<string>> ResultNames,
        Func<IEnumerable<PendingRuleResult>> Results,Action RefreshContext);

    /// <summary>Build a parameter-aware action form shared by the true and false paths.</summary>
    private RuleActionCard MakeRuleActionCard(Choice[] writable,
        IReadOnlyDictionary<Guid,SceneGraphDraft.ParameterOwner> ownership,Action changed,Window dialogOwner,Guid owner,
        GraphDocument original,PaletteChoice[] catalog,Func<string[]> otherNames,Func<Choice[]> earlierResults)
    {
        var functions=_draft.LocalFunctions().Select(f=>new PaletteChoice(GraphNodeTypes.CallFunction,EditorLocalization.Format("GraphNamedCall",f.Name),f))
            .Concat(catalog.Where(c=>c.Ready is { } p&&original.Functions.Length+p.Functions.Length<=GraphFunction.MaxFunctions&&
                original.Nodes.Length+p.Nodes.Length+3<=GraphCompiler.MaxNodes)).ToArray();
        ReadyFunctionBindings? reviewed=null;
        bool configuring=false;
        var options=new List<(string Type,string Caption)> {
            (GraphNodeTypes.SetVisible,T("ObjShow")),(GraphNodeTypes.SetVisible,T("ObjHide")),
            (GraphNodeTypes.SetOpacity,NodeLabel(GraphNodeTypes.SetOpacity)),
            (GraphNodeTypes.SetTint,NodeLabel(GraphNodeTypes.SetTint)),
            (GraphNodeTypes.FollowCamera,NodeLabel(GraphNodeTypes.FollowCamera))};
        if(writable.Length>0)options.Add((GraphNodeTypes.SetInt,T("RuleWrite")));
        if(functions.Length>0)options.Add((GraphNodeTypes.CallFunction,T("ObjCall")));
        var panel=new StackPanel {Spacing=4};
        var number=Label("",true);
        var up=new Button {Name="RuleStepUp",Content="↑"};
        var down=new Button {Name="RuleStepDown",Content="↓"};
        var remove=MakeButton("OwnRemove",()=>{});
        ToolTip.SetTip(up,T("RuleMoveUp"));ToolTip.SetTip(down,T("RuleMoveDown"));
        var tools=new StackPanel {Orientation=Orientation.Horizontal,Spacing=4};
        tools.Children.Add(number);tools.Children.Add(up);tools.Children.Add(down);tools.Children.Add(remove);
        panel.Children.Add(tools);
        ComboBox Pick(string name,object source,int index=0)
        {
            var box=new ComboBox {Name=name,HorizontalAlignment=HorizontalAlignment.Stretch,
                ItemsSource=(System.Collections.IEnumerable)source,SelectedIndex=index};
            panel.Children.Add(box);
            return box;
        }
        var action=Pick("RuleAction",options.Select(o=>o.Caption).ToArray());
        var destination=Pick("RuleDestination",writable,writable.Length==0?-1:0);
        var operation=Pick("RuleOperation",Array.Empty<string>(),-1);
        var operand=Pick("RuleOperand",new[]{new Choice(Guid.Empty,T("RuleLiteral"))}.Concat(writable).ToArray());
        var function=Pick("RuleFunction",functions.Select(f=>f.Label).ToArray(),functions.Length==0?-1:0);
        var configure=new Button{Name="RuleConfigureFunction",Content=T("GraphReadyConfigure"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var configuration=Label("");configuration.Name="RuleFunctionConfiguration";
        panel.Children.Add(configure);panel.Children.Add(configuration);
        var value=new TextBox {Name="RuleValue",MaxLength=11,Text="1"};
        panel.Children.Add(value);
        string Type()=>options[Math.Max(0,action.SelectedIndex)].Type;
        bool Write()=>Type()==GraphNodeTypes.SetInt;
        bool Flag()=>destination.SelectedItem is Choice target && ownership[target.Id].Toggle;
        void SetOperation()
        {
            operation.ItemsSource=Flag()?new[]{T("RuleEnable"),T("RuleDisable"),T("RuleToggle")}:
                new[]{T("RuleAssign"),T("RuleAdd"),T("RuleSubtract"),T("RuleMultiply")};
            operation.SelectedIndex=0;
        }
        bool ContextValid()=>reviewed is null||reviewed.References().All(id=>
            original.Variables.Any(v=>v.Id==id)||earlierResults().Any(c=>c.Id==id));
        string DescribeBinding(Guid id)=>original.Variables.FirstOrDefault(v=>v.Id==id)?.Name??
            earlierResults().FirstOrDefault(c=>c.Id==id)?.Label??T("RulePendingUnavailable");
        void RefreshContext()
        {
            if(reviewed is null)
            {
                configuration.Text=function.SelectedIndex>=0&&functions[function.SelectedIndex].Ready is not null
                    ?T("GraphRuleFunctionConfigureRequired"):T("GraphRuleFunctionDefaults");
                return;
            }
            if(!ContextValid())
            {
                configuration.Text=T("RulePendingUnavailable");
                return;
            }
            if(function.SelectedIndex<0||functions[function.SelectedIndex].Function is not { } definition)return;
            string Input(GraphFunctionParameter p)
            {
                if(!reviewed.Inputs.TryGetValue(p.Id,out var value))return p.DefaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return value.ValueKind==System.Text.Json.JsonValueKind.String&&value.TryGetGuid(out var id)?DescribeBinding(id):value.GetRawText();
            }
            string Output(GraphFunctionParameter p)=>reviewed.NewOutputs.TryGetValue(p.Id,out var name)?name:
                reviewed.Outputs.TryGetValue(p.Id,out var id)?DescribeBinding(id):T("GraphFunctionDiscard");
            configuration.Text=T("GraphFunctionLibraryInputs")+": "+string.Join("; ",definition.Inputs.Select(p=>p.Name+" = "+Input(p)))+
                "\n"+T("GraphFunctionLibraryResults")+": "+string.Join("; ",definition.Outputs.Select(p=>p.Name+" → "+Output(p)));
        }
        void Visibility()
        {
            destination.IsVisible=operation.IsVisible=Write();
            operand.IsVisible=Write()&&!Flag();
            function.IsVisible=configure.IsVisible=configuration.IsVisible=Type()==GraphNodeTypes.CallFunction;
            configure.IsEnabled=!configuring&&function.SelectedIndex>=0;
            RefreshContext();
            value.IsVisible=Type() is GraphNodeTypes.SetOpacity or GraphNodeTypes.SetTint ||
                Write()&&!Flag()&&operand.SelectedIndex==0;
            changed();
        }
        action.SelectionChanged+=(_,_)=>{
            value.Text=Type() switch {GraphNodeTypes.SetOpacity=>"100",GraphNodeTypes.SetTint=>"#FFFFFF",_=>"1"};
            value.PlaceholderText=Type() switch {GraphNodeTypes.SetOpacity=>"0–100",GraphNodeTypes.SetTint=>"#RRGGBB",_=>T("RuleLiteral")};
            Visibility();
        };
        destination.SelectionChanged+=(_,_)=>{SetOperation();Visibility();};
        operand.SelectionChanged+=(_,_)=>Visibility();
        operation.SelectionChanged+=(_,_)=>changed();
        function.SelectionChanged+=(_,_)=>{reviewed=null;Visibility();};
        configure.Click+=async(_,_)=>
        {
            if(configuring||function.SelectedIndex<0||!function.IsVisible)return;
            int selected=function.SelectedIndex;var choice=functions[selected];
            if(choice.Function is not { } definition)return;
            configuring=true;Visibility();
            string? problem=null;
            try
            {
                bool Current()=>dialogOwner.IsVisible&&ReferenceEquals(original,_draft.Document)&&function.IsVisible&&function.SelectedIndex==selected;
                var bindings=await ConfigureFunctionAsync(definition,Guid.Empty,original,Current,choice.Ready is not null,
                    dialogOwner:dialogOwner,ownerFilter:owner,pending:reviewed,reservedNames:otherNames(),earlierResults:earlierResults());
                if(bindings is not null&&Current())reviewed=bindings;
            }
            catch(Exception error){problem=error.Message;}
            finally{configuring=false;Visibility();if(problem is not null)configuration.Text=problem;}
        };
        value.TextChanged+=(_,_)=>changed();
        SetOperation();Visibility();
        string Describe()
        {
            if(Write())return destination.SelectedItem+" · "+operation.SelectedItem+
                (operand.IsVisible&&operand.SelectedIndex>0?" "+operand.SelectedItem:"")+(value.IsVisible?" "+value.Text:"");
            if(function.IsVisible)return T("ObjCall")+": "+function.SelectedItem+(reviewed is null?"":" · "+T(ContextValid()?"GraphRuleFunctionReviewed":"RulePendingUnavailable"));
            return action.SelectedItem+(value.IsVisible?" "+value.Text:"");
        }
        SceneGraphDraft.RuleAction Read()
        {
            var type=Type();
            int amount=0;
            if(type==GraphNodeTypes.SetOpacity && (!int.TryParse(value.Text,out amount)||amount is <0 or >100) ||
                type==GraphNodeTypes.SetTint && ((value.Text??"").Trim().TrimStart('#') is var hex &&
                    (hex.Length!=6||!int.TryParse(hex,System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture,out amount))))
                throw new InvalidOperationException(T("ObjInvalid"));
            if(type==GraphNodeTypes.CallFunction)
            {
                if(function.SelectedIndex<0)throw new InvalidOperationException(T("GraphFunctionMissing"));
                var chosen=functions[function.SelectedIndex];
                if(chosen.Ready is not null&&reviewed is null)throw new InvalidOperationException(T("GraphRuleFunctionConfigureRequired"));
                if(!ContextValid())throw new InvalidOperationException(T("RulePendingUnavailable"));
                return new(type,Function:chosen.Ready is null?chosen.Function?.Id:null,Ready:chosen.Ready,Bindings:reviewed);
            }
            if(!Write())return new(type,amount,action.SelectedIndex==0);
            if(destination.SelectedItem is not Choice target || operation.SelectedIndex<0)
                throw new InvalidOperationException(T("GraphVariableInvalid"));
            if(Flag())return new(type,operation.SelectedIndex==0?1:0,Destination:target.Id,Toggle:operation.SelectedIndex==2);
            type=operation.SelectedIndex switch {1=>GraphNodeTypes.AddInt,2=>GraphNodeTypes.SubtractInt,
                3=>GraphNodeTypes.MultiplyInt,_=>GraphNodeTypes.SetInt};
            Guid? input=null;
            if(operand.SelectedIndex>0 && operand.SelectedItem is Choice rhs)input=rhs.Id;
            else if(!int.TryParse(value.Text,out amount))throw new InvalidOperationException(T("ObjInvalid"));
            return new(type,amount,Destination:target.Id,Operand:input);
        }
        var border=new Border {Padding=new Thickness(8),CornerRadius=new CornerRadius(5),
            BorderBrush=Brush.Parse("#54606F"),BorderThickness=new Thickness(1),Child=panel};
        IEnumerable<PendingRuleResult> Results()=>function.IsVisible&&reviewed?.NewOutputIds is { } ids
            ?reviewed.NewOutputs.Select(p=>new PendingRuleResult(ids[p.Key],p.Value)):Array.Empty<PendingRuleResult>();
        return new(border,number,up,down,remove,Read,Describe,()=>function.IsVisible&&reviewed is not null?reviewed.NewOutputs.Values:Array.Empty<string>(),Results,RefreshContext);
    }
}
