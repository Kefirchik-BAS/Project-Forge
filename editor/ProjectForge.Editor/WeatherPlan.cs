using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One named weather/decor composition. Absence from the list means the managed visual is hidden.</summary>
internal sealed record WeatherState(string Name,Guid[] Visible)
{
    internal bool IsValid=>Name is {Length:>0 and <=40}&&Name==Name.Trim()&&!Name.Any(char.IsControl)&&
        Visible is {Length:<=WeatherSettings.MaximumTargets}&&Visible.All(id=>id!=Guid.Empty)&&Visible.Distinct().Count()==Visible.Length;
}
internal sealed record WeatherSettings(string StateKey,WeatherState[] States,int? CycleSeconds=null,bool RandomOrder=false)
{
    internal const int MaximumStates=6,MaximumTargets=16;
    internal Guid[] Targets=>States.SelectMany(s=>s.Visible).Distinct().Order().ToArray();
    internal bool IsValid=>GraphNodeTypes.IsSessionWatchKey(StateKey)&&States is {Length:>=2 and <=MaximumStates}&&States.All(s=>s is {IsValid:true})&&
        States.Select(s=>s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==States.Length&&Targets.Length is >=1 and <=MaximumTargets&&
        States.Select(s=>string.Join(",",s.Visible.Order())).Distinct(StringComparer.Ordinal).Count()==States.Length&&
        (CycleSeconds is null||CycleSeconds is >=1 and <=600)&&(!RandomOrder||CycleSeconds.HasValue);
    internal static bool ConflictingVisual(GraphDocument? source,Guid id)=>source?.Nodes.Any(n=>
        (n.NodeTypeId is GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.ParticleBurst)&&
        SceneGraphDraft.ReadId(n,"entity_id")==id)==true;
    internal static bool ConflictingState(GraphDocument? source,string key)=>source?.Nodes.Any(n=>
        (n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&
        SceneGraphDraft.ReadValue(n,"key")==key)==true;

    /// <summary>Only independent, passive visual decorations. Visibility cannot disable collisions,
    /// gameplay, lights, shadows, children or callbacks, so those objects are intentionally excluded.</summary>
    internal static ForgeSceneEntity[] AvailableObjects(ForgeSceneManifest scene,GraphDocument? source)
    {
        Guid? player=ScenePlayer.Read(scene).Id;
        var parents=scene.Entities.Select(e=>e.ParentId).OfType<Guid>().ToHashSet();
        return scene.Entities.Where(entity=>
        {
            if(!entity.Enabled||entity.Id==player||entity.ParentId.HasValue||parents.Contains(entity.Id)||entity.PrefabInstance is not null||
                ConflictingVisual(source,entity.Id))return false;
            bool sprite=ForgeSceneSprite2D.ReadAssetPath(entity) is not null&&SceneSpritePresentation.Read(entity)?.OpacityPercent!=0;
            bool emitter=SceneParticleEmitter.Read(entity) is {Rate:>0};
            if(!sprite&&!emitter)return false;
            // Pure emitter-only entities must stay emitter-only (no phantom runtime sprite).
            return ForgeSceneSprite2D.ReadAssetPath(entity) is null
                ? entity.Components.All(c=>c.TypeId is "forge.transform2d" or SceneParticleEmitter.TypeId)
                : entity.Components.All(c=>c.TypeId is "forge.transform2d" or "forge.sprite2d" or
                    SceneSpritePresentation.TypeId or SceneSpriteRegion.TypeId or SceneSpriteAnimation.TypeId or
                    SceneMaterials.TypeId or SceneParticleEmitter.TypeId);
        }).OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id).ToArray();
    }
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report)
    {
        if(!IsValid||report.Incomplete||ScenePrimitives3D.Read(scene).Length!=0||
            SceneHud.Elements(scene).Any(e=>e.Screen==WeatherAuthoring.Screen(StateKey))||
            !Targets.All(AvailableObjects(scene,source).Select(e=>e.Id).ToHashSet().Contains))return false;
        var state=report.Rows.SingleOrDefault(r=>r.Key==StateKey);
        if(state?.ItemName is not null)return false;
        // A read-only mapping intentionally cooperates with an existing writer. A cycling mapping owns the key.
        if(CycleSeconds is null)return state is not null;
        return !ConflictingState(source,StateKey)&&(state is null||
            state.References.All(r=>r.Usage.GraphWrites==0&&r.Usage.BehaviourWrites==0)&&
            (state.InitialValue is null||state.InitialValue.Value>=0&&state.InitialValue.Value<States.Length));
    }
}
internal sealed record WeatherPlan(ForgeSceneManifest Scene,WeatherSettings Settings,Guid Caption);

internal static class WeatherAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    // One generated weather workspace per scene, so several independent keys cannot stack HUD captions.
    internal static string Screen(string state)=>"Weather";
    internal static string Caption(string state)=>L("Погода / окружение: ","Weather / scenery: ")+state;
    internal static string Unknown=>L("Неизвестное состояние окружения · скрыто","Unknown environment state · hidden");
    internal static InvalidOperationException Unavailable()=>new(L("Окружение недоступно: один мастер погоды на сцену. Выберите разные состояния, свободные декоративные объекты и подходящий общий ключ.",
        "Environment unavailable: one weather wizard per scene. Choose distinct states, free decorative objects and a compatible shared key."));
    internal static WeatherPlan Create(ForgeSceneManifest scene,WeatherSettings settings)
    {
        if(!settings.IsValid||ScenePrimitives3D.Read(scene).Length!=0||
            !settings.Targets.All(WeatherSettings.AvailableObjects(scene,null).Select(e=>e.Id).ToHashSet().Contains))throw Unavailable();
        var hud=SceneHud.Read(scene);string screen=Screen(settings.StateKey);
        if(hud.Texts.Length>=HudLayout.MaxTexts||SceneHud.Elements(scene).Any(e=>e.Screen==screen))throw Unavailable();
        var caption=new HudText{Id=Guid.NewGuid(),Text=Caption(settings.States[0].Name),Anchor=HudAnchor.BottomRight,
            OffsetX=18,OffsetY=66,Width=420,Height=42,FontSize=18,Color="#FFFFFF",Screen=screen};
        return new(SceneHud.Write(scene,hud with{Texts=hud.Texts.Append(caption).ToArray()}),settings,caption.Id);
    }

    /// <summary>Produce one compile-checked draft in the exact prospective scene and HUD.</summary>
    internal static Prepared Prepare(WeatherPlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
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
        var baseline=draft.Document;Guid entry=draft.InsertWeather(plan);
        _=draft.Compile();SceneHud.ValidateBindings(scene,draft.Document);return new(draft,baseline,entry);
    }

    /// <summary>Do not publish inert newly added HUD after an Undo.</summary>
    internal static void RequireActions(GraphDocument document,WeatherPlan plan)
    {
        var settings=plan.Settings;
        bool Executable(GraphNode n)=>document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out");
        bool Visible(Guid id,bool show)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&SceneGraphDraft.ReadId(n,"entity_id")==id&&
            n.Properties.TryGetValue("visible",out var value)&&value.ValueKind==(show?System.Text.Json.JsonValueKind.True:System.Text.Json.JsonValueKind.False));
        bool State(int value)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&
            SceneGraphDraft.ReadValue(n,"key")==settings.StateKey&&SceneGraphDraft.ReadValue(n,"operation")=="set"&&
            n.Properties.TryGetValue("value",out var number)&&number.ValueKind==System.Text.Json.JsonValueKind.Number&&
            number.TryGetInt32(out int actual)&&actual==value&&!n.Properties.ContainsKey("operand_variable_id"));
        bool RandomRoute()=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.RandomInt&&Executable(n)&&
            SceneGraphDraft.ReadId(n,"variable_id") is Guid roll&&
            n.Properties.TryGetValue("value",out var count)&&count.TryGetInt32(out int max)&&max==settings.States.Length-1&&
            document.Nodes.Any(w=>w.NodeTypeId==GraphNodeTypes.StoreSessionInt&&SceneGraphDraft.ReadValue(w,"key")==settings.StateKey&&
                SceneGraphDraft.ReadId(w,"variable_id")==roll&&Executable(w)));
        if(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.Start&&Executable(n))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&SceneGraphDraft.ReadValue(n,"key")==settings.StateKey&&Executable(n))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==plan.Caption)||
            !settings.Targets.All(id=>Visible(id,true)&&Visible(id,false))||
            settings.CycleSeconds is int seconds&&(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.Timer&&
                SceneGraphDraft.ReadValue(n,"interval_ticks")== (seconds*60).ToString(System.Globalization.CultureInfo.InvariantCulture)&&
                n.Properties.TryGetValue("repeat",out var repeat)&&repeat.ValueKind==System.Text.Json.JsonValueKind.True&&Executable(n))||
                !(settings.RandomOrder?RandomRoute():Enumerable.Range(0,settings.States.Length).All(State))))throw Unavailable();
    }
}
