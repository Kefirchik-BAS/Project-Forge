using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private readonly EditHistory<(ForgeSceneManifest Scene, Guid[] Selection)> _history = new();

    /// <summary>Stores the scene and selection before a single logical edit.</summary>
    private void RememberScene()
    {
        if (_currentScene is null) return;
        CancelSpritePlacement();
        _history.Record((_currentScene, SelectedIds()));
        UpdateHistoryMenu();
    }

    /// <summary>Synchronizes menu availability with both history stacks.</summary>
    private void UpdateHistoryMenu()
    {
        UndoMenu.IsEnabled = _history.CanUndo;
        RedoMenu.IsEnabled = _history.CanRedo;
    }

    /// <summary>Prevents edits and drag state from crossing project boundaries.</summary>
    private void ResetHistory()
    {
        CancelSpritePlacement();
        _dragEntityId = null;
        _beforeDrag = null;
        _groupSelection = [];
        _dragSelection = [];
        _history.Clear();
        UpdateHistoryMenu();
    }

    /// <summary>Restores the document, hierarchy, inspector and viewport together.</summary>
    private void MoveHistory(bool redo)
    {
        if (_currentScene is null || _dragEntityId.HasValue ||
            !(redo ? _history.CanRedo : _history.CanUndo)) return;
        CancelSpritePlacement();
        var state = _history.Move((_currentScene, SelectedIds()), redo);
        _currentScene = state.Scene;
        RefreshHierarchy(selectionIds: state.Selection);
        UpdateHistoryMenu();
        SetStatus(EditorLocalization.Get(redo ? "Redone" : "Undone"));
    }

    /// <summary>Creates a sibling with a fresh identity and a visible offset.</summary>
    private void DuplicateSelection()
    {
        if (_currentScene is null || _dragEntityId.HasValue) return;
        if (_groupSelection.Length > 1) { SetStatus(EditorLocalization.Get("GroupSingleOnly")); return; }
        var source = _currentScene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if (source is null) return;
        var transform = ForgeSceneTransform2D.Read(source);
        var copy = ForgeSceneTransform2D.Write(source with
        {
            Id = Guid.NewGuid(),
            Name = source.Name + EditorLocalization.Get("CopySuffix")
        }, transform with
        {
            PositionX = transform.PositionX + (transform.PositionX > 9976 ? -24 : 24),
            PositionY = transform.PositionY + (transform.PositionY > 9976 ? -24 : 24)
        });
        RememberScene();
        _currentScene = _currentScene with { Entities = _currentScene.Entities.Append(copy).ToArray() };
        RefreshHierarchy(copy.Id);
        SetStatus(EditorLocalization.Get("Duplicated"));
    }

    /// <summary>Dispatches scene shortcuts after text input has had priority.</summary>
    private bool HandleEditShortcut(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Z) MoveHistory(false);
        else if ((e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Y) ||
                 (e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.Z)) MoveHistory(true);
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.D) DuplicateSelection();
        else return false;
        return true;
    }

    /// <summary>Routes Edit menu commands to the same actions as keyboard shortcuts.</summary>
    private void OnEditClick(object? sender, RoutedEventArgs e)
    {
        if (sender == UndoMenu) MoveHistory(false);
        else if (sender == RedoMenu) MoveHistory(true);
        else DuplicateSelection();
    }
}
