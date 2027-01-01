using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Shared RGB editor. Only an explicit confirmation changes the owning draft.</summary>
internal static class ForgeColorPicker
{
    internal static Grid Row(Window owner, TextBox input, int? blankColor = null, bool includeHash = false)
    {
        var grid = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 5 };
        grid.Children.Add(input);
        var button = Swatch(owner, input, blankColor, includeHash);
        Grid.SetColumn(button, 1);
        grid.Children.Add(button);
        return grid;
    }

    /// <summary>Keep the swatch in sync with typed hex, selection and variable overrides.</summary>
    internal static Button Swatch(Window owner, TextBox input, int? blankColor = null, bool includeHash = false)
    {
        var chip = new Border { Width = 25, Height = 18, CornerRadius = new(3),
            BorderBrush = Brushes.Gray, BorderThickness = new(1) };
        var button = new Button { Content = chip, Padding = new Thickness(4), Name = input.Name + "Palette" };
        ToolTip.SetTip(button, EditorLocalization.Get("ForgePalette"));
        Avalonia.Automation.AutomationProperties.SetName(button, EditorLocalization.Get("ForgePalette"));
        void Update()
        {
            chip.Background = SceneSpritePresentation.TryParseTint(input.Text, out int rgb)
                ? Brush(rgb) : string.IsNullOrWhiteSpace(input.Text) && blankColor is int current ? Brush(current) : Brushes.Transparent;
            button.IsEnabled = input.IsEnabled;
        }
        input.TextChanged += (_, _) => Update();
        input.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Input.InputElement.IsEnabledProperty) Update(); };
        button.Click += async (_, _) =>
        {
            if (!input.IsEnabled) return;
            int rgb = SceneSpritePresentation.TryParseTint(input.Text, out var value) ? value : blankColor ?? 0xffffff;
            var result = await Build(rgb).ShowDialog<string?>(owner);
            if (result is not null && input.IsEnabled) input.Text = includeHash ? "#" + result : result;
        };
        Update();
        return button;
    }

    private static SolidColorBrush Brush(int rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    /// <summary>Synchronize presets, RGB sliders and hex without recursive edits.</summary>
    internal static Window Build(int initial)
    {
        var dialog = new Window { Title = EditorLocalization.Get("ForgePalette"), Width = 410, Height = 435,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Margin = new(16), Spacing = 9 };
        dialog.Content = new ScrollViewer { Content = body };
        var sample = new Border { Height = 44, CornerRadius = new(5) };
        var preview = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 4 };
        var original = new Button { Background = Brush(initial), HorizontalAlignment = HorizontalAlignment.Stretch, Height = 44 };
        ToolTip.SetTip(original, EditorLocalization.Get("ForgeOriginal"));
        preview.Children.Add(original); Grid.SetColumn(sample, 1); preview.Children.Add(sample);
        body.Children.Add(preview);
        var colors = new WrapPanel();
        body.Children.Add(colors);
        var hex = new TextBox { Name = "PaletteHex", MaxLength = 7 };
        body.Children.Add(hex);
        var sliders = new Slider[3];
        var labels = new TextBlock[3];
        var apply = new Button { Content = EditorLocalization.Get("WorkspaceProfileApply"), IsDefault = true, Name = "PaletteApply" };
        bool syncing = false;
        int rgb = initial;
        void Set(int next, bool typing = false)
        {
            if (syncing) return;
            syncing = true;
            rgb = next;
            sample.Background = Brush(rgb);
            if (!typing) hex.Text = rgb.ToString("X6");
            for (int i = 0; i < 3; i++)
            {
                int channel = (rgb >> (16 - 8 * i)) & 255;
                sliders[i].Value = channel;
                labels[i].Text = "RGB"[i] + "  " + channel;
            }
            apply.IsEnabled = true;
            syncing = false;
        }
        for (int i = 0; i < 3; i++)
        {
            var row = new Grid { ColumnDefinitions = new("64,*") };
            var slider = sliders[i] = new Slider { Minimum = 0, Maximum = 255, TickFrequency = 1, IsSnapToTickEnabled = true };
            Avalonia.Automation.AutomationProperties.SetName(slider, "RGB"[i].ToString());
            labels[i] = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(labels[i]); Grid.SetColumn(slider, 1); row.Children.Add(slider);
            body.Children.Add(row);
        }
        foreach (var slider in sliders)
            slider.ValueChanged += (_, _) => Set(((int)sliders[0].Value << 16) | ((int)sliders[1].Value << 8) | (int)sliders[2].Value);
        foreach (var color in new[] { 0x12161f,0x414958,0x9097a8,0xffffff,0xff4358,0xff943f,0xffdf55,0x96ed57,
            0x21cd85,0x22dbde,0x409cff,0x4053ed,0x9555f5,0xf25bd0,0xffadc0,0xffd49a })
        {
            var tile = new Button { Background = Brush(color), Width = 40, Height = 26, Margin = new(2) };
            ToolTip.SetTip(tile, "#" + color.ToString("X6"));
            Avalonia.Automation.AutomationProperties.SetName(tile, "#" + color.ToString("X6"));
            tile.Click += (_, _) => Set(color);
            colors.Children.Add(tile);
        }
        original.Click += (_, _) => Set(initial);
        hex.TextChanged += (_, _) =>
        {
            if (SceneSpritePresentation.TryParseTint(hex.Text, out int value)) Set(value, true);
            else apply.IsEnabled = false;
        };
        apply.Click += (_, _) =>
        {
            if (SceneSpritePresentation.TryParseTint(hex.Text, out int value)) dialog.Close(value.ToString("X6"));
        };
        var cancel = new Button { Content = EditorLocalization.Get("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => dialog.Close();
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { apply, cancel } });
        Set(initial);
        return dialog;
    }
}
