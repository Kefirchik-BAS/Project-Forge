using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    private readonly ComboBox _layoutMode = new() { Name = "HudGroupLayoutMode", Width = 180 };
    private readonly TextBlock _layoutSelection = new() { Name = "HudGroupLayoutSelection", VerticalAlignment = VerticalAlignment.Center };
    private Button? _layoutApply, _layoutUndo;
    private HudDocument? _layoutBefore, _layoutAfter;

    /// <summary>Keep the group command in the preview toolbar instead of burying it in single-element properties.</summary>
    private Control BuildGroupLayoutTools()
    {
        string[] labels = ["Left", "CenterX", "Right", "Top", "CenterY", "Bottom",
            "GapX", "GapY", "MatchWidth", "MatchHeight", "MatchSize"];
        _layoutMode.ItemsSource = labels.Select(key => T("HudGroupMode" + key)).ToArray();
        _layoutMode.SelectedIndex = 0;
        ToolTip.SetTip(_layoutMode, T("HudGroupLayoutHint"));
        _layoutApply = Button("HudGroupLayoutApply", ApplyGroupLayout); _layoutApply.Name = "HudGroupLayoutApply";
        _layoutUndo = Button("HudGroupLayoutUndo", UndoGroupLayout); _layoutUndo.Name = "HudGroupLayoutUndo";
        ToolTip.SetTip(_layoutApply, T("HudGroupLayoutHint"));
        ToolTip.SetTip(_layoutUndo, T("HudGroupLayoutUndoHelp"));
        _layoutMode.SelectionChanged += (_, _) => RefreshGroupLayoutTools();
        var tools = new WrapPanel { Children = { _layoutMode, _layoutApply, _layoutUndo } };
        return new StackPanel { Spacing = 3, Children =
        {
            _layoutSelection, tools
        }};
    }

    /// <summary>Update controls only on actual group/preview/authoring state changes.</summary>
    private void RefreshGroupLayoutTools()
    {
        if (_layoutApply is null || _layoutUndo is null) return;
        int count = _manipulation.LayoutSelection().Count;
        _layoutSelection.Text = count > 1 ? EditorLocalization.Format("HudGroupLayoutCount", count) : T("HudGroupLayoutSelect");
        if (count > 1 && _layoutMode.SelectedIndex >= 8 && _list.SelectedIndex >= 0)
        {
            var lead = Items[_list.SelectedIndex];
            _layoutSelection.Text = EditorLocalization.Format("HudGroupSizeLead", count,
                lead.Width.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture),
                lead.Height.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture));
        }
        _layoutMode.IsEnabled = count > 1 && !_manipulation.GestureActive;
        _layoutApply.IsEnabled = _layoutMode.IsEnabled && _layoutMode.SelectedIndex >= 0 &&
            (_layoutMode.SelectedIndex is not (6 or 7) || count >= 3);
        _layoutUndo.IsEnabled = !_manipulation.GestureActive && _layoutBefore is not null && ReferenceEquals(_layoutAfter, _draft);
    }

    /// <summary>Apply a single offset-only operation to the exact selected group, retaining a local reversible snapshot.</summary>
    private void ApplyGroupLayout()
    {
        if (_layoutApply?.IsEnabled != true || _manipulation.GestureActive || !Apply()) return;
        var selected = _manipulation.LayoutSelection();
        try
        {
            var candidate = HudGroupLayout.Arrange(_draft, selected, (HudGroupLayout.Mode)_layoutMode.SelectedIndex,
                _manipulation.Bounds.Width, _manipulation.Bounds.Height, _manipulation.Selected?.Invoke());
            if (ReferenceEquals(candidate, _draft)) { _status.Text = T("HudGroupLayoutNoChange"); return; }
            _layoutBefore = _draft; _layoutAfter = candidate; _draft = candidate;
            Refresh(_list.SelectedIndex);
            _status.Text = T(_layoutMode.SelectedIndex >= 8 ? "HudGroupSizeDone" : "HudGroupLayoutDone");
        }
        catch (InvalidOperationException error) { _status.Text = error.Message; }
    }

    /// <summary>Undo only the last exact layout, never discard pending property edits or a subsequent authored change.</summary>
    private void UndoGroupLayout()
    {
        if (_layoutUndo?.IsEnabled != true || _manipulation.GestureActive || !Apply()) return;
        if (_layoutBefore is null || !ReferenceEquals(_layoutAfter, _draft))
        { _status.Text = T("HudGroupLayoutUndoUnavailable"); return; }
        _draft = _layoutBefore; _layoutBefore = _layoutAfter = null;
        Refresh(_list.SelectedIndex);
        _status.Text = T("HudGroupLayoutUndone");
    }
}
