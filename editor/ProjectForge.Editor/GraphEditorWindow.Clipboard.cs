using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    internal sealed record GraphClipboardState(Guid ProjectId, Guid SceneId, GraphNodeClipboard Clip, Rect Bounds);
    private readonly GraphSession? _clipboardSession;
    private GraphClipboardState? _localClipboard;

    /// <summary>Keep the last explicit copy only for this project's current graph-tab session.</summary>
    private GraphClipboardState? CurrentClipboard => _clipboardSession is null ? _localClipboard : _clipboardSession.Clipboard;

    /// <summary>Never retain clipboard data beyond the current graph editor session.</summary>
    private void SetClipboard(GraphClipboardState? value)
    {
        if (_clipboardSession is null) _localClipboard = value;
        else _clipboardSession.Clipboard = value;
    }

    /// <summary>Keep only selected cards eligible for cross-scene copy; never edit the authored graph.</summary>
    private void BuildPortableSelectionTool()
    {
        if (_clipboardSession is null || _groupNodes.Count < 2) return;
        var source = _draft.Document;
        var selected = _groupNodes.ToHashSet();
        var eventEntries = source.Events.Select(entry => entry.EntryNodeId).ToHashSet();
        var eligible = source.Nodes.Where(node => selected.Contains(node.Id) && _cards.ContainsKey(node.Id) &&
            !eventEntries.Contains(node.Id) && _draft.CanGroupSelect(node.Id)).ToArray();
        var literals = eligible.Where(GraphNodeClipboard.PortableNode).Select(node => node.Id).ToArray();
        var variableCheck = new GraphNodeClipboard(source.GraphId, source.Variables, source.Functions,
            source.ExposedParameters, [], [], new Dictionary<Guid,string>());
        var withVariables = eligible.Where(node => GraphNodeClipboard.PortableNode(node) ||
            (variableCheck with { Nodes = [node] }).TryPortableVariables(out _)).Select(node => node.Id).ToArray();
        void AddFilter(Guid[] portable, string label, string hint)
        {
            if (portable.Length == 0 || portable.Length == selected.Count) return;
            var button = MakeButton(label, () =>
            {
                if (!ReferenceEquals(source, _draft.Document) || !selected.SetEquals(_groupNodes)) return;
                var lead = _selected is Guid id && portable.Contains(id) ? id : portable[0];
                if (portable.Length > 1) SelectCardGroup(portable, lead, frame: false);
                else { _armed = null; FocusNode(lead); }
                _status.Text = EditorLocalization.Format("GraphKeepPortableDone", portable.Length, selected.Count - portable.Length);
            });
            button.Name = label;
            ToolTip.SetTip(button, T(hint));
            _inspector.Children.Add(button);
        }
        AddFilter(literals, "GraphKeepPortableSelection", "GraphKeepPortableHint");
        if (withVariables.Length > literals.Length)
            AddFilter(withVariables, "GraphKeepVariablePortableSelection", "GraphKeepVariablePortableHint");
    }

    /// <summary>Explicit cross-scene variable import is separate from ordinary Ctrl+V.</summary>
    private void BuildVariablePasteTool(Panel advanced)
    {
        if (_clipboardSession is null || CurrentClipboard is not { } captured || captured.ProjectId != _project.ProjectId ||
            captured.SceneId == _scene.SceneId || !captured.Clip.TryPortableVariables(out _)) return;
        var button = MakeButton("GraphPasteVariableClipboard", () => _ = ReviewVariablePasteAsync());
        button.Name = "GraphPasteVariableClipboard";
        ToolTip.SetTip(button, T("GraphPasteVariableHint"));
        advanced.Children.Add(button);
    }

    private bool _variablePastePending;

    /// <summary>Before copy, show exact source declarations and independent destination names/defaults; cancel has no effect.</summary>
    private async Task ReviewVariablePasteAsync()
    {
        if (_saving || _variablePastePending || _groupDeletePending || _groupDisconnectPending || _canvasPointerBusy ||
            CurrentClipboard is not { } captured || captured.ProjectId != _project.ProjectId || captured.SceneId == _scene.SceneId) return;
        _variablePastePending = true;
        try
        {
            var plan = _draft.PrepareVariableClipboard(captured.Clip);
            var dialog = new Window { Name = "GraphVariablePasteWindow", Title = T("GraphPasteVariableClipboard"),
                Width = 720, Height = 470, MinWidth = 480, MinHeight = 350, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var body = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 8 };
            body.Children.Add(new TextBlock { Text = EditorLocalization.Format("GraphPasteVariableReview", captured.Clip.Nodes.Length, plan.Variables.Length),
                TextWrapping = TextWrapping.Wrap });
            string TextOf(GraphVariable v) => v.Name + " [" + v.Id.ToString("D") + "]";
            var rows = new ListBox { Name = "GraphVariablePasteRows", ItemsSource = plan.Variables.Select(row =>
                TextOf(row.Source) + " →\n" + TextOf(row.Copy) + " · Int32 = " + (row.Copy.DefaultValue?.GetRawText() ?? "0")).ToArray(),
                ItemTemplate = new FuncDataTemplate<string>((row, _) => new TextBlock { Text = row, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) }) };
            ScrollViewer.SetHorizontalScrollBarVisibility(rows, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
            Grid.SetRow(rows, 1); body.Children.Add(rows);
            var cancel = new Button { Name = "GraphVariablePasteCancel", Content = T("Cancel"), IsCancel = true };
            var apply = new Button { Name = "GraphVariablePasteApply", Content = T("GraphPasteVariableConfirm") };
            cancel.Click += (_, _) => dialog.Close(false); apply.Click += (_, _) => dialog.Close(true);
            var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, apply } };
            Grid.SetRow(buttons, 2); body.Children.Add(buttons); dialog.Content = body; dialog.Opened += (_, _) => cancel.Focus();
            if (await dialog.ShowDialog<bool>(this) && IsVisible && !_saving && ReferenceEquals(captured, CurrentClipboard))
            {
                var target = ClipboardPlacement(captured.Bounds);
                SelectPastedNodes(_draft.PasteVariableClipboard(plan, target.X - captured.Bounds.X, target.Y - captured.Bounds.Y));
                _status.Text = EditorLocalization.Format("GraphPasteVariableDone", captured.Clip.Nodes.Length, plan.Variables.Length);
            }
        }
        catch (InvalidOperationException error) { _status.Text = error.Message; }
        finally { _variablePastePending = false; }
    }

    /// <summary>Freeze exact selected card values and their current measured bounds without editing the graph.</summary>
    private void CopyCanvasNodes()
    {
        var selected = _groupNodes.Count > 1 ? _groupNodes.ToArray() : _selected is Guid id ? [id] : [];
        try
        {
            var clip = _draft.CaptureNodeClipboard(selected);
            var bounds = clip.Nodes.Select(n =>
            {
                var layout = _nodeLayouts[n.Id];
                return new Rect(n.Position.X, n.Position.Y, layout.Width, layout.Height);
            }).ToArray();
            double minX = bounds.Min(b => b.X), minY = bounds.Min(b => b.Y);
            var clipBounds = new Rect(minX, minY, bounds.Max(b => b.Right) - minX, bounds.Max(b => b.Bottom) - minY);
            SetClipboard(new(_project.ProjectId, _scene.SceneId, clip, clipBounds));
            var label = _clipboardSession is not null && clip.IsScenePortable() ? "GraphClipboardPortableCopied" :
                _clipboardSession is not null && clip.TryPortableVariables(out _) ? "GraphClipboardVariableCopied" : "GraphClipboardCopied";
            _status.Text = EditorLocalization.Format(label, clip.Nodes.Length);
        }
        catch (InvalidOperationException)
        {
            SetClipboard(null);
            _status.Text = T("GraphClipboardUnavailable");
        }
    }

    /// <summary>Place one independent copy near the viewport centre; internal links and notes share a single Undo.</summary>
    private void PasteCanvasNodes()
    {
        if (CurrentClipboard is not { } captured || captured.ProjectId != _project.ProjectId)
        { _status.Text = T("GraphClipboardEmpty"); return; }
        bool acrossScene = captured.SceneId != _scene.SceneId;
        if (acrossScene && !captured.Clip.IsScenePortable())
        { _status.Text = T(captured.Clip.TryPortableVariables(out _) ? "GraphPasteVariableHint" : "GraphClipboardCrossDenied"); return; }
        var bounds = captured.Bounds;
        var target = ClipboardPlacement(bounds);
        SelectPastedNodes(_draft.PasteNodeClipboard(captured.Clip, target.X - bounds.X, target.Y - bounds.Y, acrossScene));
    }

    /// <summary>Use the existing free-position search at the viewport centre.</summary>
    private Point ClipboardPlacement(Rect bounds)
    {
        var x = (_scroll.Offset.X + _scroll.Viewport.Width / 2) / _zoom - _originX - bounds.Width / 2;
        var y = (_scroll.Offset.Y + _scroll.Viewport.Height / 2) / _zoom - _originY - bounds.Height / 2;
        var target = FindFreePosition(x, y, bounds.Width, bounds.Height);
        return new(target.X, target.Y);
    }

    private void SelectPastedNodes(Guid[] ids)
    {
        _groupNodes.Clear();
        if (ids.Length > 1) _groupNodes.UnionWith(ids);
        _selected = ids[0]; _armed = null; Refresh();
        if (ids.Length > 1) FrameSelectedNodes(); else FocusNode(ids[0]);
        _status.Text = EditorLocalization.Format("GraphGroupCopied", ids.Length);
    }
}
