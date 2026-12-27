using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    internal sealed record GraphTab(ForgeSceneManifest Scene, SceneGraphSource? Source,
        SceneGraphDraft? Draft = null, Guid? Selected = null, double Zoom = 1, Vector Offset = default);

    /// <summary>Each scene owns its draft, undo stack and initial file digest until explicitly saved or closed.</summary>
    internal sealed class GraphSession
    {
        internal readonly Dictionary<Guid, GraphTab> Tabs = new();
        internal GraphTab? Next;
        internal GraphTab? Find(Guid id) => Tabs.GetValueOrDefault(id);
    }

    /// <summary>Keep exactly one modal owner alive at a time, even across a long series of tab changes.</summary>
    internal static async Task<bool> RunSessionAsync(Window owner, ForgeProjectManifest project,
        ForgeSceneManifest scene, SceneGraphSource? source, ForgeSceneManifest[] catalog, Guid? initial)
    {
        var session = new GraphSession();
        var all = catalog.Where(c => c.SceneId != scene.SceneId).Prepend(scene).ToArray();
        var current = new GraphTab(scene, source);
        bool anySaved = false;
        while (true)
        {
            session.Tabs[current.Scene.SceneId] = current;
            session.Next = null;
            GraphEditorWindow editor;
            try
            {
                editor = new GraphEditorWindow(project, current.Scene, current.Source, all,
                    initialNode: initial, session: session);
            }
            catch (Exception error) when (session.Tabs.Count > 1)
            {
                session.Tabs.Remove(current.Scene.SceneId);
                current = session.Tabs.Values.Last();
                var warning = new Window { Title = T("GraphEditor"), Width = 480, Height = 190,
                    Content = new TextBlock { Text = error.Message, Margin = new(12),
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap } };
                await warning.ShowDialog(owner);
                continue;
            }
            initial = null;
            anySaved |= await editor.ShowDialog<bool>(owner);
            if (session.Next is { } next) { current = next; continue; }
            session.Tabs.Remove(current.Scene.SceneId);
            if (session.Tabs.Count == 0) return anySaved;
            current = session.Tabs.Values.Last();
        }
    }

    /// <summary>Capture authored edits and the viewport without writing or recompiling the graph.</summary>
    private void SwitchTab(GraphSession session, ForgeSceneManifest target, SceneGraphSource? source)
    {
        if (_saving || !IsVisible || target.SceneId == _scene.SceneId || session.Next is not null) return;
        session.Tabs[_scene.SceneId] = session.Tabs[_scene.SceneId] with
            { Draft = _draft, Selected = _selected, Zoom = _zoom, Offset = _scroll.Offset };
        session.Next = session.Find(target.SceneId) ?? new GraphTab(target, source);
        Close(false);
    }

    /// <summary>Expose unambiguous scene tabs and keyboard traversal without creating nested editors.</summary>
    private Control BuildGraphTabs(GraphSession session)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var tab in session.Tabs.Values)
        {
            var button = new Button { Content = new TextBlock { Text = tab.Scene.Name },
                Margin = new Thickness(0, 0, 5, 3), Padding = new Thickness(10, 4) };
            ToolTip.SetTip(button, System.IO.Path.GetFileName(tab.Scene.SceneFilePath) + " · Ctrl+Tab");
            if (tab.Scene.SceneId == _scene.SceneId) button.Classes.Add("primary");
            button.Click += (_, _) => SwitchTab(session, tab.Scene, tab.Source);
            row.Children.Add(button);
        }
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Tab || !e.KeyModifiers.HasFlag(KeyModifiers.Control) || session.Tabs.Count < 2) return;
            var tabs = session.Tabs.Values.ToArray();
            int index = Array.FindIndex(tabs, t => t.Scene.SceneId == _scene.SceneId);
            var next = tabs[(index + (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1) + tabs.Length) % tabs.Length];
            e.Handled = true;
            SwitchTab(session, next.Scene, next.Source);
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        return row;
    }
}
