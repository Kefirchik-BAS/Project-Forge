using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Local, editable event/action recipes. They are data, not a second runtime or a graph mutation.</summary>
internal static class GraphRuleRecipeCatalog
{
    internal sealed record Recipe(string Id,string Event,int Ticks,bool Repeat,
        IReadOnlyList<SceneGraphDraft.RuleAction> Actions)
    {
        internal string Title=>EditorLocalization.Get("RuleRecipe"+Id);
        internal string Description=>EditorLocalization.Get("RuleRecipe"+Id+"Help");
        public override string ToString()=>Title;
    }

    /// <summary>Return a fresh immutable-view catalogue; numbers are only initial, editable settings.</summary>
    internal static IReadOnlyList<Recipe> All()=>
    [
        new("DelayedHide",GraphNodeTypes.Timer,180,false,[new(GraphNodeTypes.SetVisible,Visible:false)]),
        new("DelayedShow",GraphNodeTypes.Timer,60,false,[new(GraphNodeTypes.SetVisible,Visible:true),new(GraphNodeTypes.SetOpacity,100)]),
        new("Reveal",GraphNodeTypes.TriggerEnter,60,false,[new(GraphNodeTypes.SetVisible,Visible:true),new(GraphNodeTypes.SetOpacity,100)]),
        new("LeaveHide",GraphNodeTypes.TriggerExit,60,false,[new(GraphNodeTypes.SetVisible,Visible:false)]),
        new("Turn",GraphNodeTypes.Timer,60,true,[new(GraphNodeTypes.Rotate2D,15)]),
        new("Step",GraphNodeTypes.Timer,60,true,[new(GraphNodeTypes.Translate2D,8,SecondaryAmount:0)]),
        new("Burst",GraphNodeTypes.Timer,120,true,[new(GraphNodeTypes.ParticleBurst,16)]),
        new("Animation",GraphNodeTypes.Timer,180,true,[new(GraphNodeTypes.ControlAnimation,Text:"restart")]),
        new("Dim",GraphNodeTypes.Timer,120,false,[new(GraphNodeTypes.SetLightIntensity,25)]),
        new("Impulse",GraphNodeTypes.Timer,120,true,[new(GraphNodeTypes.ApplyImpulse2D,0,SecondaryAmount:20)]),
        new("Moving",GraphNodeTypes.MovementStart,60,false,[new(GraphNodeTypes.ControlAnimation,Text:"resume")]),
        new("Stopped",GraphNodeTypes.MovementStop,60,false,[new(GraphNodeTypes.ControlAnimation,Text:"pause")]),
        new("Material",GraphNodeTypes.TriggerEnter,60,false,[new(GraphNodeTypes.PlayMaterialAudio)]),
        new("KeyReveal",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetVisible,Visible:true),new(GraphNodeTypes.SetOpacity,100)])
    ];

    /// <summary>Filter by the exact target and current event availability, with no implicit component creation.</summary>
    internal static Recipe[] Compatible(SceneGraphDraft draft,Guid owner)
    {
        var actions=draft.ObjectRuleVisualActions(owner).ToHashSet();
        return All().Where(r=>draft.ObjectEventAvailable(owner,r.Event)&&r.Actions.All(a=>actions.Contains(a.Type))).ToArray();
    }
}
