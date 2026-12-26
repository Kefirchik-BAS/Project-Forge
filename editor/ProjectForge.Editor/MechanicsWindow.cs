using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Catalog entries map to implemented scene components and bounded particle settings.</summary>
internal sealed record MechanicPreset(string Id, string Category, string Kind, double Value = 0, double Extra = 0,
    ParticleEmitterSettings? Particles = null)
{
    internal static readonly MechanicPreset[] All =
    [
        new("Player", "Gameplay", "player", 180),
        new("Pickup", "Gameplay", "trigger", 1),
        new("Loot", "Gameplay", "scripttrigger", 1),
        new("Level", "Gameplay", "scripttrigger", 0),
        new("Damage", "Gameplay", "trigger", 4, 25),
        new("Heal", "Gameplay", "trigger", 5, 25),
        new("Checkpoint", "Gameplay", "trigger", 6),
        new("Finish", "Gameplay", "trigger", 3),
        new("Rotate", "Behaviour", "decor", 90),
        new("Bob", "Behaviour", "decor", 1, 24),
        new("Orbit", "Behaviour", "decor", 90, 100),
        new("Move", "Behaviour", "decor", 90),
        new("Patrol", "Behaviour", "decor", 70, 120),
        new("Chase", "Behaviour", "decor", 90, 180),
        new("Fire", "Particles", "particles", Particles: new(75, 55, 75, -90, 45, -35, 7, 0xFFB32C, 2, 0xA72B13, ParticleShape.Circle)),
        new("Smoke", "Particles", "particles", Particles: new(22, 140, 35, -90, 55, -15, 13, 0x888C94, 24, 0x424651, ParticleShape.Circle)),
        new("Sparks", "Particles", "particles", Particles: new(0, 40, 260, -90, 160, 340, 4, 0xFFF19B, 1, 0xF86D22, ParticleShape.Diamond)),
        new("Magic", "Particles", "particles", Particles: new(42, 85, 65, -90, 180, -40, 6, 0xB979FF, 2, 0x4EC9FF, ParticleShape.Diamond))
    ];

    internal string Title => EditorLocalization.Get("Preset" + Id);
    public override string ToString() => Title;
}

/// <summary>Browse implemented presets and adjust their parameters before applying to a selected object.</summary>
internal sealed class MechanicsWindow : Window
{
    private static string T(string key) => EditorLocalization.Get(key);
    internal sealed record Selection(MechanicPreset Preset, double Value, double Extra);

    internal MechanicsWindow(string? objectName)
    {
        Title = T("MechanicsTitle"); Width = 700; Height = 470; MinWidth = 540; MinHeight = 370;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(16), ColumnDefinitions = new ColumnDefinitions("235,*"), ColumnSpacing = 16 };
        var left = new StackPanel { Spacing = 8 };
        var categories = new ComboBox { ItemsSource = new[] { T("PresetAll"), T("PresetGameplay"), T("PresetBehaviour"), T("PresetParticles") }, SelectedIndex = 0 };
        var search = new TextBox { PlaceholderText = T("HelpSearch") };
        var list = new ListBox { Height = 310 };
        left.Children.Add(categories); left.Children.Add(search); left.Children.Add(list); grid.Children.Add(left);
        var right = new StackPanel { Spacing = 10 };
        var title = new TextBlock { FontSize = 22, FontWeight = FontWeight.SemiBold };
        var description = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var valueLabel = new TextBlock(); var value = new TextBox();
        var extraLabel = new TextBlock(); var extra = new TextBox();
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
        var apply = new Button { Content = T("PresetApply"), IsEnabled = false };
        right.Children.Add(title); right.Children.Add(description); right.Children.Add(valueLabel); right.Children.Add(value);
        right.Children.Add(extraLabel); right.Children.Add(extra); right.Children.Add(status); right.Children.Add(apply);
        var scroll = new ScrollViewer { Content = right }; Grid.SetColumn(scroll, 1); grid.Children.Add(scroll);
        void Filter()
        {
            string query = search.Text?.Trim() ?? "";
            list.ItemsSource = MechanicPreset.All.Where(p => (categories.SelectedIndex == 0 ||
                p.Category == new[] { "", "Gameplay", "Behaviour", "Particles" }[categories.SelectedIndex]) &&
                p.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            list.SelectedIndex = 0;
        }
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is not MechanicPreset p) { apply.IsEnabled = false; return; }
            title.Text = p.Title; description.Text = T("PresetHelp" + p.Kind);
            value.Text = p.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            extra.Text = p.Extra.ToString(System.Globalization.CultureInfo.InvariantCulture);
            valueLabel.Text = T(p.Kind switch { "player" => "PresetSpeed", "trigger" => "PresetAmount", "decor" => "PresetRate", _ => "PresetParticleEdit" });
            valueLabel.IsVisible = value.IsVisible = p.Kind is "player" or "decor" || p.Kind == "trigger" && p.Value is 4 or 5;
            extraLabel.Text = T("PresetExtra"); extraLabel.IsVisible = extra.IsVisible = p.Kind == "decor" && p.Id is "Bob" or "Orbit" or "Patrol" or "Chase";
            apply.IsEnabled = objectName is not null;
            status.Text = objectName is null ? T("PresetSelectObject") : objectName;
        };
        categories.SelectionChanged += (_, _) => Filter();
        search.TextChanged += (_, _) => Filter();
        apply.Click += (_, _) =>
        {
            if (list.SelectedItem is not MechanicPreset p) return;
            if (!double.TryParse(value.Text?.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ||
                !double.TryParse(extra.Text?.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x) ||
                !double.IsFinite(v) || !double.IsFinite(x))
            { status.Text = T("PresetInvalid"); return; }
            Close(new Selection(p, v, x));
        };
        Content = grid; Filter();
    }
}
