using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Change presentation for this node type without modifying graph execution.</summary>
    private async void EditNodeAppearance(string type)
    {
        var style = _workspace.Style(type);
        var dialog = new Window { Title = T("GraphNodeAppearance"), Width = 380, Height = 315,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 7 };
        dialog.Content = body;
        body.Children.Add(new TextBlock { Text = NodeLabel(type), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        var width = new TextBox { Text = style.Width.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        var height = new TextBox { Text = style.Height.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        var shape = new ComboBox { ItemsSource = new[] { T("GraphRounded"), T("GraphRectangle") },
            SelectedIndex = style.Shape == "rectangle" ? 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        body.Children.Add(Label(T("GraphNodeWidth"))); body.Children.Add(width);
        body.Children.Add(Label(T("GraphNodeHeight"))); body.Children.Add(height);
        body.Children.Add(Label(T("GraphNodeShape"))); body.Children.Add(shape);
        var error = new TextBlock { Foreground = Avalonia.Media.Brushes.Salmon };
        body.Children.Add(error);
        var save = new Button { Content = T("ButtonSave"), HorizontalAlignment = HorizontalAlignment.Right };
        save.Click += (_, _) =>
        {
            if (!double.TryParse(width.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w) ||
                !double.TryParse(height.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var h))
            { error.Text = T("GraphSizeInvalid"); return; }
            var next = new GraphWorkspacePreferences.NodeAppearance(w, h, shape.SelectedIndex == 1 ? "rectangle" : "rounded");
            if (!next.Valid) { error.Text = T("GraphSizeInvalid"); return; }
            dialog.Close(next);
        };
        body.Children.Add(save);
        var result = await dialog.ShowDialog<GraphWorkspacePreferences.NodeAppearance?>(this);
        if (result is null) return;
        try
        {
            var updated = _workspace with { NodeStyles = new(_workspace.NodeStyles) { [type] = result } };
            updated.Save(); _workspace = updated; Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _status.Text = ex.Message; }
    }
}
