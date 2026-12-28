using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Review the complete proposed text of a single source draft before replacing it.</summary>
internal sealed class CSharpSourceReplaceWindow : Window
{
    internal CSharpSourceReplaceWindow(string name, string original, string query, bool matchCase)
    {
        string L(string key) => EditorLocalization.Get(key);
        Title = L("CodeReplaceTitle"); Width = 820; Height = 620; MinWidth = 540; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var find = new TextBox { Name = "CodeReplaceQuery", Text = query, MaxLength = 256, PlaceholderText = L("CodeFind") };
        var replacement = new TextBox { Name = "CodeReplaceValue", MaxLength = 256, PlaceholderText = L("CodeReplaceValue") };
        var casing = new CheckBox { Name = "CodeReplaceCase", Content = L("CodeFindCase"), IsChecked = matchCase };
        var preview = new TextBox { Name = "CodeReplacePreview", IsReadOnly = true, AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap, FontFamily = FontFamily.Parse("monospace"),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        var status = new TextBlock { Name = "CodeReplaceStatus", TextWrapping = TextWrapping.Wrap };
        var prepare = new Button { Name = "CodeReplaceReview", Content = L("CodeReplaceReview") };
        var apply = new Button { Name = "CodeReplaceApply", Content = L("CodeReplaceApply"), IsEnabled = false };
        var cancel = new Button { Name = "CodeReplaceCancel", Content = L("Cancel") };
        var fields = new Grid { ColumnDefinitions = new("*,*,Auto"), ColumnSpacing = 8 };
        fields.Children.Add(find); Grid.SetColumn(replacement, 1); fields.Children.Add(replacement);
        Grid.SetColumn(casing, 2); fields.Children.Add(casing);
        var header = new StackPanel { Spacing = 6, Children = { new TextBlock { Text = name, FontWeight = FontWeight.Bold },
            new TextBlock { Text = L("CodeReplaceHelp"), TextWrapping = TextWrapping.Wrap }, fields, prepare } };
        var footer = new StackPanel { Spacing = 8, Children = { status,
            new WrapPanel { Children = { cancel, apply }, Orientation = Orientation.Horizontal } } };
        var layout = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10 };
        layout.Children.Add(header); Grid.SetRow(preview, 1); layout.Children.Add(preview);
        Grid.SetRow(footer, 2); layout.Children.Add(footer); Content = layout;
        CSharpSourceReplacement? reviewed = null;
        bool IsExact() => reviewed is not null && reviewed.Query == (find.Text ?? "") &&
            reviewed.Replacement == (replacement.Text ?? "") && reviewed.MatchCase == (casing.IsChecked == true);
        void Invalidate()
        {
            if (IsExact()) return;
            reviewed = null; apply.IsEnabled = false; preview.Text = ""; status.Text = L("CodeReplaceReviewNeeded");
        }
        find.TextChanged += (_, _) => Invalidate(); replacement.TextChanged += (_, _) => Invalidate();
        casing.IsCheckedChanged += (_, _) => Invalidate();
        prepare.Click += (_, _) =>
        {
            reviewed = CSharpSourceReplace.Prepare(original, find.Text ?? "", replacement.Text ?? "", casing.IsChecked == true);
            bool changed = reviewed is { Count: > 0 } && reviewed.Preview != original;
            preview.Text = reviewed?.Preview ?? ""; apply.IsEnabled = changed;
            status.Text = reviewed is null ? L("CodeReplaceInvalid") : changed ?
                EditorLocalization.Format("CodeReplaceCount", reviewed.Count) : L("CodeReplaceNoChange");
        };
        apply.Click += (_, _) => { if (IsExact() && reviewed is { Count: > 0 } && reviewed.Preview != original) Close(reviewed); else Invalidate(); };
        cancel.Click += (_, _) => Close();
        Invalidate();
    }
}
