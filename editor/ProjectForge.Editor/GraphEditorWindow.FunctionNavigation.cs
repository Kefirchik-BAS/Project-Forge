using Avalonia.Controls;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Frame a complete, unambiguous local function in one action, keeping the draft and Undo history intact.</summary>
    private void BuildFunctionBodyAction(GraphNode origin, GraphFunction function, bool target)
    {
        var document = _draft.Document;
        var members = _draft.SelectableFunctionBody(function.Id);
        bool available = members.Length >= 2 && members.All(_cards.ContainsKey);
        var key = target ? "GraphSelectTargetFunctionBody" : "GraphSelectFunctionBody";
        var button = MakeButton(key, () =>
        {
            // Old controls may still receive a delayed event after refresh; require the exact reviewed selection and draft.
            if (!available || !ReferenceEquals(document, _draft.Document) || _selected != origin.Id || _groupNodes.Count > 1 ||
                !members.All(_cards.ContainsKey)) return;
            Guid lead = members.Contains(origin.Id) ? origin.Id : function.EntryNodeId;
            SelectCardGroup(members, lead);
        });
        button.Name = key;
        button.Content = available ? EditorLocalization.Format(key, members.Length) : T("GraphSelectFunctionBodyUnavailable");
        button.IsEnabled = available;
        ToolTip.SetTip(button, T(available ? "GraphSelectFunctionBodyHelp" : "GraphSelectFunctionBodyBlocked"));
        _inspector.Children.Add(button);
    }
}
