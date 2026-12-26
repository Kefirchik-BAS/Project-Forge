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
        PaletteMenu.Header = ShortcutLabel("PaletteTitle", b.Palette);
        FocusObjectsMenu.Header = ShortcutLabel("FocusObjectsMenu", b.FocusSelection);
        ToolTip.SetTip(FocusSceneButton, ShortcutLabel("FocusSceneTip", b.FocusScene));
        ToolTip.SetTip(FitSceneButton, ShortcutLabel("ButtonFitView", b.FitScene));
    }

    /// <summary>Keep shortcuts exact and scoped to the main editing workspace.</summary>
    private bool HandleWorkspaceShortcut(KeyEventArgs e)
    {
        if (!_layoutOpen || _currentProject is null ||
            (e.Source is Control control && control.GetSelfAndVisualAncestors().OfType<TextBox>().Any()))
            return false;
        var prefix = e.KeyModifiers switch
        {
            KeyModifiers.None => "",
            KeyModifiers.Shift => "Shift+",
            KeyModifiers.Control | KeyModifiers.Shift => "Ctrl+Shift+",
            _ => null
        };
        if (prefix is null) return false;
        var chord = prefix + e.Key;
        var b = _workspaceShortcuts.Bindings;
        if (chord == b.Palette) OnPaletteClick(this, new RoutedEventArgs());
        else if (chord == b.FocusScene) OnFocusSceneClick(this, new RoutedEventArgs());
        else if (chord == b.FitScene) OnFitViewClick(this, new RoutedEventArgs());
        else if (chord == b.FocusSelection && _currentScene is not null) FocusSelection();
        else return false;
        return true;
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
            Title = T("WorkspaceShortcuts"), Width = 560, Height = 400, MinWidth = 440, MinHeight = 340,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 10 };
        dialog.Content = new ScrollViewer { Content = body };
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
        var status = new TextBlock { Name = "ShortcutStatus", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        body.Children.Add(status);
        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        var reset = new Button { Name = "ShortcutReset", Content = T("ShortcutReset") };
        var apply = new Button { Name = "ShortcutApply", Content = T("WorkspaceProfileApply") };
        var close = new Button { Name = "ShortcutCancel", Content = T("Cancel") };
        foreach (var button in new[] { reset, apply, close })
        {
            button.Margin = new Thickness(0, 0, 8, 4);
            actions.Children.Add(button);
        }
        body.Children.Add(actions);
        string Read(ComboBox box) => (box.SelectedItem as ShortcutChoice)?.Chord ?? "";
        WorkspaceShortcutBindings Draft() => new(Read(palette), Read(focus), Read(fit), Read(selection));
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
            Refresh();
        }
        foreach (var box in new[] { palette, focus, fit, selection })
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
