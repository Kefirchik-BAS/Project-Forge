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
        InsertCatalogPackage(selected.Package,selected.AddCall);
    }

    /// <summary>Use the same placement and undo transaction for project events and file imports.</summary>
    private void InsertCatalogPackage(GraphFunctionPackage package,bool addCall)
    {
        TryEdit(()=>
        {
            double left=package.Nodes.Min(n=>n.Position.X),top=package.Nodes.Min(n=>n.Position.Y);
            double width=package.Nodes.Max(n=>n.Position.X+NodeWidth(n.NodeTypeId))-left;
            double height=package.Nodes.Max(n=>n.Position.Y+Math.Max(260,NodeHeight(n.NodeTypeId)))-top;
            double callHeight=addCall?Math.Max(260,NodeHeight(GraphNodeTypes.CallFunction))+40:0;
            var position=FindFreePosition(_scroll.Offset.X/_zoom-_originX+30,_scroll.Offset.Y/_zoom-_originY+30,
                addCall?Math.Max(width,NodeWidth(GraphNodeTypes.CallFunction)):width,height+callHeight);
            GraphPosition? callPosition=addCall?new GraphPosition {X=position.X,Y=position.Y+height+40}:null;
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
        var dialog=new Window {Name="GraphFunctionLibraryDialog",Title=T("GraphFunctionLibrary"),Width=980,Height=710,
            MinWidth=570,MinHeight=485,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=10,Margin=new Thickness(14)};
        dialog.Content=layout;
        Guid allReadyId=Guid.NewGuid();
        var builtIn=BuiltInFunctionSources().Select(group=>(Id:group.LabelKey=="GraphFunctionLibraryBuiltIn"?Guid.Empty:Guid.NewGuid(),
            group.Group,group.LabelKey)).ToArray();
        var builtInById=builtIn.ToDictionary(group=>group.Id,group=>group.Group);
        var sources=new[]{new Choice(_scene.SceneId,T("GraphFunctionLibraryCurrent")),new Choice(Guid.Empty,T("GraphFunctionLibraryBuiltIn"))}
            .Concat(_targets.Select(s=>new Choice(s.SceneId,s.Name)))
            .Concat(builtIn.Where(group=>group.Id!=Guid.Empty).Select(group=>new Choice(group.Id,T(group.LabelKey))))
            .Append(new Choice(allReadyId,T("GraphFunctionLibraryAllReady"))).ToArray();
        var sourcePicker=new ComboBox{Name="GraphFunctionLibrarySource",ItemsSource=sources,SelectedIndex=_draft.Document.Functions.Length==0?sources.Length-1:0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var load=new Button{Name="GraphFunctionLibraryLoad",Content=T("GraphFunctionLibraryLoad")};
        var openFile=new Button{Name="GraphFunctionFileOpen",Content=T("GraphFunctionFileOpen"),IsEnabled=dialog.StorageProvider.CanOpen};
        var saveFile=new Button{Name="GraphFunctionFileSave",Content=T("GraphFunctionFileSave"),IsEnabled=false};
        var fileStatus=Label("");fileStatus.Name="GraphFunctionFileStatus";
        var fileType=new FilePickerFileType(T("GraphFunctionFileType")){Patterns=["*"+GraphFunctionPackageFile.Extension]};
        var search=new TextBox{Name="GraphFunctionLibrarySearch",MaxLength=128,PlaceholderText=T("GraphFunctionLibrarySearch")};
        ConfigureStudioRecipeSearch(dialog,search);
        var inputCount=new ComboBox{Name="GraphFunctionLibraryInputFilter",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{T("GraphFunctionInputsAny"),T("GraphFunctionInputsNone"),T("GraphFunctionInputsOne"),T("GraphFunctionInputsMany")},SelectedIndex=0};
        var resultFilter=new ComboBox{Name="GraphFunctionLibraryResultFilter",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{T("GraphFunctionResultsAny"),T("GraphFunctionResultsNone"),T("GraphFunctionResultsOne"),T("GraphFunctionResultsMany")},SelectedIndex=0};
        ToolTip.SetTip(inputCount,T("GraphFunctionLibrarySignatureHelp"));ToolTip.SetTip(resultFilter,T("GraphFunctionLibrarySignatureHelp"));
        var fitsOnly=new CheckBox{Name="GraphFunctionLibraryFitsOnly",Content=Label(T("GraphFunctionLibraryFitsOnly"))};
        ToolTip.SetTip(fitsOnly,T("GraphFunctionLibraryFitsHelp"));
        var independentOnly=new CheckBox{Name="GraphFunctionLibraryIndependentOnly",Content=Label(T("GraphFunctionLibraryIndependentOnly"))};
        ToolTip.SetTip(independentOnly,T("GraphFunctionLibraryIndependentHelp"));
        var functions=new ListBox{Name="GraphFunctionLibraryPicker",HorizontalAlignment=HorizontalAlignment.Stretch};
        functions.ItemTemplate=new FuncDataTemplate<Choice>((row,_)=>
        {
            if(row is null)return null;
            var parts=row.Label.Split('\n',2);
            var card=new StackPanel{Name="StudioFunctionRow",Tag=row.Id,Margin=new Thickness(3),Spacing=2};
            ToolTip.SetTip(card,parts[0]+"\n"+row.Id.ToString("D"));
            card.Children.Add(new TextBlock{Text=parts[0],TextWrapping=TextWrapping.Wrap,FontSize=13,FontWeight=FontWeight.SemiBold});
            if(parts.Length>1)card.Children.Add(new TextBlock{Text=parts[1],TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.75});
            return card;
        });
        var favoritesOnly=new CheckBox{Name="GraphFunctionLibraryFavoritesOnly",Content=Label(T("GraphReadyFavoritesOnly")),IsVisible=false};
        var favorite=new Button{Name="GraphFunctionLibraryFavorite",Content=T("StudioQuickFavoriteAdd"),IsVisible=false,IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Left};
        var favoriteStatus=Label("");favoriteStatus.Name="GraphReadyFavoriteStatus";favoriteStatus.FontSize=11;
        var selectedTitle=new TextBlock{Name="StudioFunctionTitle",Text=T("GraphFunctionLibraryChoose"),FontSize=16,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var info=Label("");info.Name="GraphFunctionLibraryInfo";
        var quota=Label("");quota.Name="GraphFunctionLibraryQuota";var quotaSurface=StudioSurface(quota);quotaSurface.IsVisible=false;
        var resultCount=Label("");resultCount.Name="GraphFunctionLibraryCount";resultCount.Opacity=.8;
        var flow=new StackPanel{Name="GraphFunctionLibraryFlow",Spacing=6,IsVisible=false};
        var flowSurface=StudioSurface(flow);flowSurface.IsVisible=false;
        void ClearDetails(){selectedTitle.Text=T("GraphFunctionLibraryChoose");flowSurface.IsVisible=false;flow.Children.Clear();flow.IsVisible=false;
            info.Text="";quota.Text="";quotaSurface.IsVisible=false;}
        var import=new Button{Name="GraphFunctionLibraryImport",Content=T("GraphFunctionLibraryImport"),IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Right};
        var importCall=new Button{Name="GraphFunctionLibraryImportCall",Content=T("GraphFunctionLibraryImportCall"),IsEnabled=false};
        importCall.Classes.Add("primary");
        var test=new Button{Name="GraphFunctionLibraryTest",Content=T("GraphFunctionTest"),IsEnabled=false};
        GraphDocument? snapshot=null;
        Dictionary<Guid,(GraphDocument Document,GraphFunction Function,string Category,string Key)>? allReady=null;
        IReadOnlyDictionary<Guid,string>? readyKeys=null;
        bool showAllReady=false,filtering=false;
        Guid? fileRoot=null;
        GraphFunctionPackage? selected=null;
        bool loading=false;
        // Only this modal catalog owns captured portable packages. Source switches discard the cache.
        var captured=new Dictionary<Guid,(GraphDocument Document,GraphFunctionPackage Package)>();
        GraphFunctionPackage Capture(GraphDocument document,Guid id)
        {
            if(captured.TryGetValue(id,out var entry)&&ReferenceEquals(entry.Document,document))return entry.Package;
            var package=GraphFunctionPackage.Capture(document,id);captured[id]=(document,package);return package;
        }
        bool Fits(GraphFunctionPackage package,bool call=false)=>_draft.Document.Functions.Length+package.Functions.Length<=GraphFunction.MaxFunctions&&
            _draft.Document.Nodes.Length+package.Nodes.Length+(call?1:0)<=GraphCompiler.MaxGraphNodes&&
            _draft.Document.Connections.Length+package.Connections.Length<=GraphCompiler.MaxGraphConnections;
        bool Signature(int count,int index)=>index switch{1=>count==0,2=>count==1,3=>count>=2,_=>true};
        bool MeetsFilters(GraphDocument document,GraphFunction function)
        {
            if(!Signature(function.Inputs.Length,inputCount.SelectedIndex)||!Signature(function.Outputs.Length,resultFilter.SelectedIndex))return false;
            if(fitsOnly.IsChecked!=true&&independentOnly.IsChecked!=true)return true;
            try
            {
                var package=Capture(document,function.Id);
                return (fitsOnly.IsChecked!=true||Fits(package))&&(independentOnly.IsChecked!=true||package.Functions.Length==1);
            }
            catch(Exception){return false;}
        }
        bool IsReadySource()=>showAllReady||readyKeys is not null;
        string? ReadyKey(Guid id)=>showAllReady?(allReady is not null&&allReady.TryGetValue(id,out var ready)?ready.Key:null):
            readyKeys is not null&&readyKeys.TryGetValue(id,out var key)?key:null;
        void FavoriteState()
        {
            favoritesOnly.IsVisible=favorite.IsVisible=favoriteStatus.IsVisible=IsReadySource();
            var key=functions.SelectedItem is Choice choice?ReadyKey(choice.Id):null;
            favorite.IsEnabled=!loading&&selected is not null&&key is not null;
            bool active=ReadyFunctionFavorite(key);
            favorite.Content=T(active?"StudioQuickFavoriteRemove":"StudioQuickFavoriteAdd");
            ToolTip.SetTip(favorite,T(active?"GraphReadyFavoriteRemoveHelp":"GraphReadyFavoriteAddHelp"));
            favorite.InvalidateMeasure();
        }
        string Caption(GraphFunction function,string? key,string? category=null)=>(ReadyFunctionFavorite(key)?"★ ":"")+function.Name+
            "\n"+EditorLocalization.Format("GraphFunctionLibraryRowSignature",function.Inputs.Length,function.Outputs.Length)+
            (category is null?"":" · "+category);
        void Preview()
        {
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            ClearDetails();FavoriteState();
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
                selected=Capture(chosenSnapshot,function.Id);
                selectedTitle.Text=selected.Root.Name;
                info.Text=EditorLocalization.Format("GraphFunctionLibraryInfo",selected.Functions.Length,selected.Nodes.Length,
                    selected.Root.Inputs.Length,selected.Root.Outputs.Length);
                if(!string.IsNullOrWhiteSpace(selected.Root.Description))info.Text+="\n"+selected.Root.Description;
                // One value per line: the same exact parameter summary remains available to keyboard and screen-reader users.
                string Summary(GraphFunctionParameter[] entries)=>entries.Length==0?"—":
                    string.Join("\n",entries.Select(p=>"  "+p.Name+" = "+p.DefaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                info.Text+="\n\n"+T("GraphFunctionLibraryInputs")+"\n"+Summary(selected.Root.Inputs)+
                    "\n\n"+T("GraphFunctionLibraryResults")+"\n"+Summary(selected.Root.Outputs);
                BuildFunctionFlowPreview(flow,chosenSnapshot,selected);flow.IsVisible=flowSurface.IsVisible=true;
                bool fits=Fits(selected),fitsCall=Fits(selected,true);
                quota.Text=EditorLocalization.Format("GraphFunctionLibraryQuota",
                    _draft.Document.Functions.Length,selected.Functions.Length,GraphFunction.MaxFunctions,
                    _draft.Document.Nodes.Length,selected.Nodes.Length,GraphCompiler.MaxGraphNodes,
                    _draft.Document.Connections.Length,selected.Connections.Length,GraphCompiler.MaxGraphConnections)+"\n"+
                    T(fitsCall?"GraphFunctionLibraryQuotaCallFits":fits?"GraphFunctionLibraryQuotaOnlyFunction":"GraphFunctionLibraryQuotaDoesNotFit");
                quota.Foreground=Brush.Parse(fits?"#A4D7B3":"#FFA78F");quotaSurface.IsVisible=true;
                import.IsEnabled=fits;test.IsEnabled=true;saveFile.IsEnabled=!loading&&dialog.StorageProvider.CanSave;
                importCall.IsEnabled=fitsCall;
                FavoriteState();
            }
            catch(GraphDiagnosticException error){selected=null;ClearDetails();info.Text=T("GraphFunctionPortableScope")+" · "+error.Code;}
            catch(Exception error){selected=null;ClearDetails();info.Text=error.Message;}
        }
        (Choice[] Items,int Total) CurrentRows()
        {
            if(!showAllReady&&snapshot is null)return ([],0);
            var terms=(search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            Choice[] items;int total;bool only=IsReadySource()&&favoritesOnly.IsChecked==true;
            if(showAllReady&&allReady is not null)
            {
                total=allReady.Count;
                items=allReady.Values.Where(r=>(!only||ReadyFunctionFavorite(r.Key))&&terms.All(term=>FunctionMatchesTerm(r.Function,term)||
                    ContainsPaletteTerm(r.Key,term)||r.Category.Contains(term,StringComparison.OrdinalIgnoreCase))&&MeetsFilters(r.Document,r.Function))
                    .Select(r=>new Choice(r.Function.Id,Caption(r.Function,r.Key,r.Category.Split(" · ",StringSplitOptions.None)[^1]))).ToArray();
            }
            else
            {
                var declarations=snapshot is not null&&SceneGraphDraft.SupportedFunctions(snapshot.Functions)
                    ?snapshot.Functions.Select(raw=>GraphFunction.TryRead(raw,out var f)?f!:throw new InvalidDataException()).Where(f=>fileRoot is null||f.Id==fileRoot).ToArray():[];
                total=declarations.Length;
                items=declarations.Where(f=>(!only||ReadyFunctionFavorite(ReadyKey(f.Id)))&&terms.All(term=>FunctionMatchesTerm(f,term)||
                    ContainsPaletteTerm(ReadyKey(f.Id)??"",term))&&snapshot is not null&&MeetsFilters(snapshot,f)).Select(f=>new Choice(f.Id,Caption(f,ReadyKey(f.Id)))).ToArray();
            }
            return(items,total);
        }
        // Re-evaluate raw controls even if a deferred notification has not refreshed the displayed rows.
        GraphFunctionPackage? CurrentSelection()
        {
            if(loading||selected is null||functions.SelectedItem is not Choice row||row.Id!=selected.RootId||
                !CurrentRows().Items.Any(choice=>choice.Id==row.Id))return null;
            return selected;
        }
        void Filter(Guid? previous=null)
        {
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            ClearDetails();FavoriteState();
            var (items,total)=CurrentRows();
            resultCount.Text=EditorLocalization.Format("StudioFunctionCatalogCount",items.Length,total);
            filtering=true;
            try
            {
                functions.ItemsSource=items;
                functions.SelectedItem=items.FirstOrDefault(c=>c.Id==previous)??items.FirstOrDefault();
            }
            finally{filtering=false;}
            if(items.Length==0){info.Text=T(total==0?"GraphFunctionLibraryEmpty":"GraphFunctionLibraryNoMatches");FavoriteState();}
            else Preview();
        }
        void Show(GraphDocument? document,Guid? root=null,IReadOnlyDictionary<Guid,string>? keys=null)
        {
            ClearDetails();captured.Clear();
            showAllReady=false;snapshot=document;fileRoot=root;readyKeys=keys;selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            if(document is null){functions.ItemsSource=Array.Empty<Choice>();resultCount.Text="";info.Text=T("GraphFunctionLibraryEmpty");FavoriteState();return;}
            Filter();
        }
        void ShowBuiltIn(GraphFunctionRecipeCatalog.Group group)
        {
            var source=GraphFunctionRecipeCatalog.CreateSnapshot(group);Show(source.Document,keys:source.Keys);
        }
        // Keep each function in its own legal-size catalog rather than constructing one oversized graph.
        void ShowAll()
        {
            allReady??=BuiltInFunctionGroups().SelectMany(group=>
                new SceneGraphDraft(group.Document,[]).LocalFunctions().Select(function=>
                    (Document:group.Document,Function:function,Category:T(group.LabelKey),Key:group.Keys[function.Id])))
                    .ToDictionary(row=>row.Function.Id);
            captured.Clear();snapshot=null;fileRoot=null;readyKeys=null;showAllReady=true;Filter((functions.SelectedItem as Choice)?.Id);
        }
        functions.SelectionChanged+=(_,_)=>{if(!filtering)Preview();};
        favoritesOnly.IsCheckedChanged+=(_,_)=>{if(!loading&&IsReadySource())Filter((functions.SelectedItem as Choice)?.Id);};
        inputCount.SelectionChanged+=(_,_)=>{if(!loading)Filter((functions.SelectedItem as Choice)?.Id);};
        resultFilter.SelectionChanged+=(_,_)=>{if(!loading)Filter((functions.SelectedItem as Choice)?.Id);};
        fitsOnly.IsCheckedChanged+=(_,_)=>{if(!loading)Filter((functions.SelectedItem as Choice)?.Id);};
        independentOnly.IsCheckedChanged+=(_,_)=>{if(!loading)Filter((functions.SelectedItem as Choice)?.Id);};
        favorite.Click+=(_,_)=>
        {
            if(CurrentSelection() is not {} package||!favorite.IsEnabled||functions.SelectedItem is not Choice row||
                row.Id!=package.RootId||ReadyKey(row.Id) is not { } key){if(!loading)Filter();return;}
            try{ToggleReadyFunctionFavorite(key);Filter(row.Id);favoriteStatus.Text=T("StudioQuickFavoriteSaved");}
            catch(Exception error){favoriteStatus.Text=error.Message;}
        };
        search.PropertyChanged+=(_,change)=>
        {if(change.Property==TextBox.TextProperty&&!loading)Filter((functions.SelectedItem as Choice)?.Id);};
        sourcePicker.SelectionChanged+=(_,_)=>
        {
            captured.Clear();snapshot=null;showAllReady=false;fileRoot=null;readyKeys=null;favoriteStatus.Text="";fileStatus.Text="";resultCount.Text="";selected=null;functions.ItemsSource=Array.Empty<Choice>();import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;
            info.Text="";ClearDetails();FavoriteState();load.IsEnabled=!loading;
            // In-memory sources need no separate loading step. Saved scenes still require explicit reading.
            if(!loading&&sourcePicker.SelectedItem is Choice choice)
            {
                try
                {
                    if(choice.Id==allReadyId)ShowAll();
                    else if(builtInById.TryGetValue(choice.Id,out var group))ShowBuiltIn(group);
                    else if(choice.Id==_scene.SceneId)Show(_draft.Document);
                }
                catch(Exception error){info.Text=error.Message;}
            }
        };
        load.Click+=async(_,_)=>
        {
            if(loading||sourcePicker.SelectedItem is not Choice source)return;
            loading=true;load.IsEnabled=false;sourcePicker.IsEnabled=false;openFile.IsEnabled=false;fileStatus.Text="";resultCount.Text="";snapshot=null;showAllReady=false;fileRoot=null;readyKeys=null;functions.ItemsSource=Array.Empty<Choice>();
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;saveFile.IsEnabled=false;info.Text=T("GraphFunctionLibraryLoading");
            ClearDetails();FavoriteState();
            try
            {
                if(source.Id==allReadyId){ShowAll();return;}
                if(builtInById.TryGetValue(source.Id,out var group)){ShowBuiltIn(group);return;}
                GraphDocument? document=source.Id==_scene.SceneId?_draft.Document:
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
            if(CurrentSelection() is not { } package||!dialog.StorageProvider.CanSave){if(!loading)Filter();return;}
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
        import.Click+=(_,_)=>{if(CurrentSelection() is { } package&&Fits(package))dialog.Close(new FunctionLibrarySelection(package,false));else if(!loading)Filter();};
        importCall.Click+=(_,_)=>{if(CurrentSelection() is { } package&&Fits(package,true))dialog.Close(new FunctionLibrarySelection(package,true));else if(!loading)Filter();};
        test.Click+=async(_,_)=>{if(CurrentSelection() is { } package)await ShowFunctionTestAsync(dialog,()=>package);else if(!loading)Filter();};
        layout.Children.Add(StudioSurface(Label(T("GraphFunctionLibraryHelp"))));
        var sourcesActions=new WrapPanel{Margin=new Thickness(0,2)};
        sourcesActions.Children.Add(load);sourcesActions.Children.Add(openFile);
        var shapeFilters=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=5,Children={inputCount}};
        Grid.SetColumn(resultFilter,1);shapeFilters.Children.Add(resultFilter);
        var leftHeader=new StackPanel{Spacing=5,Children={Label(T("GraphFunctionLibrarySource")),sourcePicker,sourcesActions,
            fileStatus,search,shapeFilters,fitsOnly,independentOnly,favoritesOnly,resultCount}};
        var left=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),RowSpacing=8};
        left.Children.Add(leftHeader);Grid.SetRow(functions,1);left.Children.Add(functions);
        var catalog=StudioDialog.Section(T("GraphFunctionLibraryChoose"),left);catalog.Name="StudioFunctionCatalog";
        var right=new Grid{Name="StudioFunctionDetails",RowDefinitions=new("Auto,*"),RowSpacing=6};
        right.Children.Add(StudioSurface(new StackPanel{Spacing=4,Children={selectedTitle,favorite,favoriteStatus}}));
        var detailScroll=new ScrollViewer{HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content=new StackPanel{Spacing=9,Children={quotaSurface,StudioSurface(info),flowSurface}}};
        Grid.SetRow(detailScroll,1);right.Children.Add(detailScroll);
        var workspace=new Grid{ColumnDefinitions=new("264,6,*"),ColumnSpacing=5};
        workspace.ColumnDefinitions[0].MinWidth=185;workspace.ColumnDefinitions[2].MinWidth=250;
        StudioDialog.Divider(workspace,1,0,"StudioFunctionDivider");
        workspace.Children.Add(catalog);Grid.SetColumn(right,2);workspace.Children.Add(right);Grid.SetRow(workspace,1);layout.Children.Add(workspace);
        var actions=new WrapPanel{Margin=new Thickness(0,2),HorizontalAlignment=HorizontalAlignment.Right};
        actions.Children.Add(test);actions.Children.Add(saveFile);actions.Children.Add(import);actions.Children.Add(importCall);
        actions.Children.Add(MakeButton("Cancel",()=>dialog.Close(null)));
        Grid.SetRow(actions,2);layout.Children.Add(actions);
        if(sourcePicker.SelectedItem is Choice initial&&initial.Id==allReadyId)ShowAll();else Show(_draft.Document);
        return await dialog.ShowDialog<FunctionLibrarySelection?>(this);
    }
}
