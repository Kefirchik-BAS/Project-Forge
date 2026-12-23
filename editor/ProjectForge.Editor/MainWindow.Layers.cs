using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>The hierarchy shows the frontmost sprite first, the scene stores it last.</summary>
    private void UpdateLayerButtons(Guid? id)
    {
        var items = _currentScene?.Entities ?? [];
        int index = Array.FindIndex(items, item => item.Id == id);
        RaiseLayer.IsEnabled = ToFront.IsEnabled = index >= 0 && index < items.Length - 1;
        LowerLayer.IsEnabled = ToBack.IsEnabled = index > 0;
    }

    /// <summary>Moves one selected object without changing its UUID, parent or components.</summary>
    private void OnLayerClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null || _selectedEntityId is null || _dragEntityId.HasValue) return;
        var items = _currentScene.Entities.ToList();
        int index = items.FindIndex(item => item.Id == _selectedEntityId);
        if (index < 0) return;
        int target = sender == ToFront ? items.Count - 1 : sender == ToBack ? 0 :
            sender == RaiseLayer ? index + 1 : index - 1;
        if (target < 0 || target >= items.Count || index == target) return;
        var selected = items[index];
        items.RemoveAt(index);
        items.Insert(target, selected);
        RememberScene();
        _currentScene = _currentScene with { Entities = items.ToArray() };
        RefreshHierarchy(selected.Id);
        SceneHierarchyList.ScrollIntoView(selected);
    }
}
