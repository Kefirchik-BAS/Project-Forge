using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Collects one geometric operation for a group; builds the full plan before returning it to the editor.</summary>
internal sealed class GroupPivotWindow : Window
{
    private readonly GroupTransformTarget[] _targets;
    private readonly (double X, double Y) _center;
    private readonly TextBox[] _inputs;
    private readonly TextBlock _error = new() { Name = "GroupPivotError", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Salmon };
    private readonly Button _apply = new() { Name = "GroupPivotApply", IsEnabled = false, IsDefault = true };
    private static readonly string[] Labels = ["GroupPivotMoveX", "GroupPivotMoveY", "GroupPivotAngle", "GroupPivotScale"];
    private static readonly string[] Names = ["ShiftX", "ShiftY", "Angle", "Scale"];

    /// <summary>Show the actual center and four optional delta/factor fields with neutral defaults.</summary>
    internal GroupPivotWindow(GroupTransformTarget[] targets, (double X, double Y)? center = null)
    {
        _targets = targets;
        _center = center ?? GroupPivotTransform.Center(targets.Select(t => t.Pose).ToArray());
        string T(string key) => EditorLocalization.Get(key);
        Title = T(center.HasValue ? "HierarchyTransformTitle" : "GroupPivotTitle"); Width = 480; MinWidth = 460;
        SizeToContent = SizeToContent.Height; CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = EditorLocalization.Format("GroupTransformCount", targets.Length),
            FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock { Name = "GroupPivotCenter",
            Text = EditorLocalization.Format(center.HasValue ? "HierarchyTransformCenter" : "GroupPivotCenter", _center.X.ToString("R", CultureInfo.InvariantCulture),
                _center.Y.ToString("R", CultureInfo.InvariantCulture)), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = T(center.HasValue ? "HierarchyTransformHelp" : "GroupPivotHelp"), TextWrapping = TextWrapping.Wrap });
        _inputs = Names.Select((name, i) => new TextBox { Name = "GroupPivot" + name, PlaceholderText = i == 3 ? "1" : "0" }).ToArray();
        for (int i = 0; i < _inputs.Length; i++)
        {
            var input = _inputs[i];
            string label = T(Labels[i]);
            ToolTip.SetTip(input, T("InspectorNumericExpressionHelp"));
            Avalonia.Automation.AutomationProperties.SetName(input, label);
            input.TextChanged += (_, _) => { _error.Text = ""; _apply.IsEnabled = _inputs.Any(f => !string.IsNullOrWhiteSpace(f.Text)); };
            var row = new Grid { ColumnDefinitions = new("170,*"), ColumnSpacing = 8 };
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(input, 1); row.Children.Add(input); panel.Children.Add(row);
        }
        panel.Children.Add(_error);
        _apply.Content = T("ButtonApplyTransform");
        _apply.Click += (_, _) => Apply();
        var cancel = new Button { Name = "GroupPivotCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _apply, cancel } });
        Content = panel;
        Opened += (_, _) => _inputs[0].Focus();
    }

    /// <summary>Parse a bounded expression for each parameter and reject the entire plan on the first invalid target.</summary>
    private void Apply()
    {
        if (!_apply.IsEnabled) return;
        var values = new double[] { 0, 0, 0, 1 };
        for (int i = 0; i < values.Length; i++)
        {
            var text = _inputs[i].Text;
            if ((!string.IsNullOrWhiteSpace(text) && !InspectorNumberExpression.TryEvaluate(text, values[i], out values[i])) ||
                (i == 3 && values[i] <= 0))
            {
                _error.Text = EditorLocalization.Format("GroupPivotInvalidParameter", EditorLocalization.Get(Labels[i]));
                _inputs[i].Focus();
                return;
            }
        }
        var operation = new GroupPivotTransform(values[0], values[1], values[2], values[3]);
        var changes = new Dictionary<Guid, ForgeTransform2D>();
        foreach (var target in _targets)
        {
            if (!operation.TryApply(target.Pose, _center, out var pose))
            {
                _error.Text = EditorLocalization.Format("GroupPivotInvalidTarget", target.Name);
                return;
            }
            if (pose != target.Pose) changes.Add(target.Id, pose);
        }
        _apply.IsEnabled = false;
        Close(changes);
    }
}
