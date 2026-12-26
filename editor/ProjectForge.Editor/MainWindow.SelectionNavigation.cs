using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private const int SelectionNavigationCapacity = 64;
    private readonly List<Guid[]> _selectionNavigation = [];
    private int _selectionNavigationIndex = -1;
    private bool _restoringSelectionNavigation;

    /// <summary>Remember actual selection states by UUID, independent of authored document history.</summary>
    private void RememberSelectionNavigation(ForgeSceneEntity[] entities)
    {
        if (!_restoringSelectionNavigation && _currentProject is not null && _currentScene is not null)
        {
            var selection = entities.Select(entity => entity.Id).Order().ToArray();
            if (_selectionNavigationIndex < 0 || !_selectionNavigation[_selectionNavigationIndex].SequenceEqual(selection))
            {
                if (_selectionNavigationIndex + 1 < _selectionNavigation.Count)
                    _selectionNavigation.RemoveRange(_selectionNavigationIndex + 1, _selectionNavigation.Count - _selectionNavigationIndex - 1);
                _selectionNavigation.Add(selection);
                if (_selectionNavigation.Count > SelectionNavigationCapacity) _selectionNavigation.RemoveAt(0);
                _selectionNavigationIndex = _selectionNavigation.Count - 1;
            }
        }
        RefreshSelectionNavigation();
    }

    /// <summary>Never carry selection history into a different scene or project.</summary>
    private void ClearSelectionNavigation()
    {
        _selectionNavigation.Clear();
        _selectionNavigationIndex = -1;
        RefreshSelectionNavigation();
    }

    /// <summary>Skip absent or duplicate historical targets; groups are restored only as a complete set.</summary>
    private int FindSelectionNavigation(int direction)
    {
        if (_currentProject is null || _currentScene is null || _selectionNavigationIndex < 0) return -1;
        var current = _selectionNavigation[_selectionNavigationIndex];
        var existing = _currentScene.Entities.Select(entity => entity.Id).ToHashSet();
        for (int i = _selectionNavigationIndex + direction; i >= 0 && i < _selectionNavigation.Count; i += direction)
        {
            var target = _selectionNavigation[i];
            if (!current.SequenceEqual(target) && target.All(existing.Contains)) return i;
        }
        return -1;
    }

    /// <summary>Enable the two commands only when another valid selection exists in that direction.</summary>
    private void RefreshSelectionNavigation()
    {
        if (PreviousSelectionButton is null) return;
        PreviousSelectionButton.IsEnabled = PreviousSelectionMenu.IsEnabled = FindSelectionNavigation(-1) >= 0;
        NextSelectionButton.IsEnabled = NextSelectionMenu.IsEnabled = FindSelectionNavigation(1) >= 0;
    }

    /// <summary>Navigate without modifying authored data, undo/redo stacks or the current camera.</summary>
    private void NavigateSelection(int direction)
    {
        if (_saving || _switching || _confirming || _dragEntityId.HasValue || _marquee is not null ||
            _restoringSelectionNavigation) return;
        int target = FindSelectionNavigation(direction);
        if (target < 0) return;
        CancelSpritePlacement();
        _selectionNavigationIndex = target;
        _restoringSelectionNavigation = true;
        try { RefreshHierarchy(selectionIds: _selectionNavigation[target]); }
        finally { _restoringSelectionNavigation = false; }
        RefreshSelectionNavigation();
    }

    /// <summary>Return to the previous valid selection.</summary>
    private void OnPreviousSelectionClick(object? sender, RoutedEventArgs args) => NavigateSelection(-1);

    /// <summary>Return to the next valid selection until a different selection branches history.</summary>
    private void OnNextSelectionClick(object? sender, RoutedEventArgs args) => NavigateSelection(1);
}
