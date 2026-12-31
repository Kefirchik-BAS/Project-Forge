using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Checkbox preview for local groups, with deliberate opt-in and no file writes.</summary>
internal sealed class PrefabOverrideResetWindow : Window
{
    /// <summary>Display all reset groups, preserve explicit marks across search, and return only those marks.</summary>
    internal PrefabOverrideResetWindow(PrefabOverrideResetPlan plan)
    {
        string T(string key) => EditorLocalization.Get(key);
        Title=T("PrefabResetTitle");Width=850;Height=570;MinWidth=560;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=8};
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("PrefabResetIdentity",plan.Entity.Name,plan.Source.Name),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new SelectableTextBlock{Text=plan.Entity.Id.ToString("D")+" · "+T("PrefabReviewSourceId")+": "+plan.Source.PrefabId.ToString("D"),FontSize=11,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=T("PrefabResetHelp"),TextWrapping=TextWrapping.Wrap}}});
        grid.Children.Add(header);
        var search=new TextBox{Name="PrefabResetSearch",PlaceholderText=T("PrefabResetSearchHint"),MaxLength=200};
        var marked=new CheckBox{Name="PrefabResetMarkedOnly",Content=T("PrefabResetMarkedOnly")};
        var toolbar=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=8,Children={search}};
        Grid.SetColumn(marked,1);toolbar.Children.Add(marked);Grid.SetRow(toolbar,1);grid.Children.Add(toolbar);
        var cards=new StackPanel{Spacing=6};
        var checks=new Dictionary<string,CheckBox>(StringComparer.Ordinal);
        var panels=new Dictionary<string,(Control Panel,string Search)>(StringComparer.Ordinal);
        foreach(var group in plan.Groups)
        {
            string label=T("PrefabGroup_"+group.Key);
            var box=new CheckBox{Content=label,Name="PrefabReset_"+group.Key,IsChecked=false,FontWeight=FontWeight.SemiBold};
            checks.Add(group.Key,box);
            var details=new List<string>();
            foreach(var type in group.Added)details.Add(EditorLocalization.Format("ReplacePrefabComponentAdded",type));
            foreach(var type in group.Removed)details.Add(EditorLocalization.Format("ReplacePrefabComponentRemoved",type));
            foreach(var type in group.Changed)details.Add(EditorLocalization.Format("ReplacePrefabComponentChanged",type));
            if(group.ValuesMatch)details.Add(T("PrefabResetValuesMatch"));
            var panel=StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={box,new SelectableTextBlock{
                Name="PrefabResetDetails_"+group.Key,Text=string.Join("\n",details),FontSize=11,Margin=new Thickness(24,0,0,0),TextWrapping=TextWrapping.Wrap}}});
            panels.Add(group.Key,(panel,group.Key+" "+label+" "+string.Join(" ",details)));cards.Children.Add(panel);
        }
        var body=StudioDialog.Section(T("ReplacePrefabComponentChanges"),new ScrollViewer{Content=cards});
        Grid.SetRow(body,2);grid.Children.Add(body);
        var count=new TextBlock{Name="PrefabResetMarkedCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
        var all=new Button{Content=T("PrefabResetSelectAll"),Name="PrefabResetSelectAll"};
        var clear=new Button{Content=T("PrefabResetClear"),Name="PrefabResetClear"};
        var apply=new Button{Content=T("PrefabResetApply"),Name="PrefabResetApply",IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Content=T("Cancel"),Name="PrefabResetCancel",IsDefault=true,IsCancel=true};
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var action in new[]{all,clear,cancel,apply}){action.Margin=new Thickness(4);actions.Children.Add(action);}
        var bottom=new StackPanel{Spacing=5,Children={count,new TextBlock{Text=T("PrefabResetFilterOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},actions}};
        Grid.SetRow(bottom,3);grid.Children.Add(bottom);Content=grid;
        void Filter()
        {
            string q=search.Text?.Trim()??"";
            foreach(var pair in panels)
                pair.Value.Panel.IsVisible=(marked.IsChecked!=true||checks[pair.Key].IsChecked==true)&&pair.Value.Search.Contains(q,StringComparison.OrdinalIgnoreCase);
            int selected=checks.Values.Count(box=>box.IsChecked==true);
            count.Text=EditorLocalization.Format("PrefabResetMarkedCount",selected,checks.Count,panels.Values.Count(p=>p.Panel.IsVisible));
            apply.IsEnabled=selected>0;clear.IsEnabled=selected>0;all.IsEnabled=selected<checks.Count;
        }
        foreach(var check in checks.Values)check.IsCheckedChanged+=(_,_)=>Filter();
        search.TextChanged+=(_,_)=>Filter();marked.IsCheckedChanged+=(_,_)=>Filter();
        all.Click+=(_,_)=>{foreach(var check in checks.Values)check.IsChecked=true;};
        clear.Click+=(_,_)=>{foreach(var check in checks.Values)check.IsChecked=false;};
        apply.Click+=(_,_)=>{if(checks.Values.Any(box=>box.IsChecked==true))Close(checks.Where(pair=>pair.Value.IsChecked==true).Select(pair=>pair.Key).ToArray());};
        cancel.Click+=(_,_)=>Close(null);Filter();
    }
}
