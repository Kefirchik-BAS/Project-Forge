using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private enum InspectorTransformPart { All, Position, Rotation, Scale }
    private (Guid Project, ForgeTransform2D Value)? _inspectorTransformClipboard;

    /// <summary>Use the same finite authoring limits for typed, copied and reset transforms.</summary>
    private static bool IsInspectorTransformValid(ForgeTransform2D transform) =>
        double.IsFinite(transform.PositionX) && Math.Abs(transform.PositionX) <= 10000 &&
        double.IsFinite(transform.PositionY) && Math.Abs(transform.PositionY) <= 10000 &&
        double.IsFinite(transform.RotationDegrees) && double.IsFinite(transform.ScaleX) &&
        double.IsFinite(transform.ScaleY) && transform.ScaleX is > 0 and <= 10 && transform.ScaleY is > 0 and <= 10;

    /// <summary>Merge only the chosen fields; all other authored values retain their full precision.</summary>
    private static ForgeTransform2D WithInspectorTransformPart(ForgeTransform2D current, ForgeTransform2D values, InspectorTransformPart part) => part switch
    {
        InspectorTransformPart.Position => current with { PositionX = values.PositionX, PositionY = values.PositionY },
        InspectorTransformPart.Rotation => current with { RotationDegrees = values.RotationDegrees },
        InspectorTransformPart.Scale => current with { ScaleX = values.ScaleX, ScaleY = values.ScaleY },
        _ => values
    };

    /// <summary>The pose buffer is local to the currently opened project and separate from the object clipboard.</summary>
    private void ClearInspectorTransformClipboard()
    {
        _inspectorTransformClipboard = null;
        TransformPasteButton.IsEnabled = false;
    }

    /// <summary>Keep copy available for a locked object, but disable write actions for it and groups.</summary>
    private void RefreshInspectorTransformActions(bool writable)
    {
        bool single = _currentProject is not null && _selectedEntityId is Guid id && _groupSelection.Length <= 1 &&
            _currentScene?.Entities.Any(entity => entity.Id == id) == true;
        TransformCopyButton.IsEnabled = single;
        TransformResetButton.IsEnabled = single && writable;
        TransformPasteButton.IsEnabled = single && writable && _inspectorTransformClipboard is { } copied &&
            _currentProject?.ProjectId == copied.Project;
    }

    /// <summary>Resolve the current authored object only while the scene is stable; never use a stale input selection.</summary>
    private bool TryInspectorTransformTarget(bool writable, out ForgeSceneManifest scene, out ForgeSceneEntity entity, out InspectorObjectKey identity)
    {
        scene = null!; entity = null!; identity = default;
        if (_currentScene is not { } current || _dragEntityId.HasValue || _marquee is not null ||
            _switching || _confirming || _saving || _groupSelection.Length > 1 ||
            InspectorIdentity(_selectedEntityId) is not { } key ||
            current.Entities.FirstOrDefault(e => e.Id == key.Entity) is not { } selected)
            return false;
        if (writable && ProtectedSelection()) return false;
        scene = current; entity = selected; identity = key;
        return true;
    }

    /// <summary>Copy full-precision values from the actual transform, not partially edited inspector text.</summary>
    private void OnCopyInspectorTransformClick(object? sender, RoutedEventArgs args)
    {
        if (!TryInspectorTransformTarget(false, out _, out var entity, out var identity)) return;
        var pose = ForgeSceneTransform2D.Read(entity);
        if (!IsInspectorTransformValid(pose)) { SetStatus(EditorLocalization.Get("InspectorTransformInvalid")); return; }
        _inspectorTransformClipboard = (identity.Project, pose);
        RefreshInspectorTransformActions(!_fixedObjects.Contains(entity.Id));
        SetStatus(EditorLocalization.Get("InspectorTransformCopied"));
    }

    /// <summary>Apply a single undoable partial or full pose, rechecking identity and lock at action time.</summary>
    private void ApplyInspectorTransform(InspectorObjectKey expected, ForgeTransform2D values, InspectorTransformPart part)
    {
        if (!TryInspectorTransformTarget(true, out var scene, out var entity, out var identity) || identity != expected) return;
        var current = ForgeSceneTransform2D.Read(entity);
        var next = WithInspectorTransformPart(current, values, part);
        if (!IsInspectorTransformValid(next)) { SetStatus(EditorLocalization.Get("InspectorTransformInvalid")); return; }
        if (next == current)
        {
            UpdateTransformInspector(current);
            SetStatus(EditorLocalization.Get("InspectorTransformUnchanged"));
            return;
        }
        var replacement = ForgeSceneTransform2D.Write(entity, next);
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(item => item.Id == entity.Id ? replacement : item).ToArray() };
        RefreshHierarchy(entity.Id);
        Log($"Updated 2D transform for object {entity.Id}.");
        SetStatus(EditorLocalization.Get("Transform updated. Save the project to persist the change."));
    }

    /// <summary>Build either paste or reset actions against the exact selection and a value snapshot.</summary>
    private ContextMenu? BuildInspectorTransformMenu(bool reset)
    {
        if (!TryInspectorTransformTarget(true, out _, out _, out var identity)) return null;
        ForgeTransform2D values;
        if (reset) values = ForgeTransform2D.Default;
        else if (_inspectorTransformClipboard is { } copied && copied.Project == identity.Project) values = copied.Value;
        else return null;
        var menu = new ContextMenu();
        foreach (var part in Enum.GetValues<InspectorTransformPart>())
        {
            var item = new MenuItem { Header = EditorLocalization.Get("InspectorTransformPart" + part), Tag = part };
            item.Click += (_, _) => ApplyInspectorTransform(identity, values, part);
            menu.Items.Add(item);
        }
        return menu;
    }

    /// <summary>Choose which part of the stored transform to apply to the selected object.</summary>
    private void OnPasteInspectorTransformClick(object? sender, RoutedEventArgs args)
    {
        if (BuildInspectorTransformMenu(false) is { } menu) menu.Open(TransformPasteButton);
    }

    /// <summary>Choose which part to reset to origin, zero rotation or unit scale.</summary>
    private void OnResetInspectorTransformClick(object? sender, RoutedEventArgs args)
    {
        if (BuildInspectorTransformMenu(true) is { } menu) menu.Open(TransformResetButton);
    }
}
