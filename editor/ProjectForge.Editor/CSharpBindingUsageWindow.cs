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
        Title = T("BoundUsageTitle"); Name = "BoundUsageWindow"; Width = 930; Height = 535; MinWidth = 640; MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,*,Auto"), ColumnDefinitions=new("*,6,*"),ColumnSpacing=5, RowSpacing = 8 };
        var intro = new StackPanel { Spacing = 5, Children = {
            new SelectableTextBlock { Text = className, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = T("BoundUsageHelp"), TextWrapping = TextWrapping.Wrap } } };
        var search = new TextBox { Name = "BoundUsageSearch", PlaceholderText = T("BoundUsageSearch"), MaxLength = 200 };
        var count = new TextBlock { Name = "BoundUsageCount", TextWrapping=TextWrapping.Wrap,FontSize=11 };
        var scope=new ComboBox{Name="BoundUsageScope",ItemsSource=new[]{T("PrefabReviewAll"),T("BoundUsageCurrent"),T("BoundUsageSaved")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var enabled=new ComboBox{Name="BoundUsageEnabledFilter",ItemsSource=new[]{T("PrefabReviewAll"),T("BoundUsageEnabled"),T("BoundUsageDisabled")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var filters=new Grid{ColumnDefinitions=new("*,*,*"),ColumnSpacing=6,Children={search}};
        Grid.SetColumn(scope,1);filters.Children.Add(scope);Grid.SetColumn(enabled,2);filters.Children.Add(enabled);
        intro.Children.Add(filters);var heading=StudioAssetCatalog.Surface(intro);Grid.SetColumnSpan(heading,3);root.Children.Add(heading);
        var list = new ListBox { Name = "BoundUsageRows", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<CSharpBindingUsage>((row,_)=>row is null?null:
                new StackPanel{Spacing=3,Children={
                    new TextBlock{Text=row.EntityName,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                    new TextBlock{Text=row.SceneName+" · "+T(row.Current?"BoundUsageCurrent":"BoundUsageSaved")+" · "+T(row.Enabled?"BoundUsageEnabled":"BoundUsageDisabled"),FontSize=11,TextWrapping=TextWrapping.Wrap},
                    new TextBlock{Text=row.EntityId.ToString("D"),FontSize=11,Opacity=.85,TextWrapping=TextWrapping.Wrap}
                }})};
        var detail = new SelectableTextBlock { Name = "BoundUsageDetail", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) };
        var detailScroll = new ScrollViewer { Content = detail, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var board=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=5,Children={list}};Grid.SetRow(count,1);board.Children.Add(count);
        var catalog=StudioDialog.Section(T("BoundUsageCatalog"),board);Grid.SetRow(catalog,1);root.Children.Add(catalog);
        StudioDialog.Divider(root,1,1,"BoundUsageDivider");
        var review=StudioDialog.Section(T("BoundUsageReview"),detailScroll);Grid.SetRow(review,1);Grid.SetColumn(review,2);root.Children.Add(review);
        var go = new Button { Name = "BoundUsageGo", Content = T("BoundUsageGo"), IsEnabled = false };
        var close = new Button { Name = "BoundUsageClose", Content = T("WorkspaceProfileClose"), IsCancel = true };
        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { go, close } };
        go.Margin = new Thickness(0,0,6,0); Grid.SetRow(footer, 2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer);
        void UpdateDetail()
        {
            if (list.SelectedItem is not CSharpBindingUsage row) { detail.Text = T("BoundUsageSelect"); go.IsEnabled = false; return; }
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
            var found = usages.Where(row => (scope.SelectedIndex switch{1=>row.Current,2=>!row.Current,_=>true})&&
                (enabled.SelectedIndex switch{1=>row.Enabled,2=>!row.Enabled,_=>true})&&terms.All(term => row.SceneName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                row.EntityName.Contains(term, StringComparison.OrdinalIgnoreCase) || row.SceneId.ToString("D").Contains(term,StringComparison.OrdinalIgnoreCase) || row.EntityId.ToString("D").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                row.Binding.ParameterSummary.Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
            var visible = found.Take(CSharpBindingUsages.MaximumDisplayed).ToArray();
            list.ItemsSource = visible; list.SelectedItem = old is not null && visible.Contains(old) ? old : null;
            count.Text = EditorLocalization.Format("BoundUsageCount", visible.Length, found.Length, usages.Length);
            UpdateDetail();
        }
        list.SelectionChanged += (_, _) => UpdateDetail(); search.TextChanged += (_, _) => Filter();scope.SelectionChanged+=(_,_)=>Filter();enabled.SelectionChanged+=(_,_)=>Filter();
        go.Click += (_, _) => { if (go.IsEnabled && list.SelectedItem is CSharpBindingUsage row) Close(row); };
        close.Click += (_, _) => Close(null);
        Content = root; Filter();
    }
}
