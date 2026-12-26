using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Explicitly select one generated backup revision; selecting a row does not restore it.</summary>
internal sealed class PrefabBackupPickerWindow : Window
{
    /// <summary>Show revision metadata in UTC, sorted by file time, with no default selection.</summary>
    internal PrefabBackupPickerWindow(string file, PrefabBackupEntry[] entries)
    {
        Title = EditorLocalization.Get("PrefabBackupTitle");
        Width = 700; Height = 410; MinWidth = 460; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(18), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10 };
        grid.Children.Add(new TextBlock { Text = EditorLocalization.Format("PrefabBackupPicker", file), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
        var list = new ListBox { Name = "PrefabBackupList", ItemsSource = entries.Select(entry =>
            EditorLocalization.Format("PrefabBackupEntry", entry.ModifiedUtc.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture),
                entry.Bytes, entry.FileName)).ToArray(), SelectedIndex = -1 };
        Grid.SetRow(list, 1); grid.Children.Add(list);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var compare = new Button { Name = "PrefabBackupCompare", Content = EditorLocalization.Get("PrefabBackupCompare"), IsEnabled = false };
        var cancel = new Button { Name = "PrefabBackupCancel", Content = EditorLocalization.Get("Cancel"), IsDefault = true, IsCancel = true };
        list.SelectionChanged += (_, _) => compare.IsEnabled = list.SelectedIndex >= 0 && list.SelectedIndex < entries.Length;
        compare.Click += (_, _) => { if (list.SelectedIndex >= 0 && list.SelectedIndex < entries.Length) Close(entries[list.SelectedIndex]); };
        cancel.Click += (_, _) => Close(null);
        foreach (var button in new[] { compare, cancel }) { button.Margin = new Thickness(4); actions.Children.Add(button); }
        Grid.SetRow(actions, 2); grid.Children.Add(actions); Content = grid;
    }
}
