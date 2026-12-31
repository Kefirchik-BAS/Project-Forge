using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Exact authored C# reference, not a loaded type or executable.</summary>
internal sealed record GroupBindingRemovalRow(Guid Id,string Name,string? ClassName,string Parameters,bool Bridge,string? Blocked)
{
    internal bool Remove=>ClassName is not null&&Blocked is null;
}
internal sealed record GroupBindingRemovalReview(GroupBindingRemovalRow[] Rows,ForgeSceneManifest Scene)
{
    internal bool CanApply=>Rows.Any(row=>row.Remove)&&Rows.All(row=>row.Blocked is null);
}

/// <summary>Detach selected authored C# references atomically, retaining script files and other components.</summary>
internal static class GroupBindingRemovalPlan
{
    internal static GroupBindingRemovalReview Review(ForgeSceneManifest scene,ForgeSceneEntity[] selected,
        IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden,GroupComponentRemovalGuard guard)
    {
        if(selected.Length is <2 or >SceneCSharpBehaviour.MaximumBindings||selected.Select(e=>e.Id).Distinct().Count()!=selected.Length)
            throw new InvalidDataException(EditorLocalization.Get("GroupBindingRemoveLimit"));
        var actual=scene.Entities.ToDictionary(e=>e.Id);
        if(selected.Any(e=>!actual.TryGetValue(e.Id,out var current)||!ReferenceEquals(e,current)))
            throw new InvalidDataException(EditorLocalization.Get("GroupParameterStale"));
        var rows=selected.Select(entity=>
        {
            var binding=SceneCSharpBehaviour.Read(entity);
            if(binding is null)return new GroupBindingRemovalRow(entity.Id,entity.Name,null,"",false,null);
            string? blocked=locked.Contains(entity.Id)||hidden.Contains(entity.Id)?"GroupColliderProtected":
                entity.PrefabInstance is not null?"GroupColliderLinked":
                !guard.Known?"GroupEffectRemoveGraphUnavailable":
                guard.References.Contains(entity.Id)?"GroupBindingRemoveReferenced":null;
            return new GroupBindingRemovalRow(entity.Id,entity.Name,binding.Value.ClassName,binding.Value.ParameterSummary,
                binding.Value.GraphBridge,blocked);
        }).ToArray();
        if(rows.Any(row=>row.Blocked is not null)||!rows.Any(row=>row.Remove))return new(rows,scene);
        var ids=rows.Where(row=>row.Remove).Select(row=>row.Id).ToHashSet();
        var updated=scene.Entities.Select(entity=>ids.Contains(entity.Id)?SceneCSharpBehaviour.Write(entity,null):entity).ToArray();
        ProjectService.ValidateLinkedPrefabScene(updated);
        return new(rows,scene with{Entities=updated});
    }
}

/// <summary>Read-only review of exact classes, bridge state and parameters that will be detached.</summary>
internal sealed class GroupBindingRemovalWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal GroupBindingRemovalWindow(GroupBindingRemovalReview review)
    {
        Title=T("GroupBindingRemoveTitle");Width=930;Height=620;MinWidth=680;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var search=new TextBox{Name="GroupBindingRemoveSearch",MaxLength=280,PlaceholderText=T("GroupBindingRemoveSearchHint")};
        var filter=new ComboBox{Name="GroupBindingRemoveFilter",HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0,
            ItemsSource=new[]{T("GroupColliderAll"),T("GroupBindingRemoveEligible"),T("GroupColliderBlocked"),T("GroupBindingRemoveMissing")}};
        var list=new ListBox{Name="GroupBindingRemoveRows"};
        var shown=new TextBlock{Name="GroupBindingRemoveShown",FontSize=11};
        var detail=new SelectableTextBlock{Name="GroupBindingRemoveDetails",TextWrapping=TextWrapping.Wrap};
        var apply=new Button{Name="GroupBindingRemoveApply",Content=T("GroupBindingRemoveApply"),IsEnabled=review.CanApply};apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupBindingRemoveCancel",Content=T("Cancel"),IsCancel=true};
        string State(GroupBindingRemovalRow row)=>row.Blocked is {} blocked?T(blocked):row.Remove?T("GroupBindingRemoveEligible"):T("GroupBindingRemoveMissing");
        list.ItemTemplate=new FuncDataTemplate<GroupBindingRemovalRow>((row,_)=>
        {
            if(row is null)return null;
            var state=new TextBlock{Text=State(row),FontSize=11,TextWrapping=TextWrapping.Wrap};
            if(row.Blocked is not null)state.Foreground=Brushes.Gold;
            return new StackPanel{Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=row.Name+" · "+row.Id,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},
                new TextBlock{Text=row.ClassName??T("GroupBindingRemoveMissing"),FontSize=12,TextWrapping=TextWrapping.Wrap},state}};
        });
        void Select()
        {
            var row=list.SelectedItem as GroupBindingRemovalRow;
            detail.Text=row is null?"":row.Name+" · "+row.Id+"\n"+State(row)+(row.ClassName is null?"":"\n\n"+
                EditorLocalization.Format("GroupBindingRemoveClass",row.ClassName)+"\n"+
                T(row.Bridge?"GroupBindingRemoveBridgeOn":"GroupBindingRemoveBridgeOff")+"\n\n"+
                T("GroupBindingRemoveParams")+"\n"+(row.Parameters.Length==0?T("GroupBindingRemoveNoParams"):row.Parameters.Replace(", ","\n",StringComparison.Ordinal)));
        }
        void Filter()
        {
            string query=search.Text?.Trim()??"";Guid? prior=(list.SelectedItem as GroupBindingRemovalRow)?.Id;
            var rows=review.Rows.Where(row=>(row.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||
                row.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase)||(row.ClassName?.Contains(query,StringComparison.OrdinalIgnoreCase)??false))&&
                (filter.SelectedIndex switch{1=>row.Remove,2=>row.Blocked is not null,3=>row.ClassName is null,_=>true})).ToArray();
            list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(row=>row.Id==prior)??rows.FirstOrDefault();
            shown.Text=EditorLocalization.Format("GroupColliderShown",rows.Length,review.Rows.Length);Select();
        }
        search.TextChanged+=(_,_)=>Filter();filter.SelectionChanged+=(_,_)=>Filter();list.SelectionChanged+=(_,_)=>Select();
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("GroupBindingRemoveCount",review.Rows.Count(row=>row.Remove),
                review.Rows.Count(row=>row.Blocked is not null),review.Rows.Count(row=>row.ClassName is null)),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=T("GroupBindingRemoveHelp"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=T("GroupColliderRemoveBlockedHelp"),Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap,IsVisible=review.Rows.Any(row=>row.Blocked is not null)}}});
        var left=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(filter,1);left.Children.Add(filter);Grid.SetRow(list,2);left.Children.Add(list);Grid.SetRow(shown,3);left.Children.Add(shown);
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("1.2*,6,*"),RowSpacing=8,ColumnSpacing=6};
        Grid.SetColumnSpan(header,3);grid.Children.Add(header);var leftSection=StudioDialog.Section(T("GroupColliderResults"),left);
        Grid.SetRow(leftSection,1);grid.Children.Add(leftSection);StudioDialog.Divider(grid,1,1,"GroupBindingRemoveDivider");
        var right=StudioDialog.Section(T("GroupBindingRemoveDetailHeading"),new ScrollViewer{Content=detail});
        Grid.SetColumn(right,2);Grid.SetRow(right,1);grid.Children.Add(right);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetColumnSpan(footer,3);Grid.SetRow(footer,2);grid.Children.Add(footer);
        cancel.Click+=(_,_)=>Close(false);apply.Click+=(_,_)=>{if(review.CanApply)Close(true);};
        Content=grid;Filter();
    }
}
