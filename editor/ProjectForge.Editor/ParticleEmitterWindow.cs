using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.Gameplay;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Edits a single bounded source; Cancel never publishes authored data.</summary>
internal sealed class ParticleEmitterWindow : Window
{
    private readonly TextBox[] _fields;
    private readonly ComboBox _shape;
    private readonly TextBlock _error = new() { Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap };

    internal ParticleEmitterWindow(ParticleEmitterSettings settings)
    {
        Title = EditorLocalization.Get("ParticleEdit");
        Width = 500; Height = 660; MinWidth = 390; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        string[] labels = ["ParticleRate", "ParticleLife", "ParticleSpeed", "ParticleDirection",
            "ParticleSpread", "ParticleGravity", "ParticleSize", "ParticleColor", "ParticleEndSize", "ParticleEndColor"];
        string[] values = [settings.Rate.ToString(CultureInfo.InvariantCulture), settings.LifetimeTicks.ToString(CultureInfo.InvariantCulture),
            settings.Speed.ToString(CultureInfo.InvariantCulture), settings.Direction.ToString(CultureInfo.InvariantCulture),
            settings.Spread.ToString(CultureInfo.InvariantCulture), settings.Gravity.ToString(CultureInfo.InvariantCulture),
            settings.Size.ToString(CultureInfo.InvariantCulture), "#" + settings.Rgb.ToString("X6", CultureInfo.InvariantCulture),
            settings.EndSize == 0 ? "" : settings.EndSize.ToString(CultureInfo.InvariantCulture),
            settings.EndRgb == -1 ? "" : "#" + settings.EndRgb.ToString("X6", CultureInfo.InvariantCulture)];
        _fields = new TextBox[labels.Length];
        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("*,120"), ColumnSpacing = 10, RowSpacing = 7 };
        for (int i = 0; i < labels.Length; i++)
        {
            form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = EditorLocalization.Get(labels[i]), TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center };
            var box = _fields[i] = new TextBox { Name = labels[i], Text = values[i], MaxLength = 8,
                PlaceholderText = i >= 8 ? EditorLocalization.Get("ParticleKeepStart") : null };
            box.TextChanged += (_, _) => _error.Text = "";
            Avalonia.Automation.AutomationProperties.SetName(box, label.Text);
            Grid.SetRow(label, i); form.Children.Add(label);
            Grid.SetRow(box, i); Grid.SetColumn(box, 1); form.Children.Add(box);
        }
        form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var shapeLabel = new TextBlock { Text = EditorLocalization.Get("ParticleShape"), VerticalAlignment = VerticalAlignment.Center };
        _shape = new ComboBox { Name = "ParticleShapeInput", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { EditorLocalization.Get("ParticleSquare"), EditorLocalization.Get("ParticleCircle"), EditorLocalization.Get("ParticleDiamond") },
            SelectedIndex = (int)settings.Shape };
        _shape.SelectionChanged += (_, _) => _error.Text = "";
        Avalonia.Automation.AutomationProperties.SetName(_shape, shapeLabel.Text);
        Grid.SetRow(shapeLabel, labels.Length); form.Children.Add(shapeLabel);
        Grid.SetRow(_shape, labels.Length); Grid.SetColumn(_shape, 1); form.Children.Add(_shape);
        var accept = new Button { Name = "ParticleApply", Content = EditorLocalization.Get("SaveNow") };
        var cancel = new Button { Name = "ParticleCancel", Content = EditorLocalization.Get("Cancel") };
        accept.Click += (_, _) => { if (TryRead(out var result)) Close(result); else _error.Text = EditorLocalization.Get("ParticleInvalid"); };
        cancel.Click += (_, _) => Close(null);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { accept, cancel } };
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(14), Children =
        {
            new TextBlock { Text = EditorLocalization.Get("ParticleHint"), TextWrapping = TextWrapping.Wrap },
            form, _error, buttons
        } };
        Content = new ScrollViewer { Content = body };
    }

    /// <summary>Parse only bounded integer fields and six hexadecimal RGB digits; no partial apply.</summary>
    private bool TryRead(out ParticleEmitterSettings result)
    {
        result = default;
        var numbers = new int[7];
        for (int i = 0; i < numbers.Length; i++)
            if (!int.TryParse(_fields[i].Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out numbers[i])) return false;
        if (!TryColor(_fields[7].Text, out int color)) return false;
        int endSize = 0, endColor = -1;
        if (!string.IsNullOrWhiteSpace(_fields[8].Text) &&
            (!int.TryParse(_fields[8].Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out endSize) || endSize == 0))
            return false;
        if (!string.IsNullOrWhiteSpace(_fields[9].Text) && !TryColor(_fields[9].Text, out endColor)) return false;
        result = new ParticleEmitterSettings(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4], numbers[5], numbers[6], color, endSize, endColor, (ParticleShape)_shape.SelectedIndex);
        return result.IsValid;
    }

    /// <summary>Reads exactly six hexadecimal RGB digits, with optional # prefix.</summary>
    private static bool TryColor(string? text, out int color)
    {
        color = 0;
        string rgb = (text ?? "").Trim();
        if (rgb.StartsWith('#')) rgb = rgb[1..];
        return rgb.Length == 6 && int.TryParse(rgb, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out color);
    }
}
