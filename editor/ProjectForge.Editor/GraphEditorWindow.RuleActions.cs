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
        foreach(var type in _draft.ObjectRuleVisualActions(owner).Where(type=>!options.Any(o=>o.Type==type)))
            options.Add((type,NodeLabel(type)));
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
        var literal=new Choice(Guid.Empty,T("RuleLiteral"));
        var readable=new[]{literal}.Concat(writable).Concat(original.Variables.Where(v=>!ownership.ContainsKey(v.Id))
            .Select(v=>new Choice(v.Id,v.Name+" ["+v.Id.ToString("N")[..8]+"]"))).ToArray();
        var primaryLabel=Label("");panel.Children.Add(primaryLabel);
        var operand=Pick("RuleOperand",readable);
        var effectMode=Pick("RuleEffectMode",Array.Empty<string>(),-1);
        var effectHelp=Label("");panel.Children.Add(effectHelp);
        var function=Pick("RuleFunction",functions.Select(f=>f.Label).ToArray(),functions.Length==0?-1:0);
        var configure=new Button{Name="RuleConfigureFunction",Content=T("GraphReadyConfigure"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var configuration=Label("");configuration.Name="RuleFunctionConfiguration";
        panel.Children.Add(configure);panel.Children.Add(configuration);
        var value=new TextBox {Name="RuleValue",MaxLength=11,Text="1"};
        panel.Children.Add(value);
        var secondaryLabel=Label("Y");panel.Children.Add(secondaryLabel);
        var secondaryOperand=Pick("RuleSecondaryOperand",readable);
        var secondaryValue=new TextBox {Name="RuleSecondaryValue",MaxLength=11,Text="0"};panel.Children.Add(secondaryValue);
        string Type()=>options[Math.Max(0,action.SelectedIndex)].Type;
        bool Write()=>Type()==GraphNodeTypes.SetInt;
        bool Flag()=>destination.SelectedItem is Choice target && ownership[target.Id].Toggle;
        bool NumericEffect()=>SceneGraphDraft.RuleVisualNumber(Type());
        bool Transform()=>GraphNodeTypes.IsTransformCommand(Type());
        bool Physics()=>GraphNodeTypes.IsPhysics2DCommand(Type());
        bool Axes()=>Transform()||Physics();
        bool Pair()=>GraphNodeTypes.IsPairTransformCommand(Type())||GraphNodeTypes.IsPairPhysics2DCommand(Type());
        bool Mirror()=>Type()==GraphNodeTypes.SetMirror;
        bool Animation()=>Type()==GraphNodeTypes.ControlAnimation;
        bool UsesOperand()=>Write()&&!Flag()||NumericEffect()||Axes();
        bool IsLiteral(ComboBox picker)=>picker.SelectedItem is Choice c&&c.Id==Guid.Empty;
        bool Literal()=>IsLiteral(operand);
        bool Readable(Guid id)=>readable.Any(c=>c.Id==id)||earlierResults().Any(c=>c.Id==id);
        bool HexEffect()=>Type() is GraphNodeTypes.SetTint or GraphNodeTypes.SetLightColor;
        string[] animationActions=["restart","pause","resume"];
        bool refreshingOperand=false;
        void RefreshOperand(ComboBox picker)
        {
            var selected=(picker.SelectedItem as Choice)?.Id??Guid.Empty;
            var choices=readable.Concat(earlierResults()).ToList();
            if(!choices.Any(c=>c.Id==selected))choices.Add(new Choice(selected,T("RulePendingUnavailable")));
            if(picker.ItemsSource is Choice[] current&&current.SequenceEqual(choices))return;
            refreshingOperand=true;
            try{picker.ItemsSource=choices.ToArray();picker.SelectedItem=choices.Single(c=>c.Id==selected);}
            finally{refreshingOperand=false;}
        }
        void SetEffectMode()
        {
            effectMode.ItemsSource=Mirror()?new[]{T("RuleMirrorNone"),T("RuleMirrorX"),T("RuleMirrorY"),T("RuleMirrorBoth")}:
                Animation()?animationActions.Select(AnimationActionLabel).ToArray():Array.Empty<string>();
            effectMode.SelectedIndex=Mirror()||Animation()?0:-1;
        }
        string EffectHelp()=>Type() switch
        {
            GraphNodeTypes.SetOpacity=>T("GraphOpacityHelp"),
            GraphNodeTypes.SetTint=>T("GraphTintHelp"),
            GraphNodeTypes.SetMirror=>T("GraphMirrorHelp"),
            GraphNodeTypes.ParticleBurst=>T("GraphParticleBurstHelp"),
            GraphNodeTypes.SetLightIntensity=>T("GraphLightPercentHelp"),
            GraphNodeTypes.SetLightCone=>T("GraphLightConeHelp"),
            GraphNodeTypes.SetLightRadius=>T("GraphLightRadiusHelp"),
            GraphNodeTypes.SetLightColor=>T("GraphLightColorHelp"),
            GraphNodeTypes.SetLightTint=>T("GraphLightTintHelp"),
            GraphNodeTypes.SetPosition2D=>T("GraphPositionHelp"),GraphNodeTypes.Translate2D=>T("GraphTranslateHelp"),
            GraphNodeTypes.SetRotation2D=>T("GraphRotationHelp"),GraphNodeTypes.Rotate2D=>T("GraphRotateHelp"),
            GraphNodeTypes.SetScale2D=>T("GraphScaleHelp"),
            GraphNodeTypes.SetVelocity2D=>T("GraphVelocityHelp"),GraphNodeTypes.ApplyImpulse2D=>T("GraphImpulseHelp"),
            GraphNodeTypes.SetAngularVelocity2D=>T("GraphAngularVelocityHelp"),GraphNodeTypes.ApplyAngularImpulse2D=>T("GraphAngularImpulseHelp"),
            GraphNodeTypes.PlayMaterialAudio=>T("GraphMaterialAudioHelp"),
            _=>""
        };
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
            RefreshOperand(operand);RefreshOperand(secondaryOperand);
            effectHelp.Text=UsesOperand()&&operand.SelectedItem is Choice source&&!Readable(source.Id)||
                Pair()&&secondaryOperand.SelectedItem is Choice second&&!Readable(second.Id)?T("RulePendingUnavailable"):EffectHelp();
            effectHelp.IsVisible=effectHelp.Text?.Length>0;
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
            operand.IsVisible=UsesOperand();
            effectMode.IsVisible=Animation()||Mirror()&&Literal();
            function.IsVisible=configure.IsVisible=configuration.IsVisible=Type()==GraphNodeTypes.CallFunction;
            configure.IsEnabled=!configuring&&function.SelectedIndex>=0;
            RefreshContext();
            value.IsVisible=UsesOperand()&&Literal()&&!Mirror();
            primaryLabel.Text=Pair()?"X":T(Physics()?"RuleAngularValue":"RuleTransformAngle");primaryLabel.IsVisible=Axes();
            secondaryLabel.IsVisible=secondaryOperand.IsVisible=Pair();
            secondaryValue.IsVisible=Pair()&&IsLiteral(secondaryOperand);
            changed();
        }
        action.SelectionChanged+=(_,_)=>{
            value.Text=Type() switch
            {
                GraphNodeTypes.SetOpacity or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightTint=>"100",
                GraphNodeTypes.SetTint or GraphNodeTypes.SetLightColor=>"#FFFFFF",
                GraphNodeTypes.SetPosition2D or GraphNodeTypes.SetRotation2D or GraphNodeTypes.SetVelocity2D or GraphNodeTypes.SetAngularVelocity2D=>"0",
                GraphNodeTypes.Translate2D or GraphNodeTypes.Rotate2D or GraphNodeTypes.ApplyImpulse2D or GraphNodeTypes.ApplyAngularImpulse2D=>"10",GraphNodeTypes.SetScale2D=>"100",
                GraphNodeTypes.SetLightRadius=>"128",GraphNodeTypes.SetLightCone=>"360",GraphNodeTypes.ParticleBurst=>"16",_=>"1"
            };
            secondaryValue.Text=Type()==GraphNodeTypes.SetScale2D?"100":"0";
            var range=SceneGraphDraft.RuleVisualRange(Type());
            value.PlaceholderText=HexEffect()?"#RRGGBB":NumericEffect()?$"{range.Minimum}–{range.Maximum}":T("RuleLiteral");
            SetEffectMode();Visibility();
        };
        destination.SelectionChanged+=(_,_)=>{SetOperation();Visibility();};
        operand.SelectionChanged+=(_,_)=>{if(!refreshingOperand)Visibility();};
        secondaryOperand.SelectionChanged+=(_,_)=>{if(!refreshingOperand)Visibility();};
        effectMode.SelectionChanged+=(_,_)=>changed();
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
        value.TextChanged+=(_,_)=>changed();secondaryValue.TextChanged+=(_,_)=>changed();
        SetOperation();SetEffectMode();Visibility();
        string Describe()
        {
            if(Write())return destination.SelectedItem+" · "+operation.SelectedItem+
                (operand.IsVisible&&operand.SelectedIndex>0?" "+operand.SelectedItem:"")+(value.IsVisible?" "+value.Text:"");
            if(function.IsVisible)return T("ObjCall")+": "+function.SelectedItem+(reviewed is null?"":" · "+T(ContextValid()?"GraphRuleFunctionReviewed":"RulePendingUnavailable"));
            if(Axes())return action.SelectedItem+" · "+primaryLabel.Text+": "+(Literal()?value.Text:operand.SelectedItem?.ToString())+
                (Pair()?" · Y: "+(IsLiteral(secondaryOperand)?secondaryValue.Text:secondaryOperand.SelectedItem?.ToString()):"");
            return action.SelectedItem+(effectMode.IsVisible?" · "+effectMode.SelectedItem:
                operand.IsVisible&&!Literal()?" · "+operand.SelectedItem:value.IsVisible?" · "+value.Text:"");
        }
        SceneGraphDraft.RuleAction Read()
        {
            var type=Type();
            int amount=0;
            Guid? input=null;
            if(UsesOperand())
            {
                if(operand.SelectedItem is not Choice choice||!Readable(choice.Id))throw new InvalidOperationException(T("RulePendingUnavailable"));
                if(choice.Id!=Guid.Empty)input=choice.Id;
            }
            if(Axes())
            {
                int second=0;Guid? secondId=null;
                if(!input.HasValue&&!int.TryParse(value.Text,out amount))throw new InvalidOperationException(T("ObjInvalid"));
                if(Pair())
                {
                    if(secondaryOperand.SelectedItem is not Choice choice||!Readable(choice.Id))throw new InvalidOperationException(T("RulePendingUnavailable"));
                    if(choice.Id!=Guid.Empty)secondId=choice.Id;
                    else if(!int.TryParse(secondaryValue.Text,out second))throw new InvalidOperationException(T("ObjInvalid"));
                }
                if(!(Physics()?GraphNodeTypes.ValidPhysics2DConstants(type,input.HasValue?null:amount,!Pair()||secondId.HasValue?null:second):
                    GraphNodeTypes.ValidTransformConstants(type,input.HasValue?null:amount,!Pair()||secondId.HasValue?null:second)))
                    throw new InvalidOperationException(T("ObjInvalid"));
                return new(type,amount,Operand:input,SecondaryAmount:second,SecondaryOperand:secondId);
            }
            if(NumericEffect()&&input is null)
            {
                if(Mirror())amount=effectMode.SelectedIndex;
                else if(HexEffect())
                {
                    var hex=(value.Text??"").Trim().TrimStart('#');
                    if(hex.Length!=6||!int.TryParse(hex,System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out amount))
                        throw new InvalidOperationException(T("GraphTintInvalid"));
                }
                else if(!int.TryParse(value.Text,out amount))throw new InvalidOperationException(T("ObjInvalid"));
                var range=SceneGraphDraft.RuleVisualRange(type);
                if(amount<range.Minimum||amount>range.Maximum)throw new InvalidOperationException(T("ObjInvalid"));
            }
            if(type==GraphNodeTypes.CallFunction)
            {
                if(function.SelectedIndex<0)throw new InvalidOperationException(T("GraphFunctionMissing"));
                var chosen=functions[function.SelectedIndex];
                if(chosen.Ready is not null&&reviewed is null)throw new InvalidOperationException(T("GraphRuleFunctionConfigureRequired"));
                if(!ContextValid())throw new InvalidOperationException(T("RulePendingUnavailable"));
                return new(type,Function:chosen.Ready is null?chosen.Function?.Id:null,Ready:chosen.Ready,Bindings:reviewed);
            }
            if(Animation())
            {
                if(effectMode.SelectedIndex<0||effectMode.SelectedIndex>=animationActions.Length)throw new InvalidOperationException(T("GraphAnimationInvalid"));
                return new(type,Text:animationActions[effectMode.SelectedIndex]);
            }
            if(!Write())return new(type,amount,action.SelectedIndex==0,Operand:input);
            if(destination.SelectedItem is not Choice target || operation.SelectedIndex<0)
                throw new InvalidOperationException(T("GraphVariableInvalid"));
            if(Flag())return new(type,operation.SelectedIndex==0?1:0,Destination:target.Id,Toggle:operation.SelectedIndex==2);
            type=operation.SelectedIndex switch {1=>GraphNodeTypes.AddInt,2=>GraphNodeTypes.SubtractInt,
                3=>GraphNodeTypes.MultiplyInt,_=>GraphNodeTypes.SetInt};
            if(!input.HasValue&&!int.TryParse(value.Text,out amount))throw new InvalidOperationException(T("ObjInvalid"));
            return new(type,amount,Destination:target.Id,Operand:input);
        }
        var border=new Border {Padding=new Thickness(8),CornerRadius=new CornerRadius(5),
            BorderBrush=Brush.Parse("#54606F"),BorderThickness=new Thickness(1),Child=panel};
        IEnumerable<PendingRuleResult> Results()=>function.IsVisible&&reviewed?.NewOutputIds is { } ids
            ?reviewed.NewOutputs.Select(p=>new PendingRuleResult(ids[p.Key],p.Value)):Array.Empty<PendingRuleResult>();
        return new(border,number,up,down,remove,Read,Describe,()=>function.IsVisible&&reviewed is not null?reviewed.NewOutputs.Values:Array.Empty<string>(),Results,RefreshContext);
    }
}
