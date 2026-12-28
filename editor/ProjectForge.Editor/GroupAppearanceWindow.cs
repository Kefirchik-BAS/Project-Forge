using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Collects a partial, atomic appearance edit without changing the material library or scene.</summary>
internal sealed class GroupAppearanceWindow : Window
{
    private sealed record Target(ForgeSceneEntity Entity, SceneSpritePresentation Appearance, Guid? Material);
    private sealed record NumericField(string Name, string Label, int Min, int Max,
        Func<SceneSpritePresentation, int> Read, Func<SceneSpritePresentation, int, SceneSpritePresentation> Write);

    private static readonly NumericField[] Fields =
    [
        new("Opacity", "SpriteOpacityLabel", 0, 100, p => p.OpacityPercent, (p, v) => p with { OpacityPercent = v }),
        new("ParallaxX", "SpriteParallaxXLabel", 0, 200, p => p.ParallaxXPercent, (p, v) => p with { ParallaxXPercent = v }),
        new("ParallaxY", "SpriteParallaxYLabel", 0, 200, p => p.ParallaxYPercent, (p, v) => p with { ParallaxYPercent = v }),
        new("RenderLayer", "SpriteRenderLayerLabel", -1000, 1000, p => p.RenderLayer, (p, v) => p with { RenderLayer = v }),
        new("SortOffset", "SpriteSortOffsetLabel", -10000, 10000, p => p.SortOffsetY, (p, v) => p with { SortOffsetY = v })
    ];

    private readonly Target[] _targets;
    private readonly TextBox[] _numbers;
    private readonly TextBox _tint = new() { Name = "GroupAppearanceTint", MaxLength = 7 };
    private readonly ComboBox _blend = new() { Name = "GroupAppearanceBlend", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _mirrorX = new() { Name = "GroupAppearanceMirrorX", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _mirrorY = new() { Name = "GroupAppearanceMirrorY", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _detach = new() { Name = "GroupAppearanceDetach" };
    private readonly TextBlock _error = new() { Name = "GroupAppearanceError", Foreground = Brushes.Salmon, TextWrapping = TextWrapping.Wrap };
    private readonly Button _apply = new() { Name = "GroupAppearanceApply", IsEnabled = false, IsDefault = true };

    /// <summary>Show common/mixed values; an empty field or first combo option preserves each object's current setting.</summary>
    internal GroupAppearanceWindow(ForgeSceneEntity[] entities, bool pinned = false)
    {
        _targets = entities.Select(e => new Target(e, SceneSpritePresentation.Read(e) ?? SceneSpritePresentation.Default,
            SceneMaterials.Read(e))).ToArray();
        string T(string key) => EditorLocalization.Get(key);
        Title = T(pinned ? "PinnedAppearanceTitle" : "GroupAppearanceTitle"); Width = 540; Height = 680; MinWidth = 480; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Spacing = 9 };
        panel.Children.Add(new TextBlock { Text = pinned ? EditorLocalization.Format("PinnedAppearanceTarget", entities.Single().Name) : EditorLocalization.Format("GroupTransformCount", entities.Length), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock { Text = T(pinned ? "PinnedAppearanceHelp" : "GroupAppearanceHelp"), TextWrapping = TextWrapping.Wrap });
        void Row(string key, Control control)
        {
            string label = T(key);
            Avalonia.Automation.AutomationProperties.SetName(control, label);
            var row = new Grid { ColumnDefinitions = new("205,*"), ColumnSpacing = 8 };
            row.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(control, 1); row.Children.Add(control); panel.Children.Add(row);
        }
        _numbers = Fields.Select(field => new TextBox { Name = "GroupAppearance" + field.Name,
            PlaceholderText = Hint(_targets.Select(t => field.Read(t.Appearance).ToString(CultureInfo.InvariantCulture))) }).ToArray();
        for (int i = 0; i < Fields.Length; i++)
        {
            var field = Fields[i]; var input = _numbers[i];
            ToolTip.SetTip(input, EditorLocalization.Format("GroupAppearanceRange", field.Min, field.Max) + " " + T("InspectorNumericExpressionHelp"));
            Row(field.Label, input);
        }
        _tint.PlaceholderText = Hint(_targets.Select(t => t.Appearance.TintRgb.ToString("X6", CultureInfo.InvariantCulture)));
        if (pinned)
        {
            Avalonia.Automation.AutomationProperties.SetName(_tint, T("SpriteTintLabel"));
            Row("SpriteTintLabel", ForgeColorPicker.Row(this, _tint, _targets.Single().Appearance.TintRgb));
        }
        else Row("SpriteTintLabel", _tint);
        SetOptions(_blend, _targets.Select(t => t.Appearance.BlendMode == 0 ? T("SpriteBlendNormal") : T("SpriteBlendAdditive")),
            T("SpriteBlendNormal"), T("SpriteBlendAdditive"));
        SetOptions(_mirrorX, _targets.Select(t => T(t.Appearance.MirrorX ? "GroupAppearanceOn" : "GroupAppearanceOff")),
            T("GroupAppearanceOff"), T("GroupAppearanceOn"));
        SetOptions(_mirrorY, _targets.Select(t => T(t.Appearance.MirrorY ? "GroupAppearanceOn" : "GroupAppearanceOff")),
            T("GroupAppearanceOff"), T("GroupAppearanceOn"));
        Row("SpriteBlendLabel", _blend); Row("SpriteMirrorX", _mirrorX); Row("SpriteMirrorY", _mirrorY);
        int linked = _targets.Count(t => t.Material.HasValue);
        _detach.IsVisible = linked > 0;
        _detach.Content = new TextBlock { Text = EditorLocalization.Format("GroupAppearanceDetach", linked), TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(_detach);
        var layout = new Grid { Margin = new Thickness(18), RowDefinitions = new("*,Auto,Auto"), RowSpacing = 10 };
        layout.Children.Add(new ScrollViewer { Content = panel, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        Grid.SetRow(_error, 1); layout.Children.Add(_error);
        _apply.Content = T("SpritePresentationApply"); _apply.Click += (_, _) => Apply();
        var cancel = new Button { Name = "GroupAppearanceCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _apply, cancel } };
        Grid.SetRow(buttons, 2); layout.Children.Add(buttons); Content = layout;
        foreach (var input in _numbers.Append(_tint)) input.TextChanged += (_, _) => RefreshApply();
        foreach (var combo in new[] { _blend, _mirrorX, _mirrorY }) combo.SelectionChanged += (_, _) => RefreshApply();
        _detach.IsCheckedChanged += (_, _) => RefreshApply();
        Opened += (_, _) => _numbers[0].Focus();
    }

    /// <summary>Describe a common value or mixed selection without putting an editable value in the input.</summary>
    private static string Hint(IEnumerable<string> values)
    {
        var unique = values.Distinct().Take(2).ToArray();
        return unique.Length == 1 ? EditorLocalization.Format("GroupTransformCurrent", unique[0])
            : EditorLocalization.Get("GroupTransformMixed");
    }

    /// <summary>The first option is a neutral keep command even when every member has the same value.</summary>
    private static void SetOptions(ComboBox combo, IEnumerable<string> values, string off, string on)
    {
        combo.ItemsSource = new[] { EditorLocalization.Format("GroupAppearanceKeep", Hint(values)), off, on };
        combo.SelectedIndex = 0;
    }

    /// <summary>Only actual field choices enable apply; permission to detach by itself is not a request to edit.</summary>
    private void RefreshApply()
    {
        _error.Text = "";
        _apply.IsEnabled = _numbers.Append(_tint).Any(f => !string.IsNullOrWhiteSpace(f.Text)) ||
            _blend.SelectedIndex > 0 || _mirrorX.SelectedIndex > 0 || _mirrorY.SelectedIndex > 0;
    }

    /// <summary>Use the shared numeric grammar, but require an integer result in each field's authored range.</summary>
    private static bool TryInteger(string? text, int current, int min, int max, out int result)
    {
        result = current;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!InspectorNumberExpression.TryEvaluate(text, current, out double value) ||
            value < min || value > max || value != Math.Truncate(value)) return false;
        result = (int)value;
        return true;
    }

    /// <summary>Apply a tri-state mirror choice without modifying the other axis.</summary>
    private static int Mirror(int flags, int bit, int choice) => choice switch
    {
        1 => flags & ~bit, 2 => flags | bit, _ => flags
    };

    /// <summary>Compute all resulting entities before accepting. A material is detached only when its shared properties change.</summary>
    private void Apply()
    {
        if (!_apply.IsEnabled) return;
        int? tint = null;
        if (!string.IsNullOrWhiteSpace(_tint.Text))
        {
            if (!SceneSpritePresentation.TryParseTint(_tint.Text, out int rgb))
            {
                _error.Text = EditorLocalization.Get("GroupAppearanceInvalidTint"); _tint.Focus(); return;
            }
            tint = rgb;
        }
        var changes = new Dictionary<Guid, ForgeSceneEntity>();
        foreach (var target in _targets)
        {
            var before = target.Appearance; var next = before;
            for (int i = 0; i < Fields.Length; i++)
            {
                var field = Fields[i];
                if (!TryInteger(_numbers[i].Text, field.Read(before), field.Min, field.Max, out int value))
                {
                    _error.Text = EditorLocalization.Format("GroupTransformInvalid", target.Entity.Name, EditorLocalization.Get(field.Label));
                    _numbers[i].Focus(); return;
                }
                next = field.Write(next, value);
            }
            next = next with { TintRgb = tint ?? next.TintRgb, BlendMode = _blend.SelectedIndex > 0 ? _blend.SelectedIndex - 1 : next.BlendMode,
                MirrorFlags = Mirror(Mirror(next.MirrorFlags, 1, _mirrorX.SelectedIndex), 2, _mirrorY.SelectedIndex) };
            if (next == before) continue;
            bool sharedChanged = target.Material.HasValue && (before.TintRgb != next.TintRgb ||
                before.OpacityPercent != next.OpacityPercent || before.BlendMode != next.BlendMode);
            if (sharedChanged && _detach.IsChecked != true)
            {
                _error.Text = EditorLocalization.Format("GroupAppearanceMaterialProtected", target.Entity.Name);
                _detach.Focus(); return;
            }
            var updated = next.Write(target.Entity);
            changes.Add(target.Entity.Id, sharedChanged ? SceneMaterials.Detach(updated) : updated);
        }
        _apply.IsEnabled = false;
        Close(changes);
    }
}
