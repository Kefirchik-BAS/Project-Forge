using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    internal sealed record GraphNavigationState(string Query, int Scope, Guid? Result, Guid[] Back, Guid[] Forward);

    internal sealed record GraphTab(ForgeSceneManifest Scene, SceneGraphSource? Source,
        SceneGraphDraft? Draft = null, GraphDocument? Baseline = null, Guid? Selected = null,
        double Zoom = 1, Vector Offset = default, GraphNavigationState? Navigation = null, GraphSidebarState? Sidebar = null, Guid[]? Group = null);

    /// <summary>A target is constructed successfully before its predecessor is allowed to close.</summary>
    internal sealed record TabTransition(GraphTab Target, GraphTab Previous, GraphEditorWindow Editor, bool NewTab);

    /// <summary>Each scene owns its draft, undo stack, baseline and initial file digest until explicitly saved or closed.</summary>
    internal sealed class GraphSession
    {
        internal readonly Dictionary<Guid, GraphTab> Tabs = new();
        internal TabTransition? Next;
        internal PendingSceneSave? Pending;
        internal GraphClipboardState? Clipboard;
        internal GraphTab? Find(Guid id) => Tabs.GetValueOrDefault(id);
    }

    private bool _closePromptPending;
    private TextBlock? _activeTabLabel;
    private bool CompoundSceneAlreadyWritten()=>_pendingScene is {Written:true,ValidateBeforeSave:not null};

    /// <summary>Compare exact authored content on close, not undo availability or the original file's formatting.</summary>
    private bool HasGraphChanges()
    {
        if (ReferenceEquals(_draft.Document, _baseline)) return false;
        try { return !GraphJson.Serialize(_baseline).AsSpan().SequenceEqual(GraphJson.Serialize(_draft.Document)); }
        catch (Exception error) when (error is InvalidDataException or System.Text.Json.JsonException or NotSupportedException)
        { return true; } // An invalid or oversized unsaved draft must never be treated as clean.
    }

    /// <summary>Fast visual marker for authored changes; the close decision performs the exact comparison.</summary>
    private void RefreshGraphDirtyLabel()
    {
        string name = _scene.Name + (ReferenceEquals(_draft.Document, _baseline) ? "" : " *");
        Title = T("GraphEditor") + " · " + name;
        if (_activeTabLabel is not null) _activeTabLabel.Text = name;
    }

    /// <summary>Native close and owner/application teardown must not silently discard a dirty graph.
    /// Trusted programmatic self-close callers are explicit Save, deliberate tab switch, or test disposal.</summary>
    private void OnGraphClosing(object? sender, WindowClosingEventArgs args)
    {
        if (_saving || _closePromptPending) { args.Cancel = true; return; }
        if (args.IsProgrammatic && args.CloseReason is not
            (WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown)) return;
        if (!HasGraphChanges() && !CompoundSceneAlreadyWritten()) return;
        args.Cancel = true;
        RequestGraphClose();
    }

    /// <summary>Footer Close/ESC and native X share a deferred confirmation; repeated close requests cannot stack dialogs.</summary>
    private void RequestGraphClose()
    {
        if (_saving || _closePromptPending || !IsVisible) return;
        if (!HasGraphChanges() && !CompoundSceneAlreadyWritten()) { Close(false); return; }
        _closePromptPending = true;
        Dispatcher.UIThread.Post(async () =>
        {
            bool discard = false;
            try
            {
                if (!IsVisible) return;
                discard = await BuildGraphClosePrompt().ShowDialog<bool>(this);
            }
            catch (Exception error) { if (IsVisible) _status.Text = error.Message; }
            finally { _closePromptPending = false; }
            if (discard && IsVisible && !_saving) Close(false);
        });
    }

    /// <summary>Only the explicit Discard button loses this tab's draft; default, Escape and X return to editing.</summary>
    private Window BuildGraphClosePrompt()
    {
        var dialog = new Window { Title = T("GraphUnsavedTitle"), Width = 500, Height = 245,
            MinWidth = 390, MinHeight = 210, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new Grid { Margin = new Thickness(16), RowDefinitions = new("*,Auto"), RowSpacing = 10 };
        var text = new StackPanel { Spacing = 8 };
        text.Children.Add(new TextBlock { Text = _scene.Name, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
        text.Children.Add(new TextBlock { Text = T(CompoundSceneAlreadyWritten()?"GraphCompoundPartialClose":"GraphUnsavedHelp"), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new ScrollViewer { Content = text });
        var keep = new Button { Name = "GraphKeepEditing", Content = T("GraphKeepEditing"), IsDefault = true, IsCancel = true };
        keep.Click += (_, _) => dialog.Close(false);
        var discard = new Button { Name = "GraphDiscardDraft", Content = T("GraphDiscardDraft") };
        discard.Click += (_, _) => dialog.Close(true);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { keep, discard } };
        keep.Margin = new Thickness(0, 0, 6, 3); discard.Margin = new Thickness(0, 0, 0, 3);
        Grid.SetRow(buttons, 1); body.Children.Add(buttons); dialog.Content = body;
        dialog.Opened += (_, _) => keep.Focus();
        return dialog;
    }

    /// <summary>Keep exactly one modal owner alive across tab changes; do not throw away a failed target's draft.</summary>
    internal static async Task<bool> RunSessionAsync(Window owner, ForgeProjectManifest project,
        ForgeSceneManifest scene, SceneGraphSource? source, ForgeSceneManifest[] catalog, Guid? initial, Guid? initialObject = null,Guid? initialParameter=null,
        ObjectScriptStart initialObjectStart=ObjectScriptStart.Browse, LogicDebugSnapshot? recordedEvent=null, PendingSceneSave? pending=null,bool initialBreakableEvent=false,GuidedWorldEditRoute? initialWorldEdit=null)
    {
        var session = new GraphSession { Pending = pending };
        var all = catalog.Where(c => c.SceneId != scene.SceneId).Prepend(scene).ToArray();
        var current = new GraphTab(scene, source);
        session.Tabs[current.Scene.SceneId] = current;
        var editor = new GraphEditorWindow(project, current.Scene, current.Source, all, initialNode: initial, session: session);
        if (recordedEvent is not null && initial is Guid origin)
            editor.AttachRecordedEvent(recordedEvent, origin);
        // Open the existing object dialog once on the initial tab, after normal modal activation.
        // Later tab transitions restore the ordinary draft/viewport rather than opening another dialog.
        if (initialObject is Guid target && scene.Entities.Count(e => e.Id == target) == 1)
        {
            var first = editor;
            EventHandler? opened = null;
            opened = (_, _) =>
            {
                first.Opened -= opened;
                Dispatcher.UIThread.Post(async () =>
                {
                    if (!first.IsVisible || first._saving || first._closePromptPending) return;
                    try
                    {
                        if(initialBreakableEvent)first.OpenBreakableEvent(target);
                        else if(initialParameter is Guid id &&
                            SceneGraphDraft.ParameterOwners(first._draft.Document).TryGetValue(id,out var binding) &&
                            binding.Entity==target)
                        {
                            if(await first.EditOwnedIntegerAsync(first,scene.Entities.Single(e=>e.Id==target),id) is not null)
                                first.Refresh();
                        }
                        else await first.ObjectScriptsAsync(target,initialObjectStart);
                    }
                    catch (Exception error) { first._status.Text = error.Message; }
                }, DispatcherPriority.Loaded);
            };
            first.Opened += opened;
        }
        if(initialWorldEdit is {} worldEdit&&initial==worldEdit.Entry)
        {
            var first=editor;
            EventHandler? opened=null;
            opened=(_,_)=>{
                first.Opened-=opened;
                Dispatcher.UIThread.Post(()=>{
                    try{first.OpenGuidedWorldEdit(worldEdit);}
                    catch(Exception error){if(first.IsVisible)first._status.Text=error.Message;}
                },DispatcherPriority.Loaded);
            };
            first.Opened+=opened;
        }
        TabTransition? transition = null;
        bool anySaved = false;
        while (true)
        {
            session.Next = null;
            try { anySaved |= await editor.ShowDialog<bool>(owner); }
            catch (Exception error) when ((transition is not null || current.Draft is not null) && owner.IsVisible)
            {
                // A platform open may fail after construction. Keep any existing target draft,
                // or an edited new target, and restore the exact predecessor instead of Last().
                var failed = editor.CaptureTab(current);
                if (transition is { NewTab: true } && !editor.HasGraphChanges()) session.Tabs.Remove(current.Scene.SceneId);
                else session.Tabs[current.Scene.SceneId] = failed;
                if (editor.IsVisible) editor.Close(false);
                var preferred = transition?.Previous ?? failed;
                session.Tabs[preferred.Scene.SceneId] = preferred;
                // With no predecessor, surface the open error before retrying instead of spinning.
                if (transition is null && !await RetryGraphTabAsync(owner, preferred.Scene.Name, error))
                    session.Tabs.Remove(preferred.Scene.SceneId);
                var restored = await RestoreTabAsync(session.Find(preferred.Scene.SceneId));
                if (restored is null) return anySaved;
                (current, editor) = restored.Value;
                editor._status.Text = T("GraphSwitchFailed") + " · " + error.Message;
                transition = null;
                continue;
            }
            transition = null;
            if (session.Next is { } next)
            {
                transition = next; current = next.Target; editor = next.Editor;
                continue;
            }
            session.Tabs.Remove(current.Scene.SceneId);
            var reopened = await RestoreTabAsync(null);
            if (reopened is null) return anySaved;
            (current, editor) = reopened.Value;
        }

        // Returning to a previously opened tab is normally infallible. If it cannot be
        // reconstructed, keep it in memory until the user retries or explicitly discards it.
        async Task<(GraphTab Tab, GraphEditorWindow Editor)?> RestoreTabAsync(GraphTab? preferred)
        {
            while (session.Tabs.Count != 0)
            {
                var tab = preferred ?? session.Tabs.Values.Last();
                try { return (tab, new GraphEditorWindow(project, tab.Scene, tab.Source, all, session: session)); }
                catch (Exception error)
                {
                    if (await RetryGraphTabAsync(owner, tab.Scene.Name, error)) continue;
                    session.Tabs.Remove(tab.Scene.SceneId);
                    preferred = null;
                }
            }
            return null;
        }
    }

    /// <summary>Recovery only for unexpected reconstruction errors; closing the warning retries rather than discarding.</summary>
    private static Task<bool> RetryGraphTabAsync(Window owner, string sceneName, Exception error)
    {
        var warning = new Window { Title = T("GraphEditor"), Width = 500, Height = 270,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Margin = new Thickness(16), Spacing = 10 };
        body.Children.Add(new TextBlock { Text = sceneName, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = T("GraphRetryHelp") + "\n" + error.Message, TextWrapping = TextWrapping.Wrap });
        var retry = new Button { Content = T("GraphRetryTab"), IsDefault = true, IsCancel = true };
        retry.Click += (_, _) => warning.Close(true);
        var discard = new Button { Content = T("GraphDiscardDraft") };
        discard.Click += (_, _) => warning.Close(false);
        body.Children.Add(new WrapPanel { Children = { retry, discard } });
        warning.Content = new ScrollViewer { Content = body };
        // Window X returns the default dialog result, so treat nullable false only as explicit discard.
        return ConfirmRetryAsync();
        async Task<bool> ConfirmRetryAsync()
        {
            bool? result = await warning.ShowDialog<bool?>(owner);
            return result != false;
        }
    }

    /// <summary>Capture authored edits, the original baseline and viewport without writing or recompiling the graph.</summary>
    private GraphTab CaptureTab(GraphTab tab) => tab with
    {
        Draft = _draft, Baseline = _baseline, Selected = _selected, Zoom = _zoom, Offset = _scroll.Offset,
        Navigation = new(_findText.Text ?? "", _findScope.SelectedIndex,
            (_findResults.SelectedItem as Choice)?.Id, _backNodes.ToArray(), _forwardNodes.ToArray()),
        Sidebar = CaptureGraphSidebar(),
        Group = _draft.Document.Nodes.Where(node => _groupNodes.Contains(node.Id)).Select(node => node.Id).ToArray()
    };

    /// <summary>Validate the target editor while the previous modal is still visible. A failed target never closes it.</summary>
    private void SwitchTab(GraphSession session, ForgeSceneManifest target, SceneGraphSource? source, Guid? initialNode = null)
    {
        if (_saving || _closePromptPending || !IsVisible || target.SceneId == _scene.SceneId || session.Next is not null) return;
        var previous = CaptureTab(session.Tabs[_scene.SceneId]);
        var existing = session.Find(target.SceneId);
        var next = existing ?? new GraphTab(target, source);
        session.Tabs[_scene.SceneId] = previous;
        session.Tabs[target.SceneId] = next;
        try
        {
            var prepared = new GraphEditorWindow(_project, next.Scene, next.Source, _targets.Append(_scene).ToArray(), initialNode: initialNode, session: session);
            if(initialNode.HasValue)prepared.ShowGraphSidebar(GraphSidebarSection.Properties);
            session.Next = new TabTransition(next, previous, prepared, existing is null);
            Close(false);
        }
        catch (Exception error)
        {
            session.Next = null;
            if (existing is null) session.Tabs.Remove(target.SceneId);
            _status.Text = T("GraphSwitchFailed") + " · " + error.Message;
        }
    }

    /// <summary>Expose unambiguous scene tabs and keyboard traversal without creating nested editors.</summary>
    private Control BuildGraphTabs(GraphSession session)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var tab in session.Tabs.Values)
        {
            var label = new TextBlock { Text = tab.Scene.Name + (tab.Draft is not null && !ReferenceEquals(tab.Draft.Document, tab.Baseline) ? " *" : "") };
            var button = new Button { Name = "GraphSceneTab", Tag = tab.Scene.SceneId, Content = label,
                Margin = new Thickness(0, 0, 5, 3), Padding = new Thickness(10, 4) };
            ToolTip.SetTip(button, System.IO.Path.GetFileName(tab.Scene.SceneFilePath) + " · Ctrl+Tab");
            if (tab.Scene.SceneId == _scene.SceneId) { button.Classes.Add("primary"); _activeTabLabel = label; }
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
