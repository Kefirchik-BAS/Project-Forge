using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

/// <summary>One explicit contextual guide command, evaluated against the current editor on every click.</summary>
internal sealed record EditorHelpContext(string Text, string ButtonText, bool Enabled, Action Navigate,
    string Command = "locate", object? Target = null);

/// <summary>Keep the same non-modal guide while a newly created starter becomes the current workspace.</summary>
internal sealed class EditorHelpWindow : Window
{
    internal Action<string>? NavigateTopic { get; set; }
    internal Action? RefreshContext { get; set; }
    internal Action? RefreshRoute { get; set; }
}

/// <summary>Contextual help for the editor's visible sections.</summary>
internal static class EditorHelp
{
    private static readonly string[] FirstProject = ["GettingStartedCreate", "GettingStartedEdit", "GettingStartedPlay", "GettingStartedLogic", "GettingStartedExport"];
    private static readonly string[] OptionalCSharp = ["GettingStartedCSharpAssign", "GettingStartedCSharpRun"];
    internal static readonly string[] Topics = [..FirstProject, ..OptionalCSharp, "HeadingInspector", "HeadingObject", "HeadingTransform", "HeadingSpriteAssets",
        "SpritePresentationHeading", "DecorHeading", "PlayerHeading", "CameraHeading", "ColliderHeader", "LightHeading",
        "ParticleHeading", "HeadingAnimation", "HeadingSettings", "MechanicsTitle", "GraphEditor", "CodeTitle"];

    /// <summary>Find the closest documented section, including controls nested in a collapsed section.</summary>
    internal static string Topic(Control control) =>
        control.Tag is string tag && Topics.Contains(tag) ? tag :
        control.GetLogicalAncestors().OfType<Expander>().Select(e => e.Tag as string)
            .FirstOrDefault(t => t is not null && Topics.Contains(t)) ?? "HeadingInspector";

    /// <summary>Show a searchable reference with keyboard-accessible topic selection.</summary>
    internal static EditorHelpWindow Create(string? initial, Func<string, EditorHelpContext?>? context = null,
        Func<string, StarterGuideText?>? routeDescription = null)
    {
        var window = new EditorHelpWindow { Title = EditorLocalization.Get("HelpTitle"), Width = 740, Height = 490,
            MinWidth = 480, MinHeight = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var grid = new Grid { Margin = new Thickness(12), ColumnDefinitions = new ColumnDefinitions("205,*"),
            RowDefinitions = new RowDefinitions("*,Auto"), ColumnSpacing = 12, RowSpacing = 10 };
        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8 };
        var search = new TextBox { Name = "EditorHelpSearch", PlaceholderText = EditorLocalization.Get("HelpSearch") };
        var list = new ListBox { Name = "EditorHelpTopics" };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        left.Children.Add(search); Grid.SetRow(list, 1); left.Children.Add(list); grid.Children.Add(left);
        var title = new TextBlock { Name = "EditorHelpTopicTitle", FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var description = new SelectableTextBlock { Name = "EditorHelpDescription", TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
        var contextText = new TextBlock { Name = "EditorHelpContextText", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSkyBlue };
        var contextAction = new Button { Name = "EditorHelpContextAction", HorizontalAlignment = HorizontalAlignment.Stretch };
        var contextPanel = new Border { Name = "EditorHelpContext", Background = new SolidColorBrush(Color.Parse("#2A3144")),
            CornerRadius = new CornerRadius(5), Padding = new Thickness(8), IsVisible = false,
            Child = new StackPanel { Spacing = 6, Children = { contextText, contextAction } } };
        // Reserve a gutter so an overlay scrollbar cannot obscure the selectable instructions.
        var right = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 12, 0), Children = { title, contextPanel, description } };
        var scroll = new ScrollViewer { Name = "EditorHelpScroll", Content = right,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Grid.SetColumn(scroll, 1); grid.Children.Add(scroll);
        var previous = new Button { Name = "EditorHelpPrevious", Content = EditorLocalization.Get("HelpPrevious") };
        var next = new Button { Name = "EditorHelpNext", Content = EditorLocalization.Get("HelpNext") };
        var close = new Button { Name = "EditorHelpClose", Content = EditorLocalization.Get("HelpClose"), IsCancel = true };
        var progress = new TextBlock { Name = "EditorHelpProgress", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        footer.Children.Add(progress);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { previous, next, close } };
        Grid.SetColumn(buttons, 1); footer.Children.Add(buttons);
        Grid.SetRow(footer, 1); Grid.SetColumnSpan(footer, 2); grid.Children.Add(footer);

        // A smaller window retains room for the actual instructions, not just the index.
        window.SizeChanged += (_, e) => grid.ColumnDefinitions[0].Width = new GridLength(e.NewSize.Width < 600 ? 152 : 205);
        string[] filtered = [];
        string? selected = initial;
        void Filter()
        {
            var terms = (search.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            filtered = Topics.Where(t => terms.All(term =>
                EditorLocalization.Get(t).Contains(term, StringComparison.OrdinalIgnoreCase) ||
                EditorLocalization.DialogContains(t, term) ||
                (routeDescription?.Invoke(t) ?? new StarterGuideText("Help" + t)).Matches(term))).ToArray();
            string? keep = selected;
            list.ItemsSource = filtered;
            list.SelectedIndex = filtered.Length == 0 ? -1 : Math.Max(0, Array.IndexOf(filtered, keep ?? ""));
            RefreshTopic();
        }
        // Walk within one route only. Keep search results scoped to the current filter.
        string[] Route(string key) => FirstProject.Contains(key) ? FirstProject : OptionalCSharp.Contains(key) ? OptionalCSharp : [];
        void Navigate(int delta)
        {
            if (list.SelectedItem is not string key) return;
            var route = Route(key);
            int i = Array.IndexOf(route, key) + delta;
            if (i >= 0 && i < route.Length && filtered.Contains(route[i]))
            {
                list.SelectedItem = route[i];
                list.ScrollIntoView(route[i]);
            }
        }
        string? displayedTopic = null;
        EditorHelpContext? displayedContext = null;
        void RefreshContext()
        {
            displayedTopic = list.SelectedItem as string;
            var current = displayedTopic is string key ? context?.Invoke(key) : null;
            displayedContext = current;
            contextPanel.IsVisible = current is not null;
            contextText.Text = current?.Text ?? "";
            contextAction.Content = current?.ButtonText ?? "";
            contextAction.IsEnabled = current?.Enabled == true;
        }
        // Re-evaluate the exact displayed command/target, not just the current enabled state.
        // In particular a stale Stop button must never become a Run action on the same click.
        contextAction.Click += (_, _) =>
        {
            if (list.SelectedItem is string key && key == displayedTopic &&
                displayedContext is { Enabled: true } shown && context?.Invoke(key) is { Enabled: true } current &&
                shown.Command == current.Command && ReferenceEquals(shown.Target, current.Target))
                current.Navigate();
            RefreshContext();
        };
        void RefreshTopic()
        {
            RefreshContext();
            if (list.SelectedItem is not string key)
            {
                title.Text = EditorLocalization.Get("HelpNoResults");
                description.Text = progress.Text = "";
                previous.IsEnabled = next.IsEnabled = false;
                scroll.Offset = default;
                return;
            }
            selected = key;
            title.Text = EditorLocalization.Get(key);
            description.Text = (routeDescription?.Invoke(key) ?? new StarterGuideText("Help" + key)).Text;
            scroll.Offset = default;
            var route = Route(key);
            int i = Array.IndexOf(route, key);
            progress.Text = i < 0 ? "" : EditorLocalization.Format(
                ReferenceEquals(route, FirstProject) ? "HelpStepProgress" : "HelpCSharpProgress", i + 1, route.Length);
            previous.IsEnabled = i > 0 && filtered.Contains(route[i - 1]);
            next.IsEnabled = i >= 0 && i + 1 < route.Length && filtered.Contains(route[i + 1]);
        }
        list.SelectionChanged += (_, _) => RefreshTopic();
        // Present localized titles while retaining stable topic identifiers.
        void LocalizeList() => list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((key, _) =>
            new TextBlock { Text = key is null ? "" : EditorLocalization.Get(key), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 6, 0) });
        LocalizeList();
        // Non-modal guide can be open while the owner switches language. Refresh on reactivation.
        window.Activated += (_, _) =>
        {
            string localizedTitle = EditorLocalization.Get("HelpTitle");
            if (window.Title == localizedTitle) { RefreshContext(); return; }
            window.Title = localizedTitle;
            search.PlaceholderText = EditorLocalization.Get("HelpSearch");
            previous.Content = EditorLocalization.Get("HelpPrevious");
            next.Content = EditorLocalization.Get("HelpNext");
            close.Content = EditorLocalization.Get("HelpClose");
            LocalizeList();
            Filter();
        };
        search.TextChanged += (_, _) => Filter();
        previous.Click += (_, _) => Navigate(-1);
        next.Click += (_, _) => Navigate(1);
        close.Click += (_, _) => window.Close();
        window.NavigateTopic = key =>
        {
            selected = key;
            search.Text = "";
            Filter();
            if (filtered.Contains(key)) list.ScrollIntoView(key);
        };
        window.RefreshContext = RefreshContext;
        window.RefreshRoute = Filter;
        Filter(); window.Content = grid; return window;
    }
}

public partial class MainWindow
{
    private readonly HashSet<Control> _automaticHints = [];

    /// <summary>Add short hints to inspector controls that have no authored tooltip.</summary>
    private void RefreshInspectorHints()
    {
        foreach (var control in InspectorScrollViewer.GetLogicalDescendants().OfType<Control>())
        {
            if (control is not (Button or TextBox or ComboBox or CheckBox) || control.Tag is string) continue;
            if (!_automaticHints.Contains(control) && ToolTip.GetTip(control) is not null) continue;
            string topic = EditorHelp.Topic(control);
            string label = control is Button { Content: string text } ? text + " · " : "";
            ToolTip.SetTip(control, label + EditorLocalization.Get("Help" + topic));
            _automaticHints.Add(control);
        }
    }

    private readonly HashSet<Control> _editorHints = [];

    /// <summary>Supply localized hints for editor controls without a dedicated help message.</summary>
    private void RefreshEditorHints()
    {
        foreach (var control in this.GetLogicalDescendants().OfType<Control>())
        {
            if (control is not (Button or TextBox or ComboBox or CheckBox or Slider)) continue;
            if (!_editorHints.Contains(control) && ToolTip.GetTip(control) is not null) continue;
            string? label = control switch
            {
                Button { Content: string value } => value,
                TextBox box => box.PlaceholderText,
                _ => null
            };
            label ??= Avalonia.Automation.AutomationProperties.GetName(control);
            if (string.IsNullOrWhiteSpace(label)) continue;
            ToolTip.SetTip(control, EditorLocalization.Format("HintControl", label));
            _editorHints.Add(control);
        }
    }

    private EditorHelpWindow? _firstProjectGuide;
    private sealed record FirstProjectGuideScope(Guid ProjectId, string ProjectPath, Guid SceneId, string ScenePath,
        StarterGuideRoute Route, Guid? TargetId, StarterGuideBranchScene[]? BranchScenes = null);
    private FirstProjectGuideScope? _firstProjectScope;
    private bool _starterGuideMapPending;

    /// <summary>Creation uses the same guarded project switch; a cancelled or failed creation cannot start a route.</summary>
    private async Task<ForgeProjectManifest?> OpenCreatedProjectAsync(Func<Task<ForgeProjectManifest>> load, string? starterId, DialogueLabCopy? dialogue = null)
    {
        var created = await SwitchAsync(load);
        if (created is not null && StarterGuideRoute.Create(starterId, dialogue) is { } route)
        {
            // The project is already successfully open; a help-window failure must not report creation failure.
            try { await BeginStarterGuideAsync(created, route); }
            catch (Exception error) { Log($"First-project guide: {error.Message}"); }
        }
        return created;
    }

    /// <summary>Bind only the freshly created starter and its exact original exercise object.</summary>
    private async Task BeginStarterGuideAsync(ForgeProjectManifest created, StarterGuideRoute route)
    {
        if (_currentProject is not { } project || project.ProjectId != created.ProjectId ||
            project.ProjectFilePath != created.ProjectFilePath || _currentScene is not { } scene) return;

        Guid? target = route.ResolveTarget(scene);
        if (route.Asset is not null && target is null) return;
        StarterGuideBranchScene[]? branchScenes = null;
        if (route.IsBranchExpedition)
        {
            // The fresh graph itself supplies choice 1/2 destination UUIDs. Never infer them from display names.
            var rows = _sceneRows.ToArray();
            var graph = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) || graph is null) return;
            branchScenes = route.ResolveBranchScenes(scene, graph.Document, rows);
            if (branchScenes is null) return;
        }
        _firstProjectScope = new(project.ProjectId, project.ProjectFilePath, scene.SceneId, scene.SceneFilePath, route, target, branchScenes);
        ShowFirstProjectGuide("GettingStartedEdit");
    }

    /// <summary>Discard the transient route on a successful replacement/close; never attach it to a reopened project by name.</summary>
    private void ClearStarterGuide()
    {
        _firstProjectScope = null;
        _firstProjectGuide?.RefreshRoute?.Invoke();
    }

    /// <summary>Resolve the live object by exact project, scene and UUID; do not silently select a replacement.</summary>
    private bool StarterGuideMatchesScene() => _firstProjectScope is { } scope && _currentProject is { } project &&
        project.ProjectId == scope.ProjectId && project.ProjectFilePath == scope.ProjectPath &&
        _currentScene is { } scene && scene.SceneId == scope.SceneId && scene.SceneFilePath == scope.ScenePath;

    /// <summary>Only the original starter object, even if its name or position has changed.</summary>
    private ForgeSceneEntity? StarterGuideTarget() => StarterGuideMatchesScene()
        ? _currentScene!.Entities.FirstOrDefault(entity => entity.Id == _firstProjectScope!.TargetId) : null;

    /// <summary>Refresh guide state at real authoring/runtime transitions, never from the frame clock.</summary>
    private void RefreshFirstProjectGuideContext() => _firstProjectGuide?.RefreshContext?.Invoke();

    /// <summary>Guided commands respect the ordinary authoring UI, including active placement and C# review.</summary>
    private bool CanUseStarterGuideCommand() => StarterGuideMatchesScene() && CanFindSceneObject() &&
        _hierarchyDrag is null && !_brushMode && !_stampMode && !_boundPreviewBusy && !_bindingBusy;

    /// <summary>Match the original preview launch scene, not an unrelated diagnostic or another scene.</summary>
    private bool StarterGuideOwnsPreview() => _firstProjectScope is { } scope && StarterGuideMatchesScene() &&
        _runtimeService is not null && _runtimeLaunchScene is { } launch &&
        launch.SceneId == scope.SceneId && launch.SceneFilePath == scope.ScenePath;

    /// <summary>Run or stop exactly the same normal command as the toolbar, with no automatic save or consent.</summary>
    private void RunStarterGuidePreview()
    {
        if (CanUseStarterGuideCommand() && _runtimeService is null && RunPreviewButton.IsEnabled)
            OnRunClick(this, new RoutedEventArgs());
    }

    private void StopStarterGuidePreview()
    {
        if (CanUseStarterGuideCommand() && StarterGuideOwnsPreview() && StopRuntimeButton.IsEnabled)
            OnStopClick(this, new RoutedEventArgs());
    }

    /// <summary>Only open the ordinary reviewed export flow; never save or export a project automatically.</summary>
    private void OpenStarterGuideExport()
    {
        if (CanUseStarterGuideCommand() && _runtimeService is null && !HasChanges)
            OnExportGame(this, new RoutedEventArgs());
    }

    /// <summary>Show real current preview status or an honest reason to stop/save first.</summary>
    private EditorHelpContext StarterGuidePlayOrExport(string topic)
    {
        bool play = topic == "GettingStartedPlay";
        bool sameScene = StarterGuideMatchesScene();
        string caption = sameScene ? EditorLocalization.Format("HelpQuestCurrentScene", _currentProject!.Name, _currentScene!.Name) :
            EditorLocalization.Get("HelpQuestWrongScene");
        if (play && StarterGuideOwnsPreview())
        {
            string state = EditorLocalization.Get(_runtimePaused ? "HelpQuestPreviewPaused" :
                _firstProjectScope!.Route.IsQuest ? "HelpQuestPreviewRunning" : "HelpStarterPreviewRunning");
            return new(caption + "\n" + state, EditorLocalization.Get("HelpQuestStopPreview"),
                CanUseStarterGuideCommand() && StopRuntimeButton.IsEnabled, StopStarterGuidePreview, "stop", _runtimeService);
        }

        string action = EditorLocalization.Get(play ? "HelpQuestRunPreview" : "HelpQuestOpenExport");
        bool idle = CanUseStarterGuideCommand() && _runtimeService is null;
        bool enabled = idle && (play ? RunPreviewButton.IsEnabled : !HasChanges);
        string detail = !sameScene ? "" : EditorLocalization.Get(
            !idle ? "HelpQuestActionBusy" :
            play ? HasChanges ? "HelpQuestPlayDirty" : "HelpQuestPlayClean" :
                HasChanges ? "HelpQuestExportDirty" : "HelpQuestExportClean");
        return new(caption + (detail.Length > 0 ? "\n" + detail : ""), action, enabled,
            play ? RunStarterGuidePreview : OpenStarterGuideExport, play ? "run" : "export", _currentScene);
    }

    /// <summary>Respect current editor protections, gestures and runtime state. No unhide, unlock, write or simulation is implicit.</summary>
    private bool CanNavigateStarterGuide(ForgeSceneEntity? sample) => sample is not null &&
        CanUseStarterGuideCommand() && _runtimeService is null &&
        !_hiddenObjects.Contains(sample.Id) && !_fixedObjects.Contains(sample.Id);

    /// <summary>Show real context in the edit step and existing selection navigation, not a fictional completion checklist.</summary>
    private EditorHelpContext? StarterGuideContext(string topic)
    {
        if (_firstProjectScope is null) return null;
        if (topic is "GettingStartedPlay" or "GettingStartedExport") return StarterGuidePlayOrExport(topic);
        if (topic == "GettingStartedLogic" && _firstProjectScope.BranchScenes is { Length: 2 } scenes)
        {
            // Label this as the original authored mapping; the ordinary map reads the current graph again.
            var scope = _firstProjectScope;
            string description = EditorLocalization.Get("HelpStarterBranchSceneSnapshot") + "\n" +
                string.Join("\n", scenes.Select(s => $"{s.Choice} → {s.Name} ({s.File})\n{s.Id:D}"));
            if (!StarterGuideMatchesScene()) description += "\n" + EditorLocalization.Get("HelpQuestWrongScene");
            return new(description, EditorLocalization.Get("SceneConnections"),
                !_starterGuideMapPending && CanUseStarterGuideCommand() && _runtimeService is null,
                OpenStarterGuideConnections, "scene-links", scope);
        }
        if (topic != "GettingStartedEdit" || _firstProjectScope.Route.Asset is null) return null;
        var sample = StarterGuideTarget();
        bool quest = _firstProjectScope.Route.IsQuest;
        string text = sample is null ? EditorLocalization.Get(quest ? "HelpQuestContextMissing" : "HelpStarterTargetMissing") :
            EditorLocalization.Format(quest ? "HelpQuestContext" : "HelpStarterTarget", _currentProject!.Name, _currentScene!.Name, sample.Name,
                sample.Id, ForgeSceneTransform2D.Read(sample).PositionX, ForgeSceneTransform2D.Read(sample).PositionY);
        if (sample is not null && !CanNavigateStarterGuide(sample))
            text += "\n" + EditorLocalization.Get("HelpQuestContextBlocked");
        return new(text, EditorLocalization.Get(quest ? "HelpQuestContextLocate" : "HelpStarterTargetLocate"),
            CanNavigateStarterGuide(sample), NavigateStarterGuide, Target: _firstProjectScope);
    }

    /// <summary>Open the ordinary live scene connection map once; only explicit choices inside it navigate.</summary>
    private async void OpenStarterGuideConnections()
    {
        if (_starterGuideMapPending || _firstProjectScope?.BranchScenes is not { Length: 2 } ||
            !CanUseStarterGuideCommand() || _runtimeService is not null) return;
        _starterGuideMapPending = true;
        RefreshFirstProjectGuideContext();
        try { await ShowSceneConnectionsAsync(); }
        finally { _starterGuideMapPending = false; RefreshFirstProjectGuideContext(); }
    }

    /// <summary>Explicit UUID navigation only. Leave object values, project files and undo history unmodified.</summary>
    private void NavigateStarterGuide()
    {
        var sample = StarterGuideTarget();
        if (!CanNavigateStarterGuide(sample)) return;
        RefreshHierarchy(sample!.Id);
        FocusSelection();
        Activate();
        SetStatus(EditorLocalization.Get(_firstProjectScope!.Route.IsQuest ? "HelpQuestContextLocated" : "HelpStarterTargetLocated"));
    }

    /// <summary>Keep one local guide open beside the launcher or scene while the user follows its steps.</summary>
    private void ShowFirstProjectGuide(string? topic = null)
    {
        if (_firstProjectGuide is { IsVisible: true } existing)
        {
            if (topic is not null) existing.NavigateTopic?.Invoke(topic);
            existing.Activate();
            return;
        }
        var guide = EditorHelp.Create(topic ?? (StarterGuideMatchesScene() ? "GettingStartedEdit" : "GettingStartedCreate"),
            StarterGuideContext, key => _firstProjectScope?.Route.Description(key));
        _firstProjectGuide = guide;
        guide.Closed += (_, _) => { if (ReferenceEquals(_firstProjectGuide, guide)) _firstProjectGuide = null; };
        guide.Show(this);
    }

    /// <summary>Open the current contextual route or the ordinary first-project reference.</summary>
    private void OnFirstProjectHelpClick(object? sender, RoutedEventArgs args) => ShowFirstProjectGuide();

    /// <summary>Open the reference at the selected inspector section.</summary>
    private async void OnInspectorHelpClick(object? sender, RoutedEventArgs args)
    {
        string? topic = (sender as Control)?.Tag as string;
        await EditorHelp.Create(topic).ShowDialog(this);
    }
}
