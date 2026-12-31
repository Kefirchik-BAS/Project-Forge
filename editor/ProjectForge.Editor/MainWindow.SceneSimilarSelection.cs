using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Apply reviewed identities only while the scene, selection and protections are unchanged.</summary>
    private async void OnComponentQueryClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets() || _currentScene is not {} scene || _currentProject is not {} project)return;
        var selection=SelectedIds();
        var hidden=_hiddenObjects.ToHashSet();
        var locked=_fixedObjects.ToHashSet();
        Guid[]? result;
        _confirming=true;
        try
        {
            result=await new SceneComponentQueryWindow(scene,selection,hidden,locked).ShowDialog<Guid[]?>(this);
        }
        catch(Exception error){ReportError(EditorLocalization.Get("ComponentQueryTitle"),error);return;}
        finally{_confirming=false;}
        if(result is null)return;
        if(!CanUseSceneSelectionSets() || !ReferenceEquals(project,_currentProject) || !ReferenceEquals(scene,_currentScene) ||
            !SelectedIds().SequenceEqual(selection) || !_hiddenObjects.SetEquals(hidden) || !_fixedObjects.SetEquals(locked))
        {SetStatus(EditorLocalization.Get("SimilarSceneStale"),warning:true);return;}
        RefreshHierarchy(selectionIds:result);
        SetStatus(EditorLocalization.Format("ComponentQueryDone",result.Length));
    }

    /// <summary>Selection review is navigation only, but must not interrupt another gesture or modal.</summary>
    private bool CanSelectSimilarSceneObjects() => CanUseSceneSelectionSets() &&
        _currentScene is { } scene && SelectedIds() is [var id] &&
        scene.Entities.FirstOrDefault(e=>e.Id==id) is { } source &&
        HasSimilarityCriterion(source);

    /// <summary>A transform-only empty object is not a useful similarity reference.</summary>
    private static bool HasSimilarityCriterion(ForgeSceneEntity source) =>
        source.Components.Any(c=>!string.IsNullOrEmpty(c.TypeId) && c.TypeId!="forge.transform2d");

    /// <summary>Show availability with the ordinary inspector selection, without scanning scene matches.</summary>
    private void RefreshSimilarSceneSelectionMenu(ForgeSceneEntity[] selected)
    {
        if(SceneSimilarSelectionMenu is not null)
            SceneSimilarSelectionMenu.IsEnabled=selected is [var source] && HasSimilarityCriterion(source);
    }

    /// <summary>Apply exactly the reviewed live UUID set after checking project, scene, source and protections again.</summary>
    private async void OnSceneSimilarSelectionClick(object? sender,RoutedEventArgs args)
    {
        if(!CanSelectSimilarSceneObjects() || _currentProject is not {} project || _currentScene is not {} scene ||
            SelectedIds() is not [var id])return;
        var source=scene.Entities.Single(e=>e.Id==id);
        var hidden=_hiddenObjects.ToHashSet();var locked=_fixedObjects.ToHashSet();
        SimilarSceneChoice? choice;
        _confirming=true;
        try{choice=await new SceneSimilarSelectionWindow(scene,source,hidden,locked).ShowDialog<SimilarSceneChoice?>(this);}
        catch(Exception error){ReportError(EditorLocalization.Get("SimilarSceneTitle"),error);return;}
        finally{_confirming=false;}
        if(choice is null)return;
        if(!CanSelectSimilarSceneObjects() || !ReferenceEquals(project,_currentProject) ||
            !ReferenceEquals(scene,_currentScene) || !SelectedIds().SequenceEqual(new[]{id}) ||
            !_hiddenObjects.SetEquals(hidden) || !_fixedObjects.SetEquals(locked) ||
            !SceneSimilarSelectionWindow.Criteria(source).Contains(choice.Criterion) ||
            !SceneSimilarSelectionWindow.Match(scene,choice.Criterion,choice.ExcludeProtected,hidden,locked).SequenceEqual(choice.Ids))
        {SetStatus(EditorLocalization.Get("SimilarSceneStale"),warning:true);return;}
        RefreshHierarchy(selectionIds:choice.Ids);
        SetStatus(EditorLocalization.Format("SimilarSceneDone",choice.Ids.Length));
    }
}
