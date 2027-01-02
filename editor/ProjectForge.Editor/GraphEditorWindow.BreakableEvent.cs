using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Open a reaction draft from the object wizard; never write a graph merely by opening it.</summary>
    private void OpenBreakableEvent(Guid owner)
    {
        TryEdit(()=>{
            string latch=SceneBreakable2D.LatchKey(owner);
            if(_draft.Document.Nodes.FirstOrDefault(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&SceneGraphDraft.ReadValue(n,"key")==latch) is {} prior)
            { _armed=null;_groupNodes.Clear();FocusNode(prior.Id);return; }
            double entryWidth=NodeWidth(GraphNodeTypes.SessionIntChanged);
            var position=FindFreePosition(40,100,entryWidth+70+NodeWidth(GraphNodeTypes.End),
                Math.Max(NodeHeight(GraphNodeTypes.SessionIntChanged),NodeHeight(GraphNodeTypes.End)));
            Guid entry=_draft.EnsureBreakableEvent(_scene,owner,position.X,position.Y,position.X+entryWidth+70);
            _armed=null;_groupNodes.Clear();Refresh();FocusNode(entry);
            _status.Text=ProjectItems.L("Событие разрушения готово. Добавьте действие между событием и завершением.",
                "Destruction event ready. Add an action between the event and End.");
        });
    }
}
