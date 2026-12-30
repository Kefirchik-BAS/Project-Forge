using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private RecentProjectEntry[] _studioRecent=[];

    /// <summary>Render the cached launcher metadata without probing disks or network shares.</summary>
    private void ConfigureStudioLauncher()
    {
        RecentProjectsList.ItemTemplate=new FuncDataTemplate<RecentProjectEntry>((item,_)=>{
            if(item is null)return new Border();
            var card=new Grid {ColumnDefinitions=new("*,Auto"),RowDefinitions=new("Auto,Auto"),ColumnSpacing=8,RowSpacing=4};
            var title=new TextBlock {Text=item.Name,FontWeight=FontWeight.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
            var date=new TextBlock {Text=item.LastOpenedUtc.ToLocalTime().ToString("dd.MM.yyyy"),FontSize=11,
                VerticalAlignment=VerticalAlignment.Center,Foreground=Brush.Parse("#BDCADB")};
            // Keep the most specific folder visible even when the shared path prefix is long.
            var directory=System.IO.Path.GetDirectoryName(item.ProjectFilePath)??"";
            var leaf=System.IO.Path.GetFileName(directory);
            var parent=System.IO.Path.GetDirectoryName(directory);
            var folder=new TextBlock {Text=string.IsNullOrEmpty(leaf)||string.IsNullOrEmpty(parent)
                ?directory:leaf+"  ·  "+parent,FontSize=12,
                TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Brush.Parse("#BDCADB")};
            card.Children.Add(title);Grid.SetColumn(date,1);card.Children.Add(date);
            Grid.SetRow(folder,1);Grid.SetColumnSpan(folder,2);card.Children.Add(folder);
            ToolTip.SetTip(card,item.ProjectFilePath);
            return card;
        });
        RecentFilter.TextChanged+=(_,_)=>FilterStudioRecent();
        RecentFilter.KeyDown+=async (_,e)=>{
            if(e.Key==Key.Escape){e.Handled=true;OnClearRecentFilter(null,e);}
            else if(e.Key==Key.Down&&_recentProjectItems.Count>0){e.Handled=true;OnFocusRecent(null,e);}
            else if(e.Key==Key.Enter)
            {
                e.Handled=true;
                FilterStudioRecent();
                if(_recentProjectItems.Count==1)
                {
                    RecentProjectsList.SelectedIndex=0;
                    await OpenRecentProjectAsync();
                }
                else if(_recentProjectItems.Count>1)OnFocusRecent(null,e);
            }
        };
        RecentProjectsList.KeyDown+=async (_,e)=>{
            if(e.Key==Key.Enter&&RecentProjectsList.SelectedItem is RecentProjectEntry)
            {e.Handled=true;await OpenRecentProjectAsync();}
            else if(e.Key==Key.Escape&&!string.IsNullOrEmpty(RecentFilter.Text))
            {e.Handled=true;OnClearRecentFilter(null,e);}
        };
    }

    /// <summary>Never carry a selection over to a different project when filtering.</summary>
    private void FilterStudioRecent()
    {
        var words=(RecentFilter.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        var selected=RecentProjectsList.SelectedItem as RecentProjectEntry;
        _recentProjectItems.Clear();
        foreach(var entry in _studioRecent)
            if(words.All(word=>entry.Name.Contains(word,StringComparison.OrdinalIgnoreCase)||
                entry.ProjectFilePath.Contains(word,StringComparison.OrdinalIgnoreCase)))_recentProjectItems.Add(entry);
        RecentProjectsList.SelectedItem=_recentProjectItems.FirstOrDefault(item=>ReferenceEquals(item,selected));
        RecentEmpty.IsVisible=StarterOptions.IsVisible=_studioRecent.Length==0;
        RecentFilterBar.IsVisible=_studioRecent.Length>0;
        RecentNoMatches.IsVisible=_studioRecent.Length>0&&_recentProjectItems.Count==0;
        RecentProjectsList.IsVisible=RecentActions.IsVisible=_recentProjectItems.Count>0;
    }

    /// <summary>Return to the complete local history without changing its order.</summary>
    private void OnClearRecentFilter(object? sender,RoutedEventArgs e)
    {
        RecentFilter.Text="";
        RecentFilter.Focus();
    }
}
