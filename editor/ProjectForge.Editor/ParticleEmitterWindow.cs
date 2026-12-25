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
    private readonly TextBlock _error = new() { Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap };

    internal ParticleEmitterWindow(ParticleEmitterSettings settings)
    {
        Title = EditorLocalization.Get("ParticleEdit");
        Width = 480; Height = 530; MinWidth = 390; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        string[] labels = ["ParticleRate", "ParticleLife", "ParticleSpeed", "ParticleDirection",
            "ParticleSpread", "ParticleGravity", "ParticleSize", "ParticleColor"];
        string[] values = [settings.Rate.ToString(CultureInfo.InvariantCulture), settings.LifetimeTicks.ToString(CultureInfo.InvariantCulture),
            settings.Speed.ToString(CultureInfo.InvariantCulture), settings.Direction.ToString(CultureInfo.InvariantCulture),
            settings.Spread.ToString(CultureInfo.InvariantCulture), settings.Gravity.ToString(CultureInfo.InvariantCulture),
            settings.Size.ToString(CultureInfo.InvariantCulture), "#" + settings.Rgb.ToString("X6", CultureInfo.InvariantCulture)];
        _fields = new TextBox[labels.Length];
        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("*,120"), ColumnSpacing = 10, RowSpacing = 7 };
        for (int i = 0; i < labels.Length; i++)
        {
            form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = EditorLocalization.Get(labels[i]), TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center };
            var box = _fields[i] = new TextBox { Name = labels[i], Text = values[i], MaxLength = 8 };
            Avalonia.Automation.AutomationProperties.SetName(box, label.Text);
            Grid.SetRow(label, i); form.Children.Add(label);
            Grid.SetRow(box, i); Grid.SetColumn(box, 1); form.Children.Add(box);
        }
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
        string rgb = (_fields[7].Text ?? "").Trim();
        if (rgb.StartsWith('#')) rgb = rgb[1..];
        if (rgb.Length != 6 || !int.TryParse(rgb, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var color))
            return false;
        result = new ParticleEmitterSettings(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4], numbers[5], numbers[6], color);
        return result.IsValid;
    }
}
