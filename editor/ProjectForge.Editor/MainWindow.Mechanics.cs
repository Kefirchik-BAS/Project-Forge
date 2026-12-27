using Avalonia.Interactivity;
using Avalonia.Controls;
using ProjectForge.Gameplay;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private readonly MechanicFavorites _mechanicFavorites = MechanicFavorites.LoadDefault();

    private async void OnMechanicsClick(object? sender, RoutedEventArgs args) => await ShowMechanicsAsync();

    /// <summary>Browse and apply a catalog entry as one scene edit, retaining unrelated components.</summary>
    private async Task ShowMechanicsAsync()
    {
        if (_dragEntityId.HasValue || _switching || _saving || _confirming) return;
        var scene = _currentScene;
        var entity = scene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        bool Multiple() => SelectedIds().Skip(1).Any();
        bool Locked() => SelectedIds().Any(_fixedObjects.Contains);
        bool StillCurrent() => scene is not null && entity is not null && ReferenceEquals(scene, _currentScene) &&
            _selectedEntityId == entity.Id && !Multiple() && !Locked() && !_dragEntityId.HasValue && !_switching && !_saving && !_confirming;
        try
        {
            var choice = await new MechanicsWindow(scene, entity, Locked(), Multiple(), _mechanicFavorites).ShowDialog<MechanicsWindow.Selection?>(this);
            if (choice is null || !StillCurrent() || scene is null || entity is null) return;
            var preset = choice.Preset;
            var unavailable = preset.Unavailable(scene, entity, Locked(), Multiple());
            if (unavailable is not null) { SetStatus(EditorLocalization.Get(unavailable)); return; }
            if (preset.ReplacementWarning(scene, entity) is not null && !choice.ReplacementConfirmed) return;
            var updated = entity;
            var nextScene = scene;
            switch (preset.Kind)
            {
                case "player":
                    if (choice.Value is < 1 or > 10000 || !double.IsFinite(choice.Value)) throw new ArgumentOutOfRangeException();
                    var nextPlayer = new ScenePlayer(entity.Id, choice.Value);
                    if (nextPlayer == ScenePlayer.Read(scene)) return;
                    nextScene = nextPlayer.Write(scene);
                    break;
                case "playerbody":
                    var existingPlayerBody = SceneBox2D.Read(entity);
                    var adjustedPlayerBody = preset.CreatePlayerCollider(choice.Value, choice.Extra, existingPlayerBody);
                    var authoredPlayer = ScenePlayer.Read(scene);
                    var adjustedPlayer = new ScenePlayer(entity.Id, choice.Value);
                    if (existingPlayerBody == adjustedPlayerBody && authoredPlayer == adjustedPlayer) return;
                    if (existingPlayerBody != adjustedPlayerBody) updated = SceneBox2D.Write(entity, adjustedPlayerBody);
                    if (authoredPlayer != adjustedPlayer) nextScene = adjustedPlayer.Write(scene);
                    break;
                case "scripttrigger":
                case "trigger":
                    int action = (int)preset.Value;
                    if (action is 4 or 5 && (choice.Value != Math.Truncate(choice.Value) || choice.Value is < 1 or > 100))
                        throw new ArgumentOutOfRangeException();
                    var existingBox = SceneBox2D.Read(entity);
                    var box = existingBox ?? new SceneBox2D(64, 48);
                    var nextBox = box with { IsTrigger = true, Dynamic = false, Platformer = false,
                        OneWay = false, TravelX = 0, TravelY = 0, TriggerAction = action,
                        TriggerAmount = action is 4 or 5 ? (int)choice.Value : 25, TargetScene = null };
                    if (existingBox == nextBox)
                    {
                        if (preset.Kind == "scripttrigger") SetStatus(EditorLocalization.Get("PresetScriptNext"));
                        return;
                    }
                    updated = SceneBox2D.Write(entity, nextBox);
                    break;
                case "decor":
                    var behaviour = new SceneDecorBehaviour(preset.DecorMode ?? throw new InvalidOperationException(),
                        choice.Value, choice.Extra);
                    if (!behaviour.IsValid) throw new InvalidOperationException(EditorLocalization.Get("PresetInvalid"));
                    if (SceneDecorBehaviour.Read(entity) == behaviour) return;
                    updated = behaviour.Write(entity);
                    break;
                case "route":
                    if (_currentProject is not { } project || preset.Primary?.Accepts(choice.Value) != true ||
                        preset.Secondary?.Accepts(choice.Extra) != true) return;
                    var map = SceneTileMap.Read(scene);
                    var pose = ForgeSceneTransform2D.Read(entity);
                    int padding = (int)choice.Extra;
                    var previous = SceneDecorBehaviour.Read(entity);
                    var initial = previous is { Mode: "tile_route" } route
                        ? new TileNavigationCell(route.TargetCellX, route.TargetCellY)
                        : new TileNavigationCell(int.MaxValue, int.MaxValue);
                    // The picker is a draft; revalidate the exact source scene/project after it closes.
                    var goal = await new TileRoutePickerWindow(map, Path.GetDirectoryName(project.ProjectFilePath)!,
                        pose, initial, padding).ShowDialog<TileNavigationCell?>(this);
                    if (goal is not { } cell || !StillCurrent() || !ReferenceEquals(project, _currentProject)) return;
                    if (!SceneTileMap.ValidCell(map.CellSize, cell.X, cell.Y) ||
                        !SceneTileNavigation.TryAround(map, pose.PositionX, pose.PositionY, cell.X * map.CellSize,
                            cell.Y * map.CellSize, padding, out var query) ||
                        !SceneTileNavigation.TryFind(map, query, out var path, out var info) ||
                        info.Status != TileNavigationStatus.Found || path.Length < 2)
                    { SetStatus(EditorLocalization.Get("DecorTileRouteNoPath")); return; }
                    var routeBehaviour = new SceneDecorBehaviour("tile_route", choice.Value, 0,
                        cell.X, cell.Y, padding, preset.Id == "TilePatrol");
                    if (!routeBehaviour.IsValid) throw new InvalidOperationException(EditorLocalization.Get("PresetInvalid"));
                    if (previous == routeBehaviour) return;
                    updated = routeBehaviour.Write(entity);
                    break;
                case "physics":
                    var existingPhysics = SceneBox2D.Read(entity);
                    var adjustedPhysics = preset.CreateCollider(choice.Value, choice.Extra, existingPhysics);
                    if (existingPhysics == adjustedPhysics) return;
                    updated = SceneBox2D.Write(entity, adjustedPhysics);
                    break;
                case "camera":
                    if (preset.Primary?.Accepts(choice.Value) != true || preset.Secondary?.Accepts(choice.Extra) != true)
                        throw new ArgumentOutOfRangeException();
                    var camera = SceneCamera.Read(scene);
                    // Preserve the exact authored floating-point value when the displayed percentage is unchanged.
                    double zoom = camera.Target == entity.Id && choice.Value == camera.Zoom * 100 ? camera.Zoom : choice.Value / 100;
                    var nextCamera = new SceneCamera(entity.Id, zoom, camera.Profile with { HalfLife = choice.Extra });
                    if (nextCamera == camera) return;
                    nextScene = nextCamera.Write(scene);
                    break;
                case "light":
                    var existingLight = SceneLighting2D.Read(entity);
                    var light = preset.CreateLight(choice.Value, choice.Extra, existingLight);
                    if (existingLight == light) return;
                    updated = SceneLighting2D.Write(entity, light);
                    break;
                case "particles":
                    var settings = await new ParticleEmitterWindow(preset.Particles!.Value).ShowDialog<ParticleEmitterSettings?>(this);
                    if (settings is null || !StillCurrent() || SceneParticleEmitter.Read(entity) == settings) return;
                    updated = SceneParticleEmitter.Write(entity, settings);
                    break;
                default: return;
            }
            nextScene = nextScene with { Entities = nextScene.Entities.Select(e => e.Id == entity.Id ? updated : e).ToArray() };
            SceneParticleEmitter.ValidateScene(nextScene.Entities);
            SceneLighting2D.Validate(nextScene.Entities);
            RememberScene(); _currentScene = nextScene;
            RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Get(preset.Kind == "scripttrigger" ? "PresetScriptNext" : "PresetApplied"));
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or InvalidDataException or IOException or UnauthorizedAccessException)
        { SetStatus(error.Message); }
    }

    /// <summary>Open an editable scene graph focused on the selected trigger's script entry.</summary>
    private async void OnAttachVisualScriptClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene ||
            scene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId) is not { } entity ||
            _dragEntityId.HasValue || _switching || _saving || _confirming) return;
        if (HasChanges) { SetStatus(EditorLocalization.Get("GraphSaveSceneFirst")); return; }
        if (SceneBox2D.Read(entity) is not { IsTrigger: true })
        { SetStatus(EditorLocalization.Get("ScriptHelp")); return; }
        try
        {
            var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
            var catalog = await _projectService.LoadSceneCatalogAsync(project, scene);
            if (!ReferenceEquals(scene, _currentScene)) return;
            var picker = new Window { Title = EditorLocalization.Get("AttachScript"), Width = 380, Height = 190,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var panel = new StackPanel { Margin = new Avalonia.Thickness(14), Spacing = 8 };
            var choice = new ComboBox { ItemsSource = new[] { EditorLocalization.Get("ScriptCustom"),
                EditorLocalization.Get("ScriptLoot"), EditorLocalization.Get("ScriptLevel") }, SelectedIndex = 0 };
            var accept = new Button { Content = EditorLocalization.Get("GraphEditor") };
            accept.Click += (_, _) => picker.Close((int?)choice.SelectedIndex);
            panel.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptHelp"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            panel.Children.Add(choice); panel.Children.Add(accept); picker.Content = panel;
            int? recipe = await picker.ShowDialog<int?>(this);
            if (recipe is null or < 0 || !ReferenceEquals(scene, _currentScene)) return;
            var window = new GraphEditorWindow(project, scene, source, catalog, entity.Id, recipe.Value);
            if (await window.ShowDialog<bool>(this)) SetStatus(EditorLocalization.Get("GraphSaved"));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("GraphEditor"), error); }
    }
}
