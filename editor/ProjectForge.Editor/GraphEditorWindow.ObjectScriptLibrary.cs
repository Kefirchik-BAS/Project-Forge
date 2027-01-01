using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private ReadyObjectScriptFavorites? _readyScriptFavorites;
#if FORGE_EDITOR_TEST
    // An isolated profile for the existing window smoke; never read or write a real user's preferences.
    internal MechanicProfile? ReadyScriptProfileForSmoke {get;set;}
#endif

    /// <summary>Draw the exact authored event traversal, preserving true/false branches without executing the package.</summary>
    private static void BuildObjectScriptFlowPreview(StackPanel host,GraphDocument package)
    {
        const int maxRows=96;
        int shown=0;
        var nodes=package.Nodes.ToDictionary(n=>n.Id);
        var names=package.Variables.ToDictionary(v=>v.Id,v=>v.Name);
        foreach(var parameter in SceneGraphDraft.ParameterOwners(package))
            if(names.ContainsKey(parameter.Key))names[parameter.Key]=parameter.Value.Label;
        var animationCaptions=GraphObjectScriptAnimationBindings.Read(package).ToDictionary(s=>s.Key,s=>s.Caption);
        host.Children.Add(Label(T("ObjScriptPreviewFlow"),true));
        foreach(var ev in package.Events)
        {
            if(shown>=maxRows)break;
            if(!nodes.TryGetValue(ev.EntryNodeId,out var entry))continue;
            var caption=ScriptEventCaption(package,entry,animationCaptions);
            if(SceneGraphDraft.IsKeyEvent(entry.NodeTypeId))caption+=" · "+SceneGraphDraft.ReadValue(entry,"key");
            var rows=new StackPanel{Spacing=5};
            rows.Children.Add(new TextBlock{Text=caption,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#EEC27B")});
            foreach(var step in GraphRuleProjection.Read(package,entry.Id).Skip(1))
            {
                if(shown>=maxRows)break;
                shown++;
                string prefix=step.Port switch{"true"=>T("RuleThen")+" → ","false"=>T("RuleElse")+" → ",_=>"→ "};
                string text=step.Kind switch
                {
                    GraphRuleProjection.StepKind.Reference=>T("RuleReference"),
                    GraphRuleProjection.StepKind.Missing=>T("RuleMissing"),
                    _=>nodes.TryGetValue(step.Node,out var node)?NodeLabel(node.NodeTypeId):T("RuleMissing")
                };
                if((step.Kind is GraphRuleProjection.StepKind.Action or GraphRuleProjection.StepKind.Condition)&&nodes.TryGetValue(step.Node,out var detail))
                {
                    // Show only typed variable references, not arbitrary strings that happen to look like UUIDs.
                    var parameters=new[]{"variable_id","operand_variable_id","secondary_operand_variable_id","tertiary_operand_variable_id"}
                        .Select(field=>SceneGraphDraft.ReadId(detail,field)).OfType<Guid>().Distinct()
                        .Select(id=>names.GetValueOrDefault(id)).OfType<string>().ToArray();
                    if(parameters.Length>0)text+=" · "+string.Join(" / ",parameters);
                    if(!detail.Properties.ContainsKey("operand_variable_id")&&detail.Properties.TryGetValue("value",out var value)&&
                        value.ValueKind==System.Text.Json.JsonValueKind.Number)text+=" · "+value.GetRawText();
                    if(detail.Properties.TryGetValue("visible",out var visible)&&visible.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False)
                        text+=" · "+T(visible.GetBoolean()?"ObjScriptPreviewShow":"ObjScriptPreviewHide");
                    if(detail.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(detail,"function_id") is Guid functionId)
                        foreach(var raw in package.Functions)
                            if(GraphFunction.TryRead(raw,out var f)&&f!.Id==functionId){text+=" · "+f.Name;break;}
                }
                rows.Children.Add(new TextBlock{Text=prefix+text,Margin=new Thickness(Math.Min(4,step.Depth)*12,0,0,0),
                    FontSize=12,TextWrapping=TextWrapping.Wrap});
            }
            host.Children.Add(new Border{Padding=new Thickness(9),BorderThickness=new Thickness(1),
                BorderBrush=Brush.Parse("#48454D"),CornerRadius=new CornerRadius(5),Child=rows});
        }
        if(shown>=maxRows)host.Children.Add(Label(T("ObjScriptPreviewOverflow")));
    }

    /// <summary>Read exact configuration defaults and symbolic slots without applying or resolving any of them.</summary>
    private static void BuildObjectScriptSettingsPreview(StackPanel host,GraphDocument package)
    {
        host.Children.Add(Label(T("ObjScriptPreviewRequirements"),true));
        var required=GraphObjectScriptPackageFile.RequiredComponents(package);
        host.Children.Add(Label(required==GraphObjectScriptPackageFile.Components.None?T("ObjScriptPreviewNoComponents"):
            GraphObjectScriptPackageFile.ComponentNames(required)));
        if(package.Events.Any(e=>SceneGraphDraft.IsTrigger(e.EventTypeId)))host.Children.Add(Label(T("ObjScriptPreviewPlayerZone")));
        foreach(var slot in GraphObjectScriptPairBindings.Read(package))
            host.Children.Add(Label(T("RulePairOther")+": "+slot.Caption+" · "+string.Join(" / ",slot.Uses.Select(u=>NodeLabel(u.Type)))));
        foreach(var slot in GraphObjectScriptAnimationBindings.Read(package))
            host.Children.Add(Label(T(slot.Key.Field=="clip_id"?"GraphAnimationClip":"GraphAnimationMarker")+": "+slot.Caption));
        var templates=GraphObjectScriptPackageFile.PortableParameters(package);
        if(package.Variables.Length==0)return;
        host.Children.Add(Label(T("ObjScriptPreviewSettings"),true));
        host.Children.Add(Label(T("ObjScriptPreviewSettingsHelp")));
        foreach(var variable in package.Variables)
        {
            templates.TryGetValue(variable.Id,out var template);
            bool color=SceneGraphDraft.IsColorParameter(package,variable.Id,template);
            string initial=variable.DefaultValue?.ToString()??"0";
            string caption=template?.Label??variable.Name;
            if(template?.Toggle==true)initial=T(initial=="1"?"ObjScriptToggleOn":"ObjScriptPreviewToggleOff");
            else if(color&&int.TryParse(initial,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int rgb)&&rgb is >=0 and <=0xFFFFFF)
                initial="#"+rgb.ToString("X6");
            string range=!color&&template is {Toggle:false,Minimum:int min}?" · "+min+"–"+template.Maximum:"";
            var row=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto"),ColumnSpacing=6};
            row.Children.Add(Label(caption+range));
            var value=new StackPanel{Orientation=Orientation.Horizontal,Spacing=5,VerticalAlignment=VerticalAlignment.Center};
            if(color&&initial.StartsWith('#'))
                value.Children.Add(new Border{Width=17,Height=17,CornerRadius=new CornerRadius(3),BorderThickness=new Thickness(1),
                    BorderBrush=Brush.Parse("#77727F"),Background=Brush.Parse(initial)});
            value.Children.Add(new TextBlock{Text=initial,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap});
            Grid.SetColumn(value,1);row.Children.Add(value);
            host.Children.Add(new Border{Padding=new Thickness(7),BorderThickness=new Thickness(0,0,0,1),
                BorderBrush=Brush.Parse("#48454D"),Child=row});
        }
    }

    /// <summary>Browse reusable local packages without mutating the scene; attachment retains its existing review.</summary>
    private async Task<ProjectObjectScriptLibrary.Entry?> PickObjectScriptLibraryAsync(Window owner,ForgeSceneEntity? entity,bool readyOnly=false,
        Action<ProjectScriptUsageNavigation>? navigate=null)
    {
        readyOnly=readyOnly&&entity is not null;
        var favorites=_readyScriptFavorites??=ReadyObjectScriptFavorites.LoadDefault();
        // Capture the current project profile once for this review. A genre never changes the graph or adds components.
        var profile=MechanicProfile.Load(MechanicProfile.Location(_project.ProjectFilePath));
#if FORGE_EDITOR_TEST
        profile=ReadyScriptProfileForSmoke??profile;
#endif
        var suggested=profile.ResolveReadyScripts();
        var targetLibrary=entity is null?null:SceneAnimationLibrary.Read(entity);
        var targetCaptions=ScriptAnimationCaptions(targetLibrary);
        Guid[] AnimationChoices(GraphObjectScriptAnimationBindings.Slot slot)=>entity is null?[]:
            AvailableAnimationBindingChoices(entity,slot,targetLibrary,targetCaptions);
        bool ForGenre(ProjectObjectScriptLibrary.Entry entry)=>entry.IsBuiltIn&&suggested.Contains(entry.File);
        var dialog=new Window {Name="ObjectScriptLibraryWindow",Title=T(readyOnly?"ObjScriptLibraryBuiltIn":"ObjScriptLibrary"),
            Width=900,Height=680,MinWidth=570,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid {Margin=new Thickness(14),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        var heading=new StackPanel{Spacing=5};
        heading.Children.Add(Label(T(readyOnly?"ObjScriptReadyDirectHelp":entity is null?"ObjScriptLibraryUpdateHelp":"ObjScriptLibraryHelp"),true));
        var sourceLabel=Label(readyOnly?T("ObjScriptBuiltInCopy"):ProjectObjectScriptLibrary.RelativeFolder);
        heading.Children.Add(sourceLabel);
        layout.Children.Add(StudioSurface(heading));
        var columns=new Grid{ColumnDefinitions=new ColumnDefinitions("264,6,*"),ColumnSpacing=5};
        columns.ColumnDefinitions[0].MinWidth=185;columns.ColumnDefinitions[2].MinWidth=250;
        StudioDialog.Divider(columns,1,0,"StudioScriptLibraryDivider");
        Grid.SetRow(columns,1);layout.Children.Add(columns);
        var left=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,*,Auto"),RowSpacing=5};
        var catalog=StudioDialog.Section(entity is null?T("ObjScriptLibrary"):EditorLocalization.Format("StudioMechanicForObject",entity.Name),left);
        catalog.Name="StudioScriptCatalog";
        if(entity is not null)ToolTip.SetTip(catalog,entity.Name+" ["+entity.Id.ToString("D")+"]");
        columns.Children.Add(catalog);
        var search=new TextBox{Name="ObjectScriptLibrarySearch",PlaceholderText=T("ObjScriptLibrarySearch")};
        ConfigureStudioRecipeSearch(dialog,search);
        left.Children.Add(search);
        var sourceFilter=new ComboBox{Name="ObjectScriptLibrarySource",HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=entity is not null&&!readyOnly,
            ItemsSource=new[]{T("ObjScriptLibraryLocal"),T("ObjScriptLibraryBuiltIn")},SelectedIndex=readyOnly?1:0};
        Grid.SetRow(sourceFilter,1);left.Children.Add(sourceFilter);
        var categories=Enum.GetValues<GraphRuleRecipeCatalog.EventCategory>();
        var eventFilter=new ComboBox{Name="ObjectScriptLibraryEvent",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=categories.Select(GraphRuleRecipeCatalog.EventCategoryLabel).ToArray(),SelectedIndex=0};
        Grid.SetRow(eventFilter,2);left.Children.Add(eventFilter);
        var purposes=Enum.GetValues<ReadyObjectScriptGuide.Purpose>();
        var purposeFilter=new ComboBox{Name="ObjectScriptLibraryPurpose",HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=false,
            ItemsSource=purposes.Select(ReadyObjectScriptGuide.Label).ToArray(),SelectedIndex=0};
        Grid.SetRow(purposeFilter,3);left.Children.Add(purposeFilter);
        var requirementsFilters=Enum.GetValues<ObjectScriptRequirementsFilter>();
        var requirementFilter=new ComboBox{Name="ObjectScriptLibraryRequirement",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=requirementsFilters.Select(ObjectScriptRequirements.Label).ToArray(),SelectedIndex=0};
        ToolTip.SetTip(requirementFilter,T("ObjScriptRequirementFilterHelp"));
        Grid.SetRow(requirementFilter,4);left.Children.Add(requirementFilter);
        var compatible=new CheckBox{Name="ObjectScriptLibraryCompatible",Content=Label(T("ObjScriptLibraryCompatible")),IsVisible=entity is not null};
        var favoriteOnly=new CheckBox{Name="ObjectScriptLibraryFavoritesOnly",Content=Label(T("ObjScriptFavoritesOnly")),IsVisible=false};
        ToolTip.SetTip(favoriteOnly,T("ObjScriptFavoritesHelp"));
        var genreOnly=new CheckBox{Name="ObjectScriptLibraryGenresOnly",Content=Label(T("ObjScriptGenresOnly")),
            IsVisible=false,IsChecked=readyOnly&&suggested.Count>0};
        ToolTip.SetTip(genreOnly,T("ObjScriptGenresHelp"));
        var switches=new WrapPanel{Children={compatible,favoriteOnly,genreOnly}};
        Grid.SetRow(switches,5);left.Children.Add(switches);
        var list=new ListBox{Name="ObjectScriptLibraryList"};
        Grid.SetRow(list,6);left.Children.Add(list);
        var status=Label("");Grid.SetRow(status,7);left.Children.Add(status);
        var panel=new StackPanel{Spacing=7};
        var selectedTitle=new TextBlock{Name="StudioScriptSelectedTitle",FontWeight=FontWeight.SemiBold,FontSize=16,TextWrapping=TextWrapping.Wrap};
        var favorite=MakeButton("ObjScriptFavoriteAdd",()=>{});favorite.Name="ObjectScriptLibraryFavorite";
        favorite.IsVisible=false;favorite.HorizontalAlignment=HorizontalAlignment.Left;
        ToolTip.SetTip(favorite,T("ObjScriptFavoritesHelp"));
        var preview=Label("");preview.Name="ObjectScriptLibraryPreview";
        panel.Children.Add(StudioSurface(new StackPanel{Spacing=5,Children={selectedTitle,preview,favorite}}));
        var requirementsPreview=new StackPanel{Name="ObjectScriptLibraryRequirements",Spacing=4,IsVisible=false};
        var requirementsExpander=new Expander{Header=T("ObjScriptRequirementsTitle"),Content=requirementsPreview,IsExpanded=false,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch};
        var requirementsSurface=StudioSurface(requirementsExpander);requirementsSurface.IsVisible=false;panel.Children.Add(requirementsSurface);
        var settings=new StackPanel{Name="ObjectScriptLibrarySettings",Spacing=5,IsVisible=false};
        var settingsSurface=StudioSurface(settings);settingsSurface.IsVisible=false;panel.Children.Add(settingsSurface);
        var flow=new StackPanel{Name="ObjectScriptLibraryFlow",Spacing=6,IsVisible=false};
        var flowSurface=StudioSurface(flow);flowSurface.IsVisible=false;panel.Children.Add(flowSurface);
        var technicalText=Label("");
        var technical=new Expander{Name="ObjectScriptLibraryTechnical",Header=T("ObjScriptPreviewTechnical"),Content=technicalText,IsVisible=false};
        panel.Children.Add(technical);
        ProjectObjectScriptLibrary.Entry? previewed=null;
        var scroll=new ScrollViewer{Content=panel,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var detail=new Grid {Name="StudioScriptDetails",RowDefinitions=new("Auto,*"),RowSpacing=7};
        Control target=entity is null?Label(T("ObjScriptLibraryUpdateTarget"),true):ObjectCard(entity,compact:true);
        target.Name="StudioScriptOwnerCard";
        detail.Children.Add(StudioSurface(target));
        Grid.SetRow(scroll,1);detail.Children.Add(scroll);Grid.SetColumn(detail,2);columns.Children.Add(detail);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        Grid.SetRow(actions,2);layout.Children.Add(actions);
        var reload=MakeButton("ObjScriptLibraryRefresh",()=>{});reload.Name="ObjectScriptLibraryRefresh";actions.Children.Add(reload);
        var usage=MakeButton("ObjUsageTitle",()=>{});usage.Name="ObjectScriptLibraryUsage";usage.IsEnabled=false;usage.IsVisible=!readyOnly;actions.Children.Add(usage);
        var attach=MakeButton(entity is null?"ObjScriptLibraryCompare":"ObjScriptLibraryConfigure",()=>{});attach.Name="ObjectScriptLibraryConfirm";attach.IsEnabled=false;attach.Classes.Add("primary");actions.Children.Add(attach);
        actions.Children.Add(MakeButton("Cancel",()=>dialog.Close(null)));
        dialog.Content=layout;
        ProjectObjectScriptLibrary.Listing localListing=new([],false),builtInListing=new([],false);
        ProjectObjectScriptLibrary.Listing CurrentListing()=>sourceFilter.SelectedIndex==1?builtInListing:localListing;
        bool busy=false,firstLoad=true,favoriteSaveFailed=false;
        string? localError=null,builtInError=null;
        // The searchable projection is produced once per explicit catalog load.
        var summaries=new Dictionary<ProjectObjectScriptLibrary.Entry,string>();
        var searchHints=new Dictionary<ProjectObjectScriptLibrary.Entry,string>();
        var unavailable=new Dictionary<ProjectObjectScriptLibrary.Entry,string>();
        var requirements=new Dictionary<ProjectObjectScriptLibrary.Entry,ObjectScriptRequirements>();
        // Each built-in row gives its task and whether the selected object already has the required components.
        list.ItemTemplate=new FuncDataTemplate<ProjectObjectScriptLibrary.Entry>((entry,_)=>{
            if(entry is null)return null;
            var category=entry.IsBuiltIn?ReadyObjectScriptGuide.Categories(entry):"";
            var compatibility=entry.Package is null?T("ReadyScriptInvalid"):unavailable.ContainsKey(entry)?T("ReadyScriptUnavailable"):T("ReadyScriptCompatible");
            var row=new StackPanel{Name="StudioScriptRow",Tag=entry.File,Spacing=3,Margin=new Thickness(3)};
            row.Children.Add(new TextBlock{Name="StudioScriptRowTitle",Text=(favorites.Contains(entry)?"★ ":"")+entry.ToString(),
                FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap,MaxLines=2,TextTrimming=TextTrimming.CharacterEllipsis});
            row.Children.Add(new TextBlock{Text=category,FontSize=11,Opacity=.8,IsVisible=entry.IsBuiltIn,
                TextWrapping=TextWrapping.Wrap,MaxLines=2,TextTrimming=TextTrimming.CharacterEllipsis});
            if(ForGenre(entry))row.Children.Add(new TextBlock{Name="StudioScriptGenreBadge",Text=T("ObjScriptGenreRecommended"),
                FontSize=11,Foreground=Brush.Parse("#FFC678"),TextWrapping=TextWrapping.Wrap});
            var req=requirements.GetValueOrDefault(entry);
            string hint=req is {HasBindings:true}?EditorLocalization.Format("ObjScriptRequirementRowCounts",
                req.PairSlots.Length,req.AnimationSlots.Length,req.Keys.Sum(k=>k.Count)):"";
            row.Children.Add(new TextBlock{Text=compatibility+(hint.Length>0?" · "+hint:""),FontSize=11,Opacity=.85,
                TextWrapping=TextWrapping.Wrap,MaxLines=2,IsVisible=entity is not null,
                Foreground=unavailable.ContainsKey(entry)||entry.Package is null?Brush.Parse("#FFA78F"):Brush.Parse("#A4D7B3")});
            ToolTip.SetTip(row,entry.ToString()+"\n"+category+"\n"+(unavailable.GetValueOrDefault(entry)??compatibility));
            return row;
        });
        bool MatchEvent(GraphDocument? package,GraphRuleRecipeCatalog.EventCategory category)
        {
            if(category==GraphRuleRecipeCatalog.EventCategory.All)return true;
            return package is not null&&package.Nodes.Where(n=>package.Events.Any(e=>e.EntryNodeId==n.Id)).Any(n=>category switch
            {
                GraphRuleRecipeCatalog.EventCategory.Keyboard=>SceneGraphDraft.IsKeyEvent(n.NodeTypeId),
                GraphRuleRecipeCatalog.EventCategory.Area=>SceneGraphDraft.IsTrigger(n.NodeTypeId),
                GraphRuleRecipeCatalog.EventCategory.Timer=>n.NodeTypeId==GraphNodeTypes.Timer&&!GraphObjectScriptPackageFile.IsParameterWatch(n),
                GraphRuleRecipeCatalog.EventCategory.Movement=>SceneGraphDraft.IsMovementEvent(n.NodeTypeId),
                GraphRuleRecipeCatalog.EventCategory.Animation=>n.NodeTypeId is GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker,
                GraphRuleRecipeCatalog.EventCategory.Parameter=>GraphObjectScriptPackageFile.IsParameterWatch(n),
                GraphRuleRecipeCatalog.EventCategory.Contact=>n.NodeTypeId is GraphNodeTypes.ContactEnter or GraphNodeTypes.ContactExit,
                GraphRuleRecipeCatalog.EventCategory.Sensor=>GraphNodeTypes.IsSensorEvent(n.NodeTypeId),
                _=>false
            });
        }
        void Selection()
        {
            var selected=list.SelectedItem as ProjectObjectScriptLibrary.Entry;
            selectedTitle.Text=selected?.ToString()??T("ObjScriptLibrarySelect");
            attach.IsEnabled=!busy&&selected?.Package is not null&&!unavailable.ContainsKey(selected);
            usage.IsVisible=!readyOnly&&sourceFilter.SelectedIndex==0;
            usage.IsEnabled=!busy&&selected is {IsBuiltIn:false,Package:not null};
            favorite.IsVisible=sourceFilter.SelectedIndex==1;
            favorite.IsEnabled=!busy&&selected is {IsBuiltIn:true,Package:not null}&&ReadyObjectScriptGuide.IsKnownId(selected.File);
            favorite.Content=T(selected is not null&&favorites.Contains(selected)?"ObjScriptFavoriteRemove":"ObjScriptFavoriteAdd");
            preview.Text=selected is null?T("ObjScriptLibrarySelect"):
                selected.Package is null?T("ObjScriptLibraryInvalid"):
                T(entity is null?"ObjScriptLibraryUpdateTarget":"ObjScriptLibraryReview")+"\n"+(selected.IsBuiltIn
                    ?ReadyObjectScriptGuide.Categories(selected)+"\n"+ReadyObjectScriptGuide.Description(selected)+"\n"+T("ObjScriptBuiltInCopy"):selected.File)
                    +"\n"+EditorLocalization.Format("ObjScriptCounts",selected.Package.Nodes.Length,selected.Package.Connections.Length,selected.Package.Variables.Length,selected.Package.Functions.Length)
                    +(selected.Package.Variables.Length==0?"":"\n"+EditorLocalization.Format("ObjScriptPreviewVariables",
                        string.Join(", ",selected.Package.Variables.Take(16).Select(v=>v.Name))+
                        (selected.Package.Variables.Length>16?" …":"")))
                    +(ForGenre(selected)?"\n"+T("ObjScriptGenreRecommended"):"")
                    +(entity is null?"":"\n"+(unavailable.GetValueOrDefault(selected)??T("ObjScriptLibraryAvailable")));
            if(!ReferenceEquals(previewed,selected))
            {
                previewed=selected;
                technical.IsExpanded=false;
                technical.IsVisible=flowSurface.IsVisible=settingsSurface.IsVisible=flow.IsVisible=settings.IsVisible=selected?.Package is not null;
                technicalText.Text=selected is null?"":summaries.GetValueOrDefault(selected,"");
                flow.Children.Clear();settings.Children.Clear();requirementsPreview.Children.Clear();
                requirementsSurface.IsVisible=requirementsPreview.IsVisible=selected is not null&&requirements.ContainsKey(selected);
                if(selected is not null&&requirements.TryGetValue(selected,out var required))
                {
                    BuildObjectScriptRequirementsPreview(requirementsPreview,required,entity,targetLibrary,targetCaptions);
                    requirementsExpander.IsExpanded=entity is null||unavailable.ContainsKey(selected);
                }
                if(selected?.Package is {} package){BuildObjectScriptSettingsPreview(settings,package);BuildObjectScriptFlowPreview(flow,package);}
            }
        }
        ProjectObjectScriptLibrary.Entry[] CurrentMatches()
        {
            var words=(search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var category=categories[Math.Max(0,eventFilter.SelectedIndex)];
            var purpose=sourceFilter.SelectedIndex==1?purposes[Math.Max(0,purposeFilter.SelectedIndex)]:ReadyObjectScriptGuide.Purpose.All;
            bool onlyFavorites=sourceFilter.SelectedIndex==1&&favoriteOnly.IsChecked==true;
            bool onlyGenres=sourceFilter.SelectedIndex==1&&suggested.Count>0&&genreOnly.IsChecked==true;
            var requirement=requirementsFilters[Math.Clamp(requirementFilter.SelectedIndex,0,requirementsFilters.Length-1)];
            return CurrentListing().Entries.Where(entry=>(!onlyFavorites||favorites.Contains(entry))&&(!onlyGenres||ForGenre(entry))&&MatchEvent(entry.Package,category)&&ReadyObjectScriptGuide.Matches(entry,purpose)&&
                (requirement==ObjectScriptRequirementsFilter.All||requirements.TryGetValue(entry,out var required)&&required.Matches(requirement))&&
                (compatible.IsChecked!=true||entry.Package is not null&&!unavailable.ContainsKey(entry))&&words.All(word=>
                entry.File.Contains(word,StringComparison.OrdinalIgnoreCase)||
                summaries.GetValueOrDefault(entry,"").Contains(word,StringComparison.OrdinalIgnoreCase)||
                searchHints.GetValueOrDefault(entry,"").Contains(word,StringComparison.OrdinalIgnoreCase)||
                ReadyObjectScriptGuide.Description(entry).Contains(word,StringComparison.OrdinalIgnoreCase)||
                ReadyObjectScriptGuide.Categories(entry).Contains(word,StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(entry=>onlyGenres&&entry.Package is not null&&!unavailable.ContainsKey(entry))
                .ThenByDescending(entry=>favorites.Contains(entry)).ThenByDescending(ForGenre).ToArray();
        }
        void Filter()
        {
            var selected=list.SelectedItem as ProjectObjectScriptLibrary.Entry;
            var listing=CurrentListing();
            sourceLabel.Text=sourceFilter.SelectedIndex==1?T("ObjScriptBuiltInCopy"):ProjectObjectScriptLibrary.RelativeFolder;
            purposeFilter.IsVisible=favoriteOnly.IsVisible=sourceFilter.SelectedIndex==1;
            genreOnly.IsVisible=sourceFilter.SelectedIndex==1&&suggested.Count>0;
            var matches=CurrentMatches();
            list.ItemsSource=matches;
            if(selected is not null&&matches.Contains(selected))list.SelectedItem=selected;
            else if(matches.Length>0)list.SelectedIndex=0;
            status.Text=matches.Length==0?T("ObjScriptLibraryEmpty"):
                EditorLocalization.Format("ObjScriptLibraryCount",matches.Length);
            if(sourceFilter.SelectedIndex==1)
            {
                if(favoriteOnly.IsChecked==true&&favorites.Count==0)status.Text=T("ObjScriptFavoritesEmpty");
                if(suggested.Count>0)status.Text+="\n"+EditorLocalization.Format("ObjScriptGenreCount",matches.Count(ForGenre));
                if(favoriteSaveFailed)status.Text+="\n"+T("ObjScriptFavoritesSession");
            }
            if(listing.Incomplete)status.Text+="\n"+T("ObjScriptLibraryIncomplete");
            if((sourceFilter.SelectedIndex==1?builtInError:localError) is {} sourceError)status.Text+="\n"+sourceError;
            Selection();
        }
        async Task Load()
        {
            if(busy)return;
            busy=true;reload.IsEnabled=false;list.IsEnabled=false;search.IsEnabled=false;sourceFilter.IsEnabled=false;attach.IsEnabled=usage.IsEnabled=false;
            status.Text=T("ObjScriptLibraryLoading");
            try
            {
                // Enumeration and parsing can be substantial even though the catalog is bounded.
                localError=builtInError=null;
                if(!readyOnly)
                {
                    try{localListing=await Task.Run(()=>ProjectObjectScriptLibrary.ReadCatalogAsync(_project));}
                    catch(Exception error){localListing=new([],false);localError=error.Message;}
                }
                if(!dialog.IsVisible)return;
                if(entity is not null)
                {
                    try{builtInListing=new(await Task.Run(BuiltInObjectScriptCatalog.Create),false);}
                    catch(Exception error){builtInListing=new([],false);builtInError=error.Message;}
                }
                if(!dialog.IsVisible)return;
                summaries.Clear();searchHints.Clear();unavailable.Clear();requirements.Clear();
                if(firstLoad&&!readyOnly&&entity is not null&&localListing.Entries.Length==0)sourceFilter.SelectedIndex=1;
                firstLoad=false;
                foreach(var entry in localListing.Entries.Concat(builtInListing.Entries))
                    if(entry.Package is {} package)
                    {
                        summaries.Add(entry,ObjectScriptSummary(package));
                        searchHints.Add(entry,string.Join(" · ",package.Nodes.Select(n=>n.NodeTypeId).Distinct().Select(GraphNodePurposeCatalog.Describe)));
                        var required=ObjectScriptRequirements.Read(package);requirements.Add(entry,required);
                        if(entity is not null&&_draft.ObjectScriptAvailability(package,entity.Id,required,AnimationChoices) is {} reason)unavailable.Add(entry,reason);
                    }
                Filter();
            }
            catch(Exception error)
            {
                if(!dialog.IsVisible)return;
                localListing=new([],false);builtInListing=new([],false);summaries.Clear();searchHints.Clear();unavailable.Clear();requirements.Clear();list.ItemsSource=Array.Empty<ProjectObjectScriptLibrary.Entry>();
                status.Text=error.Message;Selection();
            }
            finally
            {
                busy=false;
                if(dialog.IsVisible){reload.IsEnabled=list.IsEnabled=search.IsEnabled=sourceFilter.IsEnabled=true;Selection();}
            }
        }
        search.TextChanged+=(_,_)=>{if(!busy)Filter();};
        sourceFilter.SelectionChanged+=(_,_)=>{if(!busy)Filter();};
        eventFilter.SelectionChanged+=(_,_)=>{if(!busy)Filter();};
        compatible.IsCheckedChanged+=(_,_)=>{if(!busy)Filter();};
        purposeFilter.SelectionChanged+=(_,_)=>{if(!busy)Filter();};
        requirementFilter.SelectionChanged+=(_,_)=>{if(!busy)Filter();};
        favoriteOnly.IsCheckedChanged+=(_,_)=>{if(!busy)Filter();};
        genreOnly.IsCheckedChanged+=(_,_)=>{if(!busy)Filter();};
        favorite.Click+=(_,_)=>
        {
            if(busy||list.SelectedItem is not ProjectObjectScriptLibrary.Entry entry)return;
            if(!CurrentMatches().Contains(entry)){Filter();return;}
            if(favorites.Toggle(entry)){favoriteSaveFailed=!favorites.TrySave();Filter();}
        };
        list.SelectionChanged+=(_,_)=>Selection();
        reload.Click+=async(_,_)=>await Load();
        usage.Click+=async(_,_)=>{
            if(busy||list.SelectedItem is not ProjectObjectScriptLibrary.Entry {IsBuiltIn:false,Package:not null} entry)return;
            if(!CurrentMatches().Contains(entry)){Filter();return;}
            busy=true;reload.IsEnabled=list.IsEnabled=search.IsEnabled=sourceFilter.IsEnabled=attach.IsEnabled=usage.IsEnabled=false;
            try
            {
                var target=await ShowProjectScriptUsagesAsync(dialog,entry);
                if(target is not null&&navigate is not null&&dialog.IsVisible)
                {navigate(target);dialog.Close(null);}
            }
            catch(Exception error){status.Text=error.Message;}
            finally{busy=false;if(dialog.IsVisible){reload.IsEnabled=list.IsEnabled=search.IsEnabled=sourceFilter.IsEnabled=true;Selection();}}
        };
        attach.Click+=(_,_)=>{
            if(busy||list.SelectedItem is not ProjectObjectScriptLibrary.Entry {Package:not null} entry)return;
            if(!CurrentMatches().Contains(entry)){Filter();return;}
            if(attach.IsEnabled&&!unavailable.ContainsKey(entry))dialog.Close(entry);
        };
        dialog.Opened+=async(_,_)=>await Load();
        return await dialog.ShowDialog<ProjectObjectScriptLibrary.Entry?>(owner);
    }
}
