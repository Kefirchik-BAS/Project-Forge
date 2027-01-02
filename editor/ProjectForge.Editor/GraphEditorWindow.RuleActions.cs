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
        Func<IEnumerable<PendingRuleResult>> Results,Action RefreshContext,Action<SceneGraphDraft.RuleAction> FillPreset);

    /// <summary>Build a parameter-aware action form shared by the true and false paths.</summary>
    private RuleActionCard MakeRuleActionCard(Choice[] writable,
        IReadOnlyDictionary<Guid,SceneGraphDraft.ParameterOwner> ownership,Action changed,Window dialogOwner,Guid owner,
        GraphDocument original,PaletteChoice[] catalog,Func<string[]> otherNames,Func<Choice[]> earlierResults)
    {
        var functions=_draft.LocalFunctions().Select(f=>new PaletteChoice(GraphNodeTypes.CallFunction,EditorLocalization.Format("GraphNamedCall",f.Name),f))
            .Concat(catalog.Where(c=>c.Ready is { } p&&original.Functions.Length+p.Functions.Length<=GraphFunction.MaxFunctions&&
                original.Nodes.Length+p.Nodes.Length+3<=GraphCompiler.MaxGraphNodes)).ToArray();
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
        var clipLabel=Label(T("GraphAnimationClip"));panel.Children.Add(clipLabel);
        var library=SceneAnimationLibrary.Read(_scene.Entities.Single(e=>e.Id==owner));
        var allowedClips=_draft.ObjectAnimationClips(owner).ToHashSet();
        var clips=library?.Clips.Where(c=>allowedClips.Contains(c.Id)).Select(c=>new Choice(c.Id,c.Name+" ["+c.Id.ToString("N")[..8]+"]")).ToArray()??[];
        var clipPicker=Pick("RuleAnimationClip",clips,Array.FindIndex(clips,c=>c.Id==library?.DefaultId));
        var effectHelp=Label("");panel.Children.Add(effectHelp);
        var functionSearch=new TextBox{Name="RuleFunctionSearch",MaxLength=128,PlaceholderText=T("GraphFunctionLibrarySearch")};
        var functionMatches=Label("");functionMatches.Name="RuleFunctionMatches";
        panel.Children.Add(functionSearch);panel.Children.Add(functionMatches);
        var function=Pick("RuleFunction",functions,functions.Length==0?-1:0);
        var functionInfo=Label("");functionInfo.Name="RuleFunctionInfo";panel.Children.Add(functionInfo);
        bool filteringFunctions=false;
        PaletteChoice? SelectedFunction()=>function.SelectedItem as PaletteChoice;
        // A search is only a view filter. Keep a configured choice and its exact bindings until the user actually chooses another.
        void FilterFunctions()
        {
            var selected=SelectedFunction();
            string[] words=(functionSearch.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            bool Matches(PaletteChoice choice)
            {
                if(choice.Function is not { } definition)return false;
                string haystack=choice.Label+" "+definition.Description+" "+definition.Id.ToString("D")+" "+
                    string.Join(" ",definition.Inputs.Concat(definition.Outputs).Select(p=>p.Name));
                return words.All(word=>haystack.Contains(word,StringComparison.OrdinalIgnoreCase));
            }
            var matches=functions.Where(Matches).ToArray();
            bool pinned=selected is not null&&!matches.Contains(selected);
            var visible=pinned?new[]{selected!}.Concat(matches).ToArray():matches;
            functionMatches.Text=EditorLocalization.Format(pinned?"RuleFunctionMatchesPinned":"RuleFunctionMatches",matches.Length);
            filteringFunctions=true;
            try
            {
                if(function.ItemsSource is not PaletteChoice[] current||!current.SequenceEqual(visible))
                {
                    function.ItemsSource=visible;
                    function.SelectedItem=selected??visible.FirstOrDefault();
                }
            }
            finally{filteringFunctions=false;}
            if(!ReferenceEquals(selected,SelectedFunction()))reviewed=null;
        }
        var configure=new Button{Name="RuleConfigureFunction",Content=T("GraphReadyConfigure"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var configuration=Label("");configuration.Name="RuleFunctionConfiguration";
        panel.Children.Add(configure);panel.Children.Add(configuration);
        var readFieldLabel=Label(T("RuleSnapshotField"));panel.Children.Add(readFieldLabel);
        var readField=Pick("RuleReadField",Array.Empty<KeyOption>(),-1);
        var readDestinationLabel=Label(T("RuleSnapshotDestination"));panel.Children.Add(readDestinationLabel);
        var readDestinations=new[]{new Choice(Guid.Empty,T("RuleSnapshotNewResult"))}
            .Concat(writable.Where(c=>!ownership[c.Id].Toggle)).Concat(original.Variables.Where(v=>!ownership.ContainsKey(v.Id))
                .Select(v=>new Choice(v.Id,v.Name+" ["+v.Id.ToString("N")[..8]+"]"))).ToArray();
        var readDestination=Pick("RuleReadDestination",readDestinations);
        var readName=new TextBox{Name="RuleReadResultName",MaxLength=80,PlaceholderText=T("RuleSnapshotNewResult")};panel.Children.Add(readName);
        var readResultId=Guid.NewGuid();
        bool NewReadResult()=>readDestination.SelectedItem is Choice{Id:var id}&&id==Guid.Empty;
        bool ResultNameAvailable(string name)=>name.Trim().Length is >=1 and <=80&&
            !original.Variables.Any(v=>string.Equals(v.Name,name.Trim(),StringComparison.OrdinalIgnoreCase))&&
            !otherNames().Any(n=>string.Equals(n,name.Trim(),StringComparison.OrdinalIgnoreCase));
        string SuggestedReadName()
        {
            string root=T("GraphRecipeResult");int index=1;
            while(!ResultNameAvailable(root+" "+index))index++;
            return root+" "+index;
        }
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
        bool SelectClip()=>Type()==GraphNodeTypes.SelectAnimation;
        bool ReadSnapshot()=>SceneGraphDraft.RuleSnapshotRead(Type());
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
            GraphNodeTypes.ReadTransform2D=>T("GraphPoseReadHelp"),
            GraphNodeTypes.ReadAnimationState=>T("GraphAnimationReadHelp"),
            GraphNodeTypes.SelectAnimation=>T("GraphAnimationSelectHelp"),
            _=>""
        };
        void SetOperation()
        {
            operation.ItemsSource=Flag()?new[]{T("RuleEnable"),T("RuleDisable"),T("RuleToggle")}:
                new[]{T("RuleAssign"),T("RuleAdd"),T("RuleSubtract"),T("RuleMultiply"),T("RuleDivide"),T("RuleRemainder")};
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
                Pair()&&secondaryOperand.SelectedItem is Choice second&&!Readable(second.Id)?T("RulePendingUnavailable"):
                Write()&&!Flag()&&operation.SelectedIndex is 4 or 5?T("RuleDivisorHelp"):EffectHelp();
            effectHelp.IsVisible=effectHelp.Text?.Length>0;
            if(reviewed is null)
            {
                configuration.Text=SelectedFunction()?.Ready is not null
                    ?T("GraphRuleFunctionConfigureRequired"):T("GraphRuleFunctionDefaults");
                return;
            }
            if(!ContextValid())
            {
                configuration.Text=T("RulePendingUnavailable");
                return;
            }
            if(SelectedFunction()?.Function is not { } definition)return;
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
            readFieldLabel.IsVisible=readField.IsVisible=readDestinationLabel.IsVisible=readDestination.IsVisible=ReadSnapshot();
            readName.IsVisible=ReadSnapshot()&&NewReadResult();
            operand.IsVisible=UsesOperand();
            effectMode.IsVisible=Animation()||Mirror()&&Literal();
            clipLabel.IsVisible=clipPicker.IsVisible=SelectClip();
            functionSearch.IsVisible=functionMatches.IsVisible=function.IsVisible=functionInfo.IsVisible=configure.IsVisible=configuration.IsVisible=Type()==GraphNodeTypes.CallFunction;
            functionInfo.Text=SelectedFunction()?.Function?.Description??"";
            functionInfo.IsVisible=function.IsVisible&&!string.IsNullOrWhiteSpace(functionInfo.Text);
            configure.IsEnabled=!configuring&&SelectedFunction() is not null;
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
            SetEffectMode();
            if(ReadSnapshot())
            {
                bool pose=Type()==GraphNodeTypes.ReadTransform2D;
                readField.ItemsSource=(pose?new[]{"position_x","position_y","rotation_degrees","scale_x_percent","scale_y_percent"}:
                    new[]{"frame","sequence","progress_percent","paused","finished","frame_count","sequence_length"})
                    .Select(field=>new KeyOption(field,pose?PoseFieldLabel(field):AnimationFieldLabel(field))).ToArray();
                readField.SelectedIndex=0;
                if(string.IsNullOrWhiteSpace(readName.Text))readName.Text=SuggestedReadName();
            }
            Visibility();
        };
        readField.SelectionChanged+=(_,_)=>changed();
        readDestination.SelectionChanged+=(_,_)=>Visibility();
        readName.TextChanged+=(_,_)=>changed();
        destination.SelectionChanged+=(_,_)=>{SetOperation();Visibility();};
        operand.SelectionChanged+=(_,_)=>{if(!refreshingOperand)Visibility();};
        secondaryOperand.SelectionChanged+=(_,_)=>{if(!refreshingOperand)Visibility();};
        effectMode.SelectionChanged+=(_,_)=>changed();
        clipPicker.SelectionChanged+=(_,_)=>changed();
        operation.SelectionChanged+=(_,_)=>Visibility();
        function.SelectionChanged+=(_,_)=>{if(filteringFunctions)return;reviewed=null;FilterFunctions();Visibility();};
        functionSearch.TextChanged+=(_,_)=>{FilterFunctions();Visibility();};
        configure.Click+=async(_,_)=>
        {
            if(configuring||SelectedFunction() is not { } choice||!function.IsVisible)return;
            if(choice.Function is not { } definition)return;
            configuring=true;Visibility();
            string? problem=null;
            try
            {
                bool Current()=>dialogOwner.IsVisible&&ReferenceEquals(original,_draft.Document)&&function.IsVisible&&ReferenceEquals(SelectedFunction(),choice);
                var bindings=await ConfigureFunctionAsync(definition,Guid.Empty,original,Current,choice.Ready is not null,
                    dialogOwner:dialogOwner,ownerFilter:owner,pending:reviewed,reservedNames:otherNames(),earlierResults:earlierResults());
                if(bindings is not null&&Current())reviewed=bindings;
            }
            catch(Exception error){problem=error.Message;}
            finally{configuring=false;Visibility();if(problem is not null)configuration.Text=problem;}
        };
        value.TextChanged+=(_,_)=>changed();secondaryValue.TextChanged+=(_,_)=>changed();
        SetOperation();SetEffectMode();FilterFunctions();Visibility();
        string Describe()
        {
            if(Write())return destination.SelectedItem+" · "+operation.SelectedItem+
                (operand.IsVisible&&operand.SelectedIndex>0?" "+operand.SelectedItem:"")+(value.IsVisible?" "+value.Text:"");
            if(ReadSnapshot())return action.SelectedItem+" · "+readField.SelectedItem+" → "+
                (NewReadResult()?readName.Text:readDestination.SelectedItem?.ToString())+
                (NewReadResult()&&!ResultNameAvailable(readName.Text??"")?" · "+T("GraphVariableInvalid"):"");
            if(SelectClip())return action.SelectedItem+" · "+(clipPicker.SelectedItem?.ToString()??T("GraphAnimationClipInvalid"));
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
            if(ReadSnapshot())
            {
                if(readField.SelectedItem is not KeyOption field||!SceneGraphDraft.ValidRuleReadSource(type,field.Key)||
                    readDestination.SelectedItem is not Choice readTarget)
                    throw new InvalidOperationException(T("GraphVariableInvalid"));
                if(readTarget.Id==Guid.Empty)
                {
                    if(!ResultNameAvailable(readName.Text??""))throw new InvalidOperationException(T("GraphVariableInvalid"));
                    return new(type,Destination:readResultId,Text:field.Key,NewResultName:readName.Text!.Trim());
                }
                return new(type,Destination:readTarget.Id,Text:field.Key);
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
                if(SelectedFunction() is not { } chosen)throw new InvalidOperationException(T("GraphFunctionMissing"));
                if(chosen.Ready is not null&&reviewed is null)throw new InvalidOperationException(T("GraphRuleFunctionConfigureRequired"));
                if(!ContextValid())throw new InvalidOperationException(T("RulePendingUnavailable"));
                return new(type,Function:chosen.Ready is null?chosen.Function?.Id:null,Ready:chosen.Ready,Bindings:reviewed);
            }
            if(SelectClip())
            {
                if(clipPicker.SelectedItem is not Choice selectedClip)throw new InvalidOperationException(T("GraphAnimationClipInvalid"));
                return new(type,Clip:selectedClip.Id);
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
                3=>GraphNodeTypes.MultiplyInt,4=>GraphNodeTypes.DivideInt,5=>GraphNodeTypes.ModuloInt,_=>GraphNodeTypes.SetInt};
            if(!input.HasValue&&!int.TryParse(value.Text,out amount))throw new InvalidOperationException(T("ObjInvalid"));
            if(GraphNodeTypes.RequiresNonZero(type)&&!input.HasValue&&amount==0)throw new InvalidOperationException(T("GraphDivisorInvalid"));
            return new(type,amount,Destination:target.Id,Operand:input);
        }
        var border=new Border {Padding=new Thickness(8),CornerRadius=new CornerRadius(5),
            BorderBrush=Brush.Parse("#54606F"),BorderThickness=new Thickness(1),Child=panel};
        IEnumerable<PendingRuleResult> Results()
        {
            if(ReadSnapshot()&&NewReadResult()&&!string.IsNullOrWhiteSpace(readName.Text))
                return new[]{new PendingRuleResult(readResultId,readName.Text.Trim())};
            return function.IsVisible&&reviewed?.NewOutputIds is { } ids
                ?reviewed.NewOutputs.Select(p=>new PendingRuleResult(ids[p.Key],p.Value)):Array.Empty<PendingRuleResult>();
        }
        // Recipes populate ordinary fields only. Keep the existing read/validation path authoritative.
        void FillPreset(SceneGraphDraft.RuleAction step)
        {
            bool write=GraphNodeTypes.IsInteger(step.Type)&&!GraphNodeTypes.IsBranch(step.Type);
            int index=step.Type==GraphNodeTypes.SetVisible?(step.Visible?0:1):options.FindIndex(o=>o.Type==(write?GraphNodeTypes.SetInt:step.Type));
            if(index<0||!write&&!_draft.ObjectRuleVisualActions(owner).Contains(step.Type)||
                step.SecondaryOperand.HasValue||step.Function.HasValue||step.Ready is not null||
                step.Bindings is not null||step.Toggle||step.NewResultName is not null||SceneGraphDraft.RuleSnapshotRead(step.Type))
                throw new InvalidOperationException(T("GraphNodeUnavailable"));
            action.SelectedIndex=index;
            if(write)
            {
                destination.SelectedItem=writable.SingleOrDefault(p=>p.Id==step.Destination)??throw new InvalidOperationException(T("GraphVariableInvalid"));
                operation.SelectedIndex=Flag()?(step.Amount==1?0:1):step.Type switch
                {GraphNodeTypes.AddInt=>1,GraphNodeTypes.SubtractInt=>2,GraphNodeTypes.MultiplyInt=>3,
                 GraphNodeTypes.DivideInt=>4,GraphNodeTypes.ModuloInt=>5,_=>0};
            }
            else if(step.Destination.HasValue)throw new InvalidOperationException(T("GraphVariableInvalid"));
            operand.SelectedItem=readable.SingleOrDefault(p=>p.Id==(step.Operand??Guid.Empty))??throw new InvalidOperationException(T("GraphVariableInvalid"));
            secondaryOperand.SelectedIndex=0;
            if(Mirror())effectMode.SelectedIndex=step.Amount;
            else if(Animation())effectMode.SelectedIndex=Array.IndexOf(animationActions,step.Text);
            else if(SelectClip())clipPicker.SelectedItem=clips.SingleOrDefault(c=>c.Id==step.Clip)??throw new InvalidOperationException(T("GraphAnimationClipInvalid"));
            else if(NumericEffect()||Axes()||write&&!Flag())value.Text=HexEffect()?"#"+step.Amount.ToString("X6"):
                step.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if(Pair())secondaryValue.Text=step.SecondaryAmount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            changed();
        }
        return new(border,number,up,down,remove,Read,Describe,()=>Results().Select(r=>r.Name),Results,RefreshContext,FillPreset);
    }
}
