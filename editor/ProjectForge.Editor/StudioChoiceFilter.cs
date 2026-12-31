using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace ProjectForge.Editor;

/// <summary>Read-only UUID/name filtering for a fixed choice set. A prior explicit selection is pinned, never silently replaced.</summary>
internal static class StudioChoiceFilter
{
    internal static StackPanel Wrap<T>(ComboBox combo,string controlPrefix,Func<T,string> label,Action? onSelectionChanged=null) where T:class
    {
        var all=combo.Items.OfType<T>().ToArray();
        var search=new TextBox{Name=controlPrefix+"Search",PlaceholderText=EditorLocalization.Get("StudioIdentitySearchHint"),MaxLength=180};
        var summary=new TextBlock{Name=controlPrefix+"SearchCount",FontSize=11,TextWrapping=TextWrapping.Wrap,IsVisible=false};
        bool updating=false;
        void Filter()
        {
            if(updating)return;
            updating=true;
            try
            {
                string query=search.Text?.Trim()??"";
                var old=combo.SelectedItem as T;
                var matched=all.Where(item=>label(item).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
                bool pinned=old is not null&&all.Contains(old)&&!matched.Contains(old);
                // Retain a selected UUID even when the new lookup excludes it. The count states this separately.
                // No implicit selection of the first match; only the user changes the authored choice.
                var visible=pinned?new[]{old!}.Concat(matched).ToArray():matched;
                if(!visible.SequenceEqual(combo.Items.OfType<T>()))
                {
                    combo.ItemsSource=visible;
                    combo.SelectedItem=old is not null&&visible.Contains(old)?old:null;
                }
                summary.IsVisible=query.Length>0;
                summary.Text=EditorLocalization.Format("RecipeChoiceMatches",matched.Length,all.Length)+
                    (pinned?" · "+EditorLocalization.Get("RecipeChoicePinned"):"");
            }
            finally{updating=false;}
        }
        search.TextChanged+=(_,_)=>Filter();
        // Keep only the current explicit choice pinned when the user selects another match.
        combo.SelectionChanged+=(_,_)=>{if(!updating){onSelectionChanged?.Invoke();if(!string.IsNullOrWhiteSpace(search.Text))Dispatcher.UIThread.Post(Filter);}};
        return new StackPanel{Spacing=4,Children={search,combo,summary}};
    }
}
