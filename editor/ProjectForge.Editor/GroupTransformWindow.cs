using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static ProjectForge.Editor.InspectorTransformRules;

namespace ProjectForge.Editor;

/// <summary>Collects group transform expressions and returns an atomic, validated plan; never writes the scene.</summary>
internal sealed class GroupTransformWindow : Window
{
    private readonly GroupTransformTarget[] _targets;
    private readonly bool _trial;
    private readonly Dictionary<Field, TextBox> _fields = new();
    private readonly TextBlock _error = new() { Name = "GroupTransformError", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Salmon };
    private readonly Button _apply = new() { Name = "GroupTransformApply", IsEnabled = false, IsDefault = true };

    /// <summary>Display the group's shared or mixed values and independent optional arithmetic fields.</summary>
    internal GroupTransformWindow(GroupTransformTarget[] targets, bool pinned = false, bool trial = false)
    {
        _targets = targets;_trial=trial;
        string T(string key) => EditorLocalization.Get(key);
        Title = T(trial ? "RuntimePoseTrialTitle" : pinned ? "PinnedTransformTitle" : "GroupTransformTitle"); Width = 480; MinWidth = 460;
        SizeToContent = SizeToContent.Height; CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = pinned || trial ? targets.Single().Name : EditorLocalization.Format("GroupTransformCount", targets.Length),
            FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock { Text = T(trial ? "RuntimePoseTrialHelp" : pinned ? "PinnedTransformHelp" : "GroupTransformHelp"), TextWrapping = TextWrapping.Wrap });
        foreach (Field field in Enum.GetValues<Field>())
        {
            string label = T(LabelKey(field));
            var values = _targets.Select(t => Read(t.Pose, field)).Distinct().Take(2).ToArray();
            string hint = values.Length == 1
                ? EditorLocalization.Format("GroupTransformCurrent", values[0].ToString("R", CultureInfo.InvariantCulture))
                : T("GroupTransformMixed");
            var input = new TextBox { Name = "GroupTransform" + field, PlaceholderText = hint };
            ToolTip.SetTip(input, T("InspectorNumericExpressionHelp"));
            Avalonia.Automation.AutomationProperties.SetName(input, label);
            _fields.Add(field, input);
            input.TextChanged += (_, _) => { _error.Text = ""; _apply.IsEnabled = _fields.Values.Any(f => !string.IsNullOrWhiteSpace(f.Text)); };
            var row = new Grid { ColumnDefinitions = new("140,*"), ColumnSpacing = 8 };
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(input, 1); row.Children.Add(input); panel.Children.Add(row);
        }
        panel.Children.Add(_error);
        _apply.Content = T(trial ? "RuntimePoseTrialApply" : "ButtonApplyTransform");
        _apply.Click += (_, _) => Apply();
        var cancel = new Button { Name = "GroupTransformCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _apply, cancel } });
        Content = panel;
        Opened += (_, _) => _fields[Field.PositionX].Focus();
    }

    /// <summary>Use the same translated property names as the single-object inspector.</summary>
    private static string LabelKey(Field field) => field switch
    {
        Field.PositionX => "LabelX",
        Field.PositionY => "LabelY",
        Field.Rotation => "LabelRotation",
        Field.ScaleX => "LabelScaleX",
        Field.ScaleY => "LabelScaleY",
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };

    /// <summary>Evaluate every field for every target first; a single failure discards the whole proposed edit.</summary>
    private void Apply()
    {
        if (!_apply.IsEnabled) return;
        var changes = new Dictionary<Guid, ForgeTransform2D>();
        foreach (var target in _targets)
        {
            var next = target.Pose;
            foreach (var (field, input) in _fields)
            {
                double current = Read(target.Pose, field);
                double value = current;
                if ((!string.IsNullOrWhiteSpace(input.Text) && !InspectorNumberExpression.TryEvaluate(input.Text, current, out value)) ||
                    !IsValid(field, value))
                {
                    _error.Text = EditorLocalization.Format("GroupTransformInvalid", target.Name, EditorLocalization.Get(LabelKey(field)));
                    input.Focus();
                    return;
                }
                next = With(next, field, value);
            }
            if(_trial&&!EngineRuntimeService.ValidTrialPose(next))
            {
                _error.Text=EditorLocalization.Get("RuntimePoseTrialInvalid");return;
            }
            if (next != target.Pose) changes.Add(target.Id, next);
        }
        _apply.IsEnabled = false;
        Close(changes);
    }
}
