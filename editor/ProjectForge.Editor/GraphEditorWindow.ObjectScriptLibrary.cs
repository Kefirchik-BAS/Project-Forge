using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Browse reusable local packages without mutating the scene; attachment retains its existing review.</summary>
    private async Task<ProjectObjectScriptLibrary.Entry?> PickObjectScriptLibraryAsync(Window owner,ForgeSceneEntity? entity)
    {
        var dialog=new Window {Name="ObjectScriptLibraryWindow",Title=T("ObjScriptLibrary"),
            Width=850,Height=580,MinWidth=560,MinHeight=360,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid {Margin=new Thickness(14),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        var heading=new StackPanel{Spacing=5};
        heading.Children.Add(Label(T(entity is null?"ObjScriptLibraryUpdateHelp":"ObjScriptLibraryHelp"),true));
        heading.Children.Add(Label(ProjectObjectScriptLibrary.RelativeFolder));
        layout.Children.Add(heading);
        var columns=new Grid{ColumnDefinitions=new ColumnDefinitions("2*,3*"),ColumnSpacing=12};
        Grid.SetRow(columns,1);layout.Children.Add(columns);
        var left=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,Auto,*,Auto"),RowSpacing=6};
        columns.Children.Add(left);
        var search=new TextBox{Name="ObjectScriptLibrarySearch",PlaceholderText=T("ObjScriptLibrarySearch")};
        left.Children.Add(search);
        var categories=Enum.GetValues<GraphRuleRecipeCatalog.EventCategory>();
        var eventFilter=new ComboBox{Name="ObjectScriptLibraryEvent",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=categories.Select(GraphRuleRecipeCatalog.EventCategoryLabel).ToArray(),SelectedIndex=0};
        Grid.SetRow(eventFilter,1);left.Children.Add(eventFilter);
        var compatible=new CheckBox{Name="ObjectScriptLibraryCompatible",Content=Label(T("ObjScriptLibraryCompatible")),IsVisible=entity is not null};
        Grid.SetRow(compatible,2);left.Children.Add(compatible);
        var list=new ListBox{Name="ObjectScriptLibraryList"};
        Grid.SetRow(list,3);left.Children.Add(list);
        var status=Label("");Grid.SetRow(status,4);left.Children.Add(status);
        var panel=new StackPanel{Spacing=7};
        if(entity is not null)
        {
            panel.Children.Add(Label(T("ObjScriptLibraryTarget"),true));
            panel.Children.Add(ObjectCard(entity));
        }
        else panel.Children.Add(Label(T("ObjScriptLibraryUpdateTarget"),true));
        var preview=Label("");preview.Name="ObjectScriptLibraryPreview";panel.Children.Add(preview);
        var scroll=new ScrollViewer{Content=panel,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        Grid.SetColumn(scroll,1);columns.Children.Add(scroll);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        Grid.SetRow(actions,2);layout.Children.Add(actions);
        var reload=MakeButton("ObjScriptLibraryRefresh",()=>{});reload.Name="ObjectScriptLibraryRefresh";actions.Children.Add(reload);
        var attach=MakeButton(entity is null?"ObjScriptLibraryCompare":"ObjScriptLibraryConfigure",()=>{});attach.Name="ObjectScriptLibraryConfirm";attach.IsEnabled=false;actions.Children.Add(attach);
        actions.Children.Add(MakeButton("Cancel",()=>dialog.Close(null)));
        dialog.Content=layout;
        ProjectObjectScriptLibrary.Listing listing=new([],false);
        bool busy=false;
        // The searchable projection is produced once per explicit catalog load.
        var summaries=new Dictionary<ProjectObjectScriptLibrary.Entry,string>();
        var unavailable=new Dictionary<ProjectObjectScriptLibrary.Entry,string>();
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
            bool pairUpdate=entity is null&&selected?.Package is {} package&&GraphObjectScriptPairBindings.Read(package).Length>0;
            attach.IsEnabled=!busy&&selected?.Package is not null&&!pairUpdate&&!unavailable.ContainsKey(selected);
            preview.Text=selected is null?T("ObjScriptLibrarySelect"):
                selected.Package is null?T("ObjScriptLibraryInvalid"):
                T(entity is null?"ObjScriptLibraryUpdateTarget":"ObjScriptLibraryReview")+"\n"+selected.File+"\n"+summaries.GetValueOrDefault(selected,"")+(pairUpdate?"\n"+T("ObjPairTrackingUnavailable"):"")+(entity is null?"":"\n"+(unavailable.GetValueOrDefault(selected)??T("ObjScriptLibraryAvailable")));
        }
        void Filter()
        {
            var selected=list.SelectedItem as ProjectObjectScriptLibrary.Entry;
            var words=(search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var category=categories[Math.Max(0,eventFilter.SelectedIndex)];
            var matches=listing.Entries.Where(entry=>MatchEvent(entry.Package,category)&&
                (compatible.IsChecked!=true||entry.Package is not null&&!unavailable.ContainsKey(entry))&&words.All(word=>
                entry.File.Contains(word,StringComparison.OrdinalIgnoreCase)||
                summaries.GetValueOrDefault(entry,"").Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
            list.ItemsSource=matches;
            if(selected is not null&&matches.Contains(selected))list.SelectedItem=selected;
            else if(matches.Length>0)list.SelectedIndex=0;
            status.Text=matches.Length==0?T("ObjScriptLibraryEmpty"):
                EditorLocalization.Format("ObjScriptLibraryCount",matches.Length);
            if(listing.Incomplete)status.Text+="\n"+T("ObjScriptLibraryIncomplete");
            Selection();
        }
        async Task Load()
        {
            if(busy)return;
            busy=true;reload.IsEnabled=false;list.IsEnabled=false;search.IsEnabled=false;attach.IsEnabled=false;
            status.Text=T("ObjScriptLibraryLoading");
            try
            {
                // Enumeration and parsing can be substantial even though the catalog is bounded.
                var loaded=await Task.Run(()=>ProjectObjectScriptLibrary.ReadCatalogAsync(_project));
                if(!dialog.IsVisible)return;
                listing=loaded;summaries.Clear();unavailable.Clear();
                foreach(var entry in listing.Entries)
                    if(entry.Package is {} package)
                    {
                        summaries.Add(entry,ObjectScriptSummary(package));
                        if(entity is not null&&_draft.ObjectScriptAvailability(package,entity.Id) is {} reason)unavailable.Add(entry,reason);
                    }
                Filter();
            }
            catch(Exception error)
            {
                if(!dialog.IsVisible)return;
                listing=new([],false);summaries.Clear();unavailable.Clear();list.ItemsSource=Array.Empty<ProjectObjectScriptLibrary.Entry>();
                status.Text=error.Message;Selection();
            }
            finally
            {
                busy=false;
                if(dialog.IsVisible){reload.IsEnabled=list.IsEnabled=search.IsEnabled=true;Selection();}
            }
        }
        search.TextChanged+=(_,_)=>{if(!busy)Filter();};
        eventFilter.SelectionChanged+=(_,_)=>{if(!busy)Filter();};
        compatible.IsCheckedChanged+=(_,_)=>{if(!busy)Filter();};
        list.SelectionChanged+=(_,_)=>Selection();
        reload.Click+=async(_,_)=>await Load();
        attach.Click+=(_,_)=>{if(attach.IsEnabled&&!busy&&list.SelectedItem is ProjectObjectScriptLibrary.Entry {Package:not null} entry)dialog.Close(entry);};
        dialog.Opened+=async(_,_)=>await Load();
        return await dialog.ShowDialog<ProjectObjectScriptLibrary.Entry?>(owner);
    }
}
