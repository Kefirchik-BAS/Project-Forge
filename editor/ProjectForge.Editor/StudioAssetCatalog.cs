using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Shared Studio list, movable divider, sticky selection and scrollable details for ready assets.
/// The individual catalog owns filtering, preview and confirmation; this class never writes resources.</summary>
internal static class StudioAssetCatalog
{
    internal static Grid Build(Window owner,string title,Control help,TextBox search,Control filters,ListBox list,
        Control count,Control selectedTitle,Control details,Control footer,string prefix)
    {
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("282,6,*"),
            RowSpacing=8,ColumnSpacing=5};
        root.ColumnDefinitions[0].MinWidth=185;root.ColumnDefinitions[2].MinWidth=245;
        var hint=Surface(help);Grid.SetColumnSpan(hint,3);root.Children.Add(hint);
        var left=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=6,Children={filters}};
        Grid.SetRow(list,1);left.Children.Add(list);Grid.SetRow(count,2);left.Children.Add(count);
        var catalog=StudioDialog.Section(title,left);catalog.Name=prefix+"Catalog";
        Grid.SetRow(catalog,1);root.Children.Add(catalog);
        StudioDialog.Divider(root,1,1,prefix+"Divider");
        var right=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=6,Children={Surface(selectedTitle)}};
        var scroll=new ScrollViewer{Name=prefix+"DetailsScroll",Content=details,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        Grid.SetRow(scroll,1);right.Children.Add(scroll);Grid.SetRow(right,1);Grid.SetColumn(right,2);root.Children.Add(right);
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer);
        ToolTip.SetTip(search,search.PlaceholderText+" · Ctrl+F");
        owner.KeyDown+=(_,e)=>{
            if(e.Handled||e.Key!=Key.F||e.KeyModifiers!=KeyModifiers.Control)return;
            search.Focus();search.SelectAll();e.Handled=true;
        };
        search.KeyDown+=(_,e)=>{
            if(e.Key==Key.Escape&&!string.IsNullOrEmpty(search.Text)){search.Text="";e.Handled=true;}
        };
        return root;
    }

    /// <summary>A common quiet surface, not a second independently scrolling window.</summary>
    internal static Border Surface(Control child)=>new(){Child=child,Background=Brush.Parse("#1D2330"),
        BorderBrush=Brush.Parse("#303947"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(8)};
}
