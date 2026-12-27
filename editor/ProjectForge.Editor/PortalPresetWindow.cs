using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Explicit, searchable scene UUID destination for the portal mechanic. No scene writes here.</summary>
internal sealed class PortalPresetWindow : Window
{
    internal const int VisibleLimit = 256;
    private static string T(string key) => EditorLocalization.Get(key);
    internal PortalPresetWindow(ForgeSceneEntity entity, Guid? existing, PortalRepairWindow.Destination[] destinations)
    {
        Title = T("PresetPortalTitle"); Width=660; Height=430; MinWidth=420; MinHeight=320;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var target = new TextBlock { Text=PortalRepairWindow.Destination.Safe(entity.Name), FontSize=20, FontWeight=FontWeight.SemiBold };
        var current = new TextBlock { Text=existing is Guid id ? EditorLocalization.Format("PresetPortalCurrent",
            destinations.FirstOrDefault(row=>row.Id==id)?.ToString() ?? id.ToString("D")) : T("PresetPortalNone"), TextWrapping=TextWrapping.Wrap };
        var search = new TextBox { Name="PortalPresetSearch", PlaceholderText=T("PresetPortalSearch"), MaxLength=100 };
        var count = new TextBlock { Name="PortalPresetCount", Opacity=.8 };
        var list = new ListBox { Name="PortalPresetDestinations" };
        var preview = new TextBlock { Name="PortalPresetPreview", TextWrapping=TextWrapping.Wrap };
        var apply = new Button { Name="PortalPresetApply", Content=T("PresetPortalApply"), IsEnabled=false };
        var cancel = new Button { Name="PortalPresetCancel", Content=T("Cancel") };
        var header = new StackPanel { Spacing=7, Children={target,current,search,count} };
        var footerButtons = new StackPanel { Orientation=Orientation.Horizontal, Spacing=8, HorizontalAlignment=HorizontalAlignment.Right,
            Children={cancel,apply} };
        var footer = new StackPanel { Spacing=7, Children={preview,footerButtons} };
        var grid = new Grid { Margin=new Thickness(14), RowDefinitions=new("Auto,*,Auto"), RowSpacing=10 };
        grid.Children.Add(header); Grid.SetRow(list,1); grid.Children.Add(list); Grid.SetRow(footer,2); grid.Children.Add(footer);
        Content=grid;
        /// <summary>Only an explicit selected row in the filtered list is eligible.</summary>
        bool CanApply()=>list.SelectedItem is PortalRepairWindow.Destination row && list.Items.Contains(row) && destinations.Contains(row);
        void Update()
        {
            apply.IsEnabled=CanApply();
            preview.Text=list.SelectedItem is PortalRepairWindow.Destination row ? row.ToString() : T("PortalTargetMissing");
        }
        /// <summary>Search all candidates, materialize at most 256, and never implicitly choose a new destination.</summary>
        void Filter()
        {
            var previous=(list.SelectedItem as PortalRepairWindow.Destination)?.Id;
            string query=search.Text?.Trim()??"";
            var matches=destinations.Where(row=>row.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||
                row.File.Contains(query,StringComparison.OrdinalIgnoreCase)||row.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase)||
                row.Id.ToString("N").Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            var shown=matches.Take(VisibleLimit).ToArray();
            list.ItemsSource=shown;
            list.SelectedItem=shown.FirstOrDefault(row=>row.Id==previous);
            count.Text=EditorLocalization.Format("PresetIncomingJointCount",shown.Length,matches.Length,destinations.Length)+
                (shown.Length<matches.Length?" · "+T("DependencyRefine"):"");
            Update();
        }
        search.TextChanged+=(_,_)=>Filter();
        list.SelectionChanged+=(_,_)=>Update();
        apply.Click+=(_,_)=>{if(CanApply()&&list.SelectedItem is PortalRepairWindow.Destination row)Close(row);};
        cancel.Click+=(_,_)=>Close();
        Opened+=(_,_)=>search.Focus();
        Filter();
    }
}
