using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Bounded author settings for a keyboard interaction before any graph nodes are created.</summary>
internal sealed record InteractionScriptSettings(string Key, int Amount, string Prefix)
{
    internal static InteractionScriptSettings Default => new("E", 1, EditorLocalization.Get("ScriptInteractionMessage"));
    internal bool IsValid => Key is not null && GraphInputKeys.IsSupported(Key) &&
        Amount is >= 1 and <= 100 && Prefix is not null && Prefix.Length <= 160 && !string.IsNullOrWhiteSpace(Prefix);
}

internal sealed record TriggerScriptSelection(int Recipe, InteractionScriptSettings? Interaction);

/// <summary>Configure a new visual script in an isolated draft. Closing never edits or saves a scene graph.</summary>
internal sealed class TriggerScriptPickerWindow : Window
{
    internal TriggerScriptPickerWindow()
    {
        Title = EditorLocalization.Get("AttachScript");
        Width = 480; Height = 410; MinWidth = 370; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 12 };
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptHelp"), TextWrapping = TextWrapping.Wrap });
        var recipes = new ComboBox
        {
            Name = "TriggerScriptRecipe", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { EditorLocalization.Get("ScriptCustom"), EditorLocalization.Get("ScriptLoot"),
                EditorLocalization.Get("ScriptLevel"), EditorLocalization.Get("ScriptInteraction") }, SelectedIndex = 0
        };
        body.Children.Add(recipes);
        var options = new StackPanel { Spacing = 6, IsVisible = false };
        var defaults = InteractionScriptSettings.Default;
        var keys = GraphInputKeys.All.ToArray();
        var key = new ComboBox { Name = "TriggerScriptKey", ItemsSource = keys, SelectedIndex = Array.IndexOf(keys, defaults.Key),
            HorizontalAlignment = HorizontalAlignment.Stretch };
        var amount = new TextBox { Name = "TriggerScriptAmount", Text = defaults.Amount.ToString(CultureInfo.InvariantCulture), MaxLength = 6 };
        var prefix = new TextBox { Name = "TriggerScriptPrefix", Text = defaults.Prefix, MaxLength = 160 };
        options.Children.Add(new TextBlock { Text = EditorLocalization.Get("GraphKeyPhysical") });
        options.Children.Add(key);
        options.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptInteractionStep") });
        options.Children.Add(amount);
        options.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptInteractionPrefix") });
        options.Children.Add(prefix);
        options.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptInteractionKeyHint"), TextWrapping = TextWrapping.Wrap, Opacity = .8 });
        body.Children.Add(options);
        var status = new TextBlock { Name = "TriggerScriptStatus", Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap };
        body.Children.Add(status);
        grid.Children.Add(new ScrollViewer { Content = body });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var cancel = new Button { Name = "TriggerScriptCancel", Content = EditorLocalization.Get("Cancel") };
        var apply = new Button { Name = "TriggerScriptApply", Content = EditorLocalization.Get("GraphEditor") };
        buttons.Children.Add(cancel); buttons.Children.Add(apply); Grid.SetRow(buttons, 1); grid.Children.Add(buttons);
        TriggerScriptSelection? Read()
        {
            int recipe = recipes.SelectedIndex;
            if (recipe is < 0 or > 3) return null;
            if (recipe != 3) return new(recipe, null);
            if (key.SelectedItem is not string value || !int.TryParse(amount.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int step))
                return null;
            var settings = new InteractionScriptSettings(value, step, prefix.Text ?? "");
            return settings.IsValid ? new(recipe, settings) : null;
        }
        void Validate()
        {
            options.IsVisible = recipes.SelectedIndex == 3;
            apply.IsEnabled = Read() is not null;
            status.Text = apply.IsEnabled ? "" : EditorLocalization.Get("ScriptInteractionInvalid");
        }
        recipes.SelectionChanged += (_, _) => Validate(); key.SelectionChanged += (_, _) => Validate();
        amount.TextChanged += (_, _) => Validate(); prefix.TextChanged += (_, _) => Validate();
        cancel.Click += (_, _) => Close();
        apply.Click += (_, _) => { if (Read() is { } result) Close(result); };
        Content = grid; Validate();
    }
}
