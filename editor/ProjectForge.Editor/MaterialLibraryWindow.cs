using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Edits a private copy of the project material library and previews its 2D appearance.</summary>
internal sealed class MaterialLibraryWindow : Window
{
    internal sealed record Result(ForgeMaterial[] Materials, Guid? Assign, bool Detach);
    private sealed record Row(ForgeMaterial Material)
    {
        public override string ToString() => Material.Name;
    }

    private readonly List<ForgeMaterial> _materials;
    private readonly ListBox _list = new() { MinHeight = 180 };
    private readonly TextBox _name = new() { MaxLength = 80 };
    private readonly TextBox _tint = new() { MaxLength = 7 };
    private readonly Slider _opacity = new() { Minimum = 0, Maximum = 100, TickFrequency = 1, IsSnapToTickEnabled = true };
    private readonly ComboBox _blend = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _template = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Border _swatch = new() { Height = 64, CornerRadius = new CornerRadius(6) };
    private readonly TextBlock _status = new() { Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _assign;
    private int _index = -1;
    private bool _loading;

    /// <summary>Build a local draft; no project data is written until the dialog is accepted.</summary>
    internal MaterialLibraryWindow(ForgeMaterial[] materials, bool canAssign, Guid? current, Guid? selected = null)
    {
        SceneMaterials.Validate(materials);
        _materials = materials.Length == 0 ? SceneMaterials.Templates.Select(Create).ToList() : materials.ToList();
        Title = T("MaterialsTitle"); Width = 680; Height = 470; MinWidth = 540; MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(14), ColumnDefinitions = new("*,1.2*"),
            RowDefinitions = new("*,Auto"), ColumnSpacing = 14, RowSpacing = 10 };
        var left = new Grid { RowDefinitions = new("Auto,*,Auto,Auto"), RowSpacing = 7 };
        left.Children.Add(new TextBlock { Text = T("MaterialList"), FontSize = 16 });
        Grid.SetRow(_list, 1); left.Children.Add(_list);
        _template.ItemsSource = SceneMaterials.Templates.Select(t => T(t.Key)).ToArray();
        _template.SelectedIndex = 0; Grid.SetRow(_template, 2); left.Children.Add(_template);
        var add = new Button { Content = T("MaterialAdd"), HorizontalAlignment = HorizontalAlignment.Stretch };
        add.Click += (_, _) => Add(); Grid.SetRow(add, 3); left.Children.Add(add); grid.Children.Add(left);
        var right = new StackPanel { Spacing = 6 };
        void Field(string key, Control control)
        {
            right.Children.Add(new TextBlock { Text = T(key), FontSize = 12 });
            right.Children.Add(control);
        }
        Field("MaterialName", _name); Field("MaterialTint", _tint);
        Field("MaterialOpacity", _opacity);
        _blend.ItemsSource = new[] { T("MaterialNormal"), T("MaterialAdditive") };
        Field("MaterialBlend", _blend); Field("MaterialPreview", _swatch);
        right.Children.Add(_status);
        Grid.SetColumn(right, 1); grid.Children.Add(right);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        _assign = new Button { Content = T("MaterialAssign"), IsEnabled = canAssign, Margin = new Thickness(4) };
        _assign.Click += (_, _) => Finish(true, false);
        var detach = new Button { Content = T("MaterialDetach"), IsEnabled = canAssign && current.HasValue, Margin = new Thickness(4) };
        detach.Click += (_, _) => Finish(false, true);
        var save = new Button { Content = T("SaveNow"), Margin = new Thickness(4) };
        save.Click += (_, _) => Finish(false, false);
        var cancel = new Button { Content = T("Cancel"), IsCancel = true, Margin = new Thickness(4) };
        cancel.Click += (_, _) => Close(null);
        buttons.Children.Add(_assign); buttons.Children.Add(detach); buttons.Children.Add(save); buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 1); Grid.SetColumnSpan(buttons, 2); grid.Children.Add(buttons); Content = grid;
        _list.SelectionChanged += (_, _) => Select();
        _tint.TextChanged += (_, _) => Preview();
        _opacity.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) Preview(); };
        _blend.SelectionChanged += (_, _) => Preview();
        var initial = selected ?? current;
        int index = initial.HasValue ? _materials.FindIndex(m => m.Id == initial) : -1;
        Refresh(index < 0 ? 0 : index);
    }

    private static string T(string key) => EditorLocalization.Get(key);
    private static ForgeMaterial Create((string Key, string Tint, int Opacity, int Blend) template) =>
        new() { Id = Guid.NewGuid(), Name = T(template.Key), Tint = template.Tint, Opacity = template.Opacity, Blend = template.Blend };

    /// <summary>Update the list without treating programmatic selection as an edit.</summary>
    private void Refresh(int index)
    {
        _loading = true;
        _list.ItemsSource = _materials.Select(m => new Row(m)).ToArray();
        _list.SelectedIndex = Math.Clamp(index, 0, _materials.Count - 1);
        _index = _list.SelectedIndex;
        _loading = false; LoadFields();
    }

    private void LoadFields()
    {
        if (_index < 0) return;
        _loading = true;
        var m = _materials[_index];
        _name.Text = m.Name; _tint.Text = m.Tint; _opacity.Value = m.Opacity; _blend.SelectedIndex = m.Blend;
        _loading = false; _status.Text = ""; Preview();
    }

    /// <summary>Validate the current fields before switching, adding or accepting.</summary>
    private bool Commit()
    {
        if (_index < 0) return false;
        var next = _materials[_index] with { Name = _name.Text?.Trim() ?? "", Tint = _tint.Text?.Trim().ToUpperInvariant() ?? "",
            Opacity = (int)Math.Round(_opacity.Value), Blend = _blend.SelectedIndex };
        try { SceneMaterials.Validate([next]); }
        catch (InvalidDataException) { _status.Text = T("MaterialInvalid"); return false; }
        _materials[_index] = next; _status.Text = ""; return true;
    }

    private void Select()
    {
        if (_loading) return;
        int next = _list.SelectedIndex;
        if (next < 0 || next == _index) return;
        if (!Commit())
        {
            _loading = true; _list.SelectedIndex = _index; _loading = false; return;
        }
        Refresh(next);
    }

    private void Add()
    {
        if (_materials.Count >= SceneMaterials.Limit || !Commit()) return;
        _materials.Add(Create(SceneMaterials.Templates[Math.Max(0, _template.SelectedIndex)]));
        Refresh(_materials.Count - 1);
    }

    /// <summary>Show the authored color and opacity on a neutral background.</summary>
    private void Preview()
    {
        if (_loading || !SceneSpritePresentation.TryParseTint(_tint.Text, out int rgb)) return;
        var color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        _swatch.Background = new SolidColorBrush(color, _opacity.Value / 100);
        RenderOptions.SetBitmapBlendingMode(_swatch, _blend.SelectedIndex == 1 ? BitmapBlendingMode.Plus : BitmapBlendingMode.SourceOver);
    }

    private void Finish(bool assign, bool detach)
    {
        if (!Commit()) return;
        Close(new Result(_materials.ToArray(), assign ? _materials[_index].Id : null, detach));
    }
}
