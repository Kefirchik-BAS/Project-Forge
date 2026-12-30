using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Clear the focused sidebar filter without passing Escape to scene tools.</summary>
    private void OnStudioFilterKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if(e.Handled || e.Key!=Avalonia.Input.Key.Escape || sender is not TextBox field ||
            string.IsNullOrEmpty(field.Text))return;
        e.Handled=true;
        field.Text="";
    }

    /// <summary>Use top-level sections only and respect inspector visibility and search filters.</summary>
    private Expander[] DockSections(Button source)
    {
        var scroll = source.Tag as string == "Left" ? ForgeLeftScroll : InspectorScrollViewer;
        return scroll.GetLogicalDescendants().OfType<Expander>().Where(section =>
            section.IsVisible && section.GetLogicalAncestors().TakeWhile(a => a != scroll)
                .All(a => a is not Expander && a is not Control { IsVisible: false })).ToArray();
    }

    /// <summary>Build a localized index from the sections currently offered by this panel.</summary>
    private void OnSectionJump(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        var menu = new ContextMenu();
        foreach (var section in DockSections(button))
        {
            var title = section.Tag is string key ? EditorLocalization.Get(key) : section.Header as string;
            if (string.IsNullOrWhiteSpace(title)) continue;
            var item = new MenuItem { Header = title };
            item.Click += (_, _) =>
            {
                section.IsExpanded = true;
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (section.IsVisible) section.BringIntoView(new Avalonia.Rect(0,0,1,32));
                }, Avalonia.Threading.DispatcherPriority.Loaded);
            };
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 0) menu.Open(button);
    }

    /// <summary>Expand visible groups without changing hidden sections.</summary>
    private void OnExpandSections(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button) foreach (var section in DockSections(button)) section.IsExpanded = true;
    }

    /// <summary>Collapse visible groups while retaining their controls and values.</summary>
    private void OnFoldSections(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button) foreach (var section in DockSections(button)) section.IsExpanded = false;
    }
}
