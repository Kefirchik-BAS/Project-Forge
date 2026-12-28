using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Review an exact sprite/material and its selected objects before a single authoring edit.</summary>
internal sealed class ResourceAssignmentWindow : Window
{
    internal ResourceAssignmentWindow(ResourceAssignmentReview review)
    {
        string T(string key) => EditorLocalization.Get(key);
        Title = T("ResourceAssignTitle"); Width = 690; Height = 535; MinWidth = 540; MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10 };
        var intro = new StackPanel { Spacing = 6 };
        intro.Children.Add(new SelectableTextBlock { Text = review.Entry.Name + " · " + review.Entry.RelativePath,
            TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
        intro.Children.Add(new TextBlock { Text = T(review.Material is null ? "ResourceAssignSpriteHelp" : "ResourceAssignMaterialHelp"),
            TextWrapping = TextWrapping.Wrap });
        if (review.Material is { } material)
        {
            intro.Children.Add(new Border { Height = 26, CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.Parse(material.Tint), material.Opacity / 100d) });
            intro.Children.Add(new TextBlock { Text = EditorLocalization.Format("GroupMaterialsPreview", material.Tint, material.Opacity,
                T(material.Blend == 0 ? "MaterialNormal" : "MaterialAdditive")), TextWrapping = TextWrapping.Wrap });
        }
        else if (review.ImageBytes is { } data && review.Size is { } size)
        {
            using var stream = new MemoryStream(data, writable: false);
            var bitmap = new Bitmap(stream);
            intro.Children.Add(new Image { Source = bitmap, Height = 74, Stretch = Stretch.Uniform });
            intro.Children.Add(new TextBlock { Text = $"{size.Width} × {size.Height}", HorizontalAlignment = HorizontalAlignment.Center });
            Closed += (_, _) => bitmap.Dispose();
        }
        root.Children.Add(intro);
        var rows = review.Rows.Select(row =>
            (row.Blocked is not null ? "• " : row.Changed ? "✓ " : "— ") + row.Name + " · " + row.Id.ToString("D") + "\n" +
            (row.Previous ?? T(review.Material is null ? "NoSpriteAssigned" : "MaterialUnassigned")) +
            (row.Region is { } r ? $" [{r.X},{r.Y} {r.Width}×{r.Height}]" : "") + " → " + review.Entry.RelativePath +
            (row.Blocked is { } reason ? "\n" + T(reason) : row.Changed ? "" : "\n" + T("ResourceAssignUnchanged"))).ToArray();
        var summary = new SelectableTextBlock { Name = "ResourceAssignReport", TextWrapping = TextWrapping.Wrap,
            Text = EditorLocalization.Format("ResourceAssignCounts", review.Rows.Count(row => row.Changed), review.Rows.Count(row => row.Blocked is not null),
                review.Rows.Length) + "\n" + string.Join("\n\n", rows) };
        var scroll = new ScrollViewer { Content = summary, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 1); root.Children.Add(scroll);
        var cancel = new Button { Name = "ResourceAssignCancel", Content = T("Cancel"), IsCancel = true };
        var apply = new Button { Name = "ResourceAssignApply", Content = T("ResourceAssignApply"), IsEnabled = review.CanApply };
        cancel.Click += (_, _) => Close(false);
        apply.Click += (_, _) => { if (review.CanApply) Close(true); };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, apply } };
        Grid.SetRow(footer, 2); root.Children.Add(footer); Content = root;
    }
}
