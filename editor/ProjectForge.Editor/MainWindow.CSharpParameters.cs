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

/// <summary>Local parameter table; only explicit application of unique, bounded Int32 inputs can change a scene.</summary>
internal sealed class CSharpParametersWindow : Window
{
    internal sealed record Decision(FrozenDictionary<string, int>? Values);
    private sealed record ParameterRow(Grid Container, TextBox Key, TextBox Value, Button Remove);

    internal CSharpParametersWindow(SceneCSharpBehaviour binding)
    {
        static string T(string key) => EditorLocalization.Get(key);
        Title = T("BoundParametersEdit"); Width = 580; Height = 470; MinWidth = 390; MinHeight = 310;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var rows = new List<ParameterRow>();
        int nextId = 0;
        var grid = new Grid { Margin = new Thickness(12), RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing = 8 };
        var classLabel = new TextBlock { Text = binding.ClassName, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(classLabel, binding.ClassName);
        var detail = new StackPanel { Spacing = 5, Children = {
            classLabel,
            new TextBlock { Text = T("BoundParametersHelp"), TextWrapping = TextWrapping.Wrap, Opacity = .9 }
        }};
        grid.Children.Add(detail);

        var add = new Button { Name = "BoundParameterAdd", Content = T("BoundParametersAdd") };
        var clear = new Button { Name = "BoundParametersClear", Content = T("BoundParametersClear"), IsEnabled = false };
        ToolTip.SetTip(clear, T("BoundParametersClearHelp"));
        var count = new TextBlock { Name = "BoundParameterCount", VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        var tools = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        tools.Children.Add(new WrapPanel { Children = { add, clear } });
        add.Margin = new Thickness(0, 0, 6, 0);
        Grid.SetColumn(count, 1); tools.Children.Add(count);
        Grid.SetRow(tools, 1); grid.Children.Add(tools);

        // Reserve a small gutter beside the vertical scrollbar, including at the minimum window width.
        Grid Line() => new() { ColumnDefinitions = new ColumnDefinitions("*,118,74"), ColumnSpacing = 6, Margin = new Thickness(0, 0, 10, 0) };
        var headings = Line();
        headings.Children.Add(new TextBlock { Text = T("BoundParametersName"), FontWeight = FontWeight.SemiBold });
        var valueHeading = new TextBlock { Text = T("BoundParametersValue"), FontWeight = FontWeight.SemiBold };
        Grid.SetColumn(valueHeading, 1); headings.Children.Add(valueHeading);
        var rowsPanel = new StackPanel { Name = "BoundParameterRows", Spacing = 6 };
        var empty = new TextBlock { Name = "BoundParameterEmpty", Text = T("BoundParametersEmpty"), TextWrapping = TextWrapping.Wrap, Opacity = .8 };
        rowsPanel.Children.Add(empty);
        var scroll = new ScrollViewer { Name = "BoundParameterScroll", Content = rowsPanel,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var table = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 6 };
        table.Children.Add(headings); Grid.SetRow(scroll, 1); table.Children.Add(scroll);
        Grid.SetRow(table, 2); grid.Children.Add(table);

        var apply = new Button { Name = "BoundParametersApply", Content = T("BoundParametersApply"), IsDefault = true, IsEnabled = false };
        var cancel = new Button { Name = "BoundParametersCancel", Content = T("Cancel"), IsCancel = true };
        var status = new TextBlock { Name = "BoundParameterStatus", TextWrapping = TextWrapping.Wrap, MinHeight = 20 };
        var actions = new StackPanel { Spacing = 5, Children = { status, new StackPanel { Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { apply, cancel } } } };
        Grid.SetRow(actions, 3); grid.Children.Add(actions); Content = grid;

        // Validate every field live, including all occurrences of a duplicate. Whitespace at field
        // ends is trimmed as it was by the former line editor; names remain ordinal/case-sensitive.
        bool ReadDraft(out FrozenDictionary<string, int>? values, bool paint)
        {
            values = null;
            var parsed = new Dictionary<string, int>(StringComparer.Ordinal);
            var duplicateKeys = rows.Select(row => (row.Key.Text ?? "").Trim())
                .Where(SceneCSharpBehaviour.IsValidParameterName).GroupBy(key => key, StringComparer.Ordinal)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
            string? firstError = null;
            void Mark(TextBox box, string? error, string help)
            {
                if (!paint) return;
                if (error is not null) box.BorderBrush = Brushes.Gold;
                else box.ClearValue(TextBox.BorderBrushProperty);
                ToolTip.SetTip(box, error ?? T(help));
            }
            for (int i = 0; i < rows.Count; ++i)
            {
                var row = rows[i];
                string key = (row.Key.Text ?? "").Trim(), raw = (row.Value.Text ?? "").Trim();
                string? keyError = !SceneCSharpBehaviour.IsValidParameterName(key) ? T("BoundParametersBadName") :
                    duplicateKeys.Contains(key) ? T("BoundParametersDuplicate") : null;
                int number = 0;
                string? valueError = (row.Value.Text?.Length ?? 0) < row.Value.MaxLength &&
                    int.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number) ?
                    null : T("BoundParametersBadValue");
                Mark(row.Key, keyError, "BoundParametersNameHelp");
                Mark(row.Value, valueError, "BoundParametersValueHelp");
                if ((keyError ?? valueError) is { } error)
                    firstError ??= EditorLocalization.Format("BoundParametersRowError", i + 1, error);
                else parsed.Add(key, number);
            }
            if (firstError is null && parsed.Count <= SceneCSharpBehaviour.MaximumParameters)
            {
                // Use the canonical existing parser as the final gate rather than introducing a new representation.
                string normalized = string.Join("\n", parsed.Select(pair => pair.Key + "=" + pair.Value.ToString(CultureInfo.InvariantCulture)));
                if (!SceneCSharpBehaviour.TryParseParameters(normalized, out values))
                    firstError = T("BoundParametersInvalid");
            }
            else firstError ??= T("BoundParametersInvalid");
            if (paint)
            {
                bool changed = firstError is null && !SceneCSharpBehaviour.Equivalent(binding, binding with { Parameters = values });
                status.Text = firstError ?? (changed ? T("BoundParametersDraft") : T("BoundParametersUnchanged"));
                status.Foreground = firstError is null ? Brushes.LightGray : Brushes.Gold;
                apply.IsEnabled = changed;
                count.Text = EditorLocalization.Format("BoundParametersCount", rows.Count, SceneCSharpBehaviour.MaximumParameters);
                add.IsEnabled = rows.Count < SceneCSharpBehaviour.MaximumParameters;
                clear.IsEnabled = rows.Count != 0;
                empty.IsVisible = rows.Count == 0;
                for (int i = 0; i < rows.Count; ++i)
                {
                    Avalonia.Automation.AutomationProperties.SetName(rows[i].Key, EditorLocalization.Format("BoundParametersNameRow", i + 1));
                    Avalonia.Automation.AutomationProperties.SetName(rows[i].Value, EditorLocalization.Format("BoundParametersValueRow", i + 1));
                    Avalonia.Automation.AutomationProperties.SetName(rows[i].Remove, EditorLocalization.Format("BoundParametersRemoveRow", i + 1));
                }
            }
            return firstError is null;
        }
        void Validate() => ReadDraft(out _, true);

        /// <summary>Add one independent row; controls remain stable while other rows are removed.</summary>
        void AddRow(string key, string value, bool focus)
        {
            if (rows.Count >= SceneCSharpBehaviour.MaximumParameters) return;
            int id = ++nextId;
            var line = Line(); line.Name = "BoundParameterRow" + id;
            var keyInput = new TextBox { Name = "BoundParameterName" + id, Text = key, PlaceholderText = "Speed", MaxLength = 96 };
            var valueInput = new TextBox { Name = "BoundParameterValue" + id, Text = value, PlaceholderText = "0", MaxLength = 1200 };
            var remove = new Button { Name = "BoundParameterRemove" + id, Content = T("BoundParametersRemove"), FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(keyInput); Grid.SetColumn(valueInput, 1); line.Children.Add(valueInput);
            Grid.SetColumn(remove, 2); line.Children.Add(remove);
            var row = new ParameterRow(line, keyInput, valueInput, remove);
            rows.Add(row); rowsPanel.Children.Add(line);
            keyInput.TextChanged += (_, _) => Validate(); valueInput.TextChanged += (_, _) => Validate();
            remove.Click += (_, _) =>
            {
                if (!rows.Remove(row)) return;
                rowsPanel.Children.Remove(line);
                Validate();
            };
            Validate();
            if (focus)
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (IsVisible && rows.Contains(row)) { keyInput.BringIntoView(); keyInput.Focus(); }
                }, Avalonia.Threading.DispatcherPriority.Loaded);
        }

        if (binding.Parameters is not null)
            foreach (var parameter in binding.Parameters.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                AddRow(parameter.Key, parameter.Value.ToString(CultureInfo.InvariantCulture), false);
        add.Click += (_, _) => AddRow("", "0", true);
        clear.Click += (_, _) =>
        {
            if (rows.Count == 0) return;
            foreach (var row in rows) rowsPanel.Children.Remove(row.Container);
            rows.Clear(); Validate();
        };
        apply.Click += (_, _) =>
        {
            if (ReadDraft(out var values, true) && !SceneCSharpBehaviour.Equivalent(binding, binding with { Parameters = values }))
                Close(new Decision(values));
        };
        cancel.Click += (_, _) => Close(null);
        Validate();
    }
}
