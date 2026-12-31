using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Read-only batch preview; all selected changes are confirmed together, or none are applied.</summary>
internal sealed class PrefabBatchRefreshWindow : Window
{
    internal PrefabBatchRefreshWindow(PrefabBatchRefreshPlan plan, int locked, int independent)
    {
        string T(string key)=>EditorLocalization.Get(key);
        string RowText(PrefabBatchRefreshRow row)=>EditorLocalization.Format("PrefabBatchRow",row.Before.Name,row.Before.Id.ToString("D"),
            row.Result.SourceName,row.Result.Updated,row.Result.Overrides,T(row.Changed?"PrefabBatchWillChange":"PrefabBatchNoChange"));
        Title=T("PrefabBatchTitle");Width=980;Height=570;MinWidth=650;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("*,6,*"),RowSpacing=8,ColumnSpacing=5};
        var summary=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Name="PrefabBatchSummary",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold,
                Text=EditorLocalization.Format("PrefabBatchSummary",plan.Rows.Length,plan.Changed,plan.Rows.Sum(row=>row.Result.Updated),
                    plan.Rows.Sum(row=>row.Result.Overrides),locked,independent)},
            new TextBlock{Text=T("PrefabBatchHelp"),TextWrapping=TextWrapping.Wrap}}});
        Grid.SetColumnSpan(summary,3);grid.Children.Add(summary);
        var search=new TextBox{Name="PrefabBatchSearch",PlaceholderText=T("PrefabBatchSearchHint"),MaxLength=200};
        var filter=new ComboBox{Name="PrefabBatchFilter",HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{
            T("PrefabReviewAll"),T("PrefabBatchWillChange"),T("PrefabBatchNoChange"),T("PrefabReviewLocalOverrides")},SelectedIndex=0};
        var rows=new ListBox{Name="PrefabBatchRows",ItemTemplate=new FuncDataTemplate<PrefabBatchRefreshRow>((row,_)=>row is null?null:
            new StackPanel{Spacing=3,Children={
                new TextBlock{Text=row.Before.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=row.Before.Id.ToString("D"),FontSize=11,Opacity=.85},
                new TextBlock{Text=EditorLocalization.Format("PrefabBatchCardSummary",row.Result.SourceName,row.Result.Updated,row.Result.Overrides,T(row.Changed?"PrefabBatchWillChange":"PrefabBatchNoChange")),FontSize=11,TextWrapping=TextWrapping.Wrap}}})};
        var count=new TextBlock{Name="PrefabBatchCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
        var left=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(filter,1);left.Children.Add(filter);Grid.SetRow(rows,2);left.Children.Add(rows);Grid.SetRow(count,3);left.Children.Add(count);
        var catalog=StudioDialog.Section(T("PrefabBatchTitle"),left);Grid.SetRow(catalog,1);grid.Children.Add(catalog);
        StudioDialog.Divider(grid,1,1,"PrefabBatchReviewDivider");
        var detail=new SelectableTextBlock{Name="PrefabBatchDetails",TextWrapping=TextWrapping.Wrap};
        var right=StudioDialog.Section(T("ReplacePrefabComponentChanges"),new ScrollViewer{Content=detail});
        Grid.SetRow(right,1);Grid.SetColumn(right,2);grid.Children.Add(right);
        var apply=new Button{Name="PrefabBatchApply",Content=T("PrefabBatchApply"),IsEnabled=plan.Changed>0};apply.Classes.Add("primary");
        var cancel=new Button{Name="PrefabBatchCancel",Content=T("Cancel"),IsDefault=true,IsCancel=true};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};
        Grid.SetRow(actions,2);Grid.SetColumnSpan(actions,3);grid.Children.Add(actions);Content=grid;
        void Describe()
        {
            if(rows.SelectedItem is not PrefabBatchRefreshRow row)
            {detail.Text=T("PrefabBatchSelectFirst");return;}
            string identity=row.Before.PrefabInstance?.PrefabId.ToString("D")??"—";
            detail.Text=RowText(row)+"\n"+T("PrefabReviewSourceId")+": "+identity+"\n\n"+
                PrefabReviewText.Changes(row.Before,row.Result.Entity)+"\n\n"+
                T("PrefabReviewFilterOnly");
        }
        void Filter()
        {
            Guid? prior=(rows.SelectedItem as PrefabBatchRefreshRow)?.Before.Id;
            string q=search.Text?.Trim()??"";
            var visible=plan.Rows.Where(row=>(filter.SelectedIndex switch{1=>row.Changed,2=>!row.Changed,3=>row.Result.Overrides>0,_=>true})&&
                (RowText(row)+" "+row.Before.PrefabInstance?.PrefabId.ToString("D")).Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
            rows.ItemsSource=visible;rows.SelectedItem=visible.FirstOrDefault(row=>row.Before.Id==prior)??visible.FirstOrDefault();
            count.Text=EditorLocalization.Format("PrefabReviewShown",visible.Length,plan.Rows.Length)+" · "+T("PrefabReviewFilterOnly");Describe();
        }
        rows.SelectionChanged+=(_,_)=>Describe();filter.SelectionChanged+=(_,_)=>Filter();search.TextChanged+=(_,_)=>Filter();
        apply.Click+=(_,_)=>{if(plan.Changed>0)Close(true);};cancel.Click+=(_,_)=>Close(false);Filter();
    }
}
