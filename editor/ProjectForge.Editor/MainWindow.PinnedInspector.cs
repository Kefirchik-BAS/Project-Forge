using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed record PinIdentity(Guid Project, string ProjectPath, Guid Scene, Guid Entity);
    private sealed record PinDisplay(ForgeSceneEntity? Entity, ForgeMaterial[] Library, string LocaleMarker, bool Hidden, bool Locked);
    private PinIdentity? _inspectorPin;
    private PinDisplay? _pinDisplay;
    private string _pinLastName = "";

    /// <summary>Pin an authored object by UUID in its exact project and scene; normal selection still drives the regular inspector.</summary>
    private void OnPinCurrentInspectorClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene ||
            _selectedEntityId is not Guid id || _groupSelection.Length > 1 || !CanUsePinnedActions() ||
            scene.Entities.FirstOrDefault(e => e.Id == id) is not { } entity) return;
        _inspectorPin = new(project.ProjectId, project.ProjectFilePath, scene.SceneId, id);
        _pinLastName = entity.Name; _pinDisplay = null;
        RefreshPinnedInspector();
    }

    /// <summary>Keep view-only navigation independent of scene history; don't act during another editor operation.</summary>
    private bool CanUsePinnedActions() => !_saving && !_switching && !_confirming &&
        !_dragEntityId.HasValue && _marquee is null;

    /// <summary>A pinned identity belongs to one open project path and scene UUID, not to an object name or index.</summary>
    private bool PinInCurrentScope(PinIdentity pin) => _currentProject is { } project && _currentScene is { } scene &&
        project.ProjectId == pin.Project && string.Equals(project.ProjectFilePath, pin.ProjectPath, StringComparison.Ordinal) &&
        scene.SceneId == pin.Scene;

    /// <summary>Clear both the pin and its cached display when explicitly cleared or a project is replaced.</summary>
    private void ClearPinnedInspector()
    {
        _inspectorPin = null; _pinDisplay = null; _pinLastName = "";
        RefreshPinnedInspector();
    }

    /// <summary>Unpin without modifying the current inspector selection, scene or undo stack.</summary>
    private void OnClearPinnedInspectorClick(object? sender, RoutedEventArgs args) => ClearPinnedInspector();

    /// <summary>Explicitly return to the exact pinned object, even if a different object or text filter is selected.</summary>
    private void OnFindPinnedInspectorClick(object? sender, RoutedEventArgs args)
    {
        if (_inspectorPin is not { } pin || !PinInCurrentScope(pin) || !CanUsePinnedActions() ||
            _currentScene!.Entities.All(e => e.Id != pin.Entity)) return;
        RefreshHierarchy(pin.Entity);
        FocusSelection();
    }

    /// <summary>Resolve the pin and its lock independently of the current selection before editing.</summary>
    private bool TryPinnedEditTarget(out ForgeProjectManifest project, out ForgeSceneManifest scene, out ForgeSceneEntity entity)
    {
        project = null!; scene = null!; entity = null!;
        if (_inspectorPin is not { } pin || !PinInCurrentScope(pin) || !CanUsePinnedActions() ||
            _fixedObjects.Contains(pin.Entity) || _currentScene!.Entities.FirstOrDefault(e => e.Id == pin.Entity) is not { } target) return false;
        project = _currentProject!; scene = _currentScene!; entity = target;
        return true;
    }

    /// <summary>Use the shared expression dialog for just the pinned object; the selected object remains the normal inspector target.</summary>
    private async void OnEditPinnedInspectorClick(object? sender, RoutedEventArgs args)
    {
        if (!TryPinnedEditTarget(out var project, out var scene, out var entity)) return;
        var pin = _inspectorPin;
        var target = new GroupTransformTarget(entity.Id, entity.Name, ForgeSceneTransform2D.Read(entity));
        Dictionary<Guid, ForgeTransform2D>? changes;
        _confirming = true;
        try { changes = await new GroupTransformWindow([target], pinned: true).ShowDialog<Dictionary<Guid, ForgeTransform2D>?>(this); }
        catch (Exception error) { ReportError(EditorLocalization.Get("PinnedTransformTitle"), error); return; }
        finally { _confirming = false; }
        if (changes is null) return;
        if (_inspectorPin != pin || !TryPinnedEditTarget(out var currentProject, out var currentScene, out var current) ||
            !ReferenceEquals(project, currentProject) || !ReferenceEquals(scene, currentScene) || current.Id != entity.Id ||
            changes.Any(pair => pair.Key != entity.Id || !InspectorTransformRules.IsValid(pair.Value)))
        {
            SetStatus(EditorLocalization.Get("PinnedStale")); return;
        }
        if (!changes.TryGetValue(entity.Id, out var pose)) { SetStatus(EditorLocalization.Get("InspectorTransformUnchanged")); return; }
        var selection = SelectedIds();
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(e => e.Id == entity.Id ? ForgeSceneTransform2D.Write(e, pose) : e).ToArray() };
        RefreshHierarchy(preserveFilter: true, selectionIds: selection);
        SetStatus(EditorLocalization.Format("PinnedTransformApplied", entity.Name));
    }

    /// <summary>Edit only the pinned UUID via the shared validated appearance plan, independently of selection.</summary>
    private async void OnEditPinnedAppearanceClick(object? sender, RoutedEventArgs args)
    {
        if (!TryPinnedEditTarget(out var project, out var scene, out var entity)) return;
        var pin = _inspectorPin;
        Dictionary<Guid, ForgeSceneEntity>? changes;
        _confirming = true;
        try { changes = await new GroupAppearanceWindow([entity], pinned: true).ShowDialog<Dictionary<Guid, ForgeSceneEntity>?>(this); }
        catch (Exception error) { ReportError(EditorLocalization.Get("PinnedAppearanceTitle"), error); return; }
        finally { _confirming = false; }
        if (changes is null) return;
        if (_inspectorPin != pin || !TryPinnedEditTarget(out var currentProject, out var currentScene, out var current) ||
            !ReferenceEquals(project, currentProject) || !ReferenceEquals(scene, currentScene) ||
            !ReferenceEquals(entity, current) || changes.Any(pair => pair.Key != entity.Id || pair.Value.Id != pair.Key))
        {
            SetStatus(EditorLocalization.Get("PinnedAppearanceStale")); return;
        }
        if (!changes.TryGetValue(entity.Id, out var updated)) { SetStatus(EditorLocalization.Get("GroupAppearanceUnchanged")); return; }
        var selection = SelectedIds();
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(e => e.Id == entity.Id ? updated : e).ToArray() };
        RefreshHierarchy(preserveFilter: true, selectionIds: selection);
        SetStatus(EditorLocalization.Format("PinnedAppearanceApplied", entity.Name));
    }

    /// <summary>Refresh the pinned summary only when its immutable authored data, material library, editor flags or language change.</summary>
    private void RefreshPinnedInspector()
    {
        if (PinCurrentInspectorButton is null) return;
        if (_inspectorPin is { } old && !PinInCurrentScope(old))
        {
            _inspectorPin = null; _pinDisplay = null; _pinLastName = "";
        }
        bool canPin = _currentProject is not null && _currentScene is not null && _selectedEntityId is Guid current &&
            _groupSelection.Length <= 1 && current != _inspectorPin?.Entity;
        PinCurrentInspectorButton.IsEnabled = PinCurrentInspectorMenu.IsEnabled = canPin;
        bool pinned = _inspectorPin is not null;
        PinnedInspectorPanel.IsVisible = ClearPinnedInspectorMenu.IsEnabled = pinned;
        if (_inspectorPin is not { } pin)
        {
            FindPinnedInspectorButton.IsEnabled = FindPinnedInspectorMenu.IsEnabled =
                EditPinnedInspectorButton.IsEnabled = EditPinnedInspectorMenu.IsEnabled =
                EditPinnedAppearanceButton.IsEnabled = EditPinnedAppearanceMenu.IsEnabled = false;
            return;
        }
        var entity = _currentScene!.Entities.FirstOrDefault(e => e.Id == pin.Entity);
        bool hidden = _hiddenObjects.Contains(pin.Entity), locked = _fixedObjects.Contains(pin.Entity);
        FindPinnedInspectorButton.IsEnabled = FindPinnedInspectorMenu.IsEnabled = entity is not null;
        EditPinnedInspectorButton.IsEnabled = EditPinnedInspectorMenu.IsEnabled =
            EditPinnedAppearanceButton.IsEnabled = EditPinnedAppearanceMenu.IsEnabled = entity is not null && !locked;
        var library = _currentProject!.Materials;
        string locale = EditorLocalization.Get("PinnedInspectorHeading");
        if (_pinDisplay is { } previous && ReferenceEquals(previous.Entity, entity) && ReferenceEquals(previous.Library, library) &&
            previous.LocaleMarker == locale && previous.Hidden == hidden && previous.Locked == locked) return;
        _pinDisplay = new(entity, library, locale, hidden, locked);
        PinnedInspectorId.Text = pin.Entity.ToString("D");
        if (entity is null)
        {
            PinnedInspectorName.Text = _pinLastName;
            PinnedInspectorDetails.Text = EditorLocalization.Get("PinnedInspectorMissing");
            return;
        }
        _pinLastName = entity.Name; PinnedInspectorName.Text = entity.Name;
        PinnedInspectorDetails.Text = PinnedDetails(entity, library, hidden, locked);
    }

    /// <summary>Show authoritative values, not draft input or runtime state, without creating any components.</summary>
    private static string PinnedDetails(ForgeSceneEntity entity, ForgeMaterial[] library, bool hidden, bool locked)
    {
        string T(string key) => EditorLocalization.Get(key);
        string F(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        var pose = ForgeSceneTransform2D.Read(entity);
        var appearance = SceneSpritePresentation.Read(entity) ?? SceneSpritePresentation.Default;
        var materialId = SceneMaterials.Read(entity);
        var material = library.FirstOrDefault(m => m.Id == materialId);
        string materialName = material?.Name ?? (materialId.HasValue ? materialId.Value.ToString("D") : T("MaterialUnassigned"));
        var collider = SceneBox2D.Read(entity);
        string colliderInfo = collider is { } box ? EditorLocalization.Format("PinnedCollider",
            T(box.Mask is null ? "BoxShape" : "MaskShape"), F(box.Width), F(box.Height), box.Layer,
            Convert.ToString(box.CollidesWith, 2).PadLeft(8, '0'),
            T(box.Dynamic ? "PinnedBodyDynamic" : box.IsTrigger ? "PinnedBodyTrigger" : box.Moving ? "PinnedBodyMoving" : box.OneWay ? "PinnedBodyOneWay" : "PinnedBodyStatic"))
            : T("NoCollider");
        return string.Join("\n", new[]
        {
            EditorLocalization.Format("PinnedState", T(entity.Enabled ? "GroupAppearanceOn" : "GroupAppearanceOff"),
                T(hidden ? "PinnedHidden" : "PinnedVisible"), T(locked ? "PinnedLocked" : "PinnedUnlocked")),
            EditorLocalization.Format("PinnedPose", F(pose.PositionX), F(pose.PositionY), F(pose.RotationDegrees), F(pose.ScaleX), F(pose.ScaleY)),
            EditorLocalization.Format("PinnedAppearance", appearance.TintRgb.ToString("X6", CultureInfo.InvariantCulture),
                appearance.OpacityPercent, appearance.RenderLayer, materialName),
            EditorLocalization.Format("PinnedAppearanceDetails", appearance.ParallaxXPercent, appearance.ParallaxYPercent, appearance.SortOffsetY,
                T(appearance.MirrorX ? "GroupAppearanceOn" : "GroupAppearanceOff"),
                T(appearance.MirrorY ? "GroupAppearanceOn" : "GroupAppearanceOff"),
                T(appearance.BlendMode == 0 ? "SpriteBlendNormal" : "SpriteBlendAdditive")),
            EditorLocalization.Format("PinnedSprite", ForgeSceneSprite2D.ReadAssetPath(entity) ?? T("NoSpriteAssigned")),
            colliderInfo
        });
    }
}
