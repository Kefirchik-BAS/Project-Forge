using Avalonia.Controls;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Expose only group-local geometry actions; all card links, comments and values stay intact.</summary>
    private void BuildGroupLayoutTools()
    {
        string[] labels = ["Left", "CenterX", "Right", "Top", "CenterY", "Bottom", "EqualHorizontalGap", "EqualVerticalGap"];
        var picker = new ComboBox
        {
            Name = "GraphGroupLayoutMode", ItemsSource = labels.Select(key => T("GraphGroupLayout" + key)).ToArray(),
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var apply = MakeButton("GraphGroupLayoutApply", () => TryEdit(() =>
        {
            if (picker.SelectedIndex < 0) return;
            var sizes = _nodeLayouts.ToDictionary(row => row.Key, row => (row.Value.Width, row.Value.Height));
            if (!_draft.LayoutGroup(_groupNodes, sizes, (GraphGroupLayout)picker.SelectedIndex))
            {
                _status.Text = T("GraphAlreadyArranged");
                return;
            }
            _armed = null;
            Refresh();
            _status.Text = T("GraphGroupLayoutDone");
        }));
        apply.Name = "GraphGroupLayoutApply";
        picker.SelectionChanged += (_, _) => apply.IsEnabled = picker.SelectedIndex >= 0 &&
            (picker.SelectedIndex < 6 || _groupNodes.Count >= 3);
        _inspector.Children.Add(Label(T("GraphGroupLayoutTitle"), true));
        _inspector.Children.Add(picker);
        _inspector.Children.Add(apply);
        _inspector.Children.Add(Label(T("GraphGroupLayoutHint")));
    }
}
