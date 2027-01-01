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
        CancelHierarchyDrag();
        CancelSpritePlacement();
        _dragEntityId = null;
        _beforeDrag = null;
        ReplaceGroupSelection([]);
        _dragSelection = [];
        _hiddenObjects.Clear();
        _fixedObjects.Clear();
        _collapsedHierarchyParents.Clear();
        _hierarchyTreeTemplate = null;
        _history.Clear();
        ClearSelectionNavigation();
        UpdateHistoryMenu();
    }

    /// <summary>Restores the document, hierarchy, inspector and viewport together.</summary>
    private void MoveHistory(bool redo)
    {
        if (_currentScene is null || _dragEntityId.HasValue ||
            !(redo ? _history.CanRedo : _history.CanUndo)) return;
        CancelSpritePlacement();
        var state = _history.Move((_currentScene, SelectedIds()), redo);
        var renamed = _currentScene.Name != state.Scene.Name;
        _currentScene = state.Scene;
        if (renamed) ShowSceneChoices();
        RefreshHierarchy(selectionIds: state.Selection);
        UpdateHistoryMenu();
        SetStatus(EditorLocalization.Get(redo ? "Redone" : "Undone"));
    }

    /// <summary>Selects matching rows without exposing objects hidden by the current search.</summary>
    private void SelectVisibleObjects()
    {
        if (_currentScene is null || _dragEntityId.HasValue) return;
        CancelSpritePlacement();
        RefreshHierarchy(preserveFilter: true, selectionIds: _currentScene.Entities.Select(e => e.Id).ToArray());
    }

    /// <summary>Chooses one offset for the whole selection, reversing near the positive edge.</summary>
    private static double CopyOffset(double min, double max)
    {
        var right = Math.Max(0, 10000 - max);
        var left = Math.Max(0, min + 10000);
        return right >= 24 || right >= left ? Math.Min(24, right) : -Math.Min(24, left);
    }

    /// <summary>Copies in layer order and remaps only parents inside the copied set.</summary>
    private static ForgeSceneEntity[] CopyObjects(ForgeSceneEntity[] sources, (double X, double Y)? translation = null, bool preserveEncounterOutput = false)
    {
        var ids = sources.ToDictionary(e => e.Id, _ => Guid.NewGuid());
        var transforms = sources.Select(e => ForgeSceneTransform2D.Read(e)).ToArray();
        var dx = CopyOffset(transforms.Min(t => t.PositionX), transforms.Max(t => t.PositionX));
        var dy = CopyOffset(transforms.Min(t => t.PositionY), transforms.Max(t => t.PositionY));
        if (translation.HasValue) (dx, dy) = translation.Value;
        return sources.Select((source, i) =>
        {
            var copy=SceneDistanceJoint2D.RemapCopy(ForgeSceneTransform2D.Write(source with
            {
                Id = ids[source.Id],
                ParentId = source.ParentId is Guid parent && ids.TryGetValue(parent, out var mapped)
                    ? mapped : source.ParentId,
                Name = translation.HasValue ? source.Name : source.Name + EditorLocalization.Get("CopySuffix")
            }, GroupTranslation(transforms[i], dx, dy)), ids);
            return preserveEncounterOutput?copy:EncounterCopyPolicy.IndependentCopy(copy);
        }).ToArray();
    }

    /// <summary>Records the whole duplicate operation as one undoable edit.</summary>
    private void DuplicateSelection()
    {
        if (_currentScene is null || _dragEntityId.HasValue) return;
        var ids = SelectedIds().ToHashSet();
        var sources = _currentScene.Entities.Where(e => ids.Contains(e.Id)).ToArray();
        if (sources.Length == 0) return;
        var copies = CopyObjects(sources);
        RememberScene();
        _currentScene = _currentScene with { Entities = _currentScene.Entities.Concat(copies).ToArray() };
        RefreshHierarchy(selectionIds: copies.Select(e => e.Id).ToArray());
        var message=copies.Length==1?EditorLocalization.Get("Duplicated"):EditorLocalization.Format("GroupCopied",copies.Length);
        if(sources.Any(e=>e.PrefabInstance is null&&EncounterCopyPolicy.HasOutput(e)))message+=" "+EditorLocalization.Get("EncounterCopyOutputCleared");
        SetStatus(message);
    }

    /// <summary>Aligns object origins on the first selected layer or evenly spaces them along one axis.</summary>
    private void OnArrangeClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is null || _dragEntityId.HasValue) return;
        if (ProtectedSelection()) return;
        var alongX = sender == ArrangeColumn || sender == SpaceX;
        var distribute = sender == SpaceX || sender == SpaceY;
        var selection = SelectedIds();
        var ids = selection.ToHashSet();
        var items = _currentScene.Entities.Where(e => ids.Contains(e.Id))
            .Select(e => (e.Id, T: ForgeSceneTransform2D.Read(e))).ToArray();
        if (items.Length < (distribute ? 3 : 2))
        {
            SetStatus(EditorLocalization.Get(distribute ? "SpaceMinimum" : "AlignMinimum"));
            return;
        }
        var ordered = items.OrderBy(i => alongX ? i.T.PositionX : i.T.PositionY).ToArray();
        var targets = new Dictionary<Guid, ForgeTransform2D>();
        for (var i = 0; i < ordered.Length; i++)
        {
            var (id, t) = ordered[i];
            if (distribute && (i == 0 || i == ordered.Length - 1)) continue;
            var a = ordered[0].T;
            var b = ordered[^1].T;
            var fraction = (double)i / (ordered.Length - 1);
            var position = alongX
                ? (distribute ? a.PositionX + (b.PositionX - a.PositionX) * fraction : items[0].T.PositionX)
                : (distribute ? a.PositionY + (b.PositionY - a.PositionY) * fraction : items[0].T.PositionY);
            var next = alongX ? t with { PositionX = position } : t with { PositionY = position };
            if (next != t) targets.Add(id, next);
        }
        if (targets.Count == 0) return;
        RememberScene();
        _currentScene = _currentScene with { Entities = _currentScene.Entities.Select(e =>
            targets.TryGetValue(e.Id, out var t) ? ForgeSceneTransform2D.Write(e, t) : e).ToArray() };
        RefreshHierarchy(selectionIds: selection);
        SetStatus(EditorLocalization.Get("Arranged"));
    }

    /// <summary>Dispatches scene shortcuts after text input has had priority.</summary>
    private bool HandleEditShortcut(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Z) MoveHistory(false);
        else if ((e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Y) ||
                 (e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.Z)) MoveHistory(true);
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.D) DuplicateSelection();
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.A) SelectVisibleObjects();
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.C) CopySelection(false);
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.X) CopySelection(true);
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.V) PasteSelection(false);
        else if (e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.V) PasteSelection(true);
        else return false;
        return true;
    }

    /// <summary>Routes Edit menu commands to the same actions as keyboard shortcuts.</summary>
    private void OnStudioHistoryClick(object? sender, RoutedEventArgs e)
    {
        // Forward the same authored history operation and guards as the menu and keyboard.
        if (sender == StudioUndo && UndoMenu.IsEnabled) MoveHistory(false);
        else if (sender == StudioRedo && RedoMenu.IsEnabled) MoveHistory(true);
    }

    private void OnEditClick(object? sender, RoutedEventArgs e)
    {
        if (sender == UndoMenu) MoveHistory(false);
        else if (sender == RedoMenu) MoveHistory(true);
        else if (sender == SelectVisibleMenu) SelectVisibleObjects();
        else DuplicateSelection();
    }
}
