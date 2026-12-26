using Avalonia.Interactivity;
using Avalonia.Controls;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Apply a catalog entry as one scene edit, retaining unrelated components.</summary>
    private async void OnMechanicsClick(object? sender, RoutedEventArgs args)
    {
        if (_dragEntityId.HasValue || _switching || _saving || _confirming) return;
        var scene = _currentScene;
        var entity = scene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        var choice = await new MechanicsWindow(entity?.Name).ShowDialog<MechanicsWindow.Selection?>(this);
        if (choice is null || scene is null || entity is null || !ReferenceEquals(scene, _currentScene) ||
            _selectedEntityId != entity.Id || _switching || _saving || _confirming || ProtectedSelection()) return;
        try
        {
            var preset = choice.Preset;
            var updated = entity;
            var nextScene = scene;
            switch (preset.Kind)
            {
                case "player":
                    if (choice.Value is < 1 or > 10000) throw new ArgumentOutOfRangeException();
                    nextScene = new ScenePlayer(entity.Id, choice.Value).Write(scene);
                    break;
                case "scripttrigger":
                case "trigger":
                    if (ScenePlayer.Read(scene).Id == entity.Id || SceneBox2D.Read(entity) is { Dynamic: true })
                        throw new InvalidOperationException(EditorLocalization.Get("PresetConflict"));
                    int action = (int)preset.Value;
                    if (action is 4 or 5 && (choice.Value != Math.Truncate(choice.Value) || choice.Value is < 1 or > 100))
                        throw new ArgumentOutOfRangeException();
                    var box = SceneBox2D.Read(entity) ?? new SceneBox2D(64, 48);
                    updated = SceneBox2D.Write(entity, box with { IsTrigger = true, Dynamic = false, Platformer = false,
                        OneWay = false, TravelX = 0, TravelY = 0, TriggerAction = action,
                        TriggerAmount = action is 4 or 5 ? (int)choice.Value : 25, TargetScene = null });
                    break;
                case "decor":
                    if (SceneBox2D.Read(entity) is not null || ScenePlayer.Read(scene).Id == entity.Id)
                        throw new InvalidOperationException(EditorLocalization.Get("PresetConflict"));
                    var behaviour = new SceneDecorBehaviour(preset.Id switch
                    { "Rotate" => "rotate", "Bob" => "bob", "Orbit" => "orbit", "Patrol" => "patrol", "Chase" => "chase", _ => "input_move" },
                        choice.Value, preset.Id is "Bob" or "Orbit" or "Patrol" or "Chase" ? choice.Extra : 0);
                    if (!behaviour.IsValid || (preset.Id is "Orbit" or "Chase") && ScenePlayer.Read(scene).Id is null)
                        throw new InvalidOperationException(EditorLocalization.Get("PresetInvalid"));
                    updated = behaviour.Write(entity);
                    break;
                case "particles":
                    var settings = await new ParticleEmitterWindow(preset.Particles!.Value).ShowDialog<ParticleEmitterSettings?>(this);
                    if (settings is null || !ReferenceEquals(scene, _currentScene) || _selectedEntityId != entity.Id) return;
                    updated = SceneParticleEmitter.Write(entity, settings);
                    break;
                default: return;
            }
            nextScene = nextScene with { Entities = nextScene.Entities.Select(e => e.Id == entity.Id ? updated : e).ToArray() };
            SceneParticleEmitter.ValidateScene(nextScene.Entities);
            RememberScene(); _currentScene = nextScene;
            RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Get(preset.Kind == "scripttrigger" ? "PresetScriptNext" : "PresetApplied"));
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or InvalidDataException)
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
