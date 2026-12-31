using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Both object-scoped catalogs use the same Studio surfaces, exact owner preview and movable divider.</summary>
    private Grid BuildStudioRecipeCatalog(Window dialog,ForgeSceneEntity entity,Control filters,ListBox list,
        Control count,Control parameters,Control footer,Control? note=null)
    {
        var grid=new Grid {Margin=new Thickness(12),ColumnDefinitions=new("264,6,*"),RowDefinitions=new("*,Auto"),
            ColumnSpacing=5,RowSpacing=10};
        grid.ColumnDefinitions[0].MinWidth=185;grid.ColumnDefinitions[2].MinWidth=250;
        StudioDialog.Divider(grid,1,0,"StudioRecipeDivider");
        var left=new Grid {RowDefinitions=new("Auto,*,Auto"),RowSpacing=6,Children={filters}};
        Grid.SetRow(list,1);left.Children.Add(list);
        Grid.SetRow(count,2);left.Children.Add(count);
        var catalog=StudioDialog.Section(EditorLocalization.Format("StudioMechanicForObject",entity.Name),left);
        catalog.Name="StudioRecipeCatalog";
        ToolTip.SetTip(catalog,entity.Name+" ["+entity.Id.ToString("D")+"]");
        grid.Children.Add(catalog);
        var detail=new Grid {Name="StudioRecipeDetails",RowDefinitions=new(note is null?"Auto,*":"Auto,*,Auto"),RowSpacing=6};
        var card=ObjectCard(entity,compact:true);card.Name="StudioRecipeOwnerCard";
        detail.Children.Add(StudioSurface(card));
        var scroll=new ScrollViewer {Name="StudioRecipeDetailsScroll",Content=parameters,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        Grid.SetRow(scroll,1);detail.Children.Add(scroll);
        if(note is not null){Grid.SetRow(note,2);detail.Children.Add(note);}
        Grid.SetColumn(detail,2);grid.Children.Add(detail);
        Grid.SetRow(footer,1);Grid.SetColumnSpan(footer,3);grid.Children.Add(footer);
        dialog.Content=grid;
        return grid;
    }

    /// <summary>Show the authored event family below each title while keeping the result bound to its stable recipe ID.</summary>
    private static Control StudioRecipeRow(string id,string title,string eventCaption,string description)
    {
        var row=new StackPanel {Name="StudioRecipeRow",Tag=id,Spacing=2};
        row.Children.Add(new TextBlock {Text=title,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap,MaxLines=2,
            TextTrimming=TextTrimming.CharacterEllipsis});
        row.Children.Add(new TextBlock {Name="StudioRecipeEventCaption",Text=eventCaption,FontSize=11,
            Foreground=Brush.Parse("#B4C1D3"),TextTrimming=TextTrimming.CharacterEllipsis});
        ToolTip.SetTip(row,title+"\n"+eventCaption+"\n"+description);
        return row;
    }

    /// <summary>Search shortcuts affect only the visible catalog text field.</summary>
    private static void ConfigureStudioRecipeSearch(Window dialog,TextBox search)
    {
        ToolTip.SetTip(search,search.PlaceholderText+" · Ctrl+F");
        dialog.KeyDown+=(_,e)=>{
            if(e.Handled||e.Key!=Key.F||e.KeyModifiers!=KeyModifiers.Control)return;
            search.Focus();search.SelectAll();e.Handled=true;
        };
        search.KeyDown+=(_,e)=>{
            if(e.Key==Key.Escape&&!string.IsNullOrEmpty(search.Text)){search.Text="";e.Handled=true;}
        };
    }
}
