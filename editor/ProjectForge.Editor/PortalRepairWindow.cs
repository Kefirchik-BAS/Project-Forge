using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Shows one explicit, reversible correction. A destination must be selected by the user.</summary>
internal sealed class PortalRepairWindow : Window
{
    internal sealed record Destination(Guid Id, string Name, string File, long Length, DateTime WriteUtc)
    {
        public override string ToString() => $"{Safe(Name)} ({Safe(File)}) · {Id:D}";
        internal static string Safe(string label) => new(label.Take(160).Select(ch => char.IsControl(ch) ||
            char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format ? ' ' : ch).ToArray());

        /// <summary>Capture the displayed identity and source revision metadata for revalidation.</summary>
        internal static Destination FromScene(ForgeSceneManifest scene)
        {
            var info = new FileInfo(scene.SceneFilePath);
            if ((info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException("A portal destination must be a regular scene file.");
            return new(scene.SceneId, scene.Name, info.Name, info.Length, info.LastWriteTimeUtc);
        }
    }

    internal PortalRepairWindow(ForgeSceneEntity entity, Guid old, Destination[] choices)
    {
        string T(string key)=>EditorLocalization.Get(key);
        Title=T("InspectRepairPortalTitle");Width=930;Height=495;MinWidth=650;MinHeight=350;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("*,6,*"),RowSpacing=8,ColumnSpacing=5};
        var before=new TextBlock{Text=EditorLocalization.Format("InspectRepairPortalFrom",Destination.Safe(entity.Name),entity.Id,old),
            TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={before,new TextBlock{Text=T("InspectRepairPortalHelp"),TextWrapping=TextWrapping.Wrap}}});
        Grid.SetColumnSpan(header,3);grid.Children.Add(header);
        var search=new TextBox{Name="PortalRepairSearch",PlaceholderText=T("ArchiveSearchHint"),MaxLength=200};
        var list=new ComboBox{Name="PortalRepairDestination",ItemsSource=choices,PlaceholderText=T("InspectRepairPortalPick"),
            SelectedIndex=-1,HorizontalAlignment=HorizontalAlignment.Stretch,MaxDropDownHeight=330};
        var cards=new ListBox{Name="PortalRepairRows",ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<Destination>((row,_)=>row is null?null:
            new StackPanel{Spacing=3,Children={new TextBlock{Text=Destination.Safe(row.Name),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=Destination.Safe(row.File),FontSize=11,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=row.Id.ToString("D"),FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap}}})};
        var count=new TextBlock{Name="PortalRepairCount",FontSize=11};
        var board=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(list,1);board.Children.Add(list);Grid.SetRow(cards,2);board.Children.Add(cards);Grid.SetRow(count,3);board.Children.Add(count);
        var catalog=StudioDialog.Section(T("PortalRepairCatalog"),board);Grid.SetRow(catalog,1);grid.Children.Add(catalog);
        StudioDialog.Divider(grid,1,1,"PortalRepairDivider");
        var after=new TextBlock{Name="PortalRepairAfter",TextWrapping=TextWrapping.Wrap};
        var revision=new SelectableTextBlock{Name="PortalRepairRevision",TextWrapping=TextWrapping.Wrap,FontSize=11};
        var review=StudioDialog.Section(T("PortalRepairReview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={after,revision}}});
        Grid.SetRow(review,1);Grid.SetColumn(review,2);grid.Children.Add(review);
        var apply=new Button{Name="PortalRepairApply",Content=T("InspectRepairPortalApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="PortalRepairCancel",Content=T("Cancel"),IsCancel=true};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};
        Grid.SetRow(buttons,2);Grid.SetColumnSpan(buttons,3);grid.Children.Add(buttons);Content=grid;
        bool synchronizing=false;
        void Select(Destination? destination)
        {
            if(synchronizing)return;
            synchronizing=true;
            try
            {
                list.SelectedItem=destination;cards.SelectedItem=destination;apply.IsEnabled=destination is not null;
                after.Text=destination is null?T("InspectRepairPortalPick"):EditorLocalization.Format("InspectRepairPortalTo",destination.ToString());
                revision.Text=destination is null?"":EditorLocalization.Format("PortalRepairRevision",destination.Length,
                    destination.WriteUtc.ToString("yyyy-MM-dd HH:mm:ss 'UTC'",System.Globalization.CultureInfo.InvariantCulture));
            }
            finally{synchronizing=false;}
        }
        void Filter()
        {
            var previous=list.SelectedItem as Destination;string q=search.Text?.Trim()??"";
            var visible=choices.Where(row=>row.ToString().Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
            synchronizing=true;
            try{list.ItemsSource=visible;cards.ItemsSource=visible;}
            finally{synchronizing=false;}
            Select(visible.FirstOrDefault(row=>row==previous));
            count.Text=EditorLocalization.Format("PrefabReviewShown",visible.Length,choices.Length);
        }
        search.TextChanged+=(_,_)=>Filter();list.SelectionChanged+=(_,_)=>Select(list.SelectedItem as Destination);
        cards.SelectionChanged+=(_,_)=>Select(cards.SelectedItem as Destination);
        apply.Click+=(_,_)=>{if(apply.IsEnabled&&list.SelectedItem is Destination chosen&&choices.Contains(chosen))Close(chosen);};
        cancel.Click+=(_,_)=>Close();Filter();
    }
}
