using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal enum SimilarSceneKind { SpriteAsset, SpriteRegion, Component }
internal sealed record SimilarSceneCriterion(SimilarSceneKind Kind, string Value, TileSourceRect? Region, string Label)
{
    public override string ToString() => Label;
}
internal sealed record SimilarSceneChoice(SimilarSceneCriterion Criterion, bool ExcludeProtected, Guid[] Ids);
internal sealed record SimilarSceneRow(Guid Id, string Name, string Path, string State);

/// <summary>Review authored identities rather than displayed animation frames or guessed filenames.</summary>
internal sealed class SceneSimilarSelectionWindow : Window
{
    internal const int MaximumRows = 256;
    private readonly ForgeSceneManifest _scene;
    private readonly HashSet<Guid> _hidden, _locked;
    private readonly Dictionary<Guid,ForgeSceneEntity> _byId;
    private readonly TextBox _search=new(){Name="SimilarSceneSearch",MaxLength=200};
    private readonly ComboBox _filter=new(){Name="SimilarSceneViewFilter",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly TextBlock _filteredCount=new(){Name="SimilarSceneFilteredCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
    private readonly ComboBox _criterion = new() { Name = "SimilarSceneCriterion", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _exclude = new() { Name = "SimilarSceneExcludeProtected" };
    private readonly ListBox _rows = new() { Name = "SimilarSceneRows" };
    private readonly TextBlock _count = new() { Name = "SimilarSceneCount", TextWrapping = TextWrapping.Wrap };
    private readonly Button _apply = new() { Name = "SimilarSceneApply", IsEnabled = false };
    private SimilarSceneChoice? _reviewed;
    private static string T(string key) => EditorLocalization.Get(key);
    private static string? SpritePath(ForgeSceneEntity entity) =>
        ForgeSceneSprite2D.ReadAssetPath(entity) is string path && ForgeSceneSprite2D.IsValidAssetPath(path)
            ? path.Replace('\\', '/') : null;

    /// <summary>Offer exact authored base sprite and full crop criteria, and actual component type IDs.</summary>
    internal static SimilarSceneCriterion[] Criteria(ForgeSceneEntity source)
    {
        var result = new List<SimilarSceneCriterion>();
        if (SpritePath(source) is string path)
        {
            result.Add(new(SimilarSceneKind.SpriteAsset,path,null,EditorLocalization.Format("SimilarSceneAsset",path)));
            var region = SceneSpriteRegion.Read(source);
            string crop = region is { } r ? $"{r.X}, {r.Y} · {r.Width} × {r.Height}" : T("SimilarSceneFullImage");
            result.Add(new(SimilarSceneKind.SpriteRegion,path,region,EditorLocalization.Format("SimilarSceneCrop",path,crop)));
        }
        foreach (var type in source.Components.Select(c=>c.TypeId).Distinct(StringComparer.Ordinal)
                     .Where(id=>id.Length>0 && id!="forge.transform2d").OrderBy(id=>id,StringComparer.Ordinal))
        {
            string label = ComponentLabel(type);
            result.Add(new(SimilarSceneKind.Component,type,null,EditorLocalization.Format("SimilarSceneComponent",label)));
        }
        return result.ToArray();
    }
    /// <summary>Show the same friendly labels in the inspector and scene filters.</summary>
    internal static string ComponentLabel(string type) => type switch
    {
        "forge.sprite2d" => T("SimilarSceneSprite"), "forge.sprite_region2d" => T("SimilarSceneRegion"),
        "forge.collider2d.box" => T("SimilarSceneCollider"), "forge.material2d" => T("SimilarSceneMaterial"),
        "forge.sprite_animation2d" => T("SimilarSceneAnimation"), "forge.csharp_behaviour2d" => T("SimilarSceneScript"),
        "forge.point_light2d" => T("SimilarSceneLight"), "forge.particle_emitter2d" => T("SimilarSceneParticles"),
        _ => type
    };

    /// <summary>Resolve every exact match in stored order; no file IO or derived runtime state.</summary>
    internal static Guid[] Match(ForgeSceneManifest scene, SimilarSceneCriterion criterion,
        bool exclude, IReadOnlySet<Guid> hidden, IReadOnlySet<Guid> locked) =>
        scene.Entities.Where(entity => (!exclude || (!hidden.Contains(entity.Id) && !locked.Contains(entity.Id))) &&
            (criterion.Kind switch
            {
                SimilarSceneKind.SpriteAsset => SpritePath(entity)==criterion.Value,
                SimilarSceneKind.SpriteRegion => SpritePath(entity)==criterion.Value && SceneSpriteRegion.Read(entity)==criterion.Region,
                SimilarSceneKind.Component => entity.Components.Any(c=>c.TypeId==criterion.Value),
                _ => false
            })).Select(entity=>entity.Id).ToArray();

    internal SceneSimilarSelectionWindow(ForgeSceneManifest scene, ForgeSceneEntity source,
        IEnumerable<Guid> hidden, IEnumerable<Guid> locked)
    {
        _scene=scene; _hidden=hidden.ToHashSet(); _locked=locked.ToHashSet();_byId=scene.Entities.ToDictionary(e=>e.Id);
        Title=T("SimilarSceneTitle");
        Width=820; Height=540; MinWidth=620; MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid { Margin=new Thickness(12), RowDefinitions=new("Auto,*,Auto"), ColumnDefinitions=new("290,6,*"), RowSpacing=8, ColumnSpacing=5 };
        grid.ColumnDefinitions[0].MinWidth=215;grid.ColumnDefinitions[2].MinWidth=245;
        var intro=StudioAssetCatalog.Surface(new TextBlock { Text=T("SimilarSceneHelp"), TextWrapping=TextWrapping.Wrap });
        Grid.SetColumnSpan(intro,3);grid.Children.Add(intro);
        var sourceInfo=new TextBlock { Text=EditorLocalization.Format("SimilarSceneSource",source.Name,source.Id), TextWrapping=TextWrapping.Wrap };
        var settings=new StackPanel { Spacing=8, Children={sourceInfo,
            new TextBlock{Text=T("SimilarSceneCriterion"),FontWeight=FontWeight.SemiBold},_criterion,_exclude} };
        var settingsPanel=StudioDialog.Section(T("SimilarSceneTitle"),settings);
        Grid.SetRow(settingsPanel,1);grid.Children.Add(settingsPanel);
        StudioDialog.Divider(grid,1,1,"SimilarSceneDivider");
        _exclude.Content=T("SimilarSceneExclude");
        _criterion.ItemsSource=Criteria(source);
        Avalonia.Automation.AutomationProperties.SetName(_criterion,T("SimilarSceneCriterion"));
        _rows.ItemTemplate=new FuncDataTemplate<SimilarSceneRow>((row,_) =>
        {
            if(row is null)return new TextBlock();
            return new StackPanel { Spacing=2, Children={
                new TextBlock { Text=row.Name+(row.State.Length>0?" · "+row.State:""),TextWrapping=TextWrapping.Wrap },
                new TextBlock { Text=row.Path,FontSize=11,TextWrapping=TextWrapping.Wrap,Opacity=0.85 },
                new TextBlock { Text=row.Id.ToString("D"),FontSize=11,Opacity=0.85 } } };
        });
        _search.PlaceholderText=T("SimilarSceneSearchHint");
        _filter.ItemsSource=new[]{T("SimilarSceneViewAll"),T("SceneObjectFindHidden"),T("SceneObjectFindLocked"),T("SceneObjectFindDisabled")};_filter.SelectedIndex=0;
        var tools=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=6,Children={_search}};Grid.SetColumn(_filter,1);tools.Children.Add(_filter);
        var results=new Grid{RowDefinitions=new("Auto,Auto,Auto,*"),RowSpacing=6,Children={StudioAssetCatalog.Surface(_count)}};
        Grid.SetRow(tools,1);results.Children.Add(tools);Grid.SetRow(_filteredCount,2);results.Children.Add(_filteredCount);
        Grid.SetRow(_rows,3);results.Children.Add(_rows);Grid.SetRow(results,1);Grid.SetColumn(results,2);grid.Children.Add(results);
        _apply.Content=T("SimilarSceneApply");
        var cancel=new Button { Name="SimilarSceneCancel",IsCancel=true,Content=T("Cancel") };
        var buttons=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right,Orientation=Orientation.Horizontal };
        foreach(var button in new[]{cancel,_apply}){button.Margin=new Thickness(6,2,0,0);buttons.Children.Add(button);}
        Grid.SetRow(buttons,2);Grid.SetColumnSpan(buttons,3);grid.Children.Add(buttons);Content=grid;
        _criterion.SelectionChanged+=(_,_)=>Refresh();
        _exclude.IsCheckedChanged+=(_,_)=>Refresh();
        _search.TextChanged+=(_,_)=>FilterRows();_filter.SelectionChanged+=(_,_)=>FilterRows();
        _apply.Click+=(_,_)=>Accept();
        cancel.Click+=(_,_)=>Close();
        _criterion.SelectedIndex=_criterion.ItemCount>0?0:-1;
        Refresh();
    }

    /// <summary>Preview a bounded visible sample, with total and protected/disabled counts for the full selection.</summary>
    private void Refresh()
    {
        _reviewed=null;_apply.IsEnabled=false;
        if(_criterion.SelectedItem is not SimilarSceneCriterion criterion)
        {
            _rows.ItemsSource=Array.Empty<SimilarSceneRow>();_count.Text=T("SimilarSceneNoCriterion");_filteredCount.Text="";return;
        }
        ToolTip.SetTip(_criterion,criterion.Label);
        bool exclude=_exclude.IsChecked==true;
        var ids=Match(_scene,criterion,exclude,_hidden,_locked);
        _reviewed=new(criterion,exclude,ids);_apply.IsEnabled=ids.Length>0;FilterRows();
    }

    /// <summary>Search every reviewed match before limiting displayed rows; the full selected UUID set stays intact.</summary>
    private void FilterRows()
    {
        if(_reviewed is not {} review)return;
        string query=_search.Text?.Trim()??"";
        var filtered=review.Ids.Select(id=>_byId[id]).Where(e=>(_filter.SelectedIndex switch
            {
                1=>_hidden.Contains(e.Id),2=>_locked.Contains(e.Id),3=>!e.Enabled,_=>true
            })&&(query.Length==0||e.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||
                e.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase)||
                HierarchySearch2D.PathOf(e,_byId).Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray();
        var rows=filtered.Take(MaximumRows).Select(e=>
        {
            var states=new List<string>(3);
            if(_hidden.Contains(e.Id))states.Add(T("SceneObjectFindHidden"));
            if(_locked.Contains(e.Id))states.Add(T("SceneObjectFindLocked"));
            if(!e.Enabled)states.Add(T("SceneObjectFindDisabled"));
            return new SimilarSceneRow(e.Id,e.Name,HierarchySearch2D.PathOf(e,_byId),string.Join(" · ",states));
        }).ToArray();
        _rows.ItemsSource=rows;
        var ids=review.Ids;
        _count.Text=EditorLocalization.Format("SimilarSceneCount",rows.Length,ids.Length,
            ids.Count(_hidden.Contains),ids.Count(_locked.Contains),ids.Count(id=>!_byId[id].Enabled));
        _filteredCount.Text=EditorLocalization.Format("SimilarSceneFilterCount",rows.Length,filtered.Length);
    }
    /// <summary>Never accept an old preview if a delayed control event has not yet been delivered.</summary>
    private void Accept()
    {
        if(_reviewed is not {} review || _criterion.SelectedItem is not SimilarSceneCriterion criterion ||
            review.Criterion!=criterion || review.ExcludeProtected!=(_exclude.IsChecked==true))
        {Refresh();return;}
        if(review.Ids.Length>0)Close(review);
    }
}
