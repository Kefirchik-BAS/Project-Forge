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
    /// <summary>One lazy catalog registry for standalone libraries and connected function palettes.</summary>
    private static IEnumerable<(GraphFunctionRecipeCatalog.Group Group,string LabelKey)> BuiltInFunctionSources()
    {
        yield return (GraphFunctionRecipeCatalog.Group.Basic,"GraphFunctionLibraryBuiltIn");
        yield return (GraphFunctionRecipeCatalog.Group.Resources,"GraphFunctionLibraryGameplay");
        yield return (GraphFunctionRecipeCatalog.Group.States,"GraphFunctionLibraryStates");
        yield return (GraphFunctionRecipeCatalog.Group.Motion,"GraphFunctionLibraryMotion");
        yield return (GraphFunctionRecipeCatalog.Group.Progression,"GraphFunctionLibraryProgression");
        yield return (GraphFunctionRecipeCatalog.Group.Interface,"GraphFunctionLibraryInterface");
        yield return (GraphFunctionRecipeCatalog.Group.Character,"GraphFunctionLibraryCharacter");
        yield return (GraphFunctionRecipeCatalog.Group.Commerce,"GraphFunctionLibraryCommerce");
        yield return (GraphFunctionRecipeCatalog.Group.Decisions,"GraphFunctionLibraryDecisions");
        yield return (GraphFunctionRecipeCatalog.Group.Spatial,"GraphFunctionLibrarySpatial");
        yield return (GraphFunctionRecipeCatalog.Group.Timing,"GraphFunctionLibraryTiming");
        yield return (GraphFunctionRecipeCatalog.Group.Numbers,"GraphFunctionLibraryNumbers");
    }

    /// <summary>Materialize ready function definitions only when the chosen library needs them.</summary>
    private static IEnumerable<(GraphDocument Document,string LabelKey,IReadOnlyDictionary<Guid,string> Keys)> BuiltInFunctionGroups()
    {
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var group in BuiltInFunctionSources())
        {
            var snapshot=GraphFunctionRecipeCatalog.CreateSnapshot(group.Group);
            if(snapshot.Keys.Values.Any(key=>!seen.Add(key)))throw new InvalidDataException(T("GraphReadyDuplicateKey"));
            yield return (snapshot.Document,group.LabelKey,snapshot.Keys);
        }
    }

    /// <summary>Favorite the source recipe identity, never an imported or localized function name.</summary>
    private bool ReadyFunctionFavorite(string? key)=>key is not null&&_workspace.ReadyFunctionFavorites.Contains(key,StringComparer.Ordinal);
    private void ToggleReadyFunctionFavorite(string key)
    {
        if(!GraphFunctionRecipeCatalog.ValidStableKey(key))throw new InvalidOperationException(T("GraphFunctionLibraryChoose"));
        var favorites=_workspace.ReadyFunctionFavorites.ToHashSet(StringComparer.Ordinal);
        if(!favorites.Remove(key))
        {
            if(favorites.Count>=256)throw new InvalidOperationException(T("GraphReadyFavoriteLimit"));
            favorites.Add(key);
        }
        var updated=_workspace with{ReadyFunctionFavorites=favorites.Order(StringComparer.Ordinal).ToArray()};
        updated.Save();_workspace=updated;
        _refreshPaletteAfterFavorite?.Invoke();
    }

    /// <summary>Capture one library snapshot for each authoring palette; reuse the same package identity across rule cards.</summary>
    private PaletteChoice[] BuiltInFunctionChoices()
    {
        if(_workspace.HiddenCategories.Contains(PaletteCategory(GraphNodeTypes.CallFunction)))return [];
        return BuiltInFunctionGroups().SelectMany(group=>
            new SceneGraphDraft(group.Document,[]).LocalFunctions().Select(f=>GraphFunctionPackage.Capture(group.Document,f.Id))
                .Select(package=>new PaletteChoice(GraphNodeTypes.CallFunction,group.LabelKey=="GraphFunctionLibraryBuiltIn"?
                    package.Root.Name:T(group.LabelKey)+" · "+package.Root.Name,package.Root,package,group.Keys[package.RootId]))).ToArray();
    }

    /// <summary>Show only packages that fit the selected route.</summary>
    private PaletteChoice[] ReadyFunctionChoices(Guid source,string port)=>BuiltInFunctionChoices().Where(choice=>
        choice.Ready is { } package&&_draft.CanInsertReadyFunction(package,source,port)).ToArray();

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
        Func<bool> canInsert,bool importing,GraphNode? existingCall=null,Window? dialogOwner=null,Guid? ownerFilter=null,
        ReadyFunctionBindings? pending=null,IReadOnlyCollection<string>? reservedNames=null,IReadOnlyList<Choice>? earlierResults=null)
    {
        if(!ReferenceEquals(original,_draft.Document)||!canInsert())return null;
        var owners=SceneGraphDraft.ParameterOwners(original);
        var choices=(source==Guid.Empty?original.Variables:_draft.VariablesForNode(source))
            .Where(v=>ownerFilter is null||!owners.TryGetValue(v.Id,out var binding)||binding.Entity==ownerFilter).Select(v=>new Choice(v.Id,
            (owners.TryGetValue(v.Id,out var own)?((_scene.Entities.FirstOrDefault(e=>e.Id==own.Entity)?.Name??T("GraphMissing"))+" · "+own.Label):v.Name)+
            " ["+v.Id.ToString("N")[..8]+"]")).Concat(earlierResults??Array.Empty<Choice>()).ToArray();
        var dialog=new Window {Name="GraphReadyFunctionWindow",Title=T("GraphReadyConfigure"),Width=640,Height=580,
            MinWidth=420,MinHeight=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var fields=new StackPanel{Spacing=8};
        var heading=new StackPanel{Spacing=4};
        var header=Label(root.Name,true);header.Name="StudioFunctionConfigureTitle";header.FontSize=16;heading.Children.Add(header);
        if(!string.IsNullOrWhiteSpace(root.Description))heading.Children.Add(Label(root.Description));
        heading.Children.Add(Label(T(dialogOwner is not null?"GraphRuleFunctionReviewHelp":existingCall is not null?"GraphEditCallHelp":importing?"GraphReadyHelp":"GraphExistingFunctionHelp")));
        var inputPanel=new StackPanel{Name="StudioFunctionInputs",Spacing=6};
        var outputPanel=new StackPanel{Name="StudioFunctionOutputs",Spacing=6};
        var inputFields=new List<(GraphFunctionParameter Parameter,ComboBox Mode,TextBox Literal,Guid DefaultId)>();
        var outputFields=new List<(GraphFunctionParameter Parameter,ComboBox Mode,TextBox Name)>();
        // The identity belongs to the reviewed card, not to the result name. Renaming a result retains later bindings.
        var plannedIds=dialogOwner is null?null:root.Outputs.ToDictionary(p=>p.Id,p=>
            pending?.NewOutputIds?.TryGetValue(p.Id,out var id)==true?id:Guid.NewGuid());
        var literal=new Choice(Guid.Empty,T("GraphFunctionLiteral"));
        var discard=new Choice(Guid.Empty,T("GraphFunctionDiscard"));
        var create=new Choice(Guid.NewGuid(),T("GraphReadyNewVariable"));
        var inputModes=new[]{literal}.Concat(choices).ToArray();
        var outputModes=new[]{discard,create}.Concat(choices).ToArray();
        var reserved=original.Variables.Select(v=>v.Name).Concat(reservedNames??Array.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Suggest(string parameter)
        {
            var baseName=root.Name+" · "+parameter;
            if(baseName.Length>72)baseName=baseName[..72];
            string name=baseName;int suffix=2;
            while(!reserved.Add(name))name=baseName+" "+suffix++;
            return name;
        }
        fields.Children.Add(StudioDialog.Section(T("GraphFunctionLibraryInputs"),inputPanel));
        if(root.Inputs.Length==0)inputPanel.Children.Add(Label("—"));
        foreach(var p in root.Inputs)
        {
            int i=inputFields.Count;
            var defaultId=Guid.NewGuid();
            var options=existingCall is null?inputModes:new[]{new Choice(defaultId,EditorLocalization.Format("GraphFunctionUseDefault",p.DefaultValue))}.Concat(inputModes).ToArray();
            var binding=existingCall is null?(pending?.Inputs.TryGetValue(p.Id,out var reviewed)==true?reviewed:default):SceneGraphDraft.ReadCallBinding(existingCall,"inputs",p.Id);
            int selected=0;
            string number=p.DefaultValue.ToString(CultureInfo.InvariantCulture);
            if(existingCall is not null||pending is not null)
            {
                if(binding.ValueKind==JsonValueKind.Number){selected=existingCall is null?0:1;number=binding.GetRawText();}
                else if(binding.ValueKind==JsonValueKind.String&&binding.TryGetGuid(out var id))selected=Array.FindIndex(options,c=>c.Id==id);
                else if(binding.ValueKind!=JsonValueKind.Undefined)selected=-1;
            }
            var mode=new ComboBox{Name="GraphReadyInputMode"+i,ItemsSource=options,SelectedIndex=selected,HorizontalAlignment=HorizontalAlignment.Stretch};
            var value=new TextBox{Name="GraphReadyInputValue"+i,Text=number,MaxLength=12};
            var row=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=8};row.Children.Add(mode);Grid.SetColumn(value,1);row.Children.Add(value);
            inputPanel.Children.Add(Label(p.Name));inputPanel.Children.Add(row);inputFields.Add((p,mode,value,defaultId));
        }
        fields.Children.Add(StudioDialog.Section(T("GraphFunctionLibraryResults"),outputPanel));
        if(root.Outputs.Length==0)outputPanel.Children.Add(Label("—"));
        foreach(var p in root.Outputs)
        {
            int i=outputFields.Count;
            bool makeNew=existingCall is null&&pending is null&&choices.Length==0&&original.Variables.Length+i+(reservedNames?.Count??0)<32;
            int selected=makeNew?1:0;
            if(existingCall is not null)
            {
                var binding=SceneGraphDraft.ReadCallBinding(existingCall,"outputs",p.Id);
                if(binding.ValueKind==JsonValueKind.String&&binding.TryGetGuid(out var id))selected=Array.FindIndex(outputModes,c=>c.Id==id);
                else if(binding.ValueKind!=JsonValueKind.Undefined)selected=-1;
            }
            string suggested=Suggest(p.Name);
            if(pending is not null)
            {
                selected=0;
                if(pending.NewOutputs.TryGetValue(p.Id,out var existingName)){selected=1;suggested=existingName;}
                else if(pending.Outputs.TryGetValue(p.Id,out var existingId))selected=Array.FindIndex(outputModes,c=>c.Id==existingId);
            }
            var mode=new ComboBox{Name="GraphReadyOutputMode"+i,ItemsSource=outputModes,SelectedIndex=selected,HorizontalAlignment=HorizontalAlignment.Stretch};
            var name=new TextBox{Name="GraphReadyOutputName"+i,Text=suggested,MaxLength=80,IsVisible=selected==1};
            outputPanel.Children.Add(Label(p.Name));outputPanel.Children.Add(mode);outputPanel.Children.Add(name);outputFields.Add((p,mode,name));
        }
        var status=Label("");status.Name="GraphReadyStatus";status.Foreground=Brush.Parse("#FFC070");
        var apply=new Button{Name="GraphReadyApply",Content=T(existingCall is not null||dialogOwner is not null?"GraphApply":"GraphReadyInsert")};apply.Classes.Add("primary");
        var cancel=new Button{Name="GraphReadyCancel",Content=T("Cancel"),IsCancel=true};
        ReadyFunctionBindings? Read()
        {
            if(!ReferenceEquals(original,_draft.Document)||!canInsert())return null;
            var inputs=new Dictionary<Guid,JsonElement>();var outputs=new Dictionary<Guid,Guid>();var added=new Dictionary<Guid,string>();
            foreach(var field in inputFields)
            {
                if(field.Mode.SelectedItem is not Choice mode)return null;
                if(mode.Id==field.DefaultId)continue;
                if(mode.Id==Guid.Empty)
                {
                    if(!int.TryParse(field.Literal.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int number))return null;
                    inputs.Add(field.Parameter.Id,JsonSerializer.SerializeToElement(number));
                }
                else inputs.Add(field.Parameter.Id,JsonSerializer.SerializeToElement(mode.Id));
            }
            var names=original.Variables.Select(v=>v.Name).Concat(reservedNames??Array.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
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
            if(original.Variables.Length+added.Count+(reservedNames?.Count??0)>32||outputs.Values.Distinct().Count()!=outputs.Count)return null;
            return new(inputs,outputs,added,plannedIds is null?null:added.Keys.ToDictionary(id=>id,id=>plannedIds[id]));
        }
        void Update()
        {
            foreach(var field in inputFields)
            {
                field.Literal.IsVisible=(field.Mode.SelectedItem as Choice)?.Id==Guid.Empty;
                Grid.SetColumnSpan(field.Mode,field.Literal.IsVisible?1:2);
            }
            foreach(var field in outputFields)field.Name.IsVisible=(field.Mode.SelectedItem as Choice)?.Id==create.Id;
            var bindings=Read();apply.IsEnabled=bindings is not null;
            status.Text=bindings is null?T("GraphReadyInvalid"):
                root.Outputs.Length!=0&&bindings.Outputs.Count+bindings.NewOutputs.Count==0?T("GraphReadyDiscardWarning"):T(dialogOwner is not null?"GraphRuleFunctionReviewHelp":existingCall is not null?"GraphEditCallOneUndo":importing?"GraphReadyOneUndo":"GraphExistingFunctionOneUndo");
        }
        foreach(var field in inputFields){field.Mode.SelectionChanged+=(_,_)=>Update();field.Literal.TextChanged+=(_,_)=>Update();}
        foreach(var field in outputFields){field.Mode.SelectionChanged+=(_,_)=>Update();field.Name.TextChanged+=(_,_)=>Update();}
        apply.Click+=(_,_)=>{if(Read() is { } reviewed)dialog.Close(reviewed);else Update();};
        cancel.Click+=(_,_)=>dialog.Close(null);
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,*,Auto,Auto"),RowSpacing=8};
        layout.Children.Add(StudioSurface(heading));
        var scroll=new ScrollViewer{Content=fields,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        Grid.SetRow(scroll,1);layout.Children.Add(scroll);Grid.SetRow(status,2);layout.Children.Add(status);
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};Grid.SetRow(buttons,3);layout.Children.Add(buttons);
        dialog.Content=layout;Update();return await dialog.ShowDialog<ReadyFunctionBindings?>(dialogOwner??this);
    }

    /// <summary>Open an existing call's exact settings from either workspace, preserving the original graph until apply.</summary>
    private async Task ConfigureExistingCallAsync(Guid id)
    {
        if(_quickAddPending||_saving||!IsVisible||_draft.Find(id) is not {NodeTypeId:GraphNodeTypes.CallFunction} node||
            _draft.LocalFunctions().FirstOrDefault(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id")) is not { } function)return;
        _quickAddPending=true;
        try
        {
            var original=_draft.Document;
            bool Current()=>IsVisible&&!_saving&&ReferenceEquals(original,_draft.Document)&&ReferenceEquals(node,_draft.Find(id));
            var bindings=await ConfigureFunctionAsync(function,id,original,Current,false,node);
            if(bindings is null)return;
            if(!Current()){_status.Text=T("GraphQuickConnectStale");return;}
            TryEdit(()=>
            {
                bool changed=_draft.ConfigureLocalCall(id,function.Id,bindings);
                _selected=id;_armed=null;Refresh();FocusNode(id);
                _status.Text=T(changed?"GraphEditCallOneUndo":"GraphEditCallUnchanged");
            });
        }
        catch(Exception error){if(IsVisible)_status.Text=error.Message;}
        finally{_quickAddPending=false;}
    }

}
