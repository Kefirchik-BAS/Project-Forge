using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Find the exact one-shot event or create a connected, editable empty reaction in one undo.</summary>
    internal Guid EnsureBreakableEvent(ForgeSceneManifest scene, Guid owner,double x,double y,double endX)
    {
        if(scene.Entities.SingleOrDefault(e=>e.Id==owner) is not {} entity||(SceneBreakable2D.Read(entity) is null&&SceneNpcHealth2D.Read(entity) is null))
            throw new InvalidOperationException(ProjectItems.L("Сначала настройте разрушаемый объект.","Configure a breakable object first."));
        SetDestructionTargets(ProjectService.GraphDestructionTargets(scene));
        string latch=SceneBreakable2D.LatchKey(owner);
        var existing=Document.Nodes.FirstOrDefault(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&ReadValue(n,"key")==latch);
        if(existing is not null)return existing.Id;
        var next=CreateIsolatedDraft();
        Guid entry=next.AddNode(GraphNodeTypes.SessionIntChanged,x,y);
        next.SetProperties(entry,latch,null,1,sessionOperation:"3");
        Guid end=next.AddNode(GraphNodeTypes.End,endX,y);
        next.Connect(entry,"out",end);
        // Keep the ordinary event format; a human name makes the reaction distinct in Rules and Structure.
        var doc=next.Document;
        next.Change(doc with{Events=doc.Events.Select(e=>e.EntryNodeId==entry?e with{
            Name=SceneNpcHealth2D.Read(entity).HasValue?ProjectItems.L("При поражении NPC","When NPC defeated"):ProjectItems.L("При разрушении объекта","When object breaks")}:e).ToArray()});
        Change(next.Document);
        return entry;
    }
}
