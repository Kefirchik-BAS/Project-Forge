using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace ProjectForge.Editor;

/// <summary>A stable object selection and a readable summary of an authored trigger.</summary>
internal sealed record SceneEventRow(Guid EntityId, string Label)
{
    public override string ToString() => Label;
}

public partial class MainWindow
{
    private static readonly string[] SceneEventActions =
        ["ZoneLog", "ZonePickup", "ZoneDanger", "ZoneFinish", "ZoneDamage", "ZoneHeal", "ZoneCheckpoint", "ZonePortal"];
    private sealed record SceneEventChoice(Guid? Entity, int Action = 0, Guid? Target = null);

    /// <summary>Describes enabled and disabled events, including invalid links and reciprocal layer filtering.</summary>
    internal static SceneEventRow[] DescribeSceneEvents(ForgeSceneManifest scene, ForgeSceneManifest[] catalog)
    {
        var playerId = ScenePlayer.Read(scene).Id;
        var player = scene.Entities.FirstOrDefault(e => e.Id == playerId);
        var playerShape = player is { Enabled: true } ? SceneBox2D.Read(player) : null;
        var rows = new List<SceneEventRow>();
        foreach (var entity in scene.Entities)
        {
            if (SceneBox2D.Read(entity) is not { IsTrigger: true } shape) continue;
            var parts = new List<string> { entity.Name, EditorLocalization.Get(SceneEventActions[shape.TriggerAction]) };
            if (shape.TriggerAction is 4 or 5) parts.Add(shape.TriggerAmount.ToString());
            if (shape.TriggerAction == 7)
            {
                var target = catalog.FirstOrDefault(level => level.SceneId == shape.TargetScene && level.SceneId != scene.SceneId);
                parts.Add(target is null ? EditorLocalization.Get("SceneEventsNoTarget") : target.Name);
            }
            if (!entity.Enabled) parts.Add(EditorLocalization.Get("SceneEventsDisabled"));
            else if (player?.Id == entity.Id) parts.Add(EditorLocalization.Get("SceneEventsSelf"));
            else if (playerShape is { } collider && !collider.CanCollide(shape))
                parts.Add(EditorLocalization.Get("SceneEventsFiltered"));
            rows.Add(new(entity.Id, string.Join(" · ", parts)));
        }
        return rows.ToArray();
    }

    /// <summary>Opens the scene event overview and offers a direct path to edit or create a trigger.</summary>
    private async void OnSceneEventsClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _dragEntityId.HasValue ||
            _switching || _confirming || _saving) return;
        try
        {
            var catalog = await _projectService.LoadSceneCatalogAsync(project, scene);
            if (!ReferenceEquals(scene, _currentScene)) return;
            var rows = DescribeSceneEvents(scene, catalog);
            var targets = catalog.Where(level => level.SceneId != scene.SceneId).ToArray();
            var dialog = new Window
            {
                Title = EditorLocalization.Get("SceneEvents") + " · " + scene.Name,
                Width = 650, Height = 530, MinWidth = 480, MinHeight = 440,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var layout = new Grid { Margin = new Thickness(18), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 12 };
            var intro = new StackPanel { Spacing = 6 };
            intro.Children.Add(new TextBlock { Text = EditorLocalization.Get("SceneEventsHelp"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            var playerId = ScenePlayer.Read(scene).Id;
            var player = scene.Entities.FirstOrDefault(e => e.Id == playerId);
            if (player is not { Enabled: true } || SceneBox2D.Read(player) is null)
                intro.Children.Add(new TextBlock
                {
                    Text = EditorLocalization.Get("SceneEventsNoPlayer"), TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    Foreground = Avalonia.Media.Brushes.Gold
                });
            layout.Children.Add(intro);
            var list = new ListBox { ItemsSource = rows, SelectedIndex = rows.Length > 0 ? 0 : -1 };
            Control body = rows.Length == 0 ? new TextBlock { Text = EditorLocalization.Get("SceneEventsEmpty") } : list;
            Grid.SetRow(body, 1);
            layout.Children.Add(body);

            var controls = new StackPanel { Spacing = 8 };
            var select = new Button { Content = EditorLocalization.Get("SceneEventSelect"), IsEnabled = list.SelectedIndex >= 0 };
            list.SelectionChanged += (_, _) => select.IsEnabled = list.SelectedItem is SceneEventRow;
            select.Click += (_, _) => { if (list.SelectedItem is SceneEventRow row) dialog.Close(new SceneEventChoice(row.EntityId)); };
            controls.Children.Add(select);
            var action = new ComboBox
            {
                ItemsSource = SceneEventActions.Select(EditorLocalization.Get).ToArray(),
                SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var target = new ComboBox
            {
                ItemsSource = targets.Select(level => level.Name + " (" + Path.GetFileName(level.SceneFilePath) + ")").ToArray(),
                SelectedIndex = targets.Length > 0 ? 0 : -1, IsVisible = false,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var add = new Button { Content = EditorLocalization.Get("SceneEventCreate") };
            void RefreshCreate()
            {
                target.IsVisible = action.SelectedIndex == 7;
                add.IsEnabled = action.SelectedIndex >= 0 && (action.SelectedIndex != 7 || target.SelectedIndex >= 0);
            }
            action.SelectionChanged += (_, _) => RefreshCreate();
            target.SelectionChanged += (_, _) => RefreshCreate();
            add.Click += (_, _) =>
            {
                if (!add.IsEnabled) return;
                Guid? destination = action.SelectedIndex == 7 ? targets[target.SelectedIndex].SceneId : null;
                dialog.Close(new SceneEventChoice(null, action.SelectedIndex, destination));
            };
            controls.Children.Add(action);
            controls.Children.Add(target);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            buttons.Children.Add(add);
            var cancel = new Button { Content = EditorLocalization.Get("Cancel") };
            cancel.Click += (_, _) => dialog.Close();
            buttons.Children.Add(cancel);
            controls.Children.Add(buttons);
            Grid.SetRow(controls, 2);
            layout.Children.Add(controls);
            dialog.Content = layout;
            var choice = await dialog.ShowDialog<SceneEventChoice?>(this);
            if (choice is null || !ReferenceEquals(scene, _currentScene)) return;
            if (choice.Entity is Guid id)
            {
                RefreshHierarchy(id);
                FocusSelection();
            }
            else CreateSceneEvent(choice.Action, choice.Target);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("SceneEvents"), error); }
    }

    /// <summary>Creates one undoable trigger at the viewport center with editable default parameters.</summary>
    private void CreateSceneEvent(int action, Guid? target)
    {
        if (_currentScene is null || action is < 0 or > 7 || (action == 7 && (target is null || target == _currentScene.SceneId))) return;
        var id = Guid.NewGuid();
        var position = new ForgeTransform2D(Math.Clamp(-_cameraOffset.X / _cameraZoom, -10000, 10000),
            Math.Clamp(-_cameraOffset.Y / _cameraZoom, -10000, 10000), 0, 1, 1);
        var entity = SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
        {
            Id = id, Name = EditorLocalization.Get(SceneEventActions[action])
        }, position), new SceneBox2D(64, 48, IsTrigger: true, TriggerAction: action, TargetScene: target));
        RememberScene();
        _currentScene = _currentScene with { Entities = _currentScene.Entities.Append(entity).ToArray() };
        RefreshHierarchy(id);
        SetStatus(EditorLocalization.Format("EntityAdded", entity.Name));
    }
}
