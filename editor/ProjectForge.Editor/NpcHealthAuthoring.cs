using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Apply a stable NPC health component and protect an existing generated contact in one graph draft.</summary>
internal static class NpcHealthAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static string? Reason(ForgeSceneManifest scene,ForgeSceneEntity npc,GraphDocument? graph)
    {
        if(!SceneNpcHealth2D.Eligible(scene.Entities,ScenePlayer.Read(scene).Id,npc)||ScenePrimitives3D.Read(scene).Length!=0)
            return ProjectItems.L("Нужен отдельный активный NPC со спрайтом и поведением, без физического тела и вложенных объектов.","An active standalone sprite NPC with behaviour, without a body or child objects, is required.");
        if(!SceneNpcHealth2D.Read(npc).HasValue&&scene.Entities.Count(e=>SceneNpcHealth2D.Read(e).HasValue)>=SceneNpcHealth2D.Limit)
            return ProjectItems.L("На сцене уже 16 NPC со здоровьем.","The scene already has 16 NPCs with health.");
        if(SceneBreakable2D.HasGraphJointReference(graph,npc.Id))
            return ProjectItems.L("Сначала уберите физическое соединение из графа.","Remove the graph joint first.");
        var contacts=EncounterContactSettings.Existing(graph).Where(c=>c.Npc==npc.Id).ToArray();
        if(contacts.Length==0)return null;
        var movement=SceneDecorBehaviour.Read(npc)!.Value;
        if(contacts.Length!=1||graph is null||ScenePlayer.Read(scene).Id is not Guid player||
            !NpcRelationshipSettings.TryContact(graph,contacts[0].Entry,npc.Id,player,movement.StateKey,out _,out _,movement.ActivationKey,SceneNpcHealth2D.Read(npc).HasValue))
            return ProjectItems.L("Игровой контакт изменён вручную. Сначала восстановите его обычную цепочку.","Gameplay contact was manually customized; restore its ordinary route first.");
        return null;
    }
    internal static bool HasLatchReference(GraphDocument? graph,Guid id)=>graph?.Nodes.Any(n=>
        n.Properties.ContainsKey("key")&&SceneGraphDraft.ReadValue(n,"key")==SceneNpcHealth2D.LatchKey(id))==true;

    internal static Prepared? Prepare(ForgeSceneManifest scene,ForgeSceneManifest prospective,ForgeSceneManifest[] catalog,SceneGraphSource? source,ForgeSceneEntity npc)
    {
        if(Reason(scene,npc,source?.Document) is not null)throw new InvalidOperationException("NPC health unavailable.");
        var existing=EncounterContactSettings.Existing(source?.Document).SingleOrDefault(c=>c.Npc==npc.Id);
        if(existing.Entry==Guid.Empty)return null;
        if(source is null)throw new InvalidOperationException("Missing contact graph.");
        var colliders=ProjectService.GraphColliderTargets(prospective);var targets=ProjectService.GraphSceneTargets(prospective,catalog);
        var animation=ProjectService.GraphAnimationTargets(prospective);
        var draft=new SceneGraphDraft(source.Document,colliders.Triggers,targets,ProjectService.GraphEntities(prospective),
            ProjectService.GraphButtons(prospective),ProjectService.GraphHudElements(prospective),animation.Animations,animation.Clips,
            colliders.Dynamic,colliders.Solid,colliders.Angular,ProjectService.GraphTransformTargets(prospective),ProjectService.GraphLights(prospective),
            ProjectService.GraphEmitters(prospective),ProjectService.GraphObjects3D(prospective),ProjectService.GraphDynamicBodies3D(prospective),
            ProjectService.GraphPhysicalBodies3D(prospective),ProjectService.GraphPositionTargets3D(prospective),animation.Markers,
            ProjectService.GraphHudTexts(prospective),ProjectService.GraphBehaviourKinds(prospective),nativeSensors:colliders.NativeSensors);
        draft.SetDestructionTargets(ProjectService.GraphDestructionTargets(prospective));
        var baseline=draft.Document;draft.InsertNpcHealthGuard(scene,npc,existing.Entry);
        RequireGuard(draft.Document,prospective,npc.Id,existing.Entry);
        return new(draft,baseline,existing.Entry);
    }

    internal static void RequireGuard(GraphDocument document,ForgeSceneManifest prospective,Guid npc,Guid entry)
    {
        var entity=prospective.Entities.Single(e=>e.Id==npc);var movement=SceneDecorBehaviour.Read(entity)!.Value;
        if(ScenePlayer.Read(prospective).Id is not Guid player||!NpcRelationshipSettings.TryContact(document,entry,npc,player,movement.StateKey,
            out _,out _,movement.ActivationKey,healthy:true))
            throw new InvalidOperationException(ProjectItems.L("Нельзя убрать условие здоровья из готового контакта NPC.","The NPC health guard must remain in the generated gameplay contact."));
    }
}
internal sealed partial class SceneGraphDraft
{
    internal void InsertNpcHealthGuard(ForgeSceneManifest scene,ForgeSceneEntity npc,Guid entry)
    {
        var movement=SceneDecorBehaviour.Read(npc)!.Value;
        if(ScenePlayer.Read(scene).Id is not Guid player||
           !NpcRelationshipSettings.TryContact(Document,entry,npc.Id,player,movement.StateKey,out Guid first,out Guid terminal,movement.ActivationKey))
            throw new InvalidOperationException("Invalid NPC contact route.");
        var next=CreateIsolatedDraft();var timer=Document.Nodes.Single(n=>n.Id==entry);
        double y=Math.Min(99500,Math.Max(0,timer.Position.Y+200));double x=Math.Min(99500,Math.Max(0,timer.Position.X+250));
        Guid guard=next.AddNode(GraphNodeTypes.BranchSessionInt,x,y);
        next.SetProperties(guard,SceneNpcHealth2D.LatchKey(npc.Id),null,0,sessionOperation:"eq");
        next.Connect(entry,"out",guard);next.Connect(guard,"true",first);next.Connect(guard,"false",terminal);
        _=next.Compile();Change(next.Document);
    }
}
