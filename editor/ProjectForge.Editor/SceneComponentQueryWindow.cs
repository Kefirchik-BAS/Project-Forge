using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Review authored components by stable type IDs, including unknown extension components.</summary>
internal sealed class SceneComponentQueryWindow : Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    private static readonly string[] Common = ["forge.sprite2d","forge.collider2d.box","forge.material2d",
        "forge.sprite_animation2d","forge.csharp_behaviour2d","forge.point_light2d","forge.particle_emitter2d","forge.sprite_region2d"];

    /// <summary>All positive and negative requirements must hold. Never infer a component from an object name.</summary>
    internal static bool Matches(ForgeSceneEntity entity,IReadOnlyDictionary<string,bool> requirements) =>
        requirements.All(pair=>entity.Components.Any(c=>c.TypeId==pair.Key)==pair.Value);

    /// <summary>Compose a selection without changing component data or reordering the scene.</summary>
    internal static Guid[] Combine(Guid[] selected,Guid[] matches,int mode)=>mode switch
    {
        1=>selected.Union(matches).ToArray(),
        2=>selected.Except(matches).ToArray(),
        _=>matches
    };

    internal SceneComponentQueryWindow(ForgeSceneManifest scene,Guid[] selected,HashSet<Guid> hidden,HashSet<Guid> locked)
    {
        Title=T("ComponentQueryTitle");
        Width=880; Height=580; MinWidth=680; MinHeight=430;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var ids=selected.ToHashSet();
        var byId=scene.Entities.ToDictionary(e=>e.Id);
        var scope=new CheckBox { Content=T("ComponentQuerySelected")+" ("+ids.Count+")", IsChecked=ids.Count>1, IsEnabled=ids.Count>0 };
        var exclude=new CheckBox { Content=T("SimilarSceneExclude"),IsChecked=true };
        var search=new TextBox { PlaceholderText=T("HierarchySearch"), MaxLength=160 };
        ToolTip.SetTip(search,T("HierarchySearchHelp"));
        var filters=new StackPanel { Spacing=4 };
        var requirements=new Dictionary<string,bool>(StringComparer.Ordinal);
        var counts=new Dictionary<string,TextBlock>();
        var fields=new List<ComboBox>();
        var choices=new[]{T("ComponentQueryAny"),T("ComponentQueryHas"),T("ComponentQueryMissing")};
        var mode=new ComboBox { ItemsSource=new[]{T("SimilarSceneApply"),T("ComponentQueryAdd"),T("ComponentQueryRemove")},
            SelectedIndex=0, HorizontalAlignment=HorizontalAlignment.Stretch };
        var status=new TextBlock { TextWrapping=TextWrapping.Wrap, Foreground=Brushes.Gold };
        var rows=new ListBox { Name="ComponentQueryResults", SelectionMode=SelectionMode.Single };
        rows.ItemTemplate=new FuncDataTemplate<ForgeSceneEntity>((entity,_)=>{
            if(entity is null)return new TextBlock();
            var state=(hidden.Contains(entity.Id)?" · "+T("ComponentQueryHidden"):"")+
                (locked.Contains(entity.Id)?" · "+T("ComponentQueryLocked"):"");
            var item=new StackPanel { Children={
                new TextBlock { Text=HierarchySearch2D.PathOf(entity,byId)+state,TextWrapping=TextWrapping.Wrap },
                new TextBlock { Text=entity.Id.ToString("D"),FontSize=11,Opacity=.7 } } };
            ToolTip.SetTip(item,string.Join("\n",entity.Components.Select(c=>SceneSimilarSelectionWindow.ComponentLabel(c.TypeId))));
            return item;
        });
        var apply=new Button { Name="ComponentQueryApply", Content=T("ComponentQueryApply") };
        apply.Classes.Add("primary");
        var reset=new Button { Content=T("ComponentQueryReset") };
        var cancel=new Button { Content=T("Cancel"), IsCancel=true };
        Guid[] result=[];
        bool resetting=false;

        // Count each component once per object within the search scope, before applying requirements.
        void Review()
        {
            if(resetting)return;
            var predicate=HierarchySearch2D.Create(scene.Entities,search.Text??"");
            var candidates=scene.Entities.Where(e=>(scope.IsChecked!=true||ids.Contains(e.Id)) &&
                (exclude.IsChecked!=true||(!hidden.Contains(e.Id)&&!locked.Contains(e.Id))) && predicate(e)).ToArray();
            var totals=candidates.SelectMany(e=>e.Components.Select(c=>c.TypeId).Distinct(StringComparer.Ordinal))
                .GroupBy(type=>type).ToDictionary(group=>group.Key,group=>group.Count());
            foreach(var (type,label) in counts)label.Text=totals.GetValueOrDefault(type).ToString();
            var matched=candidates.Where(e=>Matches(e,requirements)).ToArray();
            rows.ItemsSource=matched;
            result=Combine(selected,matched.Select(e=>e.Id).ToArray(),mode.SelectedIndex);
            status.Text=EditorLocalization.Format("ComponentQueryCount",matched.Length,candidates.Length,result.Length);
            apply.IsEnabled=matched.Length>0&&!ids.SetEquals(result);
        }

        foreach(var type in Common.Concat(scene.Entities.SelectMany(e=>e.Components).Select(c=>c.TypeId))
            .Where(t=>!string.IsNullOrEmpty(t)&&t!="forge.transform2d").Distinct(StringComparer.Ordinal))
        {
            var label=SceneSimilarSelectionWindow.ComponentLabel(type);
            var row=new Grid { ColumnDefinitions=new("*,Auto,106"), ColumnSpacing=6 };
            var title=new TextBlock { Text=label,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center };
            var count=new TextBlock { VerticalAlignment=VerticalAlignment.Center,Opacity=.8 };
            var field=new ComboBox { ItemsSource=choices,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch };
            Avalonia.Automation.AutomationProperties.SetName(field,label);
            ToolTip.SetTip(title,type);
            counts.Add(type,count); fields.Add(field);
            field.SelectionChanged+=(_,_)=>{
                if(field.SelectedIndex<=0)requirements.Remove(type);
                else requirements[type]=field.SelectedIndex==1;
                Review();
            };
            row.Children.Add(title);Grid.SetColumn(count,1);row.Children.Add(count);
            Grid.SetColumn(field,2);row.Children.Add(field);filters.Children.Add(row);
        }
        reset.Click+=(_,_)=>{
            resetting=true;
            foreach(var field in fields)field.SelectedIndex=0;
            requirements.Clear();search.Text="";
            resetting=false;Review();
        };
        search.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Review();};
        scope.IsCheckedChanged+=(_,_)=>Review();exclude.IsCheckedChanged+=(_,_)=>Review();
        mode.SelectionChanged+=(_,_)=>Review();
        apply.Click+=(_,_)=>{if(apply.IsEnabled)Close(result);};
        cancel.Click+=(_,_)=>Close(null);
        var layout=new Grid { Margin=new Thickness(12),ColumnDefinitions=new("350,6,*"),RowDefinitions=new("*,Auto"),RowSpacing=8,ColumnSpacing=6 };
        layout.ColumnDefinitions[0].MinWidth=275;layout.ColumnDefinitions[2].MinWidth=260;
        var left=new Grid { RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5 };
        left.Children.Add(scope);Grid.SetRow(exclude,1);left.Children.Add(exclude);
        var scroll=new ScrollViewer { Content=filters,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll,2);left.Children.Add(scroll);Grid.SetRow(reset,3);left.Children.Add(reset);
        layout.Children.Add(StudioDialog.Section(T("ComponentQueryTitle"),left));
        StudioDialog.Divider(layout,1,0,"ComponentQueryDivider");
        var right=new Grid { RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=6,Children={search} };
        Grid.SetRow(status,1);right.Children.Add(status);Grid.SetRow(rows,2);right.Children.Add(rows);
        Grid.SetRow(mode,3);right.Children.Add(mode);Grid.SetColumn(right,2);layout.Children.Add(right);
        var buttons=new StackPanel { Orientation=Orientation.Horizontal,Spacing=6,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply} };
        Grid.SetRow(buttons,1);Grid.SetColumnSpan(buttons,3);layout.Children.Add(buttons);
        Content=layout;
        Review();
    }
}
