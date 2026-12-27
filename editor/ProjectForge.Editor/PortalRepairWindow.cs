using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Shows one explicit, reversible correction. A destination must be selected by the user.</summary>
internal sealed class PortalRepairWindow : Window
{
    internal sealed record Destination(Guid Id, string Name, string File, long Length, DateTime WriteUtc)
    {
        public override string ToString() => $"{Safe(Name)} ({Safe(File)}) · {Id:D}";
        internal static string Safe(string label) => new(label.Take(160).Select(ch => char.IsControl(ch) ||
            char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format ? ' ' : ch).ToArray());

        /// <summary>Capture the displayed identity and source revision metadata for revalidation.</summary>
        internal static Destination FromScene(ForgeSceneManifest scene)
        {
            var info = new FileInfo(scene.SceneFilePath);
            if ((info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException("A portal destination must be a regular scene file.");
            return new(scene.SceneId, scene.Name, info.Name, info.Length, info.LastWriteTimeUtc);
        }
    }

    internal PortalRepairWindow(ForgeSceneEntity entity, Guid old, Destination[] choices)
    {
        Title = EditorLocalization.Get("InspectRepairPortalTitle");
        Width = 660; Height = 290; MinWidth = 500; MinHeight = 250;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var list = new ComboBox { Name = "PortalRepairDestination", ItemsSource = choices,
            PlaceholderText = EditorLocalization.Get("InspectRepairPortalPick"), SelectedIndex = -1,
            HorizontalAlignment = HorizontalAlignment.Stretch };
        var before = new TextBlock { Text = EditorLocalization.Format("InspectRepairPortalFrom", Destination.Safe(entity.Name), entity.Id, old),
            TextWrapping = TextWrapping.Wrap };
        var after = new TextBlock { Name = "PortalRepairAfter", TextWrapping = TextWrapping.Wrap };
        var help = new TextBlock { Text = EditorLocalization.Get("InspectRepairPortalHelp"), TextWrapping = TextWrapping.Wrap };
        var apply = new Button { Name = "PortalRepairApply", Content = EditorLocalization.Get("InspectRepairPortalApply"), IsEnabled = false };
        var cancel = new Button { Name = "PortalRepairCancel", Content = EditorLocalization.Get("Cancel") };
        list.SelectionChanged += (_, _) =>
        {
            var destination = list.SelectedItem as Destination;
            apply.IsEnabled = destination is not null;
            after.Text = destination is null ? EditorLocalization.Get("InspectRepairPortalPick") :
                EditorLocalization.Format("InspectRepairPortalTo", destination.ToString());
        };
        after.Text = EditorLocalization.Get("InspectRepairPortalPick");
        apply.Click += (_, _) => { if (apply.IsEnabled && list.SelectedItem is Destination chosen) Close(chosen); };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { cancel, apply } };
        Content = new ScrollViewer { Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { before, list, after, help, buttons } } };
    }
}
