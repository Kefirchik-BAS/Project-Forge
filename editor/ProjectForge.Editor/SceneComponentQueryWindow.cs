using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Optional finite world-space center filter. Hierarchy is organizational; transforms already use world coordinates.</summary>
internal enum SceneQueryAreaKind { None, Rectangle, Circle }
internal readonly record struct SceneQueryArea(SceneQueryAreaKind Kind,double X,double Y,double A,double B)
{
    internal bool IsValid=>Enum.IsDefined(Kind)&&
        (Kind==SceneQueryAreaKind.None||double.IsFinite(X)&&double.IsFinite(Y)&&double.IsFinite(A)&&double.IsFinite(B)&&
        Math.Abs(X)<=100000&&Math.Abs(Y)<=100000&&Math.Abs(A)<=100000&&Math.Abs(B)<=100000&&
        (Kind==SceneQueryAreaKind.Rectangle?X<=A&&Y<=B:A>0));

    /// <summary>Objects without an authored 2D transform do not belong to a spatial query. Boundaries are inclusive.</summary>
    internal bool Contains(ForgeSceneEntity entity)
    {
        if(Kind==SceneQueryAreaKind.None)return true;
        if(!IsValid||!entity.Components.Any(c=>c.TypeId=="forge.transform2d"))return false;
        var p=ForgeSceneTransform2D.Read(entity);
        if(!double.IsFinite(p.PositionX)||!double.IsFinite(p.PositionY))return false;
        if(Kind==SceneQueryAreaKind.Rectangle)return p.PositionX>=X&&p.PositionX<=A&&p.PositionY>=Y&&p.PositionY<=B;
        double dx=p.PositionX-X,dy=p.PositionY-Y;
        return dx*dx+dy*dy<=A*A;
    }

    /// <summary>Suggest the selected centers plus a finite margin; one selected object gives an immediately useful neighborhood.</summary>
    internal static SceneQueryArea Around(ForgeSceneEntity[] selected,SceneQueryAreaKind kind)
    {
        var poses=selected.Where(e=>e.Components.Any(c=>c.TypeId=="forge.transform2d")).Select(ForgeSceneTransform2D.Read)
            .Where(p=>double.IsFinite(p.PositionX)&&double.IsFinite(p.PositionY)).ToArray();
        if(poses.Length==0)return kind==SceneQueryAreaKind.Circle?new(kind,0,0,100,0):new(kind,-100,-100,100,100);
        double x0=poses.Min(p=>p.PositionX),x1=poses.Max(p=>p.PositionX),y0=poses.Min(p=>p.PositionY),y1=poses.Max(p=>p.PositionY);
        if(kind!=SceneQueryAreaKind.Circle)return new(kind,x0-100,y0-100,x1+100,y1+100);
        double x=(x0+x1)/2,y=(y0+y1)/2;
        double radius=Math.Sqrt(poses.Max(p=>Math.Pow(p.PositionX-x,2)+Math.Pow(p.PositionY-y,2)))+100;
        return new(kind,x,y,radius,0);
    }
}

/// <summary>One built-in filter recipe, composed only of existing stable component identifiers.</summary>
internal sealed record SceneComponentQueryPreset(string Key,KeyValuePair<string,bool>[] Requirements)
{
    internal static SceneComponentQueryPreset[] All()
    {
        static KeyValuePair<string,bool> Has(string type)=>new(type,true);
        static KeyValuePair<string,bool> Missing(string type)=>new(type,false);
        const string sprite="forge.sprite2d",collider="forge.collider2d.box",material="forge.material2d",
            animation="forge.sprite_animation2d",script="forge.csharp_behaviour2d",light="forge.point_light2d",
            particles="forge.particle_emitter2d",region="forge.sprite_region2d";
        return [
            new("Clear",[]),
            new("SpriteNoCollider",[Has(sprite),Missing(collider)]),
            new("ColliderNoSprite",[Has(collider),Missing(sprite)]),
            new("SpriteNoAnimation",[Has(sprite),Missing(animation)]),
            new("SpriteNoMaterial",[Has(sprite),Missing(material)]),
            new("Animated",[Has(animation)]),
            new("Script",[Has(script)]),
            new("Light",[Has(light)]),
            new("Particles",[Has(particles)]),
            new("Atlas",[Has(region)])
        ];
    }
}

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
        var presets=SceneComponentQueryPreset.All();
        var presetList=new ComboBox{Name="ComponentQueryPresets",ItemsSource=presets.Select(p=>T("ComponentQueryPreset"+p.Key)).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var presetApply=new Button{Name="ComponentQueryPresetUse",Content=T("ComponentQueryPresetUse")};
        var presetDescription=new TextBlock{Name="ComponentQueryPresetDescription",FontSize=11,TextWrapping=TextWrapping.Wrap,Opacity=.85};
        var presetRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5,Children={presetList}};
        Grid.SetColumn(presetApply,1);presetRow.Children.Add(presetApply);
        var presetSection=new StackPanel{Spacing=4,Children={new TextBlock{Text=T("ComponentQueryPresetTitle"),FontWeight=FontWeight.SemiBold},presetRow,presetDescription}};
        void PresetDescription()
        {
            presetApply.IsEnabled=presetList.SelectedIndex>=0&&presetList.SelectedIndex<presets.Length;
            if(!presetApply.IsEnabled){presetDescription.Text="";return;}
            var preset=presets[presetList.SelectedIndex];
            presetDescription.Text=(preset.Requirements.Length==0?T("ComponentQueryPresetClearHelp"):
                string.Join(" · ",preset.Requirements.Select(r=>SceneSimilarSelectionWindow.ComponentLabel(r.Key)+": "+T(r.Value?"ComponentQueryHas":"ComponentQueryMissing"))))+
                "\n"+T("ComponentQueryPresetPreserve");
        }
        presetList.SelectionChanged+=(_,_)=>PresetDescription();PresetDescription();
        var areaMode=new ComboBox { Name="ComponentQueryAreaMode",ItemsSource=new[]{T("ComponentQueryAreaNone"),
            T("ComponentQueryAreaRectangle"),T("ComponentQueryAreaCircle")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch };
        var coordinates=Enumerable.Range(0,4).Select(i=>new TextBox{Name="ComponentQueryAreaValue"+i,MaxLength=24,
            HorizontalAlignment=HorizontalAlignment.Stretch}).ToArray();
        var captions=Enumerable.Range(0,4).Select(_=>new TextBlock{FontSize=11,Opacity=.85}).ToArray();
        var fieldsPanel=new Grid{ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto,Auto,Auto"),ColumnSpacing=6,RowSpacing=3};
        for(int i=0;i<4;i++)
        {
            Grid.SetColumn(captions[i],i%2);Grid.SetRow(captions[i],i/2*2);fieldsPanel.Children.Add(captions[i]);
            Grid.SetColumn(coordinates[i],i%2);Grid.SetRow(coordinates[i],i/2*2+1);fieldsPanel.Children.Add(coordinates[i]);
        }
        var around=new Button{Name="ComponentQueryAreaAround",Content=T("ComponentQueryAreaAround")};
        var areaHelp=new TextBlock{Text=T("ComponentQueryAreaHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.8};
        var areaPanel=new StackPanel{Spacing=5,Children={areaMode,fieldsPanel,around,areaHelp}};
        var areaSection=new Expander{Name="ComponentQueryAreaSection",Header=T("ComponentQueryArea"),Content=areaPanel,IsExpanded=false};
        var selectedEntities=scene.Entities.Where(e=>ids.Contains(e.Id)).ToArray();
        string N(double value)=>value.ToString("G17",CultureInfo.InvariantCulture);
        bool TryNumber(string? value,out double result)=>
            (double.TryParse(value,NumberStyles.Float,CultureInfo.CurrentCulture,out result)||
             double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out result))&&double.IsFinite(result);
        bool TryArea(out SceneQueryArea area)
        {
            var kind=(SceneQueryAreaKind)areaMode.SelectedIndex;
            area=new(kind,0,0,0,0);
            if(kind==SceneQueryAreaKind.None)return true;
            if(!TryNumber(coordinates[0].Text,out double x)||!TryNumber(coordinates[1].Text,out double y)||
                !TryNumber(coordinates[2].Text,out double a))return false;
            double b=0;
            if(kind==SceneQueryAreaKind.Rectangle&&!TryNumber(coordinates[3].Text,out b))return false;
            area=new(kind,x,y,a,b);return area.IsValid;
        }
        filters.Children.Add(areaSection);
        var requirements=new Dictionary<string,bool>(StringComparer.Ordinal);
        var counts=new Dictionary<string,TextBlock>();
        var fields=new Dictionary<string,ComboBox>(StringComparer.Ordinal);
        var choices=new[]{T("ComponentQueryAny"),T("ComponentQueryHas"),T("ComponentQueryMissing")};
        var mode=new ComboBox { ItemsSource=new[]{T("SimilarSceneApply"),T("ComponentQueryAdd"),T("ComponentQueryRemove")},
            SelectedIndex=0, HorizontalAlignment=HorizontalAlignment.Stretch };
        var status=new TextBlock { TextWrapping=TextWrapping.Wrap, Foreground=Brushes.Gold };
        var rows=new ListBox { Name="ComponentQueryResults", SelectionMode=SelectionMode.Single };
        rows.ItemTemplate=new FuncDataTemplate<ForgeSceneEntity>((entity,_)=>{
            if(entity is null)return new TextBlock();
            var state=(hidden.Contains(entity.Id)?" · "+T("ComponentQueryHidden"):"")+
                (locked.Contains(entity.Id)?" · "+T("ComponentQueryLocked"):"");
            var pose=ForgeSceneTransform2D.Read(entity);
            string point=entity.Components.Any(c=>c.TypeId=="forge.transform2d")?" · X "+N(pose.PositionX)+" / Y "+N(pose.PositionY):"";
            var item=new StackPanel { Children={
                new TextBlock { Text=HierarchySearch2D.PathOf(entity,byId)+state,TextWrapping=TextWrapping.Wrap },
                new TextBlock { Text=entity.Id.ToString("D")+point,FontSize=11,Opacity=.7,TextWrapping=TextWrapping.Wrap } } };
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
            // Read the exact current control state, even before a queued selection event has arrived.
            requirements.Clear();
            foreach(var (type,field) in fields)
                if(field.SelectedIndex is 1 or 2)requirements[type]=field.SelectedIndex==1;
            if(!TryArea(out var area))
            {
                foreach(var label in counts.Values)label.Text="–";
                rows.ItemsSource=Array.Empty<ForgeSceneEntity>();result=[];
                status.Text=T("ComponentQueryAreaInvalid");apply.IsEnabled=false;return;
            }
            var predicate=HierarchySearch2D.Create(scene.Entities,search.Text??"");
            var candidates=scene.Entities.Where(e=>(scope.IsChecked!=true||ids.Contains(e.Id)) &&
                (exclude.IsChecked!=true||(!hidden.Contains(e.Id)&&!locked.Contains(e.Id))) && predicate(e) && area.Contains(e)).ToArray();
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
            counts.Add(type,count); fields.Add(type,field);
            field.SelectionChanged+=(_,_)=>Review();
            row.Children.Add(title);Grid.SetColumn(count,1);row.Children.Add(count);
            Grid.SetColumn(field,2);row.Children.Add(field);filters.Children.Add(row);
        }
        presetApply.Click+=(_,_)=>{
            if(presetList.SelectedIndex<0||presetList.SelectedIndex>=presets.Length)return;
            var preset=presets[presetList.SelectedIndex];
            if(preset.Requirements.Any(pair=>!fields.ContainsKey(pair.Key)))return;
            resetting=true;
            try
            {
                var wanted=preset.Requirements.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
                foreach(var (type,field) in fields)field.SelectedIndex=wanted.TryGetValue(type,out bool present)?(present?1:2):0;
            }
            finally{resetting=false;}
            Review();
        };
        // Change mode or recenter intentionally; never rewrite coordinates during an ordinary preview.
        void ResetArea()
        {
            bool before=resetting;resetting=true;
            var kind=(SceneQueryAreaKind)areaMode.SelectedIndex;
            bool circle=kind==SceneQueryAreaKind.Circle;
            bool active=kind!=SceneQueryAreaKind.None;
            areaSection.Header=T("ComponentQueryArea")+(active?" · "+T(circle?"ComponentQueryAreaCircle":"ComponentQueryAreaRectangle"):"");
            fieldsPanel.IsVisible=active;around.IsVisible=active;areaHelp.IsVisible=active;
            captions[0].Text=T(circle?"ComponentQueryCenterX":"ComponentQueryMinX");
            captions[1].Text=T(circle?"ComponentQueryCenterY":"ComponentQueryMinY");
            captions[2].Text=T(circle?"ComponentQueryRadius":"ComponentQueryMaxX");
            captions[3].Text=T("ComponentQueryMaxY");captions[3].IsVisible=!circle;coordinates[3].IsVisible=!circle;
            if(active)
            {
                var defaults=SceneQueryArea.Around(selectedEntities,kind);
                coordinates[0].Text=N(defaults.X);coordinates[1].Text=N(defaults.Y);
                coordinates[2].Text=N(defaults.A);coordinates[3].Text=N(defaults.B);
            }
            resetting=before;Review();
        }
        areaMode.SelectionChanged+=(_,_)=>ResetArea();
        around.Click+=(_,_)=>ResetArea();
        foreach(var coordinate in coordinates)coordinate.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Review();};
        reset.Click+=(_,_)=>{
            resetting=true;
            foreach(var field in fields.Values)field.SelectedIndex=0;
            presetList.SelectedIndex=0;
            requirements.Clear();search.Text="";areaMode.SelectedIndex=0;areaSection.IsExpanded=false;ResetArea();
            resetting=false;Review();
        };
        search.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Review();};
        scope.IsCheckedChanged+=(_,_)=>Review();exclude.IsCheckedChanged+=(_,_)=>Review();
        mode.SelectionChanged+=(_,_)=>Review();
        apply.Click+=(_,_)=>{Review();if(apply.IsEnabled)Close(result);};
        cancel.Click+=(_,_)=>Close(null);
        var layout=new Grid { Margin=new Thickness(12),ColumnDefinitions=new("350,6,*"),RowDefinitions=new("*,Auto"),RowSpacing=8,ColumnSpacing=6 };
        layout.ColumnDefinitions[0].MinWidth=275;layout.ColumnDefinitions[2].MinWidth=260;
        var left=new Grid { RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5 };
        left.Children.Add(scope);Grid.SetRow(exclude,1);left.Children.Add(exclude);
        filters.Children.Insert(0,presetSection);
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
        ResetArea();
    }
}
