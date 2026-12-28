using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Exact original and pending text of a private editor buffer; no disk publication.</summary>
internal sealed record CSharpDraftReview(string Name, string Original, string Text, bool Active)
{
    public override string ToString() => Name + (Active ? " · " + EditorLocalization.Get("CodeDraftActive") : "");
}

/// <summary>Review all pending source buffers and choose one to resume editing.</summary>
internal sealed class CSharpDraftsWindow : Window
{
    internal CSharpDraftsWindow(CSharpDraftReview[] drafts)
    {
        string L(string key) => EditorLocalization.Get(key);
        Title = L("CodeDraftsTitle"); Width = 900; Height = 580; MinWidth = 540; MinHeight = 370;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var list = new ListBox { Name = "CodeDraftsList", ItemsSource = drafts, MinWidth = 130 };
        TextBox Preview(string name) => new() { Name = name, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
            FontFamily = FontFamily.Parse("monospace"), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        var original = Preview("CodeDraftOriginal"); var pending = Preview("CodeDraftPending");
        var status = new TextBlock { Name = "CodeDraftsStatus", TextWrapping = TextWrapping.Wrap, Text = EditorLocalization.Format("CodeDraftCount", drafts.Length) };
        var open = new Button { Name = "CodeDraftResume", Content = L("CodeDraftResume"), IsEnabled = false };
        var close = new Button { Name = "CodeDraftClose", Content = L("Cancel") };
        Grid Pane(string header, TextBox text)
        {
            var pane = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 4 };
            pane.Children.Add(new TextBlock { Text = L(header), FontWeight = FontWeight.SemiBold }); Grid.SetRow(text, 1); pane.Children.Add(text); return pane;
        }
        var body = new Grid { ColumnDefinitions = new("150,*,*"), ColumnSpacing = 8 };
        body.Children.Add(list); var savedPane = Pane("CodeDraftOriginal", original); Grid.SetColumn(savedPane, 1); body.Children.Add(savedPane);
        var pendingPane = Pane("CodeDraftPending", pending); Grid.SetColumn(pendingPane, 2); body.Children.Add(pendingPane);
        var root = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10 };
        root.Children.Add(new StackPanel { Spacing = 6, Children = { new TextBlock { Text = L("CodeDraftHelp"), TextWrapping = TextWrapping.Wrap }, status } });
        Grid.SetRow(body, 1); root.Children.Add(body);
        var footer = new WrapPanel { Children = { close, open } }; Grid.SetRow(footer, 2); root.Children.Add(footer); Content = root;
        void Selection()
        {
            var draft = list.SelectedItem as CSharpDraftReview;
            original.Text = draft?.Original ?? "";
            string text = draft?.Text ?? "";
            pending.Text = text.Length <= CSharpSourceCheck.MaxSourceBytes ? text : text[..CSharpSourceCheck.MaxSourceBytes] + "\n" + L("CodeDraftTruncated");
            open.IsEnabled = draft is not null;
        }
        void Open() { if (list.SelectedItem is CSharpDraftReview draft) Close(draft); }
        list.SelectionChanged += (_, _) => Selection(); list.DoubleTapped += (_, _) => Open();
        open.Click += (_, _) => Open(); close.Click += (_, _) => Close(); list.SelectedIndex = drafts.Length > 0 ? 0 : -1; Selection();
    }
}
