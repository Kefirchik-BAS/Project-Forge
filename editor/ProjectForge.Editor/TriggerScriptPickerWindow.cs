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

internal sealed record TriggerScriptSelection(int Recipe, InteractionScriptSettings? Interaction, CollectibleScriptSettings? Collectible = null, ObjectiveGateSettings? Objective = null);

/// <summary>Configure a new visual script in an isolated draft. Closing never edits or saves a scene graph.</summary>
internal sealed class TriggerScriptPickerWindow : Window
{
    internal TriggerScriptPickerWindow(bool canCollect = false, IReadOnlyList<string>? counterKeys = null,
        bool canObjective = false, IReadOnlyList<PortalRepairWindow.Destination>? destinations = null)
    {
        Title = EditorLocalization.Get("AttachScript");
        Width = 550; Height = 530; MinWidth = 400; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 12 };
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptHelp"), TextWrapping = TextWrapping.Wrap });
        var recipes = new ComboBox
        {
            Name = "TriggerScriptRecipe", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { EditorLocalization.Get("ScriptCustom"), EditorLocalization.Get("ScriptLoot"),
                EditorLocalization.Get("ScriptLevel"), EditorLocalization.Get("ScriptInteraction"),
                EditorLocalization.Get("ScriptCollectible"), EditorLocalization.Get("ScriptObjective") }, SelectedIndex = 0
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
        var collect = new StackPanel { Spacing = 6, IsVisible = false };
        var collectDefaults = CollectibleScriptSettings.Default;
        var counter = new TextBox { Name = "TriggerCollectibleCounter", Text = collectDefaults.CounterKey, MaxLength = GraphSessionState.MaxKeyLength };
        var collectAmount = new TextBox { Name = "TriggerCollectibleAmount", Text = collectDefaults.Amount.ToString(CultureInfo.InvariantCulture), MaxLength = 6 };
        var collectPrefix = new TextBox { Name = "TriggerCollectiblePrefix", Text = collectDefaults.Prefix, MaxLength = 160 };
        var suggestions = new ComboBox { Name = "TriggerCollectibleSuggestions", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = EditorLocalization.Get("ScriptCollectibleSuggestions"), ItemsSource = (counterKeys ?? [])
                .Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() };
        suggestions.IsVisible = suggestions.Items.Count != 0;
        var preview = new TextBlock { Name = "TriggerCollectiblePreview", TextWrapping = TextWrapping.Wrap, Opacity = .8 };
        collect.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptCollectibleCounter") });
        collect.Children.Add(counter); collect.Children.Add(suggestions);
        collect.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptInteractionStep") }); collect.Children.Add(collectAmount);
        collect.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptInteractionPrefix") }); collect.Children.Add(collectPrefix);
        collect.Children.Add(preview);
        collect.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptCollectibleHelp"), TextWrapping = TextWrapping.Wrap, Opacity = .8 });
        body.Children.Add(collect);
        var objective = new StackPanel { Spacing = 6, IsVisible = false };
        var goalDefaults = ObjectiveGateSettings.Default;
        var goalKey = new TextBox { Name = "TriggerObjectiveCounter", Text = goalDefaults.CounterKey, MaxLength = GraphSessionState.MaxKeyLength };
        var goalSuggestions = new ComboBox { Name = "TriggerObjectiveSuggestions", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = EditorLocalization.Get("ScriptCollectibleSuggestions"), ItemsSource = (counterKeys ?? [])
                .Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() };
        goalSuggestions.IsVisible = goalSuggestions.Items.Count != 0;
        var threshold = new TextBox { Name = "TriggerObjectiveThreshold", Text = goalDefaults.Threshold.ToString(CultureInfo.InvariantCulture), MaxLength = 7 };
        var blockedText = new TextBox { Name = "TriggerObjectiveBlockedText", Text = goalDefaults.BlockMessage, MaxLength = 160 };
        var outcome = new ComboBox { Name = "TriggerObjectiveOutcome", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { EditorLocalization.Get("ScriptObjectiveWin"), EditorLocalization.Get("ScriptObjectiveTransition") }, SelectedIndex = 0 };
        var destination = new ComboBox { Name = "TriggerObjectiveDestination", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = EditorLocalization.Get("ScriptObjectiveChooseScene"), ItemsSource = (destinations ?? []).ToArray(), SelectedIndex = -1 };
        var goalPreview = new TextBlock { Name = "TriggerObjectivePreview", TextWrapping = TextWrapping.Wrap, Opacity = .8 };
        objective.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptCollectibleCounter") });
        objective.Children.Add(goalKey); objective.Children.Add(goalSuggestions);
        objective.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptObjectiveThreshold") }); objective.Children.Add(threshold);
        objective.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptObjectiveBlockedText") }); objective.Children.Add(blockedText);
        objective.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptObjectiveOutcome") }); objective.Children.Add(outcome);
        objective.Children.Add(destination); objective.Children.Add(goalPreview);
        objective.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptObjectiveHelp"), TextWrapping = TextWrapping.Wrap, Opacity = .8 });
        body.Children.Add(objective);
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
            if (recipe is < 0 or > 5) return null;
            if (recipe == 5)
            {
                if (!canObjective || !int.TryParse(threshold.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int required)
                    || outcome.SelectedIndex is < 0 or > 1) return null;
                var action = outcome.SelectedIndex == 0 ? ObjectiveGateAction.Win : ObjectiveGateAction.ChangeScene;
                var target = action == ObjectiveGateAction.ChangeScene ? (destination.SelectedItem as PortalRepairWindow.Destination)?.Id : null;
                var gate = new ObjectiveGateSettings(goalKey.Text ?? "", required, blockedText.Text ?? "", action, target);
                return gate.IsValid ? new(recipe, null, null, gate) : null;
            }
            if (recipe == 4)
            {
                if (!canCollect || !int.TryParse(collectAmount.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int add))
                    return null;
                var collectible = new CollectibleScriptSettings(counter.Text ?? "", add, collectPrefix.Text ?? "");
                return collectible.IsValid ? new(recipe, null, collectible) : null;
            }
            if (recipe != 3) return new(recipe, null);
            if (key.SelectedItem is not string value || !int.TryParse(amount.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int step))
                return null;
            var settings = new InteractionScriptSettings(value, step, prefix.Text ?? "");
            return settings.IsValid ? new(recipe, settings) : null;
        }
        void Validate()
        {
            options.IsVisible = recipes.SelectedIndex == 3;
            collect.IsVisible = recipes.SelectedIndex == 4;
            objective.IsVisible = recipes.SelectedIndex == 5;
            destination.IsVisible = objective.IsVisible && outcome.SelectedIndex == 1;
            var result = Read();
            apply.IsEnabled = result is not null;
            preview.Text = result?.Collectible is { } item
                ? EditorLocalization.Format("ScriptCollectiblePreview", item.Amount, item.CounterKey) : "";
            goalPreview.Text = result?.Objective is { } gate
                ? EditorLocalization.Format("ScriptObjectivePreview", gate.CounterKey, gate.Threshold,
                    gate.Action == ObjectiveGateAction.Win ? EditorLocalization.Get("ScriptObjectiveWin") :
                    (destination.SelectedItem as PortalRepairWindow.Destination)?.ToString() ?? "",
                    gate.FailurePrefix) : "";
            status.Text = apply.IsEnabled ? "" : EditorLocalization.Get(recipes.SelectedIndex switch
            {
                4 => canCollect ? "ScriptCollectibleInvalid" : "ScriptCollectibleIneligible",
                5 => !canObjective ? "ScriptObjectiveIneligible" : outcome.SelectedIndex == 1 && destination.SelectedItem is null
                    ? "ScriptObjectiveChooseScene" : "ScriptObjectiveInvalid",
                _ => "ScriptInteractionInvalid"
            });
        }
        recipes.SelectionChanged += (_, _) => Validate(); key.SelectionChanged += (_, _) => Validate();
        amount.TextChanged += (_, _) => Validate(); prefix.TextChanged += (_, _) => Validate();
        counter.TextChanged += (_, _) => Validate(); collectAmount.TextChanged += (_, _) => Validate(); collectPrefix.TextChanged += (_, _) => Validate();
        suggestions.SelectionChanged += (_, _) => { if (suggestions.SelectedItem is string value) counter.Text = value; };
        goalSuggestions.SelectionChanged += (_, _) => { if (goalSuggestions.SelectedItem is string value) goalKey.Text = value; };
        goalKey.TextChanged += (_, _) => Validate(); threshold.TextChanged += (_, _) => Validate(); blockedText.TextChanged += (_, _) => Validate();
        outcome.SelectionChanged += (_, _) => Validate(); destination.SelectionChanged += (_, _) => Validate();
        cancel.Click += (_, _) => Close();
        apply.Click += (_, _) => { if (Read() is { } result) Close(result); };
        Content = grid; Validate();
    }
}
