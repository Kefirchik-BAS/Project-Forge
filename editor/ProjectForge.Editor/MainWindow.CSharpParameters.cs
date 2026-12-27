using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using System.Collections.Frozen;
using System.Globalization;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Edit only the selected binding's immutable authoring inputs as one undoable scene change.</summary>
    private async void OnEditCSharpParametersClick(object? sender, RoutedEventArgs args)
    {
        if (_bindingBusy || _boundPreviewBusy || _runtimeService is not null || _currentProject is not { } project ||
            _currentScene is not { } scene || SelectedIds().Length != 1 || _selectedEntityId is not Guid id ||
            scene.Entities.FirstOrDefault(e => e.Id == id) is not { } entity || _fixedObjects.Contains(id) ||
            _dragEntityId.HasValue || _switching || _saving || _confirming ||
            !SceneCSharpBehaviour.Eligible(scene, entity) || SceneCSharpBehaviour.Read(entity) is not { } original) return;
        _bindingBusy = true; _confirming = true;
        try
        {
            var decision = await new CSharpParametersWindow(original).ShowDialog<CSharpParametersWindow.Decision?>(this);
            if (decision is null || !ReferenceEquals(_currentProject, project) || !ReferenceEquals(_currentScene, scene) ||
                _selectedEntityId != id || SelectedIds().Length != 1 || _fixedObjects.Contains(id) ||
                _dragEntityId.HasValue || _switching || _saving || _runtimeService is not null) return;
            var updated = original with { Parameters = decision.Values };
            if (SceneCSharpBehaviour.Equivalent(original, updated)) return;
            var replacement = SceneCSharpBehaviour.Write(entity, updated);
            RememberScene();
            _currentScene = scene with { Entities = scene.Entities.Select(e => e.Id == id ? replacement : e).ToArray() };
            RefreshHierarchy(id);
            SetStatus(EditorLocalization.Get("BoundParametersApplied"));
        }
        finally { _confirming = false; _bindingBusy = false; }
    }
}

/// <summary>Local parameter draft; accepts only a bounded set of unique named Int32 values, no expressions or source.</summary>
internal sealed class CSharpParametersWindow : Window
{
    internal sealed record Decision(FrozenDictionary<string, int>? Values);

    internal CSharpParametersWindow(SceneCSharpBehaviour binding)
    {
        Title = EditorLocalization.Get("BoundParametersEdit"); Width = 560; Height = 410; MinWidth = 390; MinHeight = 310;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 10 };
        var detail = new StackPanel { Spacing = 6, Children = {
            new TextBlock { Text = binding.ClassName, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = EditorLocalization.Get("BoundParametersHelp"), TextWrapping = TextWrapping.Wrap }
        }};
        grid.Children.Add(detail);
        var editor = new TextBox { Name = "BoundParameterValues", AcceptsReturn = true, MaxLength = 1200,
            Text = binding.Parameters is null ? "" : string.Join("\n", binding.Parameters.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => p.Key + "=" + p.Value.ToString(CultureInfo.InvariantCulture))),
            PlaceholderText = "Speed=120", FontFamily = FontFamily.Parse("monospace"), VerticalAlignment = VerticalAlignment.Stretch };
        Grid.SetRow(editor, 1); grid.Children.Add(editor);
        var apply = new Button { Name = "BoundParametersApply", Content = EditorLocalization.Get("BoundParametersApply") };
        var cancel = new Button { Name = "BoundParametersCancel", Content = EditorLocalization.Get("Cancel") };
        var error = new TextBlock { Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap };
        var actions = new StackPanel { Spacing = 6, Children = { error, new StackPanel { Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { apply, cancel } } } };
        Grid.SetRow(actions, 2); grid.Children.Add(actions); Content = grid;
        void Validate()
        {
            apply.IsEnabled = SceneCSharpBehaviour.TryParseParameters(editor.Text ?? "", out _);
            error.Text = apply.IsEnabled ? "" : EditorLocalization.Get("BoundParametersInvalid");
        }
        editor.TextChanged += (_, _) => Validate();
        apply.Click += (_, _) => { if (SceneCSharpBehaviour.TryParseParameters(editor.Text ?? "", out var values)) Close(new Decision(values)); };
        cancel.Click += (_, _) => Close(null);
        Validate();
    }
}
