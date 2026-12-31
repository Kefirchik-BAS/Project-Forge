using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Review combined UUID selection without changing project state or saved local sets.</summary>
internal sealed class SelectionSetCombineWindow:Window
{
    internal SelectionSetCombineWindow(ForgeSceneManifest scene,Guid[] current,SceneSelectionSet[] sets,IReadOnlySet<Guid> hidden,IReadOnlySet<Guid> locked)
    {
        string T(string key)=>EditorLocalization.Get(key);
        Title=T("SelectionCombineTitle");Name="SceneSelectionCombineWindow";Width=800;Height=570;MinWidth=580;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var body=new Grid{Margin=new Thickness(14),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        body.Children.Add(new TextBlock{Text=T("SelectionCombineHelp"),TextWrapping=TextWrapping.Wrap,FontSize=12});
        var columns=new Grid{ColumnDefinitions=new ColumnDefinitions("300,6,*"),ColumnSpacing=5};
        columns.ColumnDefinitions[0].MinWidth=215;columns.ColumnDefinitions[2].MinWidth=260;
        StudioDialog.Divider(columns,1,0,"SelectionCombineDivider");Grid.SetRow(columns,1);body.Children.Add(columns);
        var sceneIds=scene.Entities.Select(e=>e.Id).ToHashSet();
        var mode=new ComboBox{Name="SelectionCombineMode",HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{
            T("SelectionCombineReplace"),T("SelectionCombineUnion"),T("SelectionCombineIntersect"),T("SelectionCombineSubtract"),
            T("SelectionCombineXor"),T("SelectionCombineAll")},SelectedIndex=0};
        var help=new TextBlock{Name="SelectionCombineModeHelp",TextWrapping=TextWrapping.Wrap,FontSize=11};
        var selected=new HashSet<Guid>();
        var checks=new StackPanel{Spacing=5};
        var controls=new List<(CheckBox Box,SceneSelectionSet Set)>();
        foreach(var set in sets)
        {
            int missing=set.ObjectIds.Count(id=>!sceneIds.Contains(id));
            var check=new CheckBox{Name="SelectionCombineSet",Tag=set.Id,IsEnabled=missing==0,
                Content=new TextBlock{Text=EditorLocalization.Format(missing==0?"SceneSelectionSetMenuRow":"SceneSelectionSetMissingRow",
                    set.Name,set.ObjectIds.Length,missing),TextWrapping=TextWrapping.Wrap}};
            controls.Add((check,set));checks.Children.Add(check);
        }
        var mark=new Button{Name="SelectionCombineMarkAll",Content=T("SelectionCombineMarkAll")};
        var clear=new Button{Name="SelectionCombineClear",Content=T("SelectionCombineClear")};
        var left=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,Auto,Auto,*"),RowSpacing=6};
        left.Children.Add(new TextBlock{Text=EditorLocalization.Format("SelectionCombineCurrent",current.Length),TextWrapping=TextWrapping.Wrap});
        Grid.SetRow(mode,1);left.Children.Add(mode);Grid.SetRow(help,2);left.Children.Add(help);
        var buttons=new WrapPanel{Children={mark,clear}};Grid.SetRow(buttons,3);left.Children.Add(buttons);
        var scroll=new ScrollViewer{Content=checks,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        Grid.SetRow(scroll,4);left.Children.Add(scroll);
        columns.Children.Add(StudioDialog.Section(T("SelectionCombineSets"),left));
        var search=new TextBox{Name="SelectionCombineSearch",PlaceholderText=T("GroupGeometrySearch")};
        var currentIds=current.ToHashSet();var byId=scene.Entities.ToDictionary(e=>e.Id);
        var rows=new ListBox{Name="SelectionCombineRows",ItemTemplate=new FuncDataTemplate<ForgeSceneEntity>((entity,_)=>entity is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=entity.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=entity.Id.ToString("D"),FontSize=11,Opacity=.8},
                new TextBlock{Text=Flags(entity),TextWrapping=TextWrapping.Wrap,FontSize=11}
            }})};
        var result=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),RowSpacing=5};result.Children.Add(search);
        Grid.SetRow(rows,1);result.Children.Add(rows);var section=StudioDialog.Section(T("SelectionCombinePreview"),result);
        Grid.SetColumn(section,2);columns.Children.Add(section);
        var status=new TextBlock{Name="SelectionCombineStatus",TextWrapping=TextWrapping.Wrap,FontSize=12};
        var apply=new Button{Name="SelectionCombineApply",Content=T("SelectionCombineApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="SelectionCombineCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new StackPanel{Spacing=5,Children={status,new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={apply,cancel}}}};
        Grid.SetRow(footer,2);body.Children.Add(footer);Content=body;
        SelectionSetCombineReview? review=null;
        string Flags(ForgeSceneEntity entity)=>(currentIds.Contains(entity.Id)?T("SelectionCombineKept"):T("SelectionCombineAdded"))+
            (hidden.Contains(entity.Id)?" · "+T("SceneObjectFindHidden"):"")+(locked.Contains(entity.Id)?" · "+T("SceneObjectFindLocked"):"")+
            (!entity.Enabled?" · "+T("SceneObjectFindDisabled"):"");
        void Filter()
        {
            string q=search.Text?.Trim()??"";
            rows.ItemsSource=review?.Ids.Select(id=>byId[id]).Where(entity=>(entity.Name+" "+entity.Id.ToString("D")+" "+Flags(entity))
                .Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray()??[];
        }
        void Refresh()
        {
            var operation=(SelectionSetCombineMode)Math.Max(0,mode.SelectedIndex);
            help.Text=T(operation switch{SelectionSetCombineMode.Replace=>"SelectionCombineReplaceHelp",
                SelectionSetCombineMode.Union=>"SelectionCombineUnionHelp",SelectionSetCombineMode.Intersect=>"SelectionCombineIntersectHelp",
                SelectionSetCombineMode.Subtract=>"SelectionCombineSubtractHelp",SelectionSetCombineMode.SymmetricDifference=>"SelectionCombineXorHelp",_=>"SelectionCombineAllHelp"});
            review=SelectionSetCombinePlan.Review(scene,current,sets.Where(set=>selected.Contains(set.Id)).ToArray(),operation);
            status.Text=review.Error is string error?T(error):EditorLocalization.Format("SelectionCombineSummary",review.Ids.Length,review.Added,review.Removed);
            apply.IsEnabled=review.CanApply&&!currentIds.SetEquals(review.Ids);Filter();
        }
        foreach(var (check,set) in controls)
            check.IsCheckedChanged+=(_,_)=>{if(check.IsChecked==true&&check.IsEnabled)selected.Add(set.Id);else selected.Remove(set.Id);Refresh();};
        mark.Click+=(_,_)=>{foreach(var (check,_) in controls)if(check.IsEnabled)check.IsChecked=true;};
        clear.Click+=(_,_)=>{foreach(var (check,_) in controls)check.IsChecked=false;};
        mode.SelectionChanged+=(_,_)=>Refresh();search.TextChanged+=(_,_)=>Filter();
        apply.Click+=(_,_)=>{if(review is {CanApply:true} shown&&apply.IsEnabled)
            Close(new SelectionSetCombineChoice((SelectionSetCombineMode)Math.Max(0,mode.SelectedIndex),selected.Order().ToArray(),shown.Ids));};
        cancel.Click+=(_,_)=>Close(null);Refresh();
    }
}
