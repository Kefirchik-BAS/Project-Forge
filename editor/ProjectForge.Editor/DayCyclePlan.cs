using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One of four fixed day phases; point-light intensity applies to every explicitly selected light.</summary>
internal sealed record DayCyclePhase(int AmbientPercent,int DurationSeconds,int LightPercent)
{
    internal bool IsValid=>AmbientPercent is >=0 and <=100&&DurationSeconds is >=1 and <=3600&&LightPercent is >=0 and <=100;
}
internal sealed record DayCycleSettings(string PhaseKey,DayCyclePhase[] Phases,Guid[] Lights,string? RemainingKey=null)
{
    internal bool IsValid=>GraphNodeTypes.IsSessionWatchKey(PhaseKey)&&
        (RemainingKey is null||GraphNodeTypes.IsSessionWatchKey(RemainingKey)&&RemainingKey!=PhaseKey)&&Phases is {Length:4}&&Phases.All(p=>p is {IsValid:true})&&
        Lights is {Length:<=4}&&Lights.All(id=>id!=Guid.Empty)&&Lights.Distinct().Count()==Lights.Length;
    internal static bool ConflictingGraph(GraphDocument? source,string key,IReadOnlyCollection<Guid> lights,string? remainingKey=null)=>source?.Nodes.Any(n=>
        n.NodeTypeId==GraphNodeTypes.SetAmbientLight||
        n.NodeTypeId==GraphNodeTypes.SetLightIntensity&&SceneGraphDraft.ReadId(n,"entity_id") is Guid id&&lights.Contains(id)||
        (n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&(SceneGraphDraft.ReadValue(n,"key")==key||remainingKey is not null&&SceneGraphDraft.ReadValue(n,"key")==remainingKey))==true;
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report)
    {
        if(!IsValid||report.Incomplete||ScenePrimitives3D.Read(scene).Length!=0||
            !Lights.All(ProjectService.GraphLights(scene).Contains)||ConflictingGraph(source,PhaseKey,Lights,RemainingKey))return false;
        var phase=report.Rows.SingleOrDefault(r=>r.Key==PhaseKey);
        bool Free(ProjectSharedKeyRow? row)=>row is null||row.ItemName is null&&row.References.All(r=>r.Usage.GraphWrites==0&&r.Usage.BehaviourWrites==0);
        if(!Free(phase)||phase?.InitialValue is int seededPhase&&(seededPhase<0||seededPhase>3))return false;
        if(RemainingKey is not string seconds)return true;
        var remaining=report.Rows.SingleOrDefault(r=>r.Key==seconds);
        int duration=Phases[phase?.InitialValue??0].DurationSeconds;
        return Free(remaining)&&(remaining?.InitialValue is not int secondsSeed||secondsSeed==0||secondsSeed>=1&&secondsSeed<=duration)&&
            report.Rows.Select(r=>r.Key).Union([PhaseKey,seconds],StringComparer.Ordinal).Count()<=GraphSessionState.MaxKeys;
    }
}
internal sealed record DayCyclePlan(ForgeSceneManifest Scene,DayCycleSettings Settings,Guid Caption);

internal static class DayCycleAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static string Screen=>"Day cycle";
    internal static string PhaseName(int phase)=>phase switch
    {
        0=>L("Утро","Morning"),1=>L("День","Day"),2=>L("Вечер","Evening"),3=>L("Ночь","Night"),
        _=>L("Неизвестная фаза · цикл остановлен","Unknown phase · cycle paused")
    };
    internal static string Caption(int phase)=>L("Время суток: ","Time of day: ")+PhaseName(phase);
    internal static InvalidOperationException Unavailable()=>new(L("Цикл суток недоступен: нужен свободный общий ключ, 4 корректные фазы и незанятые световые параметры 2D.",
        "Day cycle unavailable: use a free shared key, four valid phases and unclaimed 2D lighting parameters."));

    internal static DayCyclePlan Create(ForgeSceneManifest scene,DayCycleSettings settings)
    {
        if(!settings.IsValid||ScenePrimitives3D.Read(scene).Length!=0||!settings.Lights.All(ProjectService.GraphLights(scene).Contains))
            throw Unavailable();
        var hud=SceneHud.Read(scene);
        if(hud.Texts.Length>=HudLayout.MaxTexts||SceneHud.Elements(scene).Any(e=>e.Screen==Screen))throw Unavailable();
        var caption=new HudText{Id=Guid.NewGuid(),Text=Caption(0),Anchor=HudAnchor.BottomRight,
            OffsetX=18,OffsetY=18,Width=420,Height=42,FontSize=18,Color="#FFFFFF",Screen=Screen};
        return new(SceneHud.Write(scene,hud with{Texts=hud.Texts.Append(caption).ToArray()}),settings,caption.Id);
    }

    /// <summary>Compile exactly against prospective editable HUD and the selected light UUIDs.</summary>
    internal static Prepared Prepare(DayCyclePlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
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
        var baseline=draft.Document;Guid entry=draft.InsertDayCycle(plan);
        _=draft.Compile();SceneHud.ValidateBindings(scene,draft.Document);return new(draft,baseline,entry);
    }

    /// <summary>Prevent publication of inert HUD following Undo; verify authored phase writes and actual light commands.</summary>
    internal static void RequireActions(GraphDocument document,DayCyclePlan plan)
    {
        var settings=plan.Settings;
        bool Executable(GraphNode n)=>document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out");
        bool Literal(GraphNode n,string field,int value)=>n.Properties.TryGetValue(field,out var number)&&
            number.ValueKind==System.Text.Json.JsonValueKind.Number&&number.TryGetInt32(out int actual)&&actual==value;
        bool Phase(int phase)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&
            SceneGraphDraft.ReadValue(n,"key")==settings.PhaseKey&&SceneGraphDraft.ReadValue(n,"operation")=="set"&&
            Literal(n,"value",phase)&&!n.Properties.ContainsKey("operand_variable_id"));
        bool RemainingActions(string key)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.LoadSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key)&&
            document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key&&
                SceneGraphDraft.ReadValue(n,"operation")=="set"&&n.Properties.ContainsKey("operand_variable_id"))&&
            settings.Phases.All(p=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key&&
                SceneGraphDraft.ReadValue(n,"operation")=="set"&&Literal(n,"value",p.DurationSeconds)&&!n.Properties.ContainsKey("operand_variable_id")));
        bool Ambient(int value)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetAmbientLight&&Literal(n,"percent",value));
        bool Light(Guid id,int value)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetLightIntensity&&Literal(n,"percent",value)&&
            SceneGraphDraft.ReadId(n,"entity_id")==id);
        if(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.Start&&Executable(n))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.Timer&&Literal(n,"interval_ticks",60)&&
                n.Properties.TryGetValue("repeat",out var repeat)&&repeat.ValueKind==System.Text.Json.JsonValueKind.True&&Executable(n))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&SceneGraphDraft.ReadValue(n,"key")==settings.PhaseKey&&Executable(n))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==plan.Caption)||
            settings.RemainingKey is string seconds&&!RemainingActions(seconds)||!Enumerable.Range(0,4).All(Phase)||!settings.Phases.All(p=>Ambient(p.AmbientPercent)&&settings.Lights.All(id=>Light(id,p.LightPercent))))
            throw Unavailable();
    }
}
