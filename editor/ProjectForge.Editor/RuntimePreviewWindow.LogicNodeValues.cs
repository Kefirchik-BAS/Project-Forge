using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using System.Text;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly CheckBox _logicNodeValueRecord = new() { Name = "GraphNodeValueRecord", Margin = new Thickness(4) };
    private readonly StackPanel _logicNodeValuePanel = new() { Name = "GraphNodeValuePanel", Margin = new Thickness(10, 4), IsVisible = false };
    private readonly TextBlock _logicNodeValueTitle = new() { FontWeight = FontWeight.SemiBold, Foreground = Brushes.White };
    private readonly ComboBox _logicNodeValuePicker = new() { Name = "GraphNodeValuePicker", MaxWidth = 480, MinWidth = 160, Margin = new Thickness(0, 4) };
    private readonly TextBlock _logicNodeValueReport = new() { Name = "GraphNodeValueReport", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
    private readonly Button _logicNodeValueSourceOpen = new() { Name = "GraphValueSourceOpen", IsVisible = false, Margin = new Thickness(0, 4) };
    private readonly TextBlock _logicNodeValueSourceStatus = new() { Name = "GraphValueSourceStatus", IsVisible = false, Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap };
    private sealed record NodeValueChoice(Guid? Node, string Caption)
    {
        public override string ToString() => Caption;
    }
    private bool _refreshingNodeValues;
    private LogicDebugSnapshot? _nodeValueSnapshot;
    private readonly CheckBox _latestNodeMode = new() { Name="GraphNodeValueLatestMode", Margin=new Thickness(0,4) };
    private LatestLogicNodeValue[] _latestNodeRows=[];
    private bool _nodeValueRetained;
    private bool ShowLatestNodeValues => !_nodeValueRetained&&_runtimeService.LogicNodeValueTraceEnabled&&_latestNodeMode.IsChecked==true;

    /// <summary>Match the runtime's supported integer observation kinds, including nodes not yet executed.</summary>
    private static bool CanObserveNode(string type) => GraphNodeTypes.IsInteger(type)||GraphNodeTypes.IsSession(type)||
        GraphNodeTypes.IsSessionDirect(type)||GraphNodeTypes.IsSpeedRead3D(type)||type is
        GraphNodeTypes.RandomInt or GraphNodeTypes.ReadGameInt or GraphNodeTypes.ReadPosition3D or GraphNodeTypes.ReadPose3D or GraphNodeTypes.ReadTransform2D or
        GraphNodeTypes.ReadAnimationState or GraphNodeTypes.ReadTileRouteLength2D or GraphNodeTypes.ReadSphereCount3D;

    /// <summary>Optional focused event inspection; exported games never expose these controls.</summary>
    private void BuildLogicNodeValues(StackPanel content)
    {
        _logicNodeValuePanel.Children.Add(_logicNodeValueTitle);
        _latestNodeMode.IsCheckedChanged+=(_,_)=>{
            if(!_refreshingNodeValues&&!_gameMode&&_logicDebugPanel.IsVisible)
                RefreshLogicNodeValues(_nodeValueSnapshot,_nodeValueRetained);
        };
        var selection = new WrapPanel { Orientation = Avalonia.Layout.Orientation.Horizontal };
        selection.Children.Add(_latestNodeMode);
        selection.Children.Add(_logicNodeValuePicker);
        selection.Children.Add(_logicNodeValueSourceOpen);
        _logicNodeValuePanel.Children.Add(selection);
        _logicNodeValuePanel.Children.Add(_logicNodeValueSourceStatus);
        _logicNodeValuePanel.Children.Add(_logicNodeValueReport);
        BindLogicSourceAction(_logicNodeValueSourceOpen, _logicNodeValueSourceStatus, SelectedValueSource);
        content.Children.Add(_logicNodeValuePanel);
        _logicNodeValueRecord.IsCheckedChanged += (_, _) =>
        {
            if (_refreshingHistory || _gameMode || !_logicDebugPanel.IsVisible) return;
            bool enabled = _logicNodeValueRecord.IsChecked == true;
            _runtimeService.SetLogicNodeValueTraceEnabled(enabled);
            if (enabled) SelectLogicDebuggerSection(LogicDebuggerSection.Values);
            RefreshLogicDebugger(force: true);
        };
        _logicNodeValuePicker.SelectionChanged += (_, _) =>
        {
            if (!_refreshingNodeValues && !_gameMode && _logicDebugPanel.IsVisible) RenderLogicNodeValues();
        };
        _logicNodeValuePicker.DropDownClosed += (_, _) => RefreshLogicDebugger(force: true, rebuildChoices: false);
        // The recording toggle sits outside the report and must also clear held game input.
        _logicNodeValueRecord.GotFocus += (_, _) => _runtimeService.SetPreviewFocus(false);
        _logicNodeValueRecord.LostFocus += (_, _) => _runtimeService.SetPreviewFocus(IsActive);
        _logicNodeValuePanel.GotFocus += (_, _) => _runtimeService.SetPreviewFocus(false);
        _logicNodeValuePanel.LostFocus += (_, _) => _runtimeService.SetPreviewFocus(IsActive);
    }

    /// <summary>Keyboard navigation inside this read-only dropdown must not dispatch game input.</summary>
    private bool IsNodeValueInput(KeyEventArgs e) => _logicDebugPanel.IsVisible &&
        (_logicNodeValuePicker.IsDropDownOpen || e.Source is Visual source &&
            (source == _logicNodeValueRecord || _logicNodeValueRecord.IsVisualAncestorOf(source) || source == _logicNodeValuePanel || _logicNodeValuePanel.IsVisualAncestorOf(source)));

    /// <summary>Use the exact selected history event or the current completed dispatch, preserving matching UUID selection.</summary>
    private void RefreshLogicNodeValues(LogicDebugSnapshot? snapshot, bool retained)
    {
        _nodeValueSnapshot = snapshot;
        _nodeValueRetained = retained;
        _latestNodeMode.Content=EditorLocalization.Get("GraphNodeValueLatestMode");
        ToolTip.SetTip(_latestNodeMode,EditorLocalization.Get("GraphNodeValueLatestHelp"));
        _latestNodeMode.IsEnabled=!retained&&_runtimeService.LogicNodeValueTraceEnabled;
        _latestNodeRows=ShowLatestNodeValues?_runtimeService.InspectLatestLogicNodeValues():[];
        _logicNodeValuePanel.IsVisible = _runtimeService.LogicNodeValueTraceEnabled || (retained && snapshot is { NodeValues.Length: > 0 });
        _logicNodeValueHelp.IsVisible = !_logicNodeValuePanel.IsVisible && _logicDebuggerSection == LogicDebuggerSection.Values;
        if (!_logicNodeValuePanel.IsVisible) { _logicNodeValueReport.Text = null; RefreshLogicSourceButton(); return; }
        _logicNodeValueTitle.Text = EditorLocalization.Get(ShowLatestNodeValues?"GraphNodeValueLatestTitle":"GraphNodeValueTitle");
        if (!_logicNodeValuePicker.IsDropDownOpen)
        {
            Guid? selected = (_logicNodeValuePicker.SelectedItem as NodeValueChoice)?.Node;
            var choices = new List<NodeValueChoice> { new(null, EditorLocalization.Get("GraphNodeValueAll")) };
            if(ShowLatestNodeValues)
            {
                var catalog=_runtimeService.InspectLogicNodes().Where(n=>CanObserveNode(n.Type))
                    .Concat(_latestNodeRows.Select(row=>new GraphTraceNode(row.Value.NodeId,row.NodeType))).DistinctBy(n=>n.Id);
                foreach(var node in catalog)
                    choices.Add(new(node.Id,GraphEditorWindow.NodeLabel(node.Type)+" · "+node.Id.ToString("D")));
            }
            else if (snapshot is not null)
            {
                var nodes = new HashSet<Guid>();
                foreach (var value in snapshot.NodeValues)
                    if (nodes.Add(value.NodeId))
                    {
                        string type = snapshot.Trace.FirstOrDefault(node => node.Id == value.NodeId).Type;
                        choices.Add(new(value.NodeId, GraphEditorWindow.NodeLabel(type) + " · " + value.NodeId.ToString("D")));
                    }
            }
            _refreshingNodeValues = true;
            try
            {
                _logicNodeValuePicker.ItemsSource = choices;
                _logicNodeValuePicker.SelectedItem = choices.FirstOrDefault(x => x.Node == selected) ?? choices[0];
                _logicNodeValuePicker.IsEnabled = choices.Count > 1;
            }
            finally { _refreshingNodeValues = false; }
        }
        RenderLogicNodeValues();
    }

    /// <summary>All-values and stale selections cannot open an approximate node; require an actual observation.</summary>
    private Guid? SelectedValueSource()
    {
        if(!_logicNodeValuePanel.IsVisible||_logicNodeValuePicker.SelectedItem is not NodeValueChoice {Node:Guid id}||
            _nodeValueSnapshot is not { } snapshot)return null;
        // Never open the graph pretending an earlier observation belongs to the currently displayed event.
        return (ShowLatestNodeValues
            ? _latestNodeRows.Any(row=>row.Value.NodeId==id&&snapshot.NodeValues.Contains(row.Value))
            : snapshot.NodeValues.Any(value=>value.NodeId==id))?id:null;
    }

    /// <summary>Use the exact runtime UUID, not a name search, when an object still exists in the current world.</summary>
    private string? ValueOwnerName(Guid id)=>_runtimeService.InspectLogicOwnerName(id);

    /// <summary>Display real before/after values and comparison outcomes; unsupported nodes are not fabricated.</summary>
    private void RenderLogicNodeValues()
    {
        var snapshot = _nodeValueSnapshot;
        Guid? selected = (_logicNodeValuePicker.SelectedItem as NodeValueChoice)?.Node;
        ToolTip.SetTip(_logicNodeValuePicker, (_logicNodeValuePicker.SelectedItem as NodeValueChoice)?.Caption);
        var text = new StringBuilder();
        if (snapshot?.Error is not null) text.AppendLine(EditorLocalization.Get("GraphNodeValueFault"));
        bool any = false;
        void AppendValue(GraphNodeValueTrace value,string type)
        {
            if(selected is Guid id&&id!=value.NodeId)return;
            any=true;
            text.Append('#').Append(value.Step).Append(" · ").Append(GraphEditorWindow.NodeLabel(type)).Append(" · ")
                .Append(EditorLocalization.Get(value.IsSession?"GraphNodeValueSession":"GraphNodeValueLocal")).Append(' ').Append(value.Subject);
            if(value.VariableId is Guid variable)text.Append(" [").Append(variable.ToString("N")[..8]).Append(']');
            text.Append(": ").Append(value.Before).Append(" → ").Append(value.After);
            if(GraphNodeValuePresentation.Operand(value) is string operand)text.Append(" · ").Append(operand);
            if(value.Condition is bool condition)text.Append(" · ").Append(EditorLocalization.Get(condition?"GraphNodeValueTrue":"GraphNodeValueFalse"));
            text.AppendLine().Append("  ").Append(GraphNodeValuePresentation.Owner(value,ValueOwnerName));
            if(value.EventEntryId!=Guid.Empty)text.Append(" · ").Append(value.EventEntryId.ToString("N")[..8]);
            text.AppendLine();
        }
        if(ShowLatestNodeValues)
        {
            foreach(var row in _latestNodeRows)
            {
                if(selected is Guid id&&id!=row.Value.NodeId)continue;
                text.AppendLine(EditorLocalization.Format("GraphNodeValueLastEvent",EditorLocalization.Get(row.EventType),row.Tick,row.Revision));
                AppendValue(row.Value,row.NodeType);
            }
            if(snapshot is { OmittedNodeValues:>0 })text.AppendLine(EditorLocalization.Format("GraphNodeValueOmitted",snapshot.OmittedNodeValues));
        }
        else if(snapshot is not null)
        {
            foreach(var value in snapshot.NodeValues)
                AppendValue(value,snapshot.Trace.FirstOrDefault(node=>node.Id==value.NodeId).Type);
            if(snapshot.OmittedNodeValues!=0)text.AppendLine(EditorLocalization.Format("GraphNodeValueOmitted",snapshot.OmittedNodeValues));
        }
        if(!any)text.AppendLine(EditorLocalization.Get(ShowLatestNodeValues?"GraphNodeValueNotObserved":"GraphNodeValueNone"));
        _logicNodeValueReport.Text = text.ToString().TrimEnd();
        RefreshLogicSourceButton();
    }
}
