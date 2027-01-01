using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Describe only the captured entry owner and resolved input, never a guess from later state.</summary>
internal static class GraphNodeValuePresentation
{
    internal static string Owner(GraphNodeValueTrace value,Func<Guid,string?> name)
    {
        if(value.EventEntryId==Guid.Empty||!value.EventOwnershipKnown)return EditorLocalization.Format("GraphNodeValueOwner",EditorLocalization.Get("GraphNodeValueOwnerUnknown"));
        string owner=value.EventOwnerId is Guid id
            ? (name(id) is {Length:>0} label?label+" ["+id.ToString("N")[..8]+"]":id.ToString("D"))
            : EditorLocalization.Get("GraphNodeValueOwnerScene");
        return EditorLocalization.Format("GraphNodeValueOwner",owner);
    }

    /// <summary>A nullable operand is not a recorded zero. Constants and actual variable identities differ.</summary>
    internal static string? Operand(GraphNodeValueTrace value)
    {
        if(value.Operand is not int observed)return null;
        string source=value.OperandFromVariable
            ? value.OperandVariableId is Guid id
                ? (value.OperandVariableName??"")+" ["+id.ToString("N")[..8]+"]"
                : EditorLocalization.Get("GraphNodeValueOwnerUnknown")
            : EditorLocalization.Get("GraphNodeValueConstant");
        return EditorLocalization.Format("GraphNodeValueInput",source,observed);
    }
}
