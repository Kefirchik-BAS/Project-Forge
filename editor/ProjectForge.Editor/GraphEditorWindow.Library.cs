using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Read a chosen graph only, select a self-contained function and copy it into free canvas space.</summary>
    private async Task ImportProjectFunctionAsync()
    {
        var selection=await SelectProjectFunctionAsync();
        if(selection is not { } selected)return;
        var package=selected.Package;
        TryEdit(()=>
        {
            double left=package.Nodes.Min(n=>n.Position.X),top=package.Nodes.Min(n=>n.Position.Y);
            double width=package.Nodes.Max(n=>n.Position.X+NodeWidth(n.NodeTypeId))-left;
            double height=package.Nodes.Max(n=>n.Position.Y+Math.Max(260,NodeHeight(n.NodeTypeId)))-top;
            double callHeight=selected.AddCall?Math.Max(260,NodeHeight(GraphNodeTypes.CallFunction))+40:0;
            var position=FindFreePosition(_scroll.Offset.X/_zoom-_originX+30,_scroll.Offset.Y/_zoom-_originY+30,
                selected.AddCall?Math.Max(width,NodeWidth(GraphNodeTypes.CallFunction)):width,height+callHeight);
            GraphPosition? callPosition=selected.AddCall?new GraphPosition {X=position.X,Y=position.Y+height+40}:null;
            _selected=_draft.ImportFunctionPackage(package,position.X,position.Y,callPosition);
            _armed=null;Refresh();FocusNode(_selected.Value);
        });
    }

    private sealed record FunctionLibrarySelection(GraphFunctionPackage Package,bool AddCall);

    /// <summary>Draw the selected portable function and captured dependencies in actual compiler connection order; never run code.</summary>
    private static void BuildFunctionFlowPreview(StackPanel host,GraphDocument snapshot,GraphFunctionPackage package)
    {
        const int rowLimit=96;
        int remaining=rowLimit;
        var nodes=package.Nodes.ToDictionary(n=>n.Id);
        var functions=package.Functions.ToDictionary(f=>f.Id);
        var ordered=package.Functions.OrderBy(f=>f.Id==package.RootId?0:1).ToArray();
        host.Children.Add(Label(T("GraphFunctionFlowTitle"),true));
        foreach(var function in ordered)
        {
            if(remaining==0)break;
            var parameters=function.Inputs.Concat(function.Outputs).ToDictionary(p=>p.Id,p=>p.Name);
            string Variable(GraphNode n,string field)=>SceneGraphDraft.ReadId(n,field) is Guid id?
                parameters.GetValueOrDefault(id,T("GraphMissing")):"";
            var card=new StackPanel{Spacing=5};
            card.Children.Add(new TextBlock{Text=function.Name,FontWeight=FontWeight.SemiBold,Foreground=Brush.Parse("#EEC27B"),TextWrapping=TextWrapping.Wrap});
            foreach(var step in GraphRuleProjection.Read(snapshot,function.EntryNodeId).Skip(1))
            {
                if(remaining==0)break;
                remaining--;
                string prefix=step.Port switch{"true"=>T("RuleThen")+" → ","false"=>T("RuleElse")+" → ",_=>"→ "};
                string text=step.Kind switch
                {
                    GraphRuleProjection.StepKind.Reference=>T("RuleReference")+(nodes.TryGetValue(step.Node,out var joined)?" · "+NodeLabel(joined.NodeTypeId):""),
                    GraphRuleProjection.StepKind.Missing=>T("RuleMissing"),
                    _=>nodes.TryGetValue(step.Node,out var n)?NodeLabel(n.NodeTypeId):T("RuleMissing")
                };
                if((step.Kind is GraphRuleProjection.StepKind.Action or GraphRuleProjection.StepKind.Condition)&&nodes.TryGetValue(step.Node,out var node))
                {
                    string destination=Variable(node,"variable_id"),operand=Variable(node,"operand_variable_id");
                    if(operand.Length==0&&node.Properties.TryGetValue("value",out var value)&&value.ValueKind==System.Text.Json.JsonValueKind.Number)
                        operand=value.GetRawText();
                    if(destination.Length>0)text+=" · "+destination+(operand.Length>0?" / "+operand:"");
                    if(node.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(node,"function_id") is Guid called&&functions.TryGetValue(called,out var target))
                    {
                        text+=" · "+target.Name;
                        string Binding(GraphFunctionParameter parameter,string field)
                        {
                            var binding=SceneGraphDraft.ReadCallBinding(node,field,parameter.Id);
                            if(binding.ValueKind==System.Text.Json.JsonValueKind.Number)return binding.GetRawText();
                            if(binding.ValueKind==System.Text.Json.JsonValueKind.String&&binding.TryGetGuid(out var id))
                                return parameters.GetValueOrDefault(id,T("GraphMissing"));
                            return field=="inputs"?parameter.DefaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture):"—";
                        }
                        foreach(var p in target.Inputs)text+="\n"+p.Name+" ← "+Binding(p,"inputs");
                        foreach(var p in target.Outputs)text+="\n"+p.Name+" → "+Binding(p,"outputs");
                    }
                    if(node.NodeTypeId==GraphNodeTypes.Message)
                        text+=" · "+SceneGraphDraft.ReadValue(node,"text");
                    if(node.NodeTypeId==GraphNodeTypes.ReturnFunction&&function.Outputs.Length>0)
                        text+=" · "+string.Join(", ",function.Outputs.Select(p=>p.Name));
                }
                card.Children.Add(new TextBlock{Text=prefix+text,Margin=new Thickness(Math.Min(4,step.Depth)*12,0,0,0),
                    FontSize=12,TextWrapping=TextWrapping.Wrap});
            }
            host.Children.Add(new Border{Padding=new Thickness(9),BorderThickness=new Thickness(1),
                BorderBrush=Brush.Parse("#48454D"),CornerRadius=new CornerRadius(5),Child=card});
        }
        if(remaining==0)host.Children.Add(Label(T("ObjScriptPreviewOverflow")));
    }

    /// <summary>Explicitly load a saved function snapshot, preview its exact body and import only on confirmation.</summary>
    private async Task<FunctionLibrarySelection?> SelectProjectFunctionAsync()
    {
        var dialog=new Window {Name="GraphFunctionLibraryDialog",Title=T("GraphFunctionLibrary"),Width=940,Height=640,
            MinWidth=670,MinHeight=460,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=10,Margin=new Thickness(14)};
        dialog.Content=layout;
        Guid allReadyId=Guid.NewGuid(),gameplayId=Guid.NewGuid(),statesId=Guid.NewGuid(),motionId=Guid.NewGuid(),progressionId=Guid.NewGuid(),interfaceId=Guid.NewGuid(),characterId=Guid.NewGuid(),commerceId=Guid.NewGuid(),decisionsId=Guid.NewGuid(),spatialId=Guid.NewGuid();
        var sources=new[]{new Choice(_scene.SceneId,T("GraphFunctionLibraryCurrent")),new Choice(Guid.Empty,T("GraphFunctionLibraryBuiltIn"))}
            .Concat(_targets.Select(s=>new Choice(s.SceneId,s.Name))).Append(new Choice(gameplayId,T("GraphFunctionLibraryGameplay"))).Append(new Choice(statesId,T("GraphFunctionLibraryStates"))).Append(new Choice(motionId,T("GraphFunctionLibraryMotion"))).Append(new Choice(progressionId,T("GraphFunctionLibraryProgression"))).Append(new Choice(interfaceId,T("GraphFunctionLibraryInterface"))).Append(new Choice(characterId,T("GraphFunctionLibraryCharacter"))).Append(new Choice(commerceId,T("GraphFunctionLibraryCommerce"))).Append(new Choice(decisionsId,T("GraphFunctionLibraryDecisions"))).Append(new Choice(spatialId,T("GraphFunctionLibrarySpatial"))).Append(new Choice(allReadyId,T("GraphFunctionLibraryAllReady"))).ToArray();
        var sourcePicker=new ComboBox{Name="GraphFunctionLibrarySource",ItemsSource=sources,SelectedIndex=_draft.Document.Functions.Length==0?sources.Length-1:0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var load=new Button{Name="GraphFunctionLibraryLoad",Content=T("GraphFunctionLibraryLoad")};
        var openFile=new Button{Name="GraphFunctionFileOpen",Content=T("GraphFunctionFileOpen"),IsEnabled=dialog.StorageProvider.CanOpen};
        var saveFile=new Button{Name="GraphFunctionFileSave",Content=T("GraphFunctionFileSave"),IsEnabled=false};
        var fileStatus=Label("");fileStatus.Name="GraphFunctionFileStatus";
        var fileType=new FilePickerFileType(T("GraphFunctionFileType")){Patterns=["*"+GraphFunctionPackageFile.Extension]};
        var search=new TextBox{Name="GraphFunctionLibrarySearch",MaxLength=128,PlaceholderText=T("GraphFunctionLibrarySearch")};
        var functions=new ListBox{Name="GraphFunctionLibraryPicker",HorizontalAlignment=HorizontalAlignment.Stretch};
        functions.ItemTemplate=new FuncDataTemplate<Choice>((row,_)=>
        {
            if(row is null)return null;
            var parts=row.Label.Split('\n',2);
            var card=new StackPanel{Margin=new Thickness(5,4),Spacing=2};
            card.Children.Add(new TextBlock{Text=parts[0],TextWrapping=TextWrapping.Wrap,FontSize=13,FontWeight=FontWeight.SemiBold});
            if(parts.Length>1)card.Children.Add(new TextBlock{Text=parts[1],TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.75});
            return card;
        });
        var info=Label("");info.Name="GraphFunctionLibraryInfo";
        var resultCount=Label("");resultCount.Name="GraphFunctionLibraryCount";resultCount.Opacity=.8;
        var flow=new StackPanel{Name="GraphFunctionLibraryFlow",Spacing=6,IsVisible=false};
        var import=new Button{Name="GraphFunctionLibraryImport",Content=T("GraphFunctionLibraryImport"),IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Right};
        var importCall=new Button{Name="GraphFunctionLibraryImportCall",Content=T("GraphFunctionLibraryImportCall"),IsEnabled=false};
        var test=new Button{Name="GraphFunctionLibraryTest",Content=T("GraphFunctionTest"),IsEnabled=false};
        GraphDocument? snapshot=null;
        Dictionary<Guid,(GraphDocument Document,GraphFunction Function,string Category)>? allReady=null;
        bool showAllReady=false,filtering=false;
        Guid? fileRoot=null;
        GraphFunctionPackage? selected=null;
        bool loading=false;
        void Preview()
        {
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            flow.Children.Clear();flow.IsVisible=false;
            if(functions.SelectedItem is not Choice function)return;
            GraphDocument? chosenSnapshot=snapshot;
            if(showAllReady)
            {
                if(allReady is null||!allReady.TryGetValue(function.Id,out var ready))return;
                chosenSnapshot=ready.Document;
            }
            if(chosenSnapshot is null)return;
            try
            {
                selected=GraphFunctionPackage.Capture(chosenSnapshot,function.Id);
                info.Text=EditorLocalization.Format("GraphFunctionLibraryInfo",selected.Functions.Length,selected.Nodes.Length,
                    selected.Root.Inputs.Length,selected.Root.Outputs.Length);
                if(!string.IsNullOrWhiteSpace(selected.Root.Description))info.Text+="\n"+selected.Root.Description;
                string Parameters(GraphFunctionParameter[] parameters)=>parameters.Length==0?"—":
                    string.Join(", ",parameters.Select(p=>p.Name+" = "+p.DefaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                info.Text+="\n"+T("GraphFunctionLibraryInputs")+": "+Parameters(selected.Root.Inputs)+
                    "\n"+T("GraphFunctionLibraryResults")+": "+Parameters(selected.Root.Outputs);
                BuildFunctionFlowPreview(flow,chosenSnapshot,selected);flow.IsVisible=true;
                bool fits=_draft.Document.Functions.Length+selected.Functions.Length<=GraphFunction.MaxFunctions&&
                    _draft.Document.Nodes.Length+selected.Nodes.Length<=GraphCompiler.MaxNodes&&
                    _draft.Document.Connections.Length+selected.Connections.Length<=GraphCompiler.MaxNodes*2;
                import.IsEnabled=fits;test.IsEnabled=true;saveFile.IsEnabled=!loading&&dialog.StorageProvider.CanSave;
                importCall.IsEnabled=fits&&_draft.Document.Nodes.Length+selected.Nodes.Length+1<=GraphCompiler.MaxNodes;
            }
            catch(GraphDiagnosticException error){selected=null;info.Text=T("GraphFunctionPortableScope")+" · "+error.Code;}
            catch(Exception error){selected=null;info.Text=error.Message;}
        }
        void Filter(Guid? previous=null)
        {
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            flow.Children.Clear();flow.IsVisible=false;
            if(!showAllReady&&snapshot is null)return;
            var terms=(search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            Choice[] items;int total;
            if(showAllReady&&allReady is not null)
            {
                total=allReady.Count;
                items=allReady.Values.Where(r=>terms.All(term=>FunctionMatchesTerm(r.Function,term)||
                    r.Category.Contains(term,StringComparison.OrdinalIgnoreCase)))
                    .Select(r=>new Choice(r.Function.Id,r.Function.Name+"\n"+r.Category.Split(" · ",StringSplitOptions.None)[^1])).ToArray();
            }
            else
            {
                var declarations=snapshot is not null&&SceneGraphDraft.SupportedFunctions(snapshot.Functions)
                    ?snapshot.Functions.Select(raw=>GraphFunction.TryRead(raw,out var f)?f!:throw new InvalidDataException()).Where(f=>fileRoot is null||f.Id==fileRoot).ToArray():[];
                total=declarations.Length;
                items=declarations.Where(f=>terms.All(term=>FunctionMatchesTerm(f,term))).Select(f=>new Choice(f.Id,f.Name)).ToArray();
            }
            resultCount.Text=EditorLocalization.Format("PrototypeGalleryCount",items.Length,total);
            filtering=true;
            try
            {
                functions.ItemsSource=items;
                functions.SelectedItem=items.FirstOrDefault(c=>c.Id==previous)??items.FirstOrDefault();
            }
            finally{filtering=false;}
            if(items.Length==0)info.Text=T(total==0?"GraphFunctionLibraryEmpty":"GraphFunctionLibraryNoMatches");
            else Preview();
        }
        void Show(GraphDocument? document,Guid? root=null)
        {
            flow.Children.Clear();flow.IsVisible=false;
            showAllReady=false;snapshot=document;fileRoot=root;selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            if(document is null){functions.ItemsSource=Array.Empty<Choice>();resultCount.Text="";info.Text=T("GraphFunctionLibraryEmpty");return;}
            Filter();
        }
        // Keep each function in its own legal-size catalog rather than constructing one oversized graph.
        void ShowAll()
        {
            allReady??=BuiltInFunctionGroups().SelectMany(group=>
                new SceneGraphDraft(group.Document,[]).LocalFunctions().Select(function=>
                    (Document:group.Document,Function:function,Category:T(group.LabelKey))))
                    .ToDictionary(row=>row.Function.Id);
            snapshot=null;fileRoot=null;showAllReady=true;Filter((functions.SelectedItem as Choice)?.Id);
        }
        functions.SelectionChanged+=(_,_)=>{if(!filtering)Preview();};
        search.PropertyChanged+=(_,change)=>
        {if(change.Property==TextBox.TextProperty&&!loading)Filter((functions.SelectedItem as Choice)?.Id);};
        sourcePicker.SelectionChanged+=(_,_)=>
        {
            snapshot=null;showAllReady=false;fileRoot=null;fileStatus.Text="";resultCount.Text="";selected=null;functions.ItemsSource=Array.Empty<Choice>();import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            info.Text="";flow.Children.Clear();flow.IsVisible=false;load.IsEnabled=!loading;
            // In-memory sources need no separate loading step. Saved scenes still require explicit reading.
            if(!loading&&sourcePicker.SelectedItem is Choice choice)
            {
                try
                {
                    if(choice.Id==allReadyId)ShowAll();
                    else if(choice.Id==Guid.Empty)Show(GraphFunctionRecipeCatalog.Create());
                    else if(choice.Id==gameplayId)Show(GraphFunctionRecipeCatalog.CreateGameplay());
                    else if(choice.Id==statesId)Show(GraphFunctionRecipeCatalog.CreateStates());
                    else if(choice.Id==motionId)Show(GraphFunctionRecipeCatalog.CreateMotion());
                    else if(choice.Id==progressionId)Show(GraphFunctionRecipeCatalog.CreateProgression());
                    else if(choice.Id==interfaceId)Show(GraphFunctionRecipeCatalog.CreateInterface());
                    else if(choice.Id==characterId)Show(GraphFunctionRecipeCatalog.CreateCharacter());
                    else if(choice.Id==commerceId)Show(GraphFunctionRecipeCatalog.CreateCommerce());
                    else if(choice.Id==decisionsId)Show(GraphFunctionRecipeCatalog.CreateDecisions());
                    else if(choice.Id==spatialId)Show(GraphFunctionRecipeCatalog.CreateSpatial());
                    else if(choice.Id==_scene.SceneId)Show(_draft.Document);
                }
                catch(Exception error){info.Text=error.Message;}
            }
        };
        load.Click+=async(_,_)=>
        {
            if(loading||sourcePicker.SelectedItem is not Choice source)return;
            loading=true;load.IsEnabled=false;sourcePicker.IsEnabled=false;openFile.IsEnabled=false;fileStatus.Text="";resultCount.Text="";snapshot=null;showAllReady=false;fileRoot=null;functions.ItemsSource=Array.Empty<Choice>();
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;info.Text=T("GraphFunctionLibraryLoading");
            flow.Children.Clear();flow.IsVisible=false;
            try
            {
                if(source.Id==allReadyId){ShowAll();return;}
                GraphDocument? document=source.Id==_scene.SceneId?_draft.Document:source.Id==Guid.Empty?GraphFunctionRecipeCatalog.Create():source.Id==gameplayId?GraphFunctionRecipeCatalog.CreateGameplay():source.Id==statesId?GraphFunctionRecipeCatalog.CreateStates():source.Id==motionId?GraphFunctionRecipeCatalog.CreateMotion():source.Id==progressionId?GraphFunctionRecipeCatalog.CreateProgression():source.Id==interfaceId?GraphFunctionRecipeCatalog.CreateInterface():source.Id==characterId?GraphFunctionRecipeCatalog.CreateCharacter():source.Id==commerceId?GraphFunctionRecipeCatalog.CreateCommerce():source.Id==decisionsId?GraphFunctionRecipeCatalog.CreateDecisions():source.Id==spatialId?GraphFunctionRecipeCatalog.CreateSpatial():
                    (await ProjectService.ReadSceneGraphSourceAsync(_project,_targets.Single(s=>s.SceneId==source.Id)))?.Document;
                if(dialog.IsVisible)Show(document);
            }
            catch(Exception error){if(dialog.IsVisible)info.Text=error.Message;}
            finally{loading=false;load.IsEnabled=true;sourcePicker.IsEnabled=true;openFile.IsEnabled=dialog.StorageProvider.CanOpen;if(dialog.IsVisible)Filter((functions.SelectedItem as Choice)?.Id);}
        };
        // A selected local package is decoded and validated; loading never installs it or mutates a graph.
        openFile.Click+=async(_,_)=>{
            if(loading||!dialog.StorageProvider.CanOpen)return;
            loading=true;load.IsEnabled=false;openFile.IsEnabled=false;sourcePicker.IsEnabled=false;saveFile.IsEnabled=false;
            try
            {
                var files=await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {Title=T("GraphFunctionFileOpen"),AllowMultiple=false,FileTypeFilter=[fileType]});
                if(files.FirstOrDefault() is not { } file)return;
                if(file.TryGetLocalPath() is not { } path)throw new InvalidDataException(T("GraphFunctionFileInvalid"));
                var package=await GraphFunctionPackageFile.ReadAsync(path);
                if(!dialog.IsVisible)return;
                search.Text="";
                // Preserve validated editor comments in the temporary selection document.
                Show(GraphNodeNotes.Write(package.CreateIsolatedDocument(),package.Notes),package.RootId);
                fileStatus.Text=EditorLocalization.Format("GraphFunctionFileLoaded",Path.GetFileName(path));
            }
            catch(Exception error){if(dialog.IsVisible)fileStatus.Text=error.Message;}
            finally{loading=false;load.IsEnabled=true;sourcePicker.IsEnabled=true;openFile.IsEnabled=dialog.StorageProvider.CanOpen;if(dialog.IsVisible)Filter((functions.SelectedItem as Choice)?.Id);}
        };
        // Export an independent, explicitly chosen file, refusing to overwrite an existing package.
        saveFile.Click+=async(_,_)=>{
            if(loading||selected is not { } package||!dialog.StorageProvider.CanSave)return;
            loading=true;saveFile.IsEnabled=false;openFile.IsEnabled=false;load.IsEnabled=false;sourcePicker.IsEnabled=false;
            try
            {
                var file=await dialog.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                    {Title=T("GraphFunctionFileSave"),SuggestedFileName="custom-node"+GraphFunctionPackageFile.Extension,
                        DefaultExtension=GraphFunctionPackageFile.Extension.TrimStart('.'),FileTypeChoices=[fileType]});
                if(file is null)return;
                if(file.TryGetLocalPath() is not { } path)throw new InvalidDataException(T("GraphFunctionFileInvalid"));
                await GraphFunctionPackageFile.SaveNewAsync(path,package);
                if(dialog.IsVisible)fileStatus.Text=EditorLocalization.Format("GraphFunctionFileSaved",Path.GetFileName(path));
            }
            catch(Exception error){if(dialog.IsVisible)fileStatus.Text=error.Message;}
            finally{loading=false;load.IsEnabled=true;sourcePicker.IsEnabled=true;openFile.IsEnabled=dialog.StorageProvider.CanOpen;if(dialog.IsVisible)Filter((functions.SelectedItem as Choice)?.Id);}
        };
        import.Click+=(_,_)=>{if(!loading&&selected is not null&&import.IsEnabled)dialog.Close(new FunctionLibrarySelection(selected,false));};
        importCall.Click+=(_,_)=>{if(!loading&&selected is not null&&importCall.IsEnabled)dialog.Close(new FunctionLibrarySelection(selected,true));};
        test.Click+=async(_,_)=>{if(!loading&&selected is { } package)await ShowFunctionTestAsync(dialog,()=>package);};
        layout.Children.Add(Label(T("GraphFunctionLibraryHelp")));
        var sourcesActions=new WrapPanel{Margin=new Thickness(0,2)};
        sourcesActions.Children.Add(load);sourcesActions.Children.Add(openFile);
        var leftHeader=new StackPanel{Spacing=5,Children={Label(T("GraphFunctionLibrarySource")),sourcePicker,sourcesActions,
            fileStatus,Label(T("GraphFunctionLibraryChoose")),search,resultCount}};
        var left=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),RowSpacing=8};
        left.Children.Add(leftHeader);Grid.SetRow(functions,1);left.Children.Add(functions);
        var right=new ScrollViewer{Content=new StackPanel{Spacing=9,Margin=new Thickness(5,0,5,0),Children={info,flow}}};
        var workspace=new Grid{ColumnDefinitions=new ColumnDefinitions("1*,1.4*"),ColumnSpacing=12};
        workspace.Children.Add(left);Grid.SetColumn(right,1);workspace.Children.Add(right);Grid.SetRow(workspace,1);layout.Children.Add(workspace);
        var actions=new WrapPanel{Margin=new Thickness(0,2),HorizontalAlignment=HorizontalAlignment.Right};
        actions.Children.Add(test);actions.Children.Add(saveFile);actions.Children.Add(import);actions.Children.Add(importCall);
        Grid.SetRow(actions,2);layout.Children.Add(actions);
        if(sourcePicker.SelectedItem is Choice initial&&initial.Id==allReadyId)ShowAll();else Show(_draft.Document);
        return await dialog.ShowDialog<FunctionLibrarySelection?>(this);
    }
}
