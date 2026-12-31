using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal enum PrefabReviewState { Added, Removed, Changed, Unchanged }
internal sealed record PrefabReviewMember(Guid Id,ForgeSceneEntity? Before,ForgeSceneEntity? After,PrefabReviewState State)
{
    internal string Name=>After?.Name??Before?.Name??"";
}

/// <summary>Confirmation and before/after summary only; no file changes occur inside the window.</summary>
internal sealed class PrefabSourceReplaceWindow : Window
{
    /// <summary>Display the exact file and root identities, materialized values and changed component categories.</summary>
    internal PrefabSourceReplaceWindow(PrefabReplacementPlan plan, string? backupFile = null)
    {
        string T(string key)=>EditorLocalization.Get(key);
        string State(PrefabReviewState state)=>T("PrefabReviewState_"+state);
        bool branch=plan.Before.SchemaVersion==2;
        Title=T(backupFile is null?"ReplacePrefabTitle":"PrefabBackupRestoreTitle");
        Width=1120;Height=690;MinWidth=740;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("280,6,*"),RowSpacing=8,ColumnSpacing=5};
        var intro=new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("ReplacePrefabFile",plan.Before.Name,plan.FileName),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new SelectableTextBlock{Text=plan.Before.PrefabId.ToString("D"),FontSize=11,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=T(branch?(backupFile is null?"PrefabBranchReplaceHelp":"PrefabBranchBackupHelp"):
                (backupFile is null?"ReplacePrefabHelp":"PrefabBackupRestoreHelp")),TextWrapping=TextWrapping.Wrap}}};
        if(backupFile is not null)intro.Children.Add(new SelectableTextBlock{Text=EditorLocalization.Format("PrefabBackupChosen",backupFile),TextWrapping=TextWrapping.Wrap,FontSize=11});
        var header=StudioAssetCatalog.Surface(intro);Grid.SetColumnSpan(header,3);grid.Children.Add(header);
        var all=ReviewMembers(plan.Before,plan.After);
        var search=new TextBox{Name="PrefabReviewMemberSearch",PlaceholderText=T("PrefabReviewMemberSearchHint"),MaxLength=200};
        var filter=new ComboBox{Name="PrefabReviewMemberFilter",HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{
            T("PrefabReviewAll"),State(PrefabReviewState.Changed),State(PrefabReviewState.Added),State(PrefabReviewState.Removed),State(PrefabReviewState.Unchanged)},SelectedIndex=0};
        var rows=new ListBox{Name="PrefabReviewMembers",ItemTemplate=new FuncDataTemplate<PrefabReviewMember>((member,_)=>member is null?null:
            new StackPanel{Spacing=3,Children={
                new TextBlock{Text=member.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=member.Id.ToString("D"),FontSize=11,Opacity=.8},
                new TextBlock{Text=State(member.State),FontSize=11,Foreground=member.State==PrefabReviewState.Unchanged?Brushes.Gray:
                    member.State==PrefabReviewState.Removed?Brushes.Salmon:Brushes.MediumTurquoise}}})};
        var count=new TextBlock{Name="PrefabReviewMemberCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
        var whole=new Button{Name="PrefabReviewWhole",Content=T("PrefabReviewWhole"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var board=new Grid{RowDefinitions=new("Auto,Auto,*,Auto,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(filter,1);board.Children.Add(filter);Grid.SetRow(rows,2);board.Children.Add(rows);Grid.SetRow(count,3);board.Children.Add(count);
        Grid.SetRow(whole,4);board.Children.Add(whole);
        var members=StudioDialog.Section(T("PrefabReviewMembers"),board);Grid.SetRow(members,1);grid.Children.Add(members);
        StudioDialog.Divider(grid,1,1,"PrefabSourceReviewDivider");
        var beforeText=new TextBlock{Name="ReplacePrefabBeforeDetails",TextWrapping=TextWrapping.Wrap};
        var afterText=new TextBlock{Name="ReplacePrefabAfterDetails",TextWrapping=TextWrapping.Wrap};
        var changes=new SelectableTextBlock{Name="ReplacePrefabChanges",TextWrapping=TextWrapping.Wrap};
        var review=new Grid{RowDefinitions=new("*,Auto"),ColumnDefinitions=new("*,6,*"),RowSpacing=6,ColumnSpacing=5};
        review.Children.Add(StudioDialog.Section(T("ReplacePrefabBefore"),new ScrollViewer{Content=beforeText}));
        StudioDialog.Divider(review,1,0,"PrefabSourceSideDivider");
        var afterPanel=StudioDialog.Section(T(backupFile is null?"ReplacePrefabAfter":"PrefabBackupAfter"),new ScrollViewer{Content=afterText});
        Grid.SetColumn(afterPanel,2);review.Children.Add(afterPanel);
        var changePanel=StudioDialog.Section(T("ReplacePrefabComponentChanges"),new ScrollViewer{Content=changes,MaxHeight=135});
        Grid.SetColumnSpan(changePanel,3);Grid.SetRow(changePanel,1);review.Children.Add(changePanel);
        Grid.SetRow(review,1);Grid.SetColumn(review,2);grid.Children.Add(review);
        var confirm=new Button{Name="ReplacePrefabConfirm",Content=T(backupFile is null?"ReplacePrefabConfirm":"PrefabBackupRestoreConfirm"),IsEnabled=plan.Changed};
        confirm.Classes.Add("primary");
        var cancel=new Button{Name="ReplacePrefabCancel",Content=T("Cancel"),IsDefault=true,IsCancel=true};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,confirm}};
        Grid.SetRow(buttons,2);Grid.SetColumnSpan(buttons,3);grid.Children.Add(buttons);Content=grid;
        string fullBefore=branch?DescribeBranch(plan.Before):Snapshot(plan.Before.Root);
        string fullAfter=branch?DescribeBranch(plan.After):Snapshot(plan.After.Root);
        string fullChanges=branch?DescribeBranchChanges(plan.Before,plan.After):PrefabReviewText.Changes(plan.Before.Root,plan.After.Root);
        void Describe()
        {
            if(rows.SelectedItem is not PrefabReviewMember member)
            {beforeText.Text=fullBefore;afterText.Text=fullAfter;changes.Text=fullChanges+"\n\n"+T("PrefabReviewFilterOnly");return;}
            beforeText.Text=member.Before is {} previous?Snapshot(previous):T("PrefabReviewMemberMissing");
            afterText.Text=member.After is {} next?Snapshot(next):T("PrefabReviewMemberMissing");
            changes.Text=State(member.State)+" · "+member.Name+" · "+member.Id.ToString("D")+"\n"+
                (member.Before is {} a&&member.After is {} b?PrefabReviewText.Changes(a,b):T("PrefabReviewIdentityChange"))+"\n\n"+T("PrefabReviewFilterOnly");
        }
        void Filter()
        {
            var prior=(rows.SelectedItem as PrefabReviewMember)?.Id;string q=search.Text?.Trim()??"";
            var visible=all.Where(member=>(filter.SelectedIndex switch{1=>member.State==PrefabReviewState.Changed,2=>member.State==PrefabReviewState.Added,
                3=>member.State==PrefabReviewState.Removed,4=>member.State==PrefabReviewState.Unchanged,_=>true})&&
                (member.Name+" "+member.Before?.Name+" "+member.Id.ToString("D")+" "+State(member.State)).Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
            rows.ItemsSource=visible;rows.SelectedItem=prior.HasValue?visible.FirstOrDefault(member=>member.Id==prior):null;
            count.Text=EditorLocalization.Format("PrefabReviewShown",visible.Length,all.Length);Describe();
        }
        rows.SelectionChanged+=(_,_)=>Describe();search.TextChanged+=(_,_)=>Filter();filter.SelectionChanged+=(_,_)=>Filter();
        whole.Click+=(_,_)=>{rows.SelectedItem=null;Describe();};
        confirm.Click+=(_,_)=>{if(plan.Changed)Close(true);};cancel.Click+=(_,_)=>Close(false);Filter();
    }

    /// <summary>Pair members only by their exact stored UUIDs, including explicit additions and removals.</summary>
    internal static PrefabReviewMember[] ReviewMembers(ForgePrefabManifest before,ForgePrefabManifest after)
    {
        var old=before.OrderedEntities().ToDictionary(entity=>entity.Id);var next=after.OrderedEntities().ToDictionary(entity=>entity.Id);
        return next.Keys.Concat(old.Keys.Except(next.Keys)).Select(id=>
        {
            var a=old.GetValueOrDefault(id);var b=next.GetValueOrDefault(id);
            var state=a is null?PrefabReviewState.Added:b is null?PrefabReviewState.Removed:PrefabReviewText.Same(a,b)?PrefabReviewState.Unchanged:PrefabReviewState.Changed;
            return new PrefabReviewMember(id,a,b,state);
        }).ToArray();
    }

    /// <summary>Display one selected member's identity, parent, exact pose and materialized component types.</summary>
    private static string Snapshot(ForgeSceneEntity entity)=>entity.Id.ToString("D")+"\n"+
        EditorLocalization.Get("PrefabReviewParent")+": "+(entity.ParentId?.ToString("D")??"—")+"\n"+Describe(entity)+"\n"+
        string.Join("\n",entity.Components.Select(component=>component.TypeId));

    /// <summary>List the complete source in stored layer order, with exact poses, identities, parent links and component types.</summary>
    private static string DescribeBranch(ForgePrefabManifest manifest)
    {
        var members = manifest.OrderedEntities();
        var rows = new List<string> { EditorLocalization.Format("PrefabBranchSnapshotSummary", members.Length, manifest.RootIndex!.Value + 1) };
        for (int index = 0; index < members.Length; index++)
        {
            var entity = members[index];
            rows.Add(EditorLocalization.Format("PrefabBranchSnapshotRow", index + 1, entity.Id.ToString("D"),
                entity.ParentId?.ToString("D") ?? "—"));
            rows.Add(Describe(entity));
            rows.Add(string.Join(", ", entity.Components.Select(component => component.TypeId)));
        }
        return string.Join("\n", rows);
    }

    /// <summary>Report identity additions/removals and exact component changes for source UUIDs retained across revisions.</summary>
    private static string DescribeBranchChanges(ForgePrefabManifest before, ForgePrefabManifest after)
    {
        var previous = before.OrderedEntities().ToDictionary(entity => entity.Id);
        var next = after.OrderedEntities().ToDictionary(entity => entity.Id);
        var rows = new List<string> { EditorLocalization.Format("PrefabBranchChanges",
            next.Keys.Except(previous.Keys).Count(), previous.Keys.Except(next.Keys).Count(), previous.Count, next.Count) };
        foreach(var id in next.Keys.Except(previous.Keys))rows.Add(EditorLocalization.Format("PrefabReviewMemberAdded",next[id].Name,id));
        foreach(var id in previous.Keys.Except(next.Keys))rows.Add(EditorLocalization.Format("PrefabReviewMemberRemoved",previous[id].Name,id));
        foreach (var id in previous.Keys.Intersect(next.Keys))
        {
            var old = previous[id]; var updated = next[id];
            if (PrefabReviewText.Same(old,updated)) continue;
            rows.Add(updated.Name + " · " + id.ToString("D"));
            rows.Add(PrefabReviewText.Changes(old, updated));
        }
        return string.Join("\n", rows);
    }

    /// <summary>Summarize the root's independent placement and activity, using precise numeric values.</summary>
    private static string Describe(ForgeSceneEntity entity)
    {
        var pose = ForgeSceneTransform2D.Read(entity);
        string F(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        return EditorLocalization.Format("ReplacePrefabRootDetails", entity.Name, entity.Enabled ?
            EditorLocalization.Get("GroupAppearanceOn") : EditorLocalization.Get("GroupAppearanceOff"),
            F(pose.PositionX), F(pose.PositionY), F(pose.RotationDegrees), F(pose.ScaleX), F(pose.ScaleY));
    }

}
