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
        Title = L("CodeDraftsTitle"); Width = 1080; Height = 610; MinWidth = 720; MinHeight = 410;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var list = new ListBox { Name = "CodeDraftsList", ItemsSource = drafts, MinWidth = 130,
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<CSharpDraftReview>((row,_)=>row is null?null:
                new StackPanel{Spacing=3,Children={
                    new TextBlock{Text=row.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                    new TextBlock{Text=row.Active?L("CodeDraftActive"):L("CodeDraftPending"),FontSize=11,TextWrapping=TextWrapping.Wrap}
                }})};
        var search=new TextBox{Name="CodeDraftSearch",PlaceholderText=L("CodeDraftSearchHint"),MaxLength=150};
        var changes=new TextBlock{Name="CodeDraftChanges",TextWrapping=TextWrapping.Wrap};
        TextBox Preview(string name) => new() { Name = name, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
            FontFamily = FontFamily.Parse("monospace"), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        var original = Preview("CodeDraftOriginal"); var pending = Preview("CodeDraftPending");
        var status = new TextBlock { Name = "CodeDraftsStatus", TextWrapping = TextWrapping.Wrap, Text = EditorLocalization.Format("CodeDraftCount", drafts.Length) };
        var open = new Button { Name = "CodeDraftResume", Content = L("CodeDraftResume"), IsEnabled = false };
        var close = new Button { Name = "CodeDraftClose", Content = L("Cancel") };
        var body = new Grid { ColumnDefinitions = new("205,6,*,6,*"), ColumnSpacing = 5 };
        body.ColumnDefinitions[0].MinWidth=150;body.ColumnDefinitions[2].MinWidth=170;body.ColumnDefinitions[4].MinWidth=170;
        var catalog=StudioDialog.Section(L("CodeDraftCatalog"),list);body.Children.Add(catalog);
        StudioDialog.Divider(body,1,0,"CodeDraftCatalogDivider");
        var savedPane=StudioDialog.Section(L("CodeDraftOriginal"),original);Grid.SetColumn(savedPane,2);body.Children.Add(savedPane);
        StudioDialog.Divider(body,3,0,"CodeDraftComparisonDivider");
        var pendingPane=StudioDialog.Section(L("CodeDraftPending"),pending);Grid.SetColumn(pendingPane,4);body.Children.Add(pendingPane);
        var root = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        var header=StudioAssetCatalog.Surface(new StackPanel { Spacing = 6, Children = {
            new TextBlock { Text = L("CodeDraftHelp"), TextWrapping = TextWrapping.Wrap },search,status,changes } });
        root.Children.Add(header);Grid.SetRow(body,1);root.Children.Add(body);
        var footer = new WrapPanel { Children = { close, open },HorizontalAlignment=HorizontalAlignment.Right};Grid.SetRow(footer,2);root.Children.Add(footer);Content=root;
        void Selection()
        {
            var draft = list.SelectedItem as CSharpDraftReview;
            original.Text = draft?.Original ?? "";
            string text = draft?.Text ?? "";
            pending.Text = text.Length <= CSharpSourceCheck.MaxSourceBytes ? text : text[..CSharpSourceCheck.MaxSourceBytes] + "\n" + L("CodeDraftTruncated");
            open.IsEnabled = draft is not null;
            changes.Text=draft is null?L("CodeDraftSelect"):EditorLocalization.Format("CodeDraftLength",draft.Original.Length,draft.Text.Length);
        }
        void Open() { if (list.SelectedItem is CSharpDraftReview draft) Close(draft); }
        void Filter(){
            var old=list.SelectedItem as CSharpDraftReview;string query=search.Text?.Trim()??"";
            var visible=drafts.Where(row=>row.Name.Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource=visible;list.SelectedItem=visible.FirstOrDefault(row=>ReferenceEquals(row,old));
            status.Text=EditorLocalization.Format("PrefabReviewShown",visible.Length,drafts.Length);Selection();
        }
        search.TextChanged+=(_,_)=>Filter();
        list.SelectionChanged += (_, _) => Selection(); list.DoubleTapped += (_, _) => Open();
        open.Click += (_, _) => Open(); close.Click += (_, _) => Close(); list.SelectedIndex = drafts.Length > 0 ? 0 : -1; Selection();
    }
}
