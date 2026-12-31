using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>A discoverable description paired with the existing exact inspector command.</summary>
internal sealed record InspectorComponentChoice(string Key,string Label,string HelpKey,MenuItem Command)
{
    internal string Description=>EditorLocalization.Get(HelpKey);
}

/// <summary>Search only the currently available component sections, explain their effect, and return a reviewed command.</summary>
internal sealed class InspectorComponentCatalogWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal InspectorComponentCatalogWindow(string entityName,InspectorComponentChoice[] available)
    {
        Title=T("InspectorComponentCatalogTitle");Width=800;Height=520;MinWidth=570;MinHeight=360;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var search=new TextBox{Name="ComponentCatalogSearch",PlaceholderText=T("InspectorComponentCatalogSearch"),MaxLength=180};
        var list=new ListBox{Name="ComponentCatalogRows"};
        list.ItemTemplate=new FuncDataTemplate<InspectorComponentChoice>((item,_)=>item is null?null:
            new TextBlock{Text=item.Label,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold,Margin=new Thickness(3)});
        var count=new TextBlock{Name="ComponentCatalogCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
        var title=new TextBlock{Name="ComponentCatalogTitle",FontSize=19,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var description=new TextBlock{Name="ComponentCatalogDescription",TextWrapping=TextWrapping.Wrap,LineHeight=21};
        var explanation=new TextBlock{Name="ComponentCatalogExplanation",TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.8};
        var apply=new Button{Name="ComponentCatalogOpen",Content=T("InspectorComponentCatalogOpen"),IsEnabled=false,IsDefault=true};apply.Classes.Add("primary");
        var cancel=new Button{Name="ComponentCatalogCancel",Content=T("Cancel"),IsCancel=true};
        var left=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=6,Children={search}};
        Grid.SetRow(list,1);left.Children.Add(list);Grid.SetRow(count,2);left.Children.Add(count);
        var right=new StackPanel{Spacing=10,Margin=new Thickness(5),Children={title,description,explanation}};
        var detail=new ScrollViewer{Content=right,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var content=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("270,6,*"),ColumnSpacing=6,RowSpacing=8};
        var header=new TextBlock{Text=EditorLocalization.Format("InspectorComponentCatalogObject",entityName)+"\n"+T("InspectorComponentCatalogHelp"),TextWrapping=TextWrapping.Wrap};
        Grid.SetColumnSpan(header,3);content.Children.Add(header);
        var choices=StudioDialog.Section(T("InspectorComponentCatalogAvailable"),left);Grid.SetRow(choices,1);content.Children.Add(choices);
        StudioDialog.Divider(content,1,1,"ComponentCatalogDivider");
        var preview=StudioDialog.Section(T("InspectorComponentCatalogPurpose"),detail);Grid.SetRow(preview,1);Grid.SetColumn(preview,2);content.Children.Add(preview);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);content.Children.Add(footer);Content=content;
        string shownQuery="";InspectorComponentChoice[] displayed=[];
        void RefreshDetail()
        {
            if(list.SelectedItem is not InspectorComponentChoice choice||!displayed.Contains(choice))
            {title.Text=T("InspectorComponentCatalogNoChoice");description.Text=explanation.Text="";apply.IsEnabled=false;return;}
            title.Text=choice.Label;description.Text=choice.Description;
            explanation.Text=T(choice.Key=="OwnParameters"?"InspectorComponentCatalogGraphAction":"InspectorComponentCatalogSectionAction");
            apply.IsEnabled=choice.Command.IsEnabled;
        }
        void Filter()
        {
            shownQuery=search.Text??"";
            var terms=shownQuery.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var prior=list.SelectedItem as InspectorComponentChoice;
            displayed=available.Where(item=>terms.All(term=>item.Label.Contains(term,StringComparison.OrdinalIgnoreCase)||
                item.Description.Contains(term,StringComparison.OrdinalIgnoreCase)||item.Key.Contains(term,StringComparison.OrdinalIgnoreCase)||
                EditorLocalization.DialogContains(item.Key,term)||EditorLocalization.DialogContains(item.HelpKey,term))).ToArray();
            list.ItemsSource=displayed;
            list.SelectedItem=prior is not null&&displayed.Contains(prior)?prior:displayed.FirstOrDefault();
            count.Text=EditorLocalization.Format("InspectorComponentCatalogCount",displayed.Length,available.Length);RefreshDetail();
        }
        search.TextChanged+=(_,_)=>Filter();list.SelectionChanged+=(_,_)=>RefreshDetail();
        apply.Click+=(_,_)=>{if(shownQuery!=(search.Text??"")){Filter();return;}
            if(list.SelectedItem is InspectorComponentChoice choice&&displayed.Contains(choice)&&choice.Command.IsEnabled)Close(choice);};
        cancel.Click+=(_,_)=>Close(null);Opened+=(_,_)=>search.Focus();Filter();
    }
}
