using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Explicitly select one generated backup revision; selecting a row does not restore it.</summary>
internal sealed class PrefabBackupPickerWindow : Window
{
    /// <summary>Show revision metadata in UTC, sorted by file time, with no default selection.</summary>
    internal PrefabBackupPickerWindow(string file, PrefabBackupEntry[] entries)
    {
        string T(string key)=>EditorLocalization.Get(key);
        string Date(PrefabBackupEntry entry)=>entry.ModifiedUtc.ToString("yyyy-MM-dd HH:mm:ss 'UTC'",CultureInfo.InvariantCulture);
        string Format(PrefabBackupEntry entry)=>EditorLocalization.Format("PrefabBackupEntry",Date(entry),entry.Bytes,entry.FileName);
        Title=T("PrefabBackupTitle");Width=910;Height=520;MinWidth=650;MinHeight=350;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("*,6,310"),RowSpacing=8,ColumnSpacing=5};
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("PrefabBackupPicker",file),TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},
            new TextBlock{Text=T("PrefabBackupMetadataOnly"),TextWrapping=TextWrapping.Wrap}}});
        Grid.SetColumnSpan(header,3);grid.Children.Add(header);
        var search=new TextBox{Name="PrefabBackupSearch",PlaceholderText=T("PrefabBackupSearchHint"),MaxLength=200};
        var list=new ListBox{Name="PrefabBackupList",ItemTemplate=new FuncDataTemplate<PrefabBackupEntry>((entry,_)=>entry is null?null:
            new StackPanel{Spacing=3,Children={
                new TextBlock{Text=Date(entry),FontWeight=FontWeight.SemiBold},
                new TextBlock{Text=entry.FileName,FontSize=11,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=EditorLocalization.Format("PrefabBackupBytes",entry.Bytes),FontSize=11,Opacity=.85}}})};
        var count=new TextBlock{Name="PrefabBackupCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
        var board=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(list,1);board.Children.Add(list);Grid.SetRow(count,2);board.Children.Add(count);
        var catalog=StudioDialog.Section(T("PrefabBackupTitle"),board);Grid.SetRow(catalog,1);grid.Children.Add(catalog);
        StudioDialog.Divider(grid,1,1,"PrefabBackupReviewDivider");
        var detail=new SelectableTextBlock{Name="PrefabBackupDetails",TextWrapping=TextWrapping.Wrap};
        var selected=StudioDialog.Section(T("PrefabBackupSelected"),new ScrollViewer{Content=detail});
        Grid.SetColumn(selected,2);Grid.SetRow(selected,1);grid.Children.Add(selected);
        var compare=new Button{Name="PrefabBackupCompare",Content=T("PrefabBackupCompare"),IsEnabled=false};compare.Classes.Add("primary");
        var cancel=new Button{Name="PrefabBackupCancel",Content=T("Cancel"),IsDefault=true,IsCancel=true};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,compare}};
        Grid.SetRow(actions,2);Grid.SetColumnSpan(actions,3);grid.Children.Add(actions);Content=grid;
        void Describe()
        {
            var entry=list.SelectedItem as PrefabBackupEntry;
            compare.IsEnabled=entry is not null;
            detail.Text=entry is null?T("PrefabBackupSelectFirst"):Format(entry);
        }
        void Filter()
        {
            var prior=list.SelectedItem as PrefabBackupEntry;
            string q=search.Text?.Trim()??"";
            var visible=entries.Where(entry=>Format(entry).Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource=visible;list.SelectedItem=prior is not null?visible.FirstOrDefault(e=>e==prior):null;
            count.Text=EditorLocalization.Format("PrefabReviewShown",visible.Length,entries.Length);Describe();
        }
        list.SelectionChanged+=(_,_)=>Describe();search.TextChanged+=(_,_)=>Filter();
        compare.Click+=(_,_)=>{if(list.SelectedItem is PrefabBackupEntry entry&&entries.Contains(entry))Close(entry);};
        cancel.Click+=(_,_)=>Close(null);Filter();
    }
}
