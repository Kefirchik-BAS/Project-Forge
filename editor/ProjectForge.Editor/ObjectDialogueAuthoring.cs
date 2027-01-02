using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One isolated object interaction: ordinary scene zone, ordinary HUD and ordinary compiled graph.</summary>
internal sealed record ObjectDialoguePlan(ForgeSceneManifest Scene,Guid Owner,DialoguePlan Dialogue,bool ClickToStart,
    Guid Caption,Guid? Prompt,Guid[] Replies)
{
    internal Guid[] Buttons=>Prompt is Guid prompt?Replies.Append(prompt).ToArray():Replies;
    internal Guid[] Elements=>Buttons.Append(Caption).ToArray();
}

internal static class ObjectDialogueAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static InvalidOperationException Unavailable()=>new(EditorLocalization.Get("ObjectDialogueUnavailable"));

    /// <summary>Preserve the selected object's collider; automatically create a reciprocal proximity zone only if absent.</summary>
    internal static ForgeSceneManifest ZoneScene(ForgeSceneManifest scene,Guid owner,GraphDocument? graph,double spriteWidth,double spriteHeight)
    {
        if(ScenePrimitives3D.Read(scene).Length!=0||ScenePlayer.Read(scene).Id is not Guid player||player==owner||
            scene.Entities.SingleOrDefault(e=>e.Id==owner&&e.Enabled) is not {} entity||entity.PrefabInstance is not null||
            scene.Entities.SingleOrDefault(e=>e.Id==player&&e.Enabled) is not {} actor||SceneBox2D.Read(actor) is not {IsTrigger:false} body||
            graph?.Nodes.Any(n=>(n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit)
                &&SceneGraphDraft.ReadId(n,"entity_id")==owner)==true)throw Unavailable();
        if(SceneTriggerZone2D.Read(entity) is {} zone)
        {
            if(!body.CanCollide(zone.SensorShape()))throw Unavailable();return scene;
        }
        if(SceneBox2D.Read(entity) is {IsTrigger:true} existing)
        {
            if(!QuestTurnInSettings.CanAttach(scene,entity,graph)||!body.CanCollide(existing))throw Unavailable();return scene;
        }
        int layer=Enumerable.Range(1,8).FirstOrDefault(n=>(body.CollidesWith&(1<<(n-1)))!=0);
        if(layer==0)throw Unavailable();
        var collider=SceneBox2D.Read(entity);
        double width=Math.Clamp(Math.Max(Math.Max(spriteWidth,collider?.Width??0)+96,128),128,20000);
        double height=Math.Clamp(Math.Max(Math.Max(spriteHeight,collider?.Height??0)+96,128),128,20000);
        var changed=SceneTriggerZone2D.Write(entity,new(width,height,Layer:layer,CollidesWith:1<<(body.Layer-1)));
        var entities=scene.Entities.Select(e=>e.Id==owner?changed:e).ToArray();
        SceneTriggerZone2D.ValidateScene(entities);ProjectService.ValidateLinkedPrefabScene(entities);
        return scene with{Entities=entities};
    }

    /// <summary>Use the shared project data catalogue, never invent a free-form key behind the user's back.</summary>
    internal static bool KeysAvailable(DialoguePlan plan,ProjectSharedKeyReport report)
    {
        if(report.Incomplete)return false;
        var keys=report.Rows.Select(row=>row.Key).Where(CollectibleScriptSettings.IsCounterKey).ToHashSet(StringComparer.Ordinal);
        return (plan.Condition.Length==0||keys.Contains(plan.Condition))&&
            plan.Pages.SelectMany(p=>p.Answers).All(a=>(a.Requirement is null||keys.Contains(a.Requirement.Key))&&a.Actions.All(e=>keys.Contains(e.Key)));
    }

    /// <summary>Build hidden, separately editable native HUD controls in a dedicated screen with stable IDs.</summary>
    internal static ObjectDialoguePlan Create(ForgeSceneManifest scene,Guid owner,DialoguePlan dialogue,bool clickToStart)
    {
        dialogue.Check();var hud=SceneHud.Read(scene);
        int count=dialogue.Pages.Max(p=>p.Answers.Count);
        if(hud.Texts.Length>=HudLayout.MaxTexts||hud.Buttons.Length+count+(clickToStart?1:0)>HudLayout.MaxButtons)throw Unavailable();
        string name=scene.Entities.Single(e=>e.Id==owner).Name;
        string screen="Dialogue "+owner.ToString("N");
        if(SceneHud.Elements(scene).Any(h=>h.Screen==screen))throw Unavailable();
        var caption=new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("DialogueBoard"),Anchor=HudAnchor.Center,
            OffsetX=0,OffsetY=-20,Width=900,Height=100,FontSize=20,Color="#FFFFFF",Screen=screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
        var buttons=new List<HudButton>();
        HudButton Button(string text,double x,double y,double width)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.Center,
            OffsetX=x,OffsetY=y,Width=width,Height=44,FontSize=16,Color="#FFFFFF",Background="#354457",Screen=screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
        HudButton? prompt=clickToStart?Button(EditorLocalization.Format("ObjectDialogueTalk",name.Length>60?name[..60]:name),0,146,340) with {FocusPolicy=HudFocusPolicy.HideWhileModal}:null;
        if(prompt is not null)buttons.Add(prompt);
        var replies=new List<Guid>();int columns=Math.Min(count,3);
        for(int i=0;i<count;i++)
        {
            int row=i/columns,col=i%columns,rowCount=Math.Min(columns,count-row*columns);
            var button=Button((i+1).ToString(),(col-(rowCount-1)/2d)*300,66+row*48,columns==1?520:280);
            buttons.Add(button);replies.Add(button.Id);
        }
        var next=hud with{Texts=hud.Texts.Append(caption).ToArray(),Buttons=hud.Buttons.Concat(buttons).ToArray()};
        HudLayout.Validate(next);
        return new(SceneHud.Write(scene,next),owner,dialogue,clickToStart,caption.Id,prompt?.Id,replies.ToArray());
    }

    /// <summary>Create one compile-checked draft in the exact prospective scene; no file changes.</summary>
    internal static Prepared Prepare(ObjectDialoguePlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
    {
        var scene=plan.Scene;var colliders=ProjectService.GraphColliderTargets(scene);
        var targets=ProjectService.GraphSceneTargets(scene,catalog);var entities=ProjectService.GraphEntities(scene);
        var buttons=ProjectService.GraphButtons(scene);var hud=ProjectService.GraphHudElements(scene);var texts=ProjectService.GraphHudTexts(scene);
        var behaviours=ProjectService.GraphBehaviourKinds(scene);var animation=ProjectService.GraphAnimationTargets(scene);
        var transforms=ProjectService.GraphTransformTargets(scene);var lights=ProjectService.GraphLights(scene);var emitters=ProjectService.GraphEmitters(scene);
        var objects3D=ProjectService.GraphObjects3D(scene);var dynamic3D=ProjectService.GraphDynamicBodies3D(scene);
        var physical3D=ProjectService.GraphPhysicalBodies3D(scene);var position3D=ProjectService.GraphPositionTargets3D(scene);
        var draft=source is null?SceneGraphDraft.Create(scene.Name,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
            animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
            animation.Markers,texts,behaviours,explicitEnd:true,nativeSensors:colliders.NativeSensors):
            new SceneGraphDraft(source.Document,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
                animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
                animation.Markers,texts,behaviours,nativeSensors:colliders.NativeSensors);
        var baseline=draft.Document;var entry=draft.InsertObjectDialogue(plan);
        _=draft.Compile();SceneHud.ValidateBindings(scene,draft.Document);return new(draft,baseline,entry);
    }

    /// <summary>Do not publish newly generated scene controls if the user has undone their associated graph.</summary>
    internal static void RequireActions(GraphDocument document,ObjectDialoguePlan plan)
    {
        bool Executable(GraphNode node)=>document.Connections.Any(edge=>edge.FromNodeId==node.Id&&edge.FromPortId=="out");
        if(!new[]{GraphNodeTypes.TriggerEnter,GraphNodeTypes.TriggerExit}.All(type=>document.Nodes.Any(n=>n.NodeTypeId==type&&SceneGraphDraft.ReadId(n,"entity_id")==plan.Owner&&Executable(n)))||
            !plan.Buttons.All(id=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id")==id&&Executable(n)))||
            !plan.Elements.All(id=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudVisible&&SceneGraphDraft.ReadId(n,"element_id")==id))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==plan.Caption))
            throw Unavailable();
    }
}
