using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>A navigation choice refers to the exact reviewed graph and source anchors, never to display names.</summary>
    private sealed record ProjectScriptUsageNavigation(GraphDocument CurrentSnapshot,Guid SceneId,Guid Owner,Guid Anchor,
        Guid Node,Guid[] SourceEvents,string? SavedGraphDigest);

    private sealed record ScriptUsageEventChoice(Guid Id,string Caption)
    {
        public override string ToString()=>Caption;
    }

    /// <summary>Open the exact current node or saved scene tab without replacing another unsaved draft.</summary>
    private async Task NavigateProjectScriptUsageAsync(ProjectScriptUsageNavigation target)
    {
        if(!IsVisible||_saving||_closePromptPending||!ReferenceEquals(target.CurrentSnapshot,_draft.Document))return;
        try
        {
            bool Matches(GraphDocument graph)=>SceneGraphDraft.FindScriptUsages(graph,target.SourceEvents.ToHashSet()).Any(instance=>
                instance.Owner==target.Owner&&instance.Anchor==target.Anchor&&instance.LocalEvents.Contains(target.Node));
            if(target.SceneId==_scene.SceneId)
            {
                if(Matches(_draft.Document)&&_cards.ContainsKey(target.Node))
                {
                    _armed=null;FocusNode(target.Node);ShowGraphSidebar(GraphSidebarSection.Properties);
                }
                else _status.Text=T("ObjUsageStaleTarget");
                return;
            }
            var session=_clipboardSession;
            if(session is null||target.SavedGraphDigest is null){_status.Text=T("ObjUsageStaleTarget");return;}
            var scene=_targets.SingleOrDefault(candidate=>candidate.SceneId==target.SceneId);
            if(scene is null){_status.Text=T("ObjUsageStaleTarget");return;}
            var fresh=await ProjectService.ReadSceneGraphSourceAsync(_project,scene);
            if(!IsVisible||_saving||_closePromptPending||!ReferenceEquals(target.CurrentSnapshot,_draft.Document))return;
            var existing=session.Find(target.SceneId);
            if(fresh is null||fresh.Digest!=target.SavedGraphDigest||
                (existing is not null&&(existing.Source?.Digest!=target.SavedGraphDigest||
                 (existing.Draft is not null&&!ReferenceEquals(existing.Draft.Document,existing.Baseline))))||
                !Matches(fresh.Document))
            {
                _status.Text=T("ObjUsageStaleTarget");return;
            }
            SwitchTab(session,scene,fresh,target.Node);
        }
        catch(Exception error){_status.Text=error.Message;}
    }

    /// <summary>Show a read-only project-wide report for a reviewed local file, not names or detached copies.</summary>
    private async Task<ProjectScriptUsageNavigation?> ShowProjectScriptUsagesAsync(Window owner,ProjectObjectScriptLibrary.Entry entry)
    {
        if(entry.IsBuiltIn||entry.Package is null)return null;
        var snapshot=_draft.Document;
        var package=await ProjectObjectScriptLibrary.ReadSelectedAsync(_project,entry);
        var report=await ProjectService.ReadProjectScriptUsagesAsync(_project,_scene,snapshot,_targets,package);
        if(!owner.IsVisible||!ReferenceEquals(snapshot,_draft.Document))return null;
        // A renamed or edited file must be explicitly reselected, even if a report was just prepared.
        _=await ProjectObjectScriptLibrary.ReadSelectedAsync(_project,entry);
        if(!owner.IsVisible||!ReferenceEquals(snapshot,_draft.Document))return null;
        var dialog=new Window{Name="ProjectScriptUsageWindow",Title=T("ObjUsageTitle"),Width=860,Height=590,MinWidth=560,MinHeight=400,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        var heading=new StackPanel{Spacing=5,Children={Label(package.Name+" · "+entry.File,true),Label(T("ObjUsageHelp")),
            Label(EditorLocalization.Format("ObjUsageScan",report.ScannedScenes,report.TotalScenes,report.UnreadableGraphs))}};
        if(report.Incomplete)heading.Children.Add(new TextBlock{Text=T("ObjUsagePartial"),TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#FFA78F")});
        layout.Children.Add(StudioSurface(heading));
        var columns=new Grid{ColumnDefinitions=new ColumnDefinitions("300,6,*"),ColumnSpacing=5};
        columns.ColumnDefinitions[0].MinWidth=180;columns.ColumnDefinitions[2].MinWidth=240;
        StudioDialog.Divider(columns,1,0,"ProjectScriptUsageDivider");
        Grid.SetRow(columns,1);layout.Children.Add(columns);
        var left=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,*,Auto"),RowSpacing=6};
        columns.Children.Add(StudioDialog.Section(T("ObjUsageInstances"),left));
        var search=new TextBox{Name="ProjectScriptUsageSearch",PlaceholderText=T("ObjUsageSearch")};
        left.Children.Add(search);
        var filter=new ComboBox{Name="ProjectScriptUsageFilter",HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0,
            ItemsSource=new[]{T("ObjUsageAll"),T("ObjUsageDraft"),T("ObjUsageSaved"),T("ObjUsageNeedsReview")}};
        Grid.SetRow(filter,1);left.Children.Add(filter);
        string Where(ProjectScriptUsageRow row)=>row.CurrentDraft?T("ObjUsageDraft"):T("ObjUsageSaved");
        string ObjectName(ProjectScriptUsageRow row)=>row.MissingOwner?T("ObjTrackMissingOwner"):row.OwnerName;
        string Counts(ProjectScriptUsageRow row)=>EditorLocalization.Format("ObjUsageMatches",row.Instance.SourceEvents.Length,row.PackageEvents,
            row.Instance.LocalEvents.Length,row.Instance.MissingEvents);
        var results=new ListBox{Name="ProjectScriptUsageRows",ItemTemplate=new FuncDataTemplate<ProjectScriptUsageRow>((row,_)=>row is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=ObjectName(row),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap,MaxLines=2},
                new TextBlock{Text=row.SceneName+" · "+Where(row),FontSize=11,Opacity=.85,TextWrapping=TextWrapping.Wrap,MaxLines=2},
                new TextBlock{Text=Counts(row),FontSize=11,Foreground=Brush.Parse(row.Incomplete?"#FFA78F":"#A4D7B3"),TextWrapping=TextWrapping.Wrap}
            }})};
        Grid.SetRow(results,2);left.Children.Add(results);
        var count=Label("");Grid.SetRow(count,3);left.Children.Add(count);
        var detail=new StackPanel{Spacing=6};
        var scroll=new ScrollViewer{Content=detail,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var section=StudioDialog.Section(T("ObjUsageDetails"),scroll);
        Grid.SetColumn(section,2);columns.Children.Add(section);
        var close=MakeButton("ObjTrackClose",()=>dialog.Close());close.HorizontalAlignment=HorizontalAlignment.Right;
        Grid.SetRow(close,2);layout.Children.Add(close);
        dialog.Content=layout;
        void Render()
        {
            detail.Children.Clear();
            if(results.SelectedItem is not ProjectScriptUsageRow row)
            {
                detail.Children.Add(Label(T("ObjUsageEmpty")));return;
            }
            detail.Children.Add(Label(row.SceneName,true));
            detail.Children.Add(Label(row.SceneFile+" · "+Where(row)));
            detail.Children.Add(Label(ObjectName(row),true));
            detail.Children.Add(Label(Counts(row)));
            if(row.Incomplete)detail.Children.Add(Label(T("ObjUsageReviewHint")));
            if(row.EventNames.Length>0)detail.Children.Add(Label(row.EventNames,true));
            if(row.LocalEvents.Length>0)
            {
                var events=new ComboBox{Name="ProjectScriptUsageEvent",ItemsSource=row.LocalEvents.Select(evt=>
                    new ScriptUsageEventChoice(evt.Id,evt.Name+" · "+evt.Id.ToString("N")[..8])).ToArray(),SelectedIndex=0,
                    HorizontalAlignment=HorizontalAlignment.Stretch};
                detail.Children.Add(events);
                var go=MakeButton("ObjUsageOpenEvent",()=>
                {
                    if(events.SelectedItem is ScriptUsageEventChoice eventChoice&&ReferenceEquals(snapshot,_draft.Document))
                        dialog.Close(new ProjectScriptUsageNavigation(snapshot,row.SceneId,row.Instance.Owner,row.Instance.Anchor,
                            eventChoice.Id,row.Instance.SourceEvents,row.SavedGraphDigest));
                });
                go.Name="ProjectScriptUsageOpenEvent";
                go.IsEnabled=row.CurrentDraft||_clipboardSession is not null&&row.SavedGraphDigest is not null;
                if(!go.IsEnabled)ToolTip.SetTip(go,T("ObjUsageOpenUnavailable"));
                detail.Children.Add(go);
            }
            // Exact IDs are selectable for locating an instance even when names repeat or a local entry was removed.
            detail.Children.Add(Label(T("ObjUsageIdentity"),true));
            var identities=new TextBox{Name="ProjectScriptUsageIdentity",IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
                Text=T("ObjUsageSceneId")+": "+row.SceneId.ToString("D")+"\n"+T("ObjUsageOwnerId")+": "+row.Instance.Owner.ToString("D")+"\n"+
                    T("ObjUsageAnchor")+": "+row.Instance.Anchor.ToString("D")+"\n"+T("ObjUsageSourceIds")+":\n"+
                    string.Join("\n",row.Instance.SourceEvents.Select(id=>id.ToString("D")))+"\n"+T("ObjUsageLocalIds")+":\n"+
                    string.Join("\n",row.Instance.LocalEvents.Select(id=>id.ToString("D")))};
            detail.Children.Add(identities);
        }
        void Filter()
        {
            var selected=results.SelectedItem as ProjectScriptUsageRow;
            var words=(search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var rows=report.Rows.Where(row=>(filter.SelectedIndex switch{1=>row.CurrentDraft,2=>!row.CurrentDraft,3=>row.Incomplete,_=>true})&&
                words.All(word=>string.Join(" ",new[]{row.SceneName,row.SceneFile,row.SceneId.ToString("D"),ObjectName(row),row.Instance.Owner.ToString("D"),
                    row.Instance.Anchor.ToString("D"),row.EventNames,string.Join(" ",row.Instance.SourceEvents),string.Join(" ",row.Instance.LocalEvents)})
                    .Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
            results.ItemsSource=rows;results.SelectedItem=selected is not null&&rows.Contains(selected)?selected:rows.FirstOrDefault();
            count.Text=EditorLocalization.Format("ObjUsageResultCount",rows.Length,report.Rows.Length);Render();
        }
        search.TextChanged+=(_,_)=>Filter();filter.SelectionChanged+=(_,_)=>Filter();results.SelectionChanged+=(_,_)=>Render();
        Filter();
        return await dialog.ShowDialog<ProjectScriptUsageNavigation?>(owner);
    }
}
