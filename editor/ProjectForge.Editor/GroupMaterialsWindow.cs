using Avalonia;
using Avalonia.Controls;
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

    private readonly ForgeSceneEntity[] _entities;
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
        _entities = entities;
        _dynamicCount = entities.Count(e => SceneBox2D.Read(e) is { Dynamic: true, IsTrigger: false });
        string T(string key) => EditorLocalization.Get(key);
        Title = T("GroupMaterialsTitle"); Width = 520; Height = 550; MinWidth = 440; MinHeight = 440;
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
        var layout = new Grid { Margin = new Thickness(18), RowDefinitions = new("Auto,*,Auto,Auto"), RowSpacing = 10 };
        var intro = new StackPanel { Spacing = 6 };
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Format("GroupMaterialsCount", entities.Length, linked), FontWeight = FontWeight.SemiBold });
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Format("GroupTransformCurrent", current), TextWrapping = TextWrapping.Wrap });
        intro.Children.Add(new TextBlock { Text = T("GroupMaterialsHelp"), TextWrapping = TextWrapping.Wrap });
        if (materials.Length == 0) intro.Children.Add(new TextBlock { Text = T("GroupMaterialsEmpty"), TextWrapping = TextWrapping.Wrap });
        layout.Children.Add(intro);
        Grid.SetRow(_list, 1); layout.Children.Add(_list);
        var preview = new StackPanel { Spacing = 5, Children = { _swatch, _summary } };
        Grid.SetRow(preview, 2); layout.Children.Add(preview);
        _assign.Content = T("GroupMaterialsAssign"); _assign.Click += (_, _) => Assign();
        _physics.Content = T("MaterialPhysicsApply"); _physics.Click += (_, _) => ApplyPhysics();
        var detach = new Button { Name = "GroupMaterialsDetach", Content = T("GroupMaterialsDetach"), IsEnabled = linked > 0 };
        detach.Click += (_, _) => Detach();
        var cancel = new Button { Name = "GroupMaterialsCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var b in new[] { _assign, _physics, detach, cancel }) { b.Margin = new Thickness(3); buttons.Children.Add(b); }
        Grid.SetRow(buttons, 3); layout.Children.Add(buttons); Content = layout;
        _list.SelectionChanged += (_, _) => RefreshPreview();
        _list.SelectedItem = common.Length == 1 && common[0].HasValue ? rows.FirstOrDefault(r => r.Material.Id == common[0]) : null;
        RefreshPreview();
    }

    /// <summary>Show real tint, opacity and blend for the chosen existing library entry.</summary>
    private void RefreshPreview()
    {
        if (_list.SelectedItem is not Row row)
        {
            _assign.IsEnabled = _physics.IsEnabled = false; _swatch.Background = null; _summary.Text = ""; return;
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
