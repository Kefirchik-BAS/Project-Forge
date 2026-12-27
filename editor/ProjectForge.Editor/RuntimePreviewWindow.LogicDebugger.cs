using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using System.Text;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _logicDebugButton = new() { IsVisible = false, Margin = new Thickness(3), Padding = new Thickness(10, 5) };
    private readonly TextBlock _logicDebugText = new()
    {
        TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(10, 5)
    };
    private readonly ScrollViewer _logicDebugPanel = new()
    {
        IsVisible = false, MaxHeight = 165, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    private long _shownLogicRevision = -1;

    /// <summary>Adds an optional read-only preview debugger, never visible in exported games.</summary>
    private void BuildLogicDebugger(WrapPanel controls, StackPanel footer)
    {
        controls.Children.Add(_logicDebugButton);
        _logicDebugPanel.Content = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#303B4D")), Child = _logicDebugText
        };
        footer.Children.Add(_logicDebugPanel);
        _logicDebugButton.Click += (_, _) =>
        {
            _logicDebugPanel.IsVisible = !_logicDebugPanel.IsVisible;
            RefreshLogicDebugger(force: true);
        };
    }

    /// <summary>Updates only when the last successful event or a fault changes, avoiding per-frame snapshots.</summary>
    private void RefreshLogicDebugger(bool force = false)
    {
        _logicDebugButton.IsVisible = !_gameMode && (_runtimeService.HasLogicGraph || _runtimeService.SessionState.Count != 0);
        if (!_logicDebugButton.IsVisible) { _logicDebugPanel.IsVisible = false; return; }
        _logicDebugButton.Content = EditorLocalization.Get(_logicDebugPanel.IsVisible ? "GraphDebugHide" : "GraphDebugShow");
        if (!_logicDebugPanel.IsVisible || (!force && _shownLogicRevision == _runtimeService.LogicRevision)) return;
        _shownLogicRevision = _runtimeService.LogicRevision;
        var snapshot = _runtimeService.InspectLogic();
        var text = new StringBuilder();
        if (snapshot is not null)
        {
            text.Append(EditorLocalization.Get("GraphDebugLastEvent")).Append(": ")
                .AppendLine(string.IsNullOrEmpty(snapshot.EventType) ? "—" : EditorLocalization.Get(snapshot.EventType));
            if (snapshot.EntityId is Guid entity) text.AppendLine(entity.ToString("D"));
            if (snapshot.OtherEntityId is Guid other) text.AppendLine(other.ToString("D"));
            if (snapshot.ClipId is Guid clip) text.Append(EditorLocalization.Get("GraphAnimationClip")).Append(": ").AppendLine(clip.ToString("D"));
            if (snapshot.MarkerId is Guid marker) text.Append(EditorLocalization.Get("GraphAnimationMarker")).Append(": ").AppendLine(marker.ToString("D"));
            if (snapshot.Key is not null) text.AppendLine(GraphEditorWindow.KeyLabel(snapshot.Key));
            if (snapshot.Error is not null) text.AppendLine(snapshot.Error);
            text.Append(EditorLocalization.Get("GraphVariables")).AppendLine(":");
            foreach (var variable in snapshot.Variables)
                text.Append(variable.Name).Append(" = ").AppendLine(variable.Value.ToString(System.Globalization.CultureInfo.CurrentCulture));
        }
        text.Append(EditorLocalization.Get("GraphSessionVariables")).Append(" (").Append(_runtimeService.SessionState.Count).AppendLine("):");
        foreach (var pair in _runtimeService.SessionState.Inspect())
            text.Append(pair.Key).Append(" = ").AppendLine(pair.Value.ToString(System.Globalization.CultureInfo.CurrentCulture));
        if (snapshot is not null)
        {
            text.Append(EditorLocalization.Get("GraphDebugTrace")).Append(" (").Append(snapshot.Trace.Length).AppendLine("):");
            foreach (var node in snapshot.Trace)
                text.Append(GraphEditorWindow.NodeLabel(node.Type)).Append(" · ").AppendLine(node.Id.ToString("D"));
        }
        _logicDebugText.Text = text.ToString();
    }
}
