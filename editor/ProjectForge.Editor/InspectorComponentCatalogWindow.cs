using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal enum InspectorComponentState { Core,Configured,NotConfigured,Tool }

/// <summary>Exact component state and editor navigation action; revealing a section is not component creation.</summary>
internal sealed record InspectorComponentChoice(string Key,string Label,string HelpKey,MenuItem Command,InspectorComponentState State,bool VisibleWithoutFilter)
{
    internal string Description=>EditorLocalization.Get(HelpKey);
    internal string StateLabel=>EditorLocalization.Get("InspectorComponentState"+State);
}

/// <summary>Browse configured and not-yet-configured sections, manage shared favorites, and return an exact navigation command.</summary>
internal sealed class InspectorComponentCatalogWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal InspectorComponentCatalogWindow(string entityName,InspectorComponentChoice[] available,Func<string,bool> isFavorite,Func<string,bool> toggleFavorite)
    {
        Title=T("InspectorComponentCatalogTitle");Width=800;Height=520;MinWidth=570;MinHeight=360;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var search=new TextBox{Name="ComponentCatalogSearch",PlaceholderText=T("InspectorComponentCatalogSearch"),MaxLength=180};
        var state=new ComboBox{Name="ComponentCatalogState",ItemsSource=new[]{T("InspectorComponentAll"),T("InspectorComponentConfigured"),T("InspectorComponentUnconfigured")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var favoritesOnly=new CheckBox{Name="ComponentCatalogFavoritesOnly",Content=T("InspectorFavoritesOnlyLabel")};
        var list=new ListBox{Name="ComponentCatalogRows"};
        list.ItemTemplate=new FuncDataTemplate<InspectorComponentChoice>((item,_)=>item is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=(isFavorite(item.Key)?"★ ":"")+item.Label,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},
                new TextBlock{Text=item.StateLabel,FontSize=11,Opacity=.85,TextWrapping=TextWrapping.Wrap}}});
        var count=new TextBlock{Name="ComponentCatalogCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
        var title=new TextBlock{Name="ComponentCatalogTitle",FontSize=19,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var description=new TextBlock{Name="ComponentCatalogDescription",TextWrapping=TextWrapping.Wrap,LineHeight=21};
        var explanation=new TextBlock{Name="ComponentCatalogExplanation",TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.8};
        var actualState=new TextBlock{Name="ComponentCatalogActualState",FontSize=12,Foreground=Brush.Parse("#FFC070"),TextWrapping=TextWrapping.Wrap};
        var favorite=new Button{Name="ComponentCatalogFavorite",IsVisible=false,HorizontalAlignment=HorizontalAlignment.Left};
        var favoriteStatus=new TextBlock{Name="ComponentCatalogFavoriteStatus",FontSize=11,TextWrapping=TextWrapping.Wrap};
        var apply=new Button{Name="ComponentCatalogOpen",Content=T("InspectorComponentCatalogOpen"),IsEnabled=false,IsDefault=true};apply.Classes.Add("primary");
        var cancel=new Button{Name="ComponentCatalogCancel",Content=T("Cancel"),IsCancel=true};
        var filters=new StackPanel{Spacing=6,Children={search,state,favoritesOnly}};
        var left=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=6,Children={filters}};
        Grid.SetRow(list,1);left.Children.Add(list);Grid.SetRow(count,2);left.Children.Add(count);
        var right=new StackPanel{Spacing=10,Margin=new Thickness(5),Children={title,actualState,description,explanation,favorite,favoriteStatus}};
        var detail=new ScrollViewer{Content=right,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var content=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("270,6,*"),ColumnSpacing=6,RowSpacing=8};
        var header=new TextBlock{Text=EditorLocalization.Format("InspectorComponentCatalogObject",entityName)+"\n"+T("InspectorComponentCatalogAllHelp"),TextWrapping=TextWrapping.Wrap};
        Grid.SetColumnSpan(header,3);content.Children.Add(header);
        var choices=StudioDialog.Section(T("InspectorComponentCatalogAllSections"),left);Grid.SetRow(choices,1);content.Children.Add(choices);
        StudioDialog.Divider(content,1,1,"ComponentCatalogDivider");
        var preview=StudioDialog.Section(T("InspectorComponentCatalogPurpose"),detail);Grid.SetRow(preview,1);Grid.SetColumn(preview,2);content.Children.Add(preview);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);content.Children.Add(footer);Content=content;
        string shownQuery="";int shownState=0;bool shownFavorites=false,filtering=false;InspectorComponentChoice[] displayed=[];
        bool Current()=>shownQuery==(search.Text??"")&&shownState==state.SelectedIndex&&shownFavorites==(favoritesOnly.IsChecked==true);
        bool CanFavorite(InspectorComponentChoice choice)=>InspectorWorkspacePreferences.FavoriteSections.Contains(choice.Key,StringComparer.Ordinal);
        void RefreshDetail()
        {
            if(!Current()||list.SelectedItem is not InspectorComponentChoice choice||!displayed.Contains(choice))
            {
                title.Text=T("InspectorComponentCatalogNoChoice");actualState.Text=description.Text=explanation.Text="";
                apply.IsEnabled=false;favorite.IsEnabled=favorite.IsVisible=false;return;
            }
            title.Text=choice.Label;description.Text=choice.Description;actualState.Text=choice.StateLabel;
            explanation.Text=T(choice.State==InspectorComponentState.Tool?"InspectorComponentCatalogGraphAction":
                choice.VisibleWithoutFilter?"InspectorComponentCatalogNavigateAction":"InspectorComponentCatalogSectionAction");
            bool active=isFavorite(choice.Key);
            favorite.Content=T(active?"StudioQuickFavoriteRemove":"StudioQuickFavoriteAdd");
            ToolTip.SetTip(favorite,T(active?"InspectorComponentFavoriteRemoveHelp":"InspectorComponentFavoriteAddHelp"));
            favorite.IsEnabled=favorite.IsVisible=CanFavorite(choice);
            apply.IsEnabled=choice.Command.IsEnabled;
        }
        void Filter()
        {
            if(filtering)return;
            filtering=true;
            try
            {
                shownQuery=search.Text??"";shownState=state.SelectedIndex;shownFavorites=favoritesOnly.IsChecked==true;
                var terms=shownQuery.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
                var prior=list.SelectedItem as InspectorComponentChoice;
                displayed=available.Where(item=>(!shownFavorites||isFavorite(item.Key))&&
                    (shownState==0||shownState==1&&(item.State is InspectorComponentState.Core or InspectorComponentState.Configured)||
                        shownState==2&&item.State==InspectorComponentState.NotConfigured)&&
                    terms.All(term=>item.Label.Contains(term,StringComparison.OrdinalIgnoreCase)||
                        item.Description.Contains(term,StringComparison.OrdinalIgnoreCase)||item.Key.Contains(term,StringComparison.OrdinalIgnoreCase)||
                        EditorLocalization.DialogContains(item.Key,term)||EditorLocalization.DialogContains(item.HelpKey,term))).ToArray();
                list.ItemsSource=displayed;
                list.SelectedItem=prior is not null&&displayed.Contains(prior)?prior:displayed.FirstOrDefault();
                count.Text=EditorLocalization.Format("InspectorComponentCatalogCount",displayed.Length,available.Length);
            }
            finally{filtering=false;}
            RefreshDetail();
        }
        search.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Filter();};
        state.SelectionChanged+=(_,_)=>Filter();favoritesOnly.IsCheckedChanged+=(_,_)=>Filter();
        list.SelectionChanged+=(_,_)=>{if(!filtering){favoriteStatus.Text="";RefreshDetail();}};
        favorite.Click+=(_,_)=>
        {
            if(!Current()||list.SelectedItem is not InspectorComponentChoice choice||!displayed.Contains(choice)||!CanFavorite(choice))return;
            bool saved=toggleFavorite(choice.Key);Filter();
            favoriteStatus.Text=T(saved?"StudioQuickFavoriteSaved":"InspectorWorkspaceSaveFailed");
        };
        apply.Click+=(_,_)=>{if(!Current()){Filter();return;}
            if(list.SelectedItem is InspectorComponentChoice choice&&displayed.Contains(choice)&&choice.Command.IsEnabled)Close(choice);};
        cancel.Click+=(_,_)=>Close(null);Opened+=(_,_)=>search.Focus();Filter();
    }
}
