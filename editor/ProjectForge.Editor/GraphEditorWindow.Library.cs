using Avalonia;
using Avalonia.Controls;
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
        var dialog=new Window {Name="GraphFunctionLibraryDialog",Title=T("GraphFunctionLibrary"),Width=760,Height=580,
            MinWidth=460,MinHeight=375,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var body=new StackPanel{Margin=new Thickness(14),Spacing=8};
        var layout=new Grid{RowDefinitions=new RowDefinitions("*,Auto"),RowSpacing=5};
        layout.Children.Add(new ScrollViewer{Content=body});dialog.Content=layout;
        Guid gameplayId=Guid.NewGuid(),statesId=Guid.NewGuid(),motionId=Guid.NewGuid(),progressionId=Guid.NewGuid(),interfaceId=Guid.NewGuid(),characterId=Guid.NewGuid(),commerceId=Guid.NewGuid(),decisionsId=Guid.NewGuid(),spatialId=Guid.NewGuid();
        var sources=new[]{new Choice(_scene.SceneId,T("GraphFunctionLibraryCurrent")),new Choice(Guid.Empty,T("GraphFunctionLibraryBuiltIn"))}
            .Concat(_targets.Select(s=>new Choice(s.SceneId,s.Name))).Append(new Choice(gameplayId,T("GraphFunctionLibraryGameplay"))).Append(new Choice(statesId,T("GraphFunctionLibraryStates"))).Append(new Choice(motionId,T("GraphFunctionLibraryMotion"))).Append(new Choice(progressionId,T("GraphFunctionLibraryProgression"))).Append(new Choice(interfaceId,T("GraphFunctionLibraryInterface"))).Append(new Choice(characterId,T("GraphFunctionLibraryCharacter"))).Append(new Choice(commerceId,T("GraphFunctionLibraryCommerce"))).Append(new Choice(decisionsId,T("GraphFunctionLibraryDecisions"))).Append(new Choice(spatialId,T("GraphFunctionLibrarySpatial"))).ToArray();
        var sourcePicker=new ComboBox{Name="GraphFunctionLibrarySource",ItemsSource=sources,SelectedIndex=_draft.Document.Functions.Length==0?1:0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var load=new Button{Name="GraphFunctionLibraryLoad",Content=T("GraphFunctionLibraryLoad")};
        var openFile=new Button{Name="GraphFunctionFileOpen",Content=T("GraphFunctionFileOpen"),IsEnabled=dialog.StorageProvider.CanOpen};
        var saveFile=new Button{Name="GraphFunctionFileSave",Content=T("GraphFunctionFileSave"),IsEnabled=false};
        var fileStatus=Label("");fileStatus.Name="GraphFunctionFileStatus";
        var fileType=new FilePickerFileType(T("GraphFunctionFileType")){Patterns=["*"+GraphFunctionPackageFile.Extension]};
        var search=new TextBox{Name="GraphFunctionLibrarySearch",MaxLength=128,PlaceholderText=T("GraphFunctionLibrarySearch")};
        var functions=new ComboBox{Name="GraphFunctionLibraryPicker",HorizontalAlignment=HorizontalAlignment.Stretch};
        var info=Label("");info.Name="GraphFunctionLibraryInfo";
        var flow=new StackPanel{Name="GraphFunctionLibraryFlow",Spacing=6,IsVisible=false};
        var import=new Button{Name="GraphFunctionLibraryImport",Content=T("GraphFunctionLibraryImport"),IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Right};
        var importCall=new Button{Name="GraphFunctionLibraryImportCall",Content=T("GraphFunctionLibraryImportCall"),IsEnabled=false};
        var test=new Button{Name="GraphFunctionLibraryTest",Content=T("GraphFunctionTest"),IsEnabled=false};
        GraphDocument? snapshot=null;
        Guid? fileRoot=null;
        GraphFunctionPackage? selected=null;
        bool loading=false;
        void Preview()
        {
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            flow.Children.Clear();flow.IsVisible=false;
            if(snapshot is null||functions.SelectedItem is not Choice function)return;
            try
            {
                selected=GraphFunctionPackage.Capture(snapshot,function.Id);
                info.Text=EditorLocalization.Format("GraphFunctionLibraryInfo",selected.Functions.Length,selected.Nodes.Length,
                    selected.Root.Inputs.Length,selected.Root.Outputs.Length);
                if(!string.IsNullOrWhiteSpace(selected.Root.Description))info.Text+="\n"+selected.Root.Description;
                string Parameters(GraphFunctionParameter[] parameters)=>parameters.Length==0?"—":
                    string.Join(", ",parameters.Select(p=>p.Name+" = "+p.DefaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                info.Text+="\n"+T("GraphFunctionLibraryInputs")+": "+Parameters(selected.Root.Inputs)+
                    "\n"+T("GraphFunctionLibraryResults")+": "+Parameters(selected.Root.Outputs);
                BuildFunctionFlowPreview(flow,snapshot,selected);flow.IsVisible=true;
                import.IsEnabled=true;test.IsEnabled=true;saveFile.IsEnabled=!loading&&dialog.StorageProvider.CanSave;
                importCall.IsEnabled=_draft.Document.Functions.Length+selected.Functions.Length<=GraphFunction.MaxFunctions&&
                    _draft.Document.Nodes.Length+selected.Nodes.Length+1<=GraphCompiler.MaxNodes&&
                    _draft.Document.Connections.Length+selected.Connections.Length<=GraphCompiler.MaxNodes*2;
            }
            catch(GraphDiagnosticException error){info.Text=T("GraphFunctionPortableScope")+" · "+error.Code;}
            catch(Exception error){info.Text=error.Message;}
        }
        void Filter(Guid? previous=null)
        {
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            flow.Children.Clear();flow.IsVisible=false;
            if(snapshot is null)return;
            var declarations=SceneGraphDraft.SupportedFunctions(snapshot.Functions)
                ?snapshot.Functions.Select(raw=>GraphFunction.TryRead(raw,out var f)?f!:throw new InvalidDataException()).ToArray():[];
            var terms=(search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var items=declarations.Where(f=>(fileRoot is null||f.Id==fileRoot)&&terms.All(term=>FunctionMatchesTerm(f,term))).Select(f=>new Choice(f.Id,f.Name)).ToArray();
            functions.ItemsSource=items;
            functions.SelectedItem=items.FirstOrDefault(c=>c.Id==previous)??items.FirstOrDefault();
            if(items.Length==0)info.Text=T(declarations.Length==0?"GraphFunctionLibraryEmpty":"GraphFunctionLibraryNoMatches");
            else Preview();
        }
        void Show(GraphDocument? document,Guid? root=null)
        {
            flow.Children.Clear();flow.IsVisible=false;
            snapshot=document;fileRoot=root;selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            if(document is null){functions.ItemsSource=Array.Empty<Choice>();info.Text=T("GraphFunctionLibraryEmpty");return;}
            Filter();
        }
        functions.SelectionChanged+=(_,_)=>Preview();
        search.PropertyChanged+=(_,change)=>
        {if(change.Property==TextBox.TextProperty&&!loading)Filter((functions.SelectedItem as Choice)?.Id);};
        sourcePicker.SelectionChanged+=(_,_)=>
        {
            snapshot=null;fileRoot=null;fileStatus.Text="";selected=null;functions.ItemsSource=Array.Empty<Choice>();import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            info.Text="";flow.Children.Clear();flow.IsVisible=false;load.IsEnabled=!loading;
            // In-memory sources need no separate loading step. Saved scenes still require explicit reading.
            if(!loading&&sourcePicker.SelectedItem is Choice choice)
            {
                try
                {
                    if(choice.Id==Guid.Empty)Show(GraphFunctionRecipeCatalog.Create());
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
            loading=true;load.IsEnabled=false;sourcePicker.IsEnabled=false;openFile.IsEnabled=false;fileStatus.Text="";functions.ItemsSource=Array.Empty<Choice>();
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;info.Text=T("GraphFunctionLibraryLoading");
            flow.Children.Clear();flow.IsVisible=false;
            try
            {
                GraphDocument? document=source.Id==_scene.SceneId?_draft.Document:source.Id==Guid.Empty?GraphFunctionRecipeCatalog.Create():source.Id==gameplayId?GraphFunctionRecipeCatalog.CreateGameplay():source.Id==statesId?GraphFunctionRecipeCatalog.CreateStates():source.Id==motionId?GraphFunctionRecipeCatalog.CreateMotion():source.Id==progressionId?GraphFunctionRecipeCatalog.CreateProgression():source.Id==interfaceId?GraphFunctionRecipeCatalog.CreateInterface():source.Id==characterId?GraphFunctionRecipeCatalog.CreateCharacter():source.Id==commerceId?GraphFunctionRecipeCatalog.CreateCommerce():source.Id==decisionsId?GraphFunctionRecipeCatalog.CreateDecisions():source.Id==spatialId?GraphFunctionRecipeCatalog.CreateSpatial():
                    (await ProjectService.ReadSceneGraphSourceAsync(_project,_targets.Single(s=>s.SceneId==source.Id)))?.Document;
                if(dialog.IsVisible)Show(document);
            }
            catch(Exception error){if(dialog.IsVisible)info.Text=error.Message;}
            finally{loading=false;load.IsEnabled=true;sourcePicker.IsEnabled=true;openFile.IsEnabled=dialog.StorageProvider.CanOpen;if(dialog.IsVisible)Preview();}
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
            finally{loading=false;load.IsEnabled=true;sourcePicker.IsEnabled=true;openFile.IsEnabled=dialog.StorageProvider.CanOpen;if(dialog.IsVisible)Preview();}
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
            finally{loading=false;load.IsEnabled=true;sourcePicker.IsEnabled=true;openFile.IsEnabled=dialog.StorageProvider.CanOpen;if(dialog.IsVisible)Preview();}
        };
        import.Click+=(_,_)=>{if(!loading&&selected is not null)dialog.Close(new FunctionLibrarySelection(selected,false));};
        importCall.Click+=(_,_)=>{if(!loading&&selected is not null&&importCall.IsEnabled)dialog.Close(new FunctionLibrarySelection(selected,true));};
        test.Click+=async(_,_)=>{if(!loading&&selected is { } package)await ShowFunctionTestAsync(dialog,()=>package);};
        body.Children.Add(Label(T("GraphFunctionLibraryHelp")));body.Children.Add(Label(T("GraphFunctionLibrarySource")));
        var sourcesActions=new WrapPanel{Margin=new Thickness(0,2)};
        sourcesActions.Children.Add(load);sourcesActions.Children.Add(openFile);
        var actions=new WrapPanel{Margin=new Thickness(0,2)};
        actions.Children.Add(test);actions.Children.Add(saveFile);actions.Children.Add(import);actions.Children.Add(importCall);
        body.Children.Add(sourcePicker);body.Children.Add(sourcesActions);body.Children.Add(fileStatus);body.Children.Add(Label(T("GraphFunctionLibraryChoose")));
        body.Children.Add(search);body.Children.Add(functions);body.Children.Add(info);body.Children.Add(flow);
        actions.Margin=new Thickness(14,2,14,10);actions.HorizontalAlignment=HorizontalAlignment.Right;
        Grid.SetRow(actions,1);layout.Children.Add(actions);
        if(sourcePicker.SelectedIndex==1)Show(GraphFunctionRecipeCatalog.Create());else Show(_draft.Document);
        return await dialog.ShowDialog<FunctionLibrarySelection?>(this);
    }
}
