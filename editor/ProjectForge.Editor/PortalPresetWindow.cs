using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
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
        Title = T("PresetPortalTitle"); Width=860; Height=540; MinWidth=620; MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var target = new TextBlock { Text=EditorLocalization.Format("PortalPresetObject",PortalRepairWindow.Destination.Safe(entity.Name),entity.Id.ToString("D")), TextWrapping=TextWrapping.Wrap };
        var current = new TextBlock { Text=existing is Guid id ? EditorLocalization.Format("PresetPortalCurrent",
            destinations.FirstOrDefault(row=>row.Id==id)?.ToString() ?? id.ToString("D")) : T("PresetPortalNone"), TextWrapping=TextWrapping.Wrap };
        string? reviewedQuery=null;
        var search = new TextBox { Name="PortalPresetSearch", PlaceholderText=T("PresetPortalSearch"), MaxLength=100 };
        var count = new TextBlock { Name="PortalPresetCount", Opacity=.8 };
        var list = new ListBox { Name="PortalPresetDestinations" };
        var proposed = new TextBlock { Name="PortalPresetProposedTitle",FontSize=16,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap };
        list.ItemTemplate=new FuncDataTemplate<PortalRepairWindow.Destination>((row,_)=>row is null?null:new StackPanel
        {Margin=new Thickness(4),Spacing=3,Children={new TextBlock{Text=PortalRepairWindow.Destination.Safe(row.Name),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=PortalRepairWindow.Destination.Safe(row.File),FontSize=11,Opacity=.7,TextWrapping=TextWrapping.Wrap}}});
        var preview = new TextBlock { Name="PortalPresetPreview", TextWrapping=TextWrapping.Wrap };
        var apply = new Button { Name="PortalPresetApply", Content=T("PresetPortalApply"), IsEnabled=false };
        var cancel = new Button { Name="PortalPresetCancel", Content=T("Cancel") };
        apply.Classes.Add("primary");
        cancel.IsCancel=true;
        var footerButtons = new StackPanel { Orientation=Orientation.Horizontal, Spacing=8, HorizontalAlignment=HorizontalAlignment.Right,
            Children={cancel,apply} };
        var detail=new StackPanel{Spacing=8,Children={
            StudioDialog.Section(T("PortalPresetBefore"),current),
            StudioDialog.Section(T("PortalPresetAfter"),preview),
            new TextBlock{Text=T("PortalPresetIdentityHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.8}}};
        Content=StudioAssetCatalog.Build(this,Title,target,search,search,list,count,proposed,detail,footerButtons,"StudioPortalPreset");
        /// <summary>Only an explicit selected row in the filtered list is eligible.</summary>
        bool CanApply()=>reviewedQuery==(search.Text?.Trim()??"") && list.SelectedItem is PortalRepairWindow.Destination row && list.Items.Contains(row) && destinations.Contains(row);
        void Update()
        {
            apply.IsEnabled=CanApply();
            if(list.SelectedItem is PortalRepairWindow.Destination row)
            {
                proposed.Text=PortalRepairWindow.Destination.Safe(row.Name);
                preview.Text=row.ToString();
            }
            else{proposed.Text=T("PortalTargetMissing");preview.Text=T("PortalPresetChooseExplicitly");}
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
            reviewedQuery=query;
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
