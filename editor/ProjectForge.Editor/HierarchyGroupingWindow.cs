using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>A compact preview of the new organizational parent and every selected branch root.</summary>
internal sealed class HierarchyGroupingWindow : Window
{
    internal HierarchyGroupingWindow(HierarchyGroupingPlan plan)
    {
        string T(string key) => EditorLocalization.Get(key);
        Title=T("HierarchyGroupTitle");Width=850;Height=560;MinWidth=650;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var body=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("290,6,*"),RowSpacing=8,ColumnSpacing=5};
        var help=StudioAssetCatalog.Surface(new TextBlock{Text=T("HierarchyGroupHelp"),TextWrapping=TextWrapping.Wrap});
        Grid.SetColumnSpan(help,3);body.Children.Add(help);
        var parent=plan.ParentId is Guid id?plan.Entities.Single(entity=>entity.Id==id):null;
        string parentName=parent is null?T("HierarchyRoot"):parent.Name;
        var name=new TextBox{Name="HierarchyGroupName",MaxLength=GroupRenamePlan.MaximumNameLength,
            Text=plan.DefaultName(T("HierarchyGroupDefaultName")),PlaceholderText=T("HierarchyGroupName")};
        Avalonia.Automation.AutomationProperties.SetName(name,T("HierarchyGroupName"));
        var issue=new TextBlock{Name="HierarchyGroupIssue",Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
        var roots=plan.Roots.Select(root=>root.Id).ToHashSet();
        var counts=roots.ToDictionary(id=>id,_=>0);
        var entities=plan.Entities.ToDictionary(entity=>entity.Id);
        foreach(var entity in plan.Entities)
            for(Guid? next=entity.Id;next is Guid current;next=entities[current].ParentId)
                if(roots.Contains(current)){counts[current]++;break;}
        var poses=plan.Roots.Select(ForgeSceneTransform2D.Read).ToArray();
        double centerX=poses.Average(p=>p.PositionX),centerY=poses.Average(p=>p.PositionY);
        var groupSummary=new TextBlock{Name="HierarchyGroupSummary",TextWrapping=TextWrapping.Wrap};
        var intro=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=EditorLocalization.Format("HierarchyGroupParent",parent is null?parentName:parentName+" · "+parent.Id.ToString("D")),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=T("HierarchyGroupName")},name,issue,
            new TextBlock{Text=EditorLocalization.Format("HierarchyGroupCount",plan.Roots.Length)},
            new TextBlock{Text=EditorLocalization.Format("HierarchyGroupDescendants",counts.Values.Sum()),TextWrapping=TextWrapping.Wrap},
            groupSummary}};
        var left=StudioDialog.Section(T("HierarchyGroupTitle"),intro);Grid.SetRow(left,1);body.Children.Add(left);
        StudioDialog.Divider(body,1,1,"StudioHierarchyGroupDivider");
        var search=new TextBox{Name="HierarchyGroupSearch",MaxLength=128,PlaceholderText=T("HierarchyGroupSearch")};
        var rows=new ListBox{Name="HierarchyGroupRoots",ItemsSource=plan.Roots};
        rows.ItemTemplate=new FuncDataTemplate<ForgeSceneEntity>((entity,_)=>entity is null?null:new StackPanel{Spacing=3,Margin=new Thickness(4),Children={
            new TextBlock{Text=entity.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=entity.Id.ToString("D"),FontSize=11,Opacity=.8},
            new TextBlock{Text=EditorLocalization.Format("HierarchyGroupBranchCount",counts[entity.Id]),FontSize=11,Opacity=.8}}});
        var count=new TextBlock{Name="HierarchyGroupShown",FontSize=11,Opacity=.8};
        var preview=new SelectableTextBlock{Name="HierarchyGroupPathPreview",TextWrapping=TextWrapping.Wrap};
        var detail=new Grid{RowDefinitions=new("Auto,*,Auto,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(rows,1);detail.Children.Add(rows);Grid.SetRow(count,2);detail.Children.Add(count);
        var panel=StudioAssetCatalog.Surface(preview);Grid.SetRow(panel,3);detail.Children.Add(panel);
        var right=StudioDialog.Section(T("HierarchyGroupPreview"),detail);Grid.SetColumn(right,2);Grid.SetRow(right,1);body.Children.Add(right);
        var apply=new Button{Name="HierarchyGroupApply",Content=T("HierarchyGroupApply"),IsEnabled=false};
        apply.Classes.Add("primary");
        var cancel=new Button{Name="HierarchyGroupCancel",Content=T("Cancel"),IsCancel=true};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetColumnSpan(actions,3);Grid.SetRow(actions,2);body.Children.Add(actions);Content=body;

        /// <summary>Show the exact old and new parent paths; descendant links and transforms are untouched.</summary>
        void RefreshPreview()
        {
            string next=name.Text?.Trim()??"";
            groupSummary.Text=EditorLocalization.Format("HierarchyGroupCenter",centerX,centerY);
            preview.Text=plan.NameError(next) is {} invalid?T(invalid):rows.SelectedItem is ForgeSceneEntity root?
                EditorLocalization.Format("HierarchyGroupPathChange",parentName+" / "+root.Name,
                    parentName+" / "+next+" / "+root.Name):T("StudioNavigationChoose");
        }
        /// <summary>Filter visible root review rows only; the plan continues to cover all branch roots.</summary>
        void Filter()
        {
            string query=search.Text?.Trim()??"";var previous=(rows.SelectedItem as ForgeSceneEntity)?.Id;
            var shown=plan.Roots.Where(root=>root.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||root.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            rows.ItemsSource=shown;rows.SelectedItem=shown.FirstOrDefault(root=>root.Id==previous)??shown.FirstOrDefault();
            count.Text=EditorLocalization.Format("HierarchyGroupShown",shown.Length,plan.Roots.Length);RefreshPreview();
        }
        search.TextChanged+=(_,_)=>Filter();rows.SelectionChanged+=(_,_)=>RefreshPreview();
        void Validate()
        {
            var error = plan.NameError(name.Text?.Trim() ?? "");
            apply.IsEnabled = error is null;
            issue.Text = error is null ? "" : T(error);
            RefreshPreview();
        }
        name.TextChanged += (_, _) => Validate();
        apply.Click += (_, _) =>
        {
            // Validate current raw field; delayed TextChanged must not authorize a previously valid name.
            var next = name.Text?.Trim() ?? "";
            if (plan.NameError(next) is null) Close(next); else Validate();
        };
        cancel.Click += (_, _) => Close();
        Opened += (_, _) => { name.Focus(); name.SelectAll(); };
        Filter();Validate();
    }
}
