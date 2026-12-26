using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Confirmation and before/after summary only; no file changes occur inside the window.</summary>
internal sealed class PrefabSourceReplaceWindow : Window
{
    /// <summary>Display the exact file and root identities, materialized values and changed component categories.</summary>
    internal PrefabSourceReplaceWindow(PrefabReplacementPlan plan, string? backupFile = null)
    {
        string T(string key) => EditorLocalization.Get(key);
        Title = T(backupFile is null ? "ReplacePrefabTitle" : "PrefabBackupRestoreTitle"); Width = 580; Height = 470; MinWidth = 460; MinHeight = 350;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(18), RowDefinitions = new("*,Auto"), RowSpacing = 10 };
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock { Text = EditorLocalization.Format("ReplacePrefabFile", plan.Before.Name, plan.FileName),
            FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new SelectableTextBlock { Text = plan.Before.PrefabId.ToString("D"),
            FontSize = 11, TextWrapping = TextWrapping.Wrap });
        if (backupFile is not null) body.Children.Add(new SelectableTextBlock { Text = EditorLocalization.Format("PrefabBackupChosen", backupFile), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = T(backupFile is null ? "ReplacePrefabHelp" : "PrefabBackupRestoreHelp"), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = T("ReplacePrefabBefore"), FontWeight = FontWeight.SemiBold });
        body.Children.Add(new TextBlock { Name = "ReplacePrefabBeforeDetails", Text = Describe(plan.Before.Root), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = T(backupFile is null ? "ReplacePrefabAfter" : "PrefabBackupAfter"), FontWeight = FontWeight.SemiBold });
        body.Children.Add(new TextBlock { Name = "ReplacePrefabAfterDetails", Text = Describe(plan.After.Root), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = T("ReplacePrefabComponentChanges"), FontWeight = FontWeight.SemiBold });
        body.Children.Add(new SelectableTextBlock { Name = "ReplacePrefabChanges", Text = DescribeChanges(plan.Before.Root, plan.After.Root), TextWrapping = TextWrapping.Wrap });
        grid.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var confirm = new Button { Name = "ReplacePrefabConfirm", Content = T(backupFile is null ? "ReplacePrefabConfirm" : "PrefabBackupRestoreConfirm") };
        var cancel = new Button { Name = "ReplacePrefabCancel", Content = T("Cancel"), IsDefault = true, IsCancel = true };
        confirm.Click += (_, _) => Close(true); cancel.Click += (_, _) => Close(false);
        foreach (var button in new[] { confirm, cancel }) { button.Margin = new Thickness(4); buttons.Children.Add(button); }
        Grid.SetRow(buttons, 1); grid.Children.Add(buttons); Content = grid;
    }

    /// <summary>Summarize the root's independent placement and activity, using precise numeric values.</summary>
    private static string Describe(ForgeSceneEntity entity)
    {
        var pose = ForgeSceneTransform2D.Read(entity);
        string F(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        return EditorLocalization.Format("ReplacePrefabRootDetails", entity.Name, entity.Enabled ?
            EditorLocalization.Get("GroupAppearanceOn") : EditorLocalization.Get("GroupAppearanceOff"),
            F(pose.PositionX), F(pose.PositionY), F(pose.RotationDegrees), F(pose.ScaleX), F(pose.ScaleY));
    }

    /// <summary>List exactly which component types are added, removed or have different serialized values.</summary>
    private static string DescribeChanges(ForgeSceneEntity before, ForgeSceneEntity after)
    {
        var old = before.Components.ToDictionary(c => c.TypeId, StringComparer.Ordinal);
        var next = after.Components.ToDictionary(c => c.TypeId, StringComparer.Ordinal);
        var changes = new List<string>();
        foreach (var key in old.Keys.Union(next.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (!old.TryGetValue(key, out var a))
                changes.Add(EditorLocalization.Format("ReplacePrefabComponentAdded", key));
            else if (!next.TryGetValue(key, out var b))
                changes.Add(EditorLocalization.Format("ReplacePrefabComponentRemoved", key));
            else if (!JsonElement.DeepEquals(JsonSerializer.SerializeToElement(a), JsonSerializer.SerializeToElement(b)))
                changes.Add(EditorLocalization.Format("ReplacePrefabComponentChanged", key));
        }
        return changes.Count == 0 ? EditorLocalization.Get("ReplacePrefabNoComponentChanges") : string.Join("\n", changes);
    }
}
