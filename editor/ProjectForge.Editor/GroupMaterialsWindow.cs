using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Assigns existing materials, copies physical presets or clears references without editing the shared library.</summary>
internal sealed class GroupMaterialsWindow : Window
{
    private sealed record Row(ForgeMaterial Material, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ReviewRow(Guid Id,string Name,string Details,bool AssignChanges,bool PhysicsChanges,bool DetachChanges);
    private readonly ForgeSceneEntity[] _entities;
    private readonly Dictionary<Guid,ForgeMaterial> _materials;
    private readonly TextBox _search=new(){Name="GroupMaterialsSearch"};
    private readonly TextBlock _reviewSummary=new(){Name="GroupMaterialsReviewSummary",TextWrapping=TextWrapping.Wrap};
    private readonly ListBox _review=new(){Name="GroupMaterialsReview",ItemTemplate=new FuncDataTemplate<ReviewRow>((row,_)=>row is null?null:
        new StackPanel{Spacing=2,Children={new TextBlock{Text=row.Name+" · "+row.Id.ToString("N")[..8],FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=row.Details,FontSize=11,TextWrapping=TextWrapping.Wrap}}})};
    private readonly ListBox _list = new() { Name = "GroupMaterialsList", MinHeight = 120 };
    private readonly Border _swatch = new() { Name = "GroupMaterialsSwatch", Height = 50, CornerRadius = new CornerRadius(5) };
    private readonly TextBlock _summary = new() { Name = "GroupMaterialsSummary", TextWrapping = TextWrapping.Wrap };
    private readonly Button _physics = new() { Name = "GroupMaterialsPhysics", IsEnabled = false };
    private readonly int _dynamicCount;
    private readonly Button _assign = new() { Name = "GroupMaterialsAssign", IsEnabled = false };

    /// <summary>List stable material identities and preview the assignment; no templates or project writes occur here.</summary>
    internal GroupMaterialsWindow(ForgeSceneEntity[] entities, ForgeMaterial[] materials)
    {
        SceneMaterials.Validate(materials);
        _entities = entities; _materials=materials.ToDictionary(m=>m.Id);
        _dynamicCount = entities.Count(e => SceneBox2D.Read(e) is { Dynamic: true, IsTrigger: false });
        string T(string key) => EditorLocalization.Get(key);
        Title = T("GroupMaterialsTitle"); Width = 900; Height = 650; MinWidth = 720; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var ids = entities.Select(SceneMaterials.Read).ToArray();
        int linked = ids.Count(id => id.HasValue);
        var common = ids.Distinct().ToArray();
        string current = common.Length != 1 ? T("GroupTransformMixed") :
            common[0].HasValue ? materials.FirstOrDefault(m => m.Id == common[0])?.Name ?? common[0]!.Value.ToString("D") :
            T("MaterialUnassigned");
        var names = materials.GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = materials.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(m => m.Id).Select(m => new Row(m, names.Contains(m.Name) ? $"{m.Name} ({m.Id:D})" : m.Name)).ToArray();
        _list.ItemsSource = rows;
        var layout = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        var intro = new StackPanel { Spacing = 6 };
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Format("GroupMaterialsCount", entities.Length, linked), FontWeight = FontWeight.SemiBold });
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Format("GroupTransformCurrent", current), TextWrapping = TextWrapping.Wrap });
        intro.Children.Add(new TextBlock { Text = T("GroupMaterialsHelp"), TextWrapping = TextWrapping.Wrap });
        if (materials.Length == 0) intro.Children.Add(new TextBlock { Text = T("GroupMaterialsEmpty"), TextWrapping = TextWrapping.Wrap });
        layout.Children.Add(intro);
        // A searchable catalog and separate exact object review keep material links and physical copies distinct.
        _search.PlaceholderText=T("GroupGeometrySearch");
        var catalog=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5,Children={_search}};
        Grid.SetRow(_list,1);catalog.Children.Add(_list);
        var preview=new StackPanel{Spacing=5,Children={_swatch,_summary}};
        Grid.SetRow(preview,2);catalog.Children.Add(preview);
        var right=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=5,Children={_reviewSummary}};
        Grid.SetRow(_review,1);right.Children.Add(_review);
        var split=new Grid{ColumnDefinitions=new("320,6,*"),ColumnSpacing=6};
        split.ColumnDefinitions[0].MinWidth=240;split.ColumnDefinitions[2].MinWidth=280;
        split.Children.Add(StudioDialog.Section(T("GroupMaterialsTitle"),catalog));
        StudioDialog.Divider(split,1,0,"GroupMaterialsDivider");
        var reviewSection=StudioDialog.Section(T("GroupMaterialsReviewTitle"),right);
        Grid.SetColumn(reviewSection,2);split.Children.Add(reviewSection);
        Grid.SetRow(split,1);layout.Children.Add(split);
        _search.TextChanged+=(_,_)=>{
            var selected=(_list.SelectedItem as Row)?.Material.Id;
            string query=_search.Text?.Trim()??"";
            var found=rows.Where(r=>query.Length==0||(r.Label+" "+r.Material.Id.ToString("D")).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            _list.ItemsSource=found;_list.SelectedItem=found.FirstOrDefault(r=>r.Material.Id==selected);RefreshPreview();
        };
        _assign.Content = T("GroupMaterialsAssign"); _assign.Click += (_, _) => Assign();
        _physics.Content = T("MaterialPhysicsApply"); _physics.Click += (_, _) => ApplyPhysics();
        var detach = new Button { Name = "GroupMaterialsDetach", Content = T("GroupMaterialsDetach"), IsEnabled = linked > 0 };
        detach.Click += (_, _) => Detach();
        var cancel = new Button { Name = "GroupMaterialsCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var b in new[] { _assign, _physics, detach, cancel }) { b.Margin = new Thickness(3); buttons.Children.Add(b); }
        Grid.SetRow(buttons, 2); layout.Children.Add(buttons); Content = layout;
        _list.SelectionChanged += (_, _) => RefreshPreview();
        _list.SelectedItem = common.Length == 1 && common[0].HasValue ? rows.FirstOrDefault(r => r.Material.Id == common[0]) : null;
        RefreshPreview();
    }

    /// <summary>Show real tint, opacity and blend for the chosen existing library entry.</summary>
    private void RefreshPreview()
    {
        if (_list.SelectedItem is not Row row)
        {
            _assign.IsEnabled = _physics.IsEnabled = false; _swatch.Background = null; _summary.Text = ""; RefreshReview(null); return;
        }
        var material = row.Material;
        SceneSpritePresentation.TryParseTint(material.Tint, out int rgb);
        _swatch.Background = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb), material.Opacity / 100d);
        _summary.Text = EditorLocalization.Format("GroupMaterialsPreview", material.Tint, material.Opacity,
            EditorLocalization.Get(material.Blend == 0 ? "MaterialNormal" : "MaterialAdditive"));
        RenderOptions.SetBitmapBlendingMode(_swatch, material.Blend == 0 ? BitmapBlendingMode.SourceOver : BitmapBlendingMode.Plus);
        _assign.IsEnabled = true;
        _physics.IsEnabled = material.Physics is not null && _dynamicCount > 0;
        if (material.Physics is { } preset)
            _summary.Text += "\n" + EditorLocalization.Format("GroupMaterialsPhysicsPreview",
                preset.Density, preset.Friction, preset.Bounce, _dynamicCount, _entities.Length - _dynamicCount);
        RefreshReview(material);
    }

    /// <summary>Describe the exact effect of each of the three commands on the authored selection without modifying it.</summary>
    private void RefreshReview(ForgeMaterial? material)
    {
        string T(string key)=>EditorLocalization.Get(key);
        string F(string key,params object[] values)=>EditorLocalization.Format(key,values);
        string Label(Guid id)=>_materials.TryGetValue(id,out var value)?value.Name+" · "+id.ToString("N")[..8]:id.ToString("D");
        int rgb=0;
        if(material is not null)SceneSpritePresentation.TryParseTint(material.Tint,out rgb);
        var rows=new List<ReviewRow>();
        foreach(var entity in _entities)
        {
            var id=SceneMaterials.Read(entity);
            string current=id is Guid linked?Label(linked):T("MaterialUnassigned");
            var appearance=SceneSpritePresentation.Read(entity)??SceneSpritePresentation.Default;
            bool assign=material is not null&&(id!=material.Id||appearance.TintRgb!=rgb||appearance.OpacityPercent!=material.Opacity||appearance.BlendMode!=material.Blend);
            var lines=new List<string>{F("GroupTransformCurrent",current)};
            if(material is not null)lines.Add(assign?F("GroupMaterialsReviewAssign",Label(material.Id),
                "#"+appearance.TintRgb.ToString("X6"),material.Tint,appearance.OpacityPercent,material.Opacity,
                T(appearance.BlendMode==0?"MaterialNormal":"MaterialAdditive"),T(material.Blend==0?"MaterialNormal":"MaterialAdditive")):T("GroupEntityUnchanged"));
            bool physics=false;
            if(material?.Physics is {} p)
            {
                if(SceneBox2D.Read(entity) is {Dynamic:true,IsTrigger:false} body)
                {
                    physics=body.Density!=p.Density||body.Friction!=p.Friction||body.Bounce!=p.Bounce;
                    lines.Add(F("GroupMaterialsReviewPhysics",body.Density,p.Density,body.Friction,p.Friction,body.Bounce,p.Bounce));
                }
                else lines.Add(T("GroupMaterialsReviewSkipPhysics"));
            }
            if(id.HasValue)lines.Add(T("GroupMaterialsReviewDetach"));
            rows.Add(new(entity.Id,entity.Name,string.Join("\n",lines),assign,physics,id.HasValue));
        }
        _review.ItemsSource=rows.Take(256).ToArray();
        _reviewSummary.Text=F("GroupMaterialsReviewCount",rows.Count(r=>r.AssignChanges),
            rows.Count(r=>r.PhysicsChanges),rows.Count(r=>r.DetachChanges),Math.Min(256,rows.Count),rows.Count);
    }

    /// <summary>Assign color, opacity and blend by stable ID; preserve visual fields outside the material and omit exact no-ops.</summary>
    private void Assign()
    {
        if (!_assign.IsEnabled || _list.SelectedItem is not Row row) return;
        var material = row.Material;
        SceneSpritePresentation.TryParseTint(material.Tint, out int rgb);
        var changes = new Dictionary<Guid, ForgeSceneEntity>();
        foreach (var entity in _entities)
        {
            var appearance = SceneSpritePresentation.Read(entity) ?? SceneSpritePresentation.Default;
            if (SceneMaterials.Read(entity) == material.Id && appearance.TintRgb == rgb &&
                appearance.OpacityPercent == material.Opacity && appearance.BlendMode == material.Blend) continue;
            changes.Add(entity.Id, SceneMaterials.Assign(entity, material));
        }
        _assign.IsEnabled = false; Close(changes);
    }

    /// <summary>Copy only three physical fields to eligible existing dynamic bodies; leave other selected objects untouched.</summary>
    private void ApplyPhysics()
    {
        if (!_physics.IsEnabled || _list.SelectedItem is not Row row) return;
        var changes = new Dictionary<Guid, ForgeSceneEntity>();
        foreach (var entity in _entities)
        {
            if (SceneBox2D.Read(entity) is not { Dynamic: true, IsTrigger: false }) continue;
            var updated = SceneMaterials.ApplyPhysics(entity, row.Material);
            if (!ReferenceEquals(updated, entity)) changes.Add(entity.Id, updated);
        }
        _physics.IsEnabled = false; Close(changes);
    }

    /// <summary>Retain the cached appearance, removing only the material link of selected linked objects.</summary>
    private void Detach() => Close(_entities.Where(e => SceneMaterials.Read(e).HasValue)
        .ToDictionary(e => e.Id, SceneMaterials.Detach));
}
