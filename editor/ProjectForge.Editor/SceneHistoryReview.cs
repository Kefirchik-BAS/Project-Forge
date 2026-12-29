using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Actual adjacent snapshot differences; no conjectural edit names or timestamps.</summary>
internal sealed record SceneHistoryDelta(int Added,int Removed,int Changed,bool OrderChanged,bool SettingsChanged,bool NameChanged)
{
    internal string Label
    {
        get
        {
            var flags=new List<string>();
            if(OrderChanged)flags.Add(EditorLocalization.Get("SceneHistoryOrder"));
            if(SettingsChanged)flags.Add(EditorLocalization.Get("SceneHistorySettings"));
            if(NameChanged)flags.Add(EditorLocalization.Get("SceneHistoryName"));
            return EditorLocalization.Format("SceneHistoryDelta",Added,Removed,Changed)+
                (flags.Count==0?"":" · "+string.Join(" · ",flags));
        }
    }
}
internal sealed record SceneHistoryRow(int Index,int Relative,bool Current,bool Saved,int ObjectCount,SceneHistoryDelta? Delta)
{
    internal string Heading => (Current?EditorLocalization.Get("SceneHistoryCurrent"):
        EditorLocalization.Format("SceneHistoryStep",Relative>0?"+"+Relative:Relative.ToString()))+
        (Saved?" · ★ "+EditorLocalization.Get("SceneHistorySaved"):"");
    public override string ToString()=>Heading+"\n"+(Delta?.Label??EditorLocalization.Get("SceneHistoryEarliest"))+
        " · "+EditorLocalization.Format("SceneHistoryObjectCount",ObjectCount);
}

/// <summary>Read the already immutable retained scene snapshots, comparing authored object content and separate scene metadata.</summary>
internal static class SceneHistoryReview
{
    /// <summary>Fast path common retained references; compare JSON values only when the immutable authoring records differ.</summary>
    private static bool SameValue(object? a,object? b)
    {
        if(ReferenceEquals(a,b)||Equals(a,b))return true;
        var left=a is JsonElement x?x:JsonSerializer.SerializeToElement(a);
        var right=b is JsonElement y?y:JsonSerializer.SerializeToElement(b);
        return JsonElement.DeepEquals(left,right);
    }

    private static bool SameData(Dictionary<string,object?>? a,Dictionary<string,object?>? b)=>
        ReferenceEquals(a,b)||a is not null&&b is not null&&a.Count==b.Count&&
            a.All(pair=>b.TryGetValue(pair.Key,out var value)&&SameValue(pair.Value,value));

    private static bool SamePrefab(ForgePrefabInstance? a,ForgePrefabInstance? b)=>
        ReferenceEquals(a,b)||a is not null&&b is not null&&a.SchemaVersion==b.SchemaVersion&&a.PrefabId==b.PrefabId&&
            a.Baseline.Count==b.Baseline.Count&&a.Baseline.All(pair=>b.Baseline.TryGetValue(pair.Key,out var value)&&value==pair.Value);

    /// <summary>Component order and version are authored data; dictionary property order is not.</summary>
    private static bool SameEntity(ForgeSceneEntity a,ForgeSceneEntity b)
    {
        if(ReferenceEquals(a,b))return true;
        if(a.Name!=b.Name||a.ParentId!=b.ParentId||a.Enabled!=b.Enabled||!SamePrefab(a.PrefabInstance,b.PrefabInstance)||
            a.Components.Length!=b.Components.Length)return false;
        for(int i=0;i<a.Components.Length;i++)
        {
            var before=a.Components[i];var after=b.Components[i];
            if(ReferenceEquals(before,after))continue;
            if(before.TypeId!=after.TypeId||before.SchemaVersion!=after.SchemaVersion||!SameData(before.Data,after.Data))return false;
        }
        return true;
    }

    /// <summary>Count IDs added/removed and changed common objects; report relative draw-order changes independently.</summary>
    internal static SceneHistoryDelta Difference(ForgeSceneManifest before,ForgeSceneManifest after)
    {
        var old=before.Entities.ToDictionary(e=>e.Id);
        var next=after.Entities.ToDictionary(e=>e.Id);
        int added=0,removed=0,changed=0;
        foreach(var item in next)
        {
            if(!old.TryGetValue(item.Key,out var previous))added++;
            else if(!SameEntity(previous,item.Value))changed++;
        }
        foreach(var id in old.Keys)if(!next.ContainsKey(id))removed++;
        bool order=!before.Entities.Where(e=>next.ContainsKey(e.Id)).Select(e=>e.Id)
            .SequenceEqual(after.Entities.Where(e=>old.ContainsKey(e.Id)).Select(e=>e.Id));
        return new(added,removed,changed,order,!SameData(before.Settings,after.Settings),before.Name!=after.Name);
    }

    /// <summary>Chronological rows describe differences from the previous retained snapshot only.</summary>
    internal static SceneHistoryRow[] Build(EditHistoryReview<(ForgeSceneManifest Scene,Guid[] Selection)> history,ForgeSceneManifest? saved)
    {
        var rows=new SceneHistoryRow[history.States.Length];
        for(int i=0;i<rows.Length;i++)
        {
            var scene=history.States[i].Scene;
            rows[i]=new(i,i-history.CurrentIndex,i==history.CurrentIndex,ReferenceEquals(scene,saved),scene.Entities.Length,
                i==0?null:Difference(history.States[i-1].Scene,scene));
        }
        return rows;
    }
}

/// <summary>Review the retained timeline, then explicitly choose a past or future snapshot.</summary>
internal sealed class SceneHistoryReviewWindow:Window
{
    private readonly ListBox _list=new(){Name="SceneHistoryRows"};
    private readonly Button _move=new(){Name="SceneHistoryMove",Content=T("SceneHistoryMove"),IsEnabled=false};
    private readonly TextBlock _detail=new(){Name="SceneHistoryDetail",TextWrapping=TextWrapping.Wrap};
    private static string T(string key)=>EditorLocalization.Get(key);
    internal SceneHistoryReviewWindow(string scene,SceneHistoryRow[] rows)
    {
        Title=T("SceneHistoryTitle")+" · "+scene;Width=720;Height=550;MinWidth=500;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto,Auto"),RowSpacing=8};
        var top=new StackPanel{Spacing=5};
        top.Children.Add(new TextBlock{Text=T("SceneHistoryHelp"),TextWrapping=TextWrapping.Wrap});
        if(!rows.Any(r=>r.Saved))top.Children.Add(new TextBlock{Text=T("SceneHistorySavedOutside"),Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap});
        root.Children.Add(top);
        _list.ItemTemplate=new FuncDataTemplate<SceneHistoryRow>((row,_)=>
        {
            var panel=new StackPanel{Spacing=2,Margin=new Thickness(4)};
            if(row is null)return panel;
            panel.Children.Add(new TextBlock{Text=row.Heading,FontWeight=FontWeight.SemiBold,
                Foreground=row.Current?Brushes.Aquamarine:Brushes.White,TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(new TextBlock{Text=(row.Delta?.Label??T("SceneHistoryEarliest"))+" · "+
                EditorLocalization.Format("SceneHistoryObjectCount",row.ObjectCount),TextWrapping=TextWrapping.Wrap,FontSize=12});
            return panel;
        });
        _list.ItemsSource=rows;Grid.SetRow(_list,1);root.Children.Add(_list);
        Grid.SetRow(_detail,2);root.Children.Add(_detail);
        var close=new Button{Name="SceneHistoryCancel",Content=T("Cancel"),IsCancel=true};close.Click+=(_,_)=>Close();
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Spacing=8,Children={close,_move}};
        Grid.SetRow(actions,3);root.Children.Add(actions);Content=root;
        _list.SelectionChanged+=(_,_)=>Refresh();
        _move.Click+=(_,_)=>{if(_list.SelectedItem is SceneHistoryRow{Current:false} choice)Close(choice.Index);};
        _list.SelectedItem=rows.Single(row=>row.Current);
        Refresh();
        Opened+=(_,_)=>{if(_list.SelectedItem is { } item)_list.ScrollIntoView(item);};
    }
    private void Refresh()
    {
        var selected=_list.SelectedItem as SceneHistoryRow;
        _move.IsEnabled=selected is {Current:false};
        _detail.Text=selected is null||selected.Current?T("SceneHistoryChoose"):
            EditorLocalization.Format("SceneHistoryMoveDetail",Math.Abs(selected.Relative),
                T(selected.Relative<0?"MenuUndo":"MenuRedo"));
    }
}

public partial class MainWindow
{
    /// <summary>History review is scene-local and cannot intersect a placement, running preview, save, switch or authoring gesture.</summary>
    private bool HistoryReviewIdle()=>!_saving&&!_switching&&!_dragEntityId.HasValue&&_marquee is null&&_hierarchyDrag is null&&
        !_isPanning&&_brushStroke is null&&_eraseOperation is null&&_dockPointer is null&&_placementAsset is null&&
        _prefabPlacement is null&&!_spritePickerMode&&_runtimeService is null&&!_boundPreviewBusy&&!_bindingBusy&&!_importingSprites;

    private async void OnSceneHistoryReviewClick(object? sender,RoutedEventArgs args)
    {
        if(_currentProject is not { } project||_currentScene is not { } scene||_confirming||!HistoryReviewIdle())return;
        var selection=SelectedIds();var saved=_savedScene;string? savedRevision=_savedSceneRevision;
        var review=_history.Capture((scene,selection));
        bool ScopeValid()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
            ReferenceEquals(saved,_savedScene)&&savedRevision==_savedSceneRevision&&_history.Revision==review.Revision&&
            selection.SequenceEqual(SelectedIds())&&HistoryReviewIdle();
        _confirming=true;
        try
        {
            var rows=await Task.Run(()=>SceneHistoryReview.Build(review,saved));
            if(!ScopeValid()){SetStatus(EditorLocalization.Get("SceneHistoryChanged"),warning:true);return;}
            var choice=await new SceneHistoryReviewWindow(scene.Name,rows).ShowDialog<int?>(this);
            if(!choice.HasValue)return;
            if(!ScopeValid()||!_history.TryMoveTo((scene,selection),review.Revision,choice.Value,out var state))
            {SetStatus(EditorLocalization.Get("SceneHistoryChanged"),warning:true);return;}
            CancelSpritePlacement();
            _currentScene=state.Scene;
            if(scene.Name!=state.Scene.Name)ShowSceneChoices();
            RefreshHierarchy(selectionIds:state.Selection);
            UpdateHistoryMenu();
            SetStatus(EditorLocalization.Format("SceneHistoryMoved",Math.Abs(choice.Value-review.CurrentIndex)));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("SceneHistoryTitle"),error);}
        finally{_confirming=false;}
    }
}
