using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exact component coverage for the currently selected scene objects; one count per object, never per record.</summary>
    private sealed record GroupCoverageChoice(string TypeId,int Count,int Total,string Caption)
    {
        public override string ToString()=>Caption;
    }

    private ForgeSceneManifest? _groupCoverageScene;
    private Guid[] _groupCoverageSelection=[];
    private bool _refreshingGroupCoverage;

    /// <summary>Project the selected component composition without editing objects, the scene history or the graph.</summary>
    private void RefreshGroupDashboard(bool group,bool editable,IReadOnlySet<Guid> groupIds)
    {
        GroupEditDashboard.IsVisible=group;
        GroupCoverageLocked.IsVisible=group&&!editable;
        GroupLogicExpander.IsVisible=group&&(GroupBindingButton.IsVisible||GroupParameterButton.IsVisible||GroupBindingRemoveButton.IsVisible);
        var previous=(GroupComponentPicker.SelectedItem as GroupCoverageChoice)?.TypeId;
        _refreshingGroupCoverage=true;
        try
        {
            _groupCoverageScene=null;_groupCoverageSelection=[];
            GroupComponentPicker.ItemsSource=Array.Empty<GroupCoverageChoice>();
            GroupComponentPicker.SelectedIndex=-1;
            GroupComponentPicker.IsEnabled=false;
            GroupCoverageSummary.Text="";
            ToolTip.SetTip(GroupCoverageSummary,null);
            GroupComponentQueryButton.IsEnabled=false;
            if(!group||_currentScene is not {} scene)return;
            var entities=scene.Entities.Where(e=>groupIds.Contains(e.Id)).ToArray();
            if(entities.Length<2||entities.Length!=groupIds.Count)return;
            var rows=entities.SelectMany(entity=>entity.Components.Select(component=>component.TypeId)
                    .Where(type=>!string.IsNullOrWhiteSpace(type)&&type!="forge.transform2d").Distinct(StringComparer.Ordinal))
                .GroupBy(type=>type,StringComparer.Ordinal).Select(bucket=>new GroupCoverageChoice(bucket.Key,bucket.Count(),entities.Length,
                    EditorLocalization.Format("GroupCoverageChoice",SceneSimilarSelectionWindow.ComponentLabel(bucket.Key),bucket.Count(),entities.Length)))
                .OrderBy(row=>row.Count==row.Total).ThenBy(row=>row.Caption,StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(row=>row.TypeId,StringComparer.Ordinal).ToArray();
            int all=rows.Count(row=>row.Count==row.Total),partial=rows.Length-all;
            GroupCoverageSummary.Text=EditorLocalization.Format("GroupCoverageSummary",entities.Length,all,partial);
            ToolTip.SetTip(GroupCoverageSummary,rows.Length==0?EditorLocalization.Get("GroupCoverageEmpty"):
                string.Join("\n",rows.Select(row=>row.Caption)));
            GroupComponentPicker.ItemsSource=rows;
            GroupComponentPicker.IsEnabled=rows.Length>0;
            GroupComponentPicker.SelectedItem=rows.FirstOrDefault(row=>row.TypeId==previous)??rows.FirstOrDefault();
            _groupCoverageScene=scene;
            _groupCoverageSelection=SelectedIds();
            GroupComponentQueryButton.IsEnabled=CanUseSceneSelectionSets();
        }
        finally
        {
            _refreshingGroupCoverage=false;
            UpdateGroupCoverageActions();
        }
    }

    /// <summary>The quick filters only narrow a group. Use the complete query for arbitrary conditions or an entire scene.</summary>
    private void OnGroupCoverageSelectionChanged(object? sender,SelectionChangedEventArgs args)
    {
        if(!_refreshingGroupCoverage&&GroupCoverageHas is not null&&GroupCoverageMissing is not null)UpdateGroupCoverageActions();
    }

    private void UpdateGroupCoverageActions()
    {
        bool valid=GroupEditDashboard.IsVisible&&_groupCoverageScene is not null&&
            ReferenceEquals(_groupCoverageScene,_currentScene)&&CanUseSceneSelectionSets()&&
            GroupComponentPicker.SelectedItem is GroupCoverageChoice {Count:>0} choice&&choice.Count<choice.Total;
        GroupCoverageHas.IsEnabled=GroupCoverageMissing.IsEnabled=valid;
    }

    /// <summary>Select a reviewed presence/absence subset by UUID, without assigning components or changing history.</summary>
    private void OnGroupCoverageFilterClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_currentScene is not {} scene||!ReferenceEquals(scene,_groupCoverageScene)||
            !SelectedIds().SequenceEqual(_groupCoverageSelection)||GroupComponentPicker.SelectedItem is not GroupCoverageChoice row||
            sender!=GroupCoverageHas&&sender!=GroupCoverageMissing)return;
        var ids=_groupCoverageSelection.ToHashSet();
        var has=scene.Entities.Where(entity=>ids.Contains(entity.Id)&&entity.Components.Any(component=>component.TypeId==row.TypeId))
            .Select(entity=>entity.Id).ToHashSet();
        if(has.Count!=row.Count||ids.Count!=row.Total)return;
        bool want=sender==GroupCoverageHas;
        var selected=_groupCoverageSelection.Where(id=>has.Contains(id)==want).ToArray();
        if(selected.Length==0||selected.Length==ids.Count)return;
        RefreshHierarchy(selectionIds:selected);
        SetStatus(EditorLocalization.Format("GroupCoverageSelected",selected.Length,ids.Count));
    }
}
