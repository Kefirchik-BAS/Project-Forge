using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Bounded display of exact references to one C# class, with read-only detail and explicit object navigation.</summary>
internal sealed class CSharpBindingUsageWindow : Window
{
    internal CSharpBindingUsageWindow(string className, CSharpBindingUsage[] usages, bool dirty)
    {
        string T(string key) => EditorLocalization.Get(key);
        Title = T("BoundUsageTitle"); Name = "BoundUsageWindow"; Width = 740; Height = 535; MinWidth = 475; MinHeight = 370;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,Auto,*,Auto"), RowSpacing = 8 };
        var intro = new StackPanel { Spacing = 5, Children = {
            new SelectableTextBlock { Text = className, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = T("BoundUsageHelp"), TextWrapping = TextWrapping.Wrap } } };
        root.Children.Add(intro);
        var search = new TextBox { Name = "BoundUsageSearch", PlaceholderText = T("BoundUsageSearch"), MaxLength = 200 };
        var count = new TextBlock { Name = "BoundUsageCount", VerticalAlignment = VerticalAlignment.Center };
        var searchRow = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 6, Children = { search, count } };
        Grid.SetColumn(count, 1); Grid.SetRow(searchRow, 1); root.Children.Add(searchRow);
        var list = new ListBox { Name = "BoundUsageRows", HorizontalAlignment = HorizontalAlignment.Stretch };
        var detail = new SelectableTextBlock { Name = "BoundUsageDetail", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) };
        var detailScroll = new ScrollViewer { Content = detail, MinHeight = 90, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var body = new Grid { RowDefinitions = new("*,Auto"), RowSpacing = 8, Children = { list, detailScroll } };
        Grid.SetRow(detailScroll, 1); detailScroll.MaxHeight = 150; Grid.SetRow(body, 2); root.Children.Add(body);
        var go = new Button { Name = "BoundUsageGo", Content = T("BoundUsageGo"), IsEnabled = false };
        var close = new Button { Name = "BoundUsageClose", Content = T("WorkspaceProfileClose"), IsCancel = true };
        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { go, close } };
        go.Margin = new Thickness(0,0,6,0); Grid.SetRow(footer, 3); root.Children.Add(footer);
        void UpdateDetail()
        {
            if (list.SelectedItem is not CSharpBindingUsage row) { detail.Text = ""; go.IsEnabled = false; return; }
            detail.Text = row.SceneName + " · " + row.SceneId.ToString("D") + "\n" + row.EntityName + " · " + row.EntityId.ToString("D") + "\n" +
                T(row.Current ? "BoundUsageCurrent" : "BoundUsageSaved") + " · " + T(row.Enabled ? "BoundUsageEnabled" : "BoundUsageDisabled") + " · " +
                T(row.Binding.GraphBridge ? "BoundGraphBridgeOn" : "BoundGraphBridgeOff") + "\n" +
                (row.Binding.ParameterSummary.Length == 0 ? T("BoundUsageNoParameters") : row.Binding.ParameterSummary) +
                (!row.Current && dirty ? "\n" + T("BoundUsageSaveBeforeGo") : "");
            go.IsEnabled = row.Current || !dirty;
        }
        void Filter()
        {
            var old = list.SelectedItem as CSharpBindingUsage;
            string[] terms = (search.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var found = usages.Where(row => terms.All(term => row.SceneName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                row.EntityName.Contains(term, StringComparison.OrdinalIgnoreCase) || row.EntityId.ToString("D").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                row.Binding.ParameterSummary.Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
            var visible = found.Take(CSharpBindingUsages.MaximumDisplayed).ToArray();
            list.ItemsSource = visible; list.SelectedItem = old is not null && visible.Contains(old) ? old : visible.FirstOrDefault();
            count.Text = EditorLocalization.Format("BoundUsageCount", visible.Length, found.Length, usages.Length);
            UpdateDetail();
        }
        list.SelectionChanged += (_, _) => UpdateDetail(); search.TextChanged += (_, _) => Filter();
        go.Click += (_, _) => { if (go.IsEnabled && list.SelectedItem is CSharpBindingUsage row) Close(row); };
        close.Click += (_, _) => Close(null);
        Content = root; Filter();
    }
}
