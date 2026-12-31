using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Reversible scene archive manager. A move happens only on an explicit button press.</summary>
internal sealed class SceneArchiveWindow : Window
{
    private sealed record ArchiveRow(Guid Id, string Label, bool Protected);
    private readonly ProjectService _service;
    private readonly ForgeProjectManifest _project;
    private readonly ForgeSceneManifest _active;
    private readonly ListBox _live;
    private readonly ListBox _archive;
    private readonly TextBlock _status;
    private readonly Button _move;
    private readonly Button _restore;
    private readonly Button _close;
    private bool _busy;
    private bool _changed;

    internal SceneArchiveWindow(ProjectService service, ForgeProjectManifest project, ForgeSceneManifest active,
        ForgeSceneManifest[] live, ForgeSceneManifest[] archived)
    {
        (_service, _project, _active) = (service, project, active);
        Title = EditorLocalization.Get("SceneArchive");
        Width = 900; Height = 560; MinWidth = 620; MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var layout = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"), RowSpacing = 10 };
        layout.Children.Add(StudioAssetCatalog.Surface(new TextBlock { Text = EditorLocalization.Get("SceneArchiveHelp"), TextWrapping = TextWrapping.Wrap }));
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*"), ColumnSpacing = 5 };
        columns.ColumnDefinitions[0].MinWidth=220;columns.ColumnDefinitions[2].MinWidth=220;
        Grid.SetRow(columns, 1); layout.Children.Add(columns);
        StudioDialog.Divider(columns,1,0,"SceneArchiveDivider");
        _live = CreateList("LiveScenes");
        _archive = CreateList("ArchivedScenes");
        AddPanel(0, "SceneArchiveLive", _live);
        AddPanel(2, "SceneArchiveStored", _archive);
        _status = new TextBlock { Name = "ArchiveStatus", TextWrapping = TextWrapping.Wrap };
        var statusPanel=StudioAssetCatalog.Surface(_status);Grid.SetRow(statusPanel, 2); layout.Children.Add(statusPanel);
        _move = new Button { Name = "ArchiveScene", Content = EditorLocalization.Get("SceneArchiveMove") };
        _restore = new Button { Name = "RestoreScene", Content = EditorLocalization.Get("SceneArchiveRestore") };
        _close = new Button { Content = EditorLocalization.Get("InspectClose") };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _move, _restore, _close } };
        Grid.SetRow(buttons, 3); layout.Children.Add(buttons);
        _live.SelectionChanged += (_, _) => UpdateButtons();
        _archive.SelectionChanged += (_, _) => UpdateButtons();
        _move.Click += async (_, _) => await MoveAsync(false);
        _restore.Click += async (_, _) => await MoveAsync(true);
        _close.Click += (_, _) => { if (!_busy) Close(_changed); };
        Closing += (_, args) => { if (_busy) args.Cancel = true; };
        Content = layout;
        SetRows(live, archived);

        // Each list uses a simple wrapping item, so long project names remain readable.
        ListBox CreateList(string name) => new()
        {
            Name = name,
            ItemTemplate = new FuncDataTemplate<ArchiveRow>((row, _) => new StackPanel
            { Spacing=2, Margin=new Thickness(2), Children={
                new TextBlock{Text=row?.Label,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=row?.Id.ToString("D"),FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap}
            } })
        };
        void AddPanel(int column, string title, ListBox list)
        {
            var panel = StudioDialog.Section(EditorLocalization.Get(title), list);
            Grid.SetColumn(panel, column); columns.Children.Add(panel);
        }
    }

    /// <summary>Update live and archived rows while clearly labelling protected live scenes.</summary>
    private void SetRows(ForgeSceneManifest[] live, ForgeSceneManifest[] archived)
    {
        _live.ItemsSource = live.Select(scene =>
        {
            string file = Path.GetFileName(scene.SceneFilePath);
            bool protect = scene.SceneId == _project.DefaultScene || scene.SceneId == _active.SceneId ||
                file.Equals("Main.forgeScene", StringComparison.OrdinalIgnoreCase);
            return new ArchiveRow(scene.SceneId, scene.Name + " (" + file + ")" +
                (protect ? " · " + EditorLocalization.Get("SceneArchiveProtectedLabel") : ""), protect);
        }).ToArray();
        _archive.ItemsSource = archived.Select(scene => new ArchiveRow(scene.SceneId,
            scene.Name + " (" + Path.GetFileName(scene.SceneFilePath) + ")", false)).ToArray();
        _live.SelectedIndex = -1;
        _archive.SelectedIndex = -1;
        UpdateButtons();
    }

    /// <summary>Never allow archive of an open, default or reserved Main scene.</summary>
    private void UpdateButtons()
    {
        _move.IsEnabled = !_busy && _live.SelectedItem is ArchiveRow { Protected: false };
        _restore.IsEnabled = !_busy && _archive.SelectedItem is ArchiveRow;
        _close.IsEnabled = !_busy;
        _live.IsEnabled = _archive.IsEnabled = !_busy;
    }

    /// <summary>Run the service validation and refresh both lists after a successful reversible move.</summary>
    private async Task MoveAsync(bool restore)
    {
        if (_busy || (restore ? _archive.SelectedItem : _live.SelectedItem) is not ArchiveRow row ||
            !restore && row.Protected) return;
        _busy = true; UpdateButtons();
        _status.Foreground = Brushes.LightGray;
        _status.Text = EditorLocalization.Get("SceneArchiveChecking");
        try
        {
            if (restore) await _service.RestoreArchivedSceneAsync(_project, _active, row.Id);
            else await _service.ArchiveSceneAsync(_project, _active, row.Id);
            _changed = true;
            SetRows(await _service.LoadSceneCatalogAsync(_project, _active), await _service.ReadArchivedSceneCatalogAsync(_project));
            _status.Text = EditorLocalization.Get(restore ? "SceneArchiveRestored" : "SceneArchiveMoved");
        }
        catch (Exception error)
        {
            _status.Foreground = Brushes.Gold;
            _status.Text = error.Message;
        }
        finally { _busy = false; UpdateButtons(); }
    }
}

public partial class MainWindow
{
    /// <summary>Open archive management without changing or saving the current scene snapshot.</summary>
    private async void OnSceneArchiveClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } active || _saving || _switching ||
            _confirming || _dragEntityId.HasValue || _runtimeService is not null) return;
        _switching = true;
        try
        {
            var live = await _projectService.LoadSceneCatalogAsync(project, active);
            var archived = await _projectService.ReadArchivedSceneCatalogAsync(project);
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(active, _currentScene)) return;
            var dialog = new SceneArchiveWindow(_projectService, project, active, live, archived);
            await dialog.ShowDialog<bool>(this);
            await RefreshSceneListAsync();
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("SceneArchiveFailed"), error); }
        finally { _switching = false; }
    }
}
