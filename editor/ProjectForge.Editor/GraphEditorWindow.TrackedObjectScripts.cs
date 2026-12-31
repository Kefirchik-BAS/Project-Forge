using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record TrackingCatalogRow(SceneGraphDraft.ScriptTrackingInstance Instance,string OwnerName,
        string Caption,string Search,ProjectObjectScriptLibrary.Entry[] Candidates)
    {
        public override string ToString()=>Caption;
    }

    /// <summary>Inventory tracked local script instances and identify possible files by exact original event IDs.</summary>
    private async Task<Guid?> ShowTrackedScriptsAsync(Window owner,Action<ProjectScriptUsageNavigation>? navigate=null)
    {
        var review=_draft.InspectScriptTracking();
        ProjectObjectScriptLibrary.Listing catalog=new([],false);
        string? catalogError=null;
        async Task ReadCatalog()
        {
            try{catalog=await ProjectObjectScriptLibrary.ReadCatalogAsync(_project);catalogError=null;}
            catch(Exception failure){catalog=new([],false);catalogError=failure.Message;}
        }
        await ReadCatalog();
        if(!owner.IsVisible||!ReferenceEquals(review.Source,_draft.Document))return null;
        var dialog=new Window{Name="TrackedObjectScriptsWindow",Title=T("ObjTrackManager"),Width=870,Height=590,
            MinWidth=560,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=7};
        var heading=new StackPanel{Spacing=4};
        heading.Children.Add(Label(T("ObjTrackManagerHelp"),true));
        var catalogStatus=Label("");catalogStatus.Name="TrackedScriptsCatalogStatus";heading.Children.Add(catalogStatus);
        layout.Children.Add(StudioSurface(heading));

        var columns=new Grid{ColumnDefinitions=new ColumnDefinitions("300,6,*"),ColumnSpacing=5};
        columns.ColumnDefinitions[0].MinWidth=185;columns.ColumnDefinitions[2].MinWidth=250;
        StudioDialog.Divider(columns,1,0,"TrackedScriptsDivider");
        var left=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,*,Auto"),RowSpacing=6};
        columns.Children.Add(StudioDialog.Section(T("ObjTrackInstances"),left));
        var search=new TextBox{Name="TrackedScriptsSearch",PlaceholderText=T("ObjTrackSearch"),MaxLength=150};
        left.Children.Add(search);
        var categoryFilter=new ComboBox{Name="TrackedScriptsCategory",ItemsSource=new[]{
            T("ObjTrackAll"),T("ObjTrackEdited"),T("ObjTrackIncomplete"),T("ObjTrackMatchingFile"),T("ObjTrackNoMatch")},SelectedIndex=0};
        Grid.SetRow(categoryFilter,1);left.Children.Add(categoryFilter);
        var list=new ListBox{Name="TrackedScriptsList"};
        list.ItemTemplate=new FuncDataTemplate<TrackingCatalogRow>((item,_)=>
        {
            if(item is null)return null;
            var caption=new TextBlock{Text=item.Caption,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,
                MaxLines=3,Margin=new Thickness(3)};
            if(item.Instance.Incomplete)caption.Foreground=Brush.Parse("#FFA78F");
            return caption;
        });
        Grid.SetRow(list,2);left.Children.Add(list);
        var count=Label("");count.Name="TrackedScriptsCount";Grid.SetRow(count,3);left.Children.Add(count);
        var detail=new StackPanel{Spacing=7};
        var detailScroll=new ScrollViewer{Content=detail,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var details=StudioDialog.Section(T("ObjTrackDetails"),detailScroll);
        Grid.SetColumn(details,2);columns.Children.Add(details);
        Grid.SetRow(columns,1);layout.Children.Add(columns);

        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var reload=MakeButton("ObjTrackReloadCatalog",()=>{});reload.Name="TrackedScriptsReload";
        var unlinkVisible=MakeButton("ObjTrackForgetVisible",()=>{});unlinkVisible.Name="TrackedScriptsForgetVisible";
        actions.Children.Add(reload);actions.Children.Add(unlinkVisible);actions.Children.Add(MakeButton("ObjTrackClose",()=>dialog.Close(null)));
        var status=Label("");status.Name="TrackedScriptsStatus";
        var footer=StudioSurface(new StackPanel{Spacing=4,Children={status,actions}});
        Grid.SetRow(footer,2);layout.Children.Add(footer);dialog.Content=layout;

        bool busy=false;
        TrackingCatalogRow[] rows=[],visible=[];
        string OwnerName(SceneGraphDraft.ScriptTrackingInstance instance)=>_scene.Entities.SingleOrDefault(e=>e.Id==instance.Owner)?.Name??
            T("ObjTrackMissingOwner");
        string EventCaption(Guid id)
        {
            var evt=_draft.Document.Events.SingleOrDefault(e=>e.EntryNodeId==id);
            return (evt?.Name??T("ObjTrackMissingEvent"))+" ["+id.ToString("D")+"]";
        }
        // Local files are only candidates. A matching original event UUID is never treated as proof of full compatibility.
        void BuildRows()
        {
            review=_draft.InspectScriptTracking();
            rows=review.Instances.Select(instance=>
            {
                var ids=instance.SourceNodes.ToHashSet();
                var candidates=catalog.Entries.Where(entry=>entry.Package?.Events.Any(e=>ids.Contains(e.EntryNodeId))==true).ToArray();
                string title=OwnerName(instance);
                string events=string.Join(" · ",instance.LocalEntries.Select(EventCaption));
                Guid first=instance.LocalEntries.FirstOrDefault();
                string firstEvent=first!=Guid.Empty?GraphNodeNotes.Preview(_draft.Document.Events.Single(e=>e.EntryNodeId==first).Name,55):T("ObjTrackMissingEvent");
                string caption=title+" ["+instance.Owner.ToString("N")[..8]+"] · "+firstEvent+" ["+instance.Anchor.ToString("N")[..8]+"]"
                    +" · "+EditorLocalization.Format("ObjTrackRowStats",instance.LocalEntries.Length,instance.ChangedValues)+
                    (instance.Incomplete?" · ⚠ "+T("ObjTrackIncomplete"):"");
                string terms=title+" "+instance.Owner.ToString("D")+" "+instance.Anchor.ToString("D")+" "+events+" "+
                    string.Join(" ",instance.SourceNodes.Select(id=>id.ToString("D")))+" "+
                    string.Join(" ",candidates.Select(entry=>entry.ToString()));
                return new TrackingCatalogRow(instance,title,caption,terms,candidates);
            }).OrderBy(item=>item.OwnerName,StringComparer.CurrentCultureIgnoreCase).ThenBy(item=>item.Instance.Anchor).ToArray();
            catalogStatus.Text=catalogError is not null?T("ObjTrackCatalogUnavailable")+" · "+catalogError:
                EditorLocalization.Format("ObjTrackCatalogCount",catalog.Entries.Count(entry=>entry.Package is not null))+
                (catalog.Incomplete?" · "+T("ObjTrackCatalogIncomplete"):"");
        }
        bool Included(TrackingCatalogRow row,string[] terms)
        {
            if(terms.Any(term=>!row.Search.Contains(term,StringComparison.OrdinalIgnoreCase)))return false;
            return categoryFilter.SelectedIndex switch
            {
                1=>row.Instance.ChangedValues>0,
                2=>row.Instance.Incomplete,
                3=>row.Candidates.Length>0,
                4=>row.Candidates.Length==0,
                _=>true
            };
        }
        void UpdateActions()
        {
            bool current=ReferenceEquals(review.Source,_draft.Document);
            reload.IsEnabled=!busy&&current;
            unlinkVisible.IsEnabled=!busy&&current&&visible.Length>0;
            unlinkVisible.Content=T("ObjTrackForgetVisible")+" ("+visible.Length+")";
            list.IsEnabled=!busy;
        }
        void Filter()
        {
            Guid? previous=(list.SelectedItem as TrackingCatalogRow)?.Instance.Anchor;
            var terms=(search.Text??"").Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            visible=rows.Where(row=>Included(row,terms)).ToArray();
            list.ItemsSource=visible;
            list.SelectedItem=visible.FirstOrDefault(row=>row.Instance.Anchor==previous)??visible.FirstOrDefault();
            count.Text=EditorLocalization.Format("ObjTrackListCount",visible.Length,rows.Length);
            RenderDetail();UpdateActions();
        }
        async Task ForgetAsync(TrackingCatalogRow[] selected)
        {
            if(busy||selected.Length==0||!ReferenceEquals(review.Source,_draft.Document))return;
            var snapshot=review;
            busy=true;UpdateActions();
            try
            {
                var confirm=ObjectScriptReviewWindow("TrackedScriptsForgetReview",T("ObjTrackForgetConfirm"),out var body,out var buttons);
                confirm.Width=560;
                body.Children.Add(Label(EditorLocalization.Format("ObjTrackForgetCount",selected.Length),true));
                body.Children.Add(Label(T("ObjTrackForgetHelp")));
                foreach(var row in selected)
                    body.Children.Add(Label(row.OwnerName+" · "+row.Instance.Owner.ToString("D")+
                        "\n"+string.Join("\n",row.Instance.LocalEntries.Select(EventCaption))));
                buttons.Children.Add(MakeButton("ObjTrackForgetConfirm",()=>confirm.Close(true)));
                buttons.Children.Add(MakeButton("Cancel",()=>confirm.Close(false)));
                if(await confirm.ShowDialog<bool>(dialog))
                {
                    _draft.ForgetScriptTracking(snapshot,selected.Select(row=>row.Instance.Anchor).ToArray());
                    status.Text=EditorLocalization.Format("ObjTrackForgotten",selected.Length);
                    BuildRows();Filter();
                }
            }
            catch(Exception failure){status.Text=failure.Message;}
            finally{busy=false;UpdateActions();RenderDetail();}
        }
        void RenderDetail()
        {
            detail.Children.Clear();
            if(list.SelectedItem is not TrackingCatalogRow row)
            {
                detail.Children.Add(Label(T(rows.Length==0?"ObjTrackNoInstances":"ObjTrackNoResults")));
                return;
            }
            var instance=row.Instance;
            var entity=_scene.Entities.SingleOrDefault(e=>e.Id==instance.Owner);
            if(entity is not null)detail.Children.Add(StudioSurface(ObjectCard(entity,compact:true)));
            else detail.Children.Add(Label(T("ObjTrackMissingOwner")+" · "+instance.Owner.ToString("D"),true));
            detail.Children.Add(Label(instance.Owner.ToString("D")));
            var state=Label(EditorLocalization.Format("ObjTrackDetailsStats",instance.NodeCount,instance.ChangedValues,instance.MissingNodes,instance.MissingVariables),true);
            if(instance.Incomplete)state.Foreground=Brush.Parse("#FFA78F");
            detail.Children.Add(state);
            detail.Children.Add(Label(T("ObjTrackValueHint")));
            detail.Children.Add(Label(T("ObjTrackEvents"),true));
            var eventPicker=new ComboBox{Name="TrackedScriptsEvent",ItemsSource=instance.LocalEntries.Select(id=>new Choice(id,EventCaption(id))).ToArray(),
                SelectedIndex=instance.LocalEntries.Length>0?0:-1};
            var go=MakeButton("GraphFindGo",()=>{if(eventPicker.SelectedItem is Choice choice&&_draft.Find(choice.Id) is not null)dialog.Close(choice.Id);});
            go.Name="TrackedScriptsOpenEvent";go.IsEnabled=!busy&&eventPicker.SelectedItem is Choice;
            eventPicker.SelectionChanged+=(_,_)=>go.IsEnabled=!busy&&eventPicker.SelectedItem is Choice;
            detail.Children.Add(eventPicker);detail.Children.Add(go);
            detail.Children.Add(Label(T("ObjTrackSources"),true));
            detail.Children.Add(Label(T("ObjTrackSourceHint")));
            var sourcePicker=new ComboBox{Name="TrackedScriptsSource",ItemsSource=row.Candidates,SelectedIndex=-1,HorizontalAlignment=HorizontalAlignment.Stretch};
            var compare=MakeButton("ObjTrackCompareFileOne",()=>{});compare.Name="TrackedScriptsCompare";compare.IsEnabled=false;
            var usage=MakeButton("ObjUsageTitle",()=>{});usage.Name="TrackedScriptsProjectUsage";usage.IsEnabled=false;
            sourcePicker.SelectionChanged+=(_,_)=>usage.IsEnabled=compare.IsEnabled=!busy&&sourcePicker.SelectedItem is ProjectObjectScriptLibrary.Entry;
            if(row.Candidates.Length==0)detail.Children.Add(Label(T("ObjTrackNoMatchHint")));
            else{detail.Children.Add(sourcePicker);detail.Children.Add(compare);detail.Children.Add(usage);}
            compare.Click+=async(_,_)=>
            {
                if(busy||sourcePicker.SelectedItem is not ProjectObjectScriptLibrary.Entry entry||
                    !ReferenceEquals(review.Source,_draft.Document))return;
                busy=true;UpdateActions();usage.IsEnabled=compare.IsEnabled=go.IsEnabled=false;
                try
                {
                    if(await ReviewScriptFileAsync(dialog,entry,row.Instance.Anchor))
                    {
                        status.Text=T("ObjTrackUpdated");BuildRows();Filter();
                    }
                }
                catch(Exception failure){status.Text=failure.Message;}
                finally{busy=false;UpdateActions();RenderDetail();}
            };
            usage.Click+=async(_,_)=>
            {
                if(busy||sourcePicker.SelectedItem is not ProjectObjectScriptLibrary.Entry entry||
                    !ReferenceEquals(review.Source,_draft.Document))return;
                busy=true;UpdateActions();usage.IsEnabled=compare.IsEnabled=go.IsEnabled=false;
                try
                {
                    var target=await ShowProjectScriptUsagesAsync(dialog,entry);
                    if(target is not null&&navigate is not null&&dialog.IsVisible)
                    {navigate(target);dialog.Close(null);}
                }
                catch(Exception failure){status.Text=failure.Message;}
                finally{busy=false;if(dialog.IsVisible){UpdateActions();RenderDetail();}}
            };
            var forget=MakeButton("ObjTrackForgetOne",()=>{});forget.Name="TrackedScriptsForgetOne";
            forget.IsEnabled=!busy;forget.Click+=async(_,_)=>await ForgetAsync([row]);
            detail.Children.Add(Label(T("ObjTrackForgetHelp")));
            detail.Children.Add(forget);
        }
        search.TextChanged+=(_,_)=>Filter();
        categoryFilter.SelectionChanged+=(_,_)=>Filter();
        list.SelectionChanged+=(_,_)=>RenderDetail();
        reload.Click+=async(_,_)=>
        {
            if(busy)return;
            var snapshot=_draft.Document;
            busy=true;UpdateActions();RenderDetail();
            try
            {
                await ReadCatalog();
                if(!dialog.IsVisible||!ReferenceEquals(snapshot,_draft.Document))return;
                BuildRows();Filter();
            }
            finally{busy=false;UpdateActions();RenderDetail();}
        };
        unlinkVisible.Click+=async(_,_)=>await ForgetAsync(visible.ToArray());
        BuildRows();Filter();
        return await dialog.ShowDialog<Guid?>(owner);
    }
}
