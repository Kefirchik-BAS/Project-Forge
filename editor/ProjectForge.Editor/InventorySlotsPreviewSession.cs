using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Detached inventory rehearsal: executes the authored inventory graph, never the existing scene's graph or native world.</summary>
internal sealed class InventorySlotsPreviewSession
{
    private readonly InventorySlotsPlan _plan;
    private readonly GraphSessionState _values;
    private readonly GraphInstance _graph;
    private readonly HashSet<Guid> _visible=[];
    private string _detail;
    internal int Health { get; private set; }
    internal bool IsOpen=>_visible.Contains(_plan.Use);

    private InventorySlotsPreviewSession(InventorySlotsPlan plan,CompiledGraph graph,IEnumerable<KeyValuePair<string,int>> initial,int health)
    {
        _plan=plan;Health=Math.Clamp(health,0,100);
        _detail=plan.Hud.Texts.Single(t=>t.Id==plan.Detail).Text;
        _values=GraphSessionState.FromValues(initial);
        _graph=graph.Instantiate(session:_values);
        Apply(_graph.Start(Snapshot()));
    }

    /// <summary>Only the planned HUD IDs are included, so unrelated authored bindings, scripts and gameplay cannot execute.</summary>
    internal static InventorySlotsPreviewSession Create(ForgeSceneManifest scene,InventorySlotsPlan plan,
        Func<string,int> readInitial,int health)
    {
        var ids=plan.Elements.ToHashSet();
        var hud=plan.Hud with{
            Texts=plan.Hud.Texts.Where(e=>ids.Contains(e.Id)).ToArray(),
            Images=plan.Hud.Images.Where(e=>ids.Contains(e.Id)).ToArray(),
            Meters=plan.Hud.Meters.Where(e=>ids.Contains(e.Id)).ToArray(),
            Buttons=plan.Hud.Buttons.Where(e=>ids.Contains(e.Id)).ToArray()};
        var isolated=plan with{Hud=hud};
        var detached=SceneHud.Write(scene,hud);
        var prepared=InventorySlotsAuthoring.Prepare(detached,[detached],null,isolated);
        var values=isolated.Slots.Select(s=>s.Spec.Key).Concat(isolated.Slots.Select(s=>s.Spec.EffectKey).OfType<string>())
            .Distinct(StringComparer.Ordinal).Select(key=>new KeyValuePair<string,int>(key,readInitial(key))).ToArray();
        return new(isolated,prepared.Draft.Compile(),values,health);
    }

    internal int ReadQuantity(string key)=>_values.Read(key);
    internal bool IsVisible(Guid id)=>_visible.Contains(id);
    internal HudDocument VisualDocument=>_plan.Hud with{
        Texts=_plan.Hud.Texts.Select(t=>t.Id==_plan.Detail?t with{Text=_detail}:t).ToArray()};

    /// <summary>Use the actual authored key event with release, just like reopening a panel in the game.</summary>
    internal void Toggle()
    {
        Apply(_graph.KeyChanged(_plan.Settings.ToggleKey,true,GraphCompiler.MaxExecutionSteps,Snapshot()));
        Apply(_graph.KeyChanged(_plan.Settings.ToggleKey,false,GraphCompiler.MaxExecutionSteps,Snapshot()));
    }

    /// <summary>Hidden, unrelated or non-button elements never dispatch an event.</summary>
    internal bool Click(Guid id)
    {
        if(!IsVisible(id)||!_plan.Hud.Buttons.Any(b=>b.Id==id))return false;
        Apply(_graph.ClickUi(id,GraphCompiler.MaxExecutionSteps,Snapshot()));
        return true;
    }

    private GraphGameSnapshot Snapshot()=>new(Health,0,0);
    private void Apply(GraphDispatchResult result)
    {
        foreach(var command in result.Commands)
            switch(command.Kind)
            {
                case GraphGameCommandKind.SetHudVisible when command.HudElementId is Guid id&&_plan.Elements.Contains(id):
                    if(command.Visible)_visible.Add(id);else _visible.Remove(id);
                    break;
                case GraphGameCommandKind.SetHudText when command.HudElementId==_plan.Detail:
                    _detail=command.HudText??"";
                    break;
                case GraphGameCommandKind.ChangeHealth:
                    Health=Math.Clamp(Health+command.Value,0,100);break;
                default:
                    throw new InvalidOperationException(EditorLocalization.Get("InventorySlotsPreviewUnavailable"));
            }
    }
}
