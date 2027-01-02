using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed record QuestJournalPlan(ForgeSceneManifest Scene,HudPanelSettings Panel);
internal sealed record QuestJournalExisting(HudPanelEdit Panel,HudText Heading,HudText[] Rows,HudText[] Spare);
internal static class QuestJournalAuthoring
{
    internal const string Screen="QuestJournal";
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static InvalidOperationException Unavailable()=>new(L("Журнал недоступен: проверьте задания, свободную клавишу и место HUD.","Journal unavailable: check quests, free input and HUD capacity."));
    internal static QuestJournalPlan Create(ForgeSceneManifest scene,QuestJournalChoice choice)
    {
        if(choice.Entries.Length is <1 or >6||choice.Entries.Select(e=>e.Reference).Distinct().Count()!=choice.Entries.Length||
           SceneHud.Elements(scene).Any(e=>e.Screen==Screen))throw Unavailable();
        var hud=SceneHud.Read(scene);
        if(hud.Texts.Length+choice.Entries.Length+1>HudLayout.MaxTexts||hud.Buttons.Length+2>HudLayout.MaxButtons)throw Unavailable();
        HudText Text(string text,double y,double height,double size)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.Center,
            OffsetX=0,OffsetY=y,Width=740,Height=height,FontSize=size,Color="#FFFFFF",Screen=Screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
        var rows=choice.Entries.Select((entry,i)=>QuestJournalCatalog.Format(Text("",-175+i*65,60,17),entry)).ToArray();
        var heading=Text(L("Журнал заданий","Quest journal"),-225,38,25);
        var open=new HudButton{Id=Guid.NewGuid(),Text=L("Журнал заданий","Quest journal")+(choice.ToggleKey is string key?" · "+key:""),Anchor=HudAnchor.BottomLeft,
            OffsetX=20,OffsetY=18,Width=230,Height=36,FontSize=16,Color="#FFFFFF",Background="#354457",FocusPolicy=HudFocusPolicy.HideWhileModal,Screen=Screen};
        var close=new HudButton{Id=Guid.NewGuid(),Text=L("Закрыть","Close"),Anchor=HudAnchor.Center,
            OffsetX=0,OffsetY=230,Width=200,Height=36,FontSize=18,Color="#FFFFFF",Background="#354457",Screen=Screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
        var next=hud with{Texts=hud.Texts.Concat(rows.Prepend(heading)).ToArray(),Buttons=hud.Buttons.Concat([open,close]).ToArray()};
        HudLayout.Validate(next);
        return new(SceneHud.Write(scene,next),new(rows.Select(t=>t.Id).Prepend(heading.Id).Append(close.Id).ToArray(),choice.ToggleKey,open.Id,close.Id,false));
    }
    internal static Prepared Prepare(QuestJournalPlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
    {
        var draft=MakeDraft(plan.Scene,catalog,source);
        var baseline=draft.Document;Guid entry=draft.InsertHudPanel(plan.Scene,plan.Panel);
        _=draft.Compile();SceneHud.ValidateBindings(plan.Scene,draft.Document);return new(draft,baseline,entry);
    }
    internal static SceneGraphDraft MakeDraft(ForgeSceneManifest scene,ForgeSceneManifest[] catalog,SceneGraphSource? source)
    {
        var colliders=ProjectService.GraphColliderTargets(scene);var animation=ProjectService.GraphAnimationTargets(scene);
        var targets=ProjectService.GraphSceneTargets(scene,catalog);var entities=ProjectService.GraphEntities(scene);
        var buttons=ProjectService.GraphButtons(scene);var hud=ProjectService.GraphHudElements(scene);var texts=ProjectService.GraphHudTexts(scene);
        var transforms=ProjectService.GraphTransformTargets(scene);var lights=ProjectService.GraphLights(scene);var emitters=ProjectService.GraphEmitters(scene);
        var objects3D=ProjectService.GraphObjects3D(scene);var dynamic3D=ProjectService.GraphDynamicBodies3D(scene);
        var physical3D=ProjectService.GraphPhysicalBodies3D(scene);var position3D=ProjectService.GraphPositionTargets3D(scene);
        var behaviours=ProjectService.GraphBehaviourKinds(scene);
        var draft=source is null?SceneGraphDraft.Create(scene.Name,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
            animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
            animation.Markers,texts,behaviours,explicitEnd:true,nativeSensors:colliders.NativeSensors):
            new SceneGraphDraft(source.Document,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
                animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
                animation.Markers,texts,behaviours,nativeSensors:colliders.NativeSensors);
        draft.SetDestructionTargets(ProjectService.GraphDestructionTargets(scene));
        return draft;
    }
    private const string SpareCaption="—";
    /// <summary>Only edit a complete journal with its own exact graph and canonical row geometry.</summary>
    internal static QuestJournalExisting? Recognize(ForgeSceneManifest scene,SceneGraphDraft draft)
    {
        var group=SceneHud.Elements(scene).Where(e=>e.Screen==Screen).ToArray();
        var rows=group.OfType<HudText>().Where(t=>t.QuestReference is not null).OrderBy(t=>t.OffsetY).ToArray();
        if(rows.Length is <1 or >6||rows.Select(r=>r.QuestReference).Distinct().Count()!=rows.Length)return null;
        bool Modal(HudText t)=>t.HiddenAtStart&&t.FocusPolicy==HudFocusPolicy.ModalPanelMember&&t.ShowKey is null;
        bool Shape(HudText t)=>t.GetType()==typeof(HudText)&&Modal(t)&&t.Anchor==HudAnchor.Center&&t.OffsetX==0&&t.Width==740&&t.Height==60&&t.Rotation==0;
        if(!rows.All(Shape)||rows.Where((r,i)=>r.OffsetY!=-175+i*65).Any())return null;
        var panels=draft.HudPanelEdits(scene).Where(p=>!p.Initial.InitiallyVisible&&p.Initial.OpenButton is Guid open&&p.Initial.CloseButton is Guid close&&
            group.Any(t=>t is HudButton&&t.Id==open&&!t.HiddenAtStart&&t.FocusPolicy==HudFocusPolicy.HideWhileModal&&t.ShowKey is null)&&
            group.Any(t=>t is HudButton&&t.Id==close&&Modal(t))&&p.Initial.Elements.Length==rows.Length+2&&
            p.Initial.Elements.Skip(1).Take(rows.Length).SequenceEqual(rows.Select(r=>r.Id))&&p.Initial.Elements.Last()==close).ToArray();
        if(panels is not [var panel])return null;
        var heading=group.SingleOrDefault(t=>t.Id==panel.Initial.Elements[0]);
        if(heading is null||heading.GetType()!=typeof(HudText)||heading.Binding is not null||heading.QuestReference is not null||!Modal(heading))return null;
        var controlled=panel.Initial.Elements.Append(panel.Initial.OpenButton!.Value).ToHashSet();
        var spares=group.Where(t=>!controlled.Contains(t.Id)).ToArray();
        if(rows.Length+spares.Length>6||!spares.All(t=>Shape(t)&&t.Text==SpareCaption&&t.Binding is null&&t.QuestReference is null&&t.StateLabels is null&&
            t.UnknownStateLabel is null&&t.StateGateKey is null&&t.StateGateLabel is null))return null;
        // Reject foreign caption writers and references to spare slots rather than silently deleting custom logic.
        if(draft.Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==heading.Id||
            spares.Any(t=>n.Properties.Values.Any(v=>v.ValueKind==System.Text.Json.JsonValueKind.String&&Guid.TryParse(v.GetString(),out var id)&&id==t.Id))))return null;
        return new(panel,heading,rows,spares);
    }
    internal static QuestJournalPlan Edit(ForgeSceneManifest scene,QuestJournalExisting old,QuestJournalChoice choice)
    {
        if(choice.ToggleKey!=old.Panel.Initial.ToggleKey||choice.Entries.Length is <1 or >6||choice.Entries.Select(e=>e.Reference).Distinct().Count()!=choice.Entries.Length)throw Unavailable();
        var hud=SceneHud.Read(scene);
        var retained=old.Rows.Where(t=>choice.Entries.Any(e=>e.Reference==t.QuestReference)).ToArray();
        var ordered=retained.Select(t=>choice.Entries.Single(e=>e.Reference==t.QuestReference)).
            Concat(choice.Entries.Where(e=>!retained.Any(t=>t.QuestReference==e.Reference))).ToArray();
        var pool=new Queue<HudText>(old.Spare.Concat(old.Rows.Where(t=>!retained.Contains(t))));
        var rows=ordered.Select((entry,i)=>{
            var row=retained.SingleOrDefault(t=>t.QuestReference==entry.Reference)??
                (pool.TryDequeue(out var reusable)?reusable:old.Rows[0] with{Id=Guid.NewGuid()});
            return QuestJournalCatalog.Format(row with{OffsetY=-175+i*65},entry);
        }).ToArray();
        // Keep removed IDs valid during the standard scene-first combined save; vacant slots are hidden and reused.
        var spare=pool.Select(t=>t with{Text=SpareCaption,Binding=null,QuestReference=null,StateLabels=null,
            UnknownStateLabel=null,StateGateKey=null,StateGateLabel=null,HiddenAtStart=true}).ToArray();
        var replacements=rows.Concat(spare).ToDictionary(t=>t.Id);
        var next=hud with{Texts=hud.Texts.Select(t=>replacements.GetValueOrDefault(t.Id,t)).Concat(rows.Where(t=>!hud.Texts.Any(x=>x.Id==t.Id))).ToArray()};
        HudLayout.Validate(next);
        return new(SceneHud.Write(scene,next),old.Panel.Initial with{Elements=rows.Select(t=>t.Id).Prepend(old.Heading.Id).Append(old.Panel.Initial.CloseButton!.Value).ToArray()});
    }
    internal static Prepared PrepareEdit(QuestJournalPlan plan,ForgeSceneManifest[] catalog,SceneGraphSource source,QuestJournalExisting existing)
    {
        var draft=MakeDraft(plan.Scene,catalog,source);var baseline=draft.Document;
        draft.ResizeHudPanel(plan.Scene,existing.Panel,plan.Panel.Elements);
        _=draft.Compile();SceneHud.ValidateBindings(plan.Scene,draft.Document);
        return new(draft,baseline,existing.Panel.Entry);
    }
    internal static void RequireActions(GraphDocument document,QuestJournalPlan plan,ForgeSceneManifest[]? catalog=null)
    {
        var draft=MakeDraft(plan.Scene,catalog??[plan.Scene],new(document,GraphJson.Serialize(document)));
        var actual=Recognize(plan.Scene,draft);
        if(actual is null||actual.Panel.Initial.ToggleKey!=plan.Panel.ToggleKey||actual.Panel.Initial.OpenButton!=plan.Panel.OpenButton||
            actual.Panel.Initial.CloseButton!=plan.Panel.CloseButton||!actual.Panel.Initial.Elements.SequenceEqual(plan.Panel.Elements))throw Unavailable();
    }
}
