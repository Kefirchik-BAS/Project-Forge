using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private readonly WorkspaceShortcuts _workspaceShortcuts = WorkspaceShortcuts.LoadDefault();

    /// <summary>Display the actual binding rather than the historical default.</summary>
    private static string ShortcutLabel(string key, string chord) =>
        EditorLocalization.Get(key) + (chord.Length == 0 ? "" : "    " + chord);

    /// <summary>Refresh all shortcut hints after changing language or the local map.</summary>
    private void RefreshWorkspaceShortcutLabels()
    {
        var b = _workspaceShortcuts.Bindings;
        ResourceDockMenu.Header = ShortcutLabel("DockToggle", b.ResourceDock);
        ResourceLocateMenu.Header = ShortcutLabel("DockLocate", b.LocateResource);
        ToolTip.SetTip(ResourceTabButton, ShortcutLabel("DockToggle", b.ResourceDock));
        ToolTip.SetTip(LocateResourceButton, ShortcutLabel("DockLocateHelp", b.LocateResource));
        ToolTip.SetTip(WorkspaceMechanicsTool, ShortcutLabel("MechanicsHelp", b.Mechanics));
        ToolTip.SetTip(WorkspaceGraphTool, ShortcutLabel("HintGraph", b.Logic));
        ToolTip.SetTip(WorkspaceCodeTool, ShortcutLabel("CodeHelp", b.Script));
        ToolTip.SetTip(WorkspaceHudTool, ShortcutLabel("HintHud", b.Hud));
        ToolTip.SetTip(WorkspaceMaterialsTool, ShortcutLabel("MaterialHelp", b.Materials));
        PaletteMenu.Header = ShortcutLabel("PaletteTitle", b.Palette);
        FocusObjectsMenu.Header = ShortcutLabel("FocusObjectsMenu", b.FocusSelection);
        ToolTip.SetTip(FocusSceneButton, ShortcutLabel("FocusSceneTip", b.FocusScene));
        ToolTip.SetTip(FitSceneButton, ShortcutLabel("ButtonFitView", b.FitScene));
        PreviousSelectionMenu.Header = ShortcutLabel("PreviousSelection", b.PreviousSelection);
        NextSelectionMenu.Header = ShortcutLabel("NextSelection", b.NextSelection);
        ToolTip.SetTip(PreviousSelectionButton, ShortcutLabel("PreviousSelection", b.PreviousSelection));
        ToolTip.SetTip(NextSelectionButton, ShortcutLabel("NextSelection", b.NextSelection));
    }

    /// <summary>Keep shortcuts exact and scoped to the main editing workspace.</summary>
    private bool HandleWorkspaceShortcut(KeyEventArgs e)
    {
        if (!_layoutOpen || _currentProject is null ||
            (e.Source is Control control && control.GetSelfAndVisualAncestors().OfType<TextBox>().Any()))
            return false;
        var chord = WorkspaceChord(e);
        if (chord is null) return false;
        var b = _workspaceShortcuts.Bindings;
        if (chord == b.Palette) OnPaletteClick(this, new RoutedEventArgs());
        else if (chord == b.FocusScene) OnFocusSceneClick(this, new RoutedEventArgs());
        else if (chord == b.FitScene) OnFitViewClick(this, new RoutedEventArgs());
        else if (chord == b.FocusSelection && _currentScene is not null) FocusSelection();
        else if (chord == b.ResourceDock) OnToggleResourceDock(this, new RoutedEventArgs());
        else if (chord == b.LocateResource) OnLocateResource(this, new RoutedEventArgs());
        else if (chord == b.Mechanics && CanUseResources()) OnMechanicsClick(this, new RoutedEventArgs());
        else if (chord == b.Logic && CanUseResources()) OnSceneGraphClick(this, new RoutedEventArgs());
        else if (chord == b.Script && CanUseResources()) OnCodeEditorClick(this, new RoutedEventArgs());
        else if (chord == b.Hud && CanUseResources()) OnSceneHudClick(this, new RoutedEventArgs());
        else if (chord == b.Materials && CanUseResources()) OnMaterialsClick(this, new RoutedEventArgs());
        else return false;
        return true;
    }

    /// <summary>Normalize supported chords exactly; unrelated modifier combinations are ignored.</summary>
    private static string? WorkspaceChord(KeyEventArgs e)
    {
        var prefix = e.KeyModifiers switch
        {
            KeyModifiers.None => "",
            KeyModifiers.Shift => "Shift+",
            KeyModifiers.Alt => "Alt+",
            KeyModifiers.Control => "Ctrl+",
            KeyModifiers.Control | KeyModifiers.Alt => "Ctrl+Alt+",
            KeyModifiers.Control | KeyModifiers.Shift => "Ctrl+Shift+",
            _ => null
        };
        return prefix is null ? null : prefix + e.Key;
    }

    /// <summary>Receive selection-navigation and any reassigned Alt/arrow chords before default menu navigation.</summary>
    private void OnSelectionNavigationKeyDown(object? sender, KeyEventArgs e)
    {
        if (_workspaceSideDrag is not null)
        {
            if (e.Key == Key.Escape) CancelWorkspaceSideDrag();
            e.Handled = true;
            return;
        }
        if (_hierarchyDrag is not null)
        {
            if (e.Key == Key.Escape) CancelHierarchyDrag();
            e.Handled = true;
            return;
        }
        if (_dockPointer is not null)
        {
            if (e.Key == Key.Escape) EndResourceDrag();
            e.Handled = true;
            return;
        }
        if (_resourceDock is { IsKeyboardFocusWithin: true } &&
            (e.Key == Key.Escape || (e.KeyModifiers.HasFlag(KeyModifiers.Control) &&
                WorkspaceChord(e) == _workspaceShortcuts.Bindings.ResourceDock)) &&
            !_resourceDock.GetVisualDescendants().OfType<ComboBox>().Any(c => c.IsDropDownOpen))
        {
            SetResourceTab(false);
            e.Handled = true;
            return;
        }
        if (!_layoutOpen || _currentProject is null || !IsEnabled || _saving || _switching || _confirming ||
            _dragEntityId.HasValue || _marquee is not null ||
            (e.Source is Control control && control.GetSelfAndVisualAncestors().Any(c => c is TextBox or ComboBox or Menu or MenuItem)))
            return;
        var chord = WorkspaceChord(e);
        var b = _workspaceShortcuts.Bindings;
        if (chord == b.PreviousSelection) NavigateSelection(-1);
        else if (chord == b.NextSelection) NavigateSelection(1);
        else if (chord == b.ResourceDock) OnToggleResourceDock(this, new RoutedEventArgs());
        else if (chord == b.LocateResource) OnLocateResource(this, new RoutedEventArgs());
        else if (e.KeyModifiers != KeyModifiers.Alt || !HandleWorkspaceShortcut(e)) return;
        e.Handled = true;
    }

    /// <summary>Open the local keyboard preferences; no project data is edited.</summary>
    private async void OnWorkspaceShortcutsClick(object? sender, RoutedEventArgs args) =>
        await BuildWorkspaceShortcutsDialog().ShowDialog(this);

    private sealed record ShortcutChoice(string Chord, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>Build a staged, conflict-checked keyboard dialog with apply, defaults and cancel.</summary>
    private Window BuildWorkspaceShortcutsDialog()
    {
        string T(string key) => EditorLocalization.Get(key);
        var dialog = new Window
        {
            Title = T("WorkspaceShortcuts"), Width = 570, Height = 620, MinWidth = 440, MinHeight = 340,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 10 };
        var gridRoot = new Grid { RowDefinitions = new("*,Auto,Auto") };
        dialog.Content = gridRoot;
        gridRoot.Children.Add(new ScrollViewer { Content = body });
        body.Children.Add(new TextBlock { Text = T("WorkspaceShortcutsHint"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var choices = WorkspaceShortcutBindings.Choices.Select(c =>
            new ShortcutChoice(c, c.Length == 0 ? T("ShortcutDisabled") : c)).ToArray();
        ComboBox Add(string name, string label)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,190"), ColumnSpacing = 10 };
            grid.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            var box = new ComboBox { Name = name, ItemsSource = choices, HorizontalAlignment = HorizontalAlignment.Stretch };
            Avalonia.Automation.AutomationProperties.SetName(box, label);
            Grid.SetColumn(box, 1);
            grid.Children.Add(box);
            body.Children.Add(grid);
            return box;
        }
        var palette = Add("ShortcutPalette", T("PaletteTitle"));
        var focus = Add("ShortcutFocusScene", T("FocusSceneTip"));
        var fit = Add("ShortcutFitScene", T("ButtonFitView"));
        var selection = Add("ShortcutFocusSelection", T("FocusObjectsMenu"));
        var previous = Add("ShortcutPreviousSelection", T("PreviousSelection"));
        var next = Add("ShortcutNextSelection", T("NextSelection"));
        body.Children.Add(new Separator());
        var dock = Add("ShortcutResourceDock", T("DockToggle"));
        var locate = Add("ShortcutLocateResource", T("DockLocate"));
        var mechanics = Add("ShortcutMechanics", T("MechanicsTitle"));
        var logic = Add("ShortcutLogic", T("GraphEditor"));
        var script = Add("ShortcutScript", T("CodeTitle"));
        var hud = Add("ShortcutHud", T("HudEditor"));
        var materials = Add("ShortcutMaterials", T("MaterialsTitle"));
        var status = new TextBlock { Name = "ShortcutStatus", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        status.Margin = new Thickness(14, 2);
        Grid.SetRow(status, 1);
        gridRoot.Children.Add(status);
        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        var reset = new Button { Name = "ShortcutReset", Content = T("ShortcutReset") };
        var apply = new Button { Name = "ShortcutApply", Content = T("WorkspaceProfileApply") };
        var close = new Button { Name = "ShortcutCancel", Content = T("Cancel") };
        foreach (var button in new[] { reset, apply, close })
        {
            button.Margin = new Thickness(0, 0, 8, 4);
            actions.Children.Add(button);
        }
        actions.Margin = new Thickness(14, 6);
        Grid.SetRow(actions, 2);
        gridRoot.Children.Add(actions);
        string Read(ComboBox box) => (box.SelectedItem as ShortcutChoice)?.Chord ?? "";
        WorkspaceShortcutBindings Draft() => new(Read(palette), Read(focus), Read(fit), Read(selection), Read(previous), Read(next),
            Read(dock), Read(locate), Read(mechanics), Read(logic), Read(script), Read(hud), Read(materials));
        void Refresh()
        {
            apply.IsEnabled = Draft().IsValid();
            status.Text = apply.IsEnabled ? "" : T("ShortcutConflict");
        }
        void Populate(WorkspaceShortcutBindings b)
        {
            palette.SelectedItem = choices.Single(c => c.Chord == b.Palette);
            focus.SelectedItem = choices.Single(c => c.Chord == b.FocusScene);
            fit.SelectedItem = choices.Single(c => c.Chord == b.FitScene);
            selection.SelectedItem = choices.Single(c => c.Chord == b.FocusSelection);
            previous.SelectedItem = choices.Single(c => c.Chord == b.PreviousSelection);
            next.SelectedItem = choices.Single(c => c.Chord == b.NextSelection);
            dock.SelectedItem = choices.Single(c => c.Chord == b.ResourceDock);
            locate.SelectedItem = choices.Single(c => c.Chord == b.LocateResource);
            mechanics.SelectedItem = choices.Single(c => c.Chord == b.Mechanics);
            logic.SelectedItem = choices.Single(c => c.Chord == b.Logic);
            script.SelectedItem = choices.Single(c => c.Chord == b.Script);
            hud.SelectedItem = choices.Single(c => c.Chord == b.Hud);
            materials.SelectedItem = choices.Single(c => c.Chord == b.Materials);
            Refresh();
        }
        foreach (var box in new[] { palette, focus, fit, selection, previous, next, dock, locate, mechanics, logic, script, hud, materials })
            box.SelectionChanged += (_, _) => Refresh();
        reset.Click += (_, _) => Populate(new());
        close.Click += (_, _) => dialog.Close();
        apply.Click += (_, _) =>
        {
            if (!_workspaceShortcuts.TryApply(Draft())) { Refresh(); return; }
            var saved = _workspaceShortcuts.TrySave();
            RefreshWorkspaceShortcutLabels();
            SetStatus(T(saved ? "ShortcutSaved" : "ShortcutSaveFailed"));
            dialog.Close();
        };
        Populate(_workspaceShortcuts.Bindings);
        return dialog;
    }
}
